using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>齿轮呼出的 Settings 浮层：Language / Menu Scale / Safe Mode / Synchronization。预览占位交互。</summary>
    public static class SettingsPanel
    {
        public static GameObject Build(Transform parent)
        {
            var panel = UiFactory.CreateRectChild(parent, "SettingsPanel");
            var pr = panel.GetComponent<RectTransform>();
            pr.anchorMin = new Vector2(1, 1);
            pr.anchorMax = new Vector2(1, 1);
            pr.pivot = new Vector2(1, 1);
            pr.anchoredPosition = new Vector2(-6, -34);
            pr.sizeDelta = new Vector2(250, 200);
            UiFactory.AddVLayout(panel, 8, 8, 8, 8, 4, TextAnchor.UpperLeft);
            // 实心底板挂面板自身（不参与布局），盖住下方主界面
            UiFactory.CreateRounded(panel, PreviewTheme.Field, false, 10);
            var cg = panel.AddComponent<CanvasGroup>();
            panel.transform.SetAsLastSibling();

            var title = UiFactory.CreateTextChild(panel.transform, "Title", GsI18n.T("Settings"), 13, TextAnchor.UpperLeft);
            title.fontStyle = FontStyles.Bold;
            title.color = PreviewTheme.Text;
            UiFactory.AddLayoutElement(title.gameObject, height: 30);

            int langIdx = GsSettings.Language == "中文" ? 1 : 0;
            Row(panel.transform, "A", "Language", new[] { "English", "中文" }, langIdx,
                i => { GsSettings.SetLanguage(i == 0 ? "English" : "中文"); PreviewBootstrap.Rebuild(); });
            int speedIdx = AnimSpeedToIndex(GsSettings.AnimSpeed);
            Row(panel.transform, "S", "Anim Speed", new[] { "0.5x", "1x", "1.5x", "2x" }, speedIdx,
                i => GsSettings.AnimSpeed = new[] { 0.5f, 1f, 1.5f, 2f }[i]);
            Row(panel.transform, "M", "Menu Scale", new[] { "100%", "110%", "125%" }, 0, null);
            AutoSaveRow(panel.transform, "R", "Auto Save", GsSettings.AutoSave);
            return panel;
        }

        private static int AnimSpeedToIndex(float v)
        {
            float[] all = { 0.5f, 1f, 1.5f, 2f };
            int best = 1; float diff = float.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                float d = Mathf.Abs(all[i] - v);
                if (d < diff) { diff = d; best = i; }
            }
            return best;
        }

        private static void Row(Transform panel, string ico, string label, string[] options, int idx, System.Action<int> onPick)
        {
            var row = UiFactory.CreateRectChild(panel, "Set_" + label);
            UiFactory.AddHLayout(row, 8, 8, 6, 6, 10, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: 36);
            var rowBg = UiFactory.CreateImage(row, Color.clear, true);
            var ic = UiFactory.CreateTextChild(row.transform, "Ico", ico, 13, TextAnchor.MiddleCenter);
            UiFactory.AddLayoutElement(ic.gameObject, 18, 20);
            ic.color = PreviewTheme.TextDisabled;
            var lb = UiFactory.CreateTextChild(row.transform, "Label", GsI18n.T(label), 13, TextAnchor.MiddleLeft);
            lb.color = PreviewTheme.Text;
            UiFactory.AddLayoutElement(lb.gameObject, flexW: 1);
            var v = UiFactory.CreateTextChild(row.transform, "Val", options[idx], 12, TextAnchor.MiddleRight);
            v.color = PreviewTheme.TextSoft;

            var btn = row.AddComponent<Button>();
            btn.targetGraphic = rowBg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() =>
            {
                idx = (idx + 1) % options.Length;
                v.text = options[idx];
                onPick?.Invoke(idx);
                GsToast.Show(label + "：" + options[idx]);
            });
            GsHover.Attach(rowBg, Color.clear, PreviewTheme.Hover);
        }

        private static void AutoSaveRow(Transform panel, string ico, string label, bool on)
        {
            var row = UiFactory.CreateRectChild(panel, "Set_" + label);
            UiFactory.AddHLayout(row, 8, 8, 6, 6, 10, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: 36);
            var rowBg = UiFactory.CreateImage(row, Color.clear, true);
            var ic = UiFactory.CreateTextChild(row.transform, "Ico", ico, 13, TextAnchor.MiddleCenter);
            UiFactory.AddLayoutElement(ic.gameObject, 18, 20);
            ic.color = PreviewTheme.TextDisabled;
            var lb = UiFactory.CreateTextChild(row.transform, "Label", GsI18n.T(label), 13, TextAnchor.MiddleLeft);
            lb.color = PreviewTheme.Text;
            UiFactory.AddLayoutElement(lb.gameObject, flexW: 1);

            bool state = on;
            var sw = UiFactory.CreateRectChild(row.transform, "Switch");
            UiFactory.AddLayoutElement(sw, 28, 14);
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
                GsSettings.AutoSave = state;
                float fromX = kr.anchoredPosition.x;
                Color tFrom = trackImg.color, kFrom = knobImg.color;
                float toX = state ? 15 : 2;
                Color tTo = state ? PreviewTheme.Accent : PreviewTheme.SwitchOff;
                Color kTo = state ? Color.white : PreviewTheme.KnobOff;
                GsAnim.Switch(kr, trackImg, knobImg, fromX, toX, tFrom, tTo, kFrom, kTo);
                GsToast.Show("自动保存：" + (state ? "开" : "关"));
            });
            GsHover.Attach(rowBg, Color.clear, PreviewTheme.Hover);
        }
    }
}
