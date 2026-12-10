using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Gamesense.Ui;

/// <summary>
/// 读取并持有 theme.json 中的颜色 / 间距 / 圆角 / 动效参数。
/// 运行时一次性解析；改配置需重启游戏生效（IL2CPP 无热重载）。
/// </summary>
public sealed class ThemeConfig
{
    // ---- 窗口几何 ----
    public int WindowWidth { get; private set; } = 880;
    public int WindowHeight { get; private set; } = 700;
    public int SidebarWidth { get; private set; } = 240;
    public int WindowRadius { get; private set; } = 15;

    // ---- 颜色 ----
    public Color Bg { get; private set; }
    public Color SideBg { get; private set; }
    public Color CardBg { get; private set; }
    public Color FieldBg { get; private set; }
    public Color CardOutline { get; private set; }
    public Color PopupBorder { get; private set; }
    public Color Accent { get; private set; }
    public Color Button { get; private set; }
    public Color Link { get; private set; }
    public Color Text { get; private set; }
    public Color TextMuted { get; private set; }
    public Color TextDim { get; private set; }
    public Color TextSoft { get; private set; }
    public Color Caption { get; private set; }
    public Color SwitchOff { get; private set; }
    public Color KnobOff { get; private set; }
    public Color ProgressFill { get; private set; }

    // ---- 间距 ----
    public int SpaceXs { get; private set; } = 8;
    public int SpaceSm { get; private set; } = 12;
    public int SpaceMd { get; private set; } = 18;
    public int SpaceLg { get; private set; } = 20;
    public int GapSm { get; private set; } = 8;
    public int GapMd { get; private set; } = 16;
    public int GapLg { get; private set; } = 35;

    // ---- 圆角 ----
    public int RadiusCard { get; private set; } = 10;
    public int RadiusChild { get; private set; } = 8;
    public int RadiusFrame { get; private set; } = 6;
    public int RadiusPopup { get; private set; } = 5;
    public float CardBorder { get; private set; } = 1.5f;

    // ---- 动效 ----
    public float OpenDur { get; private set; } = 0.32f;
    public float ContentFadeDur { get; private set; } = 0.40f;
    public float ExitDur { get; private set; } = 0.28f;
    public float HoverDur { get; private set; } = 0.15f;
    public float ToggleDur { get; private set; } = 0.15f;
    public float PageDur { get; private set; } = 0.50f;
    public float Stagger { get; private set; } = 0.018f;

    public static ThemeConfig Load(string path)
    {
        var cfg = new ThemeConfig();
        try
        {
            if (!File.Exists(path))
            {
                Plugin.LogSource.LogWarning($"[Theme] theme.json 未找到，使用内置默认值：{path}");
                return cfg;
            }
            var json = JObject.Parse(File.ReadAllText(path));

            var win = json["window"];
            if (win != null)
            {
                cfg.WindowWidth = (int)win["width"]!;
                cfg.WindowHeight = (int)win["height"]!;
                cfg.SidebarWidth = (int)win["sidebar"]!;
                cfg.WindowRadius = (int)win["radius"]!;
            }

            var col = json["color"];
            if (col != null)
            {
                cfg.Bg = ParseColor((string)col["bg"]!, Color.black);
                cfg.SideBg = ParseColor((string)col["side"]!, cfg.Bg);
                cfg.CardBg = ParseColor((string)col["cardBg"]!, Color.black);
                cfg.FieldBg = ParseColor((string)col["fieldBg"]!, cfg.CardBg);
                cfg.CardOutline = ParseColor((string)col["cardOutline"]!, Color.black);
                cfg.PopupBorder = ParseColor((string)col["popupBorder"]!, cfg.CardOutline);
                cfg.Accent = ParseColor((string)col["accent"]!, new Color(0.32f, 0.49f, 0.99f));
                cfg.Button = ParseColor((string)col["button"]!, Color.blue);
                cfg.Link = ParseColor((string)col["link"]!, Color.gray);
                cfg.Text = ParseColor((string)col["text"]!, Color.white);
                cfg.TextMuted = ParseColor((string)col["textMuted"]!, Color.gray);
                cfg.TextDim = ParseColor((string)col["textDim"]!, Color.gray);
                cfg.TextSoft = ParseColor((string)col["textSoft"]!, Color.gray);
                cfg.Caption = ParseColor((string)col["caption"]!, Color.gray);
                cfg.SwitchOff = ParseColor((string)col["switchOff"]!, new Color(0.055f, 0.071f, 0.098f));
                cfg.KnobOff = ParseColor((string)col["knobOff"]!, new Color(0.498f, 0.529f, 0.557f));
                cfg.ProgressFill = ParseColor((string)col["progressFill"]!, cfg.Accent);
            }

            var space = json["space"];
            if (space != null)
            {
                cfg.SpaceXs = (int)space["xs"]!;
                cfg.SpaceSm = (int)space["sm"]!;
                cfg.SpaceMd = (int)space["md"]!;
                cfg.SpaceLg = (int)space["lg"]!;
                cfg.GapSm = (int)space["gapSm"]!;
                cfg.GapMd = (int)space["gapMd"]!;
                cfg.GapLg = (int)space["gapLg"]!;
            }

            var radius = json["radius"];
            if (radius != null)
            {
                cfg.RadiusCard = (int)radius["card"]!;
                cfg.RadiusChild = (int)radius["child"]!;
                cfg.RadiusFrame = (int)radius["frame"]!;
                cfg.RadiusPopup = (int)radius["popup"]!;
            }

            var border = json["border"];
            if (border != null) cfg.CardBorder = (float)border["card"]!;

            var motion = json["motion"];
            if (motion != null)
            {
                cfg.OpenDur = (float)motion["open"]!;
                cfg.ContentFadeDur = (float)motion["contentFade"]!;
                cfg.ExitDur = (float)motion["exit"]!;
                cfg.HoverDur = (float)motion["hover"]!;
                cfg.ToggleDur = (float)motion["toggle"]!;
                cfg.PageDur = (float)motion["page"]!;
                cfg.Stagger = (float)motion["stagger"]!;
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"[Theme] 解析 theme.json 失败，使用默认值：{ex.Message}");
        }
        return cfg;
    }

    /// <summary>#RRGGBB / #RRGGBBAA → Unity Color。解析失败回退 default。</summary>
    private static Color ParseColor(string hex, Color defaultColor)
    {
        if (string.IsNullOrWhiteSpace(hex)) return defaultColor;
        var h = hex.TrimStart('#');
        try
        {
            byte r = Convert.ToByte(h.Substring(0, 2), 16);
            byte g = Convert.ToByte(h.Substring(2, 2), 16);
            byte b = Convert.ToByte(h.Substring(4, 2), 16);
            byte a = h.Length >= 8 ? Convert.ToByte(h.Substring(6, 2), 16) : (byte)255;
            return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
        }
        catch
        {
            return defaultColor;
        }
    }
}
