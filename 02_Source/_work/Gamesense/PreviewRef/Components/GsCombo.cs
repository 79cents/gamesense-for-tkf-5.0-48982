using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 通用下拉弹出层（参照 HTML .popup/.opt）：单选点选即关闭，多选切换不关闭、preview 拼接已选项。
    /// 点击浮层外区域由全屏遮罩关闭；同一时间只允许一个浮层。
    /// </summary>
    public static class GsCombo
    {
        private static readonly List<GameObject> _popups = new List<GameObject>();
        private static GameObject _mask;

        public static void Open(RectTransform anchor, string[] options, bool multi,
            int singleSel, bool[] checkedInit, TMP_Text preview,
            System.Action<int> onSingle, System.Action<bool[]> onMulti, string[] display = null)
        {
            CloseAll();
            // display 为各选项译文；为空则按 i18n 自动翻译 options。回调仍用原始 index。
            string[] disp = display;
            if (disp == null)
            {
                disp = new string[options.Length];
                for (int i = 0; i < options.Length; i++) disp[i] = GsI18n.T(options[i]);
            }
            var canvas = anchor.GetComponentInParent<Canvas>();
            var canvasRt = canvas.GetComponent<RectTransform>();

            // 全屏透明遮罩：点浮层外即关闭
            _mask = UiFactory.CreateRectChild(canvasRt, "ComboMask");
            UiFactory.Stretch(_mask);
            UiFactory.CreateImage(_mask, new Color(0, 0, 0, 0), true);
            var maskBtn = _mask.AddComponent<Button>();
            maskBtn.transition = Selectable.Transition.None;
            maskBtn.onClick.AddListener(CloseAll);

            // 浮层：锚定 combo 左下角下方
            var pop = UiFactory.CreateRectChild(canvasRt, "ComboPopup");
            _popups.Add(pop);
            var pr = pop.GetComponent<RectTransform>();
            Vector3[] corn = new Vector3[4];
            anchor.GetWorldCorners(corn);
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, corn[0]);
            // 归一化到全屏（左下 0,0），不用画布中心坐标系，避免弹出层飞出窗口
            float nx = Mathf.Clamp01(screen.x / Screen.width);
            float ny = Mathf.Clamp01(screen.y / Screen.height);
            pr.anchorMin = pr.anchorMax = new Vector2(nx, ny);
            pr.pivot = new Vector2(0, 1);
            pr.anchoredPosition = new Vector2(0, -6);
            const float rowH = 28;
            pr.sizeDelta = new Vector2(150, rowH * options.Length + 12);
            UiFactory.CreateRounded(pop, PreviewTheme.Group, false, 8);
            var popCg = pop.AddComponent<CanvasGroup>();

            var list = UiFactory.CreateRectChild(pop.transform, "List");
            UiFactory.Stretch(list);
            UiFactory.AddVLayout(list, 4, 4, 6, 6, 2, TextAnchor.UpperLeft);

            bool[] checkedState = checkedInit != null ? (bool[])checkedInit.Clone() : new bool[options.Length];
            int sel = singleSel;

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                var row = UiFactory.CreateRectChild(list.transform, "Opt_" + options[i]);
                UiFactory.AddHLayout(row, 10, 8, 0, 0, 6, TextAnchor.MiddleLeft);
                UiFactory.AddLayoutElement(row, height: rowH);
                var rowBg = UiFactory.CreateImage(row, Color.clear, true);
                var label = UiFactory.CreateTextChild(row.transform, "OptText", disp[i], 13, TextAnchor.MiddleLeft);
                UiFactory.AddLayoutElement(label.gameObject, flexW: 1);
                var check = UiFactory.CreateTextChild(row.transform, "Check", "v", 12, TextAnchor.MiddleRight);
                check.color = PreviewTheme.Accent;

                System.Action refresh = () =>
                {
                    bool on = multi ? checkedState[idx] : (sel == idx);
                    label.color = on ? PreviewTheme.Accent : PreviewTheme.TextSoft;
                    check.gameObject.SetActive(on);
                };
                refresh();

                var rowBtn = row.AddComponent<Button>();
                rowBtn.targetGraphic = rowBg;
                rowBtn.transition = Selectable.Transition.None;
                rowBtn.onClick.AddListener(() =>
                {
                    if (multi)
                    {
                        checkedState[idx] = !checkedState[idx];
                        var selNames = new List<string>();
                        for (int k = 0; k < options.Length; k++)
                            if (checkedState[k]) selNames.Add(disp[k]);
                        preview.text = selNames.Count > 0 ? string.Join(", ", selNames) : "Select";
                        onMulti?.Invoke(checkedState);
                        refresh();
                    }
                    else
                    {
                        sel = idx;
                        preview.text = disp[idx];
                        onSingle?.Invoke(idx);
                        CloseAll();
                    }
                });
                GsHover.Attach(rowBg, Color.clear, PreviewTheme.Hover);
            }
            GsAnim.PanelIn(popCg, pr);
        }

        public static void CloseAll()
        {
            foreach (var p in _popups) if (p != null) Object.Destroy(p);
            _popups.Clear();
            if (_mask != null) { Object.Destroy(_mask); _mask = null; }
        }
    }
}
