// GsCardFactory.cs — 一张卡：.card-head 绝对定位在左上 + .card-body 圆角深底
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsCardFactory
    {
        /// 返回卡片总高
        public static float Build(RectTransform parent, CardDef card, float top, float w, bool compact,
                                  bool locked, Action<RowDef> onChanged, Action<RowDef> onGear, Action<RowDef> onAxis)
        {
            float padH = GsTheme.CardPadH;
            float padT = GsTheme.CardPadTop;
            float padB = GsTheme.CardPadBottom;

            // 先算 body 高度
            float bodyH = padT + padB;
            float stageH = 0f;
            if (card.Stage == "crosshair") stageH = GsXhStage.Total;
            bodyH += stageH;
            int n = card.Rows.Count;
            for (int i = 0; i < n; i++)
            {
                var rr = card.Rows[i];
                if (rr.Hidden) continue;
                if (rr.Kind == RowKind.Note)
                {
                    // CSS: .card .lock-note{display:none}，只有 .card.locked 才露出来。
                    // 开发期灰度锁不算「真锁」，别让每张卡都冒出一条无关说明
                    if (locked && !GsDev.TodoMode) bodyH += GsUI.NoteH(GsI18n.T(rr.Key, rr.Text), w - padH * 2f);
                }
                else
                {
                    bodyH += compact ? GsTheme.WrH : GsTheme.RowH;
                }
            }

            // 卡片底部说明不再显示：各行已有悬停提示，重复说明占空间
            float headH = GsTheme.CardHeadH;
            float totalH = headH + bodyH;

            var rt = GsUI.Place(parent, "card_" + (string.IsNullOrEmpty(card.Title) ? "x" : card.Title), 0f, top, w, totalH);

            // ---------- 标题 ----------
            var headHolder = GsUI.Place(rt, "head", padH, 0f, w - padH * 2f, headH);
            string title = GsI18n.T(card.Title, card.TitleText);
            var icon = GsUI.TxtIn(headHolder, "ico", "◈", 10f,
                                  locked ? GsTheme.Accent : GsTheme.TextHalf, TextAlignmentOptions.Left,
                                  0f, 0f, 0f, 0f);
            var irt = icon.rectTransform;
            irt.anchorMin = new Vector2(0f, 0f); irt.anchorMax = new Vector2(0f, 1f);
            irt.offsetMin = new Vector2(0f, 0f); irt.offsetMax = new Vector2(10f, 0f);

            var head = GsUI.TxtIn(headHolder, "title", title, GsTheme.FsCardHead,
                                  locked ? GsTheme.Accent : GsTheme.TextHalf, TextAlignmentOptions.Left,
                                  14f, 0f, 0f, 0f);

            // ---------- 主体 ----------
            var bodyHolder = GsUI.Place(rt, "body", 0f, headH, w, bodyH);

            var bd = GsUI.Img(bodyHolder, "bd", GsTheme.Border);
            var bdRt = bd.rectTransform;
            bdRt.anchorMin = Vector2.zero; bdRt.anchorMax = Vector2.one;
            bdRt.offsetMin = Vector2.zero; bdRt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(bodyHolder, "bg", GsTheme.Group);
            var bgRt = bg.rectTransform;
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = new Vector2(1f, 1f); bgRt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;

            var inner = GsUI.Place(bodyHolder, "inner", padH, padT, w - padH * 2f, bodyH - padT - padB);

            float y = 0f;
            float innerW = w - padH * 2f;
            bool firstRow = true;      // 非锁卡的第一行 Note 会被跳过，分隔线要跟着跳过，否则顶上多一条

            // 预览台要跟着同行控件的改动重画，所以在 onChanged 外面包一层
            MonoBehaviour stage = null;
            Action<RowDef> chg = onChanged;
            if (stageH > 0f)
                chg = r2 =>
                {
                    if (onChanged != null) onChanged(r2);
                    if (stage is GsXhStage xs) xs.Refresh();
                };

            for (int i = 0; i < n; i++)
            {
                if (stageH > 0f && stage == null && i == card.StageAfter)
                {
                    stage = GsXhStage.Create(inner, card, y, innerW);
                    y += stageH;
                }

                var rr = card.Rows[i];
                if (rr.Hidden) continue;
                bool isNote = rr.Kind == RowKind.Note;
                // 非锁卡不建提示条；开发期灰度锁也不建，否则每张卡都冒出一条无关说明
                if (isNote && (!locked || GsDev.TodoMode)) continue;
                int before = inner.childCount;
                // 卡被锁住时，schema 里标了 ready 的行仍然放行：
                // 一张「还没做完」的卡里如果有个功能已经接上，那一行照样要点得动
                bool rowLocked = locked && !rr.Ready;
                float hh = GsRowFactory.Build(inner, rr, y, innerW, compact, firstRow,
                                              chg, onGear, onAxis, bindable: !rowLocked);
                firstRow = false;
                if (rowLocked && !isNote)
                {
                    // 锁卡：CSS 是 opacity .35 + grayscale(.6) + pointer-events:none
                    for (int k = before; k < inner.childCount; k++)
                    {
                        var rowGo = inner.GetChild(k).gameObject;
                        Dim(rowGo, 0.35f, 0.6f);
                        NoInput(rowGo);
                    }
                }
                y += hh;
            }

            // 预览台挂在所有行之后的情况
            if (stageH > 0f && stage == null)
            {
                stage = GsXhStage.Create(inner, card, y, innerW);
                y += stageH;
            }

            // 卡片说明已取消，仅在行上悬停提示

            // 顶栏搜索也认卡片标题：搜「跳蚤」能直接留下跳蚤卡片里的行
            if (inner != null)
            {
                string cardSearch = GsI18n.SearchText(card.Title, card.TitleText);
                for (int k = 0; k < inner.childCount; k++)
                {
                    var rf = inner.GetChild(k).GetComponent<GsRowFilter>();
                    if (rf != null) rf.Text += "\n" + cardSearch;
                }
            }

            return totalH;
        }


        /// 只按同一套规则算高度、不建节点，给自动排版分列用
        public static float EstimateHeight(CardDef card, float w, bool compact, bool locked)
        {
            float padH = GsTheme.CardPadH;
            float bodyH = GsTheme.CardPadTop + GsTheme.CardPadBottom;
            bodyH += card.Stage == "crosshair" ? GsXhStage.Total : 0f;
            for (int i = 0; i < card.Rows.Count; i++)
            {
                var rr = card.Rows[i];
                if (rr.Hidden) continue;
                if (rr.Kind == RowKind.Note)
                {
                    if (locked && !GsDev.TodoMode) bodyH += GsUI.NoteH(GsI18n.T(rr.Key, rr.Text), w - padH * 2f);
                }
                else bodyH += compact ? GsTheme.WrH : GsTheme.RowH;
            }
            return GsTheme.CardHeadH + bodyH;
        }

        /// 锁卡里禁止一切交互（CSS pointer-events:none）
        public static void NoInput(GameObject go)
        {
            if (go == null) return;
            var bs = go.GetComponentsInChildren<Behaviour>(true);
            for (int i = 0; i < bs.Length; i++)
            {
                var b = bs[i];
                if (b is GsPointer || b is Selectable || b is ScrollRect) b.enabled = false;
            }
        }

        public static void Dim(GameObject go, float k, float gray = 0f)
        {
            if (go == null) return;
            var gs = go.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < gs.Length; i++)
            {
                var c = gs[i].color;
                if (gray > 0f)
                {
                    float l = c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;
                    c.r = Mathf.Lerp(c.r, l, gray);
                    c.g = Mathf.Lerp(c.g, l, gray);
                    c.b = Mathf.Lerp(c.b, l, gray);
                }
                c.a *= k;
                gs[i].color = c;
            }
        }
    }
}
