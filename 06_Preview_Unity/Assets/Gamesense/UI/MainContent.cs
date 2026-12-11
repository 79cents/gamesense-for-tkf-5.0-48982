using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>主网格：双列四卡片 + 开关/滑条/下拉/多选行（静态外观，交互后补）。</summary>
    public static class MainContent
    {
        public static GameObject BuildGrid(Transform parent)
        {
            var grid = UiFactory.CreateRectChild(parent, "Grid");
            UiFactory.AddLayoutElement(grid, flexW: 1, flexH: 1);
            UiFactory.AddHLayout(grid, 0, 0, 0, 0, 14, TextAnchor.UpperLeft);

            var colL = UiFactory.CreateRectChild(grid.transform, "ColL");
            UiFactory.AddVLayout(colL, 0, 0, 0, 0, PreviewTheme.CardGap, TextAnchor.UpperLeft);
            UiFactory.AddLayoutElement(colL, flexW: 1);

            var colR = UiFactory.CreateRectChild(grid.transform, "ColR");
            UiFactory.AddVLayout(colR, 0, 0, 0, 0, PreviewTheme.CardGap, TextAnchor.UpperLeft);
            UiFactory.AddLayoutElement(colR, flexW: 1);

            // 左列
            BuildPlayers(colL.transform);
            BuildLoot(colL.transform);
            // 右列
            BuildCombat(colR.transform);
            BuildMap(colR.transform);
            return grid;
        }

        // ---- 卡片骨架 ----
        private static GameObject BuildCard(Transform parent, string title)
        {
            var card = UiFactory.CreateRectChild(parent, "Card_" + title);
            UiFactory.AddLayoutElement(card, flexW: 1);
            UiFactory.AddVLayout(card, 14, 14, 12, 10, 0, TextAnchor.UpperLeft);
            UiFactory.CreateRounded(card, PreviewTheme.CardBg, false, 9);
            var head = UiFactory.CreateTextChild(card.transform, "Head", GsI18n.T(title), 11, TextAnchor.LowerLeft);
            head.fontStyle = FontStyles.Bold;
            head.color = PreviewTheme.TextDisabled;
            UiFactory.AddLayoutElement(head.gameObject, height: 28);
            var body = UiFactory.CreateRectChild(card.transform, "Body");
            UiFactory.AddVLayout(body, 0, 0, 2, 10, 0, TextAnchor.UpperLeft);
            UiFactory.AddLayoutElement(body, flexW: 1);
            return card;
        }

        private static Transform CardBody(GameObject card) => card.transform.Find("Body");

        private static void BuildPlayers(Transform p)
        {
            var card = BuildCard(p, "PLAYERS");
            var b = CardBody(card);
            AddToggleRow(b, "Player ESP", true);
            AddToggleRow(b, "Character Outline", true);
            AddToggleRow(b, "Bone Skeleton", false);
            AddToggleRow(b, "Health Bar", true);
            AddToggleRow(b, "Distance Label", true);
            AddToggleRow(b, "Name / Role Tag", false);
            AddComboRow(b, "Outline Color", "Blue", false,
                new[] { "Red", "Blue", "Green", "Purple", "Orange" }, 1);
            AddSliderRow(b, "Render Distance", 0.40f, "200m", 20, 500, "m");
        }

        private static void BuildLoot(Transform p)
        {
            var card = BuildCard(p, "LOOT");
            var b = CardBody(card);
            AddToggleRow(b, "Loot ESP", true);
            AddToggleRow(b, "Item Value Tint", true);
            AddToggleRow(b, "Hidden Stash Marker", false);
            AddToggleRow(b, "Backpack Marker", false);
            AddToggleRow(b, "Corpse Marker", false);
            AddComboRow(b, "Loot Filter", "Keys, Valuables", true,
                new[] { "Keys", "Valuables", "Medical", "Ammo", "Gear" }, 0,
                new[] { true, true, false, false, false });
            AddSliderRow(b, "Min Item Value", 0.10f, "5k", 0, 50000, "k");
        }

        private static void BuildCombat(Transform p)
        {
            var card = BuildCard(p, "COMBAT");
            var b = CardBody(card);
            AddToggleRow(b, "No Recoil", true);
            AddToggleRow(b, "No Spread", false);
            AddToggleRow(b, "Auto Fire Mode", false);
            AddToggleRow(b, "Continuous Heal", true);
            AddToggleRow(b, "Medical Enhance", false);
            AddToggleRow(b, "Quick Reload", false);
            AddToggleRow(b, "Malfunction Auto Fix", false);
            AddToggleRow(b, "Interact Distance", true);
        }

        private static void BuildMap(Transform p)
        {
            var card = BuildCard(p, "MAP");
            var b = CardBody(card);
            AddToggleRow(b, "Extract Markers", true);
            AddToggleRow(b, "BTR Marker", false);
            AddToggleRow(b, "Airdrop Marker", false);
            AddToggleRow(b, "Quest Marker", true);
            AddToggleRow(b, "Transit Marker", false);
            AddToggleRow(b, "Secret / Heli Crash", false);
            AddSubmenuRow(b, "Loot Sense");
            AddSubmenuRow(b, "Sound Indicators");
        }

        // ---- 行控件 ----
        private static void AddToggleRow(Transform body, string label, bool on)
        {
            var row = UiFactory.CreateRectChild(body, "Row_" + label);
            UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: 38);
            var txt = UiFactory.CreateTextChild(row.transform, "Label", GsI18n.T(label), 13, TextAnchor.MiddleLeft);
            txt.color = PreviewTheme.Text;
            UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);

            var sw = UiFactory.CreateRectChild(row.transform, "Switch");
            var swr = sw.GetComponent<RectTransform>();
            swr.sizeDelta = new Vector2(28, 14);
            UiFactory.AddLayoutElement(sw, 28, 14);
            bool state = on;
            var trackImg = UiFactory.CreateRounded(sw, state ? PreviewTheme.Accent : PreviewTheme.SwitchOff, true, 7);
            var knob = UiFactory.CreateRectChild(sw.transform, "Knob");
            var kr = knob.GetComponent<RectTransform>();
            kr.anchorMin = new Vector2(0, 0.5f);
            kr.anchorMax = new Vector2(0, 0.5f);
            kr.pivot = new Vector2(0, 0.5f);
            kr.sizeDelta = new Vector2(11, 11);
            kr.anchoredPosition = new Vector2(state ? 15 : 2, 0);
            var knobImg = UiFactory.CreateRounded(knob, state ? Color.white : PreviewTheme.KnobOff, false, 11);

            var swBtn = sw.AddComponent<Button>();
            swBtn.targetGraphic = trackImg;
            swBtn.transition = Selectable.Transition.None;
            swBtn.onClick.AddListener(() =>
            {
                state = !state;
                Debug.Log($"[GS] toggle '{label}' -> {state}");
                GsSettings.RequestAutoSave(); // 开关属于值变更 → 静默保存 cfg
                float fromX = kr.anchoredPosition.x;
                Color tFrom = trackImg.color, kFrom = knobImg.color;
                float toX = state ? 15 : 2;
                Color tTo = state ? PreviewTheme.Accent : PreviewTheme.SwitchOff;
                Color kTo = state ? Color.white : PreviewTheme.KnobOff;
                GsAnim.Switch(kr, trackImg, knobImg, fromX, toX, tFrom, tTo, kFrom, kTo);
            });
        }

        private static void AddSliderRow(Transform body, string label, float frac, string value, float min, float max, string unit)
        {
            var row = UiFactory.CreateRectChild(body, "Row_" + label);
            UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: 38, flexW: 1);
            var txt = UiFactory.CreateTextChild(row.transform, "Label", GsI18n.T(label), 13, TextAnchor.MiddleLeft);
            txt.color = PreviewTheme.Text;
            UiFactory.AddLayoutElement(txt.gameObject, 130, 24);

            // 中间滑条区：弹性占宽、高24；轨道/填充/圆点都直接相对该区锚定
            var area = UiFactory.CreateRectChild(row.transform, "SliderArea");
            UiFactory.AddLayoutElement(area, flexW: 1, height: 24);
            var ar = area.GetComponent<RectTransform>();

            // 背景轨道：纯色普通 Image（Sliced 圆角 sprite 在 4px 细条上垂直拉伸区为 0 会不绘制）
            var track = UiFactory.CreateRectChild(area.transform, "Track");
            var tr = track.GetComponent<RectTransform>();
            tr.anchorMin = new Vector2(0, 0.5f);
            tr.anchorMax = new Vector2(1, 0.5f);
            tr.pivot = new Vector2(0.5f, 0.5f);
            tr.sizeDelta = new Vector2(0, 4);
            var trackImg = UiFactory.CreateImage(track, PreviewTheme.Border, false);
            trackImg.sprite = UiFactory.GetRounded(2);
            trackImg.type = Image.Type.Simple;

            // 蓝色填充：相对滑条区按 frac 拉伸
            var fill = UiFactory.CreateRectChild(area.transform, "Fill");
            var fr = fill.GetComponent<RectTransform>();
            fr.anchorMin = new Vector2(0, 0.5f);
            fr.anchorMax = new Vector2(frac, 0.5f);
            fr.pivot = new Vector2(0, 0.5f);
            fr.sizeDelta = new Vector2(0, 4);
            var fillImg = UiFactory.CreateImage(fill, PreviewTheme.Accent, false);
            fillImg.sprite = UiFactory.GetRounded(2);
            fillImg.type = Image.Type.Simple;

            var dot = UiFactory.CreateRectChild(area.transform, "Dot");
            var dr = dot.GetComponent<RectTransform>();
            dr.anchorMin = new Vector2(frac, 0.5f);
            dr.anchorMax = new Vector2(frac, 0.5f);
            dr.pivot = new Vector2(0.5f, 0.5f);
            dr.sizeDelta = new Vector2(11, 11);
            UiFactory.CreateRounded(dot, Color.white, false, 11);

            var box = UiFactory.CreateRectChild(row.transform, "Val");
            UiFactory.AddLayoutElement(box, 44, 23);
            UiFactory.CreateRounded(box, PreviewTheme.Field, false, 6);
            var vt = UiFactory.CreateTextChild(box.transform, "ValText", value, 11, TextAnchor.MiddleCenter);
            vt.color = PreviewTheme.Text;

            // 命中层：铺满滑条区，接收点击/拖拽驱动 GsSlider
            var hit = UiFactory.CreateRectChild(area.transform, "Hit");
            UiFactory.Stretch(hit);
            UiFactory.CreateImage(hit, new Color(0, 0, 0, 0), true);
            var slider = hit.AddComponent<GsSlider>();
            slider.Init(ar, dr, fillImg, frac);
            slider.OnChanged = f =>
            {
                float v = min + (max - min) * f;
                vt.text = max >= 1000f ? (v / 1000f).ToString("0") + "k" : v.ToString("0") + unit;
                GsSettings.RequestAutoSave(); // 滑条拖动属于值变更 → 静默保存 cfg
            };
        }

        // 多选组合预览（"Keys, Valuables"）按逗号拆分逐项翻译后拼回。
        private static string ComboPreview(string preview)
        {
            var parts = preview.Split(',');
            for (int i = 0; i < parts.Length; i++) parts[i] = GsI18n.T(parts[i].Trim());
            return string.Join(", ", parts);
        }

        private static void AddComboRow(Transform body, string label, string preview, bool multi,
            string[] options, int sel = 0, bool[] checkedInit = null)
        {
            var row = UiFactory.CreateRectChild(body, "Row_" + label);
            UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: 38, flexW: 1);
            var txt = UiFactory.CreateTextChild(row.transform, "Label", GsI18n.T(label), 13, TextAnchor.MiddleLeft);
            txt.color = PreviewTheme.Text;
            UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);

            var combo = UiFactory.CreateRectChild(row.transform, "Combo");
            UiFactory.AddHLayout(combo, 7, 7, 0, 0, 8, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(combo, 150, 24);
            var comboBg = UiFactory.CreateRounded(combo, PreviewTheme.Field, true, 6);
            var pv = UiFactory.CreateTextChild(combo.transform, "Preview", ComboPreview(preview), 13, TextAnchor.MiddleLeft);
            pv.color = PreviewTheme.TextSoft;
            UiFactory.AddLayoutElement(pv.gameObject, flexW: 1);
            var chev = UiFactory.CreateTextChild(combo.transform, "Chev", "v", 11, TextAnchor.MiddleRight);
            chev.color = PreviewTheme.TextDisabled;
            var comboBtn = combo.AddComponent<Button>();
            comboBtn.targetGraphic = comboBg;
            comboBtn.transition = Selectable.Transition.None;
            comboBtn.onClick.AddListener(() => GsCombo.Open(combo.GetComponent<RectTransform>(), options, multi, sel, checkedInit, pv,
                i => GsToast.Show(label + "：" + options[i]),
                arr => GsToast.Show(label + "：" + pv.text)));
            GsHover.Attach(comboBg, PreviewTheme.Field, PreviewTheme.AccentHover);
        }

        private static void AddSubmenuRow(Transform body, string label)
        {
            var row = UiFactory.CreateRectChild(body, "Row_" + label);
            UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: 38);
            var rowBg = UiFactory.CreateImage(row, Color.clear, true);
            var txt = UiFactory.CreateTextChild(row.transform, "Label", GsI18n.T(label), 13, TextAnchor.MiddleLeft);
            txt.color = PreviewTheme.TextSoft;
            UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);
            var chev = UiFactory.CreateTextChild(row.transform, "Chev", "›", 12, TextAnchor.MiddleRight);
            chev.color = PreviewTheme.TextDisabled;
            var rowBtn = row.AddComponent<Button>();
            rowBtn.targetGraphic = rowBg;
            rowBtn.transition = Selectable.Transition.None;
            rowBtn.onClick.AddListener(() => GsToast.Show(label + "（子菜单占位）"));
            GsHover.Attach(rowBg, Color.clear, PreviewTheme.Hover);
        }
    }
}
