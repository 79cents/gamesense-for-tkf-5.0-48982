// GsVisual.cs — 视觉页（2026-12-18 新建）：FOV 调节 + 第三人称
//
// 为什么单开「视觉」页：这两项都是"看得见什么"的设置，不是玩法开关；
// 以后准星/色彩/去雾这类也只往这页加，别撒到杂项里。
//
// FOV：
//   游戏自己的视野设置是 GameSetting<int>（原版 50–75），相机侧最终落在 Camera.fieldOfView。
//   这里不去改 GameSettings（会被设置界面反写、还要过 Profile 校验），改成直接写 Camera.fieldOfView：
//     1) 帧末 LateUpdate 写一次（顺手让 ESP 等同一帧后面用到的值一致）；
//     2) 渲染前 OnPreCull 再压一次 —— 2026-12-18 实测"第三人称下 FOV 调了没反应"，
//        原因是游戏自己的相机逻辑在 LateUpdate 更后面还会按设置值重写 fieldOfView，把 LateUpdate
//        里写的盖掉了；OnPreCull 是渲染前最后一道，写完这一帧渲染用的就是这个值。
//   另外给 ProceduralWeaponAnimation.OnAimOrPoseChanged 挂 Postfix 兜住举枪/收枪状态变化那一帧
//   （UpdateCameraFovForced 被游戏内联进 OnAimOrPoseChanged 了，patch 前者永远不会触发，
//     Il2CppInterop 启动日志里也明确提示过）。
//   开镜/ADS 时一律让给游戏自己算，不然瞄具刻度会和对不上。
//   关掉开关时把视野还原成开关打开之前的那个值。
//
// 第三人称：
//   v1 相机：相机贴到眼位后沿反方向拉出去 + 抬高，开镜自动回第一人称。
//   遮挡用 SphereCastNonAlloc 沿相机方向扫，按层级把"自己身体上的碰撞体"（头/护甲/武器挂件都在
//   玩家根节点下面）滤掉 —— 之前用 SphereCast + 按层排除，没排干净打到了自己头上，所以相机
//   贴在脑袋后面只看得到后脑勺。
//   v2 姿态：把本地玩家的 ProceduralWeaponAnimation 换成游戏自己的 ThirdPersonStrategy
//   （观战/自由视角那套），人体与持枪姿态走原版第三人称逻辑；关掉时把原策略对象原样放回去。
//   换策略出问题只记日志，相机部分照常工作。
//   PlayerAnimator.SetIsThirdPerson(true) + PlayerBody.UpdatePlayerRenders(ThirdPerson) 负责让
//   身体/头部/手脚按第三人称渲染集合画出来。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsVisual
    {
        public static void Init() { }
        public static void Tick(float dt) { }
        public static void LateTick() { }
        public static void Install(object harmony) { }
        public static void ResetFov() { }
    }
}
#else
using System;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Animations;
using HarmonyLib;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsVisual
    {
        /// <summary>原版视野上限，用来做默认值</summary>
        public const float VanillaFov = 75f;

        static bool _harmonyOk;
        static bool _fovApplied;
        static float _fovPrev = VanillaFov;
        static Camera _cam;
        static int _camFrame = -1;
        static GsTpCamera _tp;
        static Player _animMe;
        static bool _animThird;
        static bool _bodySwitched;
        static bool _bindReady;

        // v2：本地玩家的 PWA 策略替换
        static IProceduralAnimationStrategy _origStrategy;
        static Player _stratMe;
        static bool _stratSwapped;
        static bool _stratErrLogged;

        // 诊断日志节流
        static float _nextDiag;
        static int _updCalls;      // 上个诊断周期里 UpdatePlayerRenders 被调了几次
        static Player _lodMe;      // 已对谁调用过 UseFirstLodAtEveryDistance
        static bool _aimSkip;      // 上一帧是不是因为"瞄准中"让掉了 FOV

        // 2026-12-18 晚：用户反馈第三人称下"腿有时候还是不显示"。
        // 不能只在进图时 ForceSkinLod 一次 —— 换甲/换裤子/重新初始化身体时游戏会重建 LoddedSkin，
        // 新皮肤没被强制 LOD0；所以改成每帧按部件指针盯一眼，出现新皮肤实例就立刻补调。
        // 同时记录腿部渲染器的结构状态（enabled/active/forceRenderingOff/updateWhenOffscreen/...），
        // 变了就打一行日志；渲染器开着但 isVisible 连续 0.8s 为 false 也打一行 —— 下次复发时直接看日志定位。
        static readonly System.Collections.Generic.Dictionary<int, IntPtr> _lodSeen = new System.Collections.Generic.Dictionary<int, IntPtr>();
        static string _legStructLast = "";
        static float _legHidSince = -1f;
        static bool _legHidLogged;
        static float _nextFeetHeal;
        static int _feetHealCount;

        // ---------------------------------------------------------------- 菜单值

        static bool FovOn => GsVars.B("foOn", false);
        static float FovVal => Mathf.Clamp(GsVars.F("foVal", VanillaFov), 40f, 120f);
        static bool TpOn => GsVars.B("tpOn", false);
        static float TpDist => Mathf.Clamp(GsVars.F("tpDist", 2.5f), 1f, 6f);
        static float TpHeight => Mathf.Clamp(GsVars.F("tpHeight", 0.25f), -1f, 2f);

        // ---------------------------------------------------------------- 生命周期

        public static void Init()
        {
            EnsureBinds();
        }

        public static void Install(object harmonyObj)
        {
            var harmony = harmonyObj as Harmony;
            if (harmony == null || _harmonyOk) return;
            try
            {
                // UpdateCameraFovForced 被内联进了 OnAimOrPoseChanged（CallerCount=0），
                // 2026-12-18 实测挂它不触发（Il2CppInterop 也警告了），改挂外层这个。
                var m = AccessTools.Method(typeof(ProceduralWeaponAnimation), "OnAimOrPoseChanged", new[] { typeof(bool) });
                if (m == null)
                {
                    Debug.LogWarning("[Gamesense] 视觉：没找到 OnAimOrPoseChanged，FOV 只靠每帧兜底");
                    return;
                }
                var post = typeof(GsVisual).GetMethod(nameof(FovPostfix), BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(m, postfix: new HarmonyMethod(post));
                _harmonyOk = true;
                Debug.Log("[Gamesense] 视觉：FOV 补丁已挂（OnAimOrPoseChanged）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 视觉 FOV 补丁失败：" + e.Message);
            }
        }

        /// <summary>举枪/收枪状态变化后，把我们的 FOV 压回去</summary>
        static void FovPostfix()
        {
            try
            {
                if (FovOn && !IsAiming()) ApplyFov(Cam());
            }
            catch { }
        }

        public static void Tick(float dt)
        {
            EnsureBinds();
            PollTpKey();
            UpdateTp();
        }

        /// <summary>每帧最后一步（LateUpdate）：视野 + 第三人称相机位姿。</summary>
        public static void LateTick()
        {
            var cam = Cam();
            if (cam == null) return;

            bool fovOn = FovOn;
            bool tpOn = TpOn;
            var me = Me();

            // 相机钩子：FOV 与第三人称都要挂在主相机上（OnPreCull 里做渲染前最后一次写）
            if (fovOn || tpOn) EnsureHook(cam, me);
            if (_tp != null)
            {
                _tp.Target = me;
                _tp.FovOn = fovOn;
                _tp.Fov = FovVal;
                _tp.TpOn = tpOn;
                _tp.Dist = TpDist;
                _tp.Height = TpHeight;
            }

            float fovBefore = 0f, fovAfter = 0f;
            if (fovOn)
            {
                fovBefore = cam.fieldOfView;
                bool aim = IsAiming();
                if (aim != _aimSkip)
                {
                    _aimSkip = aim;
                    // 瞄准/举枪状态变化时记一笔：FOV "有时候不起作用" 先看日志里是不是正好在瞄准
                    Debug.Log(aim
                        ? "[Gamesense] 视觉：进入瞄准 → 自定义 FOV 暂让给游戏"
                        : "[Gamesense] 视觉：退出瞄准 → 恢复自定义 FOV");
                }
                if (!aim) ApplyFov(cam);
                fovAfter = cam.fieldOfView;
            }
            else if (_fovApplied)
            {
                // 开关关掉：还原成开开关之前那个值，别把 120 的气球留给设置界面
                try { cam.fieldOfView = _fovPrev; } catch { }
                _fovApplied = false;
            }

            if (tpOn && _tp != null)
            {
                // 这里就把相机挪到第三人称位置，不能等 OnPreCull：
                // 下面紧接着 GsEsp.Draw() 要用相机矩阵投影，先挪再画，框才和画面重合。
                _tp.ApplyNow();
            }

            DiagTick(fovOn, tpOn, fovBefore, fovAfter);
        }

        static void EnsureHook(Camera cam, Player me)
        {
            if (cam == null) return;
            if (_tp == null || _tp.gameObject != cam.gameObject)
            {
                // 换了相机（比如开镜切到瞄具相机）：把旧相机上的钩子停掉，不然它渲染时还会照着旧状态动手
                if (_tp != null)
                {
                    try { _tp.TpOn = false; _tp.FovOn = false; _tp.RestoreNow(); } catch { }
                }
                GsTpCamera existing = null;
                try { existing = cam.GetComponent<GsTpCamera>(); } catch { }
                _tp = existing != null ? existing : cam.gameObject.AddComponent<GsTpCamera>();
            }
            _tp.Target = me;
        }

        // ---------------------------------------------------------------- FOV

        static void ApplyFov(Camera cam)
        {
            if (cam == null) return;
            float f = FovVal;
            if (!_fovApplied)
            {
                _fovPrev = cam.fieldOfView;
                _fovApplied = true;
            }
            if (Mathf.Abs(cam.fieldOfView - f) > 0.01f) cam.fieldOfView = f;
        }

        /// <summary>菜单里的「恢复默认 FOV」按钮</summary>
        public static void ResetFov()
        {
            var r = GsVars.Get("foVal");
            if (r != null) r.Val = VanillaFov;
            try { GsAutoSave.Mark(); } catch { }
            var w = GsWindow.Instance;
            if (w != null && w.Visible) { try { w.RebuildAll(); } catch { } }
            try { GsNotify.Toast(GsI18n.IsZh ? "视野已恢复 75" : "Field of view reset to 75"); } catch { }
        }

        static bool IsAiming()
        {
            var me = Me();
            if (me == null) return false;
            try
            {
                var pwa = me.ProceduralWeaponAnimation;
                return pwa != null && pwa.IsAiming;
            }
            catch { return false; }
        }

        /// <summary>每 2 秒一行诊断日志：看 FOV 有没有被游戏盖掉、策略换没换成</summary>
        static void DiagTick(bool fovOn, bool tpOn, float fovBefore, float fovAfter)
        {
            if (!fovOn && !tpOn) return;
            float now = Time.unscaledTime;
            if (now < _nextDiag) return;
            _nextDiag = now + 2f;
            try
            {
                string pwaInfo = "?";
                string bodyInfo = "body=?";
                var me = Me();
                if (me != null)
                {
                    var pwa = me.ProceduralWeaponAnimation;
                    if (pwa != null) pwaInfo = StratName(pwa) + "/pov=" + pwa.PointOfView + "/aim=" + pwa.IsAiming;
                    bodyInfo = BodyDiag(me);
                }
                Debug.Log(string.Format(
                    "[Gamesense] 视觉诊断 fovOn={0} fovVal={1:0.#} fovBefore={2:0.#} fovAfter={3:0.#} preCullFov={4:0.#} tp={5} strat={6} {7}",
                    fovOn, FovVal, fovBefore, fovAfter, GsTpCamera.LastPreCullFov, tpOn, pwaInfo, bodyInfo));
            }
            catch { }
            _updCalls = 0;
        }

        /// <summary>身体渲染诊断：各皮肤部件的显示状态 / 渲染器开了几个 / 每周期 UpdatePlayerRenders 调用次数</summary>
        static string BodyDiag(Player me)
        {
            try
            {
                var body = me != null ? me.PlayerBody : null;
                if (body == null) return "body=null";
                var sb = new System.Text.StringBuilder(160);
                sb.Append("bodyPov=").Append(body.PointOfView != null ? body.PointOfView.Value.ToString() : "null");
                sb.Append(" bodyVis=").Append(body.IsVisible());
                sb.Append(" updCalls=").Append(_updCalls);
                sb.Append(" switched=").Append(_bodySwitched);
                var skins = body.BodySkins;
                if (skins != null)
                {
                    foreach (var kv in skins)
                    {
                        var s = kv.Value;
                        sb.Append(' ').Append(kv.Key).Append('=');
                        if (s == null) { sb.Append("null"); continue; }
                        bool vis = false;
                        try { vis = s.IsVisible(); } catch { }
                        sb.Append(vis ? "vis" : "hid");
                        int tot = 0, en = 0, force = 0;
                        try
                        {
                            var enu = s.GetRenderers();
                            if (enu != null)
                            {
                                foreach (var r in enu)
                                {
                                    if (r == null) continue;
                                    tot++;
                                    if (r.enabled) en++;
                                    try { if (r.forceRenderingOff) force++; } catch { }
                                }
                            }
                        }
                        catch { }
                        sb.Append('/').Append(en).Append('/').Append(tot);
                        if (force > 0) sb.Append("/fr").Append(force);
                    }
                }
                return sb.ToString();
            }
            catch (Exception e) { return "bodyDiagErr:" + e.Message; }
        }

        /// <summary>
        /// 强制身体皮肤用 LOD0（拉远到 4m 时游戏会按距离换低模/糊贴图）。
        /// 2026-12-18 晚改为每帧轻量盯指针：换了玩家清空记录；某个部件（Feet/Body/Head/Hands）
        /// 的 LoddedSkin 实例换了（换甲、换裤子、身体重建）就对新实例补调一次 UseFirstLodAtEveryDistance。
        /// </summary>
        static void ForceSkinLod(Player me)
        {
            if (me == null) return;
            if (_lodMe != me)
            {
                _lodMe = me;
                _lodSeen.Clear();
                _legStructLast = "";
                _legHidSince = -1f;
                _legHidLogged = false;
                _feetHealCount = 0;
            }
            try
            {
                var body = me.PlayerBody;
                if (body == null) return;
                var skins = body.BodySkins;
                if (skins == null) return;
                int added = 0;
                string addedParts = "";
                foreach (var kv in skins)
                {
                    var s = kv.Value;
                    if (s == null) continue;
                    int key = (int)kv.Key;
                    IntPtr ptr = s.Pointer;
                    IntPtr old;
                    if (_lodSeen.TryGetValue(key, out old) && old == ptr) continue;
                    _lodSeen[key] = ptr;
                    s.UseFirstLodAtEveryDistance();
                    added++;
                    addedParts += (addedParts.Length > 0 ? "," : "") + kv.Key;
                }
                if (added > 0)
                    Debug.Log("[Gamesense] 视觉：身体皮肤启用首级 LOD（" + added + " 个：" + addedParts + "）");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 视觉：强制首级 LOD 失败：" + e.Message);
            }
        }

        /// <summary>
        /// 腿部（Feet 部件）渲染监视 + 自愈：
        /// 1) 结构状态（enabled/activeInHierarchy/forceRenderingOff/updateWhenOffscreen/mesh/layer）变化 → 打日志；
        /// 2) 渲染器开着但 isVisible 连续 0.8s 为 false → 打日志（被剔除/没画出来）；
        /// 3) 如果部件被游戏关掉了（enabled 数 < 总数），调用 UpdatePlayerRenders(ThirdPerson) 再切回来。
        /// </summary>
        static void BodyWatch(Player me)
        {
            try
            {
                var body = me.PlayerBody;
                if (body == null) return;
                var skins = body.BodySkins;
                if (skins == null) return;
                EFT.Visual.LoddedSkin feet;
                if (!skins.TryGetValue(EBodyModelPart.Feet, out feet) || feet == null) return;

                var sb = new System.Text.StringBuilder(120);
                int tot = 0, en = 0;
                bool anyEnabled = false, anyVis = false;
                try
                {
                    var enu = feet.GetRenderers();
                    if (enu != null)
                    {
                        foreach (var r in enu)
                        {
                            if (r == null) continue;
                            tot++;
                            bool e = false, act = false, fro = false, vis = false;
                            try { e = r.enabled; } catch { }
                            try { act = r.gameObject.activeInHierarchy; } catch { }
                            try { fro = r.forceRenderingOff; } catch { }
                            try { vis = r.isVisible; } catch { }
                            if (e) en++;
                            if (e && act) anyEnabled = true;
                            if (vis) anyVis = true;
                            sb.Append('[').Append(e ? "en" : "--").Append(act ? "/act" : "/OFF")
                              .Append(fro ? "/fro" : "").Append(vis ? "/vis" : "/INV");
                            try
                            {
                                var smr = r.TryCast<SkinnedMeshRenderer>();
                                if (smr != null)
                                {
                                    sb.Append("/uwo=").Append(smr.updateWhenOffscreen ? 1 : 0);
                                    sb.Append("/q=").Append((int)smr.quality);
                                    var mesh = smr.sharedMesh;
                                    sb.Append("/m=").Append(mesh != null ? mesh.GetInstanceID() : 0);
                                }
                            }
                            catch { }
                            try { sb.Append("/lyr=").Append(r.gameObject.layer); } catch { }
                            sb.Append(']');
                        }
                    }
                }
                catch { }
                string sig = "Feet tot=" + tot + " en=" + en + " " + sb;
                if (sig != _legStructLast)
                {
                    _legStructLast = sig;
                    Debug.Log("[Gamesense] 视觉：腿部渲染状态变化 → " + sig);
                }

                if (anyEnabled && !anyVis)
                {
                    if (_legHidSince < 0f) { _legHidSince = Time.unscaledTime; _legHidLogged = false; }
                    else if (!_legHidLogged && Time.unscaledTime - _legHidSince >= 0.8f)
                    {
                        _legHidLogged = true;
                        Debug.Log("[Gamesense] 视觉：腿部渲染器开着但 isVisible=false 已 "
                            + (Time.unscaledTime - _legHidSince).ToString("0.0") + "s → " + sig);
                    }
                }
                else { _legHidSince = -1f; _legHidLogged = false; }

                // 自愈：游戏把 Feet 的渲染器关掉了（比如它自己又调了一次 UpdatePlayerRenders(FirstPerson)）
                if (tot > 0 && en < tot && Time.unscaledTime >= _nextFeetHeal)
                {
                    _nextFeetHeal = Time.unscaledTime + 0.5f;
                    _feetHealCount++;
                    sb.Append(" heal#").Append(_feetHealCount);
                    Debug.Log("[Gamesense] 视觉：腿部渲染器被关了（" + en + "/" + tot + "）→ 重调 UpdatePlayerRenders(ThirdPerson) " + sig);
                    try { body.UpdatePlayerRenders(EPointOfView.ThirdPerson, me.Profile.Info.Side); _updCalls++; } catch { }
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- 第三人称

        static void UpdateTp()
        {
            var me = Me();
            if (!TpOn || me == null)
            {
                DisableTp();
                return;
            }

            var cam = Cam();
            if (cam == null) return;

            EnsureHook(cam, me);

            _tp.Target = me;
            _tp.Dist = TpDist;
            _tp.Height = TpHeight;
            _tp.TpOn = true;

            SetAnimThird(me, true);
            SetStrategyThird(me);
            ForceSkinLod(me);
            BodyWatch(me);

            // 游戏自己（换枪 / 重新初始化角色 / 收背包）偶尔会把身体渲染重置回第一人称，
            // 这里每帧轻量对一眼，被重置了就再切回来，不然会出现"身体突然没了只剩手臂"。
            if (_bodySwitched)
            {
                try
                {
                    var body = me.PlayerBody;
                    if (body != null && body.PointOfView != null && body.PointOfView.Value != EPointOfView.ThirdPerson)
                    {
                        body.UpdatePlayerRenders(EPointOfView.ThirdPerson, me.Profile.Info.Side);
                        _updCalls++;
                    }
                }
                catch { }
            }
        }

        static void DisableTp()
        {
            if (_tp != null && _tp.TpOn)
            {
                _tp.TpOn = false;
                try { _tp.RestoreNow(); } catch { }
            }
            if (_animThird) SetAnimThird(_animMe, false);
            _animThird = false;
            RestoreStrategy();
        }

        static void SetAnimThird(Player me, bool v)
        {
            if (me == null) return;
            if (_animMe == me && _animThird == v) return;

            try
            {
                var anim = me.PlayerAnimator;
                if (anim != null) anim.SetIsThirdPerson(v);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 视觉：第三人称骨架切换失败：" + e.Message);
            }

            // 身体渲染：第一人称下游戏只画 Hand（手臂），Body / Feet / Head 这几块是被裁掉的。
            // 只调 SetIsThirdPerson（只改 Animator 参数）拉远后只看得到手臂、身体是空的；
            // UpdatePlayerRenders 才是游戏自己换视角时切渲染集合的入口（观战 / 自由相机 / 换 POV）。
            try
            {
                var body = me.PlayerBody;
                if (body != null)
                {
                    body.UpdatePlayerRenders(
                        v ? EPointOfView.ThirdPerson : EPointOfView.FirstPerson,
                        me.Profile.Info.Side);
                    _bodySwitched = v;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 视觉：身体渲染切换失败：" + e.Message);
            }

            _animMe = me;
            _animThird = v;
        }

        // ---------------------------------------------------------------- v2：PWA 策略

        /// <summary>把本地玩家的 PWA 换成游戏自己的 ThirdPersonStrategy；失败只记一次日志</summary>
        static void SetStrategyThird(Player me)
        {
            if (me == null || (_stratSwapped && _stratMe == me)) return;
            try
            {
                var pwa = me.ProceduralWeaponAnimation;
                if (pwa == null) return;

                _stratMe = me;
                _origStrategy = null;
                try { _origStrategy = pwa._strategy; } catch { }

                try { if (pwa.PointOfView != EPointOfView.ThirdPerson) pwa.PointOfView = EPointOfView.ThirdPerson; }
                catch (Exception e1) { LogStratErr("PointOfView=ThirdPerson 失败：" + e1.Message); }

                if (!IsThirdStrategy(pwa))
                {
                    try { pwa.SetStrategy(EPointOfView.ThirdPerson); }
                    catch (Exception e2) { LogStratErr("SetStrategy(POV) 失败：" + e2.Message); }
                }
                if (!IsThirdStrategy(pwa))
                {
                    try { pwa.SetStrategy(new ThirdPersonStrategy()); }
                    catch (Exception e3) { LogStratErr("new ThirdPersonStrategy 失败：" + e3.Message); }
                }

                _stratSwapped = true;
                Debug.Log("[Gamesense] 视觉 v2：PWA 策略 -> " + StratName(pwa) + " / pov=" + pwa.PointOfView);
            }
            catch (Exception e)
            {
                LogStratErr("切换异常：" + e.Message);
            }
        }

        static void RestoreStrategy()
        {
            if (!_stratSwapped) return;
            _stratSwapped = false;

            var me = _stratMe;
            var orig = _origStrategy;
            _stratMe = null;
            _origStrategy = null;
            if (me == null) return;

            try
            {
                var pwa = me.ProceduralWeaponAnimation;
                if (pwa == null) return;
                if (orig != null) pwa.SetStrategy(orig);
                else pwa.SetStrategy(EPointOfView.FirstPerson);
                try { pwa.PointOfView = EPointOfView.FirstPerson; } catch { }
                Debug.Log("[Gamesense] 视觉 v2：PWA 策略已还原 -> " + StratName(pwa));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 视觉 v2：还原 PWA 策略失败：" + e.Message);
            }
        }

        static void LogStratErr(string msg)
        {
            if (_stratErrLogged) return;
            _stratErrLogged = true;
            Debug.LogWarning("[Gamesense] 视觉 v2 策略切换：" + msg);
        }

        static bool IsThirdStrategy(ProceduralWeaponAnimation pwa)
        {
            return StratName(pwa) == "ThirdPersonStrategy";
        }

        static string StratName(ProceduralWeaponAnimation pwa)
        {
            try
            {
                var s = pwa._strategy;
                return s == null ? "null" : s.GetType().Name;
            }
            catch { return "?"; }
        }

        // ---------------------------------------------------------------- 按键

        static void EnsureBinds()
        {
            if (_bindReady) return;
            _bindReady = true;
            try
            {
                var list = GsKeybinds.Binds;
                bool zh = GsI18n.IsZh;
                string name = zh ? "视觉：第三人称开关" : "Visual: Third Person Toggle";
                bool found = false;
                for (int i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b == null || b.FuncKey != "tpToggle") continue;
                    b.FuncName = name;
                    b.Path = "Visual / Third Person";
                    found = true;
                    break;
                }
                if (!found)
                {
                    list.Add(new KbBind
                    {
                        FuncKey = "tpToggle",
                        FuncName = name,
                        Path = "Visual / Third Person",
                        Key = "",
                        Code = KeyCode.None,
                        Hold = false,
                        Show = true,
                        NewVal = true,
                        Kind = RowKind.Act,
                        ValText = ""
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 视觉默认快捷键初始化失败：" + e.Message);
            }
        }

        static void PollTpKey()
        {
            bool blocked = GsKeybinds.IsOpen || GsCtxMenu.IsOpen || GsSplash.IsPlaying;
            var wnd = GsWindow.Instance;
            if (wnd != null && wnd.Visible) blocked = true;
            if (blocked) return;

            if (!KeyDown("tpToggle")) return;

            var r = GsVars.Get("tpOn");
            if (r == null) return;
            r.On = !r.On;
            try { GsAutoSave.Mark(); } catch { }
            if (wnd != null && wnd.Visible) { try { wnd.RebuildAll(); } catch { } }
            try
            {
                bool now = r.On;
                GsNotify.Toast(GsI18n.IsZh
                    ? (now ? "第三人称：开" : "第三人称：关")
                    : (now ? "Third person: on" : "Third person: off"));
            }
            catch { }
        }

        static bool KeyDown(string funcKey)
        {
            try
            {
                var list = GsKeybinds.Binds;
                for (int i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b == null || b.FuncKey != funcKey) continue;
                    var kc = b.Code != KeyCode.None ? b.Code : GsHotkeys.ParseKey(b.Key);
                    if (kc == KeyCode.None) return false;
                    return Input.GetKeyDown(kc);
                }
            }
            catch { }
            return false;
        }

        // ---------------------------------------------------------------- 公共取值

        static Player Me()
        {
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                return gw != null ? gw.MainPlayer : null;
            }
            catch { return null; }
        }

        /// <summary>主相机；每帧最多查一次（Camera.main 内部要按 tag 扫场景）</summary>
        static Camera Cam()
        {
            if (_camFrame == Time.frameCount && _cam != null) return _cam;
            _camFrame = Time.frameCount;
            try { _cam = Camera.main; } catch { _cam = null; }
            return _cam;
        }
    }

    /// <summary>
    /// 挂在主相机上的取景器：
    ///   OnPreCull  —— 渲染前最后一道：先压 FOV，再挪第三人称相机（OnPreCull 挪、OnPostRender 还原，
    ///                 保证游戏自己写的眼位不被污染）；
    ///   OnPostRender —— 还原相机位置。
    /// </summary>
    public class GsTpCamera : MonoBehaviour
    {
        public Player Target;
        public float Dist = 2.5f;
        public float Height = 0.25f;
        public bool TpOn;
        public bool FovOn;
        public float Fov = 75f;

        /// <summary>最近一次 OnPreCull 里写下去的 FOV（诊断日志用）</summary>
        public static float LastPreCullFov = -1f;

        Vector3 _pos;
        Quaternion _rot;
        Vector3 _movedPos;
        bool _moved;
        Camera _cam;
        static int _mask = int.MinValue;
        static readonly RaycastHit[] _hits = new RaycastHit[24];

        Camera CamRef()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            return _cam;
        }

        bool Aiming()
        {
            try
            {
                var pwa = Target != null ? Target.ProceduralWeaponAnimation : null;
                return pwa != null && pwa.IsAiming;
            }
            catch { return false; }
        }

        /// <summary>
        /// 把相机挪到第三人称位置。两个入口：LateUpdate 里（ESP 投影要用）、OnPreCull（最后兜底）。
        /// 同一帧重复调不会叠加位移：位置没被动过就直接返回。
        /// </summary>
        public void ApplyNow()
        {
            if (!TpOn || Target == null) return;
            var cam = CamRef();
            if (cam == null || !cam.enabled) return;

            // 开镜时让位给游戏：瞄具、弹道都按第一人称算
            if (Aiming())
            {
                RestoreNow();
                return;
            }

            // 这一帧已经挪过、而且没被游戏改回去，就不再动
            if (_moved && (transform.position - _movedPos).sqrMagnitude < 0.0004f) return;

            // 眼位以当前相机位置为准（游戏每帧都会把它写到眼睛上）
            _pos = transform.position;
            _rot = transform.rotation;
            _moved = false;

            Vector3 back = -(_rot * Vector3.forward) * Dist + Vector3.up * Height;
            Vector3 want = _pos + back;
            Vector3 dir = want - _pos;
            float len = dir.magnitude;
            if (len > 0.01f)
            {
                if (_mask == int.MinValue) BuildMask();
                Vector3 nd = dir / len;
                float stop = len;

                int n = 0;
                try { n = Physics.SphereCastNonAlloc(_pos, 0.2f, nd, _hits, len, _mask, QueryTriggerInteraction.Ignore); }
                catch { n = 0; }

                Transform myRoot = MyRoot();
                for (int i = 0; i < n; i++)
                {
                    var hit = _hits[i];
                    var col = hit.collider;
                    if (col == null) continue;
                    // 自己的头 / 护甲 / 背包 / 手里的武器都挂在玩家根节点下面，不能拿它们当墙
                    if (IsUnder(col.transform, myRoot)) continue;
                    if (hit.distance < stop) stop = hit.distance;
                }

                if (stop < len) want = _pos + nd * Mathf.Max(0.3f, stop - 0.15f);
            }

            transform.position = want;
            transform.rotation = _rot;
            _movedPos = want;
            _moved = true;
        }

        void OnPreCull()
        {
            try
            {
                // FOV 放这里：游戏的相机管理在 LateUpdate 更后面还会重写 fieldOfView，
                // 渲染前这一写才真正生效（第三人称下 FOV 调不了就是被盖掉了）。
                if (FovOn && !Aiming())
                {
                    var c = CamRef();
                    if (c != null)
                    {
                        if (Mathf.Abs(c.fieldOfView - Fov) > 0.01f) c.fieldOfView = Fov;
                        LastPreCullFov = c.fieldOfView;
                    }
                }
                if (TpOn) ApplyNow();
            }
            catch { }
        }

        void OnPostRender()
        {
            try { RestoreNow(); } catch { }
        }

        /// <summary>关掉功能时立刻回到游戏给的位置，不用等下一帧</summary>
        public void RestoreNow()
        {
            if (!_moved) return;
            transform.position = _pos;
            transform.rotation = _rot;
            _moved = false;
        }

        Transform MyRoot()
        {
            try { return Target.transform.root; }
            catch { }
            try { return Target.Transform.Original.root; }
            catch { return null; }
        }

        static bool IsUnder(Transform t, Transform root)
        {
            if (t == null || root == null) return false;
            for (int i = 0; i < 16 && t != null; i++)
            {
                if (t == root) return true;
                t = t.parent;
            }
            return false;
        }

        /// <summary>遮挡检测的层掩码：地面墙壁要挡，Named 的 Player / 透明特效层再排一道</summary>
        static void BuildMask()
        {
            int m = Physics.DefaultRaycastLayers;   // 已排除 IgnoreRaycast
            int pl = LayerMask.NameToLayer("Player");
            if (pl >= 0) m &= ~(1 << pl);
            int tr = LayerMask.NameToLayer("TransparentFX");
            if (tr >= 0) m &= ~(1 << tr);
            _mask = m;
        }
    }
}
#endif