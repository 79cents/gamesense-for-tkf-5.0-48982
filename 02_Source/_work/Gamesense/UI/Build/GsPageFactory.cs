// GsPageFactory.cs — 一个页面：可选子页签条 + 两列卡片滚动区
// 卡间联动（暴力开关 → 演练卡锁定）时只重建受影响的那一列，不动整页
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsPageView : MonoBehaviour
    {
        public string Id;
        public List<GsScroll> Scrolls = new List<GsScroll>();
        List<GameObject> _panels = new List<GameObject>();
        List<Vector2> _panelHome = new List<Vector2>();   // 各子页签面板的原始位置，入场动画要回到这里
        List<Image> _tabBg = new List<Image>();
        List<TextMeshProUGUI> _tabTx = new List<TextMeshProUGUI>();
        List<RectTransform> _tabUl = new List<RectTransform>();
        int _active;

        /// 一列卡：重建时按这份数据重新铺
        class ColData
        {
            public RectTransform Rt;
            public List<CardDef> Cards;
            public bool BlockLocked;
            public bool Compact;
            public float W;
            public int Block;
        }

        readonly List<ColData> _cols = new List<ColData>();
        Action<RowDef> _outer, _gear, _axis;

        public void Select(int i, bool animate)
        {
            if (_panels.Count == 0) return;
            i = Mathf.Clamp(i, 0, _panels.Count - 1);
            for (int k = 0; k < _panels.Count; k++)
                _panels[k].SetActive(k == i);

            for (int k = 0; k < _tabBg.Count; k++)
            {
                bool on = k == i;
                var bg = _tabBg[k];
                var tx = _tabTx[k];
                var ul = _tabUl[k];

                if (animate)
                {
                    var fromC = bg.color;
                    var toC = on ? GsTheme.AccentA(0.14f) : new Color(0, 0, 0, 0);
                    var txFrom = tx.color;
                    var txTo = on ? Color.white : GsTheme.TextDisabled;
                    float ulFrom = ul.sizeDelta.y;
                    float ulTo = on ? 2f : 0f;
                    GsTween.Run("st_" + Id + "_" + k, 0f, 1f, GsTheme.TTabBg, t =>
                    {
                        if (bg != null) bg.color = Color.Lerp(fromC, toC, t);
                        if (tx != null) tx.color = Color.Lerp(txFrom, txTo, t);
                        if (ul != null) ul.sizeDelta = new Vector2(ul.sizeDelta.x, Mathf.Lerp(ulFrom, ulTo, t));
                    });
                }
                else
                {
                    bg.color = on ? GsTheme.AccentA(0.14f) : new Color(0, 0, 0, 0);
                    tx.color = on ? Color.white : GsTheme.TextDisabled;
                    ul.sizeDelta = new Vector2(ul.sizeDelta.x, on ? 2f : 0f);
                }

                if (ul.gameObject.activeSelf != on) ul.gameObject.SetActive(on);
            }

            _active = i;

            // 子页签面板入场：CSS .subpage.active 的 pageIn —— 淡入 + 上移 10px + 缩 0.6%，0.30s
            if (animate && i < _panels.Count && i < _panelHome.Count)
            {
                var go = _panels[i];
                var prt = (RectTransform)go.transform;
                var pcg = go.GetComponent<CanvasGroup>();
                if (pcg == null) pcg = go.AddComponent<CanvasGroup>();

                Vector2 home = _panelHome[i];
                Vector2 start = home + new Vector2(0f, -10f);
                pcg.alpha = 0f;
                prt.anchoredPosition = start;
                prt.localScale = new Vector3(0.994f, 0.994f, 1f);

                GsTween.Run("subin_" + Id + "_" + i, 0f, 1f, GsTheme.TPageIn, t =>
                {
                    if (pcg == null) return;
                    pcg.alpha = t;
                    prt.anchoredPosition = Vector2.Lerp(start, home, t);
                    float s = Mathf.Lerp(0.994f, 1f, t);
                    prt.localScale = new Vector3(s, s, 1f);
                }, () =>
                {
                    if (pcg != null) pcg.alpha = 1f;
                    if (prt != null) { prt.anchoredPosition = home; prt.localScale = Vector3.one; }
                });
            }
            if (i < Scrolls.Count && Scrolls[i] != null) Scrolls[i].ScrollToTop();
            // 切子页签后重新套用顶栏搜索词，免得刚切过来的面板把所有行都露出来
            GsWindow.ReapplyFilter();
        }

        public int Active => _active;

        // ---------- 列装配 ----------
        void FillColumn(ColData cd)
        {
            for (int i = cd.Rt.childCount - 1; i >= 0; i--)
            {
                var t = cd.Rt.GetChild(i);
                t.SetParent(null, false);      // 先脱层级，避免与新建的卡叠一帧
                Destroy(t.gameObject);
            }

            float y = 0f;
            for (int k = 0; k < cd.Cards.Count; k++)
            {
                var c = cd.Cards[k];
                bool lockd = cd.BlockLocked || c.Locked;
                // 开发期灰显：没标 ready 的卡整张当「未实现」处理。
                // 卡里个别已经做完的行由 GsCardFactory 按行上的 ready 单独放行
                if (GsDev.TodoMode && !c.Ready) lockd = true;
                float ch = GsCardFactory.Build(cd.Rt, c, y, cd.W, cd.Compact, lockd,
                                               OnRow, _gear, _axis);
                y += ch + GsTheme.CardGap;
            }
            if (y > 0f) y -= GsTheme.CardGap;
            cd.Rt.sizeDelta = new Vector2(cd.W, y);
            // 重建列里的行是新挂上 GsRowFilter 的，重建完立刻按当前搜索词过滤
            GsWindow.ReapplyFilter();
        }

        void UpdateBlockScroll(int bi)
        {
            if (bi < 0 || bi >= Scrolls.Count || Scrolls[bi] == null) return;
            float maxH = 0f;
            for (int i = 0; i < _cols.Count; i++)
                if (_cols[i].Block == bi) maxH = Mathf.Max(maxH, _cols[i].Rt.sizeDelta.y);
            Scrolls[bi].SetContentHeight(maxH + 8f);
        }

        // ---------- 行变化：转发给外面，同时处理两套自瞄的互斥 ----------
        void OnRow(RowDef r)
        {
            if (_outer != null) _outer(r);
            if (r == null) return;

            // 开暴力就把演练的开关拨到关。是关值，不是把卡灰掉 ——
            // 两套参数同时在跑的时候只有一套能真正拿镜头，与其留个看不懂的灰卡，
            // 不如直接把对面那个开关按下去，状态一眼可见。
            if (r.Lock == "aim" && r.On)
            {
                var l = GsVars.Get("lAim");
                if (l != null && l.On)
                {
                    l.On = false;
                    RebuildByCardId("legit");
                }
            }
        }

        /// 只重建含指定 id 卡的那一列。整页重建的话滚动位置会跳回顶部，
        /// 用户刚翻到下面把开关点一下、页面弹回最上面，很难受。
        void RebuildByCardId(string cardId)
        {
            for (int i = 0; i < _cols.Count; i++)
            {
                var cd = _cols[i];
                bool hit = false;
                for (int k = 0; k < cd.Cards.Count; k++)
                    if (cd.Cards[k].Id == cardId) { hit = true; break; }
                if (!hit) continue;
                FillColumn(cd);
                UpdateBlockScroll(cd.Block);
            }
        }

        // ---------- 构建 ----------
        public static GsPageView Build(RectTransform parent, PageDef page, float w, float h,
                                       Action<RowDef> onChanged, Action<RowDef> onGear, Action<RowDef> onAxis,
                                       Action<int> onSubChanged)
        {
            var root = GsUI.Place(parent, "page_" + page.Id, 0f, 0f, w, h);
            var view = root.gameObject.AddComponent<GsPageView>();
            view.Id = page.Id;
            view._outer = onChanged;
            view._gear = onGear;
            view._axis = onAxis;

            bool compact = false;   // 原 world 页已并入杂项·事件；杂项沿用常规卡片高度
            float headH = 0f;

            // ---------- 子页签 ----------
            if (page.Subtabs.Count > 0)
            {
                headH = GsTheme.SubTabH + 9f;   // 28 + 8 下内边距 + 1 线
                var bar = GsUI.Place(root, "subtabs", 2f, 0f, w - 4f, GsTheme.SubTabH);

                float x = 0f;
                for (int i = 0; i < page.Subtabs.Count; i++)
                {
                    var st = page.Subtabs[i];
                    string label = GsI18n.T(st.Key, st.Text);
                    float tw = Measure(label, GsTheme.FsSubTab);
                    float tw2 = Mathf.Ceil(tw + 28f);

                    var tab = GsUI.Place(bar, "st_" + st.Id, x, 0f, tw2, GsTheme.SubTabH);
                    var bg = GsUI.Img(tab, "bg", new Color(0, 0, 0, 0));
                    var brt = bg.rectTransform;
                    brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
                    brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
                    bg.sprite = GsSprites.RoundRect(6); bg.type = Image.Type.Sliced;
                    bg.raycastTarget = true;

                    var tx = GsUI.TxtIn(tab, "t", label, GsTheme.FsSubTab, GsTheme.TextDisabled,
                                        TextAlignmentOptions.Center);

                    // 底部 accent 下划线
                    var ul = GsUI.Place(tab, "ul", 14f, GsTheme.SubTabH + 6f, tw2 - 28f, 2f);
                    var ulImg = ul.gameObject.AddComponent<Image>();
                    ulImg.color = GsTheme.Accent;
                    ulImg.raycastTarget = false;
                    ulImg.sprite = GsSprites.White;

                    int idx = i;
                    var ptr = bg.gameObject.AddComponent<GsPointer>();
                    ptr.ClickE = _ =>
                    {
                        if (view._active == idx) return;
                        view.Select(idx, true);
                        onSubChanged?.Invoke(idx);
                    };
                    ptr.Enter = () => { if (view._active != idx) tx.color = GsTheme.TextSoft; };
                    ptr.Exit = () => { if (view._active != idx) tx.color = GsTheme.TextDisabled; };

                    view._tabBg.Add(bg);
                    view._tabTx.Add(tx);
                    view._tabUl.Add(ul);
                    x += tw2 + 2f;
                }

                var line = GsUI.Img(root, "subline", GsTheme.Divider);
                var lrt = line.rectTransform;
                lrt.anchorMin = new Vector2(0f, 1f);
                lrt.anchorMax = new Vector2(1f, 1f);
                lrt.pivot = new Vector2(0.5f, 1f);
                lrt.offsetMin = new Vector2(2f, -(headH - 1f));
                lrt.offsetMax = new Vector2(-2f, -(headH - 2f));
            }

            // ---------- 内容区 ----------
            float contentH = h - headH;

            for (int bi = 0; bi < page.Blocks.Count; bi++)
            {
                var blk = page.Blocks[bi];

                // 列宽按这一块实际的列数算。原来写死两列，三列的块第三列会被摆到可视区外
                int nc = (blk.Cols != null && blk.Cols.Count > 0) ? blk.Cols.Count : 1;
                float colW = Mathf.Floor((w - GsTheme.ColGap * (nc - 1)) / nc);
                var colCards = AutoBalance(blk, colW, compact);

                var sc = GsScroll.Create(root, 0f, headH, w, contentH, 4f);
                view.Scrolls.Add(sc);
                view._panels.Add(sc.gameObject);
                view._panelHome.Add(((RectTransform)sc.gameObject.transform).anchoredPosition);

                var croot = sc.Content;

                for (int ci = 0; ci < blk.Cols.Count; ci++)
                {
                    var colRt = GsUI.Place(croot, "col" + ci, ci * (colW + GsTheme.ColGap), 0f, colW, 10f);
                    var cd = new ColData
                    {
                        Rt = colRt,
                        Cards = colCards[ci],
                        BlockLocked = blk.Locked,
                        Compact = compact,
                        W = colW,
                        Block = bi,
                    };
                    view._cols.Add(cd);
                    view.FillColumn(cd);
                }

                view.UpdateBlockScroll(bi);
            }

            {
                int first = 0;
                for (int i = 0; i < page.Subtabs.Count; i++)
                    if (page.Subtabs[i].Active) { first = i; break; }
                // 没有子页签也必须走一次：一个页里有多个 block 时每个 block 一个滚动区，
                // 不 Select 的话它们全部 active，几层内容会叠在同一块地方
                view.Select(first, false);
            }

            // ---------- 入场 ----------
            var cg = root.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            var startPos = new Vector2(0f, -10f);
            root.anchoredPosition = startPos;
            root.localScale = new Vector3(0.994f, 0.994f, 1f);
            GsTween.Run("pagein_" + page.Id, 0f, 1f, GsTheme.TPageIn, t =>
            {
                if (cg == null) return;
                cg.alpha = t;
                root.anchoredPosition = Vector2.Lerp(startPos, Vector2.zero, t);
                float s = Mathf.Lerp(0.994f, 1f, t);
                root.localScale = new Vector3(s, s, 1f);
            }, () =>
            {
                if (cg != null) cg.alpha = 1f;
                if (root != null) root.localScale = Vector3.one;
            });

            return view;
        }

        /// 自动排版：按卡片真实高度把最高的那列末尾几张挪到最短列，消除一列到底、一列大片留白的别扭观感。
        /// 空列不参与（准星子页右列是留给预览舞台的），原本就均衡的块保持原样不动。
        static List<List<CardDef>> AutoBalance(BlockDef blk, float colW, bool compact)
        {
            int nc = blk.Cols.Count;
            var res = new List<List<CardDef>>(nc);
            for (int i = 0; i < nc; i++) res.Add(new List<CardDef>(blk.Cols[i]));
            if (nc < 2) return res;
            for (int i = 0; i < nc; i++) if (res[i].Count == 0) return res;

            var h = new float[nc];
            for (int i = 0; i < nc; i++)
            {
                float sum = 0f;
                for (int k = 0; k < res[i].Count; k++)
                {
                    float ch = GsCardFactory.EstimateHeight(res[i][k], colW, compact, blk.Locked || res[i][k].Locked);
                    sum += ch + (k > 0 ? GsTheme.CardGap : 0f);
                }
                h[i] = sum;
            }
            for (int step = 0; step < 8; step++)
            {
                int hi = 0, lo = 0;
                for (int i = 1; i < nc; i++) { if (h[i] > h[hi]) hi = i; if (h[i] < h[lo]) lo = i; }
                float spread = h[hi] - h[lo];
                if (spread < 40f || res[hi].Count <= 1) break;
                var last = res[hi][res[hi].Count - 1];
                float lh = GsCardFactory.EstimateHeight(last, colW, compact, blk.Locked || last.Locked) + GsTheme.CardGap;
                float newHi = h[hi] - lh;
                float newLo = h[lo] + GsCardFactory.EstimateHeight(last, colW, compact, blk.Locked || last.Locked);
                float newSpread = Mathf.Abs(newHi - newLo);
                if (newSpread >= spread - 1f) break;      // 挪了更歪就不挪
                res[hi].RemoveAt(res[hi].Count - 1);
                res[lo].Add(last);
                h[hi] = newHi; h[lo] = newLo;
            }
            return res;
        }

        static float Measure(string s, float fs)
        {
            float w = 0f;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                w += (c > 0x2E80) ? fs : fs * 0.55f;
            }
            return w;
        }
    }
}
