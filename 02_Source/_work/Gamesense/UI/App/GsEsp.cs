// GsEsp.cs — ESP v3 绘制层
// 设计目标：
//   · 2D/3D/四角框、填色、外描边、真实骨骼（按 PlayerBones 实时姿态）、头圈
//   · 可见 / 被遮挡 两套颜色（pOcclColor），可选只显示可见目标（eVisibleOnly）
//   · 总血量竖条 + 血量数字、护甲/头盔等级与耐久、武器名、弹药条
//   · 状态标记：瞄准、搜刮、蹲伏、趴下、冲刺、遮挡
//   · 尸体独立 2D 标记（从 GameWorld.LootList 的 Corpse 扫描）
//   · 战利品标签（沿用 v2 的距离过滤/价值档位/价格）
//   · FOV 圈
// 所有值都直接读 GsVars 的真实配置，与预览共用同一套 key。
#if UNITY_EDITOR

namespace Gamesense.UI
{
    public static class GsEsp
    {
        public static bool Ready => false;   // 编辑器里没有 ESP 画布，Draw 是空桩
        public static void Init() { }
        public static void Draw() { }
    }
}

#else

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsEsp
    {
        const int Order = 7000;
        const int PoolSize = 48;
        const int CorpsePoolSize = 24;
        const int LootPoolSize = 64;
        const int MaxLootLabels = 20;
        const int RingSegs = 40;
        // 逐关节遮挡射线每帧最多 6 条（所有人物共享该预算），避免 20+ 敌人时同帧爆发几百条 Linecast
        const int JointVisBudget = 6;
        static int _visStart;
        static int _visLastCount;

        // 与预览（GsEspPreview）完全一致的 18 关节骨骼拓扑
        static readonly int[] SkelSegA = { 1, 2, 3, 4, 3, 6, 7, 3, 9, 10, 5, 12, 13, 5, 15, 16 };
        static readonly int[] SkelSegB = { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17 };
        static readonly int[] SkelDotIdx = { 1, 3, 5, 7, 10, 13, 16, 8, 11 };
        static readonly Vector3[] _jw = new Vector3[18];
        static readonly Vector2[] _jp = new Vector2[18];
        static readonly bool[] _jok = new bool[18];
        static readonly bool[] _jps = new bool[18];

        class Box
        {
            public RectTransform Root;
            public Image Fill;
            public Image Top, Bottom, Left, Right;
            public Image[] Seg = new Image[12];
            public Image[] Sk = new Image[20];
            public Image[] HR = new Image[12];
            public Image[] Dots = new Image[9];
            public TMP_Text Label, Sub, HpNum, Marks;
            public Image HpBg, HpFill;
            public Image AmmoBg, AmmoFill;
            public Image OutTop, OutBottom, OutLeft, OutRight;

            // 逐关节遮挡缓存（10Hz 刷新，判定方式与预览平面裁切对应）
            public bool[] JHid = new bool[18];
            public bool HeadHid;
            public IntPtr VisOwner;
            public byte VisCursor;

            public string CurTop = "", CurSub = "", CurMarks = "";
            public string ShownTop = "", ShownSub = "", ShownMarks = "", ShownHpNum = "";
            public int LastLabelFlags = -1, LastSubFlags = -1, LastMarksKey = -1;
            public int LastDistInt = -1, LastHpInt = -1, LastAmmo = -1, LastAmmoMax = -1;
            public int LastArmorPct = -1, LastHelmetPct = -1, LastArmorCls = -1, LastHelmetCls = -1;
            public string LastWeapon = "";
            public EspKind LastKind = EspKind.Me;
            public string LastNick = "";
            public float LastLabelFont = -1f, LastSubFont = -1f, LastHpNumFont = -1f, LastMarksFont = -1f;
            public Color LastTopCol, LastSubCol, LastMarksCol, LastHpNumCol;
            public bool HasTopCol, HasSubCol, HasMarksCol, HasHpNumCol;
            public bool On;
        }

        class CorpseBox
        {
            public RectTransform Root;
            public Image Fill;
            public Image Top, Bottom, Left, Right;
            public TMP_Text Label, Sub;
            public string CurTop = "", CurSub = "";
            public string ShownTop = "", ShownSub = "";
            public float LastLabelFont = -1f, LastSubFont = -1f;
            public Color LastTopCol, LastSubCol;
            public bool HasTopCol, HasSubCol;
            public int LastDist = -1, LastRoleKey = -1, LastVis = -1;
            public bool On;
        }

        class LootBox
        {
            public RectTransform Root;
            public Image Dot;
            public TMP_Text Label;
            public long LastKey;
            public float LastFont = -1f;
        }

        static Canvas _cv;
        static RectTransform _root;
        static readonly List<Box> _pool = new List<Box>(PoolSize);
        static readonly List<CorpseBox> _corpsePool = new List<CorpseBox>(CorpsePoolSize);
        static readonly List<LootBox> _loot = new List<LootBox>(LootPoolSize);
        static readonly List<Image> _ring = new List<Image>(RingSegs);
        static RawImage _fovFill;
        static Texture2D _fovTex;
        static readonly StringBuilder _sb = new StringBuilder(256);
        static bool _built;

        static Camera _cam;
        static float _camNext;
        static bool _logged;

        public static bool Ready => _built;

        public static void Init()
        {
            if (_built) return;
            Build();
        }

        static void Build()
        {
            var go = new GameObject("GsEspCanvas");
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

            // FOV 径向渐变圆盘：只烘一次「中心透明 → 边缘更实」的白色 alpha 纹理，
            // 实际颜色和透明度由 RawImage.color 实时乘上去（改色/拉透明度不用重建纹理）。
            BuildFovFill();

            for (int i = 0; i < PoolSize; i++) _pool.Add(MakeBox(i));
            for (int i = 0; i < CorpsePoolSize; i++) _corpsePool.Add(MakeCorpseBox(i));
            for (int i = 0; i < LootPoolSize; i++) _loot.Add(MakeLootBox(i));
            for (int i = 0; i < RingSegs; i++)
            {
                var seg = MakeImage(_root, "ring" + i);
                seg.gameObject.SetActive(false);
                _ring.Add(seg);
            }

            _built = true;
            HideAll();
        }

        static void BuildFovFill()
        {
            const int N = 128;
            if (_fovTex == null)
            {
                _fovTex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                _fovTex.wrapMode = TextureWrapMode.Clamp;
                _fovTex.filterMode = FilterMode.Bilinear;
                var px = new Color32[N * N];
                float feather = 1.6f / N;
                for (int y = 0; y < N; y++)
                {
                    for (int x = 0; x < N; x++)
                    {
                        float dx = (x + 0.5f) / N * 2f - 1f;
                        float dy = (y + 0.5f) / N * 2f - 1f;
                        float rr = Mathf.Sqrt(dx * dx + dy * dy);
                        float a = 0f;
                        if (rr <= 1f)
                        {
                            // 中心几乎全透明，越靠边越实，最外圈再提亮成清晰边界
                            float body = 0.03f + 0.80f * Mathf.Pow(rr, 1.55f);
                            float rim = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.90f, 1f, rr));
                            a = Mathf.Clamp01(body + rim * 0.45f);
                            if (rr > 1f - feather) a *= Mathf.Clamp01((1f - rr) / feather);
                        }
                        px[y * N + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                    }
                }
                _fovTex.SetPixels32(px);
                _fovTex.Apply(false, false);
            }
            var frt = GsUI.Rect(_root, "fovfill");
            frt.anchorMin = frt.anchorMax = new Vector2(0.5f, 0.5f);
            frt.pivot = new Vector2(0.5f, 0.5f);
            frt.anchoredPosition = Vector2.zero;
            frt.sizeDelta = new Vector2(10f, 10f);
            _fovFill = frt.gameObject.AddComponent<RawImage>();
            _fovFill.texture = _fovTex;
            _fovFill.raycastTarget = false;
            _fovFill.enabled = false;
        }

        static Image MakeImage(Transform p, string n)
        {
            var rt = GsUI.Rect(p, n);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.raycastTarget = false;
            img.color = Color.white;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(1f, 1f);
            rt.gameObject.SetActive(false);
            return img;
        }

        static LootBox MakeLootBox(int idx)
        {
            var lb = new LootBox();
            var root = GsUI.Rect(_root, "loot" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(7f, 7f);
            root.gameObject.SetActive(false);
            lb.Root = root;

            var dot = GsUI.Rect(root, "dot");
            var img = dot.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.White;
            img.raycastTarget = false;
            img.color = Color.white;
            dot.anchorMin = dot.anchorMax = new Vector2(0f, 1f);
            dot.pivot = new Vector2(0f, 1f);
            dot.anchoredPosition = Vector2.zero;
            dot.sizeDelta = new Vector2(7f, 7f);
            lb.Dot = img;

            var lbl = GsUI.Txt(root, "lbl", "", 11f, Color.white, TextAlignmentOptions.MidlineLeft);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(10f, -3.5f);
            lrt.sizeDelta = new Vector2(220f, 14f);
            lbl.richText = false;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
            lbl.gameObject.SetActive(false);
            lb.Label = lbl;
            return lb;
        }

        static Box MakeBox(int idx)
        {
            var b = new Box();
            var root = GsUI.Rect(_root, "esp" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(40f, 80f);
            root.gameObject.SetActive(false);
            b.Root = root;

            b.Fill = MakeImage(root, "fill");
            b.Top = MakeImage(root, "top");
            b.Bottom = MakeImage(root, "bottom");
            b.Left = MakeImage(root, "left");
            b.Right = MakeImage(root, "right");

            for (int i = 0; i < b.Seg.Length; i++) b.Seg[i] = MakeImage(root, "seg" + i);
            for (int i = 0; i < b.Sk.Length; i++) b.Sk[i] = MakeImage(root, "sk" + i);
            for (int i = 0; i < b.HR.Length; i++) b.HR[i] = MakeImage(root, "hr" + i);
            for (int i = 0; i < b.Dots.Length; i++) b.Dots[i] = MakeImage(root, "skd" + i);

            b.HpBg = MakeImage(root, "hpbg");
            b.HpFill = MakeImage(root, "hpfill");
            b.AmmoBg = MakeImage(root, "ammobg");
            b.AmmoFill = MakeImage(root, "ammofill");

            b.OutTop = MakeImage(root, "otop");
            b.OutBottom = MakeImage(root, "obot");
            b.OutLeft = MakeImage(root, "oleft");
            b.OutRight = MakeImage(root, "oright");

            var lbl = GsUI.Txt(root, "lbl", "", 12f, Color.white, TextAlignmentOptions.Center);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 2f);
            lrt.sizeDelta = new Vector2(360f, 16f);
            lbl.richText = false;
            lbl.enableWordWrapping = false;
            b.Label = lbl;

            var sub = GsUI.Txt(root, "sub", "", 11f, Color.white, TextAlignmentOptions.Center);
            var srt = sub.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -8f);
            srt.sizeDelta = new Vector2(360f, 15f);
            sub.richText = false;
            sub.enableWordWrapping = false;
            b.Sub = sub;

            var hpnum = GsUI.Txt(root, "hpnum", "", 11f, Color.white, TextAlignmentOptions.Right);
            var hrt = hpnum.rectTransform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(0f, 1f);
            hrt.pivot = new Vector2(1f, 1f);
            hrt.anchoredPosition = new Vector2(-11f, 0f);
            hrt.sizeDelta = new Vector2(30f, 16f);
            hpnum.richText = false;
            hpnum.enableWordWrapping = false;
            b.HpNum = hpnum;

            var marks = GsUI.Txt(root, "marks", "", 10.5f, Color.white, TextAlignmentOptions.TopLeft);
            var mrt = marks.rectTransform;
            mrt.anchorMin = mrt.anchorMax = new Vector2(0f, 1f);
            mrt.pivot = new Vector2(0f, 1f);
            mrt.anchoredPosition = new Vector2(8f, -2f);
            mrt.sizeDelta = new Vector2(120f, 28f);
            marks.richText = false;
            marks.enableWordWrapping = false;
            marks.overflowMode = TextOverflowModes.Overflow;
            b.Marks = marks;

            return b;
        }

        static CorpseBox MakeCorpseBox(int idx)
        {
            var c = new CorpseBox();
            var root = GsUI.Rect(_root, "corpse" + idx);
            root.anchorMin = root.anchorMax = new Vector2(0f, 1f);
            root.pivot = new Vector2(0f, 1f);
            root.sizeDelta = new Vector2(40f, 20f);
            root.gameObject.SetActive(false);
            c.Root = root;

            c.Fill = MakeImage(root, "fill");
            c.Top = MakeImage(root, "top");
            c.Bottom = MakeImage(root, "bottom");
            c.Left = MakeImage(root, "left");
            c.Right = MakeImage(root, "right");

            var lbl = GsUI.Txt(root, "lbl", "", 11f, Color.white, TextAlignmentOptions.Center);
            var lrt = lbl.rectTransform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0.5f, 1f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.anchoredPosition = new Vector2(0f, 3f);
            lrt.sizeDelta = new Vector2(220f, 16f);
            lbl.richText = false;
            lbl.enableWordWrapping = false;
            lbl.overflowMode = TextOverflowModes.Ellipsis;
            c.Label = lbl;

            var sub = GsUI.Txt(root, "sub", "", 10f, Color.white, TextAlignmentOptions.Center);
            var srt = sub.rectTransform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -2f);
            srt.sizeDelta = new Vector2(160f, 14f);
            sub.richText = false;
            sub.enableWordWrapping = false;
            c.Sub = sub;
            return c;
        }

        static Camera Cam()
        {
            float now = Time.unscaledTime;
            if (_cam != null && now < _camNext) return _cam;
            _camNext = now + 0.5f;
            try { _cam = Camera.main; } catch { _cam = null; }
            return _cam;
        }

        static void HideAll()
        {
            for (int i = 0; i < _pool.Count; i++) Hide(_pool[i]);
            for (int i = 0; i < _corpsePool.Count; i++) HideCorpse(_corpsePool[i]);
            for (int i = 0; i < _loot.Count; i++)
                if (_loot[i].Root != null && _loot[i].Root.gameObject.activeSelf)
                    _loot[i].Root.gameObject.SetActive(false);
        }

        static void Hide(Box b)
        {
            if (b == null) return;
            b.LastLabelFlags = -1; b.LastSubFlags = -1; b.LastMarksKey = -1;
            if (b.On || (b.Root != null && b.Root.gameObject.activeSelf))
            {
                b.On = false;
                if (b.Root != null && b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(false);
            }
        }

        static void HideCorpse(CorpseBox c)
        {
            if (c == null) return;
            if (c.On || (c.Root != null && c.Root.gameObject.activeSelf))
            {
                c.On = false;
                c.LastDist = -1; c.LastRoleKey = -1; c.LastVis = -1;
                if (c.Root != null && c.Root.gameObject.activeSelf) c.Root.gameObject.SetActive(false);
            }
        }

        static Color Pick(string name)
        {
            switch (name)
            {
                case "Red":    return new Color(1f, 0.28f, 0.32f, 1f);
                case "Green":  return new Color(0.32f, 0.95f, 0.48f, 1f);
                case "Purple": return new Color(0.72f, 0.45f, 1f, 1f);
                case "Orange": return new Color(1f, 0.62f, 0.22f, 1f);
                default:       return new Color(0.36f, 0.72f, 1f, 1f);
            }
        }

        static Color ParseHex(string hex, Color def)
        {
            try
            {
                if (!string.IsNullOrEmpty(hex))
                {
                    if (hex[0] != '#') hex = "#" + hex;
                    Color c;
                    if (ColorUtility.TryParseHtmlString(hex, out c)) return c;
                }
            }
            catch { }
            return def;
        }

        static Color KindColor(EspKind k)
        {
            switch (k)
            {
                case EspKind.PmcBear: return new Color(0.96f, 0.48f, 0.24f, 1f);
                case EspKind.PmcUsec: return new Color(0.34f, 0.68f, 1.00f, 1f);
                case EspKind.Scav:    return new Color(0.95f, 0.82f, 0.30f, 1f);
                case EspKind.Gifter:  return new Color(1.00f, 0.55f, 0.85f, 1f);
                case EspKind.Raider:  return new Color(1.00f, 0.58f, 0.20f, 1f);
                case EspKind.Rogue:   return new Color(0.24f, 0.86f, 0.80f, 1f);
                case EspKind.Boss:    return new Color(0.88f, 0.32f, 0.95f, 1f);
                case EspKind.Other:   return new Color(0.78f, 0.80f, 0.84f, 1f);
                default:              return Color.white;
            }
        }

        static string RoleTag(EspKind k)
        {
            switch (k)
            {
                case EspKind.PmcBear: return "BEAR";
                case EspKind.PmcUsec: return "USEC";
                case EspKind.Scav:    return "SCAV";
                case EspKind.Gifter:  return "SANTA";
                case EspKind.Raider:  return "RAIDER";
                case EspKind.Rogue:   return "ROGUE";
                case EspKind.Boss:    return "BOSS";
                case EspKind.Other:   return "AI";
                default:              return "";
            }
        }

        static string T(string zh, string en) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        static bool Pass(EspKind k)
        {
            var r = GsVars.Get("eFaction");
            if (r == null || r.Opts == null || r.Opts.Count == 0) return true;
            if (r.Checked == null || r.Checked.Count == 0) return true;
            if (r.Checked.Count > 0 && r.Checked[0]) return true;
            bool hit = false;
            for (int i = 1; i < r.Opts.Count && i < r.Checked.Count; i++)
            {
                if (!r.Checked[i]) continue;
                string o = r.Opts[i];
                if (string.Equals(o, "PMC", StringComparison.OrdinalIgnoreCase) &&
                    (k == EspKind.PmcBear || k == EspKind.PmcUsec)) hit = true;
                else if (string.Equals(o, "Scav", StringComparison.OrdinalIgnoreCase) &&
                    (k == EspKind.Scav || k == EspKind.Gifter)) hit = true;
                else if (string.Equals(o, "Boss", StringComparison.OrdinalIgnoreCase) && k == EspKind.Boss) hit = true;
                else if (string.Equals(o, "Raider", StringComparison.OrdinalIgnoreCase) && k == EspKind.Raider) hit = true;
                else if (string.Equals(o, "Rogue", StringComparison.OrdinalIgnoreCase) && k == EspKind.Rogue) hit = true;
            }
            return hit;
        }

        // ==================== 主绘制 ====================
        public static void Draw()
        {
            if (!_built) return;

            bool show = GsVars.B("pEsp", true) && GsWorld.InRaid;
            if (!show) { HideAll(); return; }

            var cam = Cam();
            if (cam == null) { HideAll(); return; }

            float s = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;
            float canvasW = _root.rect.width;
            float canvasH = _root.rect.height;
            float camW = cam.pixelWidth;
            float camH = cam.pixelHeight;
            if (camW < 1f || camH < 1f || canvasW < 1f || canvasH < 1f) { HideAll(); return; }

            if (!_logged)
            {
                _logged = true;
                Debug.Log("[Gamesense] ESP v3 环境 Screen=" + Screen.width + "x" + Screen.height
                          + " Cam=" + camW + "x" + camH
                          + " Canvas=" + Mathf.RoundToInt(canvasW) + "x" + Mathf.RoundToInt(canvasH)
                          + " UiScale=" + s.ToString("0.00"));
            }

            Vector3 camPos = cam.transform.position;

            // ---- 读取当前 ESP 配置（与预览共用同一套 key） ----
            string style = GsVars.Opt("eBoxStyle", "2D Box");
            int boxStyle = 1;
            if (string.Equals(style, "Off", StringComparison.OrdinalIgnoreCase)) boxStyle = 0;
            else if (style.IndexOf("3D", StringComparison.OrdinalIgnoreCase) >= 0) boxStyle = 2;
            else if (style.IndexOf("Corner", StringComparison.OrdinalIgnoreCase) >= 0) boxStyle = 3;
            bool boxOn = GsVars.B("eBox", true) && boxStyle != 0;
            bool fillOn = GsVars.B("eFill", false);
            float fillA = Mathf.Clamp01(GsVars.F("eFillOpacity", 18f) / 100f * 0.85f);
            float thick = Mathf.Max(1.1f, GsVars.F("eThick", 1f));
            bool nameOn = GsVars.B("pName", true);
            bool roleOn = GsVars.B("pRoleTag", true);
            bool distOn = GsVars.B("pDist", true);
            bool hpOn = GsVars.B("pHealth", true);
            bool hpNumOn = GsVars.B("pHealthNum", true);
            bool skelOn = GsVars.B("pSkeleton", true);
            bool headOn = GsVars.B("eHead", true);
            bool outlineOn = GsVars.B("pOutline", false);
            bool factionCol = GsVars.B("eFactionCol", false);
            bool visibleOnly = GsVars.B("eVisibleOnly", false);

            bool armorOn = GsVars.B("eArmor", true);
            bool helmetOn = GsVars.B("eHelmet", true);
            bool weaponOn = GsVars.B("eWeapon", true);
            bool ammoBarOn = GsVars.B("eAmmoBar", true);
            bool chamsOn = GsVars.B("eChams", true);

            bool lootOn = GsVars.B("lEsp", true);
            bool corpseOn = GsVars.B("eCorpse", false);
            float distMax = GsVars.F("pRender", 200f);
            float font = Mathf.Clamp(GsVars.F("eFontSize", 12f), 8f, 20f);

            Color baseCol = ParseHex(GsVars.Col("pColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            Color occlCol = ParseHex(GsVars.Col("pOcclColor", "#A78BFA"), new Color(0.65f, 0.55f, 0.98f, 1f));
            // 骨架跟随上色霓虹色：可见层用 chams 可见色，遮挡层用 chams 不可见色
            Color chamVis = ParseHex(GsVars.Col("chVisColor", "#4DA3FF"), new Color(0.30f, 0.64f, 1f, 1f));
            Color chamHid = ParseHex(GsVars.Col("chHidColor", "#B14DFF"), new Color(0.69f, 0.30f, 1f, 1f));

            // ==================== 活人 ====================
            int used = 0;
            var list = GsWorld.Entities;
            for (int i = 0; i < list.Count && used < _pool.Count; i++)
            {
                var e = list[i];
                if (e.Kind == EspKind.Me || !e.Alive) continue;
                if (!Pass(e.Kind)) continue;
                if (visibleOnly && !e.Visible) continue;

                Vector3 feet = e.Feet;
                Vector3 headCenter = e.HeadCenter;
                Vector3 rootRight = Vector3.right;
                Vector3 forward = Vector3.forward;
                var br = e.Bones;
                if (br != null)
                {
                    Vector3 v;
                    if (GsWorld.TryRoot(br.Root, out v)) feet = v;
                    if (GsWorld.TryHeadCenter(br, out v)) headCenter = v;
                    try
                    {
                        var rt = br.Root;
                        if (rt != null) { rootRight = rt.right; forward = rt.forward; }
                    }
                    catch { }
                }
                float dist = Vector3.Distance(camPos, feet);
                if (dist <= 0.05f || dist > distMax) continue;

                BuildJoints(e, feet, headCenter, rootRight);
                Vector3 headTop = _jw[0];

                // 与预览一致的方框：18 个关节投影的外包围盒 + 固定留白
                float minX = 99999f, minY = 99999f, maxX = -99999f, maxY = -99999f;
                int pc = 0;
                for (int j = 0; j < 18; j++)
                {
                    Vector2 pv = Vector2.zero;
                    bool ok = _jok[j] && W2S(cam, _jw[j], camW, camH, canvasW, canvasH, out pv);
                    _jps[j] = ok;
                    if (ok)
                    {
                        _jp[j] = pv;
                        if (pv.x < minX) minX = pv.x;
                        if (pv.x > maxX) maxX = pv.x;
                        if (pv.y < minY) minY = pv.y;
                        if (pv.y > maxY) maxY = pv.y;
                        pc++;
                    }
                }
                if (pc < 4) continue;
                // 镜头身后直接剔除（否则 W2S 会把人物投到屏幕边缘）
                Vector3 hs, fs;
                try
                {
                    hs = cam.WorldToScreenPoint(headTop);
                    fs = cam.WorldToScreenPoint(feet);
                }
                catch { continue; }
                if (hs.z <= 0.05f || fs.z <= 0.05f) continue;

                // 不做屏幕边缘夹取：完全在屏幕外就剔除，部分出屏就让框跟着人物一起移出去
                float left = minX - 9f;
                float top = minY - 8f;
                float right = maxX + 9f;
                float bottom = maxY + 7f;
                if (right - left < 12f) right = left + 12f;
                if (bottom - top < 24f) bottom = top + 24f;
                if (right < -2f || left > canvasW + 2f || bottom < -2f || top > canvasH + 2f) continue;
                float boxW = right - left;
                float boxH = bottom - top;
                if (boxH < 6f) continue;

                // 颜色语义与预览一致：方框/文字永远用主色；仅骨骼/头圈按关节遮挡分可见/不可见色
                Color boxCol = factionCol ? KindColor(e.Kind) : baseCol;
                Color hidCol = visibleOnly ? boxCol : (chamsOn ? chamHid : occlCol);
                Color visCol = chamsOn ? chamVis : boxCol;

                int boxIdx = used;
                var b = _pool[used++];
                b.On = true;
                if (!b.Root.gameObject.activeSelf) b.Root.gameObject.SetActive(true);
                b.Root.anchoredPosition = new Vector2(left, -top);
                b.Root.sizeDelta = new Vector2(boxW, boxH);
                Vector2 origin = new Vector2(left, top);

                // 换人时清空旧遮挡缓存；真正刷新交给本帧射线预算，避免全部人物同一帧一起打 Linecast
                IntPtr owner = IntPtr.Zero;
                try { if (e.Raw != null) owner = e.Raw.Pointer; } catch { }
                if (owner == IntPtr.Zero || b.VisOwner != owner)
                {
                    b.VisOwner = owner;
                    b.VisCursor = 0;
                    b.HeadHid = false;
                    for (int j = 0; j < 18; j++) b.JHid[j] = false;
                }

                int nVis = Mathf.Max(1, _visLastCount);
                int perBox = Mathf.Max(1, JointVisBudget / nVis);
                int window = Mathf.Max(1, JointVisBudget / perBox);
                int rel = (boxIdx - (_visStart % nVis) + nVis) % nVis;
                if (rel < window && rel < nVis)
                {
                    for (int st = 0; st < perBox; st++)
                    {
                        int c = b.VisCursor;
                        if (c < 18)
                            b.JHid[c] = _jok[c] && !GsWorld.IsPointVisible(camPos, _jw[c]);
                        else
                        {
                            Vector3 hwc = Vector3.Lerp(_jw[1], _jw[0], 0.55f);
                            b.HeadHid = !GsWorld.IsPointVisible(camPos, hwc);
                        }
                        b.VisCursor = (byte)((c + 1) % 19);
                    }
                }

                if (boxOn)
                    DrawBox(b, boxStyle, boxW, boxH, thick, boxCol, cam, camW, camH, canvasW, canvasH,
                            origin, feet, headTop, rootRight, forward);
                else
                    HideEdgeSet(b);

                DrawFill(b, boxOn && fillOn, fillA, boxCol);
                DrawText(b, e, nameOn, roleOn, distOn, weaponOn, hpNumOn, hpOn, dist, font, boxCol, boxW, boxH);
                DrawHp(b, e, hpOn, boxH);
                DrawAmmo(b, e, ammoBarOn, boxW, boxH, boxCol);
                DrawBones(b, e, cam, camW, camH, canvasW, canvasH, origin,
                          skelOn, headOn, thick, visCol, hidCol, visibleOnly);
                DrawOuter(b, boxOn && outlineOn, boxW, boxH, 1.15f,
                          new Color(boxCol.r, boxCol.g, boxCol.b, 0.40f));
                DrawGear(b, e, armorOn, helmetOn, left, boxW, top, canvasW, font, boxCol);
            }
            for (int i = used; i < _pool.Count; i++) Hide(_pool[i]);
            if (used > 0)
            {
                int nVisNow = used;
                int perBoxNow = Mathf.Max(1, JointVisBudget / nVisNow);
                int windowNow = Mathf.Max(1, JointVisBudget / perBoxNow);
                _visStart = (_visStart + windowNow) % nVisNow;
                _visLastCount = nVisNow;
            }
            else
            {
                _visStart = 0;
                _visLastCount = 0;
            }

            // ==================== 尸体 2D ====================
            int cused = 0;
            if (corpseOn)
            {
                Color corpseVis = ParseHex(GsVars.Col("eCorpseColor", "#FF7A45"), new Color(1f, 0.48f, 0.27f, 1f));
                var cm = GsWorld.CorpseMarks;
                for (int i = 0; i < cm.Count && cused < _corpsePool.Count; i++)
                {
                    var m = cm[i];
                    if (m.Dist <= 0.05f || m.Dist > distMax) continue;
                    if (visibleOnly && !m.Visible) continue;
                    if (!Pass(m.Kind)) continue;
                    DrawCorpseBox(_corpsePool[cused], cam, m, camW, camH, canvasW, canvasH,
                                  m.Visible ? corpseVis : occlCol, fillOn, fillA, distOn, font, thick);
                    cused++;
                }
            }
            for (int i = cused; i < _corpsePool.Count; i++) HideCorpse(_corpsePool[i]);

            // ==================== 战利品 ====================
            if (lootOn)
            {
                float labelDist = Mathf.Clamp(GsVars.F("lLootLabelDist", 30f), 5f, 120f);
                bool lNames = GsVars.B("lLootNames", true);
                bool lPrice = GsVars.B("lLootPrice", false);
                bool lTierCol = GsVars.B("lLootTierColor", true);
                float lRange = Mathf.Clamp(GsVars.F("lLootDist", 60f), 5f, 200f);
                DrawLoot(cam, camW, camH, canvasW, canvasH, lNames, lPrice, lTierCol, labelDist, lRange, font);
            }
            else
            {
                for (int i = 0; i < _loot.Count; i++)
                    if (_loot[i].Root != null && _loot[i].Root.gameObject.activeSelf)
                        _loot[i].Root.gameObject.SetActive(false);
            }
        }

        // ==================== 基础几何 ====================
        /// <summary>按预览同一套 18 关节顺序收集世界坐标：0 头顶、1 头、2 颈、3 Spine3、4 Spine1、5 骨盆、
        /// 6-8 左臂、9-11 右臂、12-14 左腿、15-17 右腿。</summary>
        static void BuildJoints(EspEntity e, Vector3 feet, Vector3 headCenter, Vector3 rootRight)
        {
            for (int i = 0; i < 18; i++) { _jok[i] = false; _jw[i] = Vector3.zero; }

            _jok[0] = true; _jw[0] = headCenter + Vector3.up * 0.16f;
            _jok[1] = true; _jw[1] = headCenter;

            var br = e.Bones;
            Vector3 wp;
            if (br != null)
            {
                if (GsWorld.TryBone(br.Neck, out wp)) { _jok[2] = true; _jw[2] = wp; }
                if (GsWorld.TryBone(br.Spine3, out wp)) { _jok[3] = true; _jw[3] = wp; }
                if (GsWorld.TryBone(br.Spine1, out wp)) { _jok[4] = true; _jw[4] = wp; }
                if (GsWorld.TryBone(br.Pelvis, out wp)) { _jok[5] = true; _jw[5] = wp; }
                else if (GsWorld.TryBone(br.RootJoint, out wp)) { _jok[5] = true; _jw[5] = wp; }
                if (GsWorld.TryBone(br.LUpperArm, out wp)) { _jok[6] = true; _jw[6] = wp; }
                if (GsWorld.TryBone(br.LForearm, out wp)) { _jok[7] = true; _jw[7] = wp; }
                if (GsWorld.TryBone(br.LPalm, out wp)) { _jok[8] = true; _jw[8] = wp; }
                if (GsWorld.TryBone(br.RUpperArm, out wp)) { _jok[9] = true; _jw[9] = wp; }
                if (GsWorld.TryBone(br.RForearm, out wp)) { _jok[10] = true; _jw[10] = wp; }
                if (GsWorld.TryBone(br.RPalm, out wp)) { _jok[11] = true; _jw[11] = wp; }
                if (GsWorld.TryBone(br.LThigh1, out wp)) { _jok[12] = true; _jw[12] = wp; }
                if (GsWorld.TryBone(br.LThigh2, out wp)) { _jok[13] = true; _jw[13] = wp; }
                if (GsWorld.TryBone(br.RThigh1, out wp)) { _jok[15] = true; _jw[15] = wp; }
                if (GsWorld.TryBone(br.RThigh2, out wp)) { _jok[16] = true; _jw[16] = wp; }
            }

            // 骨骼引用缺失时的快照兜底
            if (!_jok[2] && e.Neck.sqrMagnitude > 0.01f) { _jok[2] = true; _jw[2] = e.Neck; }
            if (!_jok[4] && e.Spine.sqrMagnitude > 0.01f) { _jok[4] = true; _jw[4] = e.Spine; }
            if (!_jok[5] && e.Pelvis.sqrMagnitude > 0.01f) { _jok[5] = true; _jw[5] = e.Pelvis; }
            if (!_jok[8] && e.LPalm.sqrMagnitude > 0.01f) { _jok[8] = true; _jw[8] = e.LPalm; }
            if (!_jok[11] && e.RPalm.sqrMagnitude > 0.01f) { _jok[11] = true; _jw[11] = e.RPalm; }

            _jok[14] = true; _jw[14] = feet - rootRight * 0.11f;
            _jok[17] = true; _jw[17] = feet + rootRight * 0.11f;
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

        static void Seg(Image img, Vector2 a, Vector2 b, float t, Color c)
        {
            if (img == null) return;
            float dx = b.x - a.x;
            float dy = b.y - a.y;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f)
            {
                if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
                return;
            }
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            img.color = c;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(a.x, -a.y);
            rt.sizeDelta = new Vector2(len, t);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg);
        }

        static void HideSeg(Image img)
        {
            if (img != null && img.gameObject.activeSelf) img.gameObject.SetActive(false);
        }

        static void SetImg(Image img, bool on)
        {
            if (img != null && img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
        }

        static void HideEdgeSet(Box b)
        {
            SetImg(b.Top, false); SetImg(b.Bottom, false);
            SetImg(b.Left, false); SetImg(b.Right, false);
            for (int i = 0; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
        }

        static void DrawBox(Box b, int style, float w, float h, float t, Color c,
                            Camera cam, float camW, float camH, float canvasW, float canvasH,
                            Vector2 origin, Vector3 feet, Vector3 headTop, Vector3 right, Vector3 forward)
        {
            if (style == 1)
            {
                for (int i = 0; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
                Draw2DEdges(b, w, h, t, c);
                return;
            }
            if (style == 3)
            {
                SetImg(b.Top, false); SetImg(b.Bottom, false);
                SetImg(b.Left, false); SetImg(b.Right, false);
                DrawCorner(b, w, h, t, c);
                return;
            }
            if (style == 2)
            {
                SetImg(b.Top, false); SetImg(b.Bottom, false);
                SetImg(b.Left, false); SetImg(b.Right, false);
                if (Draw3DBox(b, cam, camW, camH, canvasW, canvasH, origin, feet, headTop, right, forward, t, c))
                    return;
                for (int i = 0; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
                Draw2DEdges(b, w, h, t, c);
                return;
            }
            HideEdgeSet(b);
        }

        static void Draw2DEdges(Box b, float w, float h, float t, Color c)
        {
            SetImg(b.Top, true); SetImg(b.Bottom, true);
            SetImg(b.Left, true); SetImg(b.Right, true);

            b.Top.color = c;
            b.Top.rectTransform.anchoredPosition = Vector2.zero;
            b.Top.rectTransform.sizeDelta = new Vector2(w, t);

            b.Bottom.color = c;
            b.Bottom.rectTransform.anchoredPosition = new Vector2(0f, -(h - t));
            b.Bottom.rectTransform.sizeDelta = new Vector2(w, t);

            b.Left.color = c;
            b.Left.rectTransform.anchoredPosition = Vector2.zero;
            b.Left.rectTransform.sizeDelta = new Vector2(t, h);

            b.Right.color = c;
            b.Right.rectTransform.anchoredPosition = new Vector2(w - t, 0f);
            b.Right.rectTransform.sizeDelta = new Vector2(t, h);
        }

        static void DrawCorner(Box b, float w, float h, float t, Color c)
        {
            float cx = Mathf.Min(20f, w * 0.30f);
            float cy = Mathf.Min(24f, h * 0.22f);
            float x0 = 0f, x1 = w, y0 = 0f, y1 = h;

            int i = 0;
            Seg(b.Seg[i++], new Vector2(x0, y0), new Vector2(x0 + cx, y0), t, c);
            Seg(b.Seg[i++], new Vector2(x0, y0), new Vector2(x0, y0 + cy), t, c);
            Seg(b.Seg[i++], new Vector2(x1 - cx, y0), new Vector2(x1, y0), t, c);
            Seg(b.Seg[i++], new Vector2(x1, y0), new Vector2(x1, y0 + cy), t, c);
            Seg(b.Seg[i++], new Vector2(x0, y1), new Vector2(x0 + cx, y1), t, c);
            Seg(b.Seg[i++], new Vector2(x0, y1 - cy), new Vector2(x0, y1), t, c);
            Seg(b.Seg[i++], new Vector2(x1 - cx, y1), new Vector2(x1, y1), t, c);
            Seg(b.Seg[i++], new Vector2(x1, y1 - cy), new Vector2(x1, y1), t, c);
            for (; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
        }

        static bool Draw3DBox(Box b, Camera cam, float camW, float camH, float canvasW, float canvasH,
                              Vector2 origin, Vector3 feet, Vector3 headTop, Vector3 right, Vector3 forward,
                              float t, Color c)
        {
            float worldH = Vector3.Distance(headTop, feet);
            if (worldH < 0.2f) worldH = 1.7f;
            float hw = Mathf.Max(0.22f, worldH * 0.225f);
            float hd = Mathf.Max(0.15f, worldH * 0.15f);
            Vector3 r = right * hw;
            Vector3 f = forward * hd;

            Vector3 b0 = feet - r - f, b1 = feet + r - f, b2 = feet + r + f, b3 = feet - r + f;
            Vector3 top = headTop - feet;
            Vector3 t0 = b0 + top, t1 = b1 + top, t2 = b2 + top, t3 = b3 + top;

            Vector2 p0, p1, p2, p3, p4, p5, p6, p7;
            if (!W2S(cam, b0, camW, camH, canvasW, canvasH, out p0)) return false;
            if (!W2S(cam, b1, camW, camH, canvasW, canvasH, out p1)) return false;
            if (!W2S(cam, b2, camW, camH, canvasW, canvasH, out p2)) return false;
            if (!W2S(cam, b3, camW, camH, canvasW, canvasH, out p3)) return false;
            if (!W2S(cam, t0, camW, camH, canvasW, canvasH, out p4)) return false;
            if (!W2S(cam, t1, camW, camH, canvasW, canvasH, out p5)) return false;
            if (!W2S(cam, t2, camW, camH, canvasW, canvasH, out p6)) return false;
            if (!W2S(cam, t3, camW, camH, canvasW, canvasH, out p7)) return false;

            p0 -= origin; p1 -= origin; p2 -= origin; p3 -= origin;
            p4 -= origin; p5 -= origin; p6 -= origin; p7 -= origin;

            int i = 0;
            Seg(b.Seg[i++], p0, p1, t, c); Seg(b.Seg[i++], p1, p2, t, c);
            Seg(b.Seg[i++], p2, p3, t, c); Seg(b.Seg[i++], p3, p0, t, c);
            Seg(b.Seg[i++], p4, p5, t, c); Seg(b.Seg[i++], p5, p6, t, c);
            Seg(b.Seg[i++], p6, p7, t, c); Seg(b.Seg[i++], p7, p4, t, c);
            Seg(b.Seg[i++], p0, p4, t, c); Seg(b.Seg[i++], p1, p5, t, c);
            Seg(b.Seg[i++], p2, p6, t, c); Seg(b.Seg[i++], p3, p7, t, c);
            for (; i < b.Seg.Length; i++) HideSeg(b.Seg[i]);
            return true;
        }

        // ==================== 填充 / 描边 ====================
        static void DrawFill(Box b, bool on, float a, Color c)
        {
            SetImg(b.Fill, on);
            if (!on) return;
            var rt = b.Fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            c.a = a;
            b.Fill.color = c;
        }

        static void DrawOuter(Box b, bool on, float w, float h, float t, Color c)
        {
            if (b == null || b.OutTop == null) return;
            if (!on)
            {
                SetImg(b.OutTop, false); SetImg(b.OutBottom, false);
                SetImg(b.OutLeft, false); SetImg(b.OutRight, false);
                return;
            }
            float o = 3f;
            SetImg(b.OutTop, true); SetImg(b.OutBottom, true);
            SetImg(b.OutLeft, true); SetImg(b.OutRight, true);
            b.OutTop.color = c; b.OutBottom.color = c; b.OutLeft.color = c; b.OutRight.color = c;
            var rt = b.OutTop.rectTransform;
            rt.anchoredPosition = new Vector2(-o, o);
            rt.sizeDelta = new Vector2(w + o * 2f, t);
            rt = b.OutBottom.rectTransform;
            rt.anchoredPosition = new Vector2(-o, -(h + o));
            rt.sizeDelta = new Vector2(w + o * 2f, t);
            rt = b.OutLeft.rectTransform;
            rt.anchoredPosition = new Vector2(-o, o);
            rt.sizeDelta = new Vector2(t, h + o * 2f);
            rt = b.OutRight.rectTransform;
            rt.anchoredPosition = new Vector2(w + o - t, o);
            rt.sizeDelta = new Vector2(t, h + o * 2f);
        }

        // ==================== 文本 ====================
        static bool SameCol(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.002f && Mathf.Abs(a.g - b.g) < 0.002f
                && Mathf.Abs(a.b - b.b) < 0.002f && Mathf.Abs(a.a - b.a) < 0.002f;
        }

        static void ApplyTmp(TMP_Text lbl, bool show, string text, float font, Color c,
                             ref string shown, ref float lastFont, ref Color lastCol, ref bool hasCol)
        {
            if (lbl == null) return;
            if (lbl.gameObject.activeSelf != show) lbl.gameObject.SetActive(show);
            if (!show) return;
            if (shown != text)
            {
                lbl.text = text;
                shown = text;
            }
            if (Mathf.Abs(lastFont - font) > 0.05f)
            {
                lbl.fontSize = font;
                lastFont = font;
            }
            if (!hasCol || !SameCol(lastCol, c))
            {
                lbl.color = c;
                lastCol = c;
                hasCol = true;
            }
        }

        static void DrawText(Box b, EspEntity e, bool nameOn, bool roleOn, bool distOn, bool weaponOn,
                             bool hpNumOn, bool hpOn, float dist, float font, Color c, float boxW, float boxH)
        {
            int lf = (nameOn ? 1 : 0) | (roleOn ? 2 : 0);
            if (lf != b.LastLabelFlags || b.LastKind != e.Kind || b.LastNick != (e.Nick ?? ""))
            {
                _sb.Clear();
                if (roleOn)
                {
                    string tag = RoleTag(e.Kind);
                    if (tag.Length > 0) _sb.Append('[').Append(tag).Append(']');
                }
                if (nameOn && !string.IsNullOrEmpty(e.Nick))
                {
                    if (_sb.Length > 0) _sb.Append(' ');
                    _sb.Append(e.Nick);
                }
                b.CurTop = _sb.ToString();
                b.LastLabelFlags = lf;
                b.LastKind = e.Kind;
                b.LastNick = e.Nick ?? "";
            }

            int di = Mathf.RoundToInt(dist);
            string wn = (weaponOn && e.HasWeapon) ? (e.WeaponName ?? "") : "";
            int am = weaponOn && e.HasWeapon ? e.WeaponAmmo : -1;
            int amx = weaponOn && e.HasWeapon ? e.WeaponAmmoMax : -1;
            int sf = (distOn ? 1 : 0) | (weaponOn ? 2 : 0);
            if (sf != b.LastSubFlags || b.LastDistInt != di || b.LastWeapon != wn
                || b.LastAmmo != am || b.LastAmmoMax != amx)
            {
                _sb.Clear();
                if (distOn) _sb.Append(di.ToString(CultureInfo.InvariantCulture)).Append('m');
                if (weaponOn && e.HasWeapon && !string.IsNullOrEmpty(wn))
                {
                    if (_sb.Length > 0) _sb.Append(" · ");
                    _sb.Append(wn);
                }
                b.CurSub = _sb.ToString();
                b.LastSubFlags = sf;
                b.LastDistInt = di;
                b.LastWeapon = wn;
                b.LastAmmo = am;
                b.LastAmmoMax = amx;
            }

            var lrt = b.Label.rectTransform;
            lrt.sizeDelta = new Vector2(boxW + 92f, 16f);
            ApplyTmp(b.Label, b.CurTop.Length > 0, b.CurTop, Mathf.Clamp(font - 0.5f, 9f, 16f), c,
                     ref b.ShownTop, ref b.LastLabelFont, ref b.LastTopCol, ref b.HasTopCol);
            var srt = b.Sub.rectTransform;
            srt.sizeDelta = new Vector2(boxW + 100f, 15f);
            ApplyTmp(b.Sub, b.CurSub.Length > 0, b.CurSub, Mathf.Clamp(font - 1.5f, 8.5f, 15f), c,
                     ref b.ShownSub, ref b.LastSubFont, ref b.LastSubCol, ref b.HasSubCol);

            bool showHpNum = hpNumOn && e.Alive && e.HasHp;
            string hpTxt = showHpNum ? Mathf.RoundToInt(e.HpCur).ToString(CultureInfo.InvariantCulture) : "";
            if (showHpNum)
            {
                var hrt2 = b.HpNum.rectTransform;
                hrt2.anchoredPosition = new Vector2(-11f, -(boxH * 0.5f - 8f));
                ApplyTmp(b.HpNum, true, hpTxt, Mathf.Clamp(font - 1f, 8f, 16f), c,
                         ref b.ShownHpNum, ref b.LastHpNumFont, ref b.LastHpNumCol, ref b.HasHpNumCol);
            }
            else
            {
                if (b.HpNum.gameObject.activeSelf) b.HpNum.gameObject.SetActive(false);
            }
        }

        static void DrawHp(Box b, EspEntity e, bool on, float boxH)
        {
            bool show = on && e.Alive && e.HasHp;
            SetImg(b.HpBg, show); SetImg(b.HpFill, show);
            if (!show) return;

            float ratio = Mathf.Clamp01(e.HpRatio);
            Color hpCol;
            if (ratio <= 0.30f) hpCol = new Color(0.96f, 0.32f, 0.32f, 1f);
            else if (ratio <= 0.60f) hpCol = new Color(0.98f, 0.80f, 0.28f, 1f);
            else hpCol = new Color(0.34f, 0.92f, 0.50f, 1f);

            var bg = b.HpBg.rectTransform;
            bg.anchorMin = bg.anchorMax = new Vector2(0f, 1f);
            bg.pivot = new Vector2(0f, 1f);
            bg.anchoredPosition = new Vector2(-9f, 0f);
            bg.sizeDelta = new Vector2(2.8f, boxH);
            b.HpBg.color = new Color(0f, 0f, 0f, 0.62f);

            float fh = Mathf.Max(0f, boxH * ratio);
            var fr = b.HpFill.rectTransform;
            fr.anchorMin = fr.anchorMax = new Vector2(0f, 1f);
            fr.pivot = new Vector2(0f, 1f);
            fr.anchoredPosition = new Vector2(-9f, -(boxH - fh));
            fr.sizeDelta = new Vector2(2.8f, fh);
            b.HpFill.color = hpCol;
        }

        static void DrawAmmo(Box b, EspEntity e, bool on, float w, float h, Color col)
        {
            bool show = on && e.Alive && e.HasWeapon && e.WeaponAmmoMax > 0;
            SetImg(b.AmmoBg, show); SetImg(b.AmmoFill, show);
            if (!show) return;
            float ratio = Mathf.Clamp01((float)e.WeaponAmmo / e.WeaponAmmoMax);
            var bg = b.AmmoBg.rectTransform;
            bg.anchorMin = bg.anchorMax = new Vector2(0f, 1f);
            bg.pivot = new Vector2(0f, 1f);
            bg.anchoredPosition = new Vector2(0f, -(h + 3f));
            bg.sizeDelta = new Vector2(w, 2f);
            b.AmmoBg.color = new Color(1f, 1f, 1f, 0.16f);

            var fr = b.AmmoFill.rectTransform;
            fr.anchorMin = fr.anchorMax = new Vector2(0f, 1f);
            fr.pivot = new Vector2(0f, 1f);
            fr.anchoredPosition = new Vector2(0f, -(h + 3f));
            fr.sizeDelta = new Vector2(w * ratio, 2f);
            Color ac = col; ac.a = 0.82f;
            b.AmmoFill.color = ac;
        }

        // ==================== 骨骼（真实 PlayerBones 姿态） ====================
        static bool TryWorldLocal(Camera cam, Vector3 wp, float camW, float camH, float canvasW, float canvasH,
                                  Vector2 origin, out Vector2 local)
        {
            local = Vector2.zero;
            Vector2 v;
            if (!W2S(cam, wp, camW, camH, canvasW, canvasH, out v)) return false;
            local = v - origin;
            return true;
        }

        static void AddBoneSeg(Box b, ref int si, Vector2 a, Vector2 bb, float thick, Color c)
        {
            if (si < b.Sk.Length) Seg(b.Sk[si++], a, bb, thick, c);
        }

        static void DrawBones(Box b, EspEntity e, Camera cam,
                              float camW, float camH, float canvasW, float canvasH, Vector2 origin,
                              bool skelOn, bool headOn, float thick, Color visCol, Color hidCol, bool visibleOnly)
        {
            // ---- 16 段骨骼 + 9 关节圆点（拓扑与预览 SkelSeg/SkelDotIdx 一致） ----
            if (!skelOn || e.Bones == null)
            {
                for (int i = 0; i < b.Sk.Length; i++) HideSeg(b.Sk[i]);
                for (int i = 0; i < b.Dots.Length; i++) HideSeg(b.Dots[i]);
            }
            else
            {
                float st = Mathf.Max(1.15f, thick * 0.92f);
                int si = 0;
                for (int i = 0; i < SkelSegA.Length; i++)
                {
                    if (si >= b.Sk.Length) break;
                    int ia = SkelSegA[i], ib = SkelSegB[i];
                    if (!_jps[ia] || !_jps[ib]) { HideSeg(b.Sk[si++]); continue; }
                    Vector2 pa = _jp[ia] - origin;
                    Vector2 pb = _jp[ib] - origin;
                    bool hid = !visibleOnly && b.JHid[ia] && b.JHid[ib];
                    Color sc = hid ? hidCol : visCol;
                    sc.a = 0.94f;
                    Seg(b.Sk[si++], pa, pb, st, sc);
                }
                for (; si < b.Sk.Length; si++) HideSeg(b.Sk[si]);

                for (int d = 0; d < b.Dots.Length; d++)
                {
                    var img = b.Dots[d];
                    if (d >= SkelDotIdx.Length) { HideSeg(img); continue; }
                    int ji = SkelDotIdx[d];
                    if (!_jps[ji]) { HideSeg(img); continue; }
                    Vector2 p = _jp[ji] - origin;
                    bool hid = !visibleOnly && b.JHid[ji];
                    Color dc = hid ? hidCol : visCol;
                    dc.a = 0.96f;
                    if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
                    img.color = dc;
                    var rt = img.rectTransform;
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 1f);
                    rt.sizeDelta = new Vector2(3.6f, 3.6f);
                    rt.anchoredPosition = new Vector2(p.x - 1.8f, -(p.y - 1.8f));
                }
            }

            // ---- 12 段头圈（圆心 = Head/HeadTop 0.55 插值，半径按投影头高，遮挡分色） ----
            if (!headOn || !_jps[0] || !_jps[1])
            {
                for (int i = 0; i < b.HR.Length; i++) HideSeg(b.HR[i]);
                return;
            }
            Vector3 wc = Vector3.Lerp(_jw[1], _jw[0], 0.55f);
            Vector2 pcw;
            if (!W2S(cam, wc, camW, camH, canvasW, canvasH, out pcw))
            {
                for (int i = 0; i < b.HR.Length; i++) HideSeg(b.HR[i]);
                return;
            }
            Vector2 pc = pcw - origin;
            Vector2 pt = _jp[0] - origin;
            float rad = Mathf.Clamp(Vector2.Distance(pc, pt) * 1.06f, 5f, 26f);
            bool hhid = !visibleOnly && b.HeadHid;
            Color hc = hhid ? hidCol : visCol;
            hc.a = 0.95f;
            float ht = Mathf.Max(1.1f, thick * 0.85f);
            const int sides = 12;
            float step = Mathf.PI * 2f / sides;
            for (int i = 0; i < sides && i < b.HR.Length; i++)
            {
                float a0 = i * step, a1 = (i + 1) * step;
                Vector2 p0 = new Vector2(pc.x + Mathf.Cos(a0) * rad, pc.y + Mathf.Sin(a0) * rad);
                Vector2 p1 = new Vector2(pc.x + Mathf.Cos(a1) * rad, pc.y + Mathf.Sin(a1) * rad);
                Seg(b.HR[i], p0, p1, ht, hc);
            }
        }

        // ==================== 护甲 / 头盔（紧凑，不堆砌状态文字） ====================
        static void DrawGear(Box b, EspEntity e, bool armorOn, bool helmetOn, float left, float boxW, float top, float canvasW, float font, Color c)
        {
            int ap = Mathf.RoundToInt(e.ArmorPct * 100f);
            int hp = Mathf.RoundToInt(e.HelmetPct * 100f);
            int key = (armorOn ? 1 : 0) | (helmetOn ? 2 : 0) | (e.HasArmor ? 4 : 0) | (e.HasHelmet ? 8 : 0);
            if (key != b.LastMarksKey || ap != b.LastArmorPct || hp != b.LastHelmetPct
                || e.ArmorClass != b.LastArmorCls || e.HelmetClass != b.LastHelmetCls)
            {
                _sb.Clear();
                bool zh = GsI18n.IsZh;
                if (armorOn && e.HasArmor)
                {
                    _sb.Append(zh ? "甲" : "A");
                    if (e.ArmorClass > 0) _sb.Append(e.ArmorClass);
                    _sb.Append(' ').Append(ap).Append('%');
                }
                if (helmetOn && e.HasHelmet)
                {
                    if (_sb.Length > 0) _sb.Append('\n');
                    _sb.Append(zh ? "盔" : "H");
                    if (e.HelmetClass > 0) _sb.Append(e.HelmetClass);
                    _sb.Append(' ').Append(hp).Append('%');
                }
                b.CurMarks = _sb.ToString();
                b.LastMarksKey = key;
                b.LastArmorPct = ap; b.LastHelmetPct = hp;
                b.LastArmorCls = e.ArmorClass; b.LastHelmetCls = e.HelmetClass;
            }

            bool fit = left + boxW + 40f <= canvasW;
            var mrt = b.Marks.rectTransform;
            mrt.anchoredPosition = new Vector2(boxW + 5f, -2f);
            mrt.sizeDelta = new Vector2(120f, 28f);
            ApplyTmp(b.Marks, fit && !string.IsNullOrEmpty(b.CurMarks), b.CurMarks, Mathf.Clamp(font - 2f, 8f, 12f),
                     c, ref b.ShownMarks, ref b.LastMarksFont, ref b.LastMarksCol, ref b.HasMarksCol);
        }

        // ==================== 尸体 2D ====================
        static void DrawCorpseBox(CorpseBox cb, Camera cam, CorpseMark m, float camW, float camH,
                                  float canvasW, float canvasH, Color c, bool fillOn, float fillA,
                                  bool distOn, float font, float thick)
        {
            Vector3 bmin = m.BMin, bmax = m.BMax;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            bool ok = true;
            for (int i = 0; i < 8 && ok; i++)
            {
                Vector3 wp = new Vector3((i & 1) == 0 ? bmin.x : bmax.x,
                                         (i & 2) == 0 ? bmin.y : bmax.y,
                                         (i & 4) == 0 ? bmin.z : bmax.z);
                Vector2 v;
                if (!W2S(cam, wp, camW, camH, canvasW, canvasH, out v)) { ok = false; break; }
                if (v.x < minX) minX = v.x;
                if (v.y < minY) minY = v.y;
                if (v.x > maxX) maxX = v.x;
                if (v.y > maxY) maxY = v.y;
            }
            if (!ok)
            {
                Vector2 cv;
                if (!W2S(cam, m.Pos + Vector3.up * 0.3f, camW, camH, canvasW, canvasH, out cv)) return;
                minX = cv.x - 30f; maxX = cv.x + 30f;
                minY = cv.y - 18f; maxY = cv.y + 18f;
            }

            float w = Mathf.Max(10f, maxX - minX);
            float h = Mathf.Max(10f, maxY - minY);
            // 尸体框按距离限制最大屏幕尺寸，避免近距离大框糊满画面
            float maxW = Mathf.Clamp(2600f / Mathf.Max(1f, m.Dist), 26f, 210f);
            float maxH = Mathf.Clamp(1700f / Mathf.Max(1f, m.Dist), 20f, 140f);
            float ccx = (minX + maxX) * 0.5f, ccy = (minY + maxY) * 0.5f;
            if (w > maxW) { w = maxW; minX = ccx - w * 0.5f; }
            if (h > maxH) { h = maxH; minY = ccy - h * 0.5f; }
            float ct = Mathf.Max(1f, thick * 0.85f);
            cb.On = true;
            if (!cb.Root.gameObject.activeSelf) cb.Root.gameObject.SetActive(true);
            cb.Root.anchoredPosition = new Vector2(minX, -minY);
            cb.Root.sizeDelta = new Vector2(w, h);

            DrawSimpleEdges(cb.Top, cb.Bottom, cb.Left, cb.Right, w, h, ct, c);
            SetImg(cb.Fill, fillOn);
            if (fillOn)
            {
                var frt = cb.Fill.rectTransform;
                frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
                frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
                Color fc = c; fc.a = fillA * 0.5f;
                cb.Fill.color = fc;
            }

            int di = Mathf.RoundToInt(m.Dist);
            string role = m.Role ?? "";
            int roleKey = role.GetHashCode();
            int visKey = m.Visible ? 1 : 0;
            if (cb.LastDist != di || cb.LastRoleKey != roleKey || cb.LastVis != visKey)
            {
                _sb.Clear();
                _sb.Append(T("尸体", "CORPSE"));
                if (!string.IsNullOrEmpty(role)) _sb.Append(" [").Append(role).Append(']');
                cb.CurTop = _sb.ToString();
                _sb.Clear();
                if (distOn) _sb.Append(di.ToString(CultureInfo.InvariantCulture)).Append('m');
                cb.CurSub = _sb.ToString();
                cb.LastDist = di; cb.LastRoleKey = roleKey; cb.LastVis = visKey;
            }
            ApplyTmp(cb.Label, cb.CurTop.Length > 0, cb.CurTop, font, c,
                     ref cb.ShownTop, ref cb.LastLabelFont, ref cb.LastTopCol, ref cb.HasTopCol);
            ApplyTmp(cb.Sub, cb.CurSub.Length > 0, cb.CurSub, Mathf.Max(8f, font - 1.5f), c,
                     ref cb.ShownSub, ref cb.LastSubFont, ref cb.LastSubCol, ref cb.HasSubCol);
        }

        static void DrawSimpleEdges(Image top, Image bottom, Image left, Image right,
                                    float w, float h, float t, Color c)
        {
            SetImg(top, true); SetImg(bottom, true); SetImg(left, true); SetImg(right, true);
            top.color = c; top.rectTransform.anchoredPosition = Vector2.zero; top.rectTransform.sizeDelta = new Vector2(w, t);
            bottom.color = c; bottom.rectTransform.anchoredPosition = new Vector2(0f, -(h - t)); bottom.rectTransform.sizeDelta = new Vector2(w, t);
            left.color = c; left.rectTransform.anchoredPosition = Vector2.zero; left.rectTransform.sizeDelta = new Vector2(t, h);
            right.color = c; right.rectTransform.anchoredPosition = new Vector2(w - t, 0f); right.rectTransform.sizeDelta = new Vector2(t, h);
        }

        // ==================== 战利品 ====================
        static void DrawLoot(Camera cam, float camW, float camH, float canvasW, float canvasH,
                             bool namesOn, bool priceOn, bool tierColOn, float labelDist, float maxRange, float font)
        {
            int used = 0;
            int labelsUsed = 0;
            var list = GsWorld.Loot;
            if (list != null)
            {
                for (int i = 0; i < list.Count && used < _loot.Count; i++)
                {
                    var lm = list[i];
                    if (lm.Dist <= 0.1f || lm.Dist > maxRange) continue;
                    Vector2 v;
                    if (!W2S(cam, lm.Pos, camW, camH, canvasW, canvasH, out v)) continue;

                    var lb = _loot[used++];
                    if (!lb.Root.gameObject.activeSelf) lb.Root.gameObject.SetActive(true);
                    lb.Root.anchoredPosition = new Vector2(v.x - 3.5f, -v.y - 3.5f);

                    float k = Mathf.Clamp01(1f - lm.Dist / Mathf.Max(1f, maxRange));
                    Color dc;
                    if (lm.Banned) dc = new Color(1f, 0.30f, 0.30f, 1f);
                    else if (tierColOn) dc = GsItemTint.EspTierColor(lm.Tier);
                    else dc = new Color(1f, 0.86f, 0.30f, 1f);
                    dc.a = 0.35f + 0.62f * k;
                    lb.Dot.color = dc;

                    bool showLabel = namesOn && lm.Dist <= labelDist && labelsUsed < MaxLootLabels
                                     && !string.IsNullOrEmpty(lm.Name);
                    if (lb.Label.gameObject.activeSelf != showLabel) lb.Label.gameObject.SetActive(showLabel);
                    if (showLabel)
                    {
                        labelsUsed++;
                        long key = ((long)lm.Key << 32) ^ (uint)(lm.Count * 131 + (priceOn ? 7 : 0))
                                   ^ ((long)(int)lm.Tier << 20) ^ (tierColOn ? 0x40000000L : 0L);
                        if (lb.LastKey != key)
                        {
                            string txt = lm.Count > 1 ? lm.Name + " x" + lm.Count : lm.Name;
                            if (priceOn && lm.Price > 0.5) txt += "  " + FmtPrice(lm.Price);
                            lb.Label.text = txt;
                            Color lc = new Color(dc.r, dc.g, dc.b, 0.95f);
                            lb.Label.color = lc;
                            lb.LastKey = key;
                        }
                        float fs = Mathf.Clamp(font - 1f, 9f, 16f);
                        if (Mathf.Abs(lb.LastFont - fs) > 0.05f)
                        {
                            lb.Label.fontSize = fs;
                            lb.LastFont = fs;
                        }
                    }
                }
            }
            for (int i = used; i < _loot.Count; i++)
                if (_loot[i].Root != null && _loot[i].Root.gameObject.activeSelf)
                    _loot[i].Root.gameObject.SetActive(false);
        }

        static string FmtPrice(double p)
        {
            if (p >= 10000.0)
            {
                double w = p / 10000.0;
                return (w >= 100.0 ? w.ToString("F0", CultureInfo.InvariantCulture)
                                   : w.ToString("0.#", CultureInfo.InvariantCulture)) + "万";
            }
            return ((int)(p + 0.5)).ToString(CultureInfo.InvariantCulture);
        }
    }
}
#endif