// GsSense.cs — 「感知」脉冲绘制层（移植并适配 SPT-AmandsSense / AmandsSense）
//
// 功能：
//   - 双击/单击触发键（默认 F）从玩家身边向外扩散一圈感知波；
//   - 显示散落物（分类图标 + 中文名 + 重量/数量/耐久等）、容器（含物品数量）、
//     尸体（阵营图标 + 昵称）、撤离点（满足绿/不满足红 + 提示 + 耗时）；
//   - 图标全部来自插件目录 images\*.raw（由原插件 59 张高清 PNG 无损转 RGBA 得到，
//     运行时原生 Texture2D 读取，不嵌入 dll），清单 Items.json 也在插件目录；
//   - 景深脉冲通过 FPS 相机的 PrismEffects 实现，音效读 sounds\Sense.wav 与 SenseRare.wav；
//   - 绘制走 screen-space overlay 画布（sortingOrder 7001，低于菜单 8000）。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsSense
    {
        public static void Init() { }
        public static void Trigger() { }
        public static void Tick(float dt) { }
        public static void Draw() { }
        public static void Install(object harmony) { }
    }
}
#else

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.Interactive;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsSense
    {
        const int Order = 7001;
        const int PoolSize = 192;
        const float FadeSpeed = 2f;

        // ---------- 数据 ----------
        class Entry
        {
            public int Kind;            // 1=物品 2=容器 3=尸体 4=撤离点
            public ObservedLootItem Loot;
            public LootableContainer Cont;
            public DeadInfo Body;
            public ExfiltrationPoint Exfil;
            public Vector3 Pos;
            public float HeightAdd;
            public string Icon = "ObservedLootItem.png";
            public Color Color = Color.white;
            public string Type = "";
            public string Name = "";
            public string Desc = "";
            public float StartAt;
            public float EndAt;
            public float Dist;
            public bool Rare;
            public bool ExfilFlag;
        }

        class DeadInfo
        {
            public Player Player;
            public Vector3 LastPos;
            public string Name = "";
            public string Role = "SCAV";
            public EPlayerSide Side = EPlayerSide.Savage;
            public float DiedAt;
        }

        class UiMark
        {
            public RectTransform Root;
            public CanvasGroup Cg;
            public Image Icon;
            public TextMeshProUGUI Type;
            public TextMeshProUGUI Name;
            public TextMeshProUGUI Desc;
            public bool Active;
        }

        // ---------- 状态 ----------
        static bool _built;
        static Canvas _cv;
        static RectTransform _root;
        static Transform _lightRoot;
        static readonly List<Light> _lightPool = new List<Light>();
        static readonly List<UiMark> _pool = new List<UiMark>(PoolSize);
        static readonly List<Entry> _entries = new List<Entry>(PoolSize);
        static readonly Dictionary<string, DeadInfo> _dead = new Dictionary<string, DeadInfo>();
        static readonly Dictionary<string, Vector3> _aliveSeen = new Dictionary<string, Vector3>();
        static readonly Dictionary<string, Player> _aliveRef = new Dictionary<string, Player>();
        static readonly HashSet<string> _autoOn = new HashSet<string>();   // 切换模式：按下开/再按关的持续触发键

        static GameWorld _world;
        static Camera _cam;
        static float _camNext;
        static float _nextPulseAt = -1f;
        static float _aliveScanNext;
        static float _distTextNext;

        // DOF
        static PrismEffects _prism;
        static bool _dofActive;
        static float _dofWave;
        static bool _savedUseDof;
        static float _savedFocusPoint, _savedFocusDistance, _savedNearFocus, _savedBokeh, _savedRadius;
        static bool _savedDofValid;

        // 资源
        static string _assetDir;
        static bool _iconsIndexed;
        static readonly Dictionary<string, int[]> _iconIndex = new Dictionary<string, int[]>();
        static readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        static bool _itemsLoaded;
        static HashSet<string> _rareItems;
        static HashSet<string> _kappaItems;
        static HashSet<string> _nonFleaExclude;

        static bool B(string k, bool d) => GsVars.B(k, d);
        static float F(string k, float d) => GsVars.F(k, d);
        static int I(string k, int d) => GsVars.I(k, d);

        // ---------- 生命周期 ----------
        public static void Init()
        {
            if (_built) return;
            BuildCanvas();
            _built = true;
            Debug.Log("[Gamesense] 感知画布就绪（order " + Order + "）");
        }

        static void BuildCanvas()
        {
            var go = new GameObject("GsSenseCanvas");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<RectTransform>();

            var cv = go.AddComponent<Canvas>();
            cv.renderMode = RenderMode.ScreenSpaceOverlay;
            cv.sortingOrder = Order;

            var sc = go.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            sc.scaleFactor = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            sc.referencePixelsPerUnit = 100f;

            _cv = cv;
            _root = (RectTransform)go.transform;

            var lgo = new GameObject("GsSenseLights");
            UnityEngine.Object.DontDestroyOnLoad(lgo);
            _lightRoot = lgo.transform;

            for (int i = 0; i < PoolSize; i++) _pool.Add(MakeMark(i));
            Debug.Log("[Gamesense] 感知：图标目录 " + AssetDir());
        }

        static UiMark MakeMark(int idx)
        {
            var m = new UiMark();
            var root = GsUI.Rect(_root, "sense" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.sizeDelta = new Vector2(240f, 1f);
            root.anchoredPosition = Vector2.zero;
            root.gameObject.SetActive(false);
            m.Root = root;

            m.Cg = root.gameObject.AddComponent<CanvasGroup>();
            m.Cg.alpha = 0f;
            m.Cg.interactable = false;
            m.Cg.blocksRaycasts = false;

            var ic = GsUI.Img(root, "icon", Color.white);
            var irt = ic.rectTransform;
            irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0.5f);
            irt.pivot = new Vector2(0.5f, 0.5f);
            irt.anchoredPosition = Vector2.zero;
            irt.sizeDelta = new Vector2(32f, 32f);
            ic.raycastTarget = false;
            ic.preserveAspect = true;
            m.Icon = ic;

            m.Type = GsUI.Txt(root, "type", "", 10f, Color.white, TextAlignmentOptions.Center);
            var trt = m.Type.rectTransform;
            trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 0.5f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.sizeDelta = new Vector2(240f, 16f);
            m.Type.raycastTarget = false;

            m.Name = GsUI.Txt(root, "name", "", 12f, Color.white, TextAlignmentOptions.Center);
            var nrt = m.Name.rectTransform;
            nrt.anchorMin = nrt.anchorMax = new Vector2(0.5f, 0.5f);
            nrt.pivot = new Vector2(0.5f, 1f);
            nrt.sizeDelta = new Vector2(240f, 18f);
            m.Name.raycastTarget = false;
            m.Name.fontStyle = FontStyles.Bold;

            m.Desc = GsUI.Txt(root, "desc", "", 10f, new Color(0.84f, 0.88f, 0.95f, 0.92f), TextAlignmentOptions.Top);
            var drt = m.Desc.rectTransform;
            drt.anchorMin = drt.anchorMax = new Vector2(0.5f, 0.5f);
            drt.pivot = new Vector2(0.5f, 1f);
            drt.sizeDelta = new Vector2(240f, 30f);
            m.Desc.raycastTarget = false;

            Outline(m.Type, 0.16f);
            Outline(m.Name, 0.20f);
            Outline(m.Desc, 0.16f);
            return m;
        }

        static void Outline(TMP_Text t, float w)
        {
            try
            {
                var mat = t.fontMaterial;
                if (mat == null) return;
                mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
                mat.SetFloat(ShaderUtilities.ID_OutlineWidth, w);
                mat.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.95f));
            }
            catch { }
        }

        public static void Install(object harmonyObj)
        {
            var harmony = harmonyObj as Harmony;
            if (harmony == null) return;
            try
            {
                var m = AccessTools.Method(typeof(Player), "OnBeenKilledByAggressor");
                if (m == null)
                {
                    Debug.LogWarning("[Gamesense] 感知：找不到 Player.OnBeenKilledByAggressor，将只依赖存活列表兜底");
                    return;
                }
                var pre = new HarmonyMethod(typeof(GsSense).GetMethod(nameof(OnKilledPrefix),
                    BindingFlags.Static | BindingFlags.NonPublic));
                harmony.Patch(m, prefix: pre);
                Debug.Log("[Gamesense] 感知：已挂钩 Player.OnBeenKilledByAggressor");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 感知：死亡回调挂载失败 " + e.Message);
            }
        }

        static void OnKilledPrefix(Player __instance)
        {
            try
            {
                if (__instance == null || __instance.IsYourPlayer) return;
                RegisterDead(__instance, Time.unscaledTime);
            }
            catch { }
        }

        // ---------- 本地玩家阵亡记录（SPT 结算页不显示击杀者，这里补到日志/屏幕提示） ----------
        static Action<Player, IPlayer, DamageInfo, EBodyPart> _deathLogHandler;
        static bool _deathLogSub;
        static float _deathLogNext;

        static void EnsureDeathLog()
        {
            if (_deathLogSub) return;
            float now = Time.unscaledTime;
            if (now < _deathLogNext) return;
            _deathLogNext = now + 1f;
            try
            {
                if (_deathLogHandler == null) _deathLogHandler = OnAnyPlayerDead;
                Player.OnPlayerDeadStatic += _deathLogHandler;
                _deathLogSub = true;
                Debug.Log("[Gamesense] 本地阵亡记录：已订阅 Player.OnPlayerDeadStatic");
            }
            catch (Exception e)
            {
                if (_deathLogNext <= 5f)
                    Debug.LogWarning("[Gamesense] 本地阵亡记录订阅失败：" + e.Message);
            }
        }

        static void OnAnyPlayerDead(Player dead, IPlayer killer, DamageInfo info, EBodyPart bodyPart)
        {
            try
            {
                if (dead == null || !dead.IsYourPlayer) return;
                LogLocalDeath(dead, killer, info, bodyPart);
            }
            catch { }
        }

        static void LogLocalDeath(Player dead, IPlayer killer, DamageInfo info, EBodyPart bodyPart)
        {
            try
            {
                string who = "环境/无击杀者";
                string role = "";
                string weapon = "?";
                string dmgType = "?";
                string part = "?";
                float dmg = -1f;
                float dist = -1f;
                string myPos = "?";
                string hitPos = "?";

                try
                {
                    Vector3 mp = dead.Position;
                    myPos = string.Format("({0:F1},{1:F1},{2:F1})", mp.x, mp.y, mp.z);
                    if (killer != null)
                    {
                        Vector3 kp = killer.Position;
                        dist = Vector3.Distance(mp, kp);
                        hitPos = string.Format("({0:F1},{1:F1},{2:F1})", kp.x, kp.y, kp.z);
                    }
                }
                catch { }

                if (killer != null)
                {
                    string nm = "";
                    try
                    {
                        var prof = killer.Profile;
                        if (prof != null)
                        {
                            nm = prof.Nickname ?? "";
                            if (prof.Info != null && prof.Info.Settings != null)
                                role = prof.Info.Settings.Role.ToString();
                        }
                    }
                    catch { }
                    if (string.IsNullOrEmpty(nm)) nm = killer.GetType().Name;
                    who = string.IsNullOrEmpty(role) ? nm : (nm + "[" + role + "]");
                }

                try { if (info.Weapon != null) weapon = SafeItemName(info.Weapon, true); } catch { }
                try { dmgType = info.DamageType.ToString(); } catch { }
                try { dmg = info.Damage; } catch { }
                try { part = bodyPart.ToString(); } catch { }

                string line = string.Format(
                    "击杀者={0} 武器={1} 伤害类型={2} 伤害={3} 部位={4} 距离={5} 击杀者位置={6} 我方位置={7}",
                    who, weapon, dmgType, dmg >= 0f ? dmg.ToString("F1") : "?",
                    part, dist >= 0f ? dist.ToString("F1") + "m" : "?", hitPos, myPos);
                Debug.LogWarning("[Gamesense] 本地玩家阵亡：" + line);
                try { GsNotify.Toast("阵亡 · " + line, 6f); } catch { }
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[Gamesense] 本地阵亡记录异常：" + e.Message); } catch { }
            }
        }

        static void RegisterDead(Player p, float now)
        {
            if (p == null) return;
            string id = null;
            try { id = p.ProfileId; } catch { }
            if (string.IsNullOrEmpty(id)) id = "p" + p.GetInstanceID();
            if (_dead.ContainsKey(id)) return;

            var d = new DeadInfo { Player = p, DiedAt = now, LastPos = SafePos(p) };
            try
            {
                var prof = p.Profile;
                if (prof != null) d.Name = prof.Nickname ?? "";
            }
            catch { }
            try
            {
                d.Side = p.Side;
                if (d.Side == EPlayerSide.Usec) d.Role = "USEC";
                else if (d.Side == EPlayerSide.Bear) d.Role = "BEAR";
                else d.Role = "SCAV";
            }
            catch { d.Side = EPlayerSide.Savage; d.Role = "SCAV"; }
            _dead[id] = d;
        }

        static Vector3 SafePos(Player p)
        {
            try { return p.Transform.position; } catch { return Vector3.zero; }
        }

        // ---------- 每帧逻辑 ----------
        public static void Tick(float dt)
        {
            EnsureDeathLog();
            if (!_built) return;

            float now = Time.unscaledTime;
            GameWorld w = null;
            try { w = Singleton<GameWorld>.Instance; } catch { }
            if (w != _world)
            {
                _world = w;
                _entries.Clear();
                _dead.Clear();
                _aliveSeen.Clear();
                _aliveRef.Clear();
                _autoOn.Clear();
                _nextPulseAt = -1f;
                EndDof();
            }
            if (w == null) return;
            if (!B("snOn", true))
            {
                if (_entries.Count > 0) _entries.Clear();
                _autoOn.Clear();
                EndDof();
                return;
            }

            TrackAlive(now, w);
            UpdateDof(dt);

            // 触发键：右键“立即触发感知”行 → 新建绑定，可选「模式：切换/按住」。
            // 按住：按住期间按冷却连续触发，松开即停；切换：按一下开始持续触发，再按一下停止。
            var wnd = GsWindow.Instance;
            if (wnd != null && wnd.Visible) return;
            if (GsSplash.IsPlaying) return;
            if (Cursor.visible && Cursor.lockState != CursorLockMode.Locked) return;

            if (SenseTriggerActive())
                TriggerAt(now, w, true);
        }

        static bool SenseTriggerActive()
        {
            bool active = false;
            var list = GsKeybinds.Binds;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b == null || b.FuncKey != "snPulse") continue;
                KeyCode kc = b.Code != KeyCode.None ? b.Code : GsHotkeys.ParseKey(b.Key);
                if (kc == KeyCode.None) continue;

                bool isMouse = kc >= KeyCode.Mouse0 && kc <= KeyCode.Mouse6;
                bool held = isMouse ? Input.GetMouseButton(kc - KeyCode.Mouse0) : Input.GetKey(kc);
                bool down = isMouse ? Input.GetMouseButtonDown(kc - KeyCode.Mouse0) : Input.GetKeyDown(kc);

                if (b.Hold)
                {
                    if (held) active = true;               // 按住才触发，松开即停
                }
                else
                {
                    string id = "snPulse|" + (b.Key ?? kc.ToString());
                    if (down)
                    {
                        if (_autoOn.Contains(id)) _autoOn.Remove(id);
                        else _autoOn.Add(id);
                    }
                    if (_autoOn.Contains(id)) active = true;   // 按一下持续触发，再按一下停
                }
            }
            return active;
        }

        static void TrackAlive(float now, GameWorld w)
        {
            if (now < _aliveScanNext) return;
            _aliveScanNext = now + 0.25f;

            // 记录当前存活玩家位置，并在下一轮发现消失时兜底补尸体点
            try
            {
                var alive = w.AllAlivePlayersList;
                if (alive != null)
                {
                    for (int i = 0; i < alive.Count; i++)
                    {
                        Player p = null;
                        try { p = alive[i]; } catch { }
                        if (p == null || p.IsYourPlayer) continue;
                        string id = null;
                        try { id = p.ProfileId; } catch { }
                        if (string.IsNullOrEmpty(id)) continue;
                        if (!_aliveSeen.ContainsKey(id))
                        {
                            if (!_dead.ContainsKey(id)) _aliveRef[id] = p;
                        }
                        _aliveSeen[id] = SafePos(p);
                    }
                }

                var lost = new List<string>();
                foreach (var kv in _aliveSeen)
                {
                    string id = kv.Key;
                    bool found = false;
                    if (alive != null)
                    {
                        for (int i = 0; i < alive.Count; i++)
                        {
                            Player p = null;
                            try { p = alive[i]; } catch { }
                            if (p == null) continue;
                            string pid = null;
                            try { pid = p.ProfileId; } catch { }
                            if (pid == id) { found = true; break; }
                        }
                    }
                    if (!found) lost.Add(id);
                }
                for (int i = 0; i < lost.Count; i++)
                {
                    string id = lost[i];
                    if (_dead.ContainsKey(id)) { _aliveSeen.Remove(id); _aliveRef.Remove(id); continue; }
                    Player p = null;
                    _aliveRef.TryGetValue(id, out p);
                    Vector3 last = Vector3.zero;
                    _aliveSeen.TryGetValue(id, out last);
                    var d = new DeadInfo { DiedAt = now, LastPos = last, Player = p };
                    try
                    {
                        if (p != null)
                        {
                            d.Side = p.Side;
                            if (p.Profile != null) d.Name = p.Profile.Nickname ?? "";
                        }
                    }
                    catch { }
                    d.Role = d.Side == EPlayerSide.Usec ? "USEC" : (d.Side == EPlayerSide.Bear ? "BEAR" : "SCAV");
                    _dead[id] = d;
                    _aliveSeen.Remove(id);
                    _aliveRef.Remove(id);
                }
            }
            catch { }
        }

        /// <summary>菜单「立即触发感知」按钮调用。</summary>
        public static void Trigger()
        {
            if (!_built) return;
            GameWorld w = null;
            try { w = Singleton<GameWorld>.Instance; } catch { }
            if (w == null) return;
            if (!B("snOn", true)) return;
            TriggerAt(Time.unscaledTime, w, true);
        }

        static void TriggerAt(float now, GameWorld w, bool respectCooldown)
        {
            if (respectCooldown && now < _nextPulseAt) return;

            float cooldown = Mathf.Max(0f, F("snCooldown", 2f));
            _nextPulseAt = now + cooldown;

            float radius = Mathf.Clamp(F("snRadius", 10f), 2f, 30f);
            float bodyRadius = Mathf.Clamp(F("snBodyRadius", 20f), 2f, 40f);
            float speed = Mathf.Max(1f, F("snSpeed", 20f));
            float dur = Mathf.Max(1f, F("snDuration", 10f));
            float exfilDur = Mathf.Max(2f, F("snExfilDur", 30f));
            float minH = F("snMinH", -1f);
            float maxH = F("snMaxH", 3f);
            float offset = F("snOffset", 0.22f);
            float exfilOffset = F("snExfilOffset", 1.6f);

            _entries.Clear();
            EnsureItems();

            Player me = null;
            try { me = w.MainPlayer; } catch { }
            if (me == null) return;
            Vector3 myPos = SafePos(me);

            bool anyRare = false;

            // 1) 散落物资
            if (B("snLoot", true))
            {
                try
                {
                    var loot = w.LootItems;
                    int n = loot != null ? loot.Count : 0;
                    for (int i = 0; i < n; i++)
                    {
                        LootItem li = null;
                        try { li = loot.GetByIndex(i); } catch { }
                        if (li == null) continue;
                        ObservedLootItem oli = li as ObservedLootItem;
                        if (oli == null) continue;
                        var item = oli.Item;
                        if (item == null || !oli.gameObject.activeInHierarchy) continue;

                        // 耐久为 0 的装备不显示（沿用原插件）
                        try
                        {
                            RepairableComponent rc0;
                            if (item.TryGetItemComponent<RepairableComponent>(out rc0) && rc0 != null && (int)rc0.Durability == 0)
                                continue;
                        }
                        catch { }

                        Vector3 ip = Vector3.zero;
                        try { ip = oli.transform.position; } catch { continue; }
                        float dy = ip.y - myPos.y;
                        if (dy < minH || dy > maxH) continue;
                        float dist = Vector3.Distance(myPos, ip);
                        if (dist > radius) continue;

                        Entry e = BuildItemEntry(item, now, dist, speed, dur, offset);
                        if (e == null) continue;
                        e.Loot = oli;
                        e.Pos = ip;
                        _entries.Add(e);
                        if (e.Rare) anyRare = true;
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[Gamesense] 感知扫描物品异常：" + ex.Message); }
            }

            // 2) 容器
            if (B("snContainers", true))
            {
                try
                {
                    var arr = UnityEngine.Object.FindObjectsOfType<LootableContainer>();
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var c = arr[i];
                            if (c == null || !c.gameObject.activeInHierarchy) continue;
                            Vector3 cp = Vector3.zero;
                            try { cp = c.transform.position; } catch { continue; }
                            float dy = cp.y - myPos.y;
                            if (dy < minH - 1f || dy > maxH + 1.5f) continue;
                            float dist = Vector3.Distance(myPos, cp);
                            if (dist > radius) continue;

                            Entry e = BuildContainerEntry(c, me, now, dist, speed, dur, offset);
                            if (e == null) continue;
                            e.Cont = c;
                            e.Pos = cp;
                            _entries.Add(e);
                            if (e.Rare) anyRare = true;
                        }
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[Gamesense] 感知扫描容器异常：" + ex.Message); }
            }

            // 3) 尸体
            if (B("snBodies", true))
            {
                try
                {
                    foreach (var kv in _dead)
                    {
                        DeadInfo d = kv.Value;
                        if (d == null) continue;
                        Vector3 bp = d.LastPos;
                        Vector3 p2;
                        if (d.Player != null && TryGetBodyPos(d.Player, out p2)) bp = p2;
                        if (bp == Vector3.zero) continue;
                        float dist = Vector3.Distance(myPos, bp);
                        if (dist > bodyRadius) continue;

                        Entry e = BuildBodyEntry(d, me, now, dist, speed, dur, offset);
                        if (e == null) continue;
                        e.Body = d;
                        e.Pos = bp;
                        _entries.Add(e);
                        if (e.Rare) anyRare = true;
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[Gamesense] 感知扫描尸体异常：" + ex.Message); }
            }

            // 4) 撤离点
            if (B("snExfils", true))
            {
                try
                {
                    string loc = "";
                    try { loc = w.LocationId ?? ""; } catch { }
                    if (!IsExfilExcluded(loc))
                    {
                        var ctrl = w.ExfiltrationController;
                        var arr = ctrl != null ? ctrl.ExfiltrationPoints : null;
                        if (arr != null)
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                var ex = arr[i];
                                if (ex == null) continue;
                                bool active = true;
                                try { active = ex.gameObject.activeInHierarchy; } catch { }
                                if (!active) continue;
                                bool match = false;
                                try { match = ex.InfiltrationMatch(me); } catch { }
                                if (!match) continue;

                                Vector3 ep = Vector3.zero;
                                try { ep = ex.transform.position; } catch { continue; }
                                float dist = Vector3.Distance(myPos, ep);
                                Entry e = BuildExfilEntry(ex, me, now, dist, speed, exfilDur, exfilOffset);
                                if (e == null) continue;
                                e.Exfil = ex;
                                e.Pos = ep;
                                _entries.Add(e);
                            }
                        }
                    }
                }
                catch (Exception ex) { Debug.LogWarning("[Gamesense] 感知扫描撤离点异常：" + ex.Message); }
            }

            StartDof(radius, bodyRadius);
            if (B("snSound", true))
            {
                if (anyRare && B("snRareSound", false))
                    GsSound.PlayKey("snRareAudio", "snRareVol", "SenseRare.wav", 50f);
                else
                    GsSound.PlayKey("snAudio", "snVol", "Sense.wav", 50f);
            }
        }

        static bool IsExfilExcluded(string loc)
        {
            if (string.IsNullOrEmpty(loc)) return false;
            string l = loc.ToLowerInvariant();
            return l.Contains("factory") || l.Contains("laboratory") || l.Contains("lab");
        }

        static bool TryGetBodyPos(Player p, out Vector3 pos)
        {
            pos = Vector3.zero;
            try
            {
                if (p == null) return false;
                var t = p.Transform;
                if (t == null) return false;
                pos = t.position;
                return true;
            }
            catch { return false; }
        }

        // ---------- 构建条目 ----------
        static Entry BuildItemEntry(Item item, float now, float dist, float speed, float dur, float offset)
        {
            try
            {
                string tid = item.StringTemplateId;
                CatInfo ci = Classify(item);
                Color col = ci.Color;

                if (item.QuestItem) col = Col(1.0f, 1.0f, 0.01f);          // 任务物品 黄
                if (_kappaItems != null && _kappaItems.Contains(tid)) col = Col(1.0f, 1.0f, 0.01f);
                bool nonFlea = false;
                try { nonFlea = item.Template != null && !item.Template.CanSellOnRagfair; } catch { }
                if (nonFlea && _nonFleaExclude != null && !_nonFleaExclude.Contains(tid))
                {
                    bool isAmmo = false;
                    try { isAmmo = Il2CppType.From(item.GetType()) != null && IsAmmoType(item); } catch { }
                    if (!(isAmmo && !B("snFleaAmmo", false)) && B("snFlea", true))
                        col = Col(1.0f, 0.12f, 0.01f);                      // 非跳蚤 橙红
                }
                try
                {
                    var wl = _world != null && _world.MainPlayer != null && _world.MainPlayer.Profile != null
                        ? _world.MainPlayer.Profile.WishlistManager : null;
                    if (wl != null && wl.IsInWishlist(item.TemplateId, true, out var _))
                        col = Col(1.0f, 0.01f, 0.2f);                        // 愿望单 粉红
                }
                catch { }
                bool rare = _rareItems != null && _rareItems.Contains(tid);
                if (rare) col = Col(1.0f, 0.01f, 0.01f);                    // 稀有 红

                bool examined = true;
                try { examined = item.ExaminedByDefault; } catch { }
                string name;
                if (!examined) name = "???";
                else name = SafeItemName(item, false);
                int stack = 0;
                try { stack = item.StackObjectsCount; } catch { }
                if (examined && stack > 1) name += " x" + stack;

                string desc = BuildItemDesc(item);
                float weight = 0f;
                try { weight = item.Weight; } catch { }
                string wstr = weight > 0.015f ? weight.ToString("0.0") + "kg" : "";
                if (!examined) desc = "";
                else if (wstr.Length > 0) desc = desc.Length > 0 ? wstr + " · " + desc : wstr;

                return new Entry
                {
                    Kind = 1,
                    Icon = ci.Icon,
                    Color = col,
                    Type = ci.Type + " · " + Mathf.RoundToInt(dist) + "m",
                    Name = name,
                    Desc = desc,
                    Dist = dist,
                    Rare = rare,
                    StartAt = now + dist / speed,
                    EndAt = now + dist / speed + dur,
                    HeightAdd = offset + 0.2f,
                };
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 感知构建物品条目异常：" + e.Message);
                return null;
            }
        }

        static bool IsAmmoType(Item item)
        {
            try { return item is Ammo; } catch { return false; }
        }

        static string SafeItemName(Item item, bool shortName)
        {
            try
            {
                string s = shortName ? item.LocalizedShortName() : item.LocalizedName();
                if (!string.IsNullOrEmpty(s))
                {
                    if (!shortName && s.Length > 16)
                    {
                        string sh = item.LocalizedShortName();
                        if (!string.IsNullOrEmpty(sh)) return sh;
                    }
                    return s;
                }
            }
            catch { }
            try
            {
                string s = shortName ? item.ShortName : item.Name;
                if (!string.IsNullOrEmpty(s))
                {
                    if (s.Length > 16)
                    {
                        string sh = item.ShortName;
                        if (!string.IsNullOrEmpty(sh)) return sh;
                    }
                    return s;
                }
            }
            catch { }
            return "?";
        }

        static string BuildItemDesc(Item item)
        {
            try
            {
                FoodDrinkComponent fd;
                if (item.TryGetItemComponent<FoodDrinkComponent>(out fd) && fd != null && (int)fd.MaxResource > 1)
                    return ((int)fd.HpPercent) + "/" + ((int)fd.MaxResource);
            }
            catch { }
            try
            {
                KeyComponent kc;
                if (item.TryGetItemComponent<KeyComponent>(out kc) && kc != null && kc.Template != null)
                {
                    int max = kc.Template.MaximumNumberOfUsage;
                    if (max > 0) return (max - kc.NumberOfUsages) + "/" + max;
                }
            }
            catch { }
            try
            {
                MedKitComponent mk;
                if (item.TryGetItemComponent<MedKitComponent>(out mk) && mk != null && mk.MaxHpResource > 1)
                    return ((int)mk.HpResource) + "/" + mk.MaxHpResource;
            }
            catch { }
            try
            {
                RepairableComponent rc;
                if (item.TryGetItemComponent<RepairableComponent>(out rc) && rc != null)
                    return ((int)rc.Durability) + "/" + ((int)rc.MaxDurability);
            }
            catch { }
            try
            {
                var mag = item as Magazine;
                if (mag != null) return mag.Count + "/" + mag.MaxCount;
            }
            catch { }
            return "";
        }

        static Entry BuildContainerEntry(LootableContainer c, Player me, float now, float dist, float speed, float dur, float offset)
        {
            try
            {
                var owner = c.ItemOwner;
                if (owner == null) return null;
                CompoundItem root = owner.RootItem as CompoundItem;
                if (root == null) return null;

                int count = 0;
                int prio = 0; // 0 default 1 kappa 2 nonflea 3 wishlist 4 rare
                var grids = root.Grids;
                if (grids != null)
                {
                    for (int g = 0; g < grids.Length; g++)
                    {
                        var grid = grids[g];
                        if (grid == null) continue;
                        var items = grid.Items;
                        if (items == null) continue;
                        foreach (var it in items)
                        {
                            if (it == null) continue;
                            count++;
                            int p = ItemPriority(it, me);
                            if (p > prio) prio = p;
                        }
                    }
                }
                if (count <= 0) return null;

                string cname = "";
                try { cname = owner.ContainerName ?? ""; } catch { }
                if (string.IsNullOrEmpty(cname)) cname = Loc("container", "容器", "Container");

                Color col;
                if (prio == 4) col = Col(1.0f, 0.01f, 0.01f);
                else if (prio == 3) col = Col(1.0f, 0.01f, 0.2f);
                else if (prio == 2) col = Col(1.0f, 0.12f, 0.01f);
                else if (prio == 1) col = Col(1.0f, 1.0f, 0.01f);
                else col = Col(0.36f, 0.18f, 1.0f);

                string desc = "";
                if (B("snCount", true)) desc = Loc("loot", "战利品", "Loot") + " " + count;

                return new Entry
                {
                    Kind = 2,
                    Icon = "LootableContainer.png",
                    Color = col,
                    Type = Loc("container", "容器", "Container") + " · " + Mathf.RoundToInt(dist) + "m",
                    Name = cname,
                    Desc = desc,
                    Dist = dist,
                    Rare = prio >= 3,
                    StartAt = now + dist / speed,
                    EndAt = now + dist / speed + dur,
                    HeightAdd = offset + 0.75f,
                };
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 感知构建容器条目异常：" + e.Message);
                return null;
            }
        }

        static Entry BuildBodyEntry(DeadInfo d, Player me, float now, float dist, float speed, float dur, float offset)
        {
            try
            {
                int prio = 0;
                try
                {
                    if (d.Player != null && d.Player.Profile != null && d.Player.Profile.Inventory != null)
                    {
                        var all = d.Player.Profile.Inventory.AllRealPlayerItems;
                        if (all != null)
                        {
                            foreach (var it in all)
                            {
                                if (it == null || IsExcludedDeadItem(it)) continue;
                                int p = ItemPriority(it, me);
                                if (p > prio) prio = p;
                                if (prio == 4) break;
                            }
                        }
                    }
                }
                catch { }

                string icon = d.Side == EPlayerSide.Usec ? "Usec.png"
                            : (d.Side == EPlayerSide.Bear ? "Bear.png" : "icon_kills_big.png");
                Color col = prio == 4 ? Col(1.0f, 0.01f, 0.01f)
                          : prio == 3 ? Col(1.0f, 0.01f, 0.2f)
                          : prio == 2 ? Col(1.0f, 0.12f, 0.01f)
                          : prio == 1 ? Col(1.0f, 1.0f, 0.01f)
                          : Col(0.84f, 0.88f, 0.95f);

                return new Entry
                {
                    Kind = 3,
                    Icon = icon,
                    Color = col,
                    Type = d.Role,
                    Name = string.IsNullOrEmpty(d.Name) ? d.Role : d.Name,
                    Desc = "",
                    Dist = dist,
                    Rare = prio >= 3,
                    StartAt = now + dist / speed,
                    EndAt = now + dist / speed + dur,
                    HeightAdd = offset + 1.0f,
                };
            }
            catch { return null; }
        }

        static bool IsExcludedDeadItem(Item item)
        {
            try
            {
                var addr = item.CurrentAddress;
                if (addr == null) return false;
                var cont = addr.Container;
                if (cont == null) return false;
                var parent = cont.ParentItem;
                if (parent != null && IsTypeId(parent, "5448bf274bdc2dfc2f8b456a")) return true;   // 安全箱
                var slot = cont as Slot;
                if (slot != null)
                {
                    string sn = slot.Name ?? "";
                    if (sn == "Dogtag" || sn == "SecuredContainer" || sn == "Scabbard" || sn == "ArmBand") return true;
                }
            }
            catch { }
            return false;
        }

        static int ItemPriority(Item it, Player me)
        {
            try
            {
                string tid = it.StringTemplateId;
                if (_rareItems != null && _rareItems.Contains(tid)) return 4;
                try
                {
                    var wl = me != null && me.Profile != null ? me.Profile.WishlistManager : null;
                    if (wl != null && wl.IsInWishlist(it.TemplateId, true, out var _)) return 3;
                }
                catch { }
                if (B("snFlea", true) && it.Template != null && !it.Template.CanSellOnRagfair
                    && _nonFleaExclude != null && !_nonFleaExclude.Contains(tid))
                {
                    if (!(IsAmmoType(it) && !B("snFleaAmmo", false))) return 2;
                }
                if (_kappaItems != null && _kappaItems.Contains(tid)) return 1;
            }
            catch { }
            return 0;
        }

        static Entry BuildExfilEntry(ExfiltrationPoint ex, Player me, float now, float dist, float speed, float dur, float offset)
        {
            try
            {
                bool met = false;
                try { met = ex.HasMetRequirements(me.ProfileId); } catch { }
                bool unmet = !met;

                string name = "";
                float extime = 0f;
                try
                {
                    var st = ex.Settings;
                    if (st != null)
                    {
                        name = st.Name ?? "";
                        extime = st.ExfiltrationTime;
                    }
                }
                catch { }
                name = Loc(name, "撤离点", "Exfil");
                if (extime > 0.05f) name += " · " + extime.ToString("0.#") + "s";

                string tips = "";
                if (unmet)
                {
                    try
                    {
                        var arr = ex.GetTips(me.ProfileId);
                        if (arr != null)
                        {
                            var sb = new StringBuilder();
                            int lim = Mathf.Min(arr.Length, 3);
                            for (int i = 0; i < lim; i++)
                            {
                                string s = arr[i];
                                if (string.IsNullOrEmpty(s)) continue;
                                if (sb.Length > 0) sb.Append('\n');
                                sb.Append(s);
                            }
                            tips = sb.ToString();
                        }
                    }
                    catch { }
                }

                return new Entry
                {
                    Kind = 4,
                    Icon = "Exfil.png",
                    Color = unmet ? Col(1.0f, 0.01f, 0.01f) : Col(0.01f, 1.0f, 0.01f),
                    Type = Loc("exfil", "撤离点", "Exfil") + " · " + Mathf.RoundToInt(dist) + "m",
                    Name = name,
                    Desc = tips,
                    Dist = dist,
                    ExfilFlag = true,
                    StartAt = now + dist / speed,
                    EndAt = now + dist / speed + dur,
                    HeightAdd = offset,
                };
            }
            catch { return null; }
        }

        // ---------- 物品分类 ----------
        enum Cat
        {
            All, Others, Building, Electronics, Energy, Flammable, Household, Medical, Tools, Valuables,
            Backpacks, BodyArmor, Eyewear, Facecovers, GearComponents, Headgear, Headsets,
            SecureContainers, StorageContainers, TacticalRigs, FunctionalMods, GearMods, VitalParts,
            MeleeWeapons, Throwables, AmmoPacks, Rounds, Drinks, Food, Injectors, InjuryTreatment, Medkits, Pills,
            ElectronicKeys, MechanicalKeys, InfoItems, SpecialEquipment, Maps, Money
        }

        struct CatInfo
        {
            public string Icon, Type;
            public Color Color;
        }

        static CatInfo Classify(Item item)
        {
            // 武器优先按 WeapClass 区分子类
            try
            {
                var wp = item as Weapon;
                if (wp != null)
                {
                    string wc = wp.WeapClass ?? "";
                    switch (wc)
                    {
                        case "assaultCarbine": return CatDef(Cat.All, "icon_weapons_carbines.png", "卡宾枪", "Assault Carbines", 0.84f, 0.88f, 0.95f);
                        case "assaultRifle": return CatDef(Cat.All, "icon_weapons_assaultrifles.png", "突击步枪", "Assault Rifles", 0.84f, 0.88f, 0.95f);
                        case "sniperRifle": return CatDef(Cat.All, "icon_weapons_botaction.png", "栓动步枪", "Bolt-Action Rifles", 0.84f, 0.88f, 0.95f);
                        case "grenadeLauncher": return CatDef(Cat.All, "icon_weapons_gl.png", "榴弹发射器", "Grenade Launchers", 0.84f, 0.88f, 0.95f);
                        case "machinegun": return CatDef(Cat.All, "icon_weapons_mg.png", "机枪", "Machine Guns", 0.84f, 0.88f, 0.95f);
                        case "marksmanRifle": return CatDef(Cat.All, "icon_weapons_dmr.png", "精确射手步枪", "Marksman Rifles", 0.84f, 0.88f, 0.95f);
                        case "pistol": return CatDef(Cat.All, "icon_weapons_pistols.png", "手枪", "Pistols", 0.84f, 0.88f, 0.95f);
                        case "smg": return CatDef(Cat.All, "icon_weapons_smg.png", "冲锋枪", "SMGs", 0.84f, 0.88f, 0.95f);
                        case "shotgun": return CatDef(Cat.All, "icon_weapons_shotguns.png", "霰弹枪", "Shotguns", 0.84f, 0.88f, 0.95f);
                        case "specialWeapon": return CatDef(Cat.All, "icon_weapons_special.png", "特殊武器", "Special Weapons", 0.84f, 0.88f, 0.95f);
                    }
                }
            }
            catch { }

            var cat = GetSenseType(item);
            switch (cat)
            {
                case Cat.Others: return CatDef(cat, "icon_barter_others.png", "其他物资", "Others", 0.84f, 0.88f, 0.95f);
                case Cat.Building: return CatDef(cat, "icon_barter_building.png", "建材", "Building Materials", 0.84f, 0.88f, 0.95f);
                case Cat.Electronics: return CatDef(cat, "icon_barter_electronics.png", "电子产品", "Electronics", 0.84f, 0.88f, 0.95f);
                case Cat.Energy: return CatDef(cat, "icon_barter_energy.png", "能源元件", "Energy Elements", 0.84f, 0.88f, 0.95f);
                case Cat.Flammable: return CatDef(cat, "icon_barter_flammable.png", "易燃物", "Flammable Materials", 0.84f, 0.88f, 0.95f);
                case Cat.Household: return CatDef(cat, "icon_barter_household.png", "日用品", "Household Materials", 0.84f, 0.88f, 0.95f);
                case Cat.Medical: return CatDef(cat, "icon_barter_medical.png", "医疗物资", "Medical Supplies", 0.84f, 0.88f, 0.95f);
                case Cat.Tools: return CatDef(cat, "icon_barter_tools.png", "工具", "Tools", 0.84f, 0.88f, 0.95f);
                case Cat.Valuables: return CatDef(cat, "icon_barter_valuables.png", "贵重品", "Valuables", 0.36f, 0.18f, 1.0f);
                case Cat.Backpacks: return CatDef(cat, "icon_gear_backpacks.png", "背包", "Backpacks", 0.84f, 0.88f, 0.95f);
                case Cat.BodyArmor: return CatDef(cat, "icon_gear_armor.png", "防弹衣", "Body Armor", 0.84f, 0.88f, 0.95f);
                case Cat.Eyewear: return CatDef(cat, "icon_gear_visors.png", "护目镜/面罩", "Eyewear", 0.84f, 0.88f, 0.95f);
                case Cat.Facecovers: return CatDef(cat, "icon_gear_facecovers.png", "面罩", "Facecovers", 0.84f, 0.88f, 0.95f);
                case Cat.GearComponents: return CatDef(cat, "icon_gear_components.png", "装备配件", "Gear Components", 0.84f, 0.88f, 0.95f);
                case Cat.Headgear: return CatDef(cat, "icon_gear_headwear.png", "头盔/帽子", "Headgear", 0.84f, 0.88f, 0.95f);
                case Cat.Headsets: return CatDef(cat, "icon_gear_headsets.png", "耳机", "Headsets", 0.84f, 0.88f, 0.95f);
                case Cat.SecureContainers: return CatDef(cat, "icon_gear_secured.png", "安全箱", "Secure Containers", 0.84f, 0.88f, 0.95f);
                case Cat.StorageContainers: return CatDef(cat, "icon_gear_cases.png", "收纳箱", "Storage Containers", 0.84f, 0.88f, 0.95f);
                case Cat.TacticalRigs: return CatDef(cat, "icon_gear_rigs.png", "战术胸挂", "Tactical Rigs", 0.84f, 0.88f, 0.95f);
                case Cat.FunctionalMods: return CatDef(cat, "icon_mods_functional.png", "功能配件", "Functional Mods", 0.1f, 0.35f, 0.65f);
                case Cat.GearMods: return CatDef(cat, "icon_mods_gear.png", "装备配件", "Gear Mods", 0.15f, 0.5f, 0.1f);
                case Cat.VitalParts: return CatDef(cat, "icon_mods_vital.png", "核心部件", "Vital Parts", 0.7f, 0.2f, 0.1f);
                case Cat.MeleeWeapons: return CatDef(cat, "icon_weapons_melee.png", "近战武器", "Melee Weapons", 0.84f, 0.88f, 0.95f);
                case Cat.Throwables: return CatDef(cat, "icon_weapons_throw.png", "投掷物", "Throwables", 0.84f, 0.88f, 0.95f);
                case Cat.AmmoPacks: return CatDef(cat, "icon_ammo_boxes.png", "弹药盒", "Ammo Packs", 0.84f, 0.88f, 0.95f);
                case Cat.Rounds: return CatDef(cat, "icon_ammo_rounds.png", "子弹", "Rounds", 0.84f, 0.88f, 0.95f);
                case Cat.Drinks: return CatDef(cat, "icon_provisions_drinks.png", "饮料", "Drinks", 0.13f, 0.66f, 1.0f);
                case Cat.Food: return CatDef(cat, "icon_provisions_food.png", "食物", "Food", 0.84f, 0.88f, 0.95f);
                case Cat.Injectors: return CatDef(cat, "icon_medical_injectors.png", "注射器", "Injectors", 0.84f, 0.88f, 0.95f);
                case Cat.InjuryTreatment: return CatDef(cat, "icon_medical_injury.png", "外伤处理", "Injury Treatment", 0.84f, 0.88f, 0.95f);
                case Cat.Medkits: return CatDef(cat, "icon_medical_medkits.png", "医疗包", "Medkits", 0.3f, 1.0f, 0.13f);
                case Cat.Pills: return CatDef(cat, "icon_medical_pills.png", "药丸", "Pills", 0.84f, 0.88f, 0.95f);
                case Cat.ElectronicKeys: return CatDef(cat, "icon_keys_electronic.png", "电子钥匙", "Electronic Keys", 1.0f, 0.01f, 0.01f);
                case Cat.MechanicalKeys: return CatDef(cat, "icon_keys_mechanic.png", "机械钥匙", "Mechanical Keys", 0.84f, 0.88f, 0.95f);
                case Cat.InfoItems: return CatDef(cat, "icon_info.png", "情报文件", "Info Items", 0.84f, 0.88f, 0.95f);
                case Cat.SpecialEquipment: return CatDef(cat, "icon_spec.png", "特殊装备", "Special Equipment", 0.84f, 0.88f, 0.95f);
                case Cat.Maps: return CatDef(cat, "icon_maps.png", "地图", "Maps", 0.84f, 0.88f, 0.95f);
                case Cat.Money: return CatDef(cat, "icon_money.png", "钱", "Money", 0.84f, 0.88f, 0.95f);
                default: return CatDef(cat, "ObservedLootItem.png", "物资", "Loot", 0.84f, 0.88f, 0.95f);
            }
        }

        static CatInfo CatDef(Cat c, string icon, string zh, string en, float r, float g, float b)
        {
            return new CatInfo { Icon = icon, Type = GsI18n.IsZh ? zh : en, Color = Col(r, g, b) };
        }

        static Color Col(float r, float g, float b) => new Color(r, g, b, 0.8f);

        static bool IsTypeId(Il2CppSystem.Object obj, string typeId)
        {
            try
            {
                if (obj == null) return false;
                var dict = JsonTypes.TypeTable;
                if (dict == null || !dict.ContainsKey(typeId)) return false;
                var t = Il2CppType.From(obj.GetType());
                return dict[typeId] != null && dict[typeId].IsAssignableFrom(t);
            }
            catch { return false; }
        }

        static bool IsTypeId(Item item, string typeId)
        {
            return IsTypeId((Il2CppSystem.Object)item, typeId);
        }

        static Cat GetSenseType(Item item)
        {
            try
            {
                var t = Il2CppType.From(item.GetType());
                var dict = JsonTypes.TypeTable;
                if (dict == null || t == null) return Cat.All;

                if (Assign(dict, "57864ada245977548638de91", t)) return Cat.Building;
                if (Assign(dict, "57864a66245977548f04a81f", t)) return Cat.Electronics;
                if (Assign(dict, "57864ee62459775490116fc1", t)) return Cat.Energy;
                if (Assign(dict, "57864e4c24597754843f8723", t)) return Cat.Flammable;
                if (Assign(dict, "57864c322459775490116fbf", t)) return Cat.Household;
                if (Assign(dict, "57864c8c245977548867e7f1", t)) return Cat.Medical;
                if (Assign(dict, "57864bb7245977548b3b66c2", t)) return Cat.Tools;
                if (Assign(dict, "57864a3d24597754843f8721", t)) return Cat.Valuables;
                if (Assign(dict, "590c745b86f7743cc433c5f2", t)) return Cat.Others;
                if (Assign(dict, "5448e53e4bdc2d60728b4567", t)) return Cat.Backpacks;
                if (Assign(dict, "5448e54d4bdc2dcc718b4568", t)) return Cat.BodyArmor;
                if (Assign(dict, "5448e5724bdc2ddf718b4568", t)) return Cat.Eyewear;
                if (Assign(dict, "5a341c4686f77469e155819e", t)) return Cat.Facecovers;
                if (Assign(dict, "5a341c4086f77401f2541505", t)) return Cat.Headgear;
                if (Assign(dict, "57bef4c42459772e8d35a53b", t)) return Cat.GearComponents;
                if (Assign(dict, "5b3f15d486f77432d0509248", t)) return Cat.GearComponents;
                if (Assign(dict, "5645bcb74bdc2ded0b8b4578", t)) return Cat.Headsets;
                if (Assign(dict, "5448bf274bdc2dfc2f8b456a", t)) return Cat.SecureContainers;
                if (Assign(dict, "5795f317245977243854e041", t)) return Cat.StorageContainers;
                if (Assign(dict, "5448e5284bdc2dcb718b4567", t)) return Cat.TacticalRigs;
                if (Assign(dict, "550aa4154bdc2dd8348b456b", t)) return Cat.FunctionalMods;
                if (Assign(dict, "55802f3e4bdc2de7118b4584", t)) return Cat.GearMods;
                if (Assign(dict, "5a74651486f7744e73386dd1", t)) return Cat.GearMods;
                if (Assign(dict, "55802f4a4bdc2ddb688b4569", t)) return Cat.VitalParts;
                if (Assign(dict, "5447e1d04bdc2dff2f8b4567", t)) return Cat.MeleeWeapons;
                if (Assign(dict, "543be6564bdc2df4348b4568", t)) return Cat.Throwables;
                if (Assign(dict, "543be5cb4bdc2deb348b4568", t)) return Cat.AmmoPacks;
                if (Assign(dict, "5485a8684bdc2da71d8b4567", t)) return Cat.Rounds;
                if (Assign(dict, "5448e8d64bdc2dce718b4568", t)) return Cat.Drinks;
                if (Assign(dict, "5448e8d04bdc2ddf718b4569", t)) return Cat.Food;
                if (Assign(dict, "5448f3a64bdc2d60728b456a", t)) return Cat.Injectors;
                if (Assign(dict, "5448f3ac4bdc2dce718b4569", t)) return Cat.InjuryTreatment;
                if (Assign(dict, "5448f39d4bdc2d0a728b4568", t)) return Cat.Medkits;
                if (Assign(dict, "5448f3a14bdc2d27728b4569", t)) return Cat.Pills;
                if (Assign(dict, "5c164d2286f774194c5e69fa", t)) return Cat.ElectronicKeys;
                if (Assign(dict, "5c99f98d86f7745c314214b3", t)) return Cat.MechanicalKeys;
                if (Assign(dict, "5448ecbe4bdc2d60728b4568", t)) return Cat.InfoItems;
                if (Assign(dict, "5447e0e74bdc2d3c308b4567", t)) return Cat.SpecialEquipment;
                if (Assign(dict, "616eb7aea207f41933308f46", t)) return Cat.SpecialEquipment;
                if (Assign(dict, "61605ddea09d851a0a0c1bbc", t)) return Cat.SpecialEquipment;
                if (Assign(dict, "5f4fbaaca5573a5ac31db429", t)) return Cat.SpecialEquipment;
                if (Assign(dict, "567849dd4bdc2d150f8b456e", t)) return Cat.Maps;
                if (Assign(dict, "543be5dd4bdc2deb348b4569", t)) return Cat.Money;
            }
            catch { }
            return Cat.All;
        }

        static bool Assign(Il2CppSystem.Collections.Generic.Dictionary<string, Il2CppSystem.Type> dict, string id, Il2CppSystem.Type t)
        {
            try
            {
                Il2CppSystem.Type tt;
                if (dict.TryGetValue(id, out tt) && tt != null && tt.IsAssignableFrom(t)) return true;
            }
            catch { }
            return false;
        }

        // ---------- 资源 ----------
        static string PluginDir()
        {
            try
            {
                var asm = typeof(GsSense).Assembly;
                var loc = asm != null ? asm.Location : null;
                if (!string.IsNullOrEmpty(loc)) return Path.GetDirectoryName(loc) ?? "";
            }
            catch { }
            return "";
        }

        static string AssetDir()
        {
            if (_assetDir != null) return _assetDir;
            try
            {
                var d1 = Path.Combine(PluginDir(), "images");
                if (Directory.Exists(d1)) { _assetDir = d1; return _assetDir; }
            }
            catch { }
            try
            {
                var d2 = Path.Combine(GsConfigIO.Root, "images");
                if (Directory.Exists(d2)) { _assetDir = d2; return _assetDir; }
            }
            catch { }
            _assetDir = Path.Combine(PluginDir(), "images");
            return _assetDir;
        }

        static void EnsureIconsIndexed()
        {
            if (_iconsIndexed) return;
            _iconsIndexed = true;
            try
            {
                string idx = Path.Combine(AssetDir(), "icons.txt");
                if (!File.Exists(idx)) { Debug.LogWarning("[Gamesense] 感知：缺少图标索引 " + idx); return; }
                foreach (var line in File.ReadAllLines(idx, Encoding.UTF8))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var p = line.Split('|');
                    if (p.Length < 3) continue;
                    int w, h;
                    if (!int.TryParse(p[1], out w) || !int.TryParse(p[2], out h)) continue;
                    _iconIndex[p[0].Trim()] = new[] { w, h };
                }
                Debug.Log("[Gamesense] 感知：图标索引 " + _iconIndex.Count + " 个");
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 感知：图标索引读取失败 " + e.Message); }
        }

        static Sprite GetSprite(string name)
        {
            if (string.IsNullOrEmpty(name)) name = "ObservedLootItem.png";
            Sprite sp;
            if (_sprites.TryGetValue(name, out sp)) return sp;

            EnsureIconsIndexed();
            int[] wh;
            if (!_iconIndex.TryGetValue(name, out wh))
            {
                if (name == "ObservedLootItem.png") return null;
                return GetSprite("ObservedLootItem.png");
            }
            try
            {
                string raw = Path.Combine(AssetDir(), Path.GetFileNameWithoutExtension(name) + ".raw");
                if (!File.Exists(raw)) return null;
                byte[] bytes = File.ReadAllBytes(raw);
                int w = wh[0], h = wh[1];
                if (bytes.Length < w * h * 4) return null;
                // 不能用 LoadRawTextureData：48982 的 IL2CPP 没导出 LoadRawTextureDataImplArray 的 ICall，
                // 一调用就抛异常导致图标全是空白色块。改走实测可用的 SetPixels32，并把 PNG 顶到底的行序翻成 Unity 的底到顶。
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                {
                    int src = y * w * 4;
                    int dst = (h - 1 - y) * w;
                    for (int x = 0; x < w; x++)
                    {
                        int o = src + x * 4;
                        px[dst + x] = new Color32(bytes[o], bytes[o + 1], bytes[o + 2], bytes[o + 3]);
                    }
                }
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.SetPixels32(px);
                tex.Apply(false, false);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
                sp.name = name;
                _sprites[name] = sp;
                return sp;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 感知：图标加载失败 " + name + " - " + e.Message);
                _sprites[name] = null;
                return null;
            }
        }

        static void EnsureItems()
        {
            if (_itemsLoaded) return;
            _itemsLoaded = true;
            _rareItems = new HashSet<string>();
            _kappaItems = new HashSet<string>();
            _nonFleaExclude = new HashSet<string>();
            try
            {
                string path = Path.Combine(PluginDir(), "Items.json");
                if (!File.Exists(path))
                {
                    Debug.LogWarning("[Gamesense] 感知：缺少 " + path);
                    return;
                }
                var root = GsJson.Obj(GsJson.Parse(File.ReadAllText(path, Encoding.UTF8)));
                FillSet(root, "RareItems", _rareItems);
                FillSet(root, "KappaItems", _kappaItems);
                FillSet(root, "NonFleaExclude", _nonFleaExclude);
                Debug.Log("[Gamesense] 感知：清单 rare=" + _rareItems.Count + " kappa=" + _kappaItems.Count);
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 感知：清单读取失败 " + e.Message); }
        }

        static void FillSet(Dictionary<string, object> root, string key, HashSet<string> set)
        {
            var arr = GsJson.ListOf(root, key);
            if (arr == null) return;
            for (int i = 0; i < arr.Count; i++)
            {
                string s = arr[i] as string;
                if (!string.IsNullOrEmpty(s)) set.Add(s);
            }
        }

        static string Loc(string id, string zh, string en)
        {
            try
            {
                if (!string.IsNullOrEmpty(id))
                {
                    string s = id.Localized();
                    if (!string.IsNullOrEmpty(s)) return GsFonts.Sanitize(s);
                }
            }
            catch { }
            return GsFonts.Sanitize(GsI18n.IsZh ? zh : en);
        }

        // ---------- DOF 脉冲 ----------
        static void EnsurePrism()
        {
            if (_prism != null) return;
            try
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    _prism = cam.GetComponent<PrismEffects>();
                    if (_prism == null) _prism = cam.GetComponentInParent<PrismEffects>();
                    if (_prism == null) _prism = cam.GetComponentInChildren<PrismEffects>();
                }
            }
            catch { }
        }

        static void StartDof(float radius, float bodyRadius)
        {
            EndDof();
            if (!B("snDof", true)) return;
            EnsurePrism();
            if (_prism == null) return;
            try
            {
                _savedUseDof = _prism.useDof;
                _savedFocusPoint = _prism.dofFocusPoint;
                _savedFocusDistance = _prism.dofFocusDistance;
                _savedNearFocus = _prism.dofNearFocusDistance;
                _savedBokeh = _prism.dofBokehFactor;
                _savedRadius = _prism.dofRadius;
                _savedDofValid = true;

                _prism.debugDofPass = false;
                _prism.dofForceEnableMedian = false;
                _prism.dofBokehFactor = 157f;
                _prism.dofFocusDistance = 2f;
                _prism.dofNearFocusDistance = 100f;
                _prism.dofRadius = 0f;
                _prism.dofFocusPoint = 0f;
                _prism.useDof = true;
                _dofActive = true;
                _dofWave = 0f;
            }
            catch { }
        }

        static void UpdateDof(float dt)
        {
            if (!_dofActive || _prism == null) return;
            if (!B("snDof", true)) { EndDof(); return; }
            try
            {
                float speed = Mathf.Max(1f, F("snSpeed", 20f));
                float maxR = Mathf.Max(F("snRadius", 10f), F("snBodyRadius", 20f));
                _dofWave += speed * dt;
                if (_dofWave > maxR) _dofWave = maxR;
                _prism.dofFocusPoint = _dofWave - _prism.dofFocusDistance;
                if (_prism.dofRadius < 0.5f) _prism.dofRadius += 2f * dt;
                if (_dofWave >= maxR)
                {
                    _prism.dofRadius -= 0.5f * dt;
                    if (_prism.dofRadius <= 0.001f) EndDof();
                }
            }
            catch { EndDof(); }
        }

        static void EndDof()
        {
            if (!_dofActive) return;
            _dofActive = false;
            if (_prism != null)
            {
                try
                {
                    if (_savedDofValid)
                    {
                        _prism.useDof = _savedUseDof;
                        _prism.dofFocusPoint = _savedFocusPoint;
                        _prism.dofFocusDistance = _savedFocusDistance;
                        _prism.dofNearFocusDistance = _savedNearFocus;
                        _prism.dofBokehFactor = _savedBokeh;
                        _prism.dofRadius = _savedRadius;
                    }
                    else _prism.useDof = false;
                }
                catch { }
            }
            _savedDofValid = false;
        }

        // ---------- 绘制 ----------
        static Camera GetCam(float now)
        {
            if (_cam != null && now < _camNext) return _cam;
            _camNext = now + 0.5f;
            try { _cam = Camera.main; } catch { _cam = null; }
            return _cam;
        }

        static void Hide(UiMark m)
        {
            if (m != null && m.Active)
            {
                m.Active = false;
                if (m.Root != null && m.Root.gameObject.activeSelf) m.Root.gameObject.SetActive(false);
            }
        }

        static void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++) Hide(_pool[i]);
            HideLightsFrom(0);
        }

        static bool W2S(Camera cam, Vector3 wp, float camW, float camH, float canvasW, float canvasH, out Vector2 v)
        {
            v = Vector2.zero;
            Vector3 s;
            try { s = cam.WorldToScreenPoint(wp); } catch { return false; }
            if (s.z <= 0.05f) return false;
            v = new Vector2(s.x / camW * canvasW, (1f - s.y / camH) * canvasH);
            return true;
        }

        public static void Draw()
        {
            if (!_built) return;
            if (!B("snOn", true) || _entries.Count == 0)
            {
                HideAll();
                return;
            }

            float now = Time.unscaledTime;
            var cam = GetCam(now);
            if (cam == null) { HideAll(); return; }
            float canvasW = _root.rect.width;
            float canvasH = _root.rect.height;
            float camW = cam.pixelWidth;
            float camH = cam.pixelHeight;
            if (camW < 1f || camH < 1f || canvasW < 1f || canvasH < 1f) { HideAll(); return; }

            bool textOn = I("snMode", 0) == 0;
            float iconSize = Mathf.Clamp(F("snIconSize", 32f), 16f, 64f);
            float exfilIconSize = Mathf.Clamp(F("snExfilIconSize", 24f), 12f, 80f);
            float textSize = Mathf.Clamp(F("snTextSize", 11f), 8f, 18f);
            float scaleClamp = Mathf.Clamp(F("snScaleClamp", 3f), 1f, 4f);
            float offset = F("snOffset", 0.22f);
            float exfilOffset = F("snExfilOffset", 1.6f);
            bool glowOn = B("snGlow", true);
            float glowInt = Mathf.Clamp(F("snGlowInt", 0.6f), 0f, 5f);
            float glowRange = Mathf.Clamp(F("snGlowRange", 2.5f), 0.2f, 30f);
            float exfilGlowInt = Mathf.Clamp(F("snExfilGlowInt", 1.0f), 0f, 5f);
            float exfilGlowRange = Mathf.Clamp(F("snExfilGlowRange", 50f), 1f, 100f);

            bool updateDist = now >= _distTextNext;
            if (updateDist) _distTextNext = now + 0.3f;

            Vector3 camPos = Vector3.zero;
            try { camPos = cam.transform.position; } catch { }

            int used = 0;
            for (int i = 0; i < _entries.Count && used < _pool.Count; i++)
            {
                Entry e = _entries[i];
                if (e == null) continue;
                if (now < e.StartAt || now >= e.EndAt) continue;

                float enter = Mathf.Clamp01((now - e.StartAt) * FadeSpeed);
                float leave = Mathf.Clamp01((e.EndAt - now) * FadeSpeed);
                float alpha = Mathf.Min(enter, leave);
                if (alpha <= 0.001f) continue;

                Vector3 wp;
                if (!EntryPos(e, offset, exfilOffset, out wp)) continue;

                Vector2 sp;
                if (!W2S(cam, wp, camW, camH, canvasW, canvasH, out sp)) continue;
                if (sp.x < -40f || sp.x > canvasW + 40f || sp.y < -40f || sp.y > canvasH + 40f) continue;

                float dist = Vector3.Distance(camPos, wp);
                float scale = Mathf.Clamp(dist / 30f, 0.85f, scaleClamp);
                bool isExfil = e.Kind == 4;
                float exfilScale = Mathf.Clamp(dist / 80f, 0.85f, 1.5f);
                float uiScale = isExfil ? exfilScale : scale;
                float px = (isExfil ? exfilIconSize : iconSize) * uiScale;

                var m = _pool[used];
                used++;
                m.Active = true;
                if (!m.Root.gameObject.activeSelf) m.Root.gameObject.SetActive(true);
                m.Root.anchoredPosition = new Vector2(sp.x, -sp.y);
                m.Cg.alpha = alpha;

                m.Icon.sprite = GetSprite(e.Icon);
                m.Icon.color = new Color(e.Color.r, e.Color.g, e.Color.b, 1f);
                m.Icon.rectTransform.sizeDelta = new Vector2(px, px);

                if (textOn)
                {
                    float fs = textSize * Mathf.Lerp(0.9f, 1.12f, Mathf.Clamp01((uiScale - 0.85f) / 1.65f));
                    m.Type.gameObject.SetActive(true);
                    m.Name.gameObject.SetActive(true);
                    m.Desc.gameObject.SetActive(true);

                    string typeText = e.Type;
                    if (updateDist)
                    {
                        e.Dist = dist;
                        if (!string.IsNullOrEmpty(typeText))
                        {
                            int cut = typeText.LastIndexOf(" · ", StringComparison.Ordinal);
                            if (cut > 0) typeText = typeText.Substring(0, cut);
                            typeText = typeText + " · " + Mathf.RoundToInt(dist) + "m";
                            e.Type = typeText;
                        }
                    }

                    m.Type.fontSize = fs * 0.92f;
                    m.Type.color = new Color(e.Color.r, e.Color.g, e.Color.b, 1f);
                    m.Type.text = typeText;
                    m.Type.rectTransform.anchoredPosition = new Vector2(0f, -px * 0.5f - 2f);

                    m.Name.fontSize = fs * 1.12f;
                    m.Name.color = new Color(0.84f, 0.88f, 0.95f, 1f);
                    m.Name.text = e.Name ?? "";
                    m.Name.rectTransform.anchoredPosition = new Vector2(0f, -px * 0.5f - 15f);

                    m.Desc.fontSize = fs * 0.90f;
                    m.Desc.color = new Color(0.84f, 0.88f, 0.95f, 0.92f);
                    m.Desc.text = e.Desc ?? "";
                    m.Desc.rectTransform.anchoredPosition = new Vector2(0f, -px * 0.5f - 31f);
                }
                else
                {
                    m.Type.gameObject.SetActive(false);
                    m.Name.gameObject.SetActive(false);
                    m.Desc.gameObject.SetActive(false);
                }

                if (glowOn && used <= 96)
                    UpdateGlow(used - 1, e, alpha, glowInt, glowRange, exfilGlowInt, exfilGlowRange);
                else
                    HideLight(used - 1);
            }

            for (int i = used; i < _pool.Count; i++) Hide(_pool[i]);
            HideLightsFrom(glowOn ? Mathf.Min(used, 96) : 0);
        }

        // ---------- 物体发光高亮（原版 AmandsSense 的 Light 组件）----------
        static void UpdateGlow(int idx, Entry e, float alpha, float intensity, float range,
            float exfilIntensity, float exfilRange)
        {
            try
            {
                Vector3 lp;
                if (!EntryBasePos(e, out lp))
                {
                    HideLight(idx);
                    return;
                }
                Light l = GetLight(idx);
                if (l == null) return;
                if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);
                l.enabled = true;
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.color = new Color(e.Color.r, e.Color.g, e.Color.b, 1f);
                bool ex = e.Kind == 4;
                l.range = ex ? exfilRange : range;
                l.intensity = (ex ? exfilIntensity : intensity) * alpha;
                l.transform.position = lp;
            }
            catch { HideLight(idx); }
        }

        static Light GetLight(int idx)
        {
            while (_lightPool.Count <= idx)
            {
                var go = new GameObject("senseLight" + _lightPool.Count);
                go.transform.SetParent(_lightRoot, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.intensity = 0f;
                go.SetActive(false);
                _lightPool.Add(l);
            }
            return _lightPool[idx];
        }

        static void HideLight(int idx)
        {
            if (idx < 0 || idx >= _lightPool.Count) return;
            var l = _lightPool[idx];
            if (l == null) return;
            l.intensity = 0f;
            if (l.gameObject.activeSelf) l.gameObject.SetActive(false);
        }

        static void HideLightsFrom(int from)
        {
            for (int i = Mathf.Max(0, from); i < _lightPool.Count; i++) HideLight(i);
        }

        static bool EntryBasePos(Entry e, out Vector3 lp)
        {
            lp = e.Pos;
            try
            {
                if (e.Kind == 1)
                {
                    if (e.Loot == null || e.Loot.gameObject == null || !e.Loot.gameObject.activeInHierarchy || e.Loot.Item == null)
                        return false;
                    lp = e.Loot.transform.position;
                    return true;
                }
                if (e.Kind == 2)
                {
                    if (e.Cont == null || e.Cont.gameObject == null || !e.Cont.gameObject.activeInHierarchy)
                        return false;
                    lp = e.Cont.transform.position;
                    return true;
                }
                if (e.Kind == 3)
                {
                    if (e.Body == null) return false;
                    Vector3 bp;
                    if (e.Body.Player != null && TryGetBodyPos(e.Body.Player, out bp)) e.Body.LastPos = bp;
                    lp = e.Body.LastPos;
                    return true;
                }
                if (e.Kind == 4)
                {
                    if (e.Exfil == null || e.Exfil.gameObject == null) return false;
                    lp = e.Exfil.transform.position;
                    return true;
                }
            }
            catch { return false; }
            return false;
        }

        static bool EntryPos(Entry e, float offset, float exfilOffset, out Vector3 wp)
        {
            wp = e.Pos;
            try
            {
                if (e.Kind == 1)
                {
                    if (e.Loot == null || e.Loot.gameObject == null || !e.Loot.gameObject.activeInHierarchy || e.Loot.Item == null)
                        return false;
                    wp = e.Loot.transform.position + Vector3.up * e.HeightAdd;
                    return true;
                }
                if (e.Kind == 2)
                {
                    if (e.Cont == null || e.Cont.gameObject == null || !e.Cont.gameObject.activeInHierarchy)
                        return false;
                    wp = e.Cont.transform.position + Vector3.up * e.HeightAdd;
                    return true;
                }
                if (e.Kind == 3)
                {
                    if (e.Body == null) return false;
                    Vector3 bp;
                    if (e.Body.Player != null && TryGetBodyPos(e.Body.Player, out bp)) e.Body.LastPos = bp;
                    wp = e.Body.LastPos + Vector3.up * e.HeightAdd;
                    return true;
                }
                if (e.Kind == 4)
                {
                    if (e.Exfil == null || e.Exfil.gameObject == null) return false;
                    wp = e.Exfil.transform.position + Vector3.up * exfilOffset;
                    return true;
                }
            }
            catch { return false; }
            return false;
        }
    }
}
#endif