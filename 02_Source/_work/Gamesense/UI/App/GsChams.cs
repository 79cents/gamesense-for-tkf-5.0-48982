// GsChams.cs — ESP v3 人物/尸体模型上色
// 自定义双通道 Shader（GsChams.shader，打包为 AssetBundle 放在插件 shaders/ 目录）：
//   Pass1 隐藏描边 / Pass2 隐藏填充（ZTest Always，隔墙透出 HiddenColor）
//   Pass3 可见描边 / Pass4 可见填充（ZTest LEqual，无遮挡像素显示 VisibleColor）
// 支持：默认 / 边缘光 / 边缘高亮 / 边缘脉冲，亮度、填充、描边、脉冲速度
// 活人和尸体各有独立的可见/不可见颜色；样式/亮度/填充/描边共用同一套参数
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsChams
    {
        public static void Init() { }
        public static void Tick(float dt) { }
        public static Shader GetShader() { return null; }
        public static Shader GetBundleShader(string exactName) { return null; }
    }
}
#else
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Comfort.Common;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsChams
    {
        const float ScanInterval = 0.1f;
        static Shader _shader;
        static Material _matAlive, _matCorpse;
        static bool _shaderWarned;
        static AssetBundle _bundle;
        static AssetBundleCreateRequest _bundleReq;
        static bool _bundleStarted;
        static float _nextScan;
        static bool _lastWantAlive, _lastWantCorpse, _lastWantValid;
        static readonly List<Shader> _bundleShaders = new List<Shader>(4);
        static bool _bundleAssetsScanned;

        struct ChamCfg
        {
            public Color Vis, Hid;
            public float Style, Bright, Fill, Outline, Pulse;
            public bool NoOccl;
            public bool ShowVis, ShowHid;   // 墙外可见 / 墙后不可见 两个通道独立开关
        }

        static ChamCfg _lastAlive, _lastCorpse;
        static bool _cfgValid;

        class Entry
        {
            public Renderer Renderer;
            public Material[] OrigMats;
            public bool Corpse;
            public SkinnedMeshRenderer Overlay;   // 仅隐藏通道时挂的叠加层（不替换原材质）
            public bool OverlayMode;
        }

        static readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        // 每个 PlayerBody 的骨骼网格渲染器只找一次，避免 20Hz 全量 GetComponentsInChildren 分配数组
        class BodyRenderers { public SkinnedMeshRenderer[] Smrs; }
        static readonly Dictionary<int, BodyRenderers> _bodyRenderers = new Dictionary<int, BodyRenderers>(64);
        static readonly List<int> _deadTmp = new List<int>();
        static readonly HashSet<int> _seen = new HashSet<int>();

        public static void Init()
        {
            // 启动时就异步加载 shader bundle，进战局开上色无需等待加载
            try { EnsureBundle(); } catch { }
        }

        static Material EnsureMat(ref Material slot, Shader shader)
        {
            if (slot != null) return slot;
            if (shader == null) return null;
            try { slot = new Material(shader); } catch { slot = null; }
            if (slot != null)
            {
                try { slot.hideFlags = HideFlags.HideAndDontSave; } catch { }
                // 明确排在透明队列后段：世界空间骨骼(3030)排在 Chams 之后，避免骨骼被透明身体颜色盖住
                try { slot.renderQueue = 3020; } catch { }
            }
            return slot;
        }

        /// <summary>活人是否正走透明 Chams 壳体（ShowVis 打开、材质已替换）。
        /// 只有这种状态下内部骨骼才能透过身体显示并被身体颜色包裹；否则骨骼回退 UI 覆盖层。</summary>
        public static bool AliveTransparentShell
        {
            get
            {
                try
                {
                    if (!_lastWantValid || !_lastWantAlive || !_cfgValid) return false;
                    if (!_lastAlive.ShowVis) return false;
                    return GetShader() != null;
                }
                catch { return false; }
            }
        }

        static void LoadBundleAssets(AssetBundle b)
        {
            if (b == null || _bundleAssetsScanned) return;
            _bundleAssetsScanned = true;
            try
            {
                // 此 48982 的 AssetBundle.LoadAllAssets 走 NativeDirectCallPtr，可用；
                // 不可用的只有同步 LoadFromFile（ICall 未解析），所以统一走异步文件加载。
                var assets = b.LoadAllAssets();
                if (assets != null)
                {
                    for (int i = 0; i < assets.Length; i++)
                    {
                        var o = assets[i];
                        if (o == null) continue;
                        var s = o.TryCast<Shader>();
                        if (s != null) _bundleShaders.Add(s);
                    }
                }
                Debug.Log("[Gamesense] Shader bundle 已加载：" + _bundleShaders.Count + " 个 Shader"
                          + (_bundleShaders.Count > 0 ? "（" + _bundleShaders[0].name + (_bundleShaders.Count > 1 ? "、" + _bundleShaders[1].name : "") + "）" : ""));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 读取 bundle 资产异常：" + e.Message);
            }
        }

        static Shader FindBundleShader(string name)
        {
            for (int i = 0; i < _bundleShaders.Count; i++)
                if (_bundleShaders[i] != null && _bundleShaders[i].name == name) return _bundleShaders[i];
            return null;
        }

        /// <summary>人物/尸体上色用的主 Shader（加载完成前返回 null，调用方下一帧会自动再取）。</summary>
        public static Shader GetShader()
        {
            if (_shader != null) return _shader;
            var b = EnsureBundle();
            if (b == null) return null;
            LoadBundleAssets(b);
            _shader = FindBundleShader("Gamesense/Chams");
            if (_shader == null && _bundleShaders.Count > 0) _shader = _bundleShaders[0];
            if (_shader == null && !_shaderWarned)
            {
                _shaderWarned = true;
                Debug.LogWarning("[Gamesense] 模型上色：bundle 里没有 Gamesense/Chams Shader");
            }
            return _shader;
        }

        /// <summary>从同一个 shader bundle 里按名取 Shader（给其他模块复用，避免重复加载）。</summary>
        public static Shader GetBundleShader(string exactName)
        {
            var b = EnsureBundle();
            if (b == null) return null;
            LoadBundleAssets(b);
            return FindBundleShader(exactName);
        }

        static AssetBundle EnsureBundle()
        {
            if (_bundle != null) return _bundle;
            if (_bundleReq != null)
            {
                bool done = false;
                try { done = _bundleReq.isDone; } catch { done = false; }
                if (!done) return null;
                try { _bundle = _bundleReq.assetBundle; }
                catch (Exception e) { Debug.LogWarning("[Gamesense] 读取异步 bundle 异常：" + e.Message); }
                _bundleReq = null;
                if (_bundle == null) Debug.LogWarning("[Gamesense] AssetBundle.LoadFromFileAsync 返回 null（引擎版本不匹配或文件损坏）");
                return _bundle;
            }
            if (_bundleStarted) return null;
            _bundleStarted = true;
            string path = FindBundlePath();
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("[Gamesense] 找不到 shaders/gamesense_chams.bundle（请随插件目录一起放置）");
                return null;
            }
            try
            {
                _bundleReq = AssetBundle.LoadFromFileAsync(path);
                if (_bundleReq == null)
                {
                    Debug.LogWarning("[Gamesense] AssetBundle 异步加载启动失败 " + path);
                    return null;
                }
            }
            catch (Exception e)
            {
                _bundleReq = null;
                Debug.LogWarning("[Gamesense] 启动 bundle 异步加载异常：" + e.Message);
            }
            return null;
        }

        static string FindBundlePath()
        {
            var list = new List<string>(4);
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    string dir = Path.GetDirectoryName(loc);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        list.Add(Path.Combine(dir, "shaders", "gamesense_chams.bundle"));
                        list.Add(Path.Combine(dir, "gamesense_chams.bundle"));
                    }
                }
            }
            catch { }
            try
            {
                string baseDir = AppContext.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir))
                {
                    list.Add(Path.Combine(baseDir, "BepInEx", "plugins", "Gamesense", "shaders", "gamesense_chams.bundle"));
                    list.Add(Path.Combine(baseDir, "BepInEx", "plugins", "Gamesense", "gamesense_chams.bundle"));
                }
            }
            catch { }
            for (int i = 0; i < list.Count; i++)
            {
                try { if (File.Exists(list[i])) return list[i]; } catch { }
            }
            return null;
        }

        static Color ParseCol(string key, string defHex)
        {
            try
            {
                string s = GsVars.Col(key, defHex);
                if (!string.IsNullOrEmpty(s))
                {
                    if (s[0] != '#') s = "#" + s;
                    Color c;
                    if (ColorUtility.TryParseHtmlString(s, out c)) return c;
                }
            }
            catch { }
            Color d;
            if (ColorUtility.TryParseHtmlString(defHex, out d)) return d;
            return Color.white;
        }

        static ChamCfg ReadCfg()
        {
            var c = new ChamCfg();
            c.Vis = ParseCol("chVisColor", "#4DA3FF");
            c.Hid = ParseCol("chHidColor", "#B14DFF");
            try { c.Style = Mathf.Clamp(GsVars.I("chStyle", 2), 0, 3); } catch { c.Style = 2f; }
            try { c.Bright = Mathf.Clamp(GsVars.F("chBright", 120f) / 100f, 0.05f, 3.0f); } catch { c.Bright = 1.2f; }
            try { c.Fill = Mathf.Clamp01(GsVars.F("chFill", 85f) / 100f); } catch { c.Fill = 0.85f; }
            try { c.Outline = Mathf.Clamp01(GsVars.F("chOutline", 45f) / 100f) * 0.016f; } catch { c.Outline = 0.0072f; }
            try { c.Pulse = Mathf.Clamp(GsVars.F("chPulse", 3f), 0.5f, 10f); } catch { c.Pulse = 3f; }
            try { c.NoOccl = GsVars.B("chNoOccl", false); } catch { c.NoOccl = false; }
            try { c.ShowVis = GsVars.B("chShowVis", true); } catch { c.ShowVis = true; }
            try { c.ShowHid = GsVars.B("chShowHid", true); } catch { c.ShowHid = true; }
            if (c.NoOccl) c.Hid = c.Vis;
            return c;
        }

        static ChamCfg ReadCorpseCfg(ChamCfg baseCfg)
        {
            var c = baseCfg;
            c.Vis = ParseCol("crVisColor", "#FF6A3D");
            c.Hid = ParseCol("crHidColor", "#FFD24D");
            try { c.Style = Mathf.Clamp(GsVars.I("crStyle", 2), 0, 3); } catch { c.Style = 2f; }
            try { c.Bright = Mathf.Clamp(GsVars.F("crBright", 120f) / 100f, 0.05f, 3.0f); } catch { c.Bright = 1.2f; }
            try { c.Fill = Mathf.Clamp01(GsVars.F("crFill", 78f) / 100f); } catch { c.Fill = 0.78f; }
            try { c.Outline = Mathf.Clamp01(GsVars.F("crOutline", 40f) / 100f) * 0.016f; } catch { c.Outline = 0.0064f; }
            try { c.Pulse = Mathf.Clamp(GsVars.F("crPulse", 3f), 0.5f, 10f); } catch { c.Pulse = 3f; }
            try { c.NoOccl = GsVars.B("crNoOccl", false); } catch { c.NoOccl = false; }
            try { c.ShowVis = GsVars.B("crShowVis", true); } catch { c.ShowVis = true; }
            try { c.ShowHid = GsVars.B("crShowHid", true); } catch { c.ShowHid = true; }
            if (c.NoOccl) c.Hid = c.Vis;
            return c;
        }

        static bool SameCfg(ChamCfg a, ChamCfg b)
        {
            return a.Vis == b.Vis && a.Hid == b.Hid &&
                   Mathf.Abs(a.Style - b.Style) < 0.001f &&
                   Mathf.Abs(a.Bright - b.Bright) < 0.001f &&
                   Mathf.Abs(a.Fill - b.Fill) < 0.001f &&
                   Mathf.Abs(a.Outline - b.Outline) < 0.00001f &&
                   Mathf.Abs(a.Pulse - b.Pulse) < 0.001f &&
                   a.ShowVis == b.ShowVis && a.ShowHid == b.ShowHid;
        }

        public static void Tick(float dt)
        {
            bool aliveOn = false, corpseOn = false;
            try { aliveOn = GsVars.B("eChams", false); } catch { }
            try { corpseOn = GsVars.B("eCorpseChams", false); } catch { }

            ChamCfg cfgA = ReadCfg();
            ChamCfg cfgC = ReadCorpseCfg(cfgA);
            // 两个通道都关掉时等价于这一类上色关闭，恢复原材质
            if (aliveOn && !cfgA.ShowVis && !cfgA.ShowHid) aliveOn = false;
            if (corpseOn && !cfgC.ShowVis && !cfgC.ShowHid) corpseOn = false;

            bool want = GsWorld.InRaid && (aliveOn || corpseOn);
            if (!want)
            {
                if (_entries.Count > 0) RestoreAll();
                _lastWantValid = false;
                _cfgValid = false;
                return;
            }

            bool cfgChanged = !_cfgValid || !SameCfg(cfgA, _lastAlive) || !SameCfg(cfgC, _lastCorpse);
            // ShowVis 决定用“换材质”还是“保留原模型+隐藏通道叠加层”，变化时重建条目
            bool modeChanged = _cfgValid &&
                (_lastAlive.ShowVis != cfgA.ShowVis || _lastCorpse.ShowVis != cfgC.ShowVis);
            if (cfgChanged)
            {
                _lastAlive = cfgA; _lastCorpse = cfgC; _cfgValid = true;
                if (_entries.Count > 0) ApplyAll(cfgA, cfgC);
            }
            if (modeChanged)
            {
                RestoreAll();
                _nextScan = 0f;
            }

            bool toggleChanged = !_lastWantValid || aliveOn != _lastWantAlive || corpseOn != _lastWantCorpse;
            _lastWantValid = true; _lastWantAlive = aliveOn; _lastWantCorpse = corpseOn;
            if (toggleChanged)
            {
                // 开关刚变化时强制立刻扫描/恢复，不用等 0.45s
                _nextScan = 0f;
                if (!aliveOn) RestoreCategory(false);
                if (!corpseOn) RestoreCategory(true);
            }

            if (Time.unscaledTime < _nextScan) return;
            _nextScan = Time.unscaledTime + ScanInterval;
            ScanAndApply(aliveOn, corpseOn, cfgA, cfgC);
        }

        static void RestoreCategory(bool corpse)
        {
            // 简单稳妥：关闭某一类时立刻把那一类的渲染器恢复，避免延迟 0.45s 残留。
            _deadTmp.Clear();
            foreach (var kv in _entries)
            {
                if (kv.Value != null && kv.Value.Corpse == corpse) _deadTmp.Add(kv.Key);
            }
            for (int i = 0; i < _deadTmp.Count; i++)
            {
                Entry dead;
                if (_entries.TryGetValue(_deadTmp[i], out dead) && dead != null) RestoreEntry(dead);
                _entries.Remove(_deadTmp[i]);
            }
        }

        static void ScanAndApply(bool aliveOn, bool corpseOn, ChamCfg cfgA, ChamCfg cfgC)
        {
            var shader = GetShader();
            if (shader == null) return;
            var matA = EnsureMat(ref _matAlive, shader);
            var matC = EnsureMat(ref _matCorpse, shader);
            if (matA != null) SetMatProps(matA, cfgA);
            if (matC != null) SetMatProps(matC, cfgC);

            _seen.Clear();
            var seen = _seen;
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) { _bodyRenderers.Clear(); return; }

            // 只开隐藏通道：保留原模型（墙外正常显示原皮肤），额外叠一层只画隐藏通道的 Chams
            bool aliveOverlay = !cfgA.ShowVis && cfgA.ShowHid;
            bool corpseOverlay = !cfgC.ShowVis && cfgC.ShowHid;

            if (aliveOn)
            {
                try
                {
                    var reg = gw.RegisteredPlayers;
                    if (reg != null)
                    {
                        int n = reg.Count;
                        for (int i = 0; i < n; i++)
                        {
                            Player p = null;
                            try { p = reg[i].TryCast<Player>(); } catch { }
                            if (p == null) continue;
                            bool isMe = false;
                            try { isMe = p.IsYourPlayer; } catch { }
                            if (isMe) continue;
                            bool alive = false;
                            try { alive = p.HealthController != null && p.HealthController.IsAlive; } catch { }
                            if (!alive) continue;
                            PlayerBody body = null;
                            try { body = p.PlayerBody; } catch { }
                            if (body == null) continue;
                            ScanBodyRenderers(body, matA, false, seen, aliveOverlay);
                        }
                    }
                }
                catch (Exception e) { Debug.LogWarning("[Gamesense] 模型上色扫描玩家异常 " + e.Message); }
            }

            if (corpseOn)
            {
                try
                {
                    var cm = GsWorld.CorpseMarks;
                    for (int i = 0; i < cm.Count; i++)
                    {
                        var body = cm[i].Body;
                        if (body == null) continue;
                        ScanBodyRenderers(body, matC, true, seen, corpseOverlay);
                    }
                }
                catch (Exception e) { Debug.LogWarning("[Gamesense] 模型上色扫描尸体异常 " + e.Message); }
            }

            // 清理已销毁或本帧未扫到（已死亡/离开/开关关闭）的对象，恢复原 shader
            _deadTmp.Clear();
            foreach (var kv in _entries)
            {
                if (kv.Value == null || kv.Value.Renderer == null || !seen.Contains(kv.Key)) _deadTmp.Add(kv.Key);
            }
            for (int i = 0; i < _deadTmp.Count; i++)
            {
                Entry dead;
                if (_entries.TryGetValue(_deadTmp[i], out dead) && dead != null) RestoreEntry(dead);
                _entries.Remove(_deadTmp[i]);
            }
        }

        static void ScanBodyRenderers(PlayerBody body, Material chamMat, bool corpse, HashSet<int> seen, bool overlayMode)
        {
            if (chamMat == null) return;
            var gameObj = body.gameObject;
            if (gameObj == null) return;
            int bodyId = 0;
            try { bodyId = body.GetInstanceID(); } catch { }
            BodyRenderers cached = null;
            if (bodyId != 0) _bodyRenderers.TryGetValue(bodyId, out cached);
            SkinnedMeshRenderer[] smrs = cached != null ? cached.Smrs : null;
            // 仅首次遇到该身体、或缓存渲染器已销毁时重新 GetComponentsInChildren
            if (smrs == null || smrs.Length == 0 || smrs[0] == null)
            {
                try { smrs = gameObj.GetComponentsInChildren<SkinnedMeshRenderer>(true); } catch { smrs = null; }
                if (smrs == null) return;
                if (bodyId != 0) _bodyRenderers[bodyId] = new BodyRenderers { Smrs = smrs };
            }
            if (smrs.Length == 0) return;
            for (int i = 0; i < smrs.Length; i++)
            {
                var r = smrs[i];
                if (r == null) continue;
                // 叠加层是挂在原渲染器下的子物体，别重复扫描
                if (r.gameObject.name == "GsChamsOverlay") continue;
                int id = r.GetInstanceID();
                if (!seen.Add(id)) continue;
                Entry old;
                if (_entries.TryGetValue(id, out old))
                {
                    if (old.Renderer != null && old.OverlayMode == overlayMode)
                    {
                        if (old.Corpse != corpse)
                        {
                            old.Corpse = corpse;
                            if (old.Overlay == null)
                                try { old.Renderer.sharedMaterials = new Material[] { chamMat }; } catch { }
                        }
                        if (old.Overlay != null)
                            try { old.Overlay.enabled = r.enabled; } catch { }
                        continue;
                    }
                    if (old.Renderer != null) RestoreEntry(old);
                    _entries.Remove(id);
                }
                var e = overlayMode ? InjectOverlay(r, chamMat, corpse) : Inject(r, chamMat, corpse);
                if (e != null) _entries[id] = e;
            }
        }

        static Entry InjectOverlay(SkinnedMeshRenderer r, Material chamMat, bool corpse)
        {
            GameObject go = null;
            try
            {
                var mesh = r.sharedMesh;
                if (mesh == null) return null;
                go = new GameObject("GsChamsOverlay");
                go.layer = r.gameObject.layer;
                go.transform.SetParent(r.transform, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                var o = go.AddComponent<SkinnedMeshRenderer>();
                o.sharedMesh = mesh;
                try { o.bones = r.bones; } catch { }
                try { o.rootBone = r.rootBone; } catch { }
                try { o.localBounds = r.localBounds; } catch { }
                o.updateWhenOffscreen = true;
                try { o.quality = r.quality; } catch { }
                int n = 1;
                try { var om = r.sharedMaterials; if (om != null && om.Length > 0) n = om.Length; } catch { }
                var arr = new Material[n];
                for (int i = 0; i < n; i++) arr[i] = chamMat;
                o.sharedMaterials = arr;
                try
                {
                    o.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    o.receiveShadows = false;
                    o.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    o.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                }
                catch { }
                o.enabled = r.enabled;
                return new Entry
                {
                    Renderer = r,
                    Corpse = corpse,
                    Overlay = o,
                    OverlayMode = true,
                };
            }
            catch
            {
                if (go != null) { try { UnityEngine.Object.Destroy(go); } catch { } }
                return null;
            }
        }

        static Entry Inject(Renderer r, Material chamMat, bool corpse)
        {
            try
            {
                // 用独立 Chams 材质整体替换 sharedMaterials：不篡改游戏原材质，关闭/离开战局时原样还原
                Material[] orig = r.sharedMaterials;
                if (orig == null || orig.Length == 0) return null;
                if (orig.Length == 1 && orig[0] == chamMat) return null;
                var snap = new Material[orig.Length];
                Array.Copy(orig, snap, orig.Length);
                var e = new Entry
                {
                    Renderer = r,
                    OrigMats = snap,
                    Corpse = corpse,
                };
                r.sharedMaterials = new Material[] { chamMat };
                return e;
            }
            catch { return null; }
        }

        static void SetMatProps(Material m, ChamCfg c)
        {
            if (m == null) return;
            try
            {
                try { m.renderQueue = 3020; } catch { }
                if (m.HasProperty("_VisibleColor")) m.SetColor("_VisibleColor", c.Vis);
                if (m.HasProperty("_HiddenColor")) m.SetColor("_HiddenColor", c.Hid);
                if (m.HasProperty("_Style")) m.SetFloat("_Style", c.Style);
                if (m.HasProperty("_Brightness")) m.SetFloat("_Brightness", c.Bright);
                if (m.HasProperty("_Fill")) m.SetFloat("_Fill", c.Fill);
                if (m.HasProperty("_Outline")) m.SetFloat("_Outline", c.Outline);
                if (m.HasProperty("_PulseSpeed")) m.SetFloat("_PulseSpeed", c.Pulse);
                if (m.HasProperty("_RimPower")) m.SetFloat("_RimPower", 2.2f);
                // 实战不走预览的墙沿平面裁切，靠引擎深度遮挡（ZTest）区分可见/不可见
                if (m.HasProperty("_CutOn")) m.SetFloat("_CutOn", 0f);
                if (m.HasProperty("_ShowVis")) m.SetFloat("_ShowVis", c.ShowVis ? 1f : 0f);
                if (m.HasProperty("_ShowHid")) m.SetFloat("_ShowHid", c.ShowHid ? 1f : 0f);
            }
            catch { }
        }

        static void ApplyAll(ChamCfg cfgA, ChamCfg cfgC)
        {
            if (_matAlive != null) SetMatProps(_matAlive, cfgA);
            if (_matCorpse != null) SetMatProps(_matCorpse, cfgC);
        }

        static void RestoreAll()
        {
            foreach (var kv in _entries)
            {
                if (kv.Value != null) RestoreEntry(kv.Value);
            }
            _entries.Clear();
            _bodyRenderers.Clear();
        }

        static void RestoreEntry(Entry e)
        {
            if (e == null) return;
            if (e.Overlay != null)
            {
                try { if (e.Overlay.gameObject != null) UnityEngine.Object.Destroy(e.Overlay.gameObject); } catch { }
                e.Overlay = null;
                return;
            }
            try
            {
                if (e.Renderer != null && e.OrigMats != null && e.OrigMats.Length > 0)
                    e.Renderer.sharedMaterials = e.OrigMats;
            }
            catch { }
        }
    }
}
#endif