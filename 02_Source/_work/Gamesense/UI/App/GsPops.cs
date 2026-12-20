// GsPops.cs — 两个浮动面板：齿轮配置（.gear-pop）与轴行配置（.axis-pop）
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    /// 齿轮弹层：238 宽，深底 #0B0E15，逐行 [标签 + 控件]
    public class GsGearPop : MonoBehaviour
    {
        static GsGearPop _inst;
        RectTransform _box, _mask;
        CanvasGroup _cg;
        int _session;
        public static RectTransform NextAnchor;   // 最近一次点击的齿轮按钮，Show 时用来定位弹层

        public static GsGearPop Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsGearPop");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsGearPop>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsGearCanvas", 9100, transform);
            _mask = GsUI.Fill((RectTransform)cv.transform, "mask", 0, 0, 0, 0);
            var mi = _mask.gameObject.AddComponent<Image>();
            mi.color = new Color(0, 0, 0, 0.001f);
            mi.raycastTarget = true;
            var mp = _mask.gameObject.AddComponent<GsPointer>();
            mp.ClickE = _ => Hide();
            _mask.gameObject.SetActive(false);

            _box = GsUI.Place((RectTransform)cv.transform, "gear", 0, 0, 280, 120);
            _cg = _box.gameObject.AddComponent<CanvasGroup>();
            _box.gameObject.SetActive(false);
        }

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        public static void Show(string key, List<GearSpec> specs)
        {
            var g = Inst;
            g._session++;
            g._mask.gameObject.SetActive(true);
            g._box.gameObject.SetActive(true);
            g._box.SetAsLastSibling();
            GsUI.DestroyChildren(g._box);

            var anchor = NextAnchor;
            NextAnchor = null;
            if (key == "itemTint") { BuildItemTint(g, specs, anchor); return; }

            float pad = 8f, rowH = 31f;
            float w = 260f;
            float h = pad * 2f + specs.Count * rowH;
            g._box.sizeDelta = new Vector2(w, h);
            g._box.anchorMin = g._box.anchorMax = new Vector2(0f, 1f);
            g._box.pivot = new Vector2(0f, 1f);

            var bd = GsUI.Img(g._box, "bd", GsTheme.PopupBorder);
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(g._box, "bg", GsTheme.PopupBg);
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1, 1); grt.offsetMax = new Vector2(-1, -1);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var innerW = w - pad * 2f;
            for (int i = 0; i < specs.Count; i++)
            {
                var sp = specs[i];
                // k 能在主界面行里找到同名 key 时，弹层直接读写那一行的值（并随 cfg 存取）
                var bound = GsVars.Get(sp.K);
                var row = GsUI.Place(g._box, "r" + i, pad, pad + i * rowH, innerW, rowH);
                string label = GsI18n.T(sp.K, sp.K);
                var lab = GsUI.TxtIn(row, "l", label, 13f, GsTheme.TextSoft, TextAlignmentOptions.Left,
                                     0f, 0f, 0f, 0f);
                var lrt = lab.rectTransform;
                lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0f, 1f);
                lrt.offsetMin = new Vector2(0f, 0f); lrt.offsetMax = new Vector2(96f, 0f);
                float cy = rowH * 0.5f;
                float right = innerW;

                // multi 在 GearSpec.Kind 里会落到 Plain（枚举里没有 Multi），不在这里拦一道就整行空白。
                // 网页 gearRow 的 multi 分支是 data-multi 的 combo，齿轮面板里 min-width:142px。
                if (sp.Type == "multi")
                {
                    float mw = 142f;
                    right -= mw;
                    GsCombo.Create(row, right, cy - 12f, mw, 24f, sp.Opts, 0, true, sp.Checked, "", "", null, null, true);
                    continue;
                }

                // key：和快捷键窗口同款的胶囊改键格，内嵌在弹层里，点击直接等按键、右键清空，
                // 不再放“设置按键”按钮去打开整个快捷键管理窗。
                if (sp.Type == "key")
                {
                    float kw = 132f;
                    right -= kw;
                    GsKeyCap.Create(row, right, cy - 12f, kw, 24f, sp.Func, GsI18n.T(sp.K, sp.K));
                    continue;
                }

                switch (sp.Kind)
                {
                    case RowKind.Dot:
                    {
                        // 色点：点开 PS 式取色器自选颜色；若 k 绑到了隐藏 Dot 行，初值取行里存的 hex
                        if (bound != null && bound.Kind == RowKind.Dot && !string.IsNullOrEmpty(bound.Col))
                            sp.V = bound.Col;
                        if (sp.Sw)
                        {
                            // 行内开关可绑定到隐藏 Switch 行（swk），初值/修改都读写那一行，随 cfg 存取
                            var swRow = !string.IsNullOrEmpty(sp.SwKey) ? GsVars.Get(sp.SwKey) : null;
                            bool swInit = swRow != null ? swRow.On : sp.On;
                            right -= GsTheme.SwitchW;
                            GsSwitch.Create(row, right, cy - GsTheme.SwitchH * 0.5f, swInit,
                                v =>
                                {
                                    sp.On = v;
                                    if (swRow != null) { swRow.On = v; swRow.Value = v; }
                                    GsAutoSave.Mark();
                                });
                            right -= 7f;
                        }
                        if (!string.IsNullOrEmpty(sp.V2))
                        {
                            right -= GsTheme.DotSize;
                            Color c2 = GsTheme.Accent;
                            GsTheme.TryHex(sp.V2, out c2);
                            Image c2Img = null;
                            c2Img = GsMisc.Dot(row, right, cy, c2, () => PickColor(sp, true, c2Img, bound), "dot2");
                            right -= 7f;
                        }
                        right -= GsTheme.DotSize;
                        Color c = GsTheme.Accent;
                        GsTheme.TryHex(sp.V, out c);
                        Image cImg = null;
                        cImg = GsMisc.Dot(row, right, cy, c, () => PickColor(sp, false, cImg, bound), "dot");
                        break;
                    }
                    case RowKind.Switch:
                    {
                        right -= GsTheme.SwitchW;
                        GsSwitch.Create(row, right, cy - GsTheme.SwitchH * 0.5f, bound != null ? bound.On : sp.B,
                            v => { sp.B = v; if (bound != null) bound.On = v; GsAutoSave.Mark(); });
                        break;
                    }
                    case RowKind.Combo:
                    {
                        float cw = 118f;
                        right -= cw;
                        GsCombo.Create(row, right, cy - 12f, cw, 24f, sp.Opts, bound != null ? bound.Idx : sp.I, false,
                            new List<bool>(), null, "", i2 => { sp.I = i2; if (bound != null) bound.Idx = i2; GsAutoSave.Mark(); }, null);
                        break;
                    }
                    case RowKind.Audio:
                    {
                        // 音频选择：左边按钮显示当前文件名，点开列出 sounds 目录下所有 wav；最右 ▶ 试听
                        string cur = bound != null && !string.IsNullOrEmpty(bound.File) ? bound.File : sp.V;
                        if (string.IsNullOrEmpty(cur)) cur = sp.V;

                        right -= 24f;
                        var playBtn = GsUI.Panel(row, "ap", right, cy - 12f, 24f, 24f,
                                                 GsTheme.AccentA(0.10f), 5,
                                                 new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.28f), 1f);
                        playBtn.raycastTarget = true;
                        var playTx = GsUI.TxtIn(playBtn.rectTransform, "t", "▶", 10.5f, GsTheme.AccentHi,
                                                TextAlignmentOptions.Center);
                        var pp = playBtn.gameObject.AddComponent<GsPointer>();
                        pp.Enter = () => { playTx.color = Color.white; };
                        pp.Exit = () => { playTx.color = GsTheme.AccentHi; };
                        pp.ClickE = _ =>
                        {
                            string f = bound != null && !string.IsNullOrEmpty(bound.File) ? bound.File : sp.V;
                            if (string.IsNullOrEmpty(f)) f = sp.V;
                            GsSound.PlayFile(f, GsSound.VolumeOf(sp.VolK, 50f));
                        };
                        right -= 6f;

                        float bw = Mathf.Clamp(right, 72f, 112f);
                        right -= bw;
                        var fileBtn = GsUI.Panel(row, "af", right, cy - 12f, bw, 24f,
                                                 GsTheme.Hex("#0C0F16"), 5,
                                                 new Color(1f, 1f, 1f, 0.10f), 1f);
                        fileBtn.raycastTarget = true;
                        var fileTx = GsUI.TxtIn(fileBtn.rectTransform, "t", cur, 11f, GsTheme.TextSoft,
                                                TextAlignmentOptions.Left, 8f, 0f, 8f, 0f);
                        fileTx.enableWordWrapping = false;
                        fileTx.overflowMode = TextOverflowModes.Ellipsis;
                        var fp = fileBtn.gameObject.AddComponent<GsPointer>();
                        fp.Enter = () => { fileTx.color = GsTheme.Text; };
                        fp.Exit = () => { fileTx.color = GsTheme.TextSoft; };
                        var fileAnchor = fileBtn.rectTransform;
                        fp.ClickE = _ =>
                        {
                            var items = new List<GsOptItem>();
                            var files = GsSound.ListFiles();
                            string now = bound != null && !string.IsNullOrEmpty(bound.File) ? bound.File : sp.V;
                            if (!string.IsNullOrEmpty(now) && !files.Contains(now)) files.Insert(0, now);
                            for (int fi = 0; fi < files.Count; fi++)
                            {
                                string fn = files[fi];
                                items.Add(new GsOptItem
                                {
                                    Text = fn,
                                    Sel = string.Equals(fn, now, StringComparison.OrdinalIgnoreCase),
                                    Click = () =>
                                    {
                                        if (bound != null) bound.File = fn;
                                        sp.V = fn;
                                        GsAutoSave.Mark();
                                        fileTx.text = GsFonts.Sanitize(fn);
                                        GsSound.ClearCache();
                                        GsPopup.Hide();
                                        GsSound.PlayFile(fn, GsSound.VolumeOf(sp.VolK, 50f));
                                    }
                                });
                            }
                            items.Add(new GsOptItem
                            {
                                Text = GsI18n.T("audioOpenFolder", "打开音效文件夹…"),
                                Sel = false,
                                Click = () =>
                                {
                                    GsPopup.Hide();
                                    GsSound.OpenFolder();
                                }
                            });
                            GsPopup.Show(fileAnchor, items, Mathf.Max(180f, bw), 28f);
                        };
                        break;
                    }
                    case RowKind.Act:
                    {
                        // 动作按钮（恢复默认等）：保持原来的文字按钮样式；
                        // 点击后关掉弹层再执行，避免 Reset/重建界面后弹层还引用旧行对象。
                        if (bound != null)
                        {
                            string actLabel = GsI18n.T(bound.ActKey,
                                string.IsNullOrEmpty(bound.ActText) ? bound.Act : bound.ActText);
                            var actRow = bound;
                            GsMisc.Act(row, innerW, cy, actLabel, () =>
                            {
                                Hide();
                                GsActions.Run(actRow);
                            });
                        }
                        break;
                    }
                    case RowKind.Slider:
                    {
                        float vw = 40f;
                        right -= vw;
                        right -= 7f;
                        float sw2 = Mathf.Min(96f, right);
                        right -= sw2;
                        float totalW = sw2 + 7f + vw;
                        // GsSlider 自带数值框，宽度 = 轨道 + gap + 值框
                        var sl = GsSlider.Create(row, innerW - totalW, cy - 12f, sw2, vw, 24f, 7f,
                                                 sp.Min, sp.Max, bound != null ? bound.Val : sp.N, sp.Unit,
                                                 v => { sp.N = v; if (bound != null) bound.Val = v; GsAutoSave.Mark(); });
                        break;
                    }
                }
            }

            PlaceGearPop(g, w, h, anchor);
        }

        /// <summary>定位 + 弹入动画：贴齿轮按钮右侧，右边放不下翻到左侧；纵向与按钮顶部对齐并夹回屏内。</summary>
        static void PlaceGearPop(GsGearPop g, float w, float h, RectTransform anchor)
        {
            var cv = GsUI.CanvasSize((RectTransform)g._box.parent);
            float s = GsUI.ScaleOf(g._box.parent);      // 菜单缩放：本地尺寸 → 屏幕像素
            float ws = w * s, hs = h * s;

            float x, y;
            if (anchor != null)
            {
                Vector2 aTop = RectTransformUtility.WorldToScreenPoint(null, anchor.TransformPoint(new Vector3(0.5f, 1f, 0f)));
                float aL = RectTransformUtility.WorldToScreenPoint(null, anchor.TransformPoint(new Vector3(0f, 0.5f, 0f))).x;
                float aR = RectTransformUtility.WorldToScreenPoint(null, anchor.TransformPoint(new Vector3(1f, 0.5f, 0f))).x;
                float gapPx = 6f * s;
                x = aR + gapPx;
                if (x + ws > cv.x - 4f) x = aL - ws - gapPx;
                x = Mathf.Clamp(x, 4f, Mathf.Max(4f, cv.x - ws - 4f));
                y = aTop.y + 6f;
                y = Mathf.Clamp(y, Mathf.Min(hs + 4f, cv.y - 4f), Mathf.Max(4f, cv.y - 4f));
            }
            else
            {
                var mouse = Input.mousePosition;
                x = mouse.x + 4f;
                if (x + ws > cv.x - 4f) x = mouse.x - ws - 4f;
                x = Mathf.Clamp(x, 4f, Mathf.Max(4f, cv.x - ws - 4f));

                y = mouse.y - 4f;
                if (y - hs < 4f) y = hs + 4f;
                float yMin0 = Mathf.Min(hs + 4f, cv.y - 4f);
                float yMax0 = Mathf.Max(4f, cv.y - 4f);
                y = Mathf.Clamp(y, Mathf.Min(yMin0, yMax0), yMax0);
            }

            g._box.position = new Vector3(x, y, 0f);

            g._cg.alpha = 0f;
            var gBase = g._box.localPosition;
            GsTween.Run("gear_in", 0f, 1f, GsTheme.TPopIn, t =>
            {
                if (g._cg != null) g._cg.alpha = t;
                if (g._box != null) g._box.localPosition = gBase + new Vector3(0f, 4f * (1f - t), 0f);
            }, () =>
            {
                if (g._box != null) g._box.localPosition = gBase;
            });
        }

        static GearSpec FindSpec(List<GearSpec> specs, string k)
        {
            for (int i = 0; i < specs.Count; i++)
                if (specs[i].K == k) return specs[i];
            return null;
        }

        /// <summary>物品背景分档着色专用布局：档位颜色 3×2、不透明度、价格/穿深档线双列、黑名单开关与禁售色并排。</summary>
        static void BuildItemTint(GsGearPop g, List<GearSpec> specs, RectTransform anchor)
        {
            float pad = 10f, w = 460f, innerW = w - pad * 2f;
            g._box.anchorMin = g._box.anchorMax = new Vector2(0f, 1f);
            g._box.pivot = new Vector2(0f, 1f);

            var bd = GsUI.Img(g._box, "bd", GsTheme.PopupBorder);
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(g._box, "bg", GsTheme.PopupBg);
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1, 1); grt.offsetMax = new Vector2(-1, -1);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            float y = pad;
            AddSectionHeader(g._box, "secChip", pad, y, innerW, "档位配色");
            y += 20f;

            const float cgap = 8f, chipH = 27f;
            float cellW = (innerW - cgap * 2f) / 3f;
            for (int i = 0; i < 6; i++)
            {
                var sp = FindSpec(specs, "ibC" + (i + 1));
                if (sp == null) continue;
                float cx = pad + (i % 3) * (cellW + cgap);
                float cy = y + (i / 3) * (chipH + 3f);
                var cell = GsUI.Place(g._box, "ic" + i, cx, cy, cellW, chipH);
                BuildGearControl(cell, sp, GsVars.Get(sp.K), cellW, chipH, cellW - GsTheme.DotSize - 8f);
            }
            y += chipH * 2f + 3f + 8f;
            AddDivider(g._box, "sep0", pad, y, innerW);
            y += 9f;

            var alpha = FindSpec(specs, "ibAlpha");
            if (alpha != null)
            {
                var r = GsUI.Place(g._box, "rAlpha", pad, y, innerW, 29f);
                BuildGearControl(r, alpha, GsVars.Get(alpha.K), innerW, 29f, 96f);
                y += 29f + 7f;
            }
            AddDivider(g._box, "sep1", pad, y, innerW);
            y += 9f;

            const float colGap = 10f;
            float colW = (innerW - colGap) / 2f;
            AddSectionHeader(g._box, "secPrice", pad, y, colW, "价格档线");
            AddSectionHeader(g._box, "secPen", pad + colW + colGap, y, colW, "穿深档线");
            y += 19f;
            const float lineH = 29f;
            for (int i = 0; i < 5; i++)
            {
                var spP = FindSpec(specs, "ibP" + (i + 1));
                var spN = FindSpec(specs, "ibN" + (i + 1));
                string shortLabel = "第 " + (i + 1) + " 档";
                if (spP != null)
                {
                    var r = GsUI.Place(g._box, "rP" + i, pad, y, colW, lineH);
                    BuildGearControl(r, spP, GsVars.Get(spP.K), colW, lineH, colW - 143f - 6f, shortLabel);
                }
                if (spN != null)
                {
                    var r = GsUI.Place(g._box, "rN" + i, pad + colW + colGap, y, colW, lineH);
                    BuildGearControl(r, spN, GsVars.Get(spN.K), colW, lineH, colW - 143f - 6f, shortLabel);
                }
                y += lineH;
            }
            y += 6f;
            AddDivider(g._box, "sep2", pad, y, innerW);
            y += 9f;

            var ban = FindSpec(specs, "ibBan");
            if (ban != null)
            {
                var r = GsUI.Place(g._box, "rBan", pad, y, colW, lineH);
                BuildGearControl(r, ban, GsVars.Get(ban.K), colW, lineH, colW - GsTheme.SwitchW - 8f);
            }
            var banCol = FindSpec(specs, "ibBanCol");
            if (banCol != null)
            {
                var r = GsUI.Place(g._box, "rBanCol", pad + colW + colGap, y, colW, lineH);
                BuildGearControl(r, banCol, GsVars.Get(banCol.K), colW, lineH, colW - GsTheme.DotSize - 8f);
            }
            y += lineH;

            float h = y + pad;
            g._box.sizeDelta = new Vector2(w, h);
            PlaceGearPop(g, w, h, anchor);
        }

        static void AddSectionHeader(RectTransform box, string name, float x, float y, float w, string text)
        {
            GsUI.Panel(box, name + "b", x, y + 3f, 3f, 11f, GsTheme.Accent, 1);
            var tx = GsUI.Txt(box, name, x + 8f, y, w - 8f, 17f, text, 11.5f, GsTheme.TextSoft, TextAlignmentOptions.Left);
            tx.fontStyle = FontStyles.Bold;
        }

        static void AddDivider(RectTransform box, string name, float x, float y, float w)
        {
            GsUI.Panel(box, name, x, y, w, 1f, new Color(1f, 1f, 1f, 0.07f), 0);
        }

        /// <summary>单行齿轮控件：标签 + 右侧控件（开关/色点/滑条/下拉/音频/按键/动作）。</summary>
        static void BuildGearControl(RectTransform row, GearSpec sp, RowDef bound, float innerW, float rowH,
                                     float labelW, string labelOverride = null)
        {
            string label = string.IsNullOrEmpty(labelOverride) ? GsI18n.T(sp.K, sp.K) : labelOverride;
            var lab = GsUI.TxtIn(row, "l", label, 13f, GsTheme.TextSoft, TextAlignmentOptions.Left,
                                 0f, 0f, 0f, 0f);
            var lrt = lab.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0f, 1f);
            lrt.offsetMin = new Vector2(0f, 0f); lrt.offsetMax = new Vector2(labelW, 0f);
            float cy = rowH * 0.5f;
            float right = innerW;

            if (sp.Type == "multi")
            {
                float mw = 142f;
                right -= mw;
                GsCombo.Create(row, right, cy - 12f, mw, 24f, sp.Opts, 0, true, sp.Checked, "", "", null, null, true);
                return;
            }

            if (sp.Type == "key")
            {
                float kw = 132f;
                right -= kw;
                GsKeyCap.Create(row, right, cy - 12f, kw, 24f, sp.Func, GsI18n.T(sp.K, sp.K));
                return;
            }

            switch (sp.Kind)
            {
                case RowKind.Dot:
                {
                    if (bound != null && bound.Kind == RowKind.Dot && !string.IsNullOrEmpty(bound.Col))
                        sp.V = bound.Col;
                    if (sp.Sw)
                    {
                        var swRow = !string.IsNullOrEmpty(sp.SwKey) ? GsVars.Get(sp.SwKey) : null;
                        bool swInit = swRow != null ? swRow.On : sp.On;
                        right -= GsTheme.SwitchW;
                        GsSwitch.Create(row, right, cy - GsTheme.SwitchH * 0.5f, swInit,
                            v =>
                            {
                                sp.On = v;
                                if (swRow != null) { swRow.On = v; swRow.Value = v; }
                                GsAutoSave.Mark();
                            });
                        right -= 7f;
                    }
                    if (!string.IsNullOrEmpty(sp.V2))
                    {
                        right -= GsTheme.DotSize;
                        Color c2 = GsTheme.Accent;
                        GsTheme.TryHex(sp.V2, out c2);
                        Image c2Img = null;
                        c2Img = GsMisc.Dot(row, right, cy, c2, () => PickColor(sp, true, c2Img, bound), "dot2");
                        right -= 7f;
                    }
                    right -= GsTheme.DotSize;
                    Color c = GsTheme.Accent;
                    GsTheme.TryHex(sp.V, out c);
                    Image cImg = null;
                    cImg = GsMisc.Dot(row, right, cy, c, () => PickColor(sp, false, cImg, bound), "dot");
                    break;
                }
                case RowKind.Switch:
                {
                    right -= GsTheme.SwitchW;
                    GsSwitch.Create(row, right, cy - GsTheme.SwitchH * 0.5f, bound != null ? bound.On : sp.B,
                        v => { sp.B = v; if (bound != null) bound.On = v; GsAutoSave.Mark(); });
                    break;
                }
                case RowKind.Combo:
                {
                    float cw = 118f;
                    right -= cw;
                    GsCombo.Create(row, right, cy - 12f, cw, 24f, sp.Opts, bound != null ? bound.Idx : sp.I, false,
                        new List<bool>(), null, "", i2 => { sp.I = i2; if (bound != null) bound.Idx = i2; GsAutoSave.Mark(); }, null);
                    break;
                }
                case RowKind.Slider:
                {
                    float vw = 40f;
                    right -= vw;
                    right -= 7f;
                    float sw2 = Mathf.Min(96f, right);
                    right -= sw2;
                    float totalW = sw2 + 7f + vw;
                    GsSlider.Create(row, innerW - totalW, cy - 12f, sw2, vw, 24f, 7f,
                                    sp.Min, sp.Max, bound != null ? bound.Val : sp.N, sp.Unit,
                                    v => { sp.N = v; if (bound != null) bound.Val = v; GsAutoSave.Mark(); });
                    break;
                }
            }
        }

        public static void Hide()
        {
            var g = _inst;
            if (g == null || g._box == null || !g._box.gameObject.activeSelf) return;
            GsColorPop.Hide();
            var box = g._box; var mask = g._mask; var cg = g._cg;
            int my = ++g._session;
            GsTween.Run("gear_out", 1f, 0f, 0.10f, t => { if (cg != null) cg.alpha = t; },
                () =>
                {
                    if (g == null || g._session != my) return;
                    if (box != null) box.gameObject.SetActive(false);
                    if (mask != null) mask.gameObject.SetActive(false);
                });
        }

        static readonly string[] Palette =
            { "#4A9EFF", "#FF4D4D", "#E0A23D", "#C86BFF", "#3DE08A", "#FFFFFF" };

        /// 点色点 → 弹 PS 式取色器；拖动时把 hex 写回 spec（和绑定的隐藏 Dot 行），实时刷物品格颜色
        static void PickColor(GearSpec sp, bool second, Image core, RowDef bound)
        {
            string cur = second ? sp.V2 : sp.V;
            GsColorPop.Show(cur, hex =>
            {
                if (second) sp.V2 = hex;
                else
                {
                    sp.V = hex;
                    if (bound != null && bound.Kind == RowKind.Dot) bound.Col = hex;
                    GsAutoSave.Mark();
                    if (!string.IsNullOrEmpty(sp.K) && sp.K.StartsWith("ibC"))
                        GsItemTint.RequestRefresh();
                }
                if (core != null)
                {
                    Color nc = GsTheme.Accent;
                    if (GsTheme.TryHex(hex, out nc)) core.color = nc;
                }
            });
        }

        /// <summary>色点点击循环换色（演示用，网页也是纯本地循环）。dotName 区分主色点与第二色点。</summary>
        static void CycleColor(RectTransform row, string dotName, GearSpec sp, bool second)
        {
            string cur = second ? sp.V2 : sp.V;
            int idx = 0;
            for (int k = 0; k < Palette.Length; k++)
                if (string.Equals(Palette[k], cur, StringComparison.OrdinalIgnoreCase)) { idx = k; break; }
            string next = Palette[(idx + 1) % Palette.Length];
            if (second) sp.V2 = next; else sp.V = next;

            Color nc = GsTheme.Accent;
            GsTheme.TryHex(next, out nc);
            var core = row.Find(dotName + "/core");
            if (core == null) return;
            var im = core.GetComponent<Image>();
            if (im != null) im.color = nc;
        }
    }

    /// <summary>PS 式取色弹层：二维色板(X 饱和度 / Y 明度) + 竖向色相条 + 实时色块/HEX/RGB</summary>
    public class GsColorPop : MonoBehaviour
    {
        static GsColorPop _inst;

        const float W = 172f, H = 156f, Pad = 10f, Sv = 100f, HueW = 14f, HueGap = 8f;
        const int SvW = 96, SvH = 96, HueTexH = 128;

        RectTransform _box, _mask, _svRt, _hueRt, _svDotRt, _svDotBgRt, _hueMarkRt, _hueMarkBgRt;
        CanvasGroup _cg;
        int _session;
        Image _svImg, _hueImg, _svDot, _svDotBg, _hueMark, _hueMarkBg, _swatch;
        TextMeshProUGUI _hexTxt, _rgbTxt;
        Texture2D _svTex, _hueTex;
        Sprite _svSprite, _hueSprite;
        Color32[] _svBuf = new Color32[SvW * SvH];
        float _h, _s, _v;
        bool _svDrag, _hueDrag;
        Action<string> _onChanged;

        public static GsColorPop Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsColorPop");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsColorPop>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsColorCanvas", 9200, transform);
            _mask = GsUI.Fill((RectTransform)cv.transform, "mask", 0, 0, 0, 0);
            var mi = _mask.gameObject.AddComponent<Image>();
            mi.color = new Color(0, 0, 0, 0.001f);
            mi.raycastTarget = true;
            var mp = _mask.gameObject.AddComponent<GsPointer>();
            mp.ClickE = _ => Hide();
            _mask.gameObject.SetActive(false);

            _box = GsUI.Place((RectTransform)cv.transform, "color", 0, 0, W, H);
            _cg = _box.gameObject.AddComponent<CanvasGroup>();

            var bd = GsUI.Img(_box, "bd", GsTheme.PopupBorder);
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(_box, "bg", GsTheme.PopupBg);
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1, 1); grt.offsetMax = new Vector2(-1, -1);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            // 贴图
            _svTex = new Texture2D(SvW, SvH, TextureFormat.RGBA32, false);
            _svTex.filterMode = FilterMode.Bilinear;
            _svTex.wrapMode = TextureWrapMode.Clamp;
            _svSprite = Sprite.Create(_svTex, new Rect(0, 0, SvW, SvH), new Vector2(0.5f, 0.5f), 100f);

            _hueTex = new Texture2D(2, HueTexH, TextureFormat.RGBA32, false);
            _hueTex.filterMode = FilterMode.Bilinear;
            _hueTex.wrapMode = TextureWrapMode.Clamp;
            var hbuf = new Color32[2 * HueTexH];
            for (int y = 0; y < HueTexH; y++)
            {
                float hue = 1f - y / (HueTexH - 1f);
                Color c = Color.HSVToRGB(Mathf.Repeat(hue, 1f), 1f, 1f, false);
                Color32 cc = new Color32((byte)Mathf.RoundToInt(c.r * 255f),
                                         (byte)Mathf.RoundToInt(c.g * 255f),
                                         (byte)Mathf.RoundToInt(c.b * 255f), 255);
                hbuf[2 * y] = cc; hbuf[2 * y + 1] = cc;
            }
            _hueTex.SetPixels32(hbuf); _hueTex.Apply(false, false);
            _hueSprite = Sprite.Create(_hueTex, new Rect(0, 0, 2, HueTexH), new Vector2(0.5f, 0.5f), 100f);

            // 二维色板
            _svRt = GsUI.Place(_box, "sv", Pad, Pad, Sv, Sv);
            _svImg = GsUI.Img(_svRt, "img", Color.white);
            _svImg.sprite = _svSprite; _svImg.type = Image.Type.Simple; _svImg.raycastTarget = true;
            var sp = GsUI.Pointer(_svImg);
            sp.DownE = e => { _svDrag = true; PickSV(e); };
            sp.DragE = e => { if (_svDrag) PickSV(e); };
            sp.UpE = e => { _svDrag = false; };

            _svDotBg = GsUI.Img(_svRt, "db", new Color(0f, 0f, 0f, 0.8f));
            _svDotBg.sprite = GsSprites.Circle(14); _svDotBg.raycastTarget = false;
            _svDotBgRt = _svDotBg.rectTransform;
            _svDotBgRt.anchorMin = _svDotBgRt.anchorMax = new Vector2(0f, 0f);
            _svDotBgRt.pivot = new Vector2(0.5f, 0.5f);
            _svDotBgRt.sizeDelta = new Vector2(14f, 14f);

            _svDot = GsUI.Img(_svRt, "d", Color.white);
            _svDot.sprite = GsSprites.Circle(10); _svDot.raycastTarget = false;
            _svDotRt = _svDot.rectTransform;
            _svDotRt.anchorMin = _svDotRt.anchorMax = new Vector2(0f, 0f);
            _svDotRt.pivot = new Vector2(0.5f, 0.5f);
            _svDotRt.sizeDelta = new Vector2(10f, 10f);

            // 色相条
            float hx = Pad + Sv + HueGap;
            _hueRt = GsUI.Place(_box, "hue", hx, Pad, HueW, Sv);
            _hueImg = GsUI.Img(_hueRt, "img", Color.white);
            _hueImg.sprite = _hueSprite; _hueImg.type = Image.Type.Simple; _hueImg.raycastTarget = true;
            var hp = GsUI.Pointer(_hueImg);
            hp.DownE = e => { _hueDrag = true; PickHue(e); };
            hp.DragE = e => { if (_hueDrag) PickHue(e); };
            hp.UpE = e => { _hueDrag = false; };

            _hueMarkBg = GsUI.Img(_hueRt, "mb", new Color(0f, 0f, 0f, 0.85f));
            _hueMarkBg.sprite = GsSprites.RoundRect(2); _hueMarkBg.type = Image.Type.Sliced;
            _hueMarkBg.raycastTarget = false;
            _hueMarkBgRt = _hueMarkBg.rectTransform;
            _hueMarkBgRt.anchorMin = _hueMarkBgRt.anchorMax = new Vector2(0f, 0f);
            _hueMarkBgRt.pivot = new Vector2(0.5f, 0.5f);
            _hueMarkBgRt.sizeDelta = new Vector2(HueW + 4f, 8f);

            _hueMark = GsUI.Img(_hueRt, "m", Color.white);
            _hueMark.sprite = GsSprites.RoundRect(1); _hueMark.type = Image.Type.Sliced;
            _hueMark.raycastTarget = false;
            _hueMarkRt = _hueMark.rectTransform;
            _hueMarkRt.anchorMin = _hueMarkRt.anchorMax = new Vector2(0f, 0f);
            _hueMarkRt.pivot = new Vector2(0.5f, 0.5f);
            _hueMarkRt.sizeDelta = new Vector2(HueW - 4f, 3f);

            // 预览行：色块 + HEX + RGB
            float py = Pad + Sv + 8f;
            var sb = GsUI.Place(_box, "swBox", Pad, py, 26f, 26f);
            var sbd = GsUI.Img(sb, "bd", GsTheme.PopupBorder);
            var sbr = sbd.rectTransform;
            sbr.anchorMin = Vector2.zero; sbr.anchorMax = Vector2.one;
            sbr.offsetMin = Vector2.zero; sbr.offsetMax = Vector2.zero;
            sbd.sprite = GsSprites.RoundRect(4); sbd.type = Image.Type.Sliced; sbd.raycastTarget = false;
            _swatch = GsUI.Img(sb, "sw", Color.green);
            var swr = _swatch.rectTransform;
            swr.anchorMin = Vector2.zero; swr.anchorMax = Vector2.one;
            swr.offsetMin = new Vector2(1f, 1f); swr.offsetMax = new Vector2(-1f, -1f);
            _swatch.sprite = GsSprites.RoundRect(3); _swatch.type = Image.Type.Sliced;
            _swatch.raycastTarget = false;

            _hexTxt = GsUI.Txt(_box, "hex", Pad + 34f, py - 1f, W - Pad - 34f - Pad, 16f,
                               "#FFFFFF", 12.5f, GsTheme.Text, TextAlignmentOptions.Left);
            _hexTxt.fontStyle = FontStyles.Bold;
            _rgbTxt = GsUI.Txt(_box, "rgb", Pad + 34f, py + 14f, W - Pad - 34f - Pad, 14f,
                               "R 0  G 0  B 0", 9.5f, GsTheme.TextSoft, TextAlignmentOptions.Left);

            _box.gameObject.SetActive(false);
        }

        public static void Show(string hex, Action<string> onChanged)
        {
            var g = Inst;
            g._session++;
            g._mask.gameObject.SetActive(true);
            g._box.gameObject.SetActive(true);
            g._box.SetAsLastSibling();
            g._onChanged = onChanged;

            Color c = Color.white;
            if (!string.IsNullOrEmpty(hex)) GsTheme.TryHex(hex, out c);
            Color.RGBToHSV(c, out g._h, out g._s, out g._v);
            g.UpdateSvTexture();
            g.Sync(false);

            var mouse = Input.mousePosition;
            var cv = GsUI.CanvasSize((RectTransform)g._box.parent);
            float s = GsUI.ScaleOf(g._box.parent);
            float ws = W * s, hs = H * s;
            float x = mouse.x + 4f;
            if (x + ws > cv.x - 4f) x = mouse.x - ws - 4f;
            x = Mathf.Clamp(x, 4f, Mathf.Max(4f, cv.x - ws - 4f));
            float y = mouse.y - 4f;
            if (y - hs < 4f) y = hs + 4f;
            float yMin = Mathf.Min(hs + 4f, cv.y - 4f);
            float yMax = Mathf.Max(4f, cv.y - 4f);
            y = Mathf.Clamp(y, Mathf.Min(yMin, yMax), yMax);
            g._box.position = new Vector3(x, y, 0f);

            g._cg.alpha = 0f;
            GsTween.Run("color_in", 0f, 1f, GsTheme.TPopIn, t => { if (g._cg != null) g._cg.alpha = t; });
        }

        public static void Hide()
        {
            var g = _inst;
            if (g == null || g._box == null || !g._box.gameObject.activeSelf) return;
            g._box.gameObject.SetActive(false);
            g._mask.gameObject.SetActive(false);
            g._onChanged = null;
        }

        void PickSV(PointerEventData e)
        {
            if (_svRt == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_svRt, e.position, e.pressEventCamera, out var lp))
                return;
            float w = _svRt.rect.width, h = _svRt.rect.height;
            if (w <= 0.01f || h <= 0.01f) return;
            _s = Mathf.Clamp01(lp.x / w);
            _v = Mathf.Clamp01(1f + lp.y / h);
            Sync(true);
        }

        void PickHue(PointerEventData e)
        {
            if (_hueRt == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_hueRt, e.position, e.pressEventCamera, out var lp))
                return;
            float h = _hueRt.rect.height;
            if (h <= 0.01f) return;
            float t = Mathf.Clamp01(-lp.y / h);
            _h = t >= 1f ? 0f : t;
            UpdateSvTexture();
            Sync(true);
        }

        void Sync(bool fire)
        {
            Color c = Color.HSVToRGB(_h, _s, _v, false);
            int r = Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);

            float px = _s * Sv, py = _v * Sv;
            if (_svDotRt != null) _svDotRt.anchoredPosition = new Vector2(px, py);
            if (_svDotBgRt != null) _svDotBgRt.anchoredPosition = new Vector2(px, py);
            float hy = (1f - _h) * Sv;
            if (_hueMarkRt != null) _hueMarkRt.anchoredPosition = new Vector2(HueW * 0.5f, hy);
            if (_hueMarkBgRt != null) _hueMarkBgRt.anchoredPosition = new Vector2(HueW * 0.5f, hy);
            if (_swatch != null) _swatch.color = new Color(r / 255f, g / 255f, b / 255f, 1f);
            string hex = "#" + r.ToString("X2") + g.ToString("X2") + b.ToString("X2");
            if (_hexTxt != null) _hexTxt.text = hex;
            if (_rgbTxt != null) _rgbTxt.text = "R " + r + "  G " + g + "  B " + b;

            if (fire && _onChanged != null) _onChanged(hex);
        }

        void UpdateSvTexture()
        {
            if (_svTex == null) return;
            int idx = 0;
            for (int y = 0; y < SvH; y++)
            {
                float v = (y + 0.5f) / SvH;
                for (int x = 0; x < SvW; x++)
                {
                    float s = (x + 0.5f) / SvW;
                    Color c = Color.HSVToRGB(_h, s, v, false);
                    _svBuf[idx++] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                        255);
                }
            }
            _svTex.SetPixels32(_svBuf);
            _svTex.Apply(false, false);
        }
    }

    /// 轴行弹窗：物资感知 / 声音指示，标题 + 4 行
    public class GsAxisPop : MonoBehaviour
    {
        static GsAxisPop _inst;
        RectTransform _box, _mask;
        CanvasGroup _cg;
        int _session;

        public static GsAxisPop Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsAxisPop");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsAxisPop>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsAxisCanvas", 9100, transform);
            _mask = GsUI.Fill((RectTransform)cv.transform, "mask", 0, 0, 0, 0);
            var mi = _mask.gameObject.AddComponent<Image>();
            mi.color = new Color(0, 0, 0, 0.001f);
            mi.raycastTarget = true;
            var mp = _mask.gameObject.AddComponent<GsPointer>();
            mp.ClickE = _ => Hide();
            _mask.gameObject.SetActive(false);

            _box = GsUI.Place((RectTransform)cv.transform, "axis", 0, 0, 300, 160);
            _cg = _box.gameObject.AddComponent<CanvasGroup>();
            _box.gameObject.SetActive(false);
        }

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        public static void Show(string key, List<RowDef> rows, string popTitle = null)
        {
            var g = Inst;
            g._session++;
            g._mask.gameObject.SetActive(true);
            g._box.gameObject.SetActive(true);
            g._box.SetAsLastSibling();
            GsUI.DestroyChildren(g._box);

            // 尺寸照网页 .popup：外层 padding 5 + .body 左右 5 → 内容左右各缩进 10；
            // .row 自身左右 padding 为 0，行高 min-height 34；
            // 标题 padding 4/5/8 + 下边框 + margin-bottom 5，.body padding-top 2
            float pad = 10f, rowH = 34f, titleH = 28f, bodyGap = 7f;
            float w = 300f;
            float innerW = w - pad * 2f;
            float h = pad + titleH + bodyGap + rows.Count * rowH + pad;
            g._box.sizeDelta = new Vector2(w, h);
            g._box.anchorMin = g._box.anchorMax = new Vector2(0f, 1f);
            g._box.pivot = new Vector2(0f, 1f);

            var bd = GsUI.Img(g._box, "bd", GsTheme.PopupBorder);
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(g._box, "bg", GsTheme.PopupBg);
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1, 1); grt.offsetMax = new Vector2(-1, -1);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            // 标题兜底也要走 i18n：调用方正常会传 popTitle，这里只是没传时的保险
            string title = string.IsNullOrEmpty(popTitle)
                ? (key == "looting" ? GsI18n.T("mLootSense", "Loot Sense")
                   : (key == "sound" ? GsI18n.T("mSound", "Sound Indicators") : key))
                : popTitle;
            // .popup .title：字号 13、纯白加粗、底部一条分隔线
            var tt = GsUI.TxtIn(g._box, "title", title, 13f, GsTheme.Text, TextAlignmentOptions.Left,
                                0f, 0f, 0f, 0f);
            var trt = tt.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0.5f, 1f);
            trt.offsetMin = new Vector2(pad, -(pad + titleH));
            trt.offsetMax = new Vector2(-pad, -pad);

            GsUI.Panel(g._box, "sep", pad, pad + titleH, innerW, 1f, GsTheme.RowSep, 0);

            // 行必须装进左右对称的内层容器：行自身从容器 0 开始画，
            // 直接把行挂在 _box 上会贴着左边、右边空出 pad
            var inner = GsUI.Place(g._box, "inner", pad, pad + titleH + bodyGap, innerW, rows.Count * rowH);
            for (int i = 0; i < rows.Count; i++)
                // 轴弹窗里的这 4 行只是临时控件：bindable=false，
                // 否则它们会用同一个 key 覆盖掉主界面的热键注册，还会弹出右键快捷键菜单。
                // compact 也必须给 false：网页轴窗用的是 .row / .slider-row 全尺寸（34 高、13px），
                // 压成 .wr 的 31 高 12.5 号会让文字挤在一起、滑条缩成 104 宽的短条
                GsRowFactory.Build(inner, rows[i], i * rowH, innerW, false, i == 0,
                                   _ => { }, _ => { }, _ => { }, false);

            // 定位：和齿轮弹层同一套（贴光标右下、越界翻边、夹进屏幕）
            var mouse = Input.mousePosition;
            var cv = GsUI.CanvasSize((RectTransform)g._box.parent);
            float s = GsUI.ScaleOf(g._box.parent);
            float ws = w * s, hs = h * s;

            float x = mouse.x + 4f;
            if (x + ws > cv.x - 4f) x = mouse.x - ws - 4f;
            x = Mathf.Clamp(x, 4f, Mathf.Max(4f, cv.x - ws - 4f));

            float y = mouse.y - 4f;
            if (y - hs < 4f) y = hs + 4f;
            float yMin = Mathf.Min(hs + 4f, cv.y - 4f);
            float yMax = Mathf.Max(4f, cv.y - 4f);
            y = Mathf.Clamp(y, Mathf.Min(yMin, yMax), yMax);

            g._box.position = new Vector3(x, y, 0f);

            g._cg.alpha = 0f;
            GsTween.Run("axis_in", 0f, 1f, GsTheme.TPopIn, t => { if (g._cg != null) g._cg.alpha = t; });
        }

        public static void Hide()
        {
            var g = _inst;
            if (g == null || g._box == null || !g._box.gameObject.activeSelf) return;
            GsColorPop.Hide();
            var box = g._box; var mask = g._mask; var cg = g._cg;
            int my = ++g._session;
            GsTween.Run("axis_out", 1f, 0f, 0.10f, t => { if (cg != null) cg.alpha = t; },
                () =>
                {
                    if (g == null || g._session != my) return;
                    if (box != null) box.gameObject.SetActive(false);
                    if (mask != null) mask.gameObject.SetActive(false);
                });
        }
    }
}
