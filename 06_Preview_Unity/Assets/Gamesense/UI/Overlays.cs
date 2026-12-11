using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 交互式 ESP 预览侧窗（对应 HTML .esp-side）：300×500，贴主菜单右侧 18px，
    /// 只在「透视绘制」页出现；设置浮窗打开时让位收起。
    /// </summary>
    public static class EspPreview
    {
        public const float PanelWidth = 300f;
        public const float Gap = 18f;

        private static RectTransform _rt;
        private static GameObject _go;
        private static bool _visible;
        private static GameObject _gearMenu, _gearMask, _manage;

        public static void Build(Transform canvas)
        {
            if (_go != null) Object.Destroy(_go);
            var border = UiFactory.Round(canvas, "EspSide", new Color(1f, 1f, 1f, 0.10f), 7f, true);
            _rt = (RectTransform)border.transform;
            _rt.anchorMin = _rt.anchorMax = new Vector2(0.5f, 0.5f);
            _rt.pivot = new Vector2(0f, 1f);
            _rt.sizeDelta = new Vector2(PanelWidth, 500f);
            _go = border.gameObject;

            var inner = UiFactory.Round(border.transform, "Bg", PreviewTheme.Hex("0A0C12"), 6.5f, false);
            UiFactory.SetRect((RectTransform)inner.transform, 1f, 1f, 298f, 498f);

            // ---- .esp-bar 40px：⚙ 26×26 radius 4 → 标题靠右 → ? 空心圆 14 ----
            var gearBg = UiFactory.Round(border.transform, "GearBg", PreviewTheme.WhiteA(0f), 4f, true);
            UiFactory.SetRect((RectTransform)gearBg.transform, 9f, 7f, 26f, 26f);
            var gear = UiFactory.Text(gearBg.transform, "Gear", "⚙", 13.5f, PreviewTheme.WhiteA(0.78f),
                TextAlignmentOptions.Center, 0f, 0f, 26f, 26f);
            UiFactory.Button(gearBg.gameObject, ToggleGearMenu);
            GsHover.Attach(gearBg, PreviewTheme.WhiteA(0f), PreviewTheme.WhiteA(0.07f), gear,
                PreviewTheme.WhiteA(0.78f), PreviewTheme.Text, PreviewTheme.DurFast);

            UiFactory.Text(border.transform, "Title", GsI18n.T("Interactive ESP Preview"), 13f,
                PreviewTheme.Text, TextAlignmentOptions.Right, 0f, 0f, 259f, 40f);

            var qRing = UiFactory.RoundExact(border.transform, "QRing", PreviewTheme.WhiteA(0.55f), 7f, 14f, 14f);
            UiFactory.SetRect((RectTransform)qRing.transform, 274f, 13f, 14f, 14f);
            var qFill = UiFactory.RoundExact(qRing.transform, "QFill", PreviewTheme.Hex("0A0C12"), 6f, 12f, 12f);
            UiFactory.SetRect((RectTransform)qFill.transform, 1f, 1f, 12f, 12f);
            UiFactory.Text(qRing.transform, "Q", "?", 9f, PreviewTheme.Text,
                TextAlignmentOptions.Center, 0f, 0f, 14f, 14f);
            UiFactory.Button(qRing.gameObject, ToggleHelp);
            GsHover.Attach(qFill, PreviewTheme.Hex("0A0C12"), PreviewTheme.WhiteA(0.16f), null,
                Color.white, Color.white, PreviewTheme.DurFast);
            UiFactory.Line(border.transform, "BarSep", PreviewTheme.Divider, 0f, 40f, 298f);

            // ---- 预览舞台（HTML: radial-gradient(125% 72% at 50% 40%, #0E121A → #080A0F 58% → #05070B)）----
            var stage = UiFactory.Panel(border.transform, "Stage", 0f, 40f, 298f, 418f);
            stage.gameObject.AddComponent<RectMask2D>();      // 立绘/投影超出舞台就裁掉（HTML .esp-side overflow:hidden）
            var stageBg = UiFactory.Image(stage, "Bg", Color.white, false);
            stageBg.sprite = UiFactory.GetRadial(298, 418, PreviewTheme.Hex("0E121A"), PreviewTheme.Hex("080A0F"),
                PreviewTheme.Hex("05070B"), 0.5f, 0.4f, 298f * 1.25f, 418f * 0.72f);
            stageBg.type = Image.Type.Simple;
            UiFactory.Stretch(stageBg.gameObject);

            var model = Resources.Load<Sprite>("Icons/esp_model");
            if (model == null)
            {
                var tex = Resources.Load<Texture2D>("Icons/esp_model");
                if (tex != null)
                    model = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            if (model != null)
            {
                // HTML: .esp-stage img{width:236px;height:auto;margin-bottom:12px} + 底部对齐
                float sw = 236f;
                float sh = sw * model.rect.height / Mathf.Max(1f, model.rect.width);   // 250×383 → 236×361.5
                float sx = (298f - sw) * 0.5f;
                float sy = 418f - 12f - sh;

                // drop-shadow(0 20px 28px rgba(0,0,0,.6))：脚下一团柔和黑影
                var shadow = UiFactory.Image(stage, "ModelShadow", Color.white, false);
                shadow.sprite = UiFactory.GetRadial(220, 76, new Color(0f, 0f, 0f, 0.60f),
                    new Color(0f, 0f, 0f, 0.26f), new Color(0f, 0f, 0f, 0f), 0.5f, 0.5f, 110f, 38f);
                shadow.type = Image.Type.Simple;
                UiFactory.SetRect((RectTransform)shadow.transform, sx - 20f, 418f - 54f, 220f, 76f);

                var img = UiFactory.Panel(stage, "Model", sx, sy, sw, sh);
                var im = UiFactory.Image(img, "Sprite", Color.white, false);
                im.sprite = model;
                im.type = Image.Type.Simple;
                im.preserveAspect = false;      // 已经按 236 宽算好高，拉伸会糊
                UiFactory.Stretch(im.gameObject);
            }
            else
            {
                UiFactory.Text(stage, "Placeholder", "ESP PREVIEW", 14f, new Color(1f, 1f, 1f, 0.10f),
                    TextAlignmentOptions.Center, 0f, 0f, 298f, 418f);
            }

            // ---- 底部 管理元素（HTML .esp-foot：42 高、12.5px 白 .84、hover 白底 .035）----
            var footBg = UiFactory.Image(border.transform, "FootBg", PreviewTheme.WhiteA(0f), true);
            UiFactory.SetRect((RectTransform)footBg.transform, 0f, 458f, 298f, 42f);
            var foot = UiFactory.Text(footBg.transform, "Foot", GsI18n.T("Manage elements"), 12.5f,
                PreviewTheme.WhiteA(0.84f), TextAlignmentOptions.Center, 0f, 0f, 298f, 42f);
            UiFactory.Button(footBg.gameObject, ToggleManage);
            GsHover.Attach(footBg, PreviewTheme.WhiteA(0f), PreviewTheme.WhiteA(0.035f), foot,
                PreviewTheme.WhiteA(0.84f), PreviewTheme.Text, PreviewTheme.DurFast);
            UiFactory.Line(border.transform, "FootSep", PreviewTheme.WhiteA(0.04f), 0f, 458f, 298f);

            _visible = false;
            _go.SetActive(false);
            Place();
        }

        public static void SetVisible(bool v)
        {
            if (_go == null) return;
            _visible = v;
            _go.SetActive(v);
            if (v) Place();
            else { CloseGearMenu(); CloseManage(); CloseHelp(); }
        }

        /// <summary>主菜单被拖动后带着侧窗一起走。</summary>
        public static void Reposition()
        {
            if (_visible) Place();
        }

        private static void Place()
        {
            if (_rt == null || PreviewBootstrap.Window == null) return;
            var win = PreviewBootstrap.Window;
            var wr = win.rect;
            Vector2 rightTop = win.anchoredPosition + new Vector2(wr.width * 0.5f, wr.height * 0.5f);
            _rt.anchoredPosition = rightTop + new Vector2(Gap, -30f);
        }

        // ---- 齿轮下拉：5 个开关 ----
        private static void ToggleGearMenu()
        {
            if (_gearMenu != null) { CloseGearMenu(); return; }
            // 侧窗内三个浮层互斥（HTML closeEspLayers）
            CloseManage();
            CloseHelp();
            var canvas = _rt.GetComponentInParent<Canvas>();
            var mask = UiFactory.Image(canvas.transform, "EspGearMask", new Color(0, 0, 0, 0), true);
            UiFactory.Stretch(mask.gameObject);
            UiFactory.Button(mask.gameObject, CloseGearMenu);
            _gearMask = mask.gameObject;

            var items = new[]
            {
                "Element animation", "Dormant animation", "Death animation",
                "Dormant interpolation", "Global DPI scale"
            };
            // HTML .esp-pop：left/right 9px、top 44px、padding 4、行高 38、字号 12.5
            float h = 8f + items.Length * 38f;
            var panel = UiFactory.Round(canvas.transform, "EspGearMenu", PreviewTheme.GearBorder, PreviewTheme.RGear, true);
            var pr = (RectTransform)panel.transform;
            pr.anchorMin = pr.anchorMax = new Vector2(0f, 1f);
            pr.pivot = new Vector2(0f, 1f);
            pr.sizeDelta = new Vector2(280f, h);
            pr.anchoredPosition = _rt.anchoredPosition + new Vector2(9f, -44f);
            var fill = UiFactory.Round(pr, "PopBg", PreviewTheme.GearBg, Mathf.Max(1f, PreviewTheme.RGear - 1f), false);
            UiFactory.SetRect((RectTransform)fill.transform, 1f, 1f, 278f, h - 2f);
            _gearMenu = panel.gameObject;
            GsAnim.DropIn(panel.gameObject);

            for (int i = 0; i < items.Length; i++)
            {
                var row = UiFactory.Panel(pr, "R" + i, 4f, 4f + i * 38f, 272f, 38f);
                var rowBg = UiFactory.Round(row, "Bg", PreviewTheme.WhiteA(0f), 4f, true);
                UiFactory.Stretch(rowBg.gameObject);
                GsHover.Attach(rowBg, PreviewTheme.WhiteA(0f), PreviewTheme.WhiteA(0.04f));
                UiFactory.Text(row, "L", GsI18n.T(items[i]), 12.5f, PreviewTheme.WhiteA(0.90f),
                    TextAlignmentOptions.Left, 10f, 0f, 200f, 38f);
                GsControls.Switch(row, 272f - 10f - PreviewTheme.SwitchW, 10.5f, true);
            }
        }

        private static void CloseGearMenu()
        {
            if (_gearMenu != null) { Object.Destroy(_gearMenu); _gearMenu = null; }
            if (_gearMask != null) { Object.Destroy(_gearMask); _gearMask = null; }
        }

        // ---- 预览帮助浮卡（HTML .esp-tip：right 9px / top 44px / 宽 238）----
        private static GameObject _helpCard;

        private static void ToggleHelp()
        {
            if (_helpCard != null) { CloseHelp(); return; }
            CloseGearMenu();
            CloseManage();
            var canvas = _rt.GetComponentInParent<Canvas>();
            var card = UiFactory.Round(canvas.transform, "EspTip", PreviewTheme.GearBorder, 6f, true);
            var pr = (RectTransform)card.transform;
            pr.anchorMin = pr.anchorMax = new Vector2(0f, 1f);
            pr.pivot = new Vector2(0f, 1f);
            pr.sizeDelta = new Vector2(238f, 96f);
            pr.anchoredPosition = _rt.anchoredPosition + new Vector2(300f - 9f - 238f, -44f);
            var fill = UiFactory.Round(pr, "PopBg", PreviewTheme.GearBg, 5f, false);
            UiFactory.SetRect((RectTransform)fill.transform, 1f, 1f, 236f, 94f);

            UiFactory.Text(pr, "T", GsI18n.T("Preview help"), 12f, PreviewTheme.Text,
                TextAlignmentOptions.Left, 12f, 10f, 214f, 20f);
            string body = GsI18n.T("· Hold M1 to move elements") + "\n" + GsI18n.T("· Wheel to resize");
            UiFactory.Text(pr, "L", body, 11.5f, new Color(1f, 1f, 1f, 0.60f),
                TextAlignmentOptions.TopLeft, 12f, 34f, 214f, 54f);
            _helpCard = card.gameObject;
            GsAnim.DropIn(card.gameObject);
        }

        private static void CloseHelp()
        {
            if (_helpCard != null) { Object.Destroy(_helpCard); _helpCard = null; }
        }

        // ---- 管理元素：底部升起的三组可点标签（对齐 HTML .esp-manage）----
        private static readonly string[][] _manageGroups =
        {
            new[] { "Main", "Box", "Name", "Health", "Health bar", "Ammo", "Skeleton" },
            new[] { "Markers", "Armor", "Blind", "Scoped", "Reload", "Carrying bomb", "Hostage", "Defusing", "Pin pulled", "Delay", "Money" },
            new[] { "Items", "Item name", "Icon", "Grenade", "Taser" },
        };

        private static readonly Dictionary<string, bool> _tagOn = new Dictionary<string, bool>();

        private static bool TagOn(string k) => !_tagOn.TryGetValue(k, out var v) || v;

        private static float TextW(string s, float size)
        {
            float w = 0f;
            for (int i = 0; i < s.Length; i++) w += s[i] < 128 ? size * 0.55f : size;
            return w;
        }

        private static void ToggleManage()
        {
            if (_manage != null) { CloseManage(); return; }
            var canvas = _rt.GetComponentInParent<Canvas>();

            const float W = 300f, padX = 12f, headH = 34f, tagH = 20f, gapX = 12f, gapY = 6f;
            float contentW = W - padX * 2f;

            // 先按字号量宽、算行数，才能定面板高度
            var lines = new List<List<(string label, string key, float w)>>();
            var groupLine = new List<int>();      // 每组起始行
            for (int g = 0; g < _manageGroups.Length; g++)
            {
                groupLine.Add(lines.Count);
                var row = new List<(string, string, float)>();
                float x = 0f;
                for (int i = 1; i < _manageGroups[g].Length; i++)
                {
                    string key = _manageGroups[g][i];
                    string label = GsI18n.T(key);
                    float w = TextW(label, 12f);
                    if (x > 0f && x + w > contentW)
                    {
                        lines.Add(row);
                        row = new List<(string, string, float)>();
                        x = 0f;
                    }
                    row.Add((label, key, w));
                    x += w + gapX;
                }
                if (row.Count > 0) lines.Add(row);
            }

            float h = headH + 14f;
            for (int g = 0; g < _manageGroups.Length; g++) h += 10f + 18f + 6f;
            h += lines.Count * (tagH + gapY);

            // 贴侧窗底部整宽：底色 #0B0E15 + 顶部 1px 白 7% + 向上投影
            var panel = UiFactory.Round(canvas.transform, "EspManage", PreviewTheme.ManageBg, PreviewTheme.RGear, true);
            var pr = (RectTransform)panel.transform;
            pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f);
            pr.pivot = new Vector2(0f, 1f);
            pr.sizeDelta = new Vector2(W, h);
            float sideH = _rt.sizeDelta.y;
            pr.anchoredPosition = _rt.anchoredPosition + new Vector2(0f, -(sideH - h));
            _manage = panel.gameObject;

            for (int s = 3; s >= 1; s--)
            {
                var sh = UiFactory.Round(pr, "Shadow" + s, new Color(0f, 0f, 0f, 0.12f), PreviewTheme.RGear + s * 2f, false);
                UiFactory.SetRect((RectTransform)sh.transform, -s * 8f, -s * 9f, W + s * 16f, h + s * 12f);
            }
            UiFactory.Line(pr, "TopLine", new Color(1f, 1f, 1f, 0.07f), 0f, 0f, W);

            // 头部：管理元素 + ✕
            UiFactory.Text(pr, "Head", GsI18n.T("Manage elements"), 12.5f, PreviewTheme.Text,
                TextAlignmentOptions.Left, padX, 0f, 200f, headH);
            var x0 = UiFactory.Text(pr, "X", "✕", 11f, new Color(1f, 1f, 1f, 0.55f),
                TextAlignmentOptions.Center, W - padX - 22f, 0f, 22f, headH);
            UiFactory.Hit(pr, "XHit", W - padX - 26f, 0f, 26f, headH, CloseManage);
            _ = x0;

            // 三组：组标题（白 40%）+ 可点标签（开 90% / 关 28%）
            float y = headH;
            int lineIdx = 0;
            for (int g = 0; g < _manageGroups.Length; g++)
            {
                y += 10f;
                UiFactory.Text(pr, "G" + g, GsI18n.T(_manageGroups[g][0]), 11.5f,
                    new Color(1f, 1f, 1f, 0.40f), TextAlignmentOptions.Left, padX, y, contentW, 18f);
                y += 18f + 6f;

                int last = g + 1 < _manageGroups.Length ? groupLine[g + 1] : lines.Count;
                for (int l = groupLine[g]; l < last; l++)
                {
                    float x = 0f;
                    for (int t = 0; t < lines[l].Count; t++)
                    {
                        var (label, key, w) = lines[l][t];
                        var txt = UiFactory.Text(pr, "T" + g + "_" + l + "_" + t, label, 12f,
                            TagOn(key) ? new Color(1f, 1f, 1f, 0.90f) : new Color(1f, 1f, 1f, 0.28f),
                            TextAlignmentOptions.Left, padX + x, y, w + 4f, tagH);
                        string k2 = key;
                        TMP_Text tt = txt;
                        UiFactory.Hit(pr, "TH" + g + "_" + l + "_" + t, padX + x - 2f, y, w + 6f, tagH, () =>
                        {
                            bool now = !TagOn(k2);
                            _tagOn[k2] = now;
                            tt.color = now ? new Color(1f, 1f, 1f, 0.90f) : new Color(1f, 1f, 1f, 0.28f);
                        });
                        x += w + gapX;
                    }
                    y += tagH + gapY;
                    lineIdx++;
                }
            }

            GsAnim.SlideUp(panel.gameObject, 16f);
        }

        private static void CloseManage()
        {
            if (_manage != null) { Object.Destroy(_manage); _manage = null; }
        }
    }

    /// <summary>配置文件页（对应 HTML #configsPage）：我的物品 + 配置行 + 底部 市场/最近删除。</summary>
    public static class ConfigPage
    {
        private const float RowH = 64f;
        private static readonly string[][] Items =
        {
            new[] { "Default", "1.0", "2026.12.11 20:14" },
            new[] { "Tarkov · Legit", "1.0", "2026.12.10 09:42" },
            new[] { "Tarkov · Rage", "1.0", "2026.12.09 22:08" }
        };

        public static GameObject Build(RectTransform host)
        {
            var page = UiFactory.Panel(host, "ConfigsPage", 0f, 0f, MainContent.PageW, MainContent.PageH);
            float pw = MainContent.PageW;

            // .cfg-head：— 我的物品（12.5px text_disabled，padding 2 2 12）
            UiFactory.Text(page, "Dash", "—", 11f, PreviewTheme.Accent, TextAlignmentOptions.Left,
                2f, 6f, 12f, 16f);
            UiFactory.Text(page, "Head", GsI18n.T("My Items"), 12.5f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Left, 17f, 4f, 300f, 18f);

            // .cfg-list：列，gap 8；.cfg-item padding 12 14 + radius 6 + 1px 白 .03
            float y = 34f;
            for (int i = 0; i < Items.Length; i++)
            {
                string name = Items[i][0], tag = Items[i][1], meta = Items[i][2];
                var inner = UiFactory.Bordered(page, "Item" + i, PreviewTheme.Hex("0A0D13"),
                    PreviewTheme.WhiteA(0.03f), 6f, 1f, 0f, y, pw, RowH);
                var outer = inner.parent.GetComponent<Image>();
                GsHover.Attach(outer, PreviewTheme.Hex("0A0D13"), PreviewTheme.Hex("0D1119"));

                // 名称 14.5 / 600 + tag（10.5px accent，1px accent .40 边）
                var nm = UiFactory.Ellipsis(inner, "Name", GsI18n.T(name), 14.5f, PreviewTheme.Text,
                    TextAlignmentOptions.Left, 14f, 11f, 210f, 20f);
                nm.fontStyle = FontStyles.Bold;

                var tagInner = UiFactory.Bordered(inner, "Tag", PreviewTheme.AccentA(0.10f),
                    PreviewTheme.AccentA(0.40f), 3f, 1f, 230f, 13f, 30f, 15f);
                UiFactory.Text(tagInner, "T", tag, 10.5f, PreviewTheme.Accent,
                    TextAlignmentOptions.Center, 0f, 0f, 28f, 13f);

                // meta：k（accent .82）+ 值
                UiFactory.Text(inner, "Mk", GsI18n.T("Last Modified"), 11.5f, PreviewTheme.AccentA(0.82f),
                    TextAlignmentOptions.Left, 14f, 37f, 64f, 16f);
                UiFactory.Text(inner, "Mv", meta, 11.5f, PreviewTheme.WhiteA(0.40f),
                    TextAlignmentOptions.Left, 76f, 37f, 150f, 16f);

                // 行尾：··· 28×26 + 加载（accent）+ 保存（ghost）
                var moreBg = UiFactory.Round(inner, "MoreBg", PreviewTheme.WhiteA(0f), 4f, true);
                UiFactory.SetRect((RectTransform)moreBg.transform, pw - 28f - 14f - 70f - 10f - 70f - 10f - 2f,
                    (RowH - 26f) * 0.5f, 28f, 26f);
                for (int d = -1; d <= 1; d++)
                {
                    var dot = UiFactory.RoundExact(moreBg.transform, "D" + d, PreviewTheme.TextDisabled, 1.5f, 3f, 3f);
                    UiFactory.SetRect((RectTransform)dot.transform, 12.5f + d * 7f, 11.5f, 3f, 3f);
                }
                UiFactory.Button(moreBg.gameObject, () => GsToast.Show(GsI18n.T(name)));

                var load = UiFactory.Round(inner, "Load", PreviewTheme.Accent, 4f, true);
                UiFactory.SetRect((RectTransform)load.transform, pw - 14f - 70f - 10f - 70f, (RowH - 30f) * 0.5f, 70f, 30f);
                UiFactory.Text(load.transform, "T", GsI18n.T("Load"), 12.5f, PreviewTheme.Text,
                    TextAlignmentOptions.Center, 0f, 0f, 70f, 30f);
                UiFactory.Button(load.gameObject, () => GsToast.Show(GsI18n.T("Load") + " " + GsI18n.T(name)));

                var saveInner = UiFactory.Bordered(inner, "SaveBtn", new Color(0, 0, 0, 0),
                    PreviewTheme.AccentA(0.55f), 4f, 1f, pw - 14f - 70f, (RowH - 30f) * 0.5f, 70f, 30f);
                UiFactory.Text(saveInner, "T", GsI18n.T("Save"), 12.5f, PreviewTheme.Accent,
                    TextAlignmentOptions.Center, 0f, 0f, 68f, 28f);
                UiFactory.Button(saveInner.gameObject, () => GsToast.Show(GsI18n.T("Save") + " ✓"));

                y += RowH + 8f;
            }

            // .cfg-foot：居中 gap 30，市场 / 最近删除
            float fy = Mathf.Max(y + 8f, MainContent.PageH - 34f);
            var footL = UiFactory.Text(page, "Market", GsI18n.T("Market"), 12.5f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Right, pw * 0.5f - 110f, fy, 100f, 22f);
            UiFactory.Hit(page, "MarketHit", pw * 0.5f - 112f, fy, 104f, 22f, () => GsToast.Show(GsI18n.T("Market")));
            var footR = UiFactory.Text(page, "Trash", GsI18n.T("Recently deleted"), 12.5f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Left, pw * 0.5f + 10f, fy, 140f, 22f);
            UiFactory.Hit(page, "TrashHit", pw * 0.5f + 8f, fy, 144f, 22f, () => GsToast.Show(GsI18n.T("Recently deleted")));
            foreach (var t in new[] { footL, footR })
                t.gameObject.AddComponent<GsHoverText>().Target = t;

            return page.gameObject;
        }
    }
}
