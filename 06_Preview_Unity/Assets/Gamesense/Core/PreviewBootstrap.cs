using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using Gamesense.Preview;

namespace Gamesense.Preview
{
    /// <summary>
    /// 预览台入口：Play 时自动建 ScreenSpaceOverlay Canvas 并按 HTML 定稿搭出菜单。
    /// 交互：开关补间、滑条拖拽、tab 互斥切页、齿轮开关设置面板、combo 下拉、按钮 hover/Toast。
    /// </summary>
    public static class PreviewBootstrap
    {
        private static readonly List<TabEntry> _tabs = new List<TabEntry>();
        private static GameObject _mainGrid, _cfgPage, _settingsPanel;

        private class TabEntry
        {
            public Image bg; public TMP_Text ico; public TMP_Text txt; public bool isConfigs;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            // 启动先恢复独立持久化的语言（与当前 cfg 无关，切 cfg / 重启都保留）。
            GsSettings.LoadPersistent();
            var go = new GameObject("GamesensePreview");
            Object.DontDestroyOnLoad(go);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<GsAnimRunner>();

            // uGUI 点击事件必须由 EventSystem + InputModule 驱动；空场景需自建。
            if (EventSystem.current == null)
            {
                var es = new GameObject("GamesenseEventSystem");
                Object.DontDestroyOnLoad(es);
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            GsToast.Init(canvas.transform);
            BuildWindow(canvas.transform);
        }

        private static Transform _root;

        private static void BuildWindow(Transform root)
        {
            _root = root;
            var win = UiFactory.CreateRectChild(root, "Window");
            var r = win.GetComponent<RectTransform>();
            r.anchorMin = new Vector2(0.5f, 0.5f);
            r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(PreviewTheme.WindowW, PreviewTheme.WindowH);
            UiFactory.CreateRounded(win, PreviewTheme.Bg, false, 16);

            var maskLayer = UiFactory.CreateRectChild(win.transform, "MaskLayer");
            UiFactory.Stretch(maskLayer);
            UiFactory.CreateRounded(maskLayer, Color.white, false, 16);
            var mask = maskLayer.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            BuildMain(maskLayer.transform);
            BuildSidebar(maskLayer.transform);
        }

        /// <summary>切换语言后整窗重建：销毁旧 Window 重新构建，使所有文案按新语言刷新。</summary>
        public static void Rebuild()
        {
            if (_root == null) return;
            var old = _root.Find("Window");
            if (old != null) Object.Destroy(old.gameObject);
            BuildWindow(_root);
        }

        private static void BuildSidebar(Transform win)
        {
            _tabs.Clear(); // 重建时清掉已销毁的旧页签引用
            var side = UiFactory.CreateRectChild(win, "Sidebar");
            var sr = side.GetComponent<RectTransform>();
            sr.anchorMin = new Vector2(0, 0);
            sr.anchorMax = new Vector2(0, 1);
            sr.pivot = new Vector2(0, 1);
            sr.sizeDelta = new Vector2(PreviewTheme.SidebarW, 0);
            sr.offsetMin = new Vector2(0, 0);
            sr.offsetMax = new Vector2(PreviewTheme.SidebarW, 0);
            UiFactory.CreateImage(side, PreviewTheme.Side, false);
            UiFactory.AddVLayout(side, 12, 12, 18, 12, 2, TextAnchor.UpperLeft);

            var brand = UiFactory.CreateRectChild(side.transform, "Brand");
            UiFactory.AddVLayout(brand, 4, 4, 2, 0, 3, TextAnchor.UpperLeft);
            UiFactory.AddLayoutElement(brand, height: 44);
            var name = UiFactory.CreateTextChild(brand.transform, "Name", "Gamesense", 17, TextAnchor.MiddleLeft);
            name.fontStyle = FontStyles.Bold;
            name.color = PreviewTheme.Text;
            var sub = UiFactory.CreateTextChild(brand.transform, "Sub", "best cheat", 10, TextAnchor.MiddleLeft);
            sub.color = PreviewTheme.TextDisabled;

            AddGroupTitle(side.transform, "GAME");
            AddTab(side.transform, "+", "Combat", true, false);
            AddTab(side.transform, "#", "Map", false, false);
            AddTab(side.transform, "≡", "Trader", false, false);

            AddGroupTitle(side.transform, "VISUALS");
            AddTab(side.transform, "●", "Players", false, false);
            AddTab(side.transform, "○", "Loot", false, false, sub: true);
            AddTab(side.transform, "·", "World", false, false, sub: true);
            AddTab(side.transform, "+", "Crosshair", false, false);

            AddGroupTitle(side.transform, "MISC");
            AddTab(side.transform, "•", "Misc", false, false);

            AddGroupTitle(side.transform, "CONFIG");
            AddTab(side.transform, "=", "Configs", false, true);

            var spacer = UiFactory.CreateRectChild(side.transform, "Spacer");
            UiFactory.AddLayoutElement(spacer, flexH: 1);

            var user = UiFactory.CreateRectChild(side.transform, "UserCard");
            UiFactory.AddHLayout(user, 8, 8, 10, 10, 10, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(user, height: 44);
            var avatar = UiFactory.CreateRectChild(user.transform, "Avatar");
            UiFactory.AddLayoutElement(avatar, 30, 30);
            UiFactory.CreateRounded(avatar, PreviewTheme.Hex("262B38"), false, 15);
            var avt = UiFactory.CreateTextChild(avatar.transform, "AvatarText", "●", 14, TextAnchor.MiddleCenter);
            avt.color = PreviewTheme.TextDisabled;
            var ucol = UiFactory.CreateRectChild(user.transform, "TextCol");
            UiFactory.AddVLayout(ucol, 0, 0, 0, 0, 2, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(ucol, flexW: 1);
            var un = UiFactory.CreateTextChild(ucol.transform, "UName", "best user", 13, TextAnchor.MiddleLeft);
            un.color = PreviewTheme.Text;
            var chev = UiFactory.CreateTextChild(user.transform, "Chev", "›", 12, TextAnchor.MiddleCenter);
            chev.color = PreviewTheme.TextDisabled;
        }

        private static void AddGroupTitle(Transform parent, string text)
        {
            var title = UiFactory.CreateRectChild(parent, "Title_" + text);
            UiFactory.AddHLayout(title, 10, 0, 0, 0, 0, TextAnchor.LowerLeft);
            UiFactory.AddLayoutElement(title, height: 30);
            var t = UiFactory.CreateTextChild(title.transform, "Label", GsI18n.T(text), 11, TextAnchor.LowerLeft);
            t.fontStyle = FontStyles.Bold;
            t.color = PreviewTheme.TextDisabled;
        }

        private static void AddTab(Transform parent, string icon, string label, bool active, bool isConfigs, bool sub = false)
        {
            var tab = UiFactory.CreateRectChild(parent, "Tab_" + label);
            UiFactory.AddHLayout(tab, sub ? 22 : 10, 10, 0, 0, 10, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(tab, height: PreviewTheme.TabH);
            var bg = UiFactory.CreateImage(tab, active ? PreviewTheme.TabActive : Color.clear, true);

            var ico = UiFactory.CreateRectChild(tab.transform, "Icon");
            UiFactory.AddLayoutElement(ico, 16, 16);
            var it = UiFactory.CreateTextChild(ico.transform, "IconText", icon, 13, TextAnchor.MiddleCenter);

            var txt = UiFactory.CreateTextChild(tab.transform, "Label", GsI18n.T(label), 14, TextAnchor.MiddleLeft);

            var entry = new TabEntry { bg = bg, ico = it, txt = txt, isConfigs = isConfigs };
            _tabs.Add(entry);

            var tabBtn = tab.AddComponent<Button>();
            tabBtn.targetGraphic = bg;
            tabBtn.transition = Selectable.Transition.None;
            tabBtn.onClick.AddListener(() => SelectTab(entry));
            GsHover.Attach(bg, active ? PreviewTheme.TabActive : Color.clear, PreviewTheme.Hover);
            ApplyTab(entry, active);
        }

        private static void ApplyTab(TabEntry e, bool on)
        {
            e.bg.color = on ? PreviewTheme.TabActive : Color.clear;
            e.ico.color = on ? PreviewTheme.Accent : PreviewTheme.TextDisabled;
            e.txt.color = on ? PreviewTheme.Text : PreviewTheme.TextDisabled;
        }

        private static void SelectTab(TabEntry e)
        {
            foreach (var t in _tabs) ApplyTab(t, t == e);
            if (e.isConfigs) { ShowCfg(); } else { ShowMain(); }
            GsToast.Show("切换到：" + e.txt.text);
        }

        private static void ShowMain()
        {
            if (_mainGrid != null) _mainGrid.SetActive(true);
            if (_cfgPage != null) _cfgPage.SetActive(false);
        }

        private static void ShowCfg()
        {
            if (_mainGrid != null) _mainGrid.SetActive(false);
            if (_cfgPage != null) _cfgPage.SetActive(true);
        }

        // ---------------- 主区域 ----------------
        private static void BuildMain(Transform win)
        {
            var main = UiFactory.CreateRectChild(win, "Main");
            var mr = main.GetComponent<RectTransform>();
            mr.anchorMin = new Vector2(0, 0);
            mr.anchorMax = new Vector2(1, 1);
            mr.pivot = new Vector2(0, 0.5f);
            mr.offsetMin = new Vector2(PreviewTheme.SidebarW, 0);
            mr.offsetMax = Vector2.zero;
            UiFactory.AddVLayout(main, 14, 14, 0, 14, 0, TextAnchor.UpperLeft);

            BuildTopbar(main.transform);
            _mainGrid = MainContent.BuildGrid(main.transform);
            _cfgPage = ConfigPanel.Build(main.transform);
            _settingsPanel = SettingsPanel.Build(win);
            _settingsPanel.SetActive(false);
            ShowMain();
        }

        private static void BuildTopbar(Transform main)
        {
            var bar = UiFactory.CreateRectChild(main, "Topbar");
            UiFactory.AddLayoutElement(bar, height: PreviewTheme.TopbarH);
            UiFactory.AddHLayout(bar, 0, 0, 0, 0, 10, TextAnchor.MiddleLeft);

            // preset：保存图标 + 下拉占位
            var preset = UiFactory.CreateRectChild(bar.transform, "Preset");
            UiFactory.AddHLayout(preset, 0, 0, 0, 0, 0, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(preset, 175, 30);
            var presetBg = UiFactory.CreateRounded(preset, PreviewTheme.Field, true, 6);
            var save = UiFactory.CreateTextChild(preset.transform, "Save", "S", 13, TextAnchor.MiddleCenter);
            UiFactory.AddLayoutElement(save.gameObject, 35, 30);
            save.color = PreviewTheme.Text;
            var drop = UiFactory.CreateRectChild(preset.transform, "Drop");
            UiFactory.AddHLayout(drop, 12, 0, 0, 0, 8, TextAnchor.MiddleLeft);
            UiFactory.AddLayoutElement(drop, flexW: 1);
            var plabel = UiFactory.CreateTextChild(drop.transform, "PresetLabel", "This", 13, TextAnchor.MiddleLeft);
            plabel.color = PreviewTheme.Text;
            var pchev = UiFactory.CreateTextChild(drop.transform, "Chev", "v", 11, TextAnchor.MiddleRight);
            pchev.color = PreviewTheme.TextDisabled;
            var presetBtn = preset.AddComponent<Button>();
            presetBtn.targetGraphic = presetBg;
            presetBtn.transition = Selectable.Transition.None;
            presetBtn.onClick.AddListener(() => GsCombo.Open(preset.GetComponent<RectTransform>(),
                new[] { "Default", "Legit", "Rage", "Stealth" }, false, 0, null, plabel,
                i => GsToast.Show("预设：" + new[] { "Default", "Legit", "Rage", "Stealth" }[i]), null));
            GsHover.Attach(presetBg, PreviewTheme.Field, PreviewTheme.AccentHover);

            var demo = UiFactory.CreateRectChild(bar.transform, "DemoBtn");
            UiFactory.AddLayoutElement(demo, 110, 30);
            var demoBg = UiFactory.CreateRounded(demo, PreviewTheme.Field, true, 6);
            var dt = UiFactory.CreateTextChild(demo.transform, "DemoText", "Demo Button", 12, TextAnchor.MiddleCenter);
            dt.color = PreviewTheme.TextDisabled;
            var demoBtn = demo.AddComponent<Button>();
            demoBtn.targetGraphic = demoBg;
            demoBtn.transition = Selectable.Transition.None;
            demoBtn.onClick.AddListener(() => GsToast.Show("Demo Button 触发（预览占位）"));
            GsHover.Attach(demoBg, PreviewTheme.Field, PreviewTheme.AccentHover);

            var spacer = UiFactory.CreateRectChild(bar.transform, "Spacer");
            UiFactory.AddLayoutElement(spacer, flexW: 1);

            var search = UiFactory.CreateTextChild(bar.transform, "Search", "Q", 15, TextAnchor.MiddleCenter);
            UiFactory.AddLayoutElement(search.gameObject, 22, 30);
            search.color = PreviewTheme.TextDisabled;

            var gear = UiFactory.CreateRectChild(bar.transform, "SettingsBtn");
            UiFactory.AddLayoutElement(gear, 28, 28);
            var gearBg = UiFactory.CreateRounded(gear, Color.clear, true);
            var gt = UiFactory.CreateTextChild(gear.transform, "Gear", "*", 15, TextAnchor.MiddleCenter);
            gt.color = PreviewTheme.TextDisabled;
            var gearBtn = gear.AddComponent<Button>();
            gearBtn.targetGraphic = gearBg;
            gearBtn.transition = Selectable.Transition.None;
            gearBtn.onClick.AddListener(() =>
            {
                bool open = _settingsPanel != null && !_settingsPanel.activeSelf;
                if (_settingsPanel != null)
                {
                    _settingsPanel.SetActive(open);
                    if (open)
                    {
                        var cg = _settingsPanel.GetComponent<CanvasGroup>();
                        GsAnim.PanelIn(cg, _settingsPanel.GetComponent<RectTransform>());
                    }
                }
                GsToast.Show(open ? "打开设置" : "关闭设置");
            });
            GsHover.Attach(gearBg, Color.clear, PreviewTheme.Hover);
        }
    }
}
