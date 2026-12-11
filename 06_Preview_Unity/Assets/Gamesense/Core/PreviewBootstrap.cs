using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 预览台外壳：830×580 窗口（圆角 7）、190 侧栏、50 顶栏、九个分页、设置浮窗、ESP 预览侧窗。
    /// 几何与 05_UI_Preview/index.html 逐值一致（1:1，不做 2x 基准），字体用 Segoe UI + 等线 fallback。
    /// </summary>
    public static class PreviewBootstrap
    {
        private class TabEntry
        {
            public Image Bg;
            public TMP_Text Ico;
            public TMP_Text Txt;
            public string Page;
            public bool IsConfigs;
            public GsStateHover Hover;
        }

        private static Canvas _canvas;
        private static RectTransform _win;
        private static GameObject _saveBtn, _cfgTop;
        private static RectTransform _pagesHost;
        private static Dictionary<string, GameObject> _pages;
        private static GameObject _cfgPage;
        private static readonly List<TabEntry> _tabs = new List<TabEntry>();
        private static string _current = "players";

        public static RectTransform Window => _win;
        public static Canvas Canvas => _canvas;
        public static string CurrentPage => _current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            GsSettings.LoadPersistent();

            var go = new GameObject("GamesensePreview");
            Object.DontDestroyOnLoad(go);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 30000;
            _canvas.scaleFactor = 1f;          // 缩放交给 GsCanvasFit 直接写 Canvas.scaleFactor
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<GsAnimRunner>();
            go.AddComponent<GsCanvasFit>();

            if (EventSystem.current == null)
            {
                var es = new GameObject("GamesenseEventSystem");
                Object.DontDestroyOnLoad(es);
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            GsToast.Init(go.transform);

            // 背景对齐浏览器预览页（body 背景 #5A6E78）；窗口投影挂在窗口下面（见 Build），拖动时一起走
            var pageBg = UiFactory.Image(go.transform, "PageBg", PreviewTheme.Hex("5A6E78"), false);
            UiFactory.Stretch(pageBg.gameObject);

            Build();
        }

        public static void Rebuild()
        {
            // 重建前记住状态：Build() 会连设置窗一起销毁重置
            bool wasSettings = SettingsOverlay.IsOpen;
            bool hadPos = SettingsOverlay.HasUserPos;
            Vector2 keepPos = SettingsOverlay.UserPos;

            GsGearPanel.Close();
            GsCombo.Close();
            GsPalette.Close();
            if (_win != null) Object.Destroy(_win.gameObject);
            Build();
            if (wasSettings)
            {
                SettingsOverlay.Open();
                if (hadPos) SettingsOverlay.SetUserPos(keepPos);
            }
        }

        private static void Build()
        {
            _tabs.Clear();

            // ---- 窗口 ----
            var border = UiFactory.Round(_canvas.transform, "Window", new Color(1f, 1f, 1f, 0.04f),
                PreviewTheme.WindowRadius, false);
            _win = (RectTransform)border.transform;
            _win.anchorMin = _win.anchorMax = new Vector2(0.5f, 0.5f);
            _win.pivot = new Vector2(0.5f, 0.5f);
            _win.sizeDelta = new Vector2(PreviewTheme.WindowW, PreviewTheme.WindowH);
            _win.anchoredPosition = Vector2.zero;

            // 投影做成窗口子级：窗口被拖到哪，影子就跟到哪
            // （近似 CSS .window 的 box-shadow: 0 24px 60px rgba(0,0,0,.55)，五层由内到外堆浓度）
            for (int i = 5; i >= 1; i--)
            {
                var sh = UiFactory.Round(_win, "Shadow" + i, new Color(0f, 0f, 0f, 0.11f),
                    10f + i * 3f, false);
                var srt = (RectTransform)sh.transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 0.5f);
                srt.pivot = new Vector2(0.5f, 0.5f);
                srt.sizeDelta = new Vector2(PreviewTheme.WindowW + i * 11f, PreviewTheme.WindowH + i * 11f);
                srt.anchoredPosition = new Vector2(0f, -i * 7f);
            }

            var bg = UiFactory.Round(_win, "Bg", PreviewTheme.Bg, PreviewTheme.WindowRadius - 1f, false);
            UiFactory.SetRect((RectTransform)bg.transform, 1f, 1f, PreviewTheme.WindowW - 2f, PreviewTheme.WindowH - 2f);

            var clip = UiFactory.Panel(_win, "Clip", 1f, 1f, PreviewTheme.WindowW - 2f, PreviewTheme.WindowH - 2f);
            clip.gameObject.AddComponent<RectMask2D>();

            BuildSidebar(clip);
            BuildMain(clip);

            var cg = _win.gameObject.AddComponent<CanvasGroup>();
            SelectPage(_current, false);
            GsAnim.WindowIn(cg, _win);
        }

        /// <summary>用户拖动窗口后相对「基准位置」的偏移（基准位置 = 居中，带侧窗时左移半个侧窗）。</summary>
        public static Vector2 WindowOffset;

        public static float CanvasScale => _canvas != null ? _canvas.scaleFactor : 1f;

        /// <summary>把窗口锚点夹进画布可视范围（对应 HTML 的 clampGroup）。</summary>
        public static Vector2 ClampWindow(Vector2 pos)
        {
            if (_win == null || _canvas == null) return pos;
            var crt = _canvas.transform as RectTransform;
            if (crt == null) return pos;
            Vector2 half = crt.rect.size * 0.5f;
            Vector2 wh = _win.rect.size * 0.5f;
            float mx = Mathf.Max(0f, half.x - wh.x - 4f);
            float my = Mathf.Max(0f, half.y - wh.y - 4f);
            return new Vector2(Mathf.Clamp(pos.x, -mx, mx), Mathf.Clamp(pos.y, -my, my));
        }

        private static float BaseShiftX => _current == "players" ? -(EspPreview.PanelWidth + EspPreview.Gap) * 0.5f : 0f;

        /// <summary>拖动结束：把当前位置换算成偏移量记下来，切页面时不会跳回中心。</summary>
        public static void CommitDrag(Vector2 pos)
        {
            WindowOffset = new Vector2(pos.x - BaseShiftX, pos.y);
        }

        /// <summary>
        /// 侧窗出现时把主菜单整体左移半个（侧窗+间距），让「菜单+侧窗」这组整体居中——
        /// 与浏览器里看到的位置一致，窄视口也不会把侧窗挤出屏幕。用户拖过的位移会叠加在上面。
        /// </summary>
        public static void ShiftForEsp(bool withEsp)
        {
            if (_win == null) return;
            float dx = withEsp ? -(EspPreview.PanelWidth + EspPreview.Gap) * 0.5f : 0f;
            _win.anchoredPosition = ClampWindow(new Vector2(dx + WindowOffset.x, WindowOffset.y));
        }

        // ================= 侧栏 =================
        private static void BuildSidebar(RectTransform host)
        {
            var side = UiFactory.Panel(host, "Sidebar", 0f, 0f, PreviewTheme.SidebarW, PreviewTheme.WindowH - 2f);
            // 侧栏无独立底色，只有一条竖分割线（源码）
            UiFactory.Line(side, "Split", PreviewTheme.Divider, PreviewTheme.SidebarW - 1f, 0f, 1f)
                .rectTransform.sizeDelta = new Vector2(1f, side.sizeDelta.y);

            // brand
            var brand = UiFactory.Panel(side, "Brand", 10f, 14f, PreviewTheme.SidebarW - 20f, 56f);
            // 抓品牌区可以拖整窗（对应 HTML 把 pointerdown 绑在 .brand 上）
            var brandHit = UiFactory.Hit(brand, "DragHit", 0f, 0f, brand.sizeDelta.x, brand.sizeDelta.y, null, false);
            brandHit.gameObject.AddComponent<GsWindowDrag>();
            var name = UiFactory.Text(brand, "Name", "Gamesense", PreviewTheme.FsBrand, PreviewTheme.Text,
                TextAlignmentOptions.TopLeft, 6f, 4f, brand.sizeDelta.x, 24f);
            name.fontStyle = FontStyles.Bold;
            name.characterSpacing = 1.5f;
            var sub = UiFactory.Text(brand, "Sub", "best cheat", PreviewTheme.FsBrandSub, PreviewTheme.TextDisabled,
                TextAlignmentOptions.TopLeft, 6f, 30f, brand.sizeDelta.x, 14f);
            sub.characterSpacing = 2f;

            float y = 14f + 56f;
            y = AddGroup(side, "GAME", y);
            y = AddTab(side, "✛", "Combat", "combat", y);
            y = AddTab(side, "▣", "Map", "map", y);
            y = AddTab(side, "≡", "Trader", "trader", y);

            y = AddGroup(side, "VISUALS", y);
            y = AddTab(side, "●", "ESP", "players", y);
            y = AddTab(side, "◍", "Loot", "loot", y);
            y = AddTab(side, "✦", "World", "world", y);
            y = AddTab(side, "⊕", "Crosshair", "crosshair", y);

            y = AddGroup(side, "MISC", y);
            y = AddTab(side, "⚙", "Misc", "misc", y);

            y = AddGroup(side, "CONFIG", y);
            y = AddTab(side, "◈", "Configs", "configs", y, true);

            // userbar（贴底）
            var user = UiFactory.Panel(side, "Userbar", 0f, side.sizeDelta.y - 50f, PreviewTheme.SidebarW, 50f);
            UiFactory.Line(user, "Top", PreviewTheme.Border, 0f, 0f, PreviewTheme.SidebarW);
            var avatar = UiFactory.RoundExact(user, "Avatar", PreviewTheme.AvatarBg, 15f, 30f, 30f);
            UiFactory.SetRect((RectTransform)avatar.transform, 8f, 10f, 30f, 30f);
            UiFactory.Text(avatar.transform, "T", "◉", 13f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Center, 0f, 0f, 30f, 30f);
            UiFactory.Text(user, "Name", "best user", PreviewTheme.FsRow, PreviewTheme.Text,
                TextAlignmentOptions.Left, 48f, 0f, 100f, 50f);
            UiFactory.Text(user, "Chev", "›", 12f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Right, PreviewTheme.SidebarW - 24f, 0f, 16f, 50f);
        }

        private static float AddGroup(RectTransform side, string key, float y)
        {
            UiFactory.Text(side, "Group_" + key, GsI18n.T(key), PreviewTheme.FsGroupTitle,
                new Color(1f, 1f, 1f, 0.5f), TextAlignmentOptions.BottomLeft, 18f, y + 10f,
                PreviewTheme.SidebarW - 30f, 16f);
            return y + 30f;
        }

        private static float AddTab(RectTransform side, string icon, string label, string page, float y,
            bool isConfigs = false)
        {
            var tab = UiFactory.Panel(side, "Tab_" + label, 10f, y, PreviewTheme.TabW, PreviewTheme.TabH);
            var bg = UiFactory.Round(tab, "Bg", Color.clear, PreviewTheme.TabRadius, true);
            UiFactory.Stretch(bg.gameObject);

            // .tab .ico 恒为 accent（opacity .85，active 时 1）；.tab 文字恒为白
            var ico = UiFactory.Text(tab, "Ico", icon, PreviewTheme.FsTabIcon, PreviewTheme.Accent,
                TextAlignmentOptions.Center, 10f, 0f, 16f, PreviewTheme.TabH);
            var txt = UiFactory.Text(tab, "Label", GsI18n.T(label), PreviewTheme.FsTab, PreviewTheme.Text,
                TextAlignmentOptions.Left, 36f, 0f, PreviewTheme.TabW - 46f, PreviewTheme.TabH);

            var entry = new TabEntry { Bg = bg, Ico = ico, Txt = txt, Page = page, IsConfigs = isConfigs };
            _tabs.Add(entry);

            UiFactory.Button(tab.gameObject, () => SelectPage(page));
            // .tab{transition:background .28s} normal 透明 / hover 白 .02 / active --tab-active
            var hov = tab.gameObject.AddComponent<GsStateHover>();
            hov.Bg = bg;
            hov.BgNormal = Color.clear;
            hov.BgHover = PreviewTheme.Hover;
            hov.BgActive = PreviewTheme.TabActive;
            hov.Dur = PreviewTheme.DurTab;
            entry.Hover = hov;
            if (page == _current) hov.SetActive(true, false);
            return y + PreviewTheme.TabH;
        }

        private static void SelectPage(string page, bool animate = true)
        {
            bool pageChanged = _current != page;
            _current = page;
            bool isCfg = page == "configs";
            foreach (var t in _tabs)
            {
                bool on = t.Page == page;
                if (t.Hover != null) t.Hover.SetActive(on, animate);   // 背景 0.28s 过渡
                else t.Bg.color = on ? PreviewTheme.TabActive : Color.clear;
                // .tab.active .ico{opacity:1}，其它 .85
                t.Ico.color = new Color(PreviewTheme.Accent.r, PreviewTheme.Accent.g, PreviewTheme.Accent.b,
                    on ? 1f : 0.85f);
                t.Txt.color = PreviewTheme.Text;                     // 文字恒白
            }

            GameObject activeGo = null;
            if (_pages != null)
            {
                foreach (var kv in _pages)
                {
                    bool show = !isCfg && kv.Key == page;
                    kv.Value.SetActive(show);
                    if (show) activeGo = kv.Value;
                }
            }
            if (_cfgPage != null) _cfgPage.SetActive(isCfg);
            if (isCfg) activeGo = _cfgPage;
            SettingsOverlay.SetMenuVisible(isCfg);
            // 顶栏切换：#cfgTop 只在配置页出现，普通页显示 Save
            if (_saveBtn != null) _saveBtn.SetActive(!isCfg);
            if (_cfgTop != null) _cfgTop.SetActive(isCfg);

            // 页切换入场：@keyframes pageIn（0.30s 淡入 + 上移 10 + scale .994）
            if (animate && pageChanged && activeGo != null) GsAnim.PageIn(activeGo);

            // ESP 侧窗只在「透视绘制」页出现
            ShiftForEsp(page == "players");
            EspPreview.SetVisible(page == "players");
            GsGearPanel.Close();
            GsCombo.Close();
            GsPalette.Close();
        }

        // ================= 主区 =================
        private static void BuildMain(RectTransform host)
        {
            var main = UiFactory.Panel(host, "Main", PreviewTheme.SidebarW, 0f,
                PreviewTheme.WindowW - 2f - PreviewTheme.SidebarW, PreviewTheme.WindowH - 2f);

            // 顶栏（高 50 + 底部分割线 + 下方 10 间距）
            var top = UiFactory.Panel(main, "Topbar", PreviewTheme.MainPadX, 0f,
                main.sizeDelta.x - PreviewTheme.MainPadX * 2f, PreviewTheme.TopbarH);
            UiFactory.Line(top, "Sep", PreviewTheme.Divider, 0f, PreviewTheme.TopbarH - 1f, top.sizeDelta.x);
            // 顶栏空白处可拖整窗（HTML 里 .topbar 是拖动把手，按钮上不触发）
            var topHit = UiFactory.Hit(top, "DragHit", 0f, 0f, top.sizeDelta.x, PreviewTheme.TopbarH - 1f, null, false);
            topHit.gameObject.AddComponent<GsWindowDrag>();

            // Save 按钮（NLButton 100×30，radius 4，1px border；hover → 字色白 + field-hover）
            var saveInner = UiFactory.Bordered(top, "Save", PreviewTheme.Field, PreviewTheme.Border,
                PreviewTheme.RCombo, 1f, 0f, 10f, 100f, 30f);
            var save = saveInner.parent.GetComponent<Image>();
            UiFactory.Text(saveInner, "Ico", "▣", 12f, PreviewTheme.Accent,
                TextAlignmentOptions.Left, 10f, 0f, 16f, 28f);
            var saveT = UiFactory.Text(saveInner, "T", GsI18n.T("Save"), PreviewTheme.FsCombo,
                PreviewTheme.TextDisabled, TextAlignmentOptions.Left, 30f, 0f, 60f, 28f);
            UiFactory.Button(saveInner.gameObject, () => GsToast.Show(GsI18n.T("Save") + " ✓"));
            GsHover.Attach(save, PreviewTheme.Field, PreviewTheme.FieldHover, saveT,
                PreviewTheme.TextDisabled, PreviewTheme.Text, PreviewTheme.DurFast);
            _saveBtn = saveInner.parent.gameObject;

            // 配置页专属顶栏（HTML #cfgTop：保存 ghost / 最后修改 combo / 创建 primary），默认隐藏
            var cfgTop = UiFactory.Panel(top, "CfgTop", 0f, 10f, 380f, 30f);
            var gSave = UiFactory.Bordered(cfgTop, "CfgSave", new Color(0, 0, 0, 0), PreviewTheme.WhiteA(0.10f),
                4f, 1f, 0f, 0f, 100f, 30f);
            var gSaveT = UiFactory.Text(gSave, "T", GsI18n.T("Save"), 12.5f, PreviewTheme.TextSoft,
                TextAlignmentOptions.Center, 0f, 0f, 98f, 28f);
            UiFactory.Button(gSave.gameObject, () => GsToast.Show(GsI18n.T("Save") + " ✓"));
            GsHover.Attach(gSave.parent.GetComponent<Image>(), new Color(0, 0, 0, 0), PreviewTheme.WhiteA(0.03f),
                gSaveT, PreviewTheme.TextSoft, PreviewTheme.Text, PreviewTheme.DurFast);

            GsControls.Combo(cfgTop, 110f, 0f, 150f, new[] { "Last Modified" }, 0, null, 30f, 12.5f);

            var gCreate = UiFactory.Bordered(cfgTop, "CfgCreate", PreviewTheme.Accent, PreviewTheme.Accent,
                4f, 1f, 270f, 0f, 100f, 30f);
            UiFactory.Text(gCreate, "T", GsI18n.T("Create"), 12.5f, PreviewTheme.Text,
                TextAlignmentOptions.Center, 0f, 0f, 98f, 28f);
            UiFactory.Button(gCreate.gameObject, () => GsToast.Show(GsI18n.T("Create")));
            _cfgTop = cfgTop.gameObject;
            _cfgTop.SetActive(false);

            // 右侧：搜索 + 齿轮（.search-wrap：gap 6、搜索 15px、设置按钮 28×28 radius 6）
            float right = top.sizeDelta.x;
            var gear = UiFactory.Panel(top, "SettingsBtn", right - 28f, 11f, 28f, 28f);
            var gearBg = UiFactory.Round(gear, "Bg", PreviewTheme.WhiteA(0f), 6f, true);
            UiFactory.Stretch(gearBg.gameObject);
            var gearT = UiFactory.Text(gear, "Ico", "⚙", 15f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Center, 0f, 0f, 28f, 28f);
            UiFactory.Button(gear.gameObject, SettingsOverlay.Toggle);
            GsHover.Attach(gearBg, PreviewTheme.WhiteA(0f), PreviewTheme.Field, gearT,
                PreviewTheme.TextDisabled, PreviewTheme.Text, PreviewTheme.DurFast);

            UiFactory.Text(top, "Search", "⌕", 15f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Center, right - 56f, 0f, 26f, PreviewTheme.TopbarH);

            // 页面容器
            _pagesHost = UiFactory.Panel(main, "Pages", PreviewTheme.MainPadX, PreviewTheme.TopbarH + 10f,
                main.sizeDelta.x - PreviewTheme.MainPadX * 2f, MainContent.PageH);

            _pages = MainContent.Build(_pagesHost);
            _cfgPage = ConfigPage.Build(_pagesHost);
            _cfgPage.SetActive(false);

            SettingsOverlay.Build(_canvas.transform);
            EspPreview.Build(_canvas.transform);
        }
    }

    /// <summary>设置浮窗（关于面板）：贴在主菜单右侧 18px，随主菜单移动，含语言/缩放/动画速度/主题色。</summary>
    public static class SettingsOverlay
    {
        private static RectTransform _rt;
        private static GameObject _go;
        private static bool _open;
        private static bool _hasUserPos;
        private static Vector2 _userPos;

        public static bool IsOpen => _open && _go != null;

        /// <summary>设置窗的 rect（拖动、定位用）。</summary>
        public static RectTransform Rect => _rt;

        public static void Build(Transform canvas)
        {
            if (_go != null) Object.Destroy(_go);
            _rt = null;
            _go = null;
            _open = false;
            _hasUserPos = false;
        }

        /// <summary>用户拖动后固定到他放的位置（关掉再开重置为跟随主菜单）。</summary>
        public static void SetUserPos(Vector2 pos)
        {
            if (_rt == null) return;
            _hasUserPos = true;
            _userPos = pos;
            _rt.anchoredPosition = pos;
        }

        public static bool HasUserPos => _hasUserPos;
        public static Vector2 UserPos => _userPos;

        public static void Open()
        {
            if (_go == null) Create();
            _open = true;
            _go.SetActive(true);
            _go.transform.SetAsLastSibling();
            Place();
            var cg = _go.GetComponent<CanvasGroup>();
            if (cg == null) cg = _go.AddComponent<CanvasGroup>();
            GsAnim.PanelIn(cg, _rt);
            EspPreview.SetVisible(false);   // 设置窗占用侧窗位置
        }

        public static void Toggle()
        {
            // 首次使用时真正构建（语言切换会重建）
            if (_go == null) Create();
            _open = !_open;
            _go.SetActive(_open);
            if (_open)
            {
                Open();
            }
            else
            {
                EspPreview.SetVisible(PreviewBootstrap.CurrentPage == "players");
            }
        }

        public static void SetMenuVisible(bool visible)
        {
            if (!visible && _go != null) { _open = false; _go.SetActive(false); }
        }

        private static void Create()
        {
            var canvas = Object.FindAnyObjectByType<Canvas>();
            const float w = PreviewTheme.SetWinW;      // .settings-window width:334
            const float H = 456f;

            // .settings-window：background #090B12 + 1px rgba(255,255,255,.13) + radius 6
            var inner = UiFactory.Bordered(canvas.transform, "SettingsWindow", PreviewTheme.SetWinBg,
                PreviewTheme.SetWinBorder, 6f, 1f, 0f, 0f, w, H);
            _rt = (RectTransform)inner.parent;
            _rt.anchorMin = _rt.anchorMax = new Vector2(0f, 1f);
            _rt.pivot = new Vector2(0f, 1f);
            _rt.sizeDelta = new Vector2(w, H);
            _go = _rt.gameObject;
            float cw = w - 2f;                        // 边框内层宽 332

            // 标题条拖动区（透明；放在最底层，✕ 按钮仍然点得到）—— .sw-bar height:32
            var dragBar = UiFactory.Image(inner, "DragBar", new Color(0f, 0f, 0f, 0f), true);
            UiFactory.SetRect((RectTransform)dragBar.transform, 0f, 0f, cw, 31f);
            dragBar.gameObject.AddComponent<GsSettingsDrag>();
            dragBar.transform.SetAsFirstSibling();

            // 标题条：⚙ 12px accent → 标题 12.5px → 右侧 ✕ 20×20（hover 白 .05 底）
            UiFactory.Text(inner, "Ico", "⚙", 12f, PreviewTheme.Accent,
                TextAlignmentOptions.Left, 11f, 0f, 16f, 31f);
            UiFactory.Text(inner, "Title", GsI18n.T("About Gamesense"), 12.5f, PreviewTheme.Text,
                TextAlignmentOptions.Left, 31f, 0f, cw - 100f, 31f);
            var xBg = UiFactory.Round(inner, "Xbg", PreviewTheme.WhiteA(0f), 4f, true);
            UiFactory.SetRect((RectTransform)xBg.transform, cw - 27f, 5.5f, 20f, 20f);
            var close = UiFactory.Text(xBg.transform, "Close", "✕", 11f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Center, 0f, 0f, 20f, 20f);
            UiFactory.Button(xBg.gameObject, Toggle);
            GsHover.Attach(xBg, PreviewTheme.WhiteA(0f), PreviewTheme.WhiteA(0.05f), close,
                PreviewTheme.TextDisabled, PreviewTheme.Text, PreviewTheme.DurFast);
            UiFactory.Line(inner, "Sep", PreviewTheme.WhiteA(0.05f), 0f, 31f, cw);

            // .sw-body padding 12 14 14 —— Logo 23px / 800 / letter-spacing 4.5
            const float padX = 14f, bodyY = 44f;
            float bodyW = cw - padX * 2f;             // 304
            var logo = UiFactory.Text(inner, "Logo", "GAMESENSE", 23f, PreviewTheme.Text,
                TextAlignmentOptions.Center, padX, bodyY + 14f, bodyW, 28f);
            logo.fontStyle = FontStyles.Bold;
            logo.characterSpacing = 4.5f;

            // .sw-sep：1px 白 .06，margin 0 -14
            UiFactory.Line(inner, "Sep2", PreviewTheme.WhiteA(0.06f), 0f, bodyY + 57f, cw);

            // .sw-info：12.5px、行高 1.9 → 24
            float y = bodyY + 71f;                    // 115
            InfoRow(inner, padX + 2f, ref y, "Username", "best user");
            InfoRow(inner, padX + 2f, ref y, "Branch", GsI18n.T("Preview"));
            InfoRow(inner, padX + 2f, ref y, "Updated", "2026.12.11");
            InfoRow(inner, padX + 2f, ref y, "License expires", GsI18n.T("Never"));

            // .sw-copy：11.5px 居中，padding 11 0 3
            UiFactory.Text(inner, "Copy", GsI18n.T("Gamesense © 2026 · local preview only"), 11.5f,
                PreviewTheme.TextDisabled, TextAlignmentOptions.Center, padX, y + 11f, bodyW, 18f);

            // .sw-rows padding-top 9 → 5 行 × .set-row(38)
            float sy = y + 41f;                       // 252
            SwitchRow(inner, cw, sy, "Auto Save", GsSettings.AutoSave, v => GsSettings.AutoSave = v);
            sy += PreviewTheme.SetRowH;
            ChoiceRow(inner, cw, sy, "Language", new[] { "English", "中文" },
                GsI18n.IsZh ? 1 : 0, i =>
            {
                GsSettings.SetLanguage(i == 1 ? "中文" : "English");
                PreviewBootstrap.Rebuild();
            });
            sy += PreviewTheme.SetRowH;
            ChoiceRow(inner, cw, sy, "Menu Scale", new[] { "100%", "110%", "125%" }, ScaleIndex(), i =>
            {
                GsCanvasFit.UserScale = i == 0 ? 1f : (i == 1 ? 1.1f : 1.25f);
                GsToast.Show(Mathf.RoundToInt(GsCanvasFit.UserScale * 100f) + "%");
            });
            sy += PreviewTheme.SetRowH;

            // 动画速度：.sw-slider 112×3 + gap 10 + 值 26（纯文字右对齐），0.5–2.0 / 0.1 一档 / 一位小数
            UiFactory.Ellipsis(inner, "L_Anim", GsI18n.T("Anim Speed"), 13f, PreviewTheme.Text,
                TextAlignmentOptions.Left, 22f, sy, cw - 16f - 148f - 22f, PreviewTheme.SetRowH);
            float valX = cw - 8f - PreviewTheme.SetSwValW;
            float slX = valX - 10f - PreviewTheme.SetSwSliderW;
            GsControls.Slider(inner, slX, sy + 6f, PreviewTheme.SetSwSliderW, 0.5f, 2f, GsSettings.AnimSpeed, "",
                v => GsSettings.AnimSpeed = v, false, true, PreviewTheme.SetSwValW, 10f, 0.1f, 1, true);
            sy += PreviewTheme.SetRowH;

            // .sw-swatches：13px 实心点 + gap 9，选中带白环
            UiFactory.Ellipsis(inner, "L_Style", GsI18n.T("Style"), 13f, PreviewTheme.Text,
                TextAlignmentOptions.Left, 22f, sy, cw - 16f - 70f, PreviewTheme.SetRowH);
            float dotStart = cw - 8f - (PreviewTheme.SetDot * 3f + 9f * 2f);
            for (int i = 0; i < PreviewTheme.AccentPresets.Length; i++)
            {
                var c = PreviewTheme.AccentPresets[i];
                float dx = dotStart + i * (PreviewTheme.SetDot + 9f);
                bool on = Mathf.Abs(PreviewTheme.Accent.r - c.r) < 0.02f &&
                          Mathf.Abs(PreviewTheme.Accent.g - c.g) < 0.02f &&
                          Mathf.Abs(PreviewTheme.Accent.b - c.b) < 0.02f;
                if (on)
                {
                    var ring = UiFactory.RoundExact(inner, "SwRing" + i, PreviewTheme.WhiteA(0.8f),
                        (PreviewTheme.SetDot + 2f) * 0.5f, PreviewTheme.SetDot + 2f, PreviewTheme.SetDot + 2f);
                    UiFactory.SetRect((RectTransform)ring.transform, dx - 1f, sy + 11.5f,
                        PreviewTheme.SetDot + 2f, PreviewTheme.SetDot + 2f);
                }
                var dot = UiFactory.RoundExact(inner, "Sw" + i, c, PreviewTheme.SetDot * 0.5f,
                    PreviewTheme.SetDot, PreviewTheme.SetDot);
                dot.raycastTarget = true;
                UiFactory.SetRect((RectTransform)dot.transform, dx, sy + 12.5f,
                    PreviewTheme.SetDot, PreviewTheme.SetDot);
                dot.gameObject.AddComponent<GsHoverScale>();
                UiFactory.Button(dot.gameObject, () =>
                {
                    PreviewTheme.SetAccent(c);
                    PreviewBootstrap.Rebuild();
                });
            }

            _go.SetActive(false);
            Place();
        }

        /// <summary>.sw-info 一行：k::after 全角冒号 + 白 600 的值。</summary>
        private static void InfoRow(Transform parent, float x, ref float y, string key, string val)
        {
            UiFactory.Ellipsis(parent, "K_" + key, GsI18n.T(key) + (GsI18n.IsZh ? "：" : ": "), 12.5f,
                PreviewTheme.TextSoft, TextAlignmentOptions.Left, x, y, 140f, 24f);
            var v = UiFactory.Ellipsis(parent, "V_" + key, val, 12.5f, PreviewTheme.Text,
                TextAlignmentOptions.Left, x + 140f, y, 162f, 24f);
            v.fontStyle = FontStyles.Bold;
            y += 24f;
        }

        /// <summary>.set-row 38 高：左标签 13px + 右切换开关 30×17。</summary>
        private static void SwitchRow(Transform parent, float cw, float y, string label, bool on,
            System.Action<bool> changed)
        {
            UiFactory.Ellipsis(parent, "L_" + label, GsI18n.T(label), 13f, PreviewTheme.Text,
                TextAlignmentOptions.Left, 22f, y, cw - 16f - 40f, PreviewTheme.SetRowH);
            GsControls.Switch(parent, cw - 8f - PreviewTheme.SwitchW,
                y + (PreviewTheme.SetRowH - PreviewTheme.SwitchH) * 0.5f, on, v =>
            {
                changed?.Invoke(v);
                GsSettings.RequestAutoSave();
            });
        }

        /// <summary>设置行上的下拉（HTML bindSetCombo：.s-val 152×26 + 真弹出选项，不是点一下循环切换）。</summary>
        private static void ChoiceRow(Transform parent, float cw, float y, string label,
            string[] options, int index, System.Action<int> onPick)
        {
            UiFactory.Ellipsis(parent, "L_" + label, GsI18n.T(label), 13f, PreviewTheme.Text,
                TextAlignmentOptions.Left, 22f, y, cw - 16f - PreviewTheme.SetValW - 12f, PreviewTheme.SetRowH);
            GsControls.Combo(parent, cw - 8f - PreviewTheme.SetValW, y + 6f, PreviewTheme.SetValW, options, index,
                onPick, PreviewTheme.SetValH, 12.5f);
        }

        /// <summary>当前缩放对应下拉的第几项（100 / 110 / 125）。</summary>
        private static int ScaleIndex()
        {
            float s = GsCanvasFit.UserScale;
            if (s < 1.05f) return 0;
            return s < 1.2f ? 1 : 2;
        }

        /// <summary>主菜单被拖动后，设置窗按同样间距跟着走（对应 HTML 的 placeSettings）。</summary>
        public static void Reposition()
        {
            if (IsOpen) Place();
        }

        private static void Place()
        {
            if (_rt == null || PreviewBootstrap.Window == null) return;
            _rt.pivot = new Vector2(0f, 1f);
            _rt.anchorMin = _rt.anchorMax = new Vector2(0.5f, 0.5f);
            if (_hasUserPos)
            {
                _rt.anchoredPosition = ClampOwn(_rt, _userPos);
                return;
            }
            var win = PreviewBootstrap.Window;
            // 窗口与设置窗同在 canvas 中心坐标系里：右缘 + 18、顶上 -30
            var winRect = win.rect;
            Vector2 rightTop = win.anchoredPosition + new Vector2(winRect.width * 0.5f, winRect.height * 0.5f);
            _rt.anchoredPosition = rightTop + new Vector2(18f, -30f);
        }

        /// <summary>设置窗夹在画布内（拖太远时不会整块飞出去）。</summary>
        private static Vector2 ClampOwn(RectTransform rt, Vector2 pos)
        {
            var canvas = PreviewBootstrap.Canvas;
            if (canvas == null) return pos;
            var cr = canvas.transform as RectTransform;
            if (cr == null) return pos;
            float halfW = cr.rect.width * 0.5f, halfH = cr.rect.height * 0.5f;
            float w = rt.sizeDelta.x, h = rt.sizeDelta.y;
            float minX = -halfW + 8f, maxX = halfW - w - 8f;
            float minY = -halfH + h + 8f, maxY = halfH - 8f;
            return new Vector2(Mathf.Clamp(pos.x, minX, Mathf.Max(minX, maxX)),
                Mathf.Clamp(pos.y, Mathf.Min(minY, maxY), Mathf.Max(minY, maxY)));
        }
    }
}
