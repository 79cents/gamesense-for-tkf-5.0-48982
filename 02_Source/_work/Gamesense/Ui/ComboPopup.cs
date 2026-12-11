using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.Ui;

/// <summary>
/// 通用下拉弹出层（复刻引擎预览版 GsCombo）：单选点选即关，多选切换不关；
/// 点浮层外由全屏遮罩关闭。选项与预览走 i18n，回调仍用原始 index。
/// 定位按屏幕归一化锚定触发项左下，避免飞出窗口。
/// </summary>
public static class ComboPopup
{
    private static readonly List<GameObject> _popups = new List<GameObject>();
    private static GameObject _mask;

    public static void Open(RectTransform anchor, string[] options, bool multi,
        int singleSel, bool[] checkedInit, TMP_Text preview,
        System.Action<int> onSingle, System.Action<bool[]> onMulti)
    {
        CloseAll();
        var canvas = anchor.GetComponentInParent<Canvas>();
        var canvasRt = canvas.GetComponent<RectTransform>();

        // 全屏透明遮罩：点浮层外即关闭
        _mask = UiFactory.CreateRectChild(canvasRt, "ComboMask");
        UiFactory.Stretch(_mask);
        UiFactory.CreateImage(_mask, new Color(0, 0, 0, 0), true);
        var maskBtn = _mask.AddComponent<Button>();
        maskBtn.transition = Selectable.Transition.None;
        maskBtn.onClick.AddListener(CloseAll);

        // 浮层：归一化锚定触发项左下角下方
        var pop = UiFactory.CreateRectChild(canvasRt, "ComboPopup");
        _popups.Add(pop);
        var pr = pop.GetComponent<RectTransform>();
        var corn = new Vector3[4];
        anchor.GetWorldCorners(corn);
        Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, corn[0]);
        float nx = Mathf.Clamp01(screen.x / Screen.width);
        float ny = Mathf.Clamp01(screen.y / Screen.height);
        pr.anchorMin = pr.anchorMax = new Vector2(nx, ny);
        pr.pivot = new Vector2(0, 1);
        pr.anchoredPosition = new Vector2(0, -6);
        const float rowH = 28;
        pr.sizeDelta = new Vector2(150, rowH * options.Length + 12);
        UiFactory.CreateRoundedImage(pop, new Color(0.10f, 0.11f, 0.15f, 0.98f), 8, false);

        var list = UiFactory.CreateRectChild(pop.transform, "List");
        UiFactory.Stretch(list);
        UiFactory.AddVLayout(list, 4, 4, 6, 6, 2, TextAnchor.UpperLeft);

        var checkedState = checkedInit != null ? (bool[])checkedInit.Clone() : new bool[options.Length];
        int sel = singleSel;

        for (int i = 0; i < options.Length; i++)
        {
            int idx = i;
            var row = UiFactory.CreateRectChild(list.transform, "Opt_" + options[i]);
            UiFactory.AddHLayout(row, 10, 8, 0, 0, 6, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(row, height: rowH);
            var rowBg = UiFactory.CreateImage(row, Color.clear, true);
            var label = UiFactory.CreateTextChild(row.transform, "OptText", I18n.T(options[idx]), 13);
            UiFactory.AddLayoutElement(label.gameObject, flexW: 1);
            var check = UiFactory.CreateTextChild(row.transform, "Check", "v", 12);
            check.color = new Color(0.32f, 0.49f, 0.99f);
            check.alignment = TMPro.TextAlignmentOptions.MidlineRight;

            System.Action refresh = () =>
            {
                bool on = multi ? checkedState[idx] : (sel == idx);
                label.color = on ? new Color(0.32f, 0.49f, 0.99f) : new Color(0.7f, 0.73f, 0.78f);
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
                    var names = new List<string>();
                    for (int k = 0; k < options.Length; k++)
                        if (checkedState[k]) names.Add(I18n.T(options[k]));
                    preview.text = names.Count > 0 ? string.Join(", ", names) : I18n.T("Select");
                    onMulti?.Invoke(checkedState);
                    refresh();
                }
                else
                {
                    sel = idx;
                    preview.text = I18n.T(options[idx]);
                    onSingle?.Invoke(idx);
                    CloseAll();
                }
            });
        }
    }

    public static void CloseAll()
    {
        foreach (var p in _popups) if (p != null) Object.Destroy(p);
        _popups.Clear();
        if (_mask != null) { Object.Destroy(_mask); _mask = null; }
    }
}
