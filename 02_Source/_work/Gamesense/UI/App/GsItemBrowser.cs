// GsItemBrowser.cs — 库存页「物品浏览」→ 打开，对应 index.html 的 .iv-window（880×548 三栏）
// 结构：顶栏(标题 + 搜索 + ×) / 分类列 100 / 列表列 296 / 详情列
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
        // ---------- 数据：照抄 index.html 的 IV_CATS / IV_ITEMS ----------
        struct It { public string Cat, En, Zh, Letter, DZh, DEn; }

        static readonly string[][] Cats =
        {
            new[]{ "all", "All", "全部" },
            new[]{ "weapons", "Weapons", "武器" },
            new[]{ "ammo", "Ammo", "弹药" },
            new[]{ "armor", "Armor", "护甲" },
            new[]{ "medical", "Medical", "医疗" },
            new[]{ "keys", "Keys", "钥匙" },
            new[]{ "valuables", "Valuables", "贵重品" },
            new[]{ "barter", "Barter", "杂物" },
        };

        static readonly It[] Items =
        {
            new It{Cat="weapons",En="AK-74M",Zh="AK-74M",Letter="枪",DZh="5.45x39 突击步枪，配件生态最全，塔科夫的主力步枪。",DEn="5.45x39 assault rifle with the widest attachment coverage."},
            new It{Cat="weapons",En="M4A1",Zh="M4A1",Letter="枪",DZh="5.56x45 突击步枪，射速快精度高，吃弹成本也高。",DEn="5.56x45 assault rifle, fast and accurate, expensive to feed."},
            new It{Cat="weapons",En="SVD-S",Zh="SVD-S",Letter="枪",DZh="7.62x54R 半自动狙击步枪，折叠枪托版本。",DEn="7.62x54R semi-auto sniper rifle with a folding stock."},
            new It{Cat="weapons",En="MP5",Zh="MP5",Letter="枪",DZh="9x19 冲锋枪，后坐力低，室内近战顺手。",DEn="9x19 SMG with low recoil for close quarters."},
            new It{Cat="weapons",En="KS-23M",Zh="KS-23M",Letter="枪",DZh="23x75 泵动霰弹枪，弹药稀有但近距离极狠。",DEn="23x75 pump shotgun, rare ammo but brutal up close."},
            new It{Cat="ammo",En="5.45 BS",Zh="5.45 BS",Letter="弹",DZh="穿甲弹，穿透 51，5.45 口径的中高端选择。",DEn="Armor-piercing 5.45 round with 51 penetration."},
            new It{Cat="ammo",En="7.62 BP",Zh="7.62 BP",Letter="弹",DZh="7.62x39 穿甲弹，中距离性价比最高。",DEn="7.62x39 AP round, best value at mid range."},
            new It{Cat="ammo",En="M61",Zh="M61",Letter="弹",DZh="7.62x51 穿甲弹，一枪能打穿五级甲。",DEn="7.62x51 AP round that punches through class 5."},
            new It{Cat="ammo",En="M855A1",Zh="M855A1",Letter="弹",DZh="5.56x45 穿甲弹，比 M995 便宜但够用。",DEn="5.56x45 AP round, cheaper than M995."},
            new It{Cat="ammo",En="9x19 AP 6.3",Zh="9x19 AP 6.3",Letter="弹",DZh="9x19 穿甲弹，冲锋枪打四级甲用。",DEn="9x19 AP round for SMGs against class 4."},
            new It{Cat="armor",En="Slick",Zh="Slick",Letter="甲",DZh="六级胸甲，陶瓷插板，抗打但耐久掉得快。",DEn="Class 6 chest rig with ceramic plates."},
            new It{Cat="armor",En="Zhuk-6a",Zh="Zhuk-6a",Letter="甲",DZh="六级重甲，覆盖面积大，跑起来沉。",DEn="Class 6 heavy armor with wide coverage."},
            new It{Cat="armor",En="Gzhel-K",Zh="Gzhel-K",Letter="甲",DZh="五级胸甲，价格和防护比较均衡。",DEn="Class 5 chest armor with balanced price."},
            new It{Cat="armor",En="FAST MT",Zh="FAST MT 头盔",Letter="头",DZh="四级头盔，带护耳，可以装面罩。",DEn="Class 4 helmet with ear covers and a visor slot."},
            new It{Cat="armor",En="Altyn",Zh="Altyn 头盔",Letter="头",DZh="五级重盔，带防弹面罩，视野受限。",DEn="Class 5 heavy helmet with a ballistic visor."},
            new It{Cat="medical",En="Salewa",Zh="Salewa 急救包",Letter="医",DZh="400 点治疗量，止血治疗一体。",DEn="400 HP medkit that stops bleeds and heals."},
            new It{Cat="medical",En="IFAK",Zh="IFAK 单兵急救包",Letter="医",DZh="300 点治疗量，体积小，适合多带几个。",DEn="300 HP medkit, compact enough to stack."},
            new It{Cat="medical",En="Grizzly",Zh="Grizzly 医疗箱",Letter="医",DZh="1800 点治疗量，能处理骨折，占 3x3。",DEn="1800 HP medkit that also fixes fractures."},
            new It{Cat="medical",En="Surv12",Zh="Surv12 手术包",Letter="医",DZh="野外手术，能接断肢恢复肢体。",DEn="Field surgery kit that restores blacked limbs."},
            new It{Cat="medical",En="CAT tourniquet",Zh="CAT 止血带",Letter="医",DZh="止重度出血，最常用的消耗品之一。",DEn="Stops heavy bleeds, the most used consumable."},
            new It{Cat="medical",En="Morphine",Zh="吗啡",Letter="医",DZh="止痛针，暂时免疫疼痛，还能跑。",DEn="Painkiller injector that removes pain."},
            new It{Cat="keys",En="Dorm room 314",Zh="宿舍 314 房",Letter="钥",DZh="海关宿舍三楼，保险箱房，新手最爱。",DEn="Customs dorm third floor, the safe room."},
            new It{Cat="keys",En="Lab. Black Keycard",Zh="实验室黑卡",Letter="钥",DZh="实验室入口卡，一次性道具。",DEn="One-use Labs access card."},
            new It{Cat="keys",En="Resort east 222",Zh="疗养院东 222",Letter="钥",DZh="海岸线疗养院东楼 222 房。",DEn="Shoreline resort east wing room 222."},
            new It{Cat="keys",En="Reserve armory",Zh="军事基地军械库",Letter="钥",DZh="储备站地下军械库钥匙。",DEn="Reserve underground armory key."},
            new It{Cat="keys",En="Tarkov 11SR",Zh="塔科夫市 11SR",Letter="钥",DZh="塔科夫市 11SR 房间钥匙卡。",DEn="Streets of Tarkov 11SR keycard."},
            new It{Cat="valuables",En="Graphics card",Zh="图形卡",Letter="贵",DZh="跳蚤价格最高的杂物之一。",DEn="One of the most valuable barter items on the flea."},
            new It{Cat="valuables",En="LEDX",Zh="LEDX 皮肤透照仪",Letter="贵",DZh="医疗用品，任务和跳蚤都抢手。",DEn="Medical device wanted by quests and the flea alike."},
            new It{Cat="valuables",En="Physical bitcoin",Zh="物理比特币",Letter="贵",DZh="比特币实体化，能直接卖。",DEn="A physical bitcoin, sells straight to traders."},
            new It{Cat="valuables",En="Gold chain",Zh="金链",Letter="贵",DZh="贵重品，单格价值高。",DEn="Valuable item with a high per-slot price."},
            new It{Cat="valuables",En="Intelligence folder",Zh="情报文件夹",Letter="贵",DZh="情报类杂物，跳蚤价稳定。",DEn="Intelligence barter item with a stable flea price."},
            new It{Cat="barter",En="Bolts",Zh="螺栓",Letter="杂",DZh="最常见的建造材料。",DEn="The most common hideout building material."},
            new It{Cat="barter",En="Wires",Zh="电线",Letter="杂",DZh="藏身处建造和任务都要。",DEn="Needed for hideout upgrades and quests."},
            new It{Cat="barter",En="Duct tape",Zh="布基胶带",Letter="杂",DZh="便宜的建造材料。",DEn="A cheap hideout material."},
            new It{Cat="barter",En="Capacitors",Zh="电容",Letter="杂",DZh="电子类建造材料，跳蚤价不低。",DEn="Electronic barter item with decent flea value."},
            new It{Cat="barter",En="Power cord",Zh="电源线",Letter="杂",DZh="藏身处供电用。",DEn="Used for hideout power."},
            new It{Cat="barter",En="Dry fuel",Zh="干燥燃料",Letter="杂",DZh="发电用燃料，能换东西。",DEn="Generator fuel, useful for barters."},
        };

        // ---------- 尺寸（CSS .iv-*）----------
        const float W = 880f, H = 548f;
        const float BarH = 40f, CatW = 100f, ListW = 296f;
        const float CatRowH = 28f, ItemRowH = 40f;

        static GsItemBrowser _inst;
        RectTransform _box;
        CanvasGroup _cg;
        int _session;
        string _lang;

        RectTransform _catsHost, _listHost, _detailHost;
        GsScroll _catsScroll, _listScroll;
        TMP_InputField _search, _qty;
        TextMeshProUGUI _dIco, _dName, _dId, _dText, _empty;
        Image _dIcoBg;
        Image _giveBg;

        string _cat = "all", _q = "";
        int _sel;
        readonly List<int> _view = new List<int>();
        bool _drag; Vector2 _dragOff;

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
            _inst.RebuildCats();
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

            // 搜索框
            var searchBox = GsUI.Panel(bar, "search", 106f, 7f, 380f, 26f,
                                       new Color(1f, 1f, 1f, 0.035f), 4,
                                       new Color(1f, 1f, 1f, 0.07f), 1f);
            var sh2 = searchBox.rectTransform.parent as RectTransform;
            _search = MakeInput(sh2, "in", L("Search name or ID", "搜索名称或 ID"), 12f, s =>
            {
                _q = s ?? "";
                _sel = 0;
                RebuildList();
            }, 9f);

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

            // 左：分类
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

        // ---------------------------------------------------------------- 分类列
        readonly System.Collections.Generic.List<Image> _catBgs = new System.Collections.Generic.List<Image>();
        readonly System.Collections.Generic.List<TextMeshProUGUI> _catTxs = new System.Collections.Generic.List<TextMeshProUGUI>();
        readonly System.Collections.Generic.List<Image> _rowBgs = new System.Collections.Generic.List<Image>();

        void RebuildCats()
        {
            var content = _catsScroll.Content;
            GsUI.DestroyChildren(content);
            _catBgs.Clear();
            _catTxs.Clear();

            float y = 0f;
            for (int i = 0; i < Cats.Length; i++)
            {
                var c = Cats[i];
                var row = GsUI.Place(content, "c" + i, 0f, y, CatW - 10f, CatRowH);

                var bg = GsUI.Img(row, "bg", new Color(0f, 0f, 0f, 0f));
                var brt = bg.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                bg.sprite = GsSprites.RoundRect(4); bg.type = Image.Type.Sliced;
                bg.raycastTarget = true;

                var tx = GsUI.TxtIn(row, "t", L(c[1], c[2]), 12.5f, GsTheme.TextSoft,
                                    TextAlignmentOptions.Left, 9f, 0f, 9f, 0f);

                _catBgs.Add(bg);
                _catTxs.Add(tx);

                string id = c[0];
                var bgImg = bg;
                var ptr = GsUI.Pointer(bg);
                ptr.Enter = () => { if (_cat != id) bgImg.color = new Color(1f, 1f, 1f, 0.05f); };
                ptr.Exit = () => RefreshCats();
                ptr.ClickE = _ =>
                {
                    if (_cat == id) return;
                    _cat = id;
                    _sel = 0;
                    RefreshCats();
                    RebuildList();
                };
                y += CatRowH;
            }
            _catsScroll.SetContentHeight(y);
            _catsScroll.ScrollToTop();
            RefreshCats();
        }

        // 只改选中态，不重建 —— 重建会把滚动位置打回顶部，同一帧还会闪一下
        void RefreshCats()
        {
            for (int i = 0; i < _catBgs.Count && i < Cats.Length; i++)
            {
                bool on = Cats[i][0] == _cat;
                if (_catBgs[i] != null)
                    _catBgs[i].color = on
                        ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.24f)
                        : new Color(0f, 0f, 0f, 0f);
                if (_catTxs[i] != null)
                    _catTxs[i].color = on ? Color.white : GsTheme.TextSoft;
            }
        }

        void RefreshListSel()
        {
            for (int i = 0; i < _rowBgs.Count; i++)
            {
                if (_rowBgs[i] == null) continue;
                _rowBgs[i].color = i == _sel
                    ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.26f)
                    : new Color(0f, 0f, 0f, 0f);
            }
        }

        // ---------------------------------------------------------------- 列表列
        void RebuildList()
        {
            _view.Clear();
            _rowBgs.Clear();
            string q = (_q ?? "").Trim();
            for (int i = 0; i < Items.Length; i++)
            {
                if (_cat != "all" && Items[i].Cat != _cat) continue;
                if (q.Length > 0)
                {
                    bool hit = (Items[i].En ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (Items[i].Zh ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit) continue;
                }
                _view.Add(i);
            }
            if (_sel >= _view.Count) _sel = 0;

            var content = _listScroll.Content;
            GsUI.DestroyChildren(content);

            float y = 0f;
            for (int k = 0; k < _view.Count; k++)
            {
                int idx = _view[k];
                var it = Items[idx];
                bool on = k == _sel;
                var row = GsUI.Place(content, "it" + k, 0f, y, ListW - 20f, ItemRowH);

                var bg = GsUI.Img(row, "bg", on
                    ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.26f)
                    : new Color(0f, 0f, 0f, 0f));
                var brt = bg.rectTransform;
                brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                bg.sprite = GsSprites.RoundRect(4); bg.type = Image.Type.Sliced;
                bg.raycastTarget = true;

                var ico = GsUI.Place(row, "ico", 8f, 9f, 22f, 22f);
                var icoBg = GsUI.Img(ico, "b", new Color(1f, 1f, 1f, 0.07f));
                icoBg.rectTransform.anchorMin = Vector2.zero;
                icoBg.rectTransform.anchorMax = Vector2.one;
                icoBg.rectTransform.offsetMin = Vector2.zero;
                icoBg.rectTransform.offsetMax = Vector2.zero;
                icoBg.sprite = GsSprites.RoundRect(3);
                icoBg.type = Image.Type.Sliced;
                GsUI.TxtIn(ico, "t", it.Letter, 11f, new Color(1f, 1f, 1f, 0.72f),
                           TextAlignmentOptions.Center);

                // 两行都改成 TopLeft + 各占各的高度，之前用居中在 34 高里会把两行压到一起
                GsUI.TxtIn(row, "nm", L(it.En, it.Zh), 12.5f, GsTheme.Text,
                           TextAlignmentOptions.TopLeft, 39f, 6f, 6f, 0f);
                GsUI.TxtIn(row, "sub", L(it.Cat, CatZh(it.Cat)), 10.5f, GsTheme.TextDisabled,
                           TextAlignmentOptions.TopLeft, 39f, 23f, 6f, 0f);

                int click = k;
                _rowBgs.Add(bg);
                var ptr = GsUI.Pointer(bg);
                var bgImg = bg;
                ptr.Enter = () => { if (_sel != click) bgImg.color = new Color(1f, 1f, 1f, 0.05f); };
                ptr.Exit = () => RefreshListSel();
                ptr.ClickE = _ =>
                {
                    _sel = click;
                    RefreshListSel();
                    ShowDetail();
                };
                y += ItemRowH;
            }

            bool none = _view.Count == 0;
            if (_empty != null)
            {
                _empty.gameObject.SetActive(none);
                if (none)
                {
                    _empty.rectTransform.anchorMin = Vector2.zero;
                    _empty.rectTransform.anchorMax = Vector2.one;
                    _empty.rectTransform.offsetMin = new Vector2(0f, -120f);
                    _empty.rectTransform.offsetMax = new Vector2(0f, -80f);
                }
            }

            _listScroll.SetContentHeight(Mathf.Max(y, 1f));
            _listScroll.ScrollToTop();
            ShowDetail();
        }

        static string CatZh(string id)
        {
            for (int i = 0; i < Cats.Length; i++)
                if (Cats[i][0] == id) return Cats[i][2];
            return id;
        }

        // ---------------------------------------------------------------- 详情
        void ShowDetail()
        {
            if (_view.Count == 0 || _sel < 0 || _sel >= _view.Count)
            {
                _dIco.text = "?";
                _dName.text = "—";
                _dId.text = "—";
                _dText.text = "";
                return;
            }
            var it = Items[_view[_sel]];
            _dIco.text = it.Letter;
            _dName.text = L(it.En, it.Zh);
            _dId.text = it.Cat + " · " + it.En;
            _dText.text = L(it.DEn, it.DZh);
        }

        void GiveCurrent()
        {
            if (_view.Count == 0 || _sel < 0 || _sel >= _view.Count) return;
            var it = Items[_view[_sel]];
            string q = _qty != null ? (_qty.text ?? "") : "1";
            if (string.IsNullOrEmpty(q)) q = "1";
            GsNotify.Toast(L("Given ", "已给予 ") + L(it.En, it.Zh) + " ×" + q, 1.8f);
        }
    }
}
