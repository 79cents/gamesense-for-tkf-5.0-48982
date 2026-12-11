using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// uGUI 工厂：统一字体、圆角、颜色与绝对定位。
    /// 坐标约定与 CSS 相同——父节点左上角为原点、y 向下（SetRect）。
    /// 圆角用 4×4 超采样生成 9-slice，边缘有真抗锯齿，接近浏览器的 border-radius。
    /// </summary>
    public static class UiFactory
    {
        // ---------------- 字体 ----------------
        private static bool _fontsTried;
        private static TMP_FontAsset _font;      // 主字体（拉丁：Segoe UI，近似 HTML 的 Inter）
        private static TMP_FontAsset _cjk;       // 中文 fallback（等线）
        private static TMP_FontAsset _sym;       // 几何符号 fallback（Segoe UI Symbol：⚙ ◈ ▣ ◍ ✦ ⊕）
        private static Font _fLatin, _fCjk, _fSym;

        private static void EnsureFonts()
        {
            if (_fontsTried) return;
            _fontsTried = true;
            WarmUpTMP();

            _fLatin = Resources.Load<Font>("Fonts/segoeui");
            _fCjk = Resources.Load<Font>("Fonts/Deng");
            _fSym = Resources.Load<Font>("Fonts/seguisym");
            if (_fLatin == null) _fLatin = Resources.Load<Font>("Fonts/msyh");

            _font = Make(_fLatin, 48);
            _cjk = Make(_fCjk, 48);
            _sym = Make(_fSym, 64);

            if (_font == null)
            {
                _font = TMP_Settings.defaultFontAsset;
                if (_font == null) _font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            }
            if (_font != null)
            {
                var list = _font.fallbackFontAssetTable ?? new List<TMP_FontAsset>();
                if (_cjk != null && _cjk != _font && !list.Contains(_cjk)) list.Add(_cjk);
                if (_sym != null && _sym != _font && _sym != _cjk && !list.Contains(_sym)) list.Add(_sym);
                _font.fallbackFontAssetTable = list;
            }
        }

        /// <summary>TMP 首次使用前先跑一次组件初始化（FontEngine 就绪后才能建动态字体资产）。</summary>
        private static void WarmUpTMP()
        {
            try
            {
                var go = new GameObject("tmp_warmup", typeof(RectTransform));
                var t = go.AddComponent<TextMeshProUGUI>();
                t.text = "A";
                t.alignment = TextAlignmentOptions.Left;
                Object.Destroy(go);
            }
            catch { }
        }

        private static TMP_FontAsset Make(Font f, int sampling)
        {
            if (f == null) return null;
            try
            {
                var a = TMP_FontAsset.CreateFontAsset(
                    f, sampling, 7, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                    1024, 1024, AtlasPopulationMode.Dynamic, true);
                if (a != null) a.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                return a;
            }
            catch { return null; }
        }

        /// <summary>主字体（已挂中文 fallback）。</summary>
        public static TMP_FontAsset Font
        {
            get { EnsureFonts(); return _font; }
        }

        /// <summary>旧接口：中文 fallback 字体。</summary>
        public static TMP_FontAsset CjkFont
        {
            get { EnsureFonts(); return _cjk != null ? _cjk : _font; }
        }

        /// <summary>旧接口：Legacy Font。</summary>
        public static Font LegacyFont
        {
            get { EnsureFonts(); return _fLatin != null ? _fLatin : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        }

        // ---------------- 圆角 9-slice（超采样抗锯齿）----------------
        private static readonly Dictionary<int, Sprite> _rounded = new Dictionary<int, Sprite>();

        public static Sprite GetRounded(float radius)
        {
            int key = Mathf.RoundToInt(Mathf.Clamp(radius, 1f, 40f) * 4f);
            if (_rounded.TryGetValue(key, out var cached) && cached != null) return cached;

            float r = key / 4f;
            const int px = 128;                 // 贴图边长
            const int ss = 4;                   // 每像素 4×4 子采样
            var tex = new Texture2D(px, px, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "gs_round_" + r
            };
            var cols = new Color[px * px];
            for (int y = 0; y < px; y++)
            {
                for (int x = 0; x < px; x++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < ss; sy++)
                    {
                        for (int sx = 0; sx < ss; sx++)
                        {
                            float fx = x + (sx + 0.5f) / ss;
                            float fy = y + (sy + 0.5f) / ss;
                            if (InsideRoundRect(fx, fy, px, r)) hit++;
                        }
                    }
                    float a = hit / (float)(ss * ss);
                    cols[y * px + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(cols);
            tex.Apply(false, false);
            var spr = Sprite.Create(tex, new Rect(0, 0, px, px), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(r + 1, r + 1, r + 1, r + 1));
            spr.name = "gs_round_" + r;
            _rounded[key] = spr;
            return spr;
        }

        private static bool InsideRoundRect(float x, float y, int px, float r)
        {
            float cx = Mathf.Clamp(x, r, px - r);
            float cy = Mathf.Clamp(y, r, px - r);
            float dx = x - cx, dy = y - cy;
            return dx * dx + dy * dy <= r * r;
        }

        // ---------- 小尺寸精确圆角：9-slice 在 17px 高的胶囊上会把圆角压扁，这里按真实尺寸出图 ----------
        private static readonly Dictionary<string, Sprite> _pill = new Dictionary<string, Sprite>();

        public static Sprite GetPill(int w, int h, float radius)
        {
            int tw = Mathf.Max(2, w), th = Mathf.Max(2, h);
            float r = Mathf.Clamp(radius, 0f, Mathf.Min(tw, th) * 0.5f);
            string key = tw + "x" + th + "_" + Mathf.RoundToInt(r * 4f);
            if (_pill.TryGetValue(key, out var cached) && cached != null) return cached;

            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "gs_pill_" + key
            };
            var cols = new Color[tw * th];
            for (int y = 0; y < th; y++)
            {
                for (int x = 0; x < tw; x++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < 4; sy++)
                    {
                        for (int sx = 0; sx < 4; sx++)
                        {
                            float fx = x + (sx + 0.5f) / 4f;
                            float fy = y + (sy + 0.5f) / 4f;
                            float cx = Mathf.Clamp(fx, r, tw - r);
                            float cy = Mathf.Clamp(fy, r, th - r);
                            float dx = fx - cx, dy = fy - cy;
                            if (dx * dx + dy * dy <= r * r) hit++;
                        }
                    }
                    cols[y * tw + x] = new Color(1f, 1f, 1f, hit / 16f);
                }
            }
            tex.SetPixels(cols);
            tex.Apply(false, false);
            var spr = Sprite.Create(tex, new Rect(0, 0, tw, th), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect);
            spr.name = "gs_pill_" + key;
            _pill[key] = spr;
            return spr;
        }

        /// <summary>精确尺寸圆角块（胶囊开关 / 圆点专用，不走 9-slice）。</summary>
        public static Image RoundExact(Transform parent, string name, Color color, float radius, float w, float h)
        {
            int iw = Mathf.Max(2, Mathf.RoundToInt(w));
            int ih = Mathf.Max(2, Mathf.RoundToInt(h));
            var go = CreateRectChild(parent, name);
            var img = go.AddComponent<Image>();
            img.sprite = GetPill(iw, ih, radius);
            img.type = UnityEngine.UI.Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            SetRect((RectTransform)img.transform, 0f, 0f, iw, ih);
            return img;
        }

        // ---------------- 径向渐变（CSS radial-gradient 近似：侧窗预览舞台、立绘脚底投影）----------------
        private static readonly Dictionary<string, Sprite> _radial = new Dictionary<string, Sprite>();

        /// <summary>椭圆径向渐变贴图：中心色 c0 → 58% 处 c1 → 边缘 c2（不平铺，按目标尺寸拉伸）。</summary>
        public static Sprite GetRadial(int w, int h, Color c0, Color c1, Color c2, float cxFrac, float cyFracTop,
            float rxPx, float ryPx)
        {
            string key = "r" + w + "x" + h + "_" + c0 + c1 + c2 + cxFrac + cyFracTop + rxPx + ryPx;
            if (_radial.TryGetValue(key, out var cached) && cached != null) return cached;

            int tw = Mathf.Max(4, w), th = Mathf.Max(4, h);
            var tex = new Texture2D(tw, th, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                name = "gs_radial"
            };
            var cols = new Color[tw * th];
            float cx = cxFrac * tw;
            float cy = (1f - cyFracTop) * th;      // Unity 纹理 y 向上，CSS 的 top% 要翻过来
            for (int y = 0; y < th; y++)
            {
                for (int x = 0; x < tw; x++)
                {
                    float dx = (x + 0.5f - cx) / Mathf.Max(1f, rxPx);
                    float dy = (y + 0.5f - cy) / Mathf.Max(1f, ryPx);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    cols[y * tw + x] = d <= 0.58f
                        ? Color.Lerp(c0, c1, d / 0.58f)
                        : Color.Lerp(c1, c2, Mathf.Clamp01((d - 0.58f) / 0.42f));
                }
            }
            tex.SetPixels(cols);
            tex.Apply(false, false);
            var spr = Sprite.Create(tex, new Rect(0, 0, tw, th), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect);
            _radial[key] = spr;
            return spr;
        }

        // ---------------- 节点与定位 ----------------
        public static GameObject CreateRectChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.localScale = Vector3.one;
            r.localRotation = Quaternion.identity;
            r.localPosition = Vector3.zero;
            r.anchorMin = new Vector2(0.5f, 0.5f);
            r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            return go;
        }

        /// <summary>左上角锚点的容器（CSS 绝对定位语义）。</summary>
        public static RectTransform Panel(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = CreateRectChild(parent, name);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
            return rt;
        }

        /// <summary>按父容器左上角坐标摆放（可改尺寸）。</summary>
        public static void SetRect(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
        }

        /// <summary>
        /// 把 anchor=(0,1)、pivot=(0,1) 的浮层放到屏幕坐标的左上角位置。
        /// 走 canvas 本地坐标换算，CanvasScaler 缩放（含自适应）下也不会错位。
        /// </summary>
        public static void PlaceScreenTopLeft(RectTransform popup, Transform layer, float screenX, float screenTopY)
        {
            var canvasRt = layer as RectTransform;
            if (canvasRt == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt,
                    new Vector2(screenX, screenTopY), null, out var local)) return;
            float left = local.x + canvasRt.rect.width * 0.5f;
            float top = canvasRt.rect.height * 0.5f - local.y;
            popup.anchoredPosition = new Vector2(left, -top);
        }

        /// <summary>铺满父容器。</summary>
        public static RectTransform Stretch(GameObject go)        {
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.pivot = new Vector2(0.5f, 0.5f);
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            return r;
        }

        // ---------------- 文本 ----------------
        /// <summary>.combo / .slider 之外的普通文本：左对齐、溢出可见、按 CSS 字号。</summary>
        public static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, float x = 0, float y = 0, float w = 0, float h = 0)
        {
            var t = TextBase(parent, name, text, size, color, align, x, y, w, h);
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        /// <summary>单行 + 超宽省略号（对应 CSS white-space:nowrap;overflow:hidden;text-overflow:ellipsis）。</summary>
        public static TextMeshProUGUI Ellipsis(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, float x = 0, float y = 0, float w = 0, float h = 0)
        {
            var t = TextBase(parent, name, text, size, color, align, x, y, w, h);
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            return t;
        }

        private static TextMeshProUGUI TextBase(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align, float x, float y, float w, float h)
        {
            var go = CreateRectChild(parent, name);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.font = Font != null ? Font : TMP_Settings.defaultFontAsset;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.richText = false;
            t.extraPadding = false;
            ApplyFontMetrics(t);
            if (w > 0 || h > 0) SetRect((RectTransform)t.transform, x, y, w, h);
            return t;
        }

        /// <summary>改文本时保持省略号模式（TMP 改 text 后 overflow 会被重置成 Overflow）。</summary>
        public static void SetTextEllipsis(TMP_Text t, string s)
        {
            if (t == null) return;
            t.text = s;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
        }

        /// <summary>单行文本按行高垂直居中：TMP 默认基线偏下，这里压掉多余行距。</summary>
        public static void ApplyFontMetrics(TMP_Text t)
        {
            t.lineSpacing = 0f;
            t.characterSpacing = 0f;
            t.wordSpacing = 0f;
            t.paragraphSpacing = 0f;
            t.margin = Vector4.zero;
            t.enableAutoSizing = false;
        }

        // 旧接口（布局组老代码还会用到）
        public static TextMeshProUGUI CreateText(GameObject host, string text, int fontSize = 13,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = host.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = fontSize;
            t.font = Font != null ? Font : TMP_Settings.defaultFontAsset;
            t.alignment = AnchorToTMP(align);
            t.color = Color.white;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false;
            ApplyFontMetrics(t);
            return t;
        }

        public static TextMeshProUGUI CreateTextChild(Transform parent, string name, string text, int fontSize = 13,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var go = CreateRectChild(parent, name);
            return CreateText(go, text, fontSize, align);
        }

        public static TextAlignmentOptions AnchorToTMP(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Left;
            }
        }

        // ---------------- 图形 ----------------
        public static Image Image(Transform parent, string name, Color color, bool raycast = false)
        {
            var go = CreateRectChild(parent, name);
            var img = go.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        public static Image CreateImage(GameObject host, Color color, bool raycast = true)
        {
            var img = host.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>实心圆角块（9-slice，超采样 AA）。</summary>
        public static Image Round(Transform parent, string name, Color color, float radius, bool raycast = false)
        {
            var img = Image(parent, name, color, raycast);
            img.sprite = GetRounded(radius);
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            return img;
        }

        public static Image CreateRounded(GameObject host, Color color, bool raycast = true, float radius = 8)
        {
            var img = CreateImage(host, color, raycast);
            img.sprite = GetRounded(radius);
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            return img;
        }

        /// <summary>
        /// 1px 边框 + 填充（对应 CSS border + border-radius）：
        /// 外层铺边框色，内层内缩 borderW 铺填充色，两层都带圆角 AA。
        /// 返回内层（内容容器）。
        /// </summary>
        public static RectTransform Bordered(Transform parent, string name, Color fill, Color border,
            float radius, float borderW, float x, float y, float w, float h)
        {
            var outer = Round(parent, name, border, radius, false);
            SetRect((RectTransform)outer.transform, x, y, w, h);
            var inner = Round(outer.transform, "Fill", fill, Mathf.Max(0.5f, radius - borderW), false);
            SetRect((RectTransform)inner.transform, borderW, borderW, w - borderW * 2f, h - borderW * 2f);
            return (RectTransform)inner.transform;
        }

        /// <summary>1px 分隔线（CSS border-top:1px solid）。</summary>
        public static Image Line(Transform parent, string name, Color color, float x, float y, float w)
        {
            var img = Image(parent, name, color, false);
            SetRect((RectTransform)img.transform, x, y, w, 1f);
            return img;
        }

        // ---------------- 按钮 ----------------
        public static Button Button(GameObject host, System.Action onClick, bool blockDrag = true)
        {
            var img = host.GetComponent<Image>();
            if (img == null)
            {
                // 容器上临时补一个透明可点层：绝不能是默认白图，否则整块变白
                img = host.AddComponent<Image>();
                img.color = new Color(0f, 0f, 0f, 0f);
            }
            img.raycastTarget = true;
            var btn = host.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onClick?.Invoke());
            // 按钮吞掉拖拽：从按钮上按下不会把整窗拖走（HTML 里也排除了 button）
            if (blockDrag && host.GetComponent<GsDragBlocker>() == null) host.AddComponent<GsDragBlocker>();
            return btn;
        }

        public static Button CreateButton(GameObject host, System.Action onClick) => Button(host, onClick);

        /// <summary>让一个透明块接收点击（用于整行点击、开关命中区）。</summary>
        public static Button Hit(Transform parent, string name, float x, float y, float w, float h,
            System.Action onClick, bool blockDrag = true)
        {
            var img = Image(parent, name, new Color(0, 0, 0, 0), true);
            SetRect((RectTransform)img.transform, x, y, w, h);
            return Button(img.gameObject, onClick, blockDrag);
        }

        // ---------------- 旧布局组接口（保留兼容）----------------
        public static HorizontalLayoutGroup AddHLayout(GameObject go, int padL, int padR, int padT, int padB,
            int spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var g = go.AddComponent<HorizontalLayoutGroup>();
            g.padding = new RectOffset(padL, padR, padT, padB);
            g.spacing = spacing;
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = false;
            return g;
        }

        public static VerticalLayoutGroup AddVLayout(GameObject go, int padL, int padR, int padT, int padB,
            int spacing, TextAnchor align = TextAnchor.UpperLeft)
        {
            var g = go.AddComponent<VerticalLayoutGroup>();
            g.padding = new RectOffset(padL, padR, padT, padB);
            g.spacing = spacing;
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            g.childForceExpandWidth = false;
            g.childForceExpandHeight = false;
            return g;
        }

        public static LayoutElement AddLayoutElement(GameObject go, float? width = null, float? height = null,
            float flexW = 0, float flexH = 0)
        {
            var le = go.AddComponent<LayoutElement>();
            if (width.HasValue) le.preferredWidth = width.Value;
            if (height.HasValue) le.preferredHeight = height.Value;
            le.flexibleWidth = flexW;
            le.flexibleHeight = flexH;
            return le;
        }
    }
}
