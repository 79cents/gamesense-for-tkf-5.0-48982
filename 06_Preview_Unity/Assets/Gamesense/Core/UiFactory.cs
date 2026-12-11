using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// uGUI 最小工厂（预览台用 Legacy Text，零包依赖）。
    /// 规范：每个文本/图片独立子节点，同一 GameObject 不挂第二个 Graphic；
    /// 布局一律锚点拉伸 + 布局组，不靠手动绝对坐标。
    /// 回灌插件时把 CreateText 换成 TextMeshProUGUI 即可。
    /// </summary>
    public static class UiFactory
    {
        private static Font _font;
        private static TMP_FontAsset _cjkFont;
        private static readonly System.Collections.Generic.Dictionary<float, Sprite> _rounded =
            new System.Collections.Generic.Dictionary<float, Sprite>();

        /// <summary>运行时从 Resources/Fonts/msyh 生成中文字体资产，失败则回退内置。</summary>
        public static TMP_FontAsset CjkFont
        {
            get
            {
                if (_cjkFont != null) return _cjkFont;
                var f = Resources.Load<Font>("Fonts/msyh");
                if (f != null)
                {
                    try
                    {
                        _cjkFont = TMP_FontAsset.CreateFontAsset(f);
                        // Static 模式运行时不会动态加字，中文必缺；切 Dynamic 由源字体实时光栅化。
                        if (_cjkFont != null)
                            _cjkFont.atlasPopulationMode = TMPro.AtlasPopulationMode.Dynamic;
                    }
                    catch { _cjkFont = null; }
                }
                return _cjkFont;
            }
        }

        /// <summary>运行时生成 9-slice 圆角白图，按半径缓存；Image.color 染色。</summary>
        public static Sprite GetRounded(float radius)
        {
            if (_rounded.TryGetValue(radius, out var cached)) return cached;
            const int px = 64;
            var tex = new Texture2D(px, px, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var clear = new Color(0, 0, 0, 0);
            var white = Color.white;
            float r = Mathf.Clamp(radius, 0.5f, px * 0.5f);
            var cols = new Color[px * px];
            for (int y = 0; y < px; y++)
            {
                for (int x = 0; x < px; x++)
                {
                    bool inside = true;
                    // 四角圆心，落在角方形区则按圆弧裁剪
                    if (x < r && y < r) inside = (x - r) * (x - r) + (y - r) * (y - r) <= r * r;
                    else if (x >= px - r && y < r) inside = (x - (px - r)) * (x - (px - r)) + (y - r) * (y - r) <= r * r;
                    else if (x < r && y >= px - r) inside = (x - r) * (x - r) + (y - (px - r)) * (y - (px - r)) <= r * r;
                    else if (x >= px - r && y >= px - r) inside = (x - (px - r)) * (x - (px - r)) + (y - (px - r)) * (y - (px - r)) <= r * r;
                    cols[y * px + x] = inside ? white : clear;
                }
            }
            tex.SetPixels(cols);
            tex.Apply();
            var border = new Vector4(r, r, r, r);
            var sprite = Sprite.Create(tex, new Rect(0, 0, px, px), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, border);
            _rounded[radius] = sprite;
            return sprite;
        }

        public static Font Font
        {
            get
            {
                if (_font != null) return _font;
                _font = Resources.Load<Font>("Fonts/msyh");
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                return _font;
            }
        }

        public static GameObject CreateRectChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            go.transform.SetParent(parent, false);
            var r = (RectTransform)go.transform;
            r.localPosition = Vector3.zero;
            r.localRotation = Quaternion.identity;
            r.localScale = Vector3.one;
            r.anchorMin = new Vector2(0.5f, 0.5f);
            r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            return go;
        }

        public static RectTransform Stretch(GameObject go)
        {
            var r = go.GetComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            return r;
        }

        private static TextAlignmentOptions AnchorToTMP(TextAnchor a) => a switch
        {
            TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
            TextAnchor.UpperCenter => TextAlignmentOptions.Top,
            TextAnchor.UpperRight => TextAlignmentOptions.TopRight,
            TextAnchor.MiddleLeft => TextAlignmentOptions.Left,
            TextAnchor.MiddleCenter => TextAlignmentOptions.Center,
            TextAnchor.MiddleRight => TextAlignmentOptions.Right,
            TextAnchor.LowerLeft => TextAlignmentOptions.BottomLeft,
            TextAnchor.LowerCenter => TextAlignmentOptions.Bottom,
            TextAnchor.LowerRight => TextAlignmentOptions.BottomRight,
            _ => TextAlignmentOptions.Left
        };

        public static TMP_Text CreateText(GameObject host, string text, int fontSize = 13,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = host.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = fontSize;
            t.alignment = AnchorToTMP(align);
            t.color = Color.white;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false;
            t.fontStyle = FontStyles.Normal;
            if (CjkFont != null) t.font = CjkFont;
            return t;
        }

        public static TMP_Text CreateTextChild(Transform parent, string name, string text, int fontSize = 13,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var go = CreateRectChild(parent, name);
            return CreateText(go, text, fontSize, align);
        }

        public static Image CreateImage(GameObject host, Color color, bool raycast = true)
        {
            var img = host.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        // uGUI 无内置圆角：程序化 9-slice 圆角 sprite，radius 为角半径（像素）。
        public static Image CreateRounded(GameObject host, Color color, bool raycast = true, float radius = 8)
        {
            var img = CreateImage(host, color, raycast);
            img.sprite = GetRounded(radius);
            img.type = Image.Type.Sliced;
            return img;
        }

        public static Button CreateButton(GameObject host, System.Action onClick)
        {
            var img = host.GetComponent<Image>();
            if (img == null) img = host.AddComponent<Image>();
            img.raycastTarget = true;
            var btn = host.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());
            return btn;
        }

        public static HorizontalLayoutGroup AddHLayout(GameObject go, int padL, int padR, int padT, int padB,
            int spacing, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var g = go.AddComponent<HorizontalLayoutGroup>();
            g.padding = new RectOffset(padL, padR, padT, padB);
            g.spacing = spacing;
            g.childAlignment = align;
            g.childControlWidth = true;
            g.childControlHeight = true;
            // 不强制拉伸：固定尺寸子节点按 preferred，弹性子节点用 LayoutElement.flexibleWidth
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
