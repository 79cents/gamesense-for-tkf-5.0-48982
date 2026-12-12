// GsEspPreview.cs — 透视绘制页右侧的「交互式 ESP 预览」侧窗
// 对应 index.html 的 .esp-side：300x500 独立浮窗，只在 players 页出现，
// 贴在主窗口右缘外 18px、上沿下 30px，随主窗口拖动。
// 结构：顶栏(齿轮/标题/帮助) + 预览台(角色图 + 24 个可开关的绘制标记 + 骨骼) + 底栏(管理元素)
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsEspPreview : MonoBehaviour
    {
        // ---------- 尺寸（照 CSS） ----------
        const float W = 300f, H = 500f, BarH = 40f, FootH = 42f;
        const float StageH = H - BarH - FootH;          // 418，正好等于骨骼 SVG 的 viewBox 高
        const float GapX = 18f, OffY = 30f;             // 相对主窗口的偏移（ESP_GAP / ESP_DY）
        const float ModelW = 236f, ModelBottom = 12f;
        const float FlagsRight = 34f, FlagsTop = 48f;    // .mk-flags{right:34px;top:48px}

        static GsEspPreview _inst;
        static RectTransform _win;
        static bool _onPage;
        static bool _winVisible = true;      // 主窗关掉时整块预览也要跟着收
        static RectTransform _avoid;         // 设置窗占着侧位时要让开它，而不是把自己藏起来

        RectTransform _root, _box, _stage, _marks, _pop, _tip, _manage;
        CanvasGroup _cg;
        TextMeshProUGUI _title;
        bool _built;
        bool _popOpen, _tipOpen, _manageOpen;

        // ---------- 标记清单（照 ESP_GROUPS：[id, 英文, 中文, 分组]） ----------
        static readonly string[][] Tags =
        {
            new[]{"box",     "Box",         "方框",     "0"},
            new[]{"name",    "Name",        "名称",     "0"},
            new[]{"hp",      "Health",      "生命值",   "0"},
            new[]{"hpbar",   "Health bar",  "血条",     "0"},
            new[]{"ammo",    "Ammo",        "弹药条",   "0"},
            new[]{"bone",    "Skeleton",    "骨骼",     "0"},

            new[]{"armor",   "Armor",       "护甲",     "1"},
            new[]{"helmet",  "Helmet",      "头盔",     "1"},
            new[]{"blind",   "Blind",       "致盲",     "1"},
            new[]{"scope",   "Scoped",      "开镜",     "1"},
            new[]{"reload",  "Reload",      "换弹",     "1"},
            new[]{"pin",     "Pin pulled",  "已拉环",   "1"},
            new[]{"gl",      "Launcher",    "榴弹",     "1"},
            new[]{"looting", "Looting",     "搜刮中",   "1"},
            new[]{"crouch",  "Crouch",      "蹲伏",     "1"},
            new[]{"prone",   "Prone",       "趴下",     "1"},
            new[]{"occluded","Occluded",    "被遮挡",   "1"},
            new[]{"bleeding","Bleeding",    "出血",     "1"},
            new[]{"delay",   "Delay",       "延迟",     "1"},
            new[]{"money",   "Money",       "金钱",     "1"},

            new[]{"iname",   "Item name",   "物品名称", "2"},
            new[]{"icon",    "Icon",        "图标",     "2"},
            new[]{"nade",    "Grenade",     "手雷",     "2"},
            new[]{"keycard", "Keycard",     "钥匙卡",   "2"},
        };

        static readonly string[] GroupTitleZh = { "主要", "标记", "物品" };
        static readonly string[] GroupTitleEn = { "Main", "Markers", "Items" };

        // 齿轮下拉的 5 行（espA1..espA5）
        static readonly string[][] AnimRows =
        {
            new[]{"elem",  "Element animation",     "元素动画"},
            new[]{"sleep", "Dormant animation",     "休眠动画"},
            new[]{"death", "Death animation",       "死亡动画"},
            new[]{"interp","Dormant interpolation", "休眠插值"},
            new[]{"dpi",   "Global DPI scale",      "全局 DPI 缩放"},
        };

        static readonly Dictionary<string, bool> TagOn = new Dictionary<string, bool>();
        static readonly Dictionary<string, bool> AnimOn = new Dictionary<string, bool>();

        static bool TagState(string id)
        {
            if (TagOn.TryGetValue(id, out var v)) return v;
            return true;   // 默认全开，跟网页 cfg.espTags[id] !== false 一致
        }

        static bool AnimState(string id)
        {
            if (AnimOn.TryGetValue(id, out var v)) return v;
            return true;
        }

        // ---------- 对外接口 ----------
        public static GsEspPreview Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsEspPreview");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsEspPreview>();
                }
                return _inst;
            }
        }

        /// 主窗口建好后把它的 RectTransform 交进来，侧窗靠它算位置
        public static void Attach(RectTransform win)
        {
            _win = win;
            var g = Inst;
            if (!g._built) g.Build();
            g.RefreshVisible();
            Place();
        }

        /// 页签切换：只有「透视绘制」(players) 页显示整窗
        public static void SetPage(string pageId)
        {
            bool on = pageId == "players";
            if (on == _onPage) return;
            _onPage = on;
            if (_inst != null) _inst.RefreshVisible();
            if (!on && _inst != null) _inst.CloseLayers();
            Place();
        }

        /// 设置窗打开时不隐藏预览，只把位置让开（两者都该留在屏幕上）
        public static void SetAvoid(RectTransform avoid)
        {
            _avoid = avoid;
            if (_inst != null) { _inst.RefreshVisible(); _inst.DoPlace(); }
        }

        /// 主窗显示 / 隐藏：预览挂在常驻节点上，不跟着主窗一起 SetActive，
        /// 所以关菜单时它不会自己消失，必须在这里显式收掉。
        public static void SetWinVisible(bool v)
        {
            _winVisible = v;
            if (_inst != null) _inst.RefreshVisible();
            if (v) Place();
        }

        /// 主窗口拖动后重算位置
        public static void Place()
        {
            if (_inst != null && _inst._built) _inst.DoPlace();
        }

        /// Esc 链：先收浮层，返回 true 表示这次 Esc 被吃掉
        public static bool CloseTopLayer()
        {
            if (_inst == null || !_inst._built) return false;
            if (_inst._popOpen || _inst._tipOpen || _inst._manageOpen)
            {
                _inst.CloseLayers();
                return true;
            }
            return false;
        }

        /// 语言切换时重画文字
        public static void RebuildText()
        {
            if (_inst == null || !_inst._built) return;
            _inst.RebuildPanels();
            _inst.RebuildMarks();
        }

        bool Visible => _onPage && _winVisible;

        void RefreshVisible()
        {
            if (!_built || _box == null) return;
            bool v = Visible;
            _box.gameObject.SetActive(v);
            if (!v) CloseLayers();
        }

        void CloseLayers()
        {
            _popOpen = _tipOpen = _manageOpen = false;
            if (_pop != null) _pop.gameObject.SetActive(false);
            if (_tip != null) _tip.gameObject.SetActive(false);
            if (_manage != null) _manage.gameObject.SetActive(false);
        }

        void DoPlace()
        {
            if (_win == null || _root == null || _box == null) return;

            float s = GsUI.UiScale;
            if (s <= 0.0001f) return;
            var screen = GsUI.CanvasSize(_root);   // 屏幕宽高
            float cvW = screen.x / s, cvH = screen.y / s;   // 画布本地尺寸

            // 主窗在 GsCanvas(8000)、预览在 GsEspCanvas(8900)，两张画布都是
            // 「ScreenSpaceOverlay + 全屏 + 中心锚定 + 同一个 scaleFactor」，
            // 本地单位完全等价 —— 直接用主窗的 anchoredPosition 推右缘 / 顶缘。
            // 不再跨画布取世界四角：lossyScale 和 localToWorldMatrix 在缩放刚变的那一帧
            // 还没刷新，拿旧矩阵算新位置，预览就会歪到不相干的地方。
            Vector2 wpos = _win.anchoredPosition;
            float rightLocal = cvW * 0.5f + wpos.x + GsTheme.WinW * 0.5f;   // 主窗右缘（从画布左缘算）
            float topLocal = cvH * 0.5f - wpos.y - GsTheme.WinH * 0.5f;    // 主窗顶缘（从画布顶算）

            // 默认：左缘贴主窗右缘外 GapX，上沿比主窗顶再低 OffY
            float xLocal = rightLocal + GapX / s;
            float yLocal = topLocal + OffY / s;

            // 设置窗开着且横向会压到它时，整块往下让到它的底边外 12px，
            // 而不是像原来那样直接把预览藏掉（那样一开设置透视预览就没了）。
            if (_avoid != null && _avoid.gameObject.activeInHierarchy)
            {
                Vector2 apos = _avoid.anchoredPosition;
                var arect = _avoid.rect;                                     // 设置窗是中心锚定，rect 原点在 pivot
                float aLeft = cvW * 0.5f + apos.x - arect.width * 0.5f;      // 设置窗左缘
                float aBottom = cvH * 0.5f - apos.y + arect.height * 0.5f;   // 设置窗底边
                if (xLocal + W > aLeft + 8f && yLocal < aBottom + 8f)
                    yLocal = aBottom + 12f;
            }

            // 伸出画布时贴边留 8px
            if (xLocal + W > cvW - 8f) xLocal = cvW - 8f - W;
            if (xLocal < 8f) xLocal = 8f;
            if (yLocal + H > cvH - 8f) yLocal = cvH - 8f - H;
            if (yLocal < 8f) yLocal = 8f;

            _box.anchoredPosition = new Vector2(xLocal, -yLocal);
        }

        // ---------- 搭建 ----------
        void Build()
        {
            _built = true;
            var cv = GsUI.MakeCanvas("GsEspCanvas", 8900, transform);
            _root = (RectTransform)cv.transform;

            _box = GsUI.Place(_root, "esp", 40f, 40f, W, H);
            _cg = _box.gameObject.AddComponent<CanvasGroup>();

            // 外框：1px 白 10% 边框 + 圆角 7 + #0A0C12 底
            var bd = GsUI.Img(_box, "bd", GsTheme.WhiteA(0.10f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(7); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(_box, "bg", GsTheme.Hex("#0A0C12"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            BuildBar();
            BuildStage();
            BuildFoot();

            // 浮层容器：默认关闭，点顶栏/底栏再开
            _pop = GsUI.Place(_box, "pop", 9f, 44f, W - 18f, 10f);
            _pop.gameObject.SetActive(false);
            _tip = GsUI.Place(_box, "tip", W - 9f - 238f, 44f, 238f, 10f);
            _tip.gameObject.SetActive(false);
            _manage = GsUI.Place(_box, "manage", 0f, H - 10f, W, 10f);
            _manage.gameObject.SetActive(false);

            RebuildPanels();
            RebuildMarks();

            _box.gameObject.SetActive(false);
            GsI18n.Changed += OnLangChanged;
        }

        void OnDestroy()
        {
            GsI18n.Changed -= OnLangChanged;
        }

        void OnLangChanged()
        {
            if (!_built) return;
            RebuildText();
        }

        void RebuildPanels()
        {
            BuildPop();
            BuildTip();
            BuildManage();
            if (_title != null) _title.text = T("交互式 ESP 预览", "Interactive ESP Preview");
        }

        string T(string zh, string en) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        void BuildBar()
        {
            // .esp-bar：40 高、左右 9、gap 8
            var bar = GsUI.Place(_box, "bar", 0f, 0f, W, BarH);

            // 齿轮 26x26（左），点击开下拉
            var gearHit = GsUI.Place(bar, "gearHit", 9f, (BarH - 26f) * 0.5f, 26f, 26f);
            var gImg = GsUI.Img(gearHit, "gbg", GsTheme.WhiteA(0f));
            var girt = gImg.rectTransform;
            girt.anchorMin = Vector2.zero; girt.anchorMax = Vector2.one;
            girt.offsetMin = Vector2.zero; girt.offsetMax = Vector2.zero;
            gImg.raycastTarget = true;
            var gPtr = gearHit.gameObject.AddComponent<GsPointer>();
            gPtr.ClickE = _ => Toggle(ref _popOpen, _pop, "pop");
            GsUI.Txt(gearHit, "g", 0f, 0f, 26f, 26f, "⚙", 13.5f, GsTheme.WhiteA(0.78f),
                     TextAlignmentOptions.Center);

            // 标题靠右，帮助按钮再靠外（.esp-title 的 margin-left:auto + gap 6）
            float qx = W - 9f - 14f;
            var q = GsUI.Place(bar, "q", qx, (BarH - 14f) * 0.5f, 14f, 14f);
            var qImg = q.gameObject.AddComponent<Image>();
            qImg.sprite = GsSprites.Ring(14, 1);
            qImg.color = GsTheme.WhiteA(0.55f);
            qImg.raycastTarget = true;
            var qPtr = q.gameObject.AddComponent<GsPointer>();
            qPtr.ClickE = _ => Toggle(ref _tipOpen, _tip, "tip");
            GsUI.Txt(q, "qm", 0f, 0f, 14f, 14f, "?", 9f, Color.white, TextAlignmentOptions.Center);

            float titleW = 150f;
            _title = GsUI.Txt(bar, "title", qx - 6f - titleW, 0f, titleW, BarH,
                              T("交互式 ESP 预览", "Interactive ESP Preview"),
                              13f, Color.white, TextAlignmentOptions.Right);
        }

        void BuildStage()
        {
            _stage = GsUI.Place(_box, "stage", 0f, BarH, W, StageH);

            // 底色 + 中心径向微光（近似 CSS 的 radial-gradient）
            var stg = GsUI.Img(_stage, "sbg", GsTheme.Hex("#080A0F"));
            var srt = stg.rectTransform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero; srt.offsetMax = Vector2.zero;
            stg.raycastTarget = false;
            var glow = GsUI.Img(_stage, "sglow", GsTheme.WhiteA(0.035f));
            var glr = glow.rectTransform;
            glr.anchorMin = Vector2.zero; glr.anchorMax = Vector2.one;
            glr.offsetMin = Vector2.zero; glr.offsetMax = Vector2.zero;
            glow.sprite = GsSprites.Radial(128);
            glow.raycastTarget = false;

            // 角色图：236 宽，底部距 12，水平居中
            float mh = ModelW * 383f / 250f;
            var go = GsUI.Place(_stage, "model", (W - ModelW) * 0.5f, StageH - ModelBottom - mh, ModelW, mh);
            var mi = go.gameObject.AddComponent<Image>();
            mi.color = new Color(1f, 1f, 1f, 0f);   // 先透明：没加载到图时不能留一块白底压在预览台上
            mi.raycastTarget = false;
            // 插件版从 dll 嵌入资源解 PNG（预览版是 Resources.Load，游戏里没有 Unity 工程）
            mi.sprite = GsRes.ModelSprite;
            mi.preserveAspect = true;
            mi.raycastTarget = false;

            // 绘制层（inset 0，所有标记相对它定位），不参与射线
            _marks = GsUI.Place(_stage, "marks", 0f, 0f, W, StageH);
            var mcan = _marks.gameObject.AddComponent<CanvasGroup>();
            mcan.blocksRaycasts = false;
            mcan.interactable = false;
        }

        void BuildFoot()
        {
            // .esp-foot：42 高、居中、gap 6、顶部 1px 分隔
            var foot = GsUI.Place(_box, "foot", 0f, H - FootH, W, FootH);
            var hit = GsUI.Img(foot, "fh", GsTheme.WhiteA(0f));
            var hrt = hit.rectTransform;
            hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero; hrt.offsetMax = Vector2.zero;
            hit.raycastTarget = true;
            var ptr = foot.gameObject.AddComponent<GsPointer>();
            ptr.ClickE = _ => Toggle(ref _manageOpen, _manage, "manage");

            var top = GsUI.Img(foot, "ftop", GsTheme.WhiteA(0.04f));
            var trt = top.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(0f, -1f); trt.offsetMax = Vector2.zero;
            top.raycastTarget = false;

            GsUI.Txt(foot, "fi", W * 0.5f - 62f, 0f, 20f, FootH, "⚙", 12f, GsTheme.WhiteA(0.90f),
                     TextAlignmentOptions.Center);
            GsUI.Txt(foot, "ft", W * 0.5f - 40f, 0f, 110f, FootH, T("管理元素", "Manage elements"),
                     12.5f, GsTheme.WhiteA(0.84f), TextAlignmentOptions.Left);
        }

        // ---------- 齿轮下拉：5 个动画开关 ----------
        void BuildPop()
        {
            GsUI.DestroyChildren(_pop);
            float pad = 4f, rowH = 38f;
            float iw = W - 18f - pad * 2f;
            _pop.sizeDelta = new Vector2(W - 18f, pad * 2f + AnimRows.Length * rowH);

            var bd = GsUI.Img(_pop, "bd", GsTheme.WhiteA(0.08f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;
            bd.raycastTarget = true;

            var bg = GsUI.Img(_pop, "bg", GsTheme.Hex("#0B0E15"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            for (int i = 0; i < AnimRows.Length; i++)
            {
                var def = AnimRows[i];
                var row = GsUI.Place(_pop, "row_" + def[0], pad, pad + i * rowH, iw, rowH);
                GsUI.Txt(row, "l", 10f, 0f, iw - 20f - GsTheme.SwitchW - 8f, rowH,
                         T(def[2], def[1]), 12.5f, GsTheme.WhiteA(0.90f), TextAlignmentOptions.Left);
                string id = def[0];
                GsSwitch.Create(row, iw - 10f - GsTheme.SwitchW, rowH * 0.5f - GsTheme.SwitchH * 0.5f,
                                AnimState(id), v => AnimOn[id] = v);
            }
        }

        // ---------- 帮助卡 ----------
        void BuildTip()
        {
            GsUI.DestroyChildren(_tip);
            float h = 10f + 17f + 7f + 3f * 22.4f + 10f;
            _tip.sizeDelta = new Vector2(238f, h);

            var bd = GsUI.Img(_tip, "bd", GsTheme.WhiteA(0.08f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;
            bd.raycastTarget = true;

            var bg = GsUI.Img(_tip, "bg", GsTheme.Hex("#0B0E15"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            GsUI.Txt(_tip, "t", 12f, 10f, 214f, 17f, T("预览帮助", "Preview help"), 12f, Color.white,
                     TextAlignmentOptions.Left);

            string[] lines =
            {
                T("· 按住 M1 移动元素", "· Hold M1 to move elements"),
                T("· 使用 M2 编辑元素选项", "· Use M2 to edit element options"),
                T("· 滚轮调整大小", "· Wheel to resize"),
            };
            for (int i = 0; i < lines.Length; i++)
                GsUI.Txt(_tip, "l" + i, 12f, 34f + i * 22.4f, 214f, 20f, lines[i], 11.5f,
                         GsTheme.WhiteA(0.60f), TextAlignmentOptions.Left);
        }

        // ---------- 管理元素面板 ----------
        void BuildManage()
        {
            GsUI.DestroyChildren(_manage);

            float padH = 12f, padB = 14f, headH = 34f;
            float avail = W - padH * 2f;
            const float tagFs = 12f, tagPadH = 7f, tagH = 21f, gap = 6f;

            // 先把标签流式排一遍，才知道面板要多高
            var px = new List<float>();
            var py = new List<float>();
            var porder = new List<int>();
            var titleY = new float[3];
            float y = 0f;
            for (int g = 0; g < 3; g++)
            {
                y += (g == 0 ? 0f : 8f);   // .em-group{margin:8px 0 6px}
                titleY[g] = y;
                y += 17f + 6f;             // 组标题行 + 下间距
                float x = 0f;
                for (int i = 0; i < Tags.Length; i++)
                {
                    if (Tags[i][3][0] - '0' != g) continue;
                    string label = T(Tags[i][2], Tags[i][1]);
                    float tw = Mathf.Max(30f, GsUI.TextW(label, tagFs) + tagPadH * 2f);
                    if (x > 0f && x + tw > avail) { x = 0f; y += tagH + gap; }
                    px.Add(x); py.Add(y); porder.Add(i);
                    x += tw + gap;
                }
                y += tagH;
            }
            float h = headH + y + padB;
            _manage.sizeDelta = new Vector2(W, h);
            _manage.anchoredPosition = new Vector2(0f, -(H - h));   // bottom:0

            var bd = GsUI.Img(_manage, "bd", GsTheme.WhiteA(0.07f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(7); bd.type = Image.Type.Sliced;
            bd.raycastTarget = true;

            var bg = GsUI.Img(_manage, "bg", GsTheme.Hex("#0B0E15"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            GsUI.Txt(_manage, "head", padH, 0f, 160f, headH, T("管理元素", "Manage elements"),
                     12.5f, Color.white, TextAlignmentOptions.Left);

            var xg = GsUI.Place(_manage, "x", W - padH - 20f, (headH - 19f) * 0.5f, 20f, 19f);
            var ximg = GsUI.Img(xg, "xh", GsTheme.WhiteA(0f));
            var xirt = ximg.rectTransform;
            xirt.anchorMin = Vector2.zero; xirt.anchorMax = Vector2.one;
            xirt.offsetMin = Vector2.zero; xirt.offsetMax = Vector2.zero;
            ximg.raycastTarget = true;
            var xptr = xg.gameObject.AddComponent<GsPointer>();
            xptr.ClickE = _ => { _manageOpen = false; _manage.gameObject.SetActive(false); };
            GsUI.Txt(xg, "xm", 0f, 0f, 20f, 19f, "✕", 11f, GsTheme.WhiteA(0.55f),
                     TextAlignmentOptions.Center);

            // 组标题用测量阶段记下的 y，和标签保持同一套坐标，不会各自漂
            for (int g = 0; g < 3; g++)
                GsUI.Txt(_manage, "g" + g, padH, headH + titleY[g], avail, 17f,
                         T(GroupTitleZh[g], GroupTitleEn[g]), 11.5f, GsTheme.WhiteA(0.40f),
                         TextAlignmentOptions.Left);

            for (int k = 0; k < porder.Count; k++)
            {
                int idx = porder[k];
                string label = T(Tags[idx][2], Tags[idx][1]);
                float tw = Mathf.Max(30f, GsUI.TextW(label, tagFs) + tagPadH * 2f);
                string id = Tags[idx][0];
                bool on = TagState(id);

                var tag = GsUI.Panel(_manage, "tag_" + id, padH + px[k], headH + py[k], tw, tagH,
                                     on ? GsTheme.AccentA(0.58f) : GsTheme.WhiteA(0.07f), 4);
                tag.raycastTarget = true;
                var tholder = tag.rectTransform.parent as RectTransform;
                var tp = tag.gameObject.AddComponent<GsPointer>();
                string capt = id;
                var timg = tag;
                tp.ClickE = _ =>
                {
                    bool nv = !TagState(capt);
                    TagOn[capt] = nv;
                    timg.color = nv ? GsTheme.AccentA(0.58f) : GsTheme.WhiteA(0.07f);
                    RebuildMarks();
                };
                GsUI.TxtIn(tholder, "tl", label, tagFs, on ? Color.white : GsTheme.WhiteA(0.36f),
                           TextAlignmentOptions.Center, 0f, 0f, 0f, 0f);
            }

            _manage.gameObject.SetActive(_manageOpen);
        }

        // ---------- 绘制层：按开关状态重建 ----------
        void RebuildMarks()
        {
            if (_marks == null) return;
            GsUI.DestroyChildren(_marks);

            // 方框 .mk-box：left 28 top 44 244x318，1px 白 82%，外圈再套 1px 黑
            if (TagState("box"))
            {
                GsUI.Panel(_marks, "mkbox_o", 27f, 43f, 246f, 320f, Color.clear, 2,
                           new Color(0f, 0f, 0f, 0.55f), 1f).raycastTarget = false;
                GsUI.Panel(_marks, "mkbox", 28f, 44f, 244f, 318f, Color.clear, 2,
                           GsTheme.WhiteA(0.82f), 1f).raycastTarget = false;
            }

            // 名称：居中，top 25
            if (TagState("name"))
                Shadow(GsUI.Txt(_marks, "mkname", 0f, 25f, W, 15f, "Ahmed", 11.5f, Color.white,
                                TextAlignmentOptions.Center));

            // 血量数字：left 8 top 26
            if (TagState("hp"))
                Shadow(GsUI.Txt(_marks, "mkhp", 8f, 26f, 40f, 15f, "68", 11.5f, Color.white,
                                TextAlignmentOptions.Left));

            // 血条 .mk-hpbar：left 17 top 44 3x318，底 13% 白，填充 68% 绿 + 外发光
            if (TagState("hpbar"))
            {
                GsUI.Panel(_marks, "hpbg", 17f, 44f, 3f, 318f, GsTheme.WhiteA(0.13f), 1).raycastTarget = false;
                float hh = 318f * 0.68f;
                GsUI.Panel(_marks, "hpglow", 15.5f, 44f + 318f - hh, 6f, hh,
                           new Color(77f / 255f, 208f / 255f, 122f / 255f, 0.30f), 2).raycastTarget = false;
                GsUI.Panel(_marks, "hpfill", 17f, 44f + 318f - hh, 3f, hh,
                           GsTheme.Hex("#4DD07A"), 1).raycastTarget = false;
            }

            // 弹药条 .mk-ammo：left 28 top 366 244x2，70% 白 78%
            if (TagState("ammo"))
            {
                GsUI.Panel(_marks, "ammobg", 28f, 366f, 244f, 2f, GsTheme.WhiteA(0.14f), 1).raycastTarget = false;
                GsUI.Panel(_marks, "ammo", 28f, 366f, 244f * 0.70f, 2f, GsTheme.WhiteA(0.78f), 1).raycastTarget = false;
            }

            // 骨骼：SVG viewBox 0 0 300 418
            if (TagState("bone")) BuildSkeleton();

            // 右侧标记列：right 34 top 48，只排开着的项，行高 14.3
            float fy = FlagsTop;
            float colW = W - FlagsRight;
            for (int i = 0; i < Tags.Length; i++)
            {
                string id = Tags[i][0];
                if (Tags[i][3][0] - '0' != 1 || !TagState(id)) continue;
                string txt;
                bool num = id == "delay" || id == "money";
                if (id == "delay") txt = "42ms";
                else if (id == "money") txt = "₽ 12.4k";
                else txt = T(Tags[i][2], Tags[i][1]);
                Shadow(GsUI.Txt(_marks, "fl_" + id, 0f, fy, colW, 14f, txt,
                                num ? 10.5f : 11f, GsTheme.WhiteA(0.92f), TextAlignmentOptions.Right));
                fy += 14.3f;
            }

            // 底部物品行：top 375，整体居中，只排开着的项，项间 6px
            var names = new List<string>();
            var colors = new List<Color>();
            var widths = new List<float>();
            if (TagState("icon")) { names.Add("\u25A0"); colors.Add(GsTheme.Hex("#E8C86A")); widths.Add(8f); }
            if (TagState("iname")) { names.Add("Salewa"); colors.Add(Color.white); widths.Add(GsUI.TextW("Salewa", 11f)); }
            if (TagState("nade")) { string s = T("手雷", "Nade"); names.Add(s); colors.Add(GsTheme.WhiteA(0.90f)); widths.Add(GsUI.TextW(s, 11f)); }
            if (TagState("keycard")) { string s = T("钥匙卡", "Keycard"); names.Add(s); colors.Add(GsTheme.WhiteA(0.90f)); widths.Add(GsUI.TextW(s, 11f)); }

            if (names.Count > 0)
            {
                float total = 0f;
                for (int i = 0; i < widths.Count; i++) total += widths[i] + (i > 0 ? 6f : 0f);
                float x = (W - total) * 0.5f;
                for (int i = 0; i < names.Count; i++)
                {
                    if (i > 0) x += 6f;
                    if (names[i] == "\u25A0")
                    {
                        GsUI.Panel(_marks, "mkic", x, 378.5f, 7f, 7f, colors[i], 1).raycastTarget = false;
                    }
                    else
                    {
                        Shadow(GsUI.Txt(_marks, "mkt" + i, x, 375f, widths[i] + 6f, 15f, names[i],
                                        11f, colors[i], TextAlignmentOptions.Left));
                    }
                    x += widths[i];
                }
            }
        }

        // SVG 骨骼：头(椭圆) + 12 段折线 + 8 个关节圆点
        void BuildSkeleton()
        {
            Color sc = new Color(198f / 255f, 140f / 255f, 108f / 255f, 0.92f);

            var head = GsUI.Place(_marks, "sk_head", 150f - 20f, 108f - 24f, 40f, 48f);
            var hi = head.gameObject.AddComponent<Image>();
            hi.sprite = GsSprites.Ring(40, 1);
            hi.color = sc;
            hi.raycastTarget = false;

            Seg(150f, 132f, 150f, 150f, sc);   // 颈
            Seg(122f, 154f, 178f, 154f, sc);   // 肩
            Seg(122f, 154f, 110f, 205f, sc);   // 左上臂
            Seg(110f, 205f, 120f, 246f, sc);   // 左小臂
            Seg(178f, 154f, 190f, 205f, sc);   // 右上臂
            Seg(190f, 205f, 180f, 246f, sc);   // 右小臂
            Seg(150f, 150f, 150f, 254f, sc);   // 脊柱
            Seg(132f, 264f, 168f, 264f, sc);   // 骨盆
            Seg(132f, 264f, 128f, 320f, sc);   // 左大腿
            Seg(128f, 320f, 130f, 388f, sc);   // 左小腿
            Seg(168f, 264f, 172f, 320f, sc);   // 右大腿
            Seg(172f, 320f, 170f, 388f, sc);   // 右小腿

            float[] jx = { 122f, 178f, 110f, 190f, 132f, 168f, 128f, 172f };
            float[] jy = { 154f, 154f, 205f, 205f, 264f, 264f, 320f, 320f };
            float[] jd = { 4.4f, 4.4f, 4f, 4f, 4.4f, 4.4f, 3.6f, 3.6f };
            for (int i = 0; i < jx.Length; i++)
            {
                var d = GsUI.Place(_marks, "sk_j" + i, jx[i] - jd[i] * 0.5f, jy[i] - jd[i] * 0.5f, jd[i], jd[i]);
                var im = d.gameObject.AddComponent<Image>();
                im.sprite = GsSprites.Circle(Mathf.Max(3, Mathf.RoundToInt(jd[i] * 4f)));
                im.color = sc;
                im.raycastTarget = false;
            }
        }

        // 两点之间画一条 1.2px 的线（旋转矩形，pivot 落在起点）
        void Seg(float x1, float y1, float x2, float y2, Color c)
        {
            float dx = x2 - x1, dy = y2 - y1;
            float len = Mathf.Sqrt(dx * dx + dy * dy);
            if (len < 0.01f) return;
            var rt = GsUI.Place(_marks, "sk_seg", 0f, 0f, len, 1.2f);
            rt.pivot = new Vector2(0f, 0.5f);                      // 左边缘垂直中点 = 线段起点
            rt.anchoredPosition = new Vector2(x1, -y1);
            // 局部 y 轴朝上，而 SVG 的 y 朝下，所以纵向分量要取负
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg);
            var im = rt.gameObject.AddComponent<Image>();
            im.color = c;
            im.raycastTarget = false;
        }

        static void Shadow(TextMeshProUGUI tx)
        {
            if (tx == null) return;
            var m = tx.fontMaterial;
            if (m == null) return;
            m.EnableKeyword(ShaderUtilities.Keyword_Outline);
            m.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.14f);
            m.SetColor(ShaderUtilities.ID_OutlineColor, new Color(0f, 0f, 0f, 0.95f));
        }

        // ---------- 浮层开关（同一时刻只开一个） ----------
        void Toggle(ref bool flag, RectTransform layer, string which)
        {
            bool willOpen = !flag;
            _popOpen = _tipOpen = _manageOpen = false;
            if (_pop != null) _pop.gameObject.SetActive(false);
            if (_tip != null) _tip.gameObject.SetActive(false);
            if (_manage != null) _manage.gameObject.SetActive(false);
            if (!willOpen) return;

            flag = true;
            layer.gameObject.SetActive(true);
            layer.SetAsLastSibling();

            var cg = layer.GetComponent<CanvasGroup>();
            if (cg == null) cg = layer.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;

            var rt = layer;
            Vector2 end = rt.anchoredPosition;                     // manage 是 bottom:0 已经对好
            // .esp-pop / .esp-tip 从 -7px 落下，.esp-manage 从 +16px 升起（局部 y 朝上，升起=起始 y 更大）
            float from = which == "manage" ? 16f : -7f;
            GsTween.Run("esp_" + which, 0f, 1f, which == "manage" ? 0.19f : 0.17f, t =>
            {
                if (cg != null) cg.alpha = t;
                if (rt != null)
                    rt.anchoredPosition = new Vector2(end.x, end.y + from * (1f - t));
            });
        }
    }
}
