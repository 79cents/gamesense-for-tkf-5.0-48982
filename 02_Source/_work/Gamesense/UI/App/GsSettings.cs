// GsSettings.cs — 关于 / 设置浮窗，对应 CSS #settingsPanel
// 结构：标题条（齿轮 + 标题 + ✕）/ 大 logo / 4 行信息 / 版权 / 5 行设置（自动保存 / 语言 / 菜单缩放 / 动画速度 / 样式）
// 浮在主窗口右侧，无遮罩，点 ✕ 或 Esc 关闭
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsSettings : MonoBehaviour
    {
        static GsSettings _inst;

        // ---- 尺寸（全部取自 CSS）----
        const float W = 334f;
        const float BarH = 32f;
        const float PadTop = 12f, PadBot = 14f, PadH = 14f;
        const float LogoH = 57f;      // padding 14 0 15 + 23px 行
        const float InfoH = 111f;     // padding 13 2 2 + 4×24
        const float CopyH = 28f;      // padding 11 0 3 + 11.5px 行
        const float RowsTop = 9f;
        const float RowH = 38f;
        const float ValW = 152f, ValH = 26f;
        const float H = 456f;

        const float InW = W - 2f;             // 去掉 1px 边框
        const float BodyW = InW - PadH * 2f;  // 304

        // ---- 数据 ----
        // 界面缩放档位。前 5 档和老存档的 index 一一对应（0.8/0.9/1/1.1/1.2），
        // 后面往大里扩到 200%，让大屏玩家能拉满。
        static readonly float[] Scales = { 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.4f, 1.6f, 1.8f, 2f };
        static readonly string[] Addr = { "#4D7DFF", "#3DE08A", "#38C9F0" };

        bool _autoSave = true;
        int _langIdx;             // 0 = English, 1 = 中文（真值以 GsI18n.Lang 为准，见 SyncState）
        int _scaleIdx = 2;        // 100%
        float _anim = 1f;
        int _accentIdx = 0;

        // ---- 引用 ----
        RectTransform _box;
        CanvasGroup _cg;
        int _session;
        TextMeshProUGUI _barIcon, _barTitle, _logo, _copy;
        readonly TextMeshProUGUI[] _infoT = new TextMeshProUGUI[4];
        TextMeshProUGUI _labAuto, _labLang, _labScale, _labAnim, _labStyle;
        TextMeshProUGUI _valLang, _valScale, _valAnim;
        Image _valLangBg, _valScaleBg;
        TextMeshProUGUI _chevLang, _chevScale;
        RectTransform _rowLang, _rowScale;
        GsMiniSlider _animSl;
        readonly Image[] _dot = new Image[3];
        readonly GameObject[] _dotRing = new GameObject[3];
        GsSwitch _autoSw;

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        // ---------------------------------------------------------------- 开 / 关
        public static void Show()
        {
            if (_inst == null)
            {
                var go = new GameObject("~GsSettings");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _inst = go.AddComponent<GsSettings>();
                _inst.Build();
            }
            _inst.SyncState();
            _inst._box.gameObject.SetActive(true);
            _inst._box.SetAsLastSibling();
            // 每次打开都按主窗当前位置重新贴右边：主窗挪过、缩放改过之后，
            // 沿用上次的 anchoredPosition 会停在旧位置（甚至压在窗口里面）。
            _inst._box.anchoredPosition = HomePos();
            GsEspPreview.SetAvoid(_inst._box);        // 不隐藏预览，只让它往设置窗下方让位
            _inst._session++;
            _inst._cg.alpha = 0f;
            var b = _inst._box;
            Vector2 end = b.anchoredPosition;
            float fromY = end.y + 6f;
            GsTween.Run("set_in", 0f, 1f, GsTheme.TPopIn, t =>
            {
                if (_inst == null || _inst._cg == null) return;
                _inst._cg.alpha = t;
                if (_inst._box != null) _inst._box.anchoredPosition = new Vector2(end.x, Mathf.Lerp(fromY, end.y, t));
            });
        }

        public static void Hide()
        {
            if (_inst == null || _inst._box == null) return;
            var box = _inst._box; var cg = _inst._cg;
            int my = ++_inst._session;
            GsEspPreview.SetAvoid(null);              // 设置窗收起，ESP 预览侧窗回到原位
            GsTween.Run("set_out", 1f, 0f, 0.12f, t => { if (cg != null) cg.alpha = t; },
                () =>
                {
                    // 0.12s 内又点开了面板，这条关闭回调不能把新的关掉
                    if (_inst == null || _inst._session != my) return;
                    if (box != null) box.gameObject.SetActive(false);
                });
        }

        public static void Toggle()
        {
            if (IsOpen) Hide(); else Show();
        }

        /// <summary>
        /// 把上次选过的「菜单缩放」和「强调色」落到全局状态上。
        /// 必须在建第一张画布之前调用：MakeCanvas 用 GsUI.UiScale 初始化 CanvasScaler，
        /// GsTheme.Accent 也是建控件时被读走的。
        /// 原来这两项只在 SyncState() 里读 —— 而 SyncState 只在点开设置面板时才跑，
        /// 于是每次进游戏第一眼都是 100% + 默认蓝，非要点一下设置按钮才跳回自己选的值。
        /// </summary>
        public static void ApplySavedPrefs()
        {
            int si = Mathf.Clamp(PlayerPrefs.GetInt("gs_scale", 2), 0, Scales.Length - 1);
            GsUI.SetUiScale(Scales[si]);

            int ai = Mathf.Clamp(PlayerPrefs.GetInt("gs_accent", 0), 0, Addr.Length - 1);
            GsTheme.SetAccent(GsTheme.Hex(Addr[ai]));
        }

        // ---------------------------------------------------------------- cfg 全局项
        // cfg 要把缩放和强调色一起存，这两项得能被 GsConfigIO 读到。
        // 存「百分比整数」和「hex」而不是档位索引：索引绑死数组顺序，以后加减一档，
        // 所有老 cfg 会集体指向错误的值。

        /// <summary>当前生效的缩放倍数（1.6 = 160%）。</summary>
        public static float CurrentScale
        {
            get
            {
                int si = Mathf.Clamp(PlayerPrefs.GetInt("gs_scale", 2), 0, Scales.Length - 1);
                return Scales[si];
            }
        }

        /// <summary>当前强调色的 hex 字面量，如 #4D7DFF。</summary>
        public static string CurrentAccentHex
        {
            get
            {
                int ai = Mathf.Clamp(PlayerPrefs.GetInt("gs_accent", 0), 0, Addr.Length - 1);
                return Addr[ai];
            }
        }

        /// <summary>按百分比套缩放，找最接近的档位（cfg 里写 160 → 命中 1.6 那一档）。</summary>
        public static void ApplyScalePercent(int pct)
        {
            if (pct <= 0) return;
            float want = Mathf.Clamp(pct / 100f, 0.5f, 2f);
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < Scales.Length; i++)
            {
                float d = Mathf.Abs(Scales[i] - want);
                if (d < bd) { bd = d; best = i; }
            }
            PlayerPrefs.SetInt("gs_scale", best);
            GsUI.SetUiScale(Scales[best]);
        }

        /// <summary>按 hex 套强调色。色板外的一律忽略 —— 落到默认蓝比落成一个乱色安全。</summary>
        public static void ApplyAccentHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return;
            hex = hex.Trim();
            for (int i = 0; i < Addr.Length; i++)
            {
                if (string.Equals(Addr[i], hex, System.StringComparison.OrdinalIgnoreCase))
                {
                    PlayerPrefs.SetInt("gs_accent", i);
                    GsTheme.SetAccent(GsTheme.Hex(Addr[i]));
                    return;
                }
            }
        }

        void SyncState()
        {            _langIdx = GsI18n.IsZh ? 1 : 0;      // 语言以 GsI18n 为准，面板只是它的视图
            _anim = Mathf.Clamp(GsTween.Speed, 0.5f, 2f);
            // 界面缩放 / 强调色上次选过的要接着用，不能每次重开都回默认
            _scaleIdx = Mathf.Clamp(PlayerPrefs.GetInt("gs_scale", _scaleIdx), 0, Scales.Length - 1);
            _accentIdx = Mathf.Clamp(PlayerPrefs.GetInt("gs_accent", _accentIdx), 0, Addr.Length - 1);
            GsTheme.SetAccent(GsTheme.Hex(Addr[_accentIdx]));
            // 所有画布一起缩放（只改主窗那个 Canvas 会让设置窗/下拉/ESP 预览留在 100%）
            GsUI.SetUiScale(Scales[_scaleIdx]);
            if (_animSl != null) _animSl.SetValue(_anim, false);
            RefreshLang();
            RefreshValues();
            ApplyAccentVisuals();
        }

        // 默认落点：主窗右缘外 12px、面板顶比主窗顶低 31px（照 CSS）。
        // 主窗在 GsCanvas(8000)、面板在 GsSetCanvas(9200)，两张画布都是
        // 「ScreenSpaceOverlay + 全屏 + 中心锚定 + 同一个 scaleFactor」，
        // 本地单位完全等价 —— 所以直接用主窗的 anchoredPosition 加减常量。
        // 不去取世界四角：那条路上只要 localToWorldMatrix 或 lossyScale 的时序差一点，
        // 面板就会整个钻进主窗里（180% 时实测就是这样）。
        static Vector2 HomePos()
        {
            var box = _inst != null ? _inst._box : null;
            var parent = box != null ? box.parent as RectTransform : null;
            float s = GsUI.UiScale;
            if (s <= 0.0001f) s = 1f;

            var scr = GsUI.CanvasSize(parent);
            float halfW = scr.x * 0.5f / s;         // 画布本地半宽
            float halfH = scr.y * 0.5f / s;

            var win = GsWindow.Instance;
            var wrt = win != null ? win.Win : null;
            Vector2 wpos = wrt != null ? wrt.anchoredPosition : Vector2.zero;

            // 面板中心 = 主窗右缘 + 12/s + W/2；主窗顶 + 31/s 是面板顶
            float x = wpos.x + (GsTheme.WinW + W) * 0.5f + 12f / s;
            float y = wpos.y + (GsTheme.WinH - H) * 0.5f - 31f / s;

            x = Mathf.Clamp(x, -halfW + W * 0.5f + 6f, halfW - W * 0.5f - 6f);
            y = Mathf.Clamp(y, -halfH + H * 0.5f + 6f, halfH - H * 0.5f - 6f);
            return new Vector2(x, y);
        }

        // ---------------------------------------------------------------- 构建
        void Build()
        {
            var cv = GsUI.MakeCanvas("GsSetCanvas", 9200, transform);
            var root = (RectTransform)cv.transform;

            _box = GsUI.Rect(root, "about");
            _box.anchorMin = _box.anchorMax = new Vector2(0.5f, 0.5f);
            _box.pivot = new Vector2(0.5f, 0.5f);
            _box.sizeDelta = new Vector2(W, H);
            _box.anchoredPosition = HomePos();
            _cg = _box.gameObject.AddComponent<CanvasGroup>();

            // 外阴影
            var sh = GsUI.Img(_box, "shadow", Color.white);
            var srt = sh.rectTransform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(-20f, -26f); srt.offsetMax = new Vector2(20f, 22f);
            sh.sprite = GsSprites.SoftShadow(6, 26, 0.78f);
            sh.type = Image.Type.Sliced;
            sh.raycastTarget = false;

            // 1px 边框 + 底
            var bd = GsUI.Img(_box, "bd", new Color(1f, 1f, 1f, 0.13f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(_box, "bg", GsTheme.Hex("#090B12"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            // ---------------- 标题条 ----------------
            var bar = GsUI.Place(_box, "bar", 1f, 1f, InW, BarH);

            // 标题条可拖动（CSS .sw-bar cursor:grab），拖出屏幕自动夹回
            var barHit = bar.gameObject.AddComponent<Image>();
            barHit.color = new Color(1f, 1f, 1f, 0f);
            barHit.raycastTarget = true;
            var barDrag = bar.gameObject.AddComponent<GsPointer>();
            var cvRt = (RectTransform)cv.transform;
            bool dragging = false;
            Vector2 dragOff = Vector2.zero;
            barDrag.DownE = e =>
            {
                dragging = true;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cvRt, e.position, null, out var lp);
                dragOff = _box.anchoredPosition - lp;
            };
            barDrag.DragE = e =>
            {
                if (!dragging || _box == null) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cvRt, e.position, null, out var lp);
                var p = lp + dragOff;
                p.x = Mathf.Clamp(p.x, -Screen.width * 0.5f + W * 0.5f, Screen.width * 0.5f - W * 0.5f);
                p.y = Mathf.Clamp(p.y, -Screen.height * 0.5f + H * 0.5f, Screen.height * 0.5f - H * 0.5f);
                _box.anchoredPosition = p;
            };
            barDrag.UpE = e => dragging = false;

            var bl = GsUI.Img(bar, "line", new Color(1f, 1f, 1f, 0.05f));
            var blrt = bl.rectTransform;
            blrt.anchorMin = new Vector2(0f, 0f); blrt.anchorMax = new Vector2(1f, 0f);
            blrt.pivot = new Vector2(0.5f, 0f);
            blrt.offsetMin = Vector2.zero; blrt.offsetMax = new Vector2(0f, 1f);

            _barIcon = GsUI.TxtIn(bar, "i", "⚙", 12f, GsTheme.Accent, TextAlignmentOptions.Left, 11f, 0f, 0f, 0f);
            _barTitle = GsUI.TxtIn(bar, "t", "", 12.5f, GsTheme.Text, TextAlignmentOptions.Left, 31f, 0f, 32f, 0f);
            _barTitle.characterSpacing = 0.2f / 12.5f * 100f;

            var xRt = GsUI.Place(bar, "x", InW - 8f - 20f, (BarH - 20f) * 0.5f, 20f, 20f);
            var xBg = GsUI.Img(xRt, "bg", new Color(0f, 0f, 0f, 0f));
            var xbrt = xBg.rectTransform;
            xbrt.anchorMin = Vector2.zero; xbrt.anchorMax = Vector2.one;
            xbrt.offsetMin = Vector2.zero; xbrt.offsetMax = Vector2.zero;
            xBg.sprite = GsSprites.RoundRect(4); xBg.type = Image.Type.Sliced;
            xBg.raycastTarget = true;
            var xTx = GsUI.TxtIn(xRt, "t", "✕", 11f, GsTheme.TextDisabled, TextAlignmentOptions.Center);
            var xp = xBg.gameObject.AddComponent<GsPointer>();
            xp.ClickE = _ => Hide();
            xp.Enter = () => { xTx.color = GsTheme.Text; xBg.color = new Color(1f, 1f, 1f, 0.05f); };
            xp.Exit = () => { xTx.color = GsTheme.TextDisabled; xBg.color = new Color(0f, 0f, 0f, 0f); };

            // ---------------- 大字 LOGO ----------------
            float y = BarH + PadTop;
            // 不能设 FontStyles.Bold：字体是运行时 CreateFontAsset 出来的动态资产，没有 fontWeightTable，
            // 请求 weight 700 时拿不到字形，整行会直接不渲染。粗度靠字号 + 字距补。
            _logo = GsUI.TxtIn(_box, "logo", "GAMESENSE", 22f, Color.white,
                               TextAlignmentOptions.Center, PadH + 1f, y + 13f, PadH + 1f,
                               H - y - LogoH + 13f);   // 底边距是相对面板底，必须换算
            _logo.characterSpacing = 4.5f / 22f * 100f;
            _logo.overflowMode = TextOverflowModes.Overflow;
            // fontMaterial 是实例材质，用 0.08 描边模拟 CSS 的 font-weight:800，且不会波及别的文字
            var lm = _logo.fontMaterial;
            if (lm != null)
            {
                lm.EnableKeyword(ShaderUtilities.Keyword_Outline);
                lm.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.08f);
                lm.SetColor(ShaderUtilities.ID_OutlineColor, Color.white);
            }

            y += LogoH;
            Sep(y); y += 1f;

            // ---------------- 信息 4 行 ----------------
            float iy = y + 13f;
            InfoRow(0, iy + 0f);
            InfoRow(1, iy + 24f);
            InfoRow(2, iy + 48f);
            InfoRow(3, iy + 72f);
            y += InfoH;

            // ---------------- 版权 ----------------
            _copy = GsUI.TxtIn(_box, "copy", "", 11.5f, GsTheme.TextDisabled,
                               TextAlignmentOptions.Center, PadH + 1f, y + 11f, PadH + 1f, H - y - CopyH);
            _copy.characterSpacing = 0.2f / 11.5f * 100f;
            y += CopyH;

            Sep(y); y += 1f;
            y += RowsTop;

            // ---------------- 设置行 ----------------
            BuildAutoRow(y + RowH * 0);
            BuildLangRow(y + RowH * 1);
            BuildScaleRow(y + RowH * 2);
            BuildAnimRow(y + RowH * 3);
            BuildStyleRow(y + RowH * 4);

            RefreshLang();
            RefreshValues();
            ApplyAccentVisuals();

            _box.gameObject.SetActive(false);
        }

        void Sep(float y)
        {
            var s = GsUI.Img(_box, "sep", new Color(1f, 1f, 1f, 0.06f));
            var r = s.rectTransform;
            r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(0.5f, 1f);
            r.offsetMin = new Vector2(1f, -(y + 1f));
            r.offsetMax = new Vector2(-1f, -y);
            s.raycastTarget = false;
        }

        void InfoRow(int i, float y)
        {
            // 高度必须锁成 24，否则 b=0 会撑满到面板底，Left 对齐是垂直居中，整段文字会掉到面板中间
            _infoT[i] = GsUI.TxtIn(_box, "info" + i, "", 12.5f, GsTheme.TextSoft,
                                   TextAlignmentOptions.Left, PadH + 1f + 2f, y, 8f, H - y - 24f);
        }

        /// 一行信息：键半透明、值纯白加粗，用富文本连排所以不用算宽度
        void SetInfo(int i, string key, string fbKey, string val, bool translateVal, string valKey)
        {
            if (_infoT[i] == null) return;
            string k = string.IsNullOrEmpty(key) ? fbKey : GsI18n.T(key, fbKey);
            string v = translateVal ? GsI18n.T(valKey, val) : val;
            string sep = GsI18n.IsZh ? "：" : ": ";
            _infoT[i].text = "<color=#FFFFFFB8>" + k + sep + "</color><color=#FFFFFF>" + v + "</color>";   // 不用 <b>：动态字体无 weight 表，粗体会拿不到字形
        }

        /// 一行设置：返回行节点，顺带出左侧 label
        RectTransform SetRow(string name, float y, out TextMeshProUGUI lab)
        {
            var row = GsUI.Place(_box, name, PadH + 1f, y, BodyW, RowH);

            var hv = GsUI.Img(row, "hv", new Color(1f, 1f, 1f, 0f));
            var hrt = hv.rectTransform;
            hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
            hrt.offsetMin = Vector2.zero; hrt.offsetMax = Vector2.zero;
            hv.sprite = GsSprites.RoundRect(4); hv.type = Image.Type.Sliced;
            hv.raycastTarget = true;

            lab = GsUI.TxtIn(row, "l", "", 13f, GsTheme.Text, TextAlignmentOptions.Left,
                             8f, 0f, ValW + 18f, 0f);
            return row;
        }

        // ---- 自动保存 ----
        void BuildAutoRow(float y)
        {
            var row = SetRow("r_auto", y, out _labAuto);
            _autoSw = GsSwitch.Create(row, BodyW - 8f - GsTheme.SwitchW, (RowH - GsTheme.SwitchH) * 0.5f,
                                      _autoSave, v => { _autoSave = v; });
        }

        // ---- 语言 ----
        void BuildLangRow(float y)
        {
            _rowLang = SetRow("r_lang", y, out _labLang);
            _valLang = ValBox(_rowLang, "langVal", out _valLangBg, out _chevLang);
            ClickVal(_rowLang, _valLangBg, _chevLang, _valLang, () =>
            {
                var items = new List<GsOptItem>
                {
                    new GsOptItem { Text = "English", Sel = _langIdx == 0, Click = () => SetLang(0) },
                    new GsOptItem { Text = "中文",     Sel = _langIdx == 1, Click = () => SetLang(1) },
                };
                GsPopup.Show(_valLangBg.rectTransform, items, ValW, 30f);
            });
        }

        // ---- 菜单缩放 ----
        void BuildScaleRow(float y)
        {
            _rowScale = SetRow("r_scale", y, out _labScale);
            _valScale = ValBox(_rowScale, "scaleVal", out _valScaleBg, out _chevScale);
            ClickVal(_rowScale, _valScaleBg, _chevScale, _valScale, () =>
            {
                var items = new List<GsOptItem>();
                for (int i = 0; i < Scales.Length; i++)
                {
                    int ii = i;
                    items.Add(new GsOptItem
                    {
                        Text = Mathf.RoundToInt(Scales[ii] * 100f) + "%",
                        Sel = ii == _scaleIdx,
                        Click = () => SetScale(ii)
                    });
                }
                GsPopup.Show(_valScaleBg.rectTransform, items, ValW, 30f);
            });
        }

        // ---- 动画速度 ----
        void BuildAnimRow(float y)
        {
            var row = SetRow("r_anim", y, out _labAnim);
            float valW = 26f, gap = 10f, sw = 112f;
            float bx = BodyW - 2f - valW - gap - sw;

            _animSl = GsMiniSlider.Create(row, bx, (RowH - 14f) * 0.5f, sw, _anim, 0.5f, 2f,
                                          v => { _anim = v; GsTween.Speed = v; RefreshValues(); });
            _valAnim = GsUI.TxtIn(row, "av", "1.0", 12f, GsTheme.Text,
                                  TextAlignmentOptions.Right, BodyW - 2f - valW, 0f, 2f, 0f);
        }

        // ---- 样式色板 ----
        void BuildStyleRow(float y)
        {
            var row = SetRow("r_style", y, out _labStyle);
            float x = BodyW - 2f - (13f * 3f + 9f * 2f);
            for (int i = 0; i < 3; i++)
            {
                var c = GsTheme.Hex(Addr[i]);

                // 选中环：白 1px + 深底 2px
                var ringGo = GsUI.Place(row, "ring" + i, x - 3f, (RowH - 19f) * 0.5f, 19f, 19f);
                var ring = ringGo.gameObject.AddComponent<Image>();
                ring.color = new Color(1f, 1f, 1f, 0.8f);
                ring.sprite = GsSprites.Circle(19);
                ring.raycastTarget = false;
                var ring2 = GsUI.Img(ringGo, "in", GsTheme.Hex("#070B12"));
                var r2 = ring2.rectTransform;
                r2.anchorMin = Vector2.zero; r2.anchorMax = Vector2.one;
                r2.offsetMin = new Vector2(1f, 1f); r2.offsetMax = new Vector2(-1f, -1f);
                ring2.sprite = GsSprites.Circle(17);
                ring2.raycastTarget = false;
                _dotRing[i] = ringGo.gameObject;

                var d = GsUI.Place(row, "dot" + i, x, (RowH - 13f) * 0.5f, 13f, 13f);
                var di = d.gameObject.AddComponent<Image>();
                di.color = c;
                di.sprite = GsSprites.Circle(13);
                di.raycastTarget = true;
                _dot[i] = di;

                int ii = i;
                var ptr = d.gameObject.AddComponent<GsPointer>();
                ptr.ClickE = _ => SetAccent(ii);
                ptr.Enter = () => { if (_dot[ii] != null) _dot[ii].rectTransform.localScale = Vector3.one * 1.15f; };
                ptr.Exit = () => { if (_dot[ii] != null) _dot[ii].rectTransform.localScale = Vector3.one; };

                x += 13f + 9f;
            }
        }

        /// 152×26 的值框：文字左、箭头右
        TextMeshProUGUI ValBox(RectTransform row, string name, out Image bgOut, out TextMeshProUGUI chevOut)
        {
            var panel = GsUI.Panel(row, name, BodyW - 8f - ValW, (RowH - ValH) * 0.5f, ValW, ValH,
                                   GsTheme.Field, 4, new Color(1f, 1f, 1f, 0.055f), 1f);
            var holder = panel.rectTransform.parent as RectTransform;
            bgOut = panel;
            // 值框不接射线，让事件穿透到整行热区 hv，否则点在框上开不了下拉
            panel.raycastTarget = false;

            var t = GsUI.TxtIn(holder, "t", "", 12.5f, GsTheme.TextSoft, TextAlignmentOptions.Left, 8f, 0f, 22f, 0f);
            chevOut = GsUI.TxtIn(holder, "chev", "▾", 11f, GsTheme.TextDisabled, TextAlignmentOptions.Right, 0f, 0f, 8f, 0f);
            return t;
        }

        /// 点值框开下拉；整行 hover 时框边亮起
        void ClickVal(RectTransform row, Image bg, TextMeshProUGUI chev, TextMeshProUGUI txt, Action onClick)
        {
            var hover = row.Find("hv").GetComponent<Image>();
            var ptr = hover.gameObject.AddComponent<GsPointer>();
            ptr.ClickE = _ => onClick();
            ptr.Enter = () =>
            {
                hover.color = new Color(1f, 1f, 1f, 0.03f);
                if (bg != null) bg.color = new Color(1f, 1f, 1f, 0.055f);
                if (txt != null) txt.color = GsTheme.Text;
            };
            ptr.Exit = () =>
            {
                hover.color = new Color(1f, 1f, 1f, 0f);
                if (bg != null) bg.color = GsTheme.Field;
                if (txt != null) txt.color = GsTheme.TextSoft;
            };
        }

        // ---------------------------------------------------------------- 动作
        void SetLang(int i)
        {
            // 没有中文字形时不允许切中文：中文会走 TMP 全局 fallback，
            // 碰到游戏那个 [DON'T USE! SimSun-Chinese SDF] 会让游戏本地化流程崩溃
            if (i == 1 && !GsFonts.HasCjk)
            {
                GsPopup.Hide();
                RefreshLang();
                GsNotify.Toast("No CJK font, Chinese disabled", 2f);
                Debug.LogWarning("[Gamesense] 字体不含中文（" + GsFonts.Source + "），拒绝切中文");
                return;
            }

            _langIdx = i;
            GsI18n.SetLang(i == 1 ? "zh" : "en");
            PlayerPrefs.SetString("gs_lang", GsI18n.Lang);
            PlayerPrefs.Save();
            GsPopup.Hide();
            RefreshLang();
            RefreshValues();
            if (GsWindow.Instance != null) GsWindow.Instance.RebuildAll();
            GsNotify.Toast(i == 1 ? "语言：中文" : "Language: English", 1.6f);
        }

        void SetScale(int i)
        {
            _scaleIdx = Mathf.Clamp(i, 0, Scales.Length - 1);
            GsPopup.Hide();
            RefreshValues();
            PlayerPrefs.SetInt("gs_scale", _scaleIdx);
            PlayerPrefs.Save();
            // 所有画布一起改；改完主窗尺寸变了，靠它定位的两块浮窗要重新落位
            GsUI.SetUiScale(Scales[_scaleIdx]);
            GsEspPreview.Place();
            GsEspPreview.SetAvoid(_box);
            if (_box != null) _box.anchoredPosition = HomePos();
            // scale 写在 cfg 首部，所以改缩放也等于改配置 —— 不标脏这份改动就只在 PlayerPrefs 里
            GsAutoSave.Mark();
        }

        void SetAccent(int i)
        {
            _accentIdx = Mathf.Clamp(i, 0, Addr.Length - 1);
            GsTheme.SetAccent(GsTheme.Hex(Addr[_accentIdx]));
            PlayerPrefs.SetInt("gs_accent", _accentIdx);
            PlayerPrefs.Save();
            ApplyAccentVisuals();
            if (GsWindow.Instance != null) GsWindow.Instance.RebuildAll();
            // accent 同样写在 cfg 首部
            GsAutoSave.Mark();
        }

        // ---------------------------------------------------------------- 刷新
        void RefreshLang()
        {
            Set(_barTitle, "setTitle", "关于 Gamesense");
            Set(_copy, "swCopy", "Gamesense © 2026 79c1nt");
            SetInfo(0, "swUser", "用户名", "best user", false, null);
            SetInfo(1, "swBranch", "其余分支", BranchFallback(), true, BranchKey());
            SetInfo(2, "swUpdated", "关于更新", "2026.12.12", false, null);
            SetInfo(3, "swLicense", "授权有效期", "永久", true, "swLicenseVal");
            Set(_labAuto, "setAutoSave", "自动保存");
            Set(_labLang, "setLanguage", "语言");
            Set(_labScale, "setMenuScale", "菜单缩放");
            Set(_labAnim, "setAnimSpeed", "动画速度");
            Set(_labStyle, "setStyle", "样式");

        }

        /// 当前跑的是哪个分支 —— 看 cfg 根目录名。
        /// Plugin 把根指到 %APPDATA%\Gamesense（正式版）或 %APPDATA%\Gamesense-beta（测试版）；
        /// 预览工程没有 Plugin 注入，走 persistentDataPath 默认路径，按正式版显示。
        static bool IsBeta()
        {
            var r = GsConfigIO.Root;
            return !string.IsNullOrEmpty(r) && r.EndsWith("-beta", StringComparison.OrdinalIgnoreCase);
        }

        static string BranchKey() => IsBeta() ? "swBranchVal" : "swBranchMain";

        static string BranchFallback() => IsBeta() ? "预览版" : "正式版";
        static void Set(TextMeshProUGUI t, string key, string fb)
        {
            if (t == null) return;
            t.text = string.IsNullOrEmpty(key) ? fb : GsI18n.T(key, fb);
        }

        void RefreshValues()
        {
            if (_valLang != null) _valLang.text = _langIdx == 1 ? "中文" : "English";
            if (_valScale != null) _valScale.text = Mathf.RoundToInt(Scales[_scaleIdx] * 100f) + "%";
            if (_valAnim != null) _valAnim.text = _anim.ToString("0.0");
        }

        void ApplyAccentVisuals()
        {
            if (_barIcon != null) _barIcon.color = GsTheme.Accent;
            if (_animSl != null) _animSl.SetAccent();
            for (int i = 0; i < 3; i++)
                if (_dotRing[i] != null && _dotRing[i].activeSelf != (i == _accentIdx))
                    _dotRing[i].SetActive(i == _accentIdx);
        }
    }

    // ====================================================================
    // 迷你滑条：112×3 轨道 + 10px 白点（带 accent 光晕）+ 无自带数值框
    // ====================================================================
    public class GsMiniSlider : MonoBehaviour
    {
        public float Min = 0.5f, Max = 2f, Val = 1f;
        public Action<float> Changed;

        RectTransform _track, _fill, _dot;
        Image _fillImg, _dotImg, _halo;
        readonly int _uid = GsUI.NextUid();

        public static GsMiniSlider Create(RectTransform parent, float x, float y, float w,
                                          float val, float min, float max, Action<float> onCh)
        {
            var rt = GsUI.Place(parent, "sw_slider", x, y, w, 14f);
            var s = rt.gameObject.AddComponent<GsMiniSlider>();
            s.Min = min; s.Max = max; s.Val = Mathf.Clamp(val, min, max);
            s.Changed = onCh;

            var track = GsUI.Place(rt, "track", 0f, (14f - 3f) * 0.5f, w, 3f);
            var ti = track.gameObject.AddComponent<Image>();
            ti.color = GsTheme.Hex("#0B111C");
            ti.sprite = GsSprites.RoundRect(1);
            ti.type = Image.Type.Sliced;
            ti.raycastTarget = true;
            s._track = track;

            var fill = GsUI.Img(track, "fill", GsTheme.Accent);
            var fr = fill.rectTransform;
            fr.anchorMin = new Vector2(0f, 0f); fr.anchorMax = new Vector2(0f, 1f);
            fr.pivot = new Vector2(0f, 0.5f);
            fr.anchoredPosition = Vector2.zero;
            fr.sizeDelta = Vector2.zero;
            fill.sprite = GsSprites.RoundRect(1);
            fill.type = Image.Type.Sliced;
            fill.raycastTarget = false;
            s._fill = fr; s._fillImg = fill;

            // 光晕（box-shadow 0 0 0 2px accent .25）
            var halo = GsUI.Img(track, "halo", GsTheme.AccentA(0.25f));
            var hr = halo.rectTransform;
            hr.anchorMin = new Vector2(0f, 0.5f); hr.anchorMax = new Vector2(0f, 0.5f);
            hr.pivot = new Vector2(0.5f, 0.5f);
            hr.sizeDelta = new Vector2(14f, 14f);
            halo.sprite = GsSprites.Circle(14);
            halo.raycastTarget = false;
            s._halo = halo;

            var dot = GsUI.Img(track, "dot", Color.white);
            var dr = dot.rectTransform;
            dr.anchorMin = new Vector2(0f, 0.5f); dr.anchorMax = new Vector2(0f, 0.5f);
            dr.pivot = new Vector2(0.5f, 0.5f);
            dr.sizeDelta = new Vector2(10f, 10f);
            dot.sprite = GsSprites.Circle(10);
            dot.raycastTarget = false;
            s._dot = dr; s._dotImg = dot;

            var ptr = GsUI.Pointer(ti);
            ptr.DownE = e => { s.Drag(e); };
            ptr.DragE = e => { s.Drag(e); };

            s.ApplyVisual();
            return s;
        }

        void Drag(PointerEventData e)
        {
            var cam = e.pressEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_track, e.position, cam, out var local))
                return;
            float w = _track.sizeDelta.x;
            if (w <= 0.01f) return;
            float t = Mathf.Clamp01(local.x / w);
            float v = Mathf.Round(Mathf.Lerp(Min, Max, t) * 10f) / 10f;   // 0.1 步进
            if (Mathf.Approximately(v, Val)) return;
            Val = v;
            ApplyVisual();
            Changed?.Invoke(v);
        }

        public void SetValue(float v, bool notify)
        {
            Val = Mathf.Clamp(v, Min, Max);
            ApplyVisual();
            if (notify) Changed?.Invoke(Val);
        }

        public void SetAccent()
        {
            if (_fillImg != null) _fillImg.color = GsTheme.Accent;
            if (_halo != null) _halo.color = GsTheme.AccentA(0.25f);
        }

        void ApplyVisual()
        {
            if (_track == null) return;
            float w = _track.sizeDelta.x;
            float t = Mathf.InverseLerp(Min, Max, Val);
            float px = w * t;
            if (_fill != null) _fill.sizeDelta = new Vector2(px, 0f);
            if (_dot != null) _dot.anchoredPosition = new Vector2(px, 0f);
            if (_halo != null) _halo.rectTransform.anchoredPosition = new Vector2(px, 0f);
        }
    }
}
