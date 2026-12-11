using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Gamesense.Ui;

/// <summary>
/// 主面板宿主：新建常驻根对象 → DontDestroyOnLoad → ScreenSpaceOverlay Canvas。
/// 布局全部用锚点拉伸 + 水平/垂直布局组，避免手动绝对坐标导致叠字错位。
/// 控件结构对齐 HTML 定稿（menu.hpp 复刻）：MAIN / SELECTION / OTHER / ANTI-AIM。
/// </summary>
public sealed class UiHost
{
    public bool IsReady { get; private set; }
    public bool IsVisible { get; private set; }

    private ThemeConfig _theme;
    private FontProvider _fonts;
    private TweenRunner _tween;

    private GameObject _root;
    private Canvas _canvas;
    private GameObject _panel;
    private GameObject _settingsPanel;

    // 光标状态备份
    private bool _cursorPrevVisible;
    private CursorLockMode _cursorPrevLock;
    private bool _cursorSaved;

    public void EnsureBuilt(int sortingOrder)
    {
        if (IsReady) return;
        try
        {
            _theme ??= ThemeConfig.Load(ConfigThemePath());
            _fonts ??= new FontProvider();
            _tween ??= new TweenRunner();

            _root = new GameObject("GamesenseUI_Root");
            UnityEngine.Object.DontDestroyOnLoad(_root);

            _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
            _canvas.referencePixelsPerUnit = 100f;
            _root.AddComponent<GraphicRaycaster>();

            // uGUI 点击事件需要 EventSystem；游戏内缺失时自建，已有则复用。
            if (UnityEngine.Object.FindObjectOfType<EventSystem>() == null)
            {
                var es = new GameObject("GamesenseEventSystem");
                UnityEngine.Object.DontDestroyOnLoad(es);
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            BuildPanel();

            _panel.SetActive(false);
            IsVisible = false;
            IsReady = true;
            Plugin.LogSource.LogInfo("[UI] 常驻 Canvas 已建，等待 Insert 呼出。");
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError("[UI] EnsureBuilt 失败：" + ex);
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _panel = null;
        }
    }

    /// <summary>每帧驱动。togglePressed = 本帧是否按下呼出键。</summary>
    public void Tick(bool togglePressed, float dt)
    {
        if (!IsReady) return;
        _tween?.Advance(dt);

        if (togglePressed)
        {
            if (IsVisible) Close();
            else Open();
        }
    }

    public void Open()
    {
        if (!IsReady || IsVisible) return;
        IsVisible = true;
        _panel.SetActive(true);
        SaveCursor();
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        Plugin.LogSource.LogInfo("[UI] 面板打开。");
    }

    public void Close()
    {
        if (!IsReady || !IsVisible) return;
        IsVisible = false;
        _panel.SetActive(false);
        RestoreCursor();
        Plugin.LogSource.LogInfo("[UI] 面板关闭。");
    }

    // ================= 面板搭建 =================

    private void BuildPanel()
    {
        var theme = _theme;

        _panel = UiFactory.CreateRectChild(_root.transform, "Panel");
        var panelRect = _panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.sizeDelta = new Vector2(theme.WindowWidth, theme.WindowHeight);

        UiFactory.CreateImage(_panel, theme.Bg, true);

        BuildSidebar(_panel.transform, theme);

        var main = UiFactory.CreateRectChild(_panel.transform, "Main");
        var mainRect = main.GetComponent<RectTransform>();
        mainRect.anchorMin = new Vector2(0, 0);
        mainRect.anchorMax = new Vector2(1, 1);
        mainRect.pivot = new Vector2(0, 0.5f);
        mainRect.offsetMin = new Vector2(theme.SidebarWidth, 0);
        mainRect.offsetMax = Vector2.zero;

        BuildTopbar(main.transform, theme);
        BuildContent(main.transform, theme);
        BuildSettingsPanel(_panel.transform, theme);
    }

    // ---- 侧栏 ----
    private void BuildSidebar(Transform parent, ThemeConfig theme)
    {
        var side = UiFactory.CreateRectChild(parent, "Sidebar");
        var sideRect = side.GetComponent<RectTransform>();
        sideRect.anchorMin = new Vector2(0, 0);
        sideRect.anchorMax = new Vector2(0, 1);
        sideRect.pivot = new Vector2(0, 1);
        sideRect.sizeDelta = new Vector2(theme.SidebarWidth, 0);
        sideRect.offsetMin = new Vector2(0, 0);
        sideRect.offsetMax = new Vector2(theme.SidebarWidth, 0);
        UiFactory.CreateImage(side, theme.SideBg, true);

        var sideLayout = UiFactory.AddVLayout(side, 12, 12, 18, 12, 0, TextAnchor.UpperLeft);

        // 品牌
        var brand = UiFactory.CreateRectChild(side.transform, "Brand");
        UiFactory.AddVLayout(brand, 4, 4, 2, 0, 3, TextAnchor.UpperLeft);
        var name = UiFactory.CreateTextChild(brand.transform, "Name", "Gamesense", 17);
        name.fontWeight = TMPro.FontWeight.Bold;
        name.color = theme.Text;
        var sub = UiFactory.CreateTextChild(brand.transform, "Sub", "best cheat", 10);
        sub.color = theme.TextMuted;
        UiFactory.AddLayoutElement(brand, height: 40);

        // 分组标题 + 标签
        AddGroupTitle(side.transform, "VISUALS", theme);
        AddTab(side.transform, "●", "Players", true, theme, 0);
        AddTab(side.transform, "◍", "Loot", false, theme, 12);
        AddTab(side.transform, "✦", "World", false, theme, 12);
        AddTab(side.transform, "⊕", "Crosshair", false, theme, 0);

        AddGroupTitle(side.transform, "GAME", theme);
        AddTab(side.transform, "✛", "Combat", false, theme, 0);
        AddTab(side.transform, "▣", "Map", false, theme, 0);
        AddTab(side.transform, "≡", "Trader", false, theme, 0);
        AddTab(side.transform, "⚙", "Misc", false, theme, 0);

        // 底部用户卡：用弹性占位把它压到底部
        var spacer = UiFactory.CreateRectChild(side.transform, "Spacer");
        UiFactory.AddLayoutElement(spacer, flexH: 1);

        var user = UiFactory.CreateRectChild(side.transform, "UserCard");
        UiFactory.AddHLayout(user, 8, 8, 10, 10, 10, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(user, height: 48);

        var avatar = UiFactory.CreateRectChild(user.transform, "Avatar");
        UiFactory.AddLayoutElement(avatar, 30, 30);
        UiFactory.CreateImage(avatar, theme.FieldBg, false);

        var textCol = UiFactory.CreateRectChild(user.transform, "TextCol");
        UiFactory.AddVLayout(textCol, 0, 0, 0, 0, 2, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(textCol, flexW: 1);
        var uname = UiFactory.CreateTextChild(textCol.transform, "UName", "best user", 13);
        uname.color = theme.Text;
    }

    private void AddGroupTitle(Transform parent, string text, ThemeConfig theme)
    {
        var title = UiFactory.CreateRectChild(parent, "Title_" + text);
        UiFactory.AddLayoutElement(title, height: 26);
        var tmp = UiFactory.CreateTextChild(title.transform, "Label", I18n.T(text), 11);
        tmp.fontWeight = TMPro.FontWeight.Bold;
        tmp.color = theme.TextMuted;
    }

    private void AddTab(Transform parent, string icon, string label, bool active, ThemeConfig theme, int indent)
    {
        var tab = UiFactory.CreateRectChild(parent, "Tab_" + label);
        UiFactory.AddHLayout(tab, 10 + indent, 10, 0, 0, 10, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(tab, height: 31);
        var bg = UiFactory.CreateImage(tab, active ? new Color(theme.Accent.r, theme.Accent.g, theme.Accent.b, 0.14f) : Color.clear, false);

        var iconGo = UiFactory.CreateRectChild(tab.transform, "Icon");
        UiFactory.AddLayoutElement(iconGo, 16, 16);
        var iconTmp = UiFactory.CreateTextChild(iconGo.transform, "IconText", icon, 13);
        iconTmp.color = active ? theme.Accent : theme.TextMuted;
        iconTmp.alignment = TMPro.TextAlignmentOptions.Center;

        var txt = UiFactory.CreateTextChild(tab.transform, "Label", I18n.T(label), 14);
        txt.color = active ? theme.Text : theme.TextMuted;
    }

    // ---- 顶条 ----
    private void BuildTopbar(Transform parent, ThemeConfig theme)
    {
        var bar = UiFactory.CreateRectChild(parent, "Topbar");
        var barRect = bar.GetComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0, 1);
        barRect.anchorMax = new Vector2(1, 1);
        barRect.pivot = new Vector2(0, 1);
        barRect.sizeDelta = new Vector2(0, 46);
        UiFactory.AddHLayout(bar, 0, 0, 8, 8, 10, TextAnchor.MiddleLeft);

        var preset = UiFactory.CreateRectChild(bar.transform, "Preset");
        UiFactory.AddHLayout(preset, 0, 0, 0, 0, 0, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(preset, 160, 30);
        var presetBg = UiFactory.CreateRoundedImage(preset, theme.FieldBg, 6, true);

        var saveIcon = UiFactory.CreateTextChild(preset.transform, "SaveIcon", "▣", 13);
        saveIcon.color = theme.Text;
        saveIcon.alignment = TMPro.TextAlignmentOptions.Center;
        UiFactory.AddLayoutElement(saveIcon.gameObject, 35, 30);

        var dropLabel = UiFactory.CreateTextChild(preset.transform, "DropLabel", "This", 13);
        dropLabel.color = theme.Text;
        UiFactory.AddLayoutElement(dropLabel.gameObject, flexW: 1);

        var presetBtn = preset.AddComponent<Button>();
        presetBtn.targetGraphic = presetBg;
        presetBtn.transition = Selectable.Transition.None;
        presetBtn.onClick.AddListener(() => ComboPopup.Open(
            preset.GetComponent<RectTransform>(),
            new[] { "Default", "Legit", "Rage", "Stealth" }, false, 0, null, dropLabel,
            _ => { }, null));

        var demo = UiFactory.CreateRectChild(bar.transform, "DemoButton");
        UiFactory.AddLayoutElement(demo, 110, 30);
        UiFactory.CreateRoundedImage(demo, theme.FieldBg, 6, true);
        var demoTxt = UiFactory.CreateTextChild(demo.transform, "DemoText", "Demo Button", 12);
        demoTxt.color = theme.TextMuted;
        demoTxt.alignment = TMPro.TextAlignmentOptions.Center;

        var spacer = UiFactory.CreateRectChild(bar.transform, "Spacer");
        UiFactory.AddLayoutElement(spacer, flexW: 1);

        var search = UiFactory.CreateTextChild(bar.transform, "Search", "⌕", 15);
        search.color = theme.TextMuted;
        UiFactory.AddLayoutElement(search.gameObject, 20, 30);

        var settings = UiFactory.CreateRectChild(bar.transform, "SettingsBtn");
        UiFactory.AddHLayout(settings, 0, 0, 0, 0, 0, TextAnchor.MiddleCenter);
        UiFactory.AddLayoutElement(settings, 28, 28);
        var settingsBg = UiFactory.CreateRoundedImage(settings, theme.FieldBg, 6, true);
        var settingsIcon = UiFactory.CreateTextChild(settings.transform, "SettingsIcon", "⚙", 15);
        settingsIcon.color = theme.TextMuted;
        settingsIcon.alignment = TMPro.TextAlignmentOptions.Center;
        var settingsBtn = settings.AddComponent<Button>();
        settingsBtn.targetGraphic = settingsBg;
        settingsBtn.transition = Selectable.Transition.None;
        settingsBtn.onClick.AddListener(() =>
        {
            if (_settingsPanel != null)
                _settingsPanel.SetActive(!_settingsPanel.activeSelf);
        });
    }

    // ---- 内容区双栏 ----
    private void BuildContent(Transform parent, ThemeConfig theme)
    {
        var content = UiFactory.CreateRectChild(parent.transform, "Content");
        var cRect = content.GetComponent<RectTransform>();
        cRect.anchorMin = new Vector2(0, 0);
        cRect.anchorMax = new Vector2(1, 1);
        cRect.pivot = new Vector2(0, 0.5f);
        cRect.offsetMin = new Vector2(14, 14);
        cRect.offsetMax = new Vector2(-14, -14);
        UiFactory.AddHLayout(content, 0, 0, 0, 0, 14, TextAnchor.UpperLeft);

        var colL = UiFactory.CreateRectChild(content.transform, "ColL");
        UiFactory.AddVLayout(colL, 0, 0, 0, 0, 12, TextAnchor.UpperLeft);
        UiFactory.AddLayoutElement(colL, flexW: 1);

        var colR = UiFactory.CreateRectChild(content.transform, "ColR");
        UiFactory.AddVLayout(colR, 0, 0, 0, 0, 12, TextAnchor.UpperLeft);
        UiFactory.AddLayoutElement(colR, flexW: 1);

        BuildPlayersCard(colL.transform, theme);
        BuildLootCard(colL.transform, theme);
        BuildCombatCard(colR.transform, theme);
        BuildMapCard(colR.transform, theme);
    }

    // ---- 设置面板（齿轮呼出）----
    private void BuildSettingsPanel(Transform parent, ThemeConfig theme)
    {
        var sp = UiFactory.CreateRectChild(parent, "SettingsPanel");
        var sr = sp.GetComponent<RectTransform>();
        sr.anchorMin = new Vector2(1, 1);
        sr.anchorMax = new Vector2(1, 1);
        sr.pivot = new Vector2(1, 1);
        sr.anchoredPosition = new Vector2(-6, -34);
        sr.sizeDelta = new Vector2(250, 200);
        UiFactory.AddVLayout(sp, 8, 8, 8, 8, 4, TextAnchor.UpperLeft);
        UiFactory.CreateRoundedImage(sp, new Color(0.09f, 0.10f, 0.14f, 0.98f), 10, false);

        var title = UiFactory.CreateTextChild(sp.transform, "Title", I18n.T("Settings"), 13);
        title.fontWeight = TMPro.FontWeight.Bold;
        title.color = theme.Text;
        UiFactory.AddLayoutElement(title.gameObject, height: 30);

        // 语言：独立持久化，切 cfg / 重启不变
        EnumRow(sp.transform, theme, "A", "Language", new[] { "English", "中文" },
            () => SettingsState.Language,
            v => SettingsState.SetLanguage(v));
        // 动画速度：实时缩放所有补间时长
        EnumRow(sp.transform, theme, "S", "Anim Speed", new[] { "0.5x", "1x", "1.5x", "2x" },
            SpeedLabel,
            v => SettingsState.AnimSpeed = SpeedValue(v));
        // 菜单缩放（占位，后期接 CanvasScale）
        EnumRow(sp.transform, theme, "M", "Menu Scale", new[] { "100%", "110%", "125%" },
            () => "100%", v => { });
        // 自动保存：开关
        AutoSaveRow(sp.transform, theme);

        _settingsPanel = sp;
        sp.SetActive(false);
    }

    private static string SpeedLabel()
    {
        float[] all = { 0.5f, 1f, 1.5f, 2f };
        string[] labels = { "0.5x", "1x", "1.5x", "2x" };
        int best = 1; float diff = float.MaxValue;
        for (int i = 0; i < all.Length; i++)
        {
            float d = Mathf.Abs(all[i] - SettingsState.AnimSpeed);
            if (d < diff) { diff = d; best = i; }
        }
        return labels[best];
    }

    private static float SpeedValue(string label) => label switch
    {
        "0.5x" => 0.5f,
        "1.5x" => 1.5f,
        "2x" => 2f,
        _ => 1f,
    };

    /// <summary>循环枚举行：点击切到下一选项并回写右侧值。</summary>
    private void EnumRow(Transform parent, ThemeConfig theme, string ico, string label, string[] options,
        System.Func<string> current, System.Action<string> apply)
    {
        var row = UiFactory.CreateRectChild(parent, "Set_" + label);
        UiFactory.AddHLayout(row, 8, 8, 6, 6, 10, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(row, height: 36);
        var bg = UiFactory.CreateImage(row, Color.clear, true);
        var ic = UiFactory.CreateTextChild(row.transform, "Ico", ico, 13);
        UiFactory.AddLayoutElement(ic.gameObject, 18, 20);
        ic.color = theme.TextMuted;
        var lb = UiFactory.CreateTextChild(row.transform, "Label", I18n.T(label), 13);
        lb.color = theme.Text;
        UiFactory.AddLayoutElement(lb.gameObject, flexW: 1);
        var val = UiFactory.CreateTextChild(row.transform, "Val", current(), 12);
        val.color = theme.TextSoft;

        var btn = row.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() =>
        {
            int idx = System.Array.IndexOf(options, current());
            idx = (idx + 1) % options.Length;
            apply(options[idx]);
            val.text = options[idx];
        });
    }

    /// <summary>Auto Save 开关行：切换并持久化，不触发 NotifyValueChanged 自递归。</summary>
    private void AutoSaveRow(Transform parent, ThemeConfig theme)
    {
        var row = UiFactory.CreateRectChild(parent, "Set_AutoSave");
        UiFactory.AddHLayout(row, 8, 8, 6, 6, 10, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(row, height: 36);
        var bg = UiFactory.CreateImage(row, Color.clear, true);
        var ic = UiFactory.CreateTextChild(row.transform, "Ico", "R", 13);
        UiFactory.AddLayoutElement(ic.gameObject, 18, 20);
        ic.color = theme.TextMuted;
        var lb = UiFactory.CreateTextChild(row.transform, "Label", I18n.T("Auto Save"), 13);
        lb.color = theme.Text;
        UiFactory.AddLayoutElement(lb.gameObject, flexW: 1);

        bool state = SettingsState.AutoSave;
        var sw = UiFactory.CreateRectChild(row.transform, "Switch");
        UiFactory.AddLayoutElement(sw, 34, 19);
        var trackImg = UiFactory.CreateRoundedImage(sw, state ? theme.Accent : theme.SwitchOff, 9, true);
        var knob = UiFactory.CreateRectChild(sw.transform, "Knob");
        var kRect = knob.GetComponent<RectTransform>();
        kRect.anchorMin = new Vector2(0, 0.5f);
        kRect.anchorMax = new Vector2(0, 0.5f);
        kRect.pivot = new Vector2(0, 0.5f);
        kRect.sizeDelta = new Vector2(15, 15);
        var knobImg = UiFactory.CreateImage(knob, state ? Color.white : theme.KnobOff, false);
        kRect.anchoredPosition = new Vector2(state ? 17 : 2, 0);

        var btn = sw.AddComponent<Button>();
        btn.targetGraphic = trackImg;
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() =>
        {
            state = !state;
            SettingsState.SetAutoSave(state);
            float fromX = kRect.anchoredPosition.x;
            float toX = state ? 17 : 2;
            Color tFrom = trackImg.color, tTo = state ? theme.Accent : theme.SwitchOff;
            Color kFrom = knobImg.color, kTo = state ? Color.white : theme.KnobOff;
            float dur = theme.ToggleDur / Mathf.Max(0.1f, SettingsState.AnimSpeed);
            _tween.To(dur, TweenRunner.EaseOutNl, p =>
            {
                kRect.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, p), 0);
                trackImg.color = Color.Lerp(tFrom, tTo, p);
                knobImg.color = Color.Lerp(kFrom, kTo, p);
            });
        });
    }

    // ---- 卡片骨架 ----
    private GameObject BuildCard(Transform parent, string title, ThemeConfig theme)
    {
        var card = UiFactory.CreateRectChild(parent, "Card_" + title);
        UiFactory.AddVLayout(card, 14, 14, 12, 10, 0, TextAnchor.UpperLeft);
        UiFactory.CreateRoundedImage(card, theme.CardBg, theme.RadiusCard, true);

        var head = UiFactory.CreateTextChild(card.transform, "Head", I18n.T(title), 11);
        head.fontWeight = TMPro.FontWeight.Bold;
        head.color = theme.TextMuted;
        UiFactory.AddLayoutElement(head.gameObject, height: 20);

        var body = UiFactory.CreateRectChild(card.transform, "Body");
        UiFactory.AddVLayout(body, 0, 0, 2, 0, 0, TextAnchor.UpperLeft);
        UiFactory.AddLayoutElement(body, flexW: 1);
        return card;
    }

    private Transform CardBody(GameObject card) => card.transform.Find("Body");

    private void BuildPlayersCard(Transform parent, ThemeConfig theme)
    {
        var card = BuildCard(parent, "PLAYERS", theme);
        var body = CardBody(card.gameObject);

        AddToggleRow(body, "Player ESP", true, theme);
        AddToggleRow(body, "Character Outline", true, theme);
        AddToggleRow(body, "Bone Skeleton", false, theme);
        AddToggleRow(body, "Health Bar", true, theme);
        AddToggleRow(body, "Distance Label", true, theme);
        AddToggleRow(body, "Name / Role Tag", false, theme);
        AddComboRow(body, "Outline Color", new[] { "Red", "Blue", "Green", "Purple", "Orange" }, 1, theme);
        AddSliderRow(body, "Render Distance", 20, 500, 200, "m", theme);
    }

    private void BuildLootCard(Transform parent, ThemeConfig theme)
    {
        var card = BuildCard(parent, "LOOT", theme);
        var body = CardBody(card.gameObject);

        AddToggleRow(body, "Loot ESP", true, theme);
        AddToggleRow(body, "Item Value Tint", true, theme);
        AddToggleRow(body, "Hidden Stash Marker", false, theme);
        AddToggleRow(body, "Backpack Marker", false, theme);
        AddToggleRow(body, "Corpse Marker", false, theme);
        AddComboRow(body, "Loot Filter", new[] { "Keys", "Valuables", "Medical", "Ammo", "Gear" }, 0, theme, multi: true);
        AddSliderRow(body, "Min Item Value", 0, 50000, 5000, "", theme);
    }

    private void BuildCombatCard(Transform parent, ThemeConfig theme)
    {
        var card = BuildCard(parent, "COMBAT", theme);
        var body = CardBody(card.gameObject);

        AddToggleRow(body, "No Recoil", true, theme);
        AddToggleRow(body, "No Spread", false, theme);
        AddToggleRow(body, "Auto Fire Mode", false, theme);
        AddToggleRow(body, "Continuous Heal", true, theme);
        AddToggleRow(body, "Medical Enhance", false, theme);
        AddToggleRow(body, "Quick Reload", false, theme);
        AddToggleRow(body, "Malfunction Auto Fix", false, theme);
        AddToggleRow(body, "Interact Distance", true, theme);
    }

    private void BuildMapCard(Transform parent, ThemeConfig theme)
    {
        var card = BuildCard(parent, "MAP", theme);
        var body = CardBody(card.gameObject);

        AddToggleRow(body, "Extract Markers", true, theme);
        AddToggleRow(body, "BTR Marker", false, theme);
        AddToggleRow(body, "Airdrop Marker", false, theme);
        AddToggleRow(body, "Quest Marker", true, theme);
        AddToggleRow(body, "Transit Marker", false, theme);
        AddToggleRow(body, "Secret / Heli Crash", false, theme);
        AddAxisRow(body, "Loot Sense", theme);
        AddAxisRow(body, "Sound Indicators", theme);
    }

    // ---- 行控件 ----

    private void AddToggleRow(Transform body, string label, bool on, ThemeConfig theme)
    {
        var row = UiFactory.CreateRectChild(body, "Row_" + label);
        UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(row, height: 38);

        var txt = UiFactory.CreateTextChild(row.transform, "Label", I18n.T(label), 13);
        txt.color = theme.Text;
        UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);

        var sw = UiFactory.CreateRectChild(row.transform, "Switch");
        UiFactory.AddLayoutElement(sw, 34, 19);
        var trackImg = UiFactory.CreateRoundedImage(sw, on ? theme.Accent : theme.SwitchOff, 9, true);

        var knob = UiFactory.CreateRectChild(sw.transform, "Knob");
        var kRect = knob.GetComponent<RectTransform>();
        kRect.anchorMin = new Vector2(0, 0.5f);
        kRect.anchorMax = new Vector2(0, 0.5f);
        kRect.pivot = new Vector2(0, 0.5f);
        kRect.sizeDelta = new Vector2(15, 15);
        var knobImg = UiFactory.CreateImage(knob, on ? Color.white : theme.KnobOff, false);
        kRect.anchoredPosition = new Vector2(on ? 17 : 2, 0);

        bool state = on;
        var btn = sw.AddComponent<Button>();
        btn.targetGraphic = trackImg;
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() =>
        {
            state = !state;
            SettingsState.NotifyValueChanged(); // 开关属于值变更 → 静默保存
            float fromX = kRect.anchoredPosition.x;
            float toX = state ? 17 : 2;
            Color tFrom = trackImg.color, tTo = state ? theme.Accent : theme.SwitchOff;
            Color kFrom = knobImg.color, kTo = state ? Color.white : theme.KnobOff;
            float dur = theme.ToggleDur / Mathf.Max(0.1f, SettingsState.AnimSpeed);
            _tween.To(dur, TweenRunner.EaseOutNl, p =>
            {
                kRect.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, p), 0);
                trackImg.color = Color.Lerp(tFrom, tTo, p);
                knobImg.color = Color.Lerp(kFrom, kTo, p);
            });
        });
    }

    private void AddSliderRow(Transform body, string label, int lo, int hi, int val, string suffix, ThemeConfig theme)
    {
        var row = UiFactory.CreateRectChild(body, "Row_" + label);
        UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(row, height: 38);

        var txt = UiFactory.CreateTextChild(row.transform, "Label", I18n.T(label), 13);
        txt.color = theme.Text;
        UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);

        float frac = hi > lo ? (float)(val - lo) / (hi - lo) : 0f;

        // 滑条弹性区：轨道/填充/圆点/命中层都相对它锚定
        var area = UiFactory.CreateRectChild(row.transform, "SliderArea");
        UiFactory.AddLayoutElement(area, flexW: 1, height: 24);
        var ar = area.GetComponent<RectTransform>();

        var track = UiFactory.CreateRectChild(area.transform, "Track");
        var tr = track.GetComponent<RectTransform>();
        tr.anchorMin = new Vector2(0, 0.5f);
        tr.anchorMax = new Vector2(1, 0.5f);
        tr.pivot = new Vector2(0.5f, 0.5f);
        tr.sizeDelta = new Vector2(0, 4);
        UiFactory.CreateImage(track, new Color(1, 1, 1, 0.10f), false);

        var fill = UiFactory.CreateRectChild(area.transform, "Fill");
        var fr = fill.GetComponent<RectTransform>();
        fr.anchorMin = new Vector2(0, 0.5f);
        fr.anchorMax = new Vector2(frac, 0.5f);
        fr.pivot = new Vector2(0, 0.5f);
        fr.sizeDelta = new Vector2(0, 4);
        var fillImg = UiFactory.CreateImage(fill, theme.ProgressFill, false);

        var dot = UiFactory.CreateRectChild(area.transform, "Dot");
        var dr = dot.GetComponent<RectTransform>();
        dr.anchorMin = new Vector2(frac, 0.5f);
        dr.anchorMax = new Vector2(frac, 0.5f);
        dr.pivot = new Vector2(0.5f, 0.5f);
        dr.sizeDelta = new Vector2(11, 11);
        UiFactory.CreateImage(dot, Color.white, false);

        var valBox = UiFactory.CreateRectChild(row.transform, "Val");
        UiFactory.AddLayoutElement(valBox, 39, 23);
        UiFactory.CreateRoundedImage(valBox, theme.FieldBg, 5, false);
        var valTxt = UiFactory.CreateTextChild(valBox.transform, "ValText", val + suffix, 11);
        valTxt.color = theme.Text;
        valTxt.alignment = TMPro.TextAlignmentOptions.Center;

        // 命中层：铺满滑条区，接收点击/拖拽驱动 SliderDrag
        var hit = UiFactory.CreateRectChild(area.transform, "Hit");
        UiFactory.Stretch(hit);
        UiFactory.CreateImage(hit, new Color(0, 0, 0, 0), true);
        var drag = hit.AddComponent<SliderDrag>();
        drag.Init(ar, dr, fillImg, frac);
        drag.OnChanged = f =>
        {
            int v = lo + (int)((hi - lo) * f);
            valTxt.text = hi >= 1000f ? (v / 1000f).ToString("0") + "k" : v.ToString("0") + suffix;
            SettingsState.NotifyValueChanged(); // 滑条拖动属于值变更 → 静默保存
        };
    }

    private void AddComboRow(Transform body, string label, string[] options, int index, ThemeConfig theme, bool multi = false)
    {
        var row = UiFactory.CreateRectChild(body, "Row_" + label);
        UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(row, height: 38);

        var txt = UiFactory.CreateTextChild(row.transform, "Label", I18n.T(label), 13);
        txt.color = theme.Text;
        UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);

        var combo = UiFactory.CreateRectChild(row.transform, "Combo");
        UiFactory.AddHLayout(combo, 7, 7, 0, 0, 8, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(combo, 138, 24);
        var comboBg = UiFactory.CreateRoundedImage(combo, theme.FieldBg, 5, true);

        var preview = UiFactory.CreateTextChild(combo.transform, "Preview", I18n.T(options[index]), 13);
        preview.color = theme.TextSoft;
        UiFactory.AddLayoutElement(preview.gameObject, flexW: 1);

        var chev = UiFactory.CreateTextChild(combo.transform, "Chev", "▾", 11);
        chev.color = theme.TextMuted;

        var comboBtn = combo.AddComponent<Button>();
        comboBtn.targetGraphic = comboBg;
        comboBtn.transition = Selectable.Transition.None;
        comboBtn.onClick.AddListener(() => ComboPopup.Open(
            combo.GetComponent<RectTransform>(), options, multi, index, null, preview,
            _ => SettingsState.NotifyValueChanged(),
            _ => SettingsState.NotifyValueChanged()));
    }

    private void AddAxisRow(Transform body, string label, ThemeConfig theme)
    {
        var row = UiFactory.CreateRectChild(body, "Row_" + label);
        UiFactory.AddHLayout(row, 0, 0, 6, 6, 12, TextAnchor.MiddleLeft);
        UiFactory.AddLayoutElement(row, height: 38);

        var txt = UiFactory.CreateTextChild(row.transform, "Label", I18n.T(label), 13);
        txt.color = theme.TextSoft;
        UiFactory.AddLayoutElement(txt.gameObject, flexW: 1);

        var chev = UiFactory.CreateTextChild(row.transform, "Chev", "›", 12);
        chev.color = theme.TextMuted;
    }

    // ---- 光标 ----

    private void SaveCursor()
    {
        _cursorPrevVisible = Cursor.visible;
        _cursorPrevLock = Cursor.lockState;
        _cursorSaved = true;
    }

    private void RestoreCursor()
    {
        if (!_cursorSaved) return;
        Cursor.visible = _cursorPrevVisible;
        Cursor.lockState = _cursorPrevLock;
        _cursorSaved = false;
    }

    private static string ConfigThemePath()
    {
        var baseDir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? ".";
        return System.IO.Path.Combine(baseDir, "theme.json");
    }
}
