using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 九个分页的内容：结构与行顺序逐条对齐 05_UI_Preview/index.html。
    /// 页面宽 616（= 830 - 侧栏190 - 主区左右 padding 12×2），高 508（= 580 - 顶栏50 - 10 - 12）。
    /// 普通页卡片宽 616、行高 34；世界页两列各 301、行高 31。
    /// </summary>
    public static class MainContent
    {
        public const float PageW = 616f;
        public const float PageH = 506f;

        private static readonly Color HalfWhite = new Color(1f, 1f, 1f, 0.5f);

        public static Dictionary<string, GameObject> Build(Transform host)
        {
            var pages = new Dictionary<string, GameObject>
            {
                ["players"] = BuildPlayers(host),
                ["loot"] = BuildLoot(host),
                ["combat"] = BuildCombat(host),
                ["map"] = BuildMap(host),
                ["world"] = BuildWorld(host),
                ["crosshair"] = BuildEmpty(host, "crosshair", "CROSSHAIR"),
                ["trader"] = BuildEmpty(host, "trader", "TRADER"),
                ["misc"] = BuildEmpty(host, "misc", "MISC"),
            };
            return pages;
        }

        // ---------------- 滚动页骨架 ----------------
        private static RectTransform ScrollPage(Transform host, string key)
        {
            var view = UiFactory.Panel(host, "Page_" + key, 0f, 0f, PageW, PageH);
            var bg = view.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0f);
            bg.raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();

            var content = UiFactory.Panel(view, "Content", 0f, 0f, PageW, PageH);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.viewport = view;
            sr.content = content;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 36f;
            sr.inertia = false;
            AttachScrollbar(view, sr);
            return content;
        }

        /// <summary>
        /// 右侧 5px 细滚动条（对应 .scroll-area::-webkit-scrollbar 的 accent .38 圆头条）。
        /// 内容不超出时自动隐藏（ScrollRect.AutoHide）。
        /// </summary>
        private static void AttachScrollbar(RectTransform view, ScrollRect sr)
        {
            const float sw = 5f;
            var barRt = UiFactory.Panel(view, "Scrollbar", view.sizeDelta.x - sw, 0f, sw, view.sizeDelta.y);
            var barBg = barRt.gameObject.AddComponent<Image>();
            barBg.color = new Color(0f, 0f, 0f, 0f);
            var area = UiFactory.Panel(barRt, "SlidingArea", 0f, 0f, sw, view.sizeDelta.y);
            var handle = UiFactory.Image(area, "Handle", PreviewTheme.AccentA(0.38f), true);
            UiFactory.Stretch(handle.gameObject);

            var sb = barRt.gameObject.AddComponent<Scrollbar>();
            sb.handleRect = (RectTransform)handle.transform;
            sb.targetGraphic = handle;
            sb.direction = Scrollbar.Direction.BottomToTop;
            sb.size = 0.4f;

            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private static float Finish(RectTransform content, float usedH)
        {
            content.sizeDelta = new Vector2(0f, Mathf.Max(usedH, PageH));
            return usedH;
        }

        private static float H(RectTransform card) => card.sizeDelta.y;

        // ---------------- 两列网格（照 CSS .page-panel.active 的 grid 两列 + gap 12）----------------
        public const float ColW = (PageW - 12f) * 0.5f;   // 302
        public const float ColGap = 12f;

        /// <summary>
        /// row-major 两列布局：卡片按 左→右、左→右 的顺序落位，
        /// 每一行结束后两列游标对齐到较高那张卡片的底边（和 CSS grid 的行高行为一致）。
        /// </summary>
        private class Grid2
        {
            private readonly RectTransform _host;
            private readonly float _rowH;
            private float _yL, _yR;
            private bool _nextLeft = true;

            public Grid2(RectTransform host, float rowH) { _host = host; _rowH = rowH; }

            public RectTransform Add(string title, int rows, out RectTransform body)
            {
                bool left = _nextLeft;
                float x = left ? 0f : ColW + ColGap;
                float y = left ? _yL : _yR;
                var card = GsControls.Card(_host, title, x, y, ColW, rows, _rowH, out body);

                float bottom = y + card.sizeDelta.y + PreviewTheme.CardGapY;
                if (left) _yL = bottom; else _yR = bottom;

                if (!left)
                {
                    // 一行结束：两列推平到同一高度，下一行从这条线开始
                    float line = Mathf.Max(_yL, _yR);
                    _yL = line;
                    _yR = line;
                }
                _nextLeft = !left;
                return card;
            }

            /// <summary>页内容总高（两列取高者，最后一张卡不留 gap）。</summary>
            public float Total => Mathf.Max(_yL, _yR) - PreviewTheme.CardGapY;
        }

        private static float B(RectTransform body) => body.sizeDelta.x;   // 卡片内容宽（列宽 - 左右 12）

        // ---------------- ESP 页 ----------------
        private static GameObject BuildPlayers(Transform host)
        {
            var content = ScrollPage(host, "players");
            var g = new Grid2(content, GsControls.RowH);

            // ESP · MAIN
            RectTransform b1;
            g.Add("ESP · MAIN", 4, out b1);
            ToggleRow(b1, 0, "Enable ESP", true);
            ToggleRow(b1, 1, "Visible Only", false);
            ComboRow(b1, 2, "Faction Filter", new[] { "All", "PMC", "Scav", "Boss" }, 0, 138f);
            SliderRow(b1, 3, "Render Distance", 20f, 500f, 200f, "m");

            // ESP · BOX
            RectTransform b2;
            g.Add("ESP · BOX", 5, out b2);
            ComboRow(b2, 0, "Box Style", new[] { "Off", "2D Box", "3D Box", "Corner" }, 1, 130f);
            ComboRow(b2, 1, "Box Color", new[] { "Red", "Blue", "Green", "Purple", "Orange" }, 1, 130f);
            ToggleRow(b2, 2, "Filled Box", false);
            SliderRow(b2, 3, "Fill Opacity", 0f, 100f, 18f, "%");
            SliderRow(b2, 4, "Outline Thickness", 1f, 4f, 1f, "");

            // ESP · SKELETON
            RectTransform b3;
            g.Add("ESP · SKELETON", 3, out b3);
            ToggleRow(b3, 0, "Bone Skeleton", false);
            ToggleRow(b3, 1, "Head Circle", false);
            ToggleRow(b3, 2, "Snapline", false);

            // ESP · INFO
            RectTransform b4;
            g.Add("ESP · INFO", 6, out b4);
            ToggleRow(b4, 0, "Name / Role Tag", false);
            ToggleRow(b4, 1, "Weapon / Holding", false);
            ToggleRow(b4, 2, "Distance Label", true);
            ToggleRow(b4, 3, "Health Bar", true);
            ToggleRow(b4, 4, "Armor / Gear", false);
            SliderRow(b4, 5, "Text Size", 8f, 20f, 12f, "");

            // ESP · CHAMS
            RectTransform b5;
            g.Add("ESP · CHAMS", 3, out b5);
            ToggleRow(b5, 0, "Character Outline", true);
            ToggleRow(b5, 1, "Outline Glow", false);
            ToggleRow(b5, 2, "Off-screen Arrows", false);

            Finish(content, g.Total);
            return content.parent.gameObject;
        }

        // ---------------- 物资页 ----------------
        private static GameObject BuildLoot(Transform host)
        {
            var content = ScrollPage(host, "loot");
            var g = new Grid2(content, GsControls.RowH);

            RectTransform b;
            g.Add("LOOT", 7, out b);
            ToggleRow(b, 0, "Loot ESP", true);
            ToggleRow(b, 1, "Item Value Tint", true);
            ToggleRow(b, 2, "Hidden Stash Marker", false);
            ToggleRow(b, 3, "Backpack Marker", false);
            ToggleRow(b, 4, "Corpse Marker", false);
            // 物资过滤：多选，勾 Keys + Valuables
            var st = new[] { true, true, false, false, false };
            float full = B(b);
            var row5 = GsControls.Row(b, 5, full, GsControls.RowH, true);
            GsControls.RowLabel(row5, "Loot Filter", full - 160f - 12f, GsControls.RowH, null, true);
            GsControls.MultiAt(row5, full, 0f, GsControls.RowH, 160f,
                new[] { "Keys", "Valuables", "Medical", "Ammo", "Gear" }, st, "Off", null);
            SliderRow(b, 6, "Min Item Value", 0f, 50000f, 5000f, "");

            Finish(content, g.Total);
            return content.parent.gameObject;
        }

        // ---------------- 战斗页（演技 / 暴力 两个子页）----------------
        private static GameObject BuildCombat(Transform host)
        {
            var content = ScrollPage(host, "combat");
            const float noteH = 36f;      // .lock-note：padding 8 10 + 12.5px 单行 + 1px 描边
            const float noteGap = 8f;     // margin-bottom:8px
            float y = 0f;

            // 子页签（照 CSS .subtabs / .subtab：gap 2、padding 0 2 8、底部分隔线、选中是 accent 14% 底 + 2px 下划线）
            var tabs = UiFactory.Panel(content, "Subtabs", 0f, 0f, PageW, PreviewTheme.SubTabH + 9f);
            UiFactory.Line(tabs, "Sep", PreviewTheme.Divider, 2f, PreviewTheme.SubTabH + 8f, PageW - 4f);
            var lightBtn = SubTab(tabs, "Light", 2f, true);
            var rageBtn = SubTab(tabs, "Rage", 2f + PreviewTheme.SubTabW + 2f, false);
            y += PreviewTheme.SubTabH + 9f + 10f;

            // Light 子页：顶部 .lock-note（平时 display:none 不占位）+ 两列网格
            var light = UiFactory.Panel(content, "SubLight", 0f, y, PageW, 100f);
            // Bordered 返回的是**内层 fill**，外层那块带边框的底才是整条要显隐的对象，否则隐藏了内层还剩一整块实心边色
            var noteFill = UiFactory.Bordered(light, "LockNote", PreviewTheme.AccentA(0.08f),
                PreviewTheme.AccentA(0.35f), 6f, 1f, 0f, 0f, PageW, noteH);
            var note = (RectTransform)noteFill.parent;
            UiFactory.Ellipsis(noteFill, "Label",
                GsI18n.T("Rage is enabled — Light settings are locked. Turn off Rage options first."),
                12.5f, PreviewTheme.Accent, TextAlignmentOptions.Left, 10f, 0f, PageW - 21f, noteH);
            note.gameObject.SetActive(false);

            var lightBody = UiFactory.Panel(light, "LightBody", 0f, 0f, PageW, 100f);
            var gl = new Grid2(lightBody, GsControls.RowH);
            RectTransform lb1;
            var lc1 = gl.Add("AIMBOT · LEGIT", 9, out lb1);
            ToggleRow(lb1, 0, "Legit Aim", false);
            SliderRow(lb1, 1, "FOV Radius", 1f, 90f, 12f, "°");
            SliderRow(lb1, 2, "Aim Smooth", 1f, 50f, 25f, "");
            ComboRow(lb1, 3, "Target Bone", new[] { "Head", "Neck", "Chest", "Stomach" }, 0, 138f);
            ComboRow(lb1, 4, "Aim Key", new[] { "Right Mouse", "Left Mouse", "Left Alt", "Always" }, 0, 138f);
            ToggleRow(lb1, 5, "Triggerbot", false);
            SliderRow(lb1, 6, "Trigger Delay", 0f, 300f, 60f, "ms");
            ToggleRow(lb1, 7, "Humanize Jitter", false);
            ToggleRow(lb1, 8, "Visible Only", false);

            // COMBAT · LIGHT（lock-note 是独立横条，不占卡片里的行）
            RectTransform lb2;
            var lc2 = gl.Add("COMBAT · LIGHT", 4, out lb2);
            ToggleRow(lb2, 0, "No Recoil", true);
            ToggleRow(lb2, 1, "No Spread", false);
            ToggleRow(lb2, 2, "Quick Reload", false);
            ToggleRow(lb2, 3, "Malfunction Auto Fix", false);
            float ly = gl.Total;
            lightBody.sizeDelta = new Vector2(PageW, ly);
            var cgLight = lightBody.gameObject.AddComponent<CanvasGroup>();

            // Rage 子页
            var rage = UiFactory.Panel(content, "SubRage", 0f, y, PageW, 100f);
            var gr = new Grid2(rage, GsControls.RowH);
            RectTransform rb1;
            var rc1 = gr.Add("AIMBOT · RAGE", 11, out rb1);
            var rageAim = ToggleRow(rb1, 0, "Enable Aimbot", false);   // 只有它参与互斥锁定
            SliderRow(rb1, 1, "FOV Radius", 1f, 180f, 25f, "°");
            SliderRow(rb1, 2, "Aim Smooth", 1f, 20f, 6f, "");
            ComboRow(rb1, 3, "Target Bone", new[] { "Head", "Neck", "Chest", "Stomach", "Nearest" }, 0, 138f);
            ComboRow(rb1, 4, "Target Priority", new[] { "Crosshair", "Nearest", "Lowest HP", "Threat" }, 0, 138f);
            ComboRow(rb1, 5, "Aim Key", new[] { "Right Mouse", "Left Mouse", "Left Shift", "Always" }, 0, 138f);
            SliderRow(rb1, 6, "Max Distance", 10f, 500f, 150f, "m");
            ToggleRow(rb1, 7, "Visible Only", false);
            ToggleRow(rb1, 8, "Draw FOV Circle", false);
            ToggleRow(rb1, 9, "Movement Prediction", false);
            ToggleRow(rb1, 10, "Players Only (Ignore AI)", false);

            RectTransform rb2;
            var rc2 = gr.Add("COMBAT · RAGE", 4, out rb2);
            ToggleRow(rb2, 0, "Auto Fire Mode", false);
            ToggleRow(rb2, 1, "Continuous Heal", false);
            ToggleRow(rb2, 2, "Medical Enhance", false);
            ToggleRow(rb2, 3, "Interact Distance", false);
            float ry = gr.Total;
            rage.sizeDelta = new Vector2(PageW, ry);

            // 暴力 / 演技 互斥：只看「启用自瞄」（照 index.html 的 syncCombatLock）
            var lockComp = light.gameObject.AddComponent<GsCombatLock>();
            lockComp.Body = cgLight;
            lockComp.BodyRt = lightBody;
            lockComp.PageRt = light;
            lockComp.Note = note;
            lockComp.LightTab = lightBtn;
            lockComp.BodyH = ly;
            lockComp.NoteH = noteH + noteGap;
            lockComp.HeadTexts = new[] { HeadOf(lc1), HeadOf(lc2) };
            lockComp.RageAim = rageAim;
            if (rageAim != null) rageAim.Visual += _ => lockComp.Sync();
            lockComp.Sync();

            rage.gameObject.SetActive(false);
            float total = y + Mathf.Max(ly, ry);

            void Switch(bool lightOn)
            {
                light.gameObject.SetActive(lightOn);
                rage.gameObject.SetActive(!lightOn);
                lightBtn.SetOn(lightOn);
                rageBtn.SetOn(!lightOn);
                content.sizeDelta = new Vector2(0f, Mathf.Max(y + (lightOn ? ly : ry), PageH));
                content.anchoredPosition = Vector2.zero;
                // .subpage.active 的 pageIn 入场
                GsAnim.PageIn(lightOn ? light.gameObject : rage.gameObject);
            }
            lightBtn.OnClick = () => Switch(true);
            rageBtn.OnClick = () => Switch(false);

            Finish(content, total);
            content.anchoredPosition = Vector2.zero;
            return content.parent.gameObject;
        }

        // ---------------- 地图页 ----------------
        private static GameObject BuildMap(Transform host)
        {
            var content = ScrollPage(host, "map");
            var c = GsControls.Card(content, "MAP", 0f, 0f, ColW, 8, GsControls.RowH, out var b);
            ToggleRow(b, 0, "Extract Markers", true);
            ToggleRow(b, 1, "BTR Marker", false);
            ToggleRow(b, 2, "Airdrop Marker", false);
            ToggleRow(b, 3, "Quest Marker", true);
            ToggleRow(b, 4, "Transit Marker", false);
            ToggleRow(b, 5, "Secret / Heli Crash", false);
            SubRow(b, 6, "Loot Sense");
            SubRow(b, 7, "Sound Indicators");
            Finish(content, H(c));
            return content.parent.gameObject;
        }

        // ---------------- 世界页 ----------------
        private static GameObject BuildWorld(Transform host)
        {
            var content = ScrollPage(host, "world");
            const float colW = 301f;
            const float xR = colW + 14f;
            const float right = colW - 24f;      // 行右缘

            // ---- 左列：主功能 ----
            var c1 = GsControls.Card(content, "Main", 0f, 0f, colW, 5, GsControls.WrH, out var b1);
            SliderRowWr(b1, 0, "Field of view", 60f, 160f, 130f, "°");
            {
                var row = GsControls.Row(b1, 1, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Override zoom", right - (GsControls.SliderW + 7f + GsControls.ValueBoxW) - 7f - PreviewTheme.GearSize - 7f, GsControls.WrH, PreviewTheme.TextDisabled, true);
                RectTransform gz = null;
                gz = GsControls.GearAt(row,
                    right - (GsControls.SliderW + 7f + GsControls.ValueBoxW) - 7f - PreviewTheme.GearSize,
                    0f, GsControls.WrH, () => GsGearPanel.Open(gz, "zoom"));
                GsControls.SliderAt(row, right, 0f, GsControls.WrH, GsControls.SliderW, 0f, 100f, 0f, "%", null);
            }
            {
                var row = GsControls.Row(b1, 2, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Force thirdperson", right - PreviewTheme.SwitchW - 7f - PreviewTheme.GearSize - 7f, GsControls.WrH, PreviewTheme.TextDisabled, true);
                RectTransform g3 = null;
                g3 = GsControls.GearAt(row, right - PreviewTheme.SwitchW - 7f - PreviewTheme.GearSize, 0f,
                    GsControls.WrH, () => GsGearPanel.Open(g3, "third"));
                GsControls.SwitchAt(row, right, 0f, GsControls.WrH, false);
            }
            {
                var row = GsControls.Row(b1, 3, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Visual recoil", right - 138f - 7f, GsControls.WrH, null, true);
                GsControls.ComboAt(row, right, 0f, GsControls.WrH, 138f,
                    new[] { "Remove All", "Partial", "Off" }, 0, null);
            }
            {
                var row = GsControls.Row(b1, 4, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Remove effects", right - 176f - 7f, GsControls.WrH, null, true);
                // 多选勾选，默认全不勾 → 显示「关」
                GsControls.MultiAt(row, right, 0f, GsControls.WrH, 176f,
                    new[] { "Flash", "Smoke", "Post" }, new[] { false, false, false }, "Off", null);
            }

            float yL = H(c1) + PreviewTheme.CardGapY;

            // ---- 左列：环境 ----
            var c2 = GsControls.Card(content, "Environment", 0f, yL, colW, 6, GsControls.WrH, out var b2);
            ColorDotRow(b2, 0, "Night mode", PreviewTheme.DotNight, true);
            ColorDotRow(b2, 1, "Static props", PreviewTheme.DotStatic, true);
            ColorDotRow(b2, 2, "Post processing", PreviewTheme.DotPost, true);
            {
                var row = GsControls.Row(b2, 3, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Fog override", right - 138f - 7f - PreviewTheme.GearSize - 7f, GsControls.WrH, null, true);
                RectTransform gf = null;
                gf = GsControls.GearAt(row, right - 138f - 7f - PreviewTheme.GearSize, 0f, GsControls.WrH,
                    () => GsGearPanel.Open(gf, "fog"));
                GsControls.ComboAt(row, right, 0f, GsControls.WrH, 138f,
                    new[] { "Override", "Multiply", "Off" }, 0, null);
            }
            {
                var row = GsControls.Row(b2, 4, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Skybox override", right - 138f - 7f - PreviewTheme.DotCol - 7f, GsControls.WrH, null, true);
                GsControls.DotAt(row, right - 138f - 7f, 0f, GsControls.WrH, PreviewTheme.DotSky);
                GsControls.ComboAt(row, right, 0f, GsControls.WrH, 138f,
                    new[] { "Clouds", "Clear", "Night", "Custom" }, 0, null);
            }
            {
                // 光照：Disabled/Day/Noon/Night/Custom；选 Custom 时左侧展开 0–24 时间滑条（HH:00）
                var row = GsControls.Row(b2, 5, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Lighting", 52f, GsControls.WrH);

                var timeWrap = UiFactory.Panel(row, "LtTime", 55f, 0f, 123f, GsControls.WrH);
                GsControls.Slider(timeWrap, 0f, 6.5f, 74f, 0f, 24f, 13f, "", null, true, true, 42f);
                timeWrap.gameObject.SetActive(false);

                GsControls.ComboAt(row, right, 0f, GsControls.WrH, 92f,
                    new[] { "Disabled", "Day", "Noon", "Night", "Custom" }, 0, i =>
                    {
                        bool custom = i == 4;
                        timeWrap.gameObject.SetActive(custom);
                        if (custom) GsAnim.PopIn(timeWrap.gameObject);
                    });
            }
            float yLTotal = yL + H(c2);

            // ---- 右列：世界 ESP ----
            var c3 = GsControls.Card(content, "World ESP", xR, 0f, colW, 4, GsControls.WrH, out var b3);
            GearSwitchRow(b3, 0, "Bomb", true, "bomb");
            GearSwitchRow(b3, 1, "Weapons", true, "weapon");
            GearSwitchRow(b3, 2, "Grenades", true, "nade");
            {
                var row = GsControls.Row(b3, 3, right, GsControls.WrH, true);
                GsControls.RowLabel(row, "Crosshair", right - 170f - 7f, GsControls.WrH, null, true);
                GsControls.ComboAt(row, right, 0f, GsControls.WrH, 170f,
                    new[] { "Sniper, Penetration", "All", "Sniper", "Penetration" }, 0, null);
            }
            float yR = H(c3) + PreviewTheme.CardGapY;

            // ---- 右列：其他 ----
            var c4 = GsControls.Card(content, "Other", xR, yR, colW, 7, GsControls.WrH, out var b4);
            GearSwitchRow(b4, 0, "Hit marker", true, "hitmark");
            GearSwitchRow(b4, 1, "Hit sound", true, "hitsnd");
            GearSwitchRow(b4, 2, "Bullet impact", false, "bullet");
            GearSwitchRow(b4, 3, "Grenade prediction", true, "nadepred");
            ColorDotRow(b4, 4, "Grenade proximity", PreviewTheme.DotNadeWarn, true);
            SliderRowWr(b4, 5, "Asus walls", 0f, 100f, 0f, "");
            SliderRowWr(b4, 6, "Asus models", 0f, 100f, 0f, "");
            float yRTotal = yR + H(c4);

            Finish(content, Mathf.Max(yLTotal, yRTotal));
            return content.parent.gameObject;
        }

        // ---------------- 占位页 ----------------
        private static GameObject BuildEmpty(Transform host, string key, string title)
        {
            var content = ScrollPage(host, key);
            // .page-panel .empty：居中灰字 13px、min-height 80
            var c = GsControls.Card(content, title, 0f, 0f, ColW, 1, 80f, out var b);
            UiFactory.Text(b, "Empty", GsI18n.T("Features coming soon"), 13f,
                PreviewTheme.TextDisabled, TextAlignmentOptions.Center, 0f, 0f, ColW - 24f, 80f);
            Finish(content, H(c));
            return content.parent.gameObject;
        }

        // ================= 行构建辅助 =================
        private static GsSwitchBox ToggleRow(RectTransform body, int i, string label, bool on)
        {
            float w = B(body);
            var row = GsControls.Row(body, i, w, GsControls.RowH, i > 0);
            GsControls.RowLabel(row, label, w - 60f, GsControls.RowH, on ? PreviewTheme.Text : PreviewTheme.TextDisabled, true);
            var sw = GsControls.SwitchAt(row, w, 0f, GsControls.RowH, on, v =>
            {
                // 开关行文字跟状态走（源码 NLCheckbox）：关=text_disabled，开=纯白
                var lbl = row.Find("Label")?.GetComponent<TMP_Text>();
                if (lbl != null) lbl.color = v ? PreviewTheme.Text : PreviewTheme.TextDisabled;
            });
            row.gameObject.AddComponent<GsRowLabelTint>().Bind(sw, row);
            return sw;
        }

        private static TMP_Text HeadOf(RectTransform card) => card.Find("Head")?.GetComponent<TMP_Text>();

        private static void ComboRow(RectTransform body, int i, string label, string[] options, int index, float w)
        {
            float full = B(body);
            float cw = Mathf.Min(w, full * 0.62f);
            var row = GsControls.Row(body, i, full, GsControls.RowH, i > 0);
            GsControls.RowLabel(row, label, full - cw - 12f, GsControls.RowH, null, true);
            GsControls.ComboAt(row, full, 0f, GsControls.RowH, cw, options, index, null);
        }

        /// <summary>
        /// 滑条行：照 CSS .slider-row —— gap 12、label flex:1、slider flex:1、值框固定 46。
        /// 也就是 label 和滑条各分一半剩余宽度，值框永远贴行右缘。
        /// </summary>
        private static void SliderRow(RectTransform body, int i, string label, float min, float max, float val,
            string unit, float labelW = 0f)
        {
            const float gap = 12f;
            float full = B(body);
            var row = GsControls.Row(body, i, full, GsControls.RowH, i > 0);
            float rest = full - PreviewTheme.ValueBoxWMain - gap * 2f;
            float labelPart = rest * 0.5f;
            float sliderPart = rest - labelPart;
            GsControls.RowLabel(row, label, labelPart, GsControls.RowH, null, true);
            GsControls.Slider(row, labelPart + gap, (GsControls.RowH - 18f) * 0.5f, sliderPart,
                min, max, val, unit, null, false, true, PreviewTheme.ValueBoxWMain, gap);
        }

        private static void SubRow(RectTransform body, int i, string label)
        {
            float full = B(body);
            var row = GsControls.Row(body, i, full, GsControls.RowH, i > 0);
            var lbl = GsControls.RowLabel(row, label, full - 24f, GsControls.RowH, PreviewTheme.TextSoft, true);
            UiFactory.Text(row, "Chev", "›", 12f, PreviewTheme.TextDisabled, TextAlignmentOptions.Right,
                full - 20f, 0f, 16f, GsControls.RowH);
            UiFactory.Hit(row, "Hit", 0f, 0f, full, GsControls.RowH, () => GsToast.Show(lbl.text));
        }

        // ---- 世界页行 ----
        private static void SliderRowWr(RectTransform body, int i, string label, float min, float max, float val, string unit)
        {
            float right = B(body);
            var row = GsControls.Row(body, i, right, GsControls.WrH, i > 0);
            GsControls.RowLabel(row, label, right - (GsControls.SliderW + 7f + GsControls.ValueBoxW) - 7f,
                GsControls.WrH, null, true);
            GsControls.SliderAt(row, right, 0f, GsControls.WrH, GsControls.SliderW, min, max, val, unit, null);
        }

        private static void GearSwitchRow(RectTransform body, int i, string label, bool on, string gearKey)
        {
            float right = B(body);
            var row = GsControls.Row(body, i, right, GsControls.WrH, i > 0);
            GsControls.RowLabel(row, label, right - PreviewTheme.SwitchW - 7f - PreviewTheme.GearSize - 7f,
                GsControls.WrH, on ? PreviewTheme.Text : PreviewTheme.TextDisabled, true);
            RectTransform gear = null;
            gear = GsControls.GearAt(row, right - PreviewTheme.SwitchW - 7f - PreviewTheme.GearSize, 0f,
                GsControls.WrH, () => GsGearPanel.Open(gear, gearKey));
            var sw = GsControls.SwitchAt(row, right, 0f, GsControls.WrH, on);
            row.gameObject.AddComponent<GsRowLabelTint>().Bind(sw, row);
        }

        private static void ColorDotRow(RectTransform body, int i, string label, Color dot, bool on)
        {
            float right = B(body);
            var row = GsControls.Row(body, i, right, GsControls.WrH, i > 0);
            GsControls.RowLabel(row, label, right - PreviewTheme.SwitchW - 7f - PreviewTheme.DotCol - 7f,
                GsControls.WrH, on ? PreviewTheme.Text : PreviewTheme.TextDisabled, true);
            GsControls.DotAt(row, right - PreviewTheme.SwitchW - 7f, 0f, GsControls.WrH, dot);
            var sw = GsControls.SwitchAt(row, right, 0f, GsControls.WrH, on);
            row.gameObject.AddComponent<GsRowLabelTint>().Bind(sw, row);
        }

        // ---------------- 子页签（Light / Rage）----------------
        private class SubTabBox : MonoBehaviour
        {
            public System.Action OnClick;
            public bool On;
            private GsStateHover _hov;
            private Image _underline;

            public void Build(RectTransform rt, string label, bool on)
            {
                On = on;
                var bg = UiFactory.Round(rt, "Bg", Color.clear, 6f, true);
                UiFactory.Stretch(bg.gameObject);
                var line = UiFactory.Round(rt, "Line", PreviewTheme.Accent, 1f, false);
                _underline = line;
                UiFactory.SetRect((RectTransform)line.transform, 14f, PreviewTheme.SubTabH + 7f,
                    rt.sizeDelta.x - 28f, 2f);
                var txt = UiFactory.Text(rt, "T", GsI18n.T(label), 13f, PreviewTheme.TextDisabled,
                    TextAlignmentOptions.Center, 0f, 0f, rt.sizeDelta.x, PreviewTheme.SubTabH);
                txt.fontStyle = FontStyles.Bold;
                txt.characterSpacing = 0.3f;
                UiFactory.Button(rt.gameObject, () => OnClick?.Invoke());

                // .subtab：常态透明 + text_disabled；hover 字白；active accent 14% 底 + 白字
                _hov = rt.gameObject.AddComponent<GsStateHover>();
                _hov.Bg = bg;
                _hov.Label = txt;
                _hov.PaintText = true;
                _hov.BgNormal = Color.clear;
                _hov.BgHover = Color.clear;
                _hov.BgActive = PreviewTheme.SubActiveBg;
                _hov.LbNormal = PreviewTheme.TextDisabled;
                _hov.LbHover = PreviewTheme.Text;
                _hov.LbActive = PreviewTheme.Text;
                _hov.Dur = PreviewTheme.DurFast;
                _hov.SetActive(on, false);      // 首帧直接就位，切换时才过渡
            }

            public void SetOn(bool on)
            {
                On = on;
                if (_hov != null) _hov.SetActive(on);
                if (_underline != null) _underline.enabled = on;
            }

            /// <summary>.subtab.muted{opacity:.55} —— 暴力页开着时演技子页签变暗。</summary>
            public void SetMuted(bool muted)
            {
                var cg = GetComponent<CanvasGroup>();
                if (cg == null) cg = gameObject.AddComponent<CanvasGroup>();
                cg.alpha = muted ? 0.55f : 1f;
            }
        }

        /// <summary>
        /// 暴力 / 演技 互斥（照 index.html 的 syncCombatLock）：
        /// **只有暴力页的「启用自瞄」打开时**才锁演技 —— 其余暴力项（平滑/FOV/治疗…）在自瞄没开时本来就不生效，不该连带锁住演技页。
        /// 锁定时演技页整体 opacity .35 且不可点、卡片标题转 accent、顶部 .lock-note 提示条出现，演技子页签 opacity .55。
        /// 事件驱动（订阅那个开关的 Visual），不轮询。
        /// </summary>
        private class GsCombatLock : MonoBehaviour
        {
            public GsSwitchBox RageAim;
            public CanvasGroup Body;
            public RectTransform BodyRt;
            public RectTransform PageRt;
            public RectTransform Note;
            public SubTabBox LightTab;
            public TMP_Text[] HeadTexts;
            public float BodyH;
            public float NoteH;
            private bool _applied;
            private bool _on;

            public void Sync()
            {
                bool on = RageAim != null && RageAim.On;
                if (_applied && _on == on) return;
                _on = on;
                _applied = true;
                Apply(on);
            }

            private void Apply(bool on)
            {
                if (Note != null) Note.gameObject.SetActive(on);
                if (BodyRt != null) UiFactory.SetRect(BodyRt, 0f, on ? NoteH : 0f, PageW, BodyH);
                if (Body != null)
                {
                    Body.alpha = on ? 0.35f : 1f;
                    Body.interactable = !on;
                    Body.blocksRaycasts = !on;
                }
                if (PageRt != null) PageRt.sizeDelta = new Vector2(PageW, BodyH + (on ? NoteH : 0f));
                if (LightTab != null) LightTab.SetMuted(on);
                if (HeadTexts != null)
                {
                    for (int i = 0; i < HeadTexts.Length; i++)
                    {
                        if (HeadTexts[i] == null) continue;
                        HeadTexts[i].color = on ? PreviewTheme.AccentA(0.8f) : new Color(1f, 1f, 1f, 0.5f);
                    }
                }
            }
        }

        private static SubTabBox SubTab(RectTransform parent, string label, float x, bool on)
        {
            var rt = UiFactory.Panel(parent, "Sub_" + label, x, 0f, PreviewTheme.SubTabW, PreviewTheme.SubTabH);
            var box = rt.gameObject.AddComponent<SubTabBox>();
            box.Build(rt, label, on);
            return box;
        }
    }

    /// <summary>开关行文字联动：开=白、关=text_disabled（源码 NLCheckbox 行为）。事件驱动，不轮询。</summary>
    public class GsRowLabelTint : MonoBehaviour
    {
        private GsSwitchBox _sw;
        private TMP_Text _label;

        public void Bind(GsSwitchBox sw, RectTransform row)
        {
            _sw = sw;
            var tr = row.Find("Label");
            if (tr != null) _label = tr.GetComponent<TMP_Text>();
            if (_sw == null) return;
            _sw.Visual -= Tint;
            _sw.Visual += Tint;
            Tint(_sw.On);
        }

        private void Tint(bool on)
        {
            if (_label == null) return;
            var c = on ? PreviewTheme.Text : PreviewTheme.TextDisabled;
            if (_label.color != c) _label.color = c;
        }
    }
}
