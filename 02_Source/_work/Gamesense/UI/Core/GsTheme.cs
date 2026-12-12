// GsTheme.cs — index.html 里 CSS 的真值，全部常量集中在这里
// 外观改动先改这份表，再到各 Factory 消费；不要在别处散落魔数
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsTheme
    {
        // ---------- 颜色（:root 变量） ----------
        public static readonly Color Bg          = Hex("#060A12");
        public static readonly Color BgPage      = Hex("#5A6E78");
        public static readonly Color Group       = Hex("#050910");
        public static readonly Color Field       = Hex("#08090E");
        public static readonly Color FieldHover  = Hex("#0D0E14");
        public static readonly Color FieldActive = Hex("#12131A");
        public static readonly Color Divider     = Hex("#08090E");
        public static readonly Color RowSep      = Hex("#0A0F19");
        public static readonly Color SwitchOff   = Hex("#060A12");
        public static readonly Color SwitchOn    = Hex("#0B1223");
        public static readonly Color KnobOff     = Hex("#82858F");
        public static readonly Color PopupBg     = Hex("#0B0E15");
        public static readonly Color ComboBg     = Hex("#0A0F19");
        public static readonly Color SliderTrack = Hex("#0B111C");

        public static readonly Color Text         = Color.white;
        public static readonly Color TextDisabled = Hex("#82858F");
        public static readonly Color TextSoft     = new Color(1f, 1f, 1f, 0.72f);
        public static readonly Color TextHalf     = new Color(1f, 1f, 1f, 0.50f);
        public static readonly Color Border       = new Color(1f, 1f, 1f, 0.03f);
        public static readonly Color BorderSoft   = new Color(1f, 1f, 1f, 0.06f);
        public static readonly Color PopupBorder  = new Color(1f, 1f, 1f, 0.07f);
        public static readonly Color TabActive    = new Color(11f / 255f, 18f / 255f, 35f / 255f, 0.55f);
        public static readonly Color ToastBg      = Hex("#050910");

        static Color _accent = Hex("#4D7DFF");
        public static Color Accent => _accent;
        public static Color AccentHi => Color.Lerp(_accent, Color.white, 0.24f);
        public static Color AccentA(float a) { var c = _accent; c.a = a; return c; }
        public static void SetAccent(Color c) { _accent = c; }
        public static Color WhiteA(float a) => new Color(1f, 1f, 1f, a);

        // ---------- 几何（CSS px；Canvas 1:1） ----------
        public const float WinW = 830f, WinH = 580f, WinRadius = 7f;
        public const float SideW = 190f, SidePadV = 14f, SidePadH = 10f;
        public const float TabH = 31f, TabRadius = 5f;
        // 侧栏底部用户条（CSS .userbar）：padding 10+10 + avatar 30 = 50
        public const float UserbarH = 50f, AvatarD = 30f, UserbarPadH = 8f, UserbarGap = 10f;
        public static readonly Color AvatarBg = Hex("#262B38");
        public const float TopbarH = 50f;
        public const float MainPadH = 12f;
        public const float ColGap = 12f, CardGap = 12f;

        public const float CardHeadH = 20f, CardRadius = 6f;
        public const float CardPadTop = 8f, CardPadH = 12f, CardPadBottom = 10f;

        public const float RowH = 34f, RowPadV = 5f;
        public const float WrH = 31f;
        public const float SwitchW = 30f, SwitchH = 17f, KnobD = 14f;
        public const float SliderH = 3f, SliderDotD = 11f;

        // ---- 准星预览台（对应 CSS .xh-stage）----
        public const float XhH = 132f;          // 台高
        public const float XhMt = 2f;           // 上间距
        public const float XhMb = 6f;           // 下间距
        public const float XhHorizonY = 28f;    // 地平线距底边
        public const float XhHorizonA = 0.075f; // 地平线中间亮度
        public const float XhOffFs = 12f;       // "准星未显示" 字号
        public static readonly Color XhBgTop    = Hex("#0C1119");
        public static readonly Color XhBgBottom = Hex("#090D13");
        public static readonly Color XhGlow     = new Color(44f / 255f, 58f / 255f, 78f / 255f, 0.55f);
        public static readonly Color XhOutline  = new Color(0f, 0f, 0f, 0.8f);
        public static readonly Color XhDefault  = Hex("#3DE08A");

        // ---- 锁卡提示条（对应 CSS .card .lock-note）----
        public const float FsLockNote  = 12.5f;
        public const float LockNotePadV = 8f;    // padding 8px 10px
        public const float LockNotePadH = 10f;
        public const float LockNoteMb   = 8f;    // margin-bottom
        public const float LockNoteLh   = 1.5f;  // line-height
        public const float LockNoteR    = 6f;    // border-radius
        public const float LockNoteBgA  = 0.08f; // accent 底透明度
        public const float LockNoteBdA  = 0.35f; // accent 边框透明度
        public const float ComboH = 24f, ComboMinW = 138f;
        public const float ActH = 24f;
        public const float GearSize = 18f;
        public const float DotSize = 12f;
        public const float SubTabH = 28f;

        public const float WrSliderW = 104f;
        public const float WrSliderValW = 42f;
        public const float WrComboH = 28f;
        public const float WrGap = 7f;
        public const float RowGap = 12f;

        // ---------- 字号 ----------
        public const float FsBrandName  = 19f;
        public const float FsBrandSub   = 10f;
        public const float FsGroupTitle = 12f;
        public const float FsTab        = 14f;
        public const float FsSubTab     = 13f;
        public const float FsCardHead   = 12f;
        public const float FsRow        = 13.5f;
        public const float FsWr         = 12.5f;
        public const float FsCombo      = 13f;
        public const float FsComboWr    = 12.5f;
        public const float FsSliderVal  = 11f;
        public const float FsAct        = 12f;
        public const float FsDesc       = 11.5f;
        public const float FsTip        = 11f;
        public const float FsToast      = 13f;

        // ---------- 动画时长（秒，未除 animScale） ----------
        public const float TWinIn     = 0.32f;
        public const float TPageIn    = 0.30f;
        public const float TTabBg     = 0.28f;
        public const float TTabFg     = 0.16f;
        public const float TSwitch    = 0.28f;
        public const float TSlider    = 0.22f;
        public const float TPopIn     = 0.16f;
        public const float THover     = 0.15f;
        public const float TComboPrev = 0.22f;

        // ---------- 辅助 ----------
        public static Color Hex(string h)
        {
            if (string.IsNullOrEmpty(h)) return Color.magenta;
            if (h[0] == '#') h = h.Substring(1);
            if (h.Length == 3)
                h = new string(new[] { h[0], h[0], h[1], h[1], h[2], h[2] });
            if (h.Length < 6) return Color.magenta;
            float r = System.Convert.ToInt32(h.Substring(0, 2), 16) / 255f;
            float g = System.Convert.ToInt32(h.Substring(2, 2), 16) / 255f;
            float b = System.Convert.ToInt32(h.Substring(4, 2), 16) / 255f;
            float a = h.Length >= 8 ? System.Convert.ToInt32(h.Substring(6, 2), 16) / 255f : 1f;
            return new Color(r, g, b, a);
        }

        public static bool TryHex(string h, out Color c)
        {
            c = Color.white;
            if (string.IsNullOrEmpty(h)) return false;
            if (h[0] != '#') return false;
            if (h.Length != 4 && h.Length != 7 && h.Length != 9) return false;
            try { c = Hex(h); return true; } catch { return false; }
        }
    }
}
