using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    public enum GearKind { Switch, Slider, Combo, Color, Multi }

    /// <summary>齿轮小面板里的一行（对应 HTML GEAR_SPECS 的条目）。</summary>
    public class GsGearItem
    {
        public string Label = "";
        public GearKind Kind = GearKind.Switch;
        public bool On = true;
        public float Min, Max, Val;
        public string Unit = "";
        public string[] Options;
        public int Index;
        public Color Col = Color.white;
        public Color Col2 = Color.white;
        public bool HasSecondColor;
        public bool HasSwitch;
        public bool[] Checked;
        public string Empty = "Off";
    }

    /// <summary>
    /// 齿轮小面板（对应 .gear-pop）：宽 238、行高 26、贴在齿轮右侧展开，
    /// 右边放不下翻到左侧，内容始终留在视口内。点面板外或再点齿轮关闭。
    /// </summary>
    public static class GsGearPanel
    {
        private const float PanelW = 238f;
        private const float RowH = 26f;
        private const float PadY = 6f;
        private const float ContentW = PanelW - 12f;   // 226

        private static GameObject _panel, _mask;
        private static RectTransform _anchor;

        // 面板里的勾选/开关在关闭再打开之间要记住（不然每次点开都回到 Spec 默认值）
        private static readonly Dictionary<string, bool> _swState = new Dictionary<string, bool>();
        private static readonly Dictionary<string, bool[]> _multiState = new Dictionary<string, bool[]>();

        public static void Close()
        {
            if (_panel != null) { Object.Destroy(_panel); _panel = null; }
            if (_mask != null) { Object.Destroy(_mask); _mask = null; }
            _anchor = null;
        }

        public static void Open(RectTransform anchor, string key)
        {
            if (anchor == null) return;
            bool sameAnchor = _anchor == anchor && _panel != null;
            Close();
            if (sameAnchor) return;      // 再点同一颗齿轮 = 收起

            var items = Spec(key);
            if (items == null) return;

            var canvas = anchor.GetComponentInParent<Canvas>();
            var mask = UiFactory.Image(canvas.transform, "GearMask", new Color(0, 0, 0, 0), true);
            UiFactory.Stretch(mask.gameObject);
            mask.gameObject.transform.SetAsLastSibling();
            UiFactory.Button(mask.gameObject, Close);
            _mask = mask.gameObject;

            float h = PadY * 2f + items.Length * RowH;
            // .gear-pop：底色 #0B0E15 + 1px 白 8% 边框 + 大投影（原来跟页面同色，看着像没背景）
            var panel = UiFactory.Round(canvas.transform, "GearPop", PreviewTheme.GearBorder, PreviewTheme.RGear, true);
            var pr = (RectTransform)panel.transform;
            pr.anchorMin = pr.anchorMax = new Vector2(0f, 1f);
            pr.pivot = new Vector2(0f, 1f);
            pr.sizeDelta = new Vector2(PanelW, h);

            for (int s = 3; s >= 1; s--)
            {
                var sh = UiFactory.Round(pr, "Shadow" + s, new Color(0f, 0f, 0f, 0.11f), PreviewTheme.RGear + s * 2f, false);
                UiFactory.SetRect((RectTransform)sh.transform, -s * 6f, -s * 7f, PanelW + s * 12f, h + s * 10f);
            }
            var popFill = UiFactory.Round(pr, "PopBg", PreviewTheme.GearBg, Mathf.Max(1f, PreviewTheme.RGear - 1f), false);
            UiFactory.SetRect((RectTransform)popFill.transform, 1f, 1f, PanelW - 2f, h - 2f);

            // 锚点右上角 → 右侧 6px 展开；右侧不够翻左侧；底部不够上移
            var c = new Vector3[4];
            anchor.GetWorldCorners(c);
            Vector2 topRight = RectTransformUtility.WorldToScreenPoint(null, c[2]);
            float x = topRight.x + 6f;
            float y = topRight.y;
            if (x + PanelW > Screen.width - 8f) x = topRight.x - anchor.rect.width - 6f - PanelW;
            if (x < 8f) x = 8f;
            if (y - h < 8f) y = 8f + h;
            UiFactory.PlaceScreenTopLeft(pr, canvas.transform, x, y);
            pr.SetAsLastSibling();
            panel.gameObject.transform.SetAsLastSibling();
            _panel = panel.gameObject;
            _anchor = anchor;
            GsAnim.PopIn(panel.gameObject);

            for (int i = 0; i < items.Length; i++)
            {
                BuildRow(pr, i, items[i], key);
            }
        }

        private static void BuildRow(RectTransform panel, int i, GsGearItem it, string gearKey)
        {
            var row = UiFactory.Panel(panel, "R" + i, 6f, PadY + i * RowH, ContentW, RowH);
            float labelW = 120f;
            UiFactory.Text(row, "L", GsI18n.T(it.Label), PreviewTheme.FsComboSm, PreviewTheme.Text,
                TextAlignmentOptions.Left, 0f, 0f, labelW, RowH);

            string stateKey = gearKey + "|" + it.Label;

            switch (it.Kind)
            {
                case GearKind.Switch:
                    if (_swState.TryGetValue(stateKey, out var sv)) it.On = sv;
                    GsControls.Switch(row, ContentW - PreviewTheme.SwitchW, (RowH - PreviewTheme.SwitchH) * 0.5f, it.On,
                        v => { _swState[stateKey] = v; GsSettings.RequestAutoSave(); });
                    break;

                case GearKind.Slider:
                    GsControls.Slider(row, ContentW - (90f + 7f + 38f), (RowH - 18f) * 0.5f, 90f, it.Min, it.Max, it.Val,
                        it.Unit, null, false, true, 38f);
                    break;

                case GearKind.Combo:
                    GsControls.Combo(row, ContentW - 112f, (RowH - PreviewTheme.ComboH) * 0.5f, 112f,
                        it.Options, it.Index, null);
                    break;

                case GearKind.Color:
                    if (it.HasSwitch)
                    {
                        if (_swState.TryGetValue(stateKey, out var cv)) it.On = cv;
                        GsControls.Switch(row, ContentW - PreviewTheme.SwitchW, (RowH - PreviewTheme.SwitchH) * 0.5f, it.On,
                            v => { _swState[stateKey] = v; GsSettings.RequestAutoSave(); });
                        GsControls.Dot(row, ContentW - PreviewTheme.SwitchW - 7f - PreviewTheme.DotCol,
                            (RowH - PreviewTheme.DotCol) * 0.5f, it.Col);
                    }
                    else if (it.HasSecondColor)
                    {
                        // 命中颜色：双色点（主色 + 次色）
                        GsControls.Dot(row, ContentW - PreviewTheme.DotCol, (RowH - PreviewTheme.DotCol) * 0.5f, it.Col2);
                        GsControls.Dot(row, ContentW - PreviewTheme.DotCol * 2f - 5f, (RowH - PreviewTheme.DotCol) * 0.5f, it.Col);
                    }
                    else
                    {
                        GsControls.Dot(row, ContentW - PreviewTheme.DotCol, (RowH - PreviewTheme.DotCol) * 0.5f, it.Col);
                    }
                    break;

                case GearKind.Multi:
                    float mw = 142f;
                    if (_multiState.TryGetValue(stateKey, out var st)) it.Checked = st;
                    var checkedArr = it.Checked;
                    GsControls.MultiAt(row, ContentW, 0f, RowH, mw, it.Options, checkedArr, it.Empty, arr =>
                    {
                        _multiState[stateKey] = arr;
                        GsSettings.RequestAutoSave();
                    });
                    break;
            }
        }

        // ---------------- GEAR_SPECS（逐条对齐 HTML）----------------
        private static GsGearItem[] Spec(string key)
        {
            switch (key)
            {
                case "zoom":
                    return new[]
                    {
                        Sw("Instant zoom", true),
                        Sw("Force viewmodel", true),
                        Sw("Force 2x scope", false),
                        Cmb("Scope mask", new[] { "Remove Mask", "Keep", "Fade" }, 0),
                    };
                case "third":
                    return new[]
                    {
                        Sl("Distance", 0f, 200f, 100f, "m"),
                        Sw("Ignore walls", false),
                    };
                case "fog":
                    return new[] { Sl("Density", 0f, 100f, 50f, "%") };
                case "bomb":
                    return new[]
                    {
                        Sl("Distance", 0f, 300f, 150f, "m"),
                        Sw("Ignore model occlusion", true),
                        Sw("Force in spectator", true),
                    };
                case "weapon":
                    return new[]
                    {
                        Sl("Distance", 0f, 200f, 80f, "m"),
                        Sw("Ignore model occlusion", true),
                        Sw("Force in spectator", true),
                    };
                case "nade":
                    return new[]
                    {
                        Sl("Distance", 0f, 120f, 50f, "m"),
                        Sw("Ignore model occlusion", true),
                        Sw("Force in spectator", true),
                    };
                case "hitmark":
                    // 命中标记 = 标记类（3D 标记 / 伤害标记 / 颜色 / 命中颜色）
                    return new[]
                    {
                        Col("3D marker", PreviewTheme.Hex("3DE08A"), true, true),
                        Col("Damage marker", PreviewTheme.Hex("4A9EFF"), true, true),
                        Col("Color", PreviewTheme.Hex("3DE08A"), false, false),
                        HitCol("Hit color", PreviewTheme.Hex("3DE08A"), PreviewTheme.Hex("4A9EFF")),
                    };
                case "hitsnd":
                    // 命中音效 = 三种命中音（爆头 / 身体命中 / 击杀）+ 音量
                    return new[]
                    {
                        Cmb("Headshot", new[] { "Wood", "Glass", "Metal", "Disabled" }, 0),
                        Cmb("Body hit", new[] { "Wood", "Glass", "Metal", "Disabled" }, 0),
                        Cmb("Kill sound", new[] { "Wood", "Glass", "Metal", "Disabled" }, 0),
                        Sl("Volume", 0f, 100f, 76f, "%"),
                    };
                case "bullet":
                    return new[]
                    {
                        Col("Impact color", PreviewTheme.Hex("3DE08A"), false, false),
                        Sl("Impact size", 1f, 12f, 4f, "px"),
                        Sl("Fade time", 1f, 30f, 8f, "s"),
                        Sw("Local only", false),
                    };
                case "nadepred":
                    return new[]
                    {
                        Multi("Frag grenades", new[] { "F-1", "RGD-5", "M67", "RGN", "RGO", "VOG-17", "VOG-25", "V40" }),
                        Multi("Smoke grenades", new[] { "M18", "RDG-2B" }),
                        Multi("Flash grenades", new[] { "M7290", "Zarya" }),
                        Col("Frag marker", PreviewTheme.Hex("E8C34A"), true, true),
                    };
                default:
                    return null;
            }
        }

        private static GsGearItem Sw(string label, bool on) =>
            new GsGearItem { Label = label, Kind = GearKind.Switch, On = on };

        private static GsGearItem Sl(string label, float min, float max, float val, string unit) =>
            new GsGearItem { Label = label, Kind = GearKind.Slider, Min = min, Max = max, Val = val, Unit = unit };

        private static GsGearItem Cmb(string label, string[] options, int index) =>
            new GsGearItem { Label = label, Kind = GearKind.Combo, Options = options, Index = index };

        private static GsGearItem Col(string label, Color c, bool hasSwitch, bool on) =>
            new GsGearItem { Label = label, Kind = GearKind.Color, Col = c, HasSwitch = hasSwitch, On = on };

        private static GsGearItem HitCol(string label, Color a, Color b) =>
            new GsGearItem { Label = label, Kind = GearKind.Color, Col = a, Col2 = b, HasSecondColor = true };

        private static GsGearItem Multi(string label, string[] options)
        {
            var st = new bool[options.Length];
            for (int i = 0; i < st.Length; i++) st[i] = true;   // 塔科夫投掷物默认全勾
            return new GsGearItem { Label = label, Kind = GearKind.Multi, Options = options, Checked = st };
        }
    }
}
