// GsPops.cs — 两个浮动面板：齿轮配置（.gear-pop）与轴行配置（.axis-pop）
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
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

            _box = GsUI.Place((RectTransform)cv.transform, "gear", 0, 0, 238, 120);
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

            float pad = 6f, rowH = 30f;
            float w = 238f;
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
                var row = GsUI.Place(g._box, "r" + i, pad, pad + i * rowH, innerW, rowH);
                string label = GsI18n.T(sp.K, sp.K);
                var lab = GsUI.TxtIn(row, "l", label, 12.5f, GsTheme.Text, TextAlignmentOptions.Left,
                                     0f, 0f, 0f, 0f);
                var lrt = lab.rectTransform;
                lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(0f, 1f);
                lrt.offsetMin = new Vector2(0f, 0f); lrt.offsetMax = new Vector2(120f, 0f);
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

                switch (sp.Kind)
                {
                    case RowKind.Dot:
                    {
                        // 网页 gearRow 的 col 分支：先 v 色点，有 v2 再来一个，最后若有 sw 才挂开关。
                        // 之前只画了 v，铁片标记 / 3D 框 / 伤害数字这三行的开关整条丢掉，双色点也只剩一个。
                        if (sp.Sw)
                        {
                            right -= GsTheme.SwitchW;
                            GsSwitch.Create(row, right, cy - GsTheme.SwitchH * 0.5f, sp.On, v => sp.On = v);
                            right -= 7f;
                        }
                        if (!string.IsNullOrEmpty(sp.V2))
                        {
                            right -= GsTheme.DotSize;
                            Color c2 = GsTheme.Accent;
                            GsTheme.TryHex(sp.V2, out c2);
                            GsMisc.Dot(row, right, cy, c2, () => CycleColor(row, "dot2", sp, true), "dot2");
                            right -= 7f;
                        }
                        right -= GsTheme.DotSize;
                        Color c = GsTheme.Accent;
                        GsTheme.TryHex(sp.V, out c);
                        GsMisc.Dot(row, right, cy, c, () => CycleColor(row, "dot", sp, false), "dot");
                        break;
                    }
                    case RowKind.Switch:
                    {
                        right -= GsTheme.SwitchW;
                        GsSwitch.Create(row, right, cy - GsTheme.SwitchH * 0.5f, sp.B, v => sp.B = v);
                        break;
                    }
                    case RowKind.Combo:
                    {
                        float cw = 118f;
                        right -= cw;
                        GsCombo.Create(row, right, cy - 12f, cw, 24f, sp.Opts, sp.I, false,
                            new List<bool>(), null, "", i2 => sp.I = i2, null);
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
                                                 sp.Min, sp.Max, sp.N, sp.Unit, v => sp.N = v);
                        break;
                    }
                }
            }

            // 定位：贴光标右下 4px，越界就翻到光标另一侧 / 夹回屏幕内。
            // 尺寸统一走 GsUI.CanvasSize（Overlay 下等于屏幕像素），将来画布加减缩放这里不用跟着改。
            var mouse = Input.mousePosition;
            var cv = GsUI.CanvasSize((RectTransform)g._box.parent);
            float s = GsUI.ScaleOf(g._box.parent);      // 菜单缩放：本地尺寸 → 屏幕像素
            float ws = w * s, hs = h * s;

            float x = mouse.x + 4f;
            if (x + ws > cv.x - 4f) x = mouse.x - ws - 4f;      // 右边放不下，翻到光标左侧
            x = Mathf.Clamp(x, 4f, Mathf.Max(4f, cv.x - ws - 4f));

            float y = mouse.y - 4f;                             // 顶边贴光标上 4px，向下展开
            if (y - hs < 4f) y = hs + 4f;                       // 下方放不下，抬到屏幕底上方
            float yMin = Mathf.Min(hs + 4f, cv.y - 4f);
            float yMax = Mathf.Max(4f, cv.y - 4f);
            y = Mathf.Clamp(y, Mathf.Min(yMin, yMax), yMax);

            g._box.position = new Vector3(x, y, 0f);

            g._cg.alpha = 0f;
            // popIn：淡入 + 从上方 4px 落下，和下拉弹层同一套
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

        public static void Hide()
        {
            var g = _inst;
            if (g == null || g._box == null || !g._box.gameObject.activeSelf) return;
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
