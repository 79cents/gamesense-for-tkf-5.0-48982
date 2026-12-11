using UnityEngine;

namespace Gamesense.Preview
{
    /// <summary>
    /// 预览台主题：颜色 / 几何全部取自 05_UI_Preview/index.html 的 :root 与 CSS。
    /// 自包含，不依赖 BepInEx / 游戏 / Newtonsoft；回灌插件时与 ThemeConfig 对齐。
    /// </summary>
    public static class PreviewTheme
    {
        // ---- 几何（px，对应 CSS）----
        public const int WindowW = 800;
        public const int WindowH = 600;
        public const int SidebarW = 170;
        public const int TopbarH = 46;
        public const int TabH = 31;
        public const int CardGap = 12;

        // ---- 颜色（HTML :root）----
        public static readonly Color Bg = Hex("0B0E16");
        public static readonly Color Side = Hex("12141D");
        public static readonly Color Group = Hex("12141D");
        public static readonly Color Field = Hex("191B24");
        public static readonly Color CardBg = Hex("12141D");
        public static readonly Color Border = Hex("1E212C");
        public static readonly Color PopupBorder = Hex("2A2E3C");
        public static readonly Color Accent = Hex("517CFD");
        public static readonly Color AccentHover = Hex("6D8FFD");
        public static readonly Color Text = Hex("EBECF0");
        public static readonly Color TextDisabled = Hex("82858F");
        public static readonly Color TextSoft = Hex("C2C6CF");
        public static readonly Color SwitchOff = Hex("0E1219");
        public static readonly Color KnobOff = Hex("7F878E");

        public static readonly Color Divider = new Color(1, 1, 1, 0.10f);
        public static readonly Color RowSep = new Color(1, 1, 1, 0.05f);
        public static readonly Color TabActive = new Color(Accent.r, Accent.g, Accent.b, 0.14f);
        public static readonly Color Hover = new Color(Accent.r, Accent.g, Accent.b, 0.07f);

        public static Color Hex(string h)
        {
            h = h.TrimStart('#');
            byte r = System.Convert.ToByte(h.Substring(0, 2), 16);
            byte g = System.Convert.ToByte(h.Substring(2, 2), 16);
            byte b = System.Convert.ToByte(h.Substring(4, 2), 16);
            return new Color(r / 255f, g / 255f, b / 255f);
        }
    }
}
