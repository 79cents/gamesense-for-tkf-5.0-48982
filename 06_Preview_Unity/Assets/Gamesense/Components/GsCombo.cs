using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 通用下拉/多选弹层（对应 HTML .popup / .opt）：
    /// 宽 = 锚点宽（不小于 150），项高 28，选中项文字 accent + 右侧勾；
    /// 多选点选不关闭、预览按已选项拼接（全空时显示 emptyText，例如「关」）。
    /// </summary>
    public static class GsCombo
    {
        private static readonly List<GameObject> _open = new List<GameObject>();
        private static GameObject _mask;

        public static void Close()
        {
            foreach (var p in _open) if (p != null) UnityEngine.Object.Destroy(p);
            _open.Clear();
            if (_mask != null) { UnityEngine.Object.Destroy(_mask); _mask = null; }
        }

        private static Transform Layer(RectTransform anchor)
        {
            var canvas = anchor.GetComponentInParent<Canvas>();
            return canvas.transform;
        }

        private static RectTransform BuildPopup(RectTransform anchor, int count, float rowH = 28f, float minW = 150f)
        {
            Close();
            var layer = Layer(anchor);

            var mask = UiFactory.Image(layer, "ComboMask", new Color(0, 0, 0, 0), true);
            UiFactory.Stretch(mask.gameObject);
            mask.gameObject.transform.SetAsLastSibling();
            UiFactory.Button(mask.gameObject, Close);
            _mask = mask.gameObject;

            var pop = UiFactory.Round(layer, "ComboPopup", PreviewTheme.Field, PreviewTheme.RPopup, true);
            var pr = (RectTransform)pop.transform;
            pr.pivot = new Vector2(0f, 1f);
            pr.anchorMin = pr.anchorMax = new Vector2(0f, 1f);
            float w = Mathf.Max(anchor.rect.width, minW);
            float h = count * rowH + 12f;
            pr.sizeDelta = new Vector2(w, h);

            // 定位：锚点左下（屏幕坐标）→ 是否超出底部
            Vector3[] c = new Vector3[4];
            anchor.GetWorldCorners(c);
            Vector2 bl = RectTransformUtility.WorldToScreenPoint(null, c[0]);
            Vector2 tl = RectTransformUtility.WorldToScreenPoint(null, c[1]);
            float x = bl.x;
            float y = bl.y - 6f;          // 屏幕坐标（左下原点）
            float sw = Screen.width, sh = Screen.height;
            if (y - h < 8f) y = tl.y + 6f + h;    // 下方放不下 → 翻到上方
            if (x + w > sw - 8f) x = sw - 8f - w;
            if (x < 8f) x = 8f;
            UiFactory.PlaceScreenTopLeft(pr, layer, x, y);   // pivot 在左上，按屏幕坐标放到锚点下方（或翻到上方）
            pr.SetAsLastSibling();
            _open.Add(pop.gameObject);
            GsAnim.PopIn(pop.gameObject);
            return pr;
        }

        /// <summary>单选：点选即关闭。</summary>
        public static void OpenSingle(RectTransform anchor, string[] options, int index, Action<int> onPick)
        {
            var pr = BuildPopup(anchor, options.Length);
            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                bool sel = i == index;
                var row = UiFactory.Panel(pr, "Opt" + i, 6f, 6f + i * 28f, pr.sizeDelta.x - 12f, 28f);
                var bg = UiFactory.Round(row, "Bg", sel ? PreviewTheme.AccentA(0.10f) : Color.clear, 4f, true);
                UiFactory.Stretch(bg.gameObject);
                var tx = UiFactory.Text(row, "T", GsI18n.T(options[i]), PreviewTheme.FsCombo,
                    sel ? PreviewTheme.Accent : PreviewTheme.TextSoft,
                    TextAlignmentOptions.Left, 8f, 0f, row.sizeDelta.x - 30f, 28f);
                var ck = UiFactory.Text(row, "Check", "✓", 11f, PreviewTheme.Accent,
                    TextAlignmentOptions.Right, row.sizeDelta.x - 24f, 0f, 16f, 28f);
                ck.gameObject.SetActive(sel);
                UiFactory.Button(row.gameObject, () =>
                {
                    onPick?.Invoke(idx);
                    Close();
                });
                GsHover.Attach(bg, sel ? PreviewTheme.AccentA(0.10f) : Color.clear, PreviewTheme.AccentA(0.14f),
                    tx, sel ? PreviewTheme.Accent : PreviewTheme.TextSoft, PreviewTheme.Text, PreviewTheme.DurFast);
            }
        }

        /// <summary>多选：点选切换不关闭，预览拼接已选项，空选显示 emptyText。</summary>
        public static void OpenMulti(RectTransform anchor, string[] options, bool[] state, string emptyText,
            TMP_Text preview, Action<bool[]> onChanged)
        {
            var pr = BuildPopup(anchor, options.Length);
            var rows = new List<Image>();
            var labels = new List<TMP_Text>();
            var checks = new List<TMP_Text>();

            Action refresh = () =>
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    bool on = state[i];
                    labels[i].color = on ? PreviewTheme.Accent : PreviewTheme.TextSoft;
                    checks[i].gameObject.SetActive(on);
                }
                var names = new List<string>();
                for (int i = 0; i < options.Length; i++) if (state[i]) names.Add(GsI18n.T(options[i]));
                preview.text = names.Count > 0 ? string.Join(", ", names) : GsI18n.T(emptyText);
                GsAnim.PulsePreview(preview);
            };

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var row = UiFactory.Panel(pr, "Opt" + i, 6f, 6f + i * 28f, pr.sizeDelta.x - 12f, 28f);
                var bg = UiFactory.Round(row, "Bg", Color.clear, 4f, true);
                UiFactory.Stretch(bg.gameObject);
                var tx = UiFactory.Text(row, "T", GsI18n.T(options[i]), PreviewTheme.FsCombo,
                    PreviewTheme.TextSoft, TextAlignmentOptions.Left, 8f, 0f, row.sizeDelta.x - 30f, 28f);
                var ck = UiFactory.Text(row, "Check", "✓", 11f, PreviewTheme.Accent,
                    TextAlignmentOptions.Right, row.sizeDelta.x - 24f, 0f, 16f, 28f);
                rows.Add(bg); labels.Add(tx); checks.Add(ck);
                UiFactory.Button(row.gameObject, () =>
                {
                    state[idx] = !state[idx];
                    refresh();
                    onChanged?.Invoke(state);
                    GsSettings.RequestAutoSave();
                });
                var hov = row.gameObject.AddComponent<GsHover>();
                hov.Target = bg; hov.Normal = Color.clear; hov.Hover = new Color(1, 1, 1, 0.06f);
            }
            refresh();
        }
    }
}
