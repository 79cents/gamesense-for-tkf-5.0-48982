using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// 设计令牌：全部数值逐条抄自 05_UI_Preview/index.html 的 :root 与 CSS。
    /// 改这里等于改 CSS 变量，Unity 侧所有控件都跟着走，避免两边各改一处。
    /// 尺寸单位 = CSS px = uGUI 1 unit（1:1，不做 2x 基准，保证和浏览器同屏同尺寸）。
    /// </summary>
    public static class PreviewTheme
    {
        // ===== 窗口骨架（源码 SetNextWindowSize 830×580，圆角 6.9）=====
        public const float WindowW = 830f;
        public const float WindowH = 580f;
        public const float WindowRadius = 7f;
        public const float SidebarW = 190f;
        public const float SidebarPadX = 10f;
        public const float SidebarPadY = 14f;
        public const float TabW = 170f;      // 170×31
        public const float TabH = 31f;
        public const float TabRadius = 5f;
        public const float TopbarH = 50f;
        public const float MainPadX = 12f;
        public const float MainPadBottom = 12f;

        // ===== 卡片 =====
        public const float CardHeadH = 20f;      // .card padding-top:20, head 高 20
        public const float CardBodyPadX = 12f;   // .card-body padding 8px 12px 10px
        public const float CardBodyPadTop = 8f;
        public const float CardBodyPadBottom = 10f;
        public const float CardRadius = 6f;
        public const float CardGapY = 12f;       // .grid gap 12px 14px
        public const float CardGapX = 14f;

        // ===== 行 =====
        public const float RowMinH = 34f;        // .row min-height:34; padding 5px 0
        public const float RowPadY = 5f;
        public const float WrMinH = 31f;         // .wr min-height:31; gap 7
        public const float WrGap = 7f;

        // ===== 控件 =====
        public const float SwitchW = 30f;        // .switch 30×17
        public const float SwitchH = 17f;
        public const float SwitchKnob = 14f;
        public const float SliderH = 3f;         // .slider height:3px
        public const float SliderDot = 11f;      // .slider .dot 11×11
        public const float SliderTrackR = 1.5f;
        public const float ComboH = 24f;         // .combo height:24（世界页 .wr .combo 是 28，见 ComboHWr）
        public const float ComboHWr = 28f;
        public const float ComboMinW = 138f;
        public const float ComboPadX = 7f;
        public const float DotCol = 12f;         // .dotcol
        public const float GearSize = 18f;   // .gear 18×18
        public const float ToastH = 34f;

        // ===== 字号（CSS 里的半像素字号原样保留，TMP 支持 float）=====
        public const float FsBrand = 19f;
        public const float FsBrandSub = 10f;
        public const float FsGroupTitle = 12f;
        public const float FsTab = 14f;
        public const float FsTabIcon = 13f;
        public const float FsCardHead = 12f;
        public const float FsRow = 13.5f;
        public const float FsRowWr = 13f;        // 世界页 .wr .label 12.5? → 见 FsWr
        public const float FsWr = 12.5f;
        public const float FsCombo = 13f;
        public const float FsComboSm = 12f;
        public const float FsSmall = 11f;
        public const float FsTiny = 10f;

        // ===== 圆角 =====
        public const float RCombo = 4f;
        public const float RCardBody = 6f;
        public const float RPopup = 6f;
        public const float RGear = 7f;

        // ===== 动画时长（CSS 值；实际时长 = 值 / AnimSpeed）=====
        public const float DurFast = 0.16f;
        public const float DurSwitch = 0.28f;
        public const float DurPreview = 0.22f;
        public const float DurPage = 0.30f;      // @keyframes pageIn
        public const float DurHover = 0.14f;     // .set-row / .cfg-mi hover
        public const float DurTab = 0.28f;       // .tab 背景 transition
        public const float DurPanel = 0.16f;
        public const float DurWindow = 0.32f;

        // ===== 颜色（:root 真值）=====
        public static readonly Color Bg = Hex("060A12");            // --bg frame_inactive
        public static readonly Color Group = Hex("050910");          // --group group_box_bg
        public static readonly Color Field = Hex("08090E");          // --field button
        public static readonly Color FieldHover = Hex("0D0E14");     // --field-hover
        public static readonly Color FieldActive = Hex("12131A");    // --field-active
        public static Color Accent = Hex("4D7DFF");                  // --accent 77,125,255
        public static Color AccentHi = new Color(0.62f, 0.78f, 1f, 1f); // color-mix(accent 76%, #fff)
        public static readonly Color Text = Color.white;             // --text
        public static readonly Color TextDisabled = Hex("82858F");   // --text-disabled
        public static readonly Color TextSoft = new Color(1f, 1f, 1f, 0.72f);   // --text-soft
        public static readonly Color SwitchOff = Hex("060A12");
        public static readonly Color SwitchOn = Hex("0B1223");
        public static readonly Color KnobOff = Hex("82858F");
        public static readonly Color Divider = Hex("08090E");        // --divider separator
        public static readonly Color RowSep = Hex("0A0F19");         // --row-sep
        public static readonly Color SliderTrack = Hex("0B111C");    // .slider background
        public static Color SliderFill = Accent;
        public const float ValueBoxW = 42f;      // .wr .slider-val width:42
        public const float ValueBoxWMain = 46f;  // .slider-row .slider-val width:46
        public const float ValueBoxH = 23f;
        public static readonly Color ComboBg = Hex("0A0F19");        // .combo background
        public static readonly Color ComboBorder = new Color(1f, 1f, 1f, 0.06f); // .combo border
        public static readonly Color GearBg = Hex("0B0E15");          // .gear-pop background
        public static readonly Color GearBorder = new Color(1f, 1f, 1f, 0.08f); // .gear-pop border
        public static readonly Color ManageBg = Hex("0B0E15");        // 侧窗「管理元素」浮层
        public const float ComboRadius = 4f;
        /// <summary>.subtab.active 背景 rgba(accent,.14)</summary>
        public static Color SubActiveBg => new Color(Accent.r, Accent.g, Accent.b, 0.14f);
        public const float SubTabW = 64f;
        public const float SubTabH = 26f;
        public static readonly Color TabActive = new Color(11f / 255f, 18f / 255f, 35f / 255f, 0.55f); // --tab-active
        public static readonly Color Border = new Color(1f, 1f, 1f, 0.03f);      // --border
        public static readonly Color PopupBorder = new Color(1f, 1f, 1f, 0.07f);
        public static readonly Color Hover = new Color(1f, 1f, 1f, 0.02f);       // .tab:hover
        public static readonly Color AvatarBg = Hex("262B38");
        public static readonly Color CardBodyBorder = new Color(1f, 1f, 1f, 0.03f);
        public static readonly Color ToastBg = new Color(0.03f, 0.04f, 0.06f, 0.96f);

        // 设置窗（照 .settings-window / .set-row / .s-val）
        public static readonly Color SetWinBg = Hex("090B12");                 // background:#090B12
        public static readonly Color SetWinBorder = new Color(1f, 1f, 1f, 0.13f); // border 1px rgba(255,255,255,.13)
        public static readonly Color SetRowHover = new Color(1f, 1f, 1f, 0.03f);  // .set-row:hover
        public const float SetWinW = 334f;
        public const float SetBarH = 32f;      // .sw-bar height:32
        public const float SetRowH = 38f;      // .set-row height:38
        public const float SetValW = 152f;     // .s-val width:152
        public const float SetValH = 26f;      // .s-val height:26
        public const float SetSwSliderW = 112f;// .sw-slider width:112
        public const float SetSwValW = 26f;    // .sw-slider-val width:26
        public const float SetDot = 13f;       // .sw-dot 13×13
        public static readonly Color SetBodyPad = Hex("090B12");       // .sw-body 背景（与窗口同色）

        /// <summary>accent 带透明度（rgba(var(--accent-rgb),a)）。</summary>
        public static Color AccentA(float a) => new Color(Accent.r, Accent.g, Accent.b, a);
        /// <summary>白色带透明度（rgba(255,255,255,a)）。</summary>
        public static Color WhiteA(float a) => new Color(1f, 1f, 1f, a);

        // 世界页「夜间模式」等行的颜色点（HTML 初始值）
        public static readonly Color DotNight = Hex("3A2B28");
        public static readonly Color DotStatic = Hex("5C5449");
        public static readonly Color DotPost = Hex("6B3A34");
        public static readonly Color DotSky = Hex("D4389B");
        public static readonly Color DotNadeWarn = Hex("E8A0A0");

        /// <summary>色板（.dot-palette 的 COLORS 顺序）</summary>
        public static readonly Color[] Palette =
        {
            Hex("FF5A5A"), Hex("FF9F43"), Hex("E8C34A"), Hex("3DE08A"),
            Hex("38C9F0"), Hex("4D7DFF"), Hex("A46BFF"), Hex("FF6FAE")
        };

        /// <summary>设置窗「样式」三个主题色（蓝 / 绿 / 青）</summary>
        public static readonly Color[] AccentPresets =
        {
            Hex("4D7DFF"), Hex("3DE08A"), Hex("38C9F0")
        };

        public static Color Hex(string h)
        {
            h = h.TrimStart('#');
            byte r = System.Convert.ToByte(h.Substring(0, 2), 16);
            byte g = System.Convert.ToByte(h.Substring(2, 2), 16);
            byte b = System.Convert.ToByte(h.Substring(4, 2), 16);
            return new Color(r / 255f, g / 255f, b / 255f, 1f);
        }

        /// <summary>主题色切换：所有 accent 相关色一起变（对应 CSS 改 --accent-rgb）。</summary>
        public static void SetAccent(Color c)
        {
            Accent = c;
            AccentHi = new Color(
                Mathf.Clamp01(c.r * 0.76f + 0.76f),
                Mathf.Clamp01(c.g * 0.76f + 0.76f),
                Mathf.Clamp01(c.b * 0.76f + 0.76f), 1f);
            SliderFill = c;
        }
    }
}
