// GsItemBrowser.cs — 库存页「物品浏览」→ 打开
// 结构：顶栏(标题 + 全局搜索 + ×) / 左侧跳蚤市场式可展开分类树 / 中间虚拟列表 / 右侧详情
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsItemBrowser : MonoBehaviour
    {
        // ---------- 数据 ----------
        struct It
        {
            public string Cat, Name, Short, Letter, Tpl, Search;
            public int W, H;
            public double Price;
        }

        sealed class CatNode
        {
            public string Id, Parent, Name, Icon;
            public int Count, Depth;
            public readonly List<CatNode> Children = new List<CatNode>();
            public bool HasChildren => Children.Count > 0;
        }

        const string OtherCat = "__other__";

        static readonly List<It> Items = new List<It>();
        static readonly List<CatNode> CatNodes = new List<CatNode>();
        static readonly List<CatNode> CatRoots = new List<CatNode>();
        static readonly Dictionary<string, CatNode> CatById = new Dictionary<string, CatNode>(StringComparer.Ordinal);
        static readonly HashSet<string> CatExpanded = new HashSet<string>(StringComparer.Ordinal);
        static readonly Dictionary<string, Sprite> CatIconSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        static bool _catExpInit;
        static string _loadErr;

        // ---------- 尺寸（CSS .iv-*）----------
        const float W = 1060f, H = 604f;
        const float BarH = 40f, CatW = 260f, ListW = 340f;
        const float CatRowH = 26f, ItemRowH = 40f;
        const int RowPool = 18;      // 可视区约 14 行 + 上下缓冲；只建这么多行控件，滚动复用

        static GsItemBrowser _inst;
        RectTransform _box;
        CanvasGroup _cg;
        int _session;
        string _lang;

        RectTransform _catsHost, _listHost, _detailHost;
        GsScroll _catsScroll, _listScroll;
        TMP_InputField _search, _qty;
        TextMeshProUGUI _dIco, _dName, _dId, _dText, _empty;
        Image _dIcoBg, _dIcoImg;
        Image _giveBg;
        TextMeshProUGUI _firTx;
        bool _fir = true;
        bool _busy;

        string _cat = "all", _q = "";
        int _sel;
        readonly List<int> _view = new List<int>();
        bool _drag; Vector2 _dragOff;
        string _itemsLang = null;

        // 虚拟列表：固定 18 个行控件循环绑定当前可视区条目
        readonly List<RectTransform> _rowRoots = new List<RectTransform>();
        readonly List<Image> _rowBgs = new List<Image>();
        readonly List<Image> _rowIcoImg = new List<Image>();
        readonly List<TextMeshProUGUI> _rowLetter = new List<TextMeshProUGUI>();
        readonly List<TextMeshProUGUI> _rowName = new List<TextMeshProUGUI>();
        readonly List<TextMeshProUGUI> _rowSub = new List<TextMeshProUGUI>();
        readonly List<int> _slotIdx = new List<int>();
        bool _poolReady;
        int _first = -2;
        int _iconVer = -1;

        static string L(string en, string zh) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        // ---------------------------------------------------------------- 开关
        public static void Show()
        {
            if (_inst == null)
            {
                var go = new GameObject("~GsItemBrowser");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _inst = go.AddComponent<GsItemBrowser>();
                _inst.Build();
                _inst._lang = GsI18n.Lang;
            }
            else if (_inst._lang != GsI18n.Lang)
            {
                // 语言切过就把整窗按新语言重建一遍，否则中文界面里点开还是英文
                GsUI.DestroyChildren(_inst.transform);
                _inst._box = null;
                _inst.Build();
                _inst._lang = GsI18n.Lang;
            }
            _inst._session++;
            _inst._box.gameObject.SetActive(true);
            _inst._box.SetAsLastSibling();
            _inst._cg.alpha = 0f;
            // 列表缓存内存里：只有首次/切语言/上次失败才重新请求服务端
            if (Items.Count == 0 || _inst._itemsLang != GsI18n.Lang || _loadErr != null)
                _inst.ReloadItems();
            _inst.RebuildCats(true);
            _inst.RebuildList();

            var b = _inst._box;
            GsTween.KillKey("iv_out");   // 关窗动画还在跑就重新开，先作废它，否则 alpha 两头打架
            GsTween.Run("iv_in", 0f, 1f, GsTheme.TPopIn, t =>
            {
                if (_inst == null || _inst._cg == null) return;
                _inst._cg.alpha = t;
            }, () => { if (_inst != null && _inst._cg != null) _inst._cg.alpha = 1f; });
        }

        public static void Hide()
        {
            var p = _inst;
            if (p == null || p._box == null || !p._box.gameObject.activeSelf) return;
            var box = p._box; var cg = p._cg;
            int my = ++p._session;
            GsTween.KillKey("iv_in");
            GsTween.Run("iv_out", 1f, 0f, 0.10f, t => { if (cg != null) cg.alpha = t; },
                () =>
                {
                    if (p == null || p._session != my) return;
                    if (box != null) box.gameObject.SetActive(false);
                });
        }

        public static void Toggle()
        {
            if (IsOpen) Hide(); else Show();
        }

        // ---------------------------------------------------------------- 构建
        void Build()
        {
            _poolReady = false;
            _rowRoots.Clear(); _rowBgs.Clear(); _rowIcoImg.Clear();
            _rowLetter.Clear(); _rowName.Clear(); _rowSub.Clear(); _slotIdx.Clear();
            _first = -2; _iconVer = -1;
            _q = "";
            var cv = GsUI.MakeCanvas("GsItemCanvas", 9450, transform);
            var root = (RectTransform)cv.transform;

            // 网页里 .iv-window 是独立浮窗（没有 backdrop），关窗只有 × 和 Esc，这里保持一致
            _box = GsUI.Rect(root, "iv");
            _box.anchorMin = _box.anchorMax = new Vector2(0.5f, 0.5f);
            _box.pivot = new Vector2(0.5f, 0.5f);
            _box.sizeDelta = new Vector2(W, H);
            _box.anchoredPosition = Vector2.zero;
            _cg = _box.gameObject.AddComponent<CanvasGroup>();

            // 阴影 + 边框 + 底
            var sh = GsUI.Img(_box, "shadow", Color.white);
            var srt = sh.rectTransform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(-26f, -26f); srt.offsetMax = new Vector2(26f, 26f);
            sh.sprite = GsSprites.SoftShadow(8, 26, 0.55f);
            sh.type = Image.Type.Sliced; sh.raycastTarget = false;

            var bd = GsUI.Img(_box, "bd", GsTheme.PopupBorder);
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(8); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(_box, "bg", GsTheme.Hex("#0A0B11"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(7); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            // ---------- 顶栏 ----------
            var bar = GsUI.Place(_box, "bar", 0f, 0f, W, BarH);
            var barBg = GsUI.Img(bar, "bbg", GsTheme.Hex("#0E0F17"));
            var bbrt = barBg.rectTransform;
            bbrt.anchorMin = Vector2.zero; bbrt.anchorMax = Vector2.one;
            bbrt.offsetMin = Vector2.zero; bbrt.offsetMax = Vector2.zero;
            barBg.sprite = GsSprites.RoundRect(7); barBg.type = Image.Type.Sliced;
            barBg.raycastTarget = true;

            var bsepH = GsUI.Place(bar, "sep", 0f, BarH - 1f, W, 1f);
            var bsep = GsUI.Img(bsepH, "l", GsTheme.Border);
            bsep.rectTransform.anchorMin = Vector2.zero;
            bsep.rectTransform.anchorMax = Vector2.one;
            bsep.rectTransform.offsetMin = Vector2.zero;
            bsep.rectTransform.offsetMax = Vector2.zero;

            GsUI.TxtIn(bar, "title", L("Item Browser", "物品浏览"), 13f, GsTheme.Text,
                       TextAlignmentOptions.Left, 12f, 0f, 0f, 0f);

            // 搜索框（全局搜索：与左侧选中分类无关，始终搜全部物品）
            var searchBox = GsUI.Panel(bar, "search", 106f, 7f, 430f, 26f,
                                       new Color(1f, 1f, 1f, 0.035f), 4,
                                       new Color(1f, 1f, 1f, 0.07f), 1f);
            var sh2 = searchBox.rectTransform.parent as RectTransform;
            _search = MakeInput(sh2, "in", L("Search all items: name / short / ID", "搜索全部物品：名称 / 简写 / ID"), 12f, OnSearchChanged, 9f);

            // 关闭
            var xh = GsUI.Place(bar, "xh", W - 36f, 8f, 24f, 24f);
            var xb = GsUI.Img(xh, "xbg", new Color(0f, 0f, 0f, 0f));
            xb.rectTransform.anchorMin = Vector2.zero;
            xb.rectTransform.anchorMax = Vector2.one;
            xb.rectTransform.offsetMin = Vector2.zero;
            xb.rectTransform.offsetMax = Vector2.zero;
            xb.sprite = GsSprites.RoundRect(4); xb.type = Image.Type.Sliced;
            xb.raycastTarget = true;
            var xt = GsUI.TxtIn(xh, "t", "×", 15f, GsTheme.TextSoft, TextAlignmentOptions.Center);
            var xp = GsUI.Pointer(xb);
            xp.Enter = () => { xt.color = Color.white; xb.color = new Color(1f, 1f, 1f, 0.07f); };
            xp.Exit = () => { xt.color = GsTheme.TextSoft; xb.color = new Color(0f, 0f, 0f, 0f); };
            xp.ClickE = _ => Hide();

            // 顶栏可拖动
            var bp = barBg.gameObject.AddComponent<GsPointer>();
            bp.DownE = e =>
            {
                _drag = true;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)_box.parent, e.position, null, out var local);
                _dragOff = _box.anchoredPosition - local;
            };
            bp.DragE = e =>
            {
                if (!_drag) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)_box.parent, e.position, null, out var local);
                _box.anchoredPosition = local + _dragOff;
            };
            bp.UpE = _ => _drag = false;

            // ---------- 三栏 ----------
            float bodyH = H - BarH;
            var body = GsUI.Place(_box, "body", 0f, BarH, W, bodyH);

            // 左：可展开分类树
            _catsHost = GsUI.Place(body, "cats", 0f, 0f, CatW, bodyH);
            var catBg = GsUI.Img(_catsHost, "cbg", GsTheme.Hex("#090A0F"));
            catBg.rectTransform.anchorMin = Vector2.zero;
            catBg.rectTransform.anchorMax = Vector2.one;
            catBg.rectTransform.offsetMin = Vector2.zero;
            catBg.rectTransform.offsetMax = Vector2.zero;
            catBg.raycastTarget = true;
            var catSepH = GsUI.Place(_catsHost, "csep", CatW - 1f, 0f, 1f, bodyH);
            var catSep = GsUI.Img(catSepH, "l", GsTheme.Border);
            catSep.rectTransform.anchorMin = Vector2.zero;
            catSep.rectTransform.anchorMax = Vector2.one;
            catSep.rectTransform.offsetMin = Vector2.zero;
            catSep.rectTransform.offsetMax = Vector2.zero;

            _catsScroll = GsScroll.Create(_catsHost, 5f, 7f, CatW - 10f, bodyH - 14f);

            // 中：列表
            _listHost = GsUI.Place(body, "list", CatW, 0f, ListW, bodyH);
            var listSepH = GsUI.Place(_listHost, "lsep", ListW - 1f, 0f, 1f, bodyH);
            var listSep = GsUI.Img(listSepH, "l", GsTheme.Border);
            listSep.rectTransform.anchorMin = Vector2.zero;
            listSep.rectTransform.anchorMax = Vector2.one;
            listSep.rectTransform.offsetMin = Vector2.zero;
            listSep.rectTransform.offsetMax = Vector2.zero;

            _listScroll = GsScroll.Create(_listHost, 6f, 6f, ListW - 12f, bodyH - 12f, 8f);
            BuildListPool();
            _listScroll.Moved = () => UpdateVisibleRows(false);

            // 右：详情
            float detailX = CatW + ListW;
            _detailHost = GsUI.Place(body, "detail", detailX, 0f, W - detailX, bodyH);

            var icoH = GsUI.Place(_detailHost, "ico", 18f, 16f, 56f, 56f);
            _dIcoBg = GsUI.Img(icoH, "ib", new Color(1f, 1f, 1f, 0.055f));
            _dIcoBg.rectTransform.anchorMin = Vector2.zero;
            _dIcoBg.rectTransform.anchorMax = Vector2.one;
            _dIcoBg.rectTransform.offsetMin = Vector2.zero;
            _dIcoBg.rectTransform.offsetMax = Vector2.zero;
            _dIcoBg.sprite = GsSprites.RoundRect(6);
            _dIcoBg.type = Image.Type.Sliced;
            var dImgRt = GsUI.Fill(icoH, "img", 3f, 3f, 3f, 3f);
            _dIcoImg = dImgRt.gameObject.AddComponent<Image>();
            _dIcoImg.preserveAspect = true;
            _dIcoImg.raycastTarget = false;
            _dIcoImg.enabled = false;
            _dIco = GsUI.TxtIn(icoH, "t", "?", 20f, new Color(1f, 1f, 1f, 0.8f),
                               TextAlignmentOptions.Center);

            _dName = GsUI.TxtIn(_detailHost, "dname", "—", 15f, Color.white,
                                TextAlignmentOptions.Left, 18f, 84f, 18f, 0f);
            _dName.rectTransform.anchorMin = new Vector2(0f, 1f);
            _dName.rectTransform.anchorMax = new Vector2(1f, 1f);
            _dName.rectTransform.pivot = new Vector2(0.5f, 1f);
            _dName.rectTransform.offsetMin = new Vector2(18f, -104f);
            _dName.rectTransform.offsetMax = new Vector2(-18f, -84f);

            _dId = GsUI.TxtIn(_detailHost, "did", "—", 10.5f, GsTheme.TextDisabled,
                              TextAlignmentOptions.Left, 18f, 106f, 18f, 0f);
            _dId.rectTransform.anchorMin = new Vector2(0f, 1f);
            _dId.rectTransform.anchorMax = new Vector2(1f, 1f);
            _dId.rectTransform.pivot = new Vector2(0.5f, 1f);
            _dId.rectTransform.offsetMin = new Vector2(18f, -124f);
            _dId.rectTransform.offsetMax = new Vector2(-18f, -106f);

            _dText = GsUI.TxtIn(_detailHost, "dtext", "", 12f, GsTheme.TextSoft,
                                TextAlignmentOptions.TopLeft, 18f, 136f, 18f, 0f);
            _dText.enableWordWrapping = true;
            _dText.overflowMode = TextOverflowModes.Overflow;
            _dText.lineSpacing = 12f * 0.72f;
            _dText.rectTransform.anchorMin = new Vector2(0f, 0f);
            _dText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _dText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _dText.rectTransform.offsetMin = new Vector2(18f, 60f);
            _dText.rectTransform.offsetMax = new Vector2(-18f, -136f);

            // 空结果提示
            _empty = GsUI.TxtIn(_listHost, "empty", L("No items match", "没有匹配的物品"),
                                12f, GsTheme.TextDisabled, TextAlignmentOptions.Center);
            _empty.gameObject.SetActive(false);

            // 底部：数量 + Give
            var footY = bodyH - 16f - 28f;
            var qtyBox = GsUI.Panel(_detailHost, "qty", 18f, footY, 66f, 28f,
                                    new Color(1f, 1f, 1f, 0.035f), 4,
                                    new Color(1f, 1f, 1f, 0.07f), 1f);
            var qh = qtyBox.rectTransform.parent as RectTransform;
            _qty = MakeInput(qh, "qin", "1", 12.5f, null, 9f, "1");
            _qty.contentType = TMP_InputField.ContentType.IntegerNumber;
            _qty.characterLimit = 3;
            _qty.onEndEdit.AddListener(s =>
            {
                int n;
                if (!int.TryParse(s ?? "", out n)) n = 1;
                n = Mathf.Clamp(n, 1, 100);
                _qty.SetTextWithoutNotify(n.ToString());
            });

            // 标为「战局中发现」开关（默认开，点击切换）
            var firRt = GsUI.Place(_detailHost, "fir", 92f, footY, 150f, 28f);
            var firHit = GsUI.Img(firRt, "hit", new Color(0f, 0f, 0f, 0.001f));
            firHit.rectTransform.anchorMin = Vector2.zero;
            firHit.rectTransform.anchorMax = Vector2.one;
            firHit.rectTransform.offsetMin = Vector2.zero;
            firHit.rectTransform.offsetMax = Vector2.zero;
            firHit.raycastTarget = true;
            _firTx = GsUI.TxtIn(firRt, "t", "", 12f, GsTheme.Accent, TextAlignmentOptions.Left);
            var firPtr = GsUI.Pointer(firHit);
            firPtr.ClickE = _ => { _fir = !_fir; RefreshFir(); };
            RefreshFir();

            var giveRt = GsUI.Place(_detailHost, "give", W - detailX - 18f - 92f, footY, 92f, 28f);
            _giveBg = GsUI.Img(giveRt, "gb", new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.62f));
            _giveBg.rectTransform.anchorMin = Vector2.zero;
            _giveBg.rectTransform.anchorMax = Vector2.one;
            _giveBg.rectTransform.offsetMin = Vector2.zero;
            _giveBg.rectTransform.offsetMax = Vector2.zero;
            _giveBg.sprite = GsSprites.RoundRect(4);
            _giveBg.type = Image.Type.Sliced;
            _giveBg.raycastTarget = true;
            var gtxt = GsUI.TxtIn(giveRt, "t", L("Give", "给予"), 12.5f, Color.white,
                                  TextAlignmentOptions.Center);
            var gp = GsUI.Pointer(_giveBg);
            gp.Enter = () => _giveBg.color = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.85f);
            gp.Exit = () => _giveBg.color = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.62f);
            gp.ClickE = _ => GiveCurrent();

            _box.gameObject.SetActive(false);
        }

        /// 按 TMP 官方结构搭输入框：input(A 热区) → textArea(RectMask2D) → text + placeholder
        TMP_InputField MakeInput(RectTransform host, string name, string phText, float fs,
                                 Action<string> onChanged, float padL, string initial = "")
        {
            var inRt = GsUI.Fill(host, name, padL, 0f, padL, 0f);
            var inBg = inRt.gameObject.AddComponent<Image>();
            inBg.color = new Color(0f, 0f, 0f, 0.001f);
            inBg.raycastTarget = true;

            var areaRt = GsUI.Fill(inRt, "textArea", 0f, 0f, 0f, 0f);
            areaRt.gameObject.AddComponent<RectMask2D>();

            var txRt = GsUI.Fill(areaRt, "text", 0f, 0f, 0f, 0f);
            var tx = txRt.gameObject.AddComponent<TextMeshProUGUI>();
            tx.font = GsFonts.Main;
            tx.fontSize = fs;
            tx.color = GsTheme.Text;
            tx.alignment = TextAlignmentOptions.Left;
            tx.raycastTarget = true;
            tx.overflowMode = TextOverflowModes.Ellipsis;
            tx.text = "";

            var phRt = GsUI.Fill(areaRt, "ph", 0f, 0f, 0f, 0f);
            var ph = phRt.gameObject.AddComponent<TextMeshProUGUI>();
            ph.font = GsFonts.Main;
            ph.fontSize = fs;
            ph.color = GsTheme.TextDisabled;
            ph.alignment = TextAlignmentOptions.Left;
            ph.raycastTarget = false;
            ph.text = phText;

            inRt.gameObject.SetActive(false);
            var inf = inRt.gameObject.AddComponent<TMP_InputField>();
            inf.textViewport = areaRt;
            inf.textComponent = tx;
            inf.placeholder = ph;
            inf.fontAsset = GsFonts.Main;
            inf.caretWidth = 1;
            inf.customCaretColor = true;
            inf.caretColor = GsTheme.Accent;
            inf.selectionColor = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.28f);
            if (onChanged != null) inf.onValueChanged.AddListener(s => onChanged(s));
            inRt.gameObject.SetActive(true);
            // 初值必须在 OnEnable 之后设，否则 TMP_InputField 会用自己的空串覆盖掉
            if (!string.IsNullOrEmpty(initial)) inf.text = initial;
            return inf;
        }

        // ---------------------------------------------------------------- 搜索
        void OnSearchChanged(string s)
        {
            string next = s ?? "";
            if (next == _q) return;
            _q = next;
            // 搜索是全局的：一开始输入就回到「全部物品」，避免左侧还高亮某分类但列表显示全部结果的歧义
            if (_q.Trim().Length > 0 && _cat != "all")
            {
                _cat = "all";
                RefreshCats();
            }
            _sel = 0;
            RebuildList();
        }

        // ---------------------------------------------------------------- 分类树
        readonly List<string> _catRowIds = new List<string>();
        readonly List<Image> _catBgs = new List<Image>();
        readonly List<TextMeshProUGUI> _catTxs = new List<TextMeshProUGUI>();
        readonly List<TextMeshProUGUI> _catArrows = new List<TextMeshProUGUI>();
        readonly List<TextMeshProUGUI> _catCounts = new List<TextMeshProUGUI>();

        void RebuildCats(bool resetScroll)
        {
            var content = _catsScroll.Content;
            GsUI.DestroyChildren(content);
            _catRowIds.Clear();
            _catBgs.Clear();
            _catTxs.Clear();
            _catArrows.Clear();
            _catCounts.Clear();

            float y = 0f;
            AddCatRow(content, "all", L("All items", "全部物品"), Items.Count, 0, false, false, null, ref y);
            for (int i = 0; i < CatRoots.Count; i++)
                AddCatTreeRows(CatRoots[i], content, ref y);

            float totalH = y;
            if (resetScroll)
            {
                _catsScroll.SetContentHeight(totalH);
                _catsScroll.ScrollToTop();
            }
            else
            {
                // 展开/折叠保持当前滚动位置，不把树弹回顶部
                _catsScroll.SetContentHeightKeep(totalH);
            }
            RefreshCats();
        }

        void AddCatTreeRows(CatNode n, RectTransform content, ref float y)
        {
            if (n == null) return;
            bool expanded = CatExpanded.Contains(n.Id);
            AddCatRow(content, n.Id, n.Name, n.Count, n.Depth, n.HasChildren, expanded, n, ref y);
            if (expanded && n.HasChildren)
            {
                for (int i = 0; i < n.Children.Count; i++)
                    AddCatTreeRows(n.Children[i], content, ref y);
            }
        }

        void AddCatRow(RectTransform content, string id, string name, int count, int depth,
                       bool hasChildren, bool expanded, CatNode node, ref float y)
        {
            float rowW = CatW - 10f;
            var row = GsUI.Place(content, "c" + _catRowIds.Count, 0f, y, rowW, CatRowH);

            var bg = GsUI.Img(row, "bg", new Color(0f, 0f, 0f, 0f));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(4);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            float baseX = 4f + depth * 11f;
            TextMeshProUGUI arrowTx = null;
            if (hasChildren)
            {
                var ah = GsUI.Place(row, "arh", baseX, 1f, 15f, CatRowH - 2f);
                var ab = GsUI.Img(ah, "hit", new Color(0f, 0f, 0f, 0.001f));
                ab.rectTransform.anchorMin = Vector2.zero;
                ab.rectTransform.anchorMax = Vector2.one;
                ab.rectTransform.offsetMin = Vector2.zero;
                ab.rectTransform.offsetMax = Vector2.zero;
                ab.raycastTarget = true;
                arrowTx = GsUI.TxtIn(ah, "ar", expanded ? "▾" : "▸", 10.5f, GsTheme.TextDisabled,
                                     TextAlignmentOptions.Center);
                var apt = GsUI.Pointer(ab);
                var nref = node;
                apt.ClickE = _ => { if (nref != null) ToggleCat(nref); };
            }

            float iconX = baseX + 16f;
            Sprite iconSp = null;
            if (node != null && !string.IsNullOrEmpty(node.Icon))
                CatIconSprites.TryGetValue(node.Icon, out iconSp);
            if (iconSp != null)
            {
                var icRt = GsUI.Place(row, "ic", iconX, (CatRowH - 16f) * 0.5f, 16f, 16f);
                var ic = icRt.gameObject.AddComponent<Image>();
                ic.sprite = iconSp;
                ic.preserveAspect = true;
                ic.raycastTarget = false;
                ic.color = new Color(1f, 1f, 1f, 0.9f);
            }

            float nameLeft = baseX + 36f;
            var tx = GsUI.TxtIn(row, "t", name, 12f, GsTheme.TextSoft,
                                TextAlignmentOptions.Left, nameLeft, 0f, 46f, 0f);
            var ct = GsUI.TxtIn(row, "ct", count.ToString(), 10.5f, GsTheme.TextDisabled,
                                TextAlignmentOptions.Right, rowW - 42f, 0f, 10f, 0f);

            string rowId = id;
            var bgImg = bg;
            var ptr = GsUI.Pointer(bg);
            ptr.Enter = () => { if (_cat != rowId) bgImg.color = new Color(1f, 1f, 1f, 0.05f); };
            ptr.Exit = () => RefreshCats();
            ptr.ClickE = _ => SelectCat(rowId);

            _catRowIds.Add(rowId);
            _catBgs.Add(bg);
            _catTxs.Add(tx);
            _catArrows.Add(arrowTx);
            _catCounts.Add(ct);
            y += CatRowH;
        }

        void ToggleCat(CatNode n)
        {
            if (n == null || !n.HasChildren) return;
            if (!CatExpanded.Remove(n.Id)) CatExpanded.Add(n.Id);
            RebuildCats(false);
        }

        void SelectCat(string id)
        {
            bool hadSearch = !string.IsNullOrEmpty(_q);
            if (!hadSearch && _cat == id) return;
            if (hadSearch)
            {
                _q = "";
                if (_search != null) _search.SetTextWithoutNotify("");
            }
            _cat = id ?? "all";
            _sel = 0;
            RefreshCats();
            RebuildList();
        }

        // 只改选中态，不重建 —— 重建会把滚动位置打回顶部，同一帧还会闪一下
        void RefreshCats()
        {
            if (_catBgs == null) return;
            for (int i = 0; i < _catBgs.Count; i++)
            {
                bool on = i < _catRowIds.Count && _catRowIds[i] == _cat;
                if (_catBgs[i] != null)
                    _catBgs[i].color = on
                        ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.24f)
                        : new Color(0f, 0f, 0f, 0f);
                if (_catTxs[i] != null)
                    _catTxs[i].color = on ? Color.white : GsTheme.TextSoft;
                if (_catArrows[i] != null)
                    _catArrows[i].color = on ? Color.white : GsTheme.TextDisabled;
                if (_catCounts[i] != null)
                    _catCounts[i].color = on ? new Color(1f, 1f, 1f, 0.72f) : GsTheme.TextDisabled;
            }
        }

        void RefreshSlotColor(int slot)
        {
            if (slot < 0 || slot >= _rowBgs.Count || _rowBgs[slot] == null) return;
            bool on = _slotIdx[slot] >= 0 && _slotIdx[slot] == _sel;
            _rowBgs[slot].color = on
                ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.26f)
                : new Color(0f, 0f, 0f, 0f);
        }

        void RefreshListSel()
        {
            for (int i = 0; i < _rowBgs.Count; i++) RefreshSlotColor(i);
        }

        // ---------------------------------------------------------------- 列表列（虚拟滚动）
        void BuildListPool()
        {
            var content = _listScroll.Content;
            for (int i = 0; i < RowPool; i++)
            {
                var row = GsUI.Place(content, "row" + i, 0f, 0f, ListW - 20f, ItemRowH);

                var bg = GsUI.Img(row, "bg", new Color(0f, 0f, 0f, 0f));
                var brt = bg.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                bg.sprite = GsSprites.RoundRect(4); bg.type = Image.Type.Sliced;
                bg.raycastTarget = true;

                var ico = GsUI.Place(row, "ico", 6f, 6f, 28f, 28f);
                var icoBg = GsUI.Img(ico, "b", new Color(1f, 1f, 1f, 0.06f));
                icoBg.rectTransform.anchorMin = Vector2.zero;
                icoBg.rectTransform.anchorMax = Vector2.one;
                icoBg.rectTransform.offsetMin = Vector2.zero;
                icoBg.rectTransform.offsetMax = Vector2.zero;
                icoBg.sprite = GsSprites.RoundRect(4);
                icoBg.type = Image.Type.Sliced;
                icoBg.raycastTarget = false;
                var letter = GsUI.TxtIn(ico, "t", "", 12f, new Color(1f, 1f, 1f, 0.72f),
                                        TextAlignmentOptions.Center);
                letter.raycastTarget = false;

                var spRt = GsUI.Fill(ico, "sp", 2f, 2f, 2f, 2f);
                var spImg = spRt.gameObject.AddComponent<Image>();
                spImg.preserveAspect = true;
                spImg.raycastTarget = false;
                spImg.enabled = false;

                var nm = GsUI.TxtIn(row, "nm", "", 12.5f, GsTheme.Text,
                                    TextAlignmentOptions.TopLeft, 40f, 5f, 6f, 0f);
                var sub = GsUI.TxtIn(row, "sub", "", 10.5f, GsTheme.TextDisabled,
                                     TextAlignmentOptions.TopLeft, 40f, 21f, 6f, 0f);
                nm.raycastTarget = false;
                sub.raycastTarget = false;

                int slot = i;
                var ptr = GsUI.Pointer(bg);
                ptr.Enter = () =>
                {
                    if (_slotIdx[slot] >= 0 && _slotIdx[slot] != _sel)
                        bg.color = new Color(1f, 1f, 1f, 0.05f);
                };
                ptr.Exit = () => RefreshSlotColor(slot);
                ptr.ClickE = _ =>
                {
                    int k = _slotIdx[slot];
                    if (k < 0 || k >= _view.Count) return;
                    _sel = k;
                    RefreshListSel();
                    ShowDetail();
                };

                _rowRoots.Add(row);
                _rowBgs.Add(bg);
                _rowIcoImg.Add(spImg);
                _rowLetter.Add(letter);
                _rowName.Add(nm);
                _rowSub.Add(sub);
                _slotIdx.Add(-1);
                row.gameObject.SetActive(false);
            }
            _poolReady = true;
        }

        bool InSelectedCat(string itemCat)
        {
            if (_cat == "all") return true;
            string c = itemCat;
            for (int guard = 0; guard < 12 && !string.IsNullOrEmpty(c); guard++)
            {
                if (c == _cat) return true;
                if (!CatById.TryGetValue(c, out var node)) break;
                c = node.Parent;
            }
            return false;
        }

        void RebuildList()
        {
            _view.Clear();
            string q = (_q ?? "").Trim().ToLowerInvariant();
            bool searching = q.Length > 0;
            for (int i = 0; i < Items.Count; i++)
            {
                // 搜索时跨全部分类查找，不受左侧当前选中分类影响
                if (searching)
                {
                    if ((Items[i].Search ?? "").IndexOf(q, StringComparison.Ordinal) < 0) continue;
                }
                else if (!InSelectedCat(Items[i].Cat)) continue;
                _view.Add(i);
            }
            if (_sel >= _view.Count) _sel = 0;
            if (_sel < 0) _sel = 0;

            bool none = _view.Count == 0;
            if (_empty != null)
            {
                _empty.gameObject.SetActive(none);
                if (none)
                {
                    _empty.text = (Items.Count == 0 && !string.IsNullOrEmpty(_loadErr))
                        ? _loadErr
                        : L("No items match", "没有匹配的物品");
                    _empty.rectTransform.anchorMin = Vector2.zero;
                    _empty.rectTransform.anchorMax = Vector2.one;
                    _empty.rectTransform.offsetMin = new Vector2(10f, -120f);
                    _empty.rectTransform.offsetMax = new Vector2(-10f, -60f);
                    _empty.enableWordWrapping = true;
                }
            }

            if (_poolReady)
            {
                _first = -2;
                _listScroll.SetContentHeight(Mathf.Max(_view.Count * ItemRowH, 1f));
                _listScroll.ScrollToTop();
                UpdateVisibleRows(true);
            }
            ShowDetail();
        }

        void BindRow(int slot, int k)
        {
            var it = Items[_view[k]];
            _rowName[slot].text = it.Name;
            _rowSub[slot].text = (string.IsNullOrEmpty(it.Short) || it.Short == it.Name ? "" : it.Short + " · ") + it.Tpl;
            _rowLetter[slot].text = it.Letter;
            ApplyRowIcon(slot, it.Tpl);
        }

        void ApplyRowIcon(int slot, string tpl)
        {
            Sprite sp = null;
            bool has = GsItemIcons.TryGet(tpl, out sp) && sp != null;
            _rowIcoImg[slot].enabled = has;
            if (has) _rowIcoImg[slot].sprite = sp;
            _rowLetter[slot].enabled = !has;
            if (!has) GsItemIcons.Request(tpl);
        }

        void UpdateVisibleRows(bool force)
        {
            if (!_poolReady) return;
            if (_view.Count == 0)
            {
                _first = -1;
                for (int s = 0; s < _rowRoots.Count; s++)
                {
                    _slotIdx[s] = -1;
                    if (_rowRoots[s].gameObject.activeSelf) _rowRoots[s].gameObject.SetActive(false);
                }
                return;
            }
            float offset = _listScroll.Content != null ? _listScroll.Content.anchoredPosition.y : 0f;
            int first = Mathf.Max(0, (int)(offset / ItemRowH) - 1);
            if (!force && first == _first) return;
            _first = first;
            for (int s = 0; s < _rowRoots.Count; s++)
            {
                int k = first + s;
                if (k < _view.Count)
                {
                    if (!_rowRoots[s].gameObject.activeSelf) _rowRoots[s].gameObject.SetActive(true);
                    _slotIdx[s] = k;
                    _rowRoots[s].anchoredPosition = new Vector2(0f, -(k * ItemRowH));
                    BindRow(s, k);
                }
                else
                {
                    _slotIdx[s] = -1;
                    if (_rowRoots[s].gameObject.activeSelf) _rowRoots[s].gameObject.SetActive(false);
                }
            }
            RefreshListSel();
        }

        void RefreshIcons()
        {
            for (int s = 0; s < _slotIdx.Count; s++)
            {
                int k = _slotIdx[s];
                if (k < 0 || k >= _view.Count) continue;
                ApplyRowIcon(s, Items[_view[k]].Tpl);
            }
            RefreshDetailIcon();
        }

        void RefreshDetailIcon()
        {
            if (_dIcoImg == null || _dIco == null) return;
            if (_view.Count == 0 || _sel < 0 || _sel >= _view.Count)
            {
                _dIcoImg.enabled = false;
                _dIco.enabled = true;
                return;
            }
            var it = Items[_view[_sel]];
            ApplyIconToDetail(it.Tpl, it.Letter);
        }

        void ApplyIconToDetail(string tpl, string fallback)
        {
            Sprite sp = null;
            bool has = GsItemIcons.TryGet(tpl, out sp) && sp != null;
            _dIcoImg.enabled = has;
            if (has) _dIcoImg.sprite = sp;
            _dIco.enabled = !has;
            _dIco.text = fallback;
            if (!has) GsItemIcons.Request(tpl);
        }

        void Update()
        {
            if (_box == null || !_box.gameObject.activeSelf || !_poolReady) return;
            GsItemIcons.Tick(Time.unscaledDeltaTime);
            int v = GsItemIcons.Version;
            if (v != _iconVer)
            {
                _iconVer = v;
                RefreshIcons();
            }
        }

        string CatPath(string id)
        {
            if (string.IsNullOrEmpty(id)) return L("Other", "其他");
            var parts = new List<string>();
            string c = id;
            for (int guard = 0; guard < 12 && !string.IsNullOrEmpty(c); guard++)
            {
                if (!CatById.TryGetValue(c, out var node)) break;
                if (!string.IsNullOrEmpty(node.Name)) parts.Add(node.Name);
                c = node.Parent;
            }
            if (parts.Count == 0) return id == OtherCat ? L("Other", "其他") : id;
            parts.Reverse();
            return string.Join(" / ", parts.ToArray());
        }

        // ---------------------------------------------------------------- 详情
        void ShowDetail()
        {
            if (_view.Count == 0 || _sel < 0 || _sel >= _view.Count)
            {
                _dIco.enabled = true;
                _dIco.text = "?";
                if (_dIcoImg != null) _dIcoImg.enabled = false;
                _dName.text = "—";
                _dId.text = "—";
                _dText.text = "";
                return;
            }
            var it = Items[_view[_sel]];
            _dIco.text = it.Letter;
            ApplyIconToDetail(it.Tpl, it.Letter);
            _dName.text = it.Name;
            _dId.text = it.Tpl;
            string catLabel = CatPath(it.Cat);
            string shortLine = (string.IsNullOrEmpty(it.Short) || it.Short == it.Name) ? "" : L("Short name: ", "短名：") + it.Short + "\n";
            string sizeLine = L("Size: ", "尺寸：") + Math.Max(1, it.W) + "×" + Math.Max(1, it.H) + "\n";
            string priceLine = "";
            if (it.Price > 0.5)
                priceLine = L("Handbook price: ", "手册参考价：") + Math.Round(it.Price).ToString("0") + L(" roubles", " 卢布") + "\n";
            _dText.text = shortLine
                        + L("Category: ", "分类：") + catLabel + "\n"
                        + sizeLine
                        + priceLine
                        + L("Template ID: ", "模板 ID：") + it.Tpl;
        }

        void RefreshFir()
        {
            if (_firTx == null) return;
            _firTx.text = (_fir ? "✓ " : "○ ") + L("Found in Raid", "标为已搜刮");
            _firTx.color = _fir ? GsTheme.Accent : GsTheme.TextDisabled;
        }

        static Sprite DecodeIcon(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return null;
            try
            {
                byte[] bytes = Convert.FromBase64String(b64);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, bytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                return sp;
            }
            catch
            {
                return null;
            }
        }

        void ReloadItems()
        {
            Items.Clear();
            CatNodes.Clear();
            CatRoots.Clear();
            CatById.Clear();
            _loadErr = null;
            _itemsLang = GsI18n.Lang;
            try
            {
                string body = "{\"lang\":\"" + (GsI18n.IsZh ? "zh" : "en") + "\"}";
                string resp, err;
                if (!GsServerClient.Post("/gamesense/items", body, out resp, out err))
                {
                    _loadErr = GsServerClient.Describe(err);
                    return;
                }
                var root = GsJson.Obj(GsJson.Parse(resp ?? ""));

                // 1) 分类树（服务端按先序排列，父节点总在子节点前）
                var catArr = GsJson.ListOf(root, "categories");
                if (catArr != null)
                {
                    for (int i = 0; i < catArr.Count; i++)
                    {
                        var d = GsJson.Obj(catArr[i]);
                        if (d == null) continue;
                        string id = GsJson.Str(d, "id", "");
                        if (string.IsNullOrEmpty(id) || CatById.ContainsKey(id)) continue;
                        var node = new CatNode
                        {
                            Id = id,
                            Parent = GsJson.Str(d, "parent", ""),
                            Name = GsFonts.Sanitize(GsJson.Str(d, "name", id)),
                            Icon = GsJson.Str(d, "icon", ""),
                            Count = GsJson.Int(d, "count", 0)
                        };
                        CatById[id] = node;
                        CatNodes.Add(node);
                        if (!string.IsNullOrEmpty(node.Parent) && CatById.TryGetValue(node.Parent, out var parent))
                        {
                            node.Depth = parent.Depth + 1;
                            parent.Children.Add(node);
                        }
                        else
                        {
                            node.Parent = "";
                            node.Depth = 0;
                            CatRoots.Add(node);
                        }
                    }
                }

                // 默认展开所有顶层分类，子分类保持折叠
                if (!_catExpInit && CatNodes.Count > 0)
                {
                    _catExpInit = true;
                    for (int i = 0; i < CatNodes.Count; i++)
                    {
                        if (CatNodes[i].Depth == 0 && CatNodes[i].HasChildren)
                            CatExpanded.Add(CatNodes[i].Id);
                    }
                }

                // 2) 分类图标（base64 PNG → Sprite，跨语言缓存）
                var icons = GsJson.StrMap(root, "icons");
                if (icons != null)
                {
                    foreach (var kv in icons)
                    {
                        if (string.IsNullOrEmpty(kv.Key) || CatIconSprites.ContainsKey(kv.Key)) continue;
                        var sp = DecodeIcon(kv.Value);
                        if (sp != null) CatIconSprites[kv.Key] = sp;
                    }
                }

                // 3) 物品列表
                var arr = GsJson.ListOf(root, "items");
                if (arr == null)
                {
                    _loadErr = L("Server returned no item list", "服务端没有返回物品列表");
                    return;
                }
                for (int i = 0; i < arr.Count; i++)
                {
                    var d = GsJson.Obj(arr[i]);
                    if (d == null) continue;
                    string tpl = GsJson.Str(d, "tpl", "");
                    string name = GsJson.Str(d, "name", tpl);
                    string sh = GsJson.Str(d, "short", name);
                    string cat = GsJson.Str(d, "cat", OtherCat);
                    string letter = string.IsNullOrEmpty(name) ? "?" : name.Substring(0, 1);
                    int w = Math.Max(1, GsJson.Int(d, "w", 1));
                    int h = Math.Max(1, GsJson.Int(d, "h", 1));
                    double price = 0d;
                    if (d.TryGetValue("price", out var pv) && pv is double pd) price = pd;
                    string catPath = CatPath(cat);
                    string search = ((name ?? "") + "\n" + (sh ?? "") + "\n" + (tpl ?? "") + "\n" + catPath).ToLowerInvariant();
                    Items.Add(new It
                    {
                        Cat = cat, Name = name, Short = sh, Letter = letter, Tpl = tpl,
                        Search = search, W = w, H = h, Price = price
                    });
                }

                if (_cat != "all" && !CatById.ContainsKey(_cat))
                    _cat = "all";
            }
            catch (Exception e)
            {
                _loadErr = L("Item list parse failed: ", "物品列表解析失败：") + e.Message;
            }
        }

        static void ToastGive(string body)
        {
            try
            {
                string resp, err;
                if (!GsServerClient.Post("/gamesense/give", body, out resp, out err))
                {
                    GsNotify.Toast(GsServerClient.Describe(err), 3.8f);
                    return;
                }
                var d = GsJson.Obj(GsJson.Parse(resp ?? ""));
                bool ok = GsJson.Bool(d, "ok", false);
                string msg = GsJson.Str(d, "message", "");
                if (string.IsNullOrEmpty(msg)) msg = ok ? L("Sent by mail", "已通过邮件发送") : L("Give failed", "给予失败");
                GsNotify.Toast(msg.Replace("\r", " ").Replace("\n", " "), ok ? 3.2f : 3.6f);
            }
            catch (Exception e)
            {
                GsNotify.Toast(L("Give failed: ", "给予失败：") + e.Message, 3.2f);
            }
        }

        public static void GiveLatestBuild(bool weapon)
        {
            string kind = weapon ? "weapon_build" : "equipment_build";
            string body = "{\"kind\":\"" + kind + "\",\"buildId\":\"\",\"fir\":true,\"lang\":\"" + (GsI18n.IsZh ? "zh" : "en") + "\"}";
            ToastGive(body);
        }

        void GiveCurrent()
        {
            if (_busy) return;
            if (_view.Count == 0 || _sel < 0 || _sel >= _view.Count)
            {
                GsNotify.Toast(L("Select an item first", "请先选择一个物品"), 2f);
                return;
            }
            var it = Items[_view[_sel]];
            string q = _qty != null ? (_qty.text ?? "") : "1";
            int qty;
            if (!int.TryParse(q, out qty) || qty < 1 || qty > 100)
            {
                GsNotify.Toast(L("Quantity must be 1–100", "数量需在 1–100 之间"), 2.4f);
                return;
            }
            _busy = true;
            try
            {
                string body = "{\"tpl\":\"" + it.Tpl + "\",\"count\":" + qty + ",\"fir\":" + (_fir ? "true" : "false") +
                              ",\"lang\":\"" + (GsI18n.IsZh ? "zh" : "en") + "\"}";
                ToastGive(body);
            }
            finally { _busy = false; }
        }
    }
}