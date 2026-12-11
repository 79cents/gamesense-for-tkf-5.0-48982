using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// Configs 页（NL 列表样式）：工具条(My Items/排序/Import/Export/Create) + 配置列表 + 说明。
    /// 静态外观；文件 IO 在 C# 插件侧接。
    /// </summary>
    public static class ConfigPanel
    {
        public static GameObject Build(Transform parent)
        {
            var page = UiFactory.CreateRectChild(parent, "ConfigPage");
            UiFactory.AddLayoutElement(page, flexH: 1);
            UiFactory.AddVLayout(page, 2, 2, 4, 4, 12, TextAnchor.UpperLeft);

            BuildToolbar(page.transform);
            BuildList(page.transform);
            var note = UiFactory.CreateTextChild(page.transform, "Note",
                GsI18n.T("_note"),
                12, TextAnchor.LowerLeft);
            note.color = PreviewTheme.TextDisabled;
            UiFactory.AddLayoutElement(note.gameObject, height: 24);
            return page;
        }

        private static void BuildToolbar(Transform page)
        {
            var bar = UiFactory.CreateRectChild(page, "CfgToolbar");
            UiFactory.AddHLayout(bar, 0, 0, 0, 0, 10, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(bar, height: 34);

            var label = UiFactory.CreateTextChild(bar.transform, "GroupLabel", GsI18n.T("My Items"), 12, TextAnchor.MiddleLeft);
            label.fontStyle = FontStyles.Bold;
            label.color = PreviewTheme.TextDisabled;

            var spacer = UiFactory.CreateRectChild(bar.transform, "Spacer");
            UiFactory.AddLayoutElement(spacer, flexW: 1);

            // 排序下拉
            var sort = UiFactory.CreateRectChild(bar.transform, "SortCombo");
            UiFactory.AddHLayout(sort, 8, 8, 0, 0, 8, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(sort, 150, 30);
            var sortBg = UiFactory.CreateRounded(sort, PreviewTheme.Field, true, 6);
            var sp = UiFactory.CreateTextChild(sort.transform, "Preview", GsI18n.T("Last Modified"), 13, TextAnchor.MiddleLeft);
            sp.color = PreviewTheme.TextSoft;
            UiFactory.AddLayoutElement(sp.gameObject, flexW: 1);
            var sc = UiFactory.CreateTextChild(sort.transform, "Chev", "v", 11, TextAnchor.MiddleRight);
            sc.color = PreviewTheme.TextDisabled;
            var sortBtn = sort.AddComponent<Button>();
            sortBtn.targetGraphic = sortBg;
            sortBtn.transition = Selectable.Transition.None;
            string[] sortOpts = { "Last Modified", "Name", "Author" };
            string[] sortOptsZh = { GsI18n.T("Last Modified"), GsI18n.T("Name"), GsI18n.T("Author") };
            sortBtn.onClick.AddListener(() => GsCombo.Open(sort.GetComponent<RectTransform>(),
                sortOptsZh, false, 0, null, sp,
                i => GsToast.Show("排序：" + sortOpts[i]), null));
            GsHover.Attach(sortBg, PreviewTheme.Field, PreviewTheme.AccentHover);

            ToolButton(bar.transform, "Import", false);
            ToolButton(bar.transform, "Export", false);
            ToolButton(bar.transform, "Create", true);
        }

        private static void ToolButton(Transform bar, string text, bool primary)
        {
            var b = UiFactory.CreateRectChild(bar, "Btn_" + text);
            UiFactory.AddLayoutElement(b, preferredTextWidth(text, 12.5f) + 28, 30);
            var bg = UiFactory.CreateRounded(b, primary ? PreviewTheme.Accent : PreviewTheme.Field, true, 6);
            var t = UiFactory.CreateTextChild(b.transform, "Txt", GsI18n.T(text), 12, TextAnchor.MiddleCenter);
            t.color = primary ? Color.white : PreviewTheme.TextSoft;
            var btn = b.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => GsToast.Show(text + "（预览占位）"));
            GsHover.Attach(bg, primary ? PreviewTheme.Accent : PreviewTheme.Field, PreviewTheme.AccentHover);
        }

        private static void BuildList(Transform page)
        {
            var list = UiFactory.CreateRectChild(page, "CfgList");
            UiFactory.AddVLayout(list, 0, 0, 0, 0, 6, TextAnchor.UpperLeft);
            UiFactory.AddLayoutElement(list, flexH: 1);

            var data = new (string name, string meta, bool hasSave)[]
            {
                ("Default", "Modified: 2026.12.10 18:00 · Author: you", true),
                ("My Config", "Modified: 03.10 22:54 · Author: you", false),
                ("Sniper Preset", "Modified: 01.10 16:30 · Author: you", false),
                ("Rage Preset", "Modified: 01.10 14:47 · Author: you", false),
            };
            var rows = new List<Image>();
            int current = 0;

            for (int i = 0; i < data.Length; i++)
            {
                int idx = i;
                bool isCur = i == 0;
                var bg = Item(list.transform, data[i].name, data[i].meta, data[i].hasSave, isCur, () =>
                {
                    current = idx;
                    for (int k = 0; k < rows.Count; k++)
                        rows[k].color = k == current
                            ? new Color(PreviewTheme.Accent.r, PreviewTheme.Accent.g, PreviewTheme.Accent.b, 0.08f)
                            : PreviewTheme.Field;
                    GsToast.Show("已加载：" + data[idx].name);
                });
                rows.Add(bg);
            }
        }

        private static Image Item(Transform list, string name, string meta, bool hasSave, bool current, System.Action onLoad)
        {
            var item = UiFactory.CreateRectChild(list, "Cfg_" + name);
            UiFactory.AddHLayout(item, 12, 12, 10, 10, 12, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(item, height: 52);
            var bg = UiFactory.CreateRounded(item, current ? new Color(PreviewTheme.Accent.r, PreviewTheme.Accent.g, PreviewTheme.Accent.b, 0.08f) : PreviewTheme.Field, true, 8);

            var info = UiFactory.CreateRectChild(item.transform, "Info");
            UiFactory.AddVLayout(info, 0, 0, 0, 0, 3, TextAnchor.UpperLeft);
            UiFactory.AddLayoutElement(info, flexW: 1);
            var nm = UiFactory.CreateTextChild(info.transform, "Name", name, 14, TextAnchor.UpperLeft);
            nm.fontStyle = FontStyles.Bold;
            nm.color = PreviewTheme.Text;
            var mt = UiFactory.CreateTextChild(info.transform, "Meta", meta, 11, TextAnchor.UpperLeft);
            mt.color = PreviewTheme.TextDisabled;

            var more = UiFactory.CreateTextChild(item.transform, "More", "···", 15, TextAnchor.MiddleCenter);
            more.color = PreviewTheme.TextDisabled;
            UiFactory.AddLayoutElement(more.gameObject, 24, 28);

            if (hasSave)
                RowAction(item.transform, "Save", false, null);
            else
                RowAction(item.transform, "Load", true, onLoad);
            return bg;
        }

        private static void RowAction(Transform item, string text, bool load, System.Action onClick)
        {
            var b = UiFactory.CreateRectChild(item, "Act_" + text);
            UiFactory.AddLayoutElement(b, preferredTextWidth(text, 12.5f) + 28, 28);
            var bg = UiFactory.CreateRounded(b, load ? PreviewTheme.Accent : Color.clear, true, 6);
            var t = UiFactory.CreateTextChild(b.transform, "Txt", GsI18n.T(text), 12, TextAnchor.MiddleCenter);
            t.color = load ? Color.white : PreviewTheme.TextSoft;
            var btn = b.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => { if (onClick != null) onClick(); else GsToast.Show(text + "（预览占位）"); });
            GsHover.Attach(bg, load ? PreviewTheme.Accent : Color.clear, PreviewTheme.AccentHover);
        }

        private static float preferredTextWidth(string s, float fontSize) => s.Length * fontSize * 0.62f;
    }
}
