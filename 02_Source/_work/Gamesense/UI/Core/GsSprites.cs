// GsSprites.cs — 程序化生成贴图，避免往工程里塞图
// 圆角矩形用九宫格，圆用实心贴图；全部按参数缓存
using System.Collections.Generic;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsSprites
    {
        static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();
        static Sprite _white;

        /// 1x1 白色，配 Image.color 用
        public static Sprite White
        {
            get
            {
                if (_white != null) return _white;
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                tex.hideFlags = HideFlags.HideAndDontSave;
                _white = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 100f);
                _white.hideFlags = HideFlags.HideAndDontSave;
                return _white;
            }
        }

        /// 圆角矩形（白色，九宫格）。radius 是 CSS 里的 border-radius
        public static Sprite RoundRect(int radius)
        {
            if (radius < 1) radius = 1;
            string key = "rr" + radius;
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            int pad = radius + 1;
            int size = pad * 2 + 4;          // 中间留 4px 可拉伸
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 找最近的四角圆心
                    float cx = x < pad ? radius : (x >= size - pad ? size - 1 - radius : x);
                    float cy = y < pad ? radius : (y >= size - pad ? size - 1 - radius : y);
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    float a = Mathf.Clamp01(radius + 0.5f - d);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();

            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f,
                                   0, SpriteMeshType.FullRect,
                                   new Vector4(pad, pad, pad, pad));
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 实心圆，直径 d 像素
        public static Sprite Circle(int d)
        {
            if (d < 2) d = 2;
            string key = "ci" + d;
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            var tex = new Texture2D(d, d, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            float r = d * 0.5f;
            var px = new Color32[d * d];
            for (int y = 0; y < d; y++)
            {
                for (int x = 0; x < d; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(r - dist + 0.5f);
                    px[y * d + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, d, d), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 圆环（色点选中态）
        public static Sprite Ring(int d, int thickness)
        {
            if (d < 4) d = 4;
            string key = "rg" + d + "_" + thickness;
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            var tex = new Texture2D(d, d, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            float r = d * 0.5f;
            float inner = r - thickness;
            var px = new Color32[d * d];
            for (int y = 0; y < d; y++)
            {
                for (int x = 0; x < d; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float outerA = Mathf.Clamp01(r - dist + 0.5f);
                    float innerA = Mathf.Clamp01(inner - dist + 0.5f);
                    float a = Mathf.Clamp01(outerA - innerA);
                    px[y * d + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, d, d), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 1px 竖分隔线 / 横线都可以直接用 White 拉伸
        public static Sprite Line => White;

        static string CK(Color c) => ((int)(c.r * 255f)) + "-" + ((int)(c.g * 255f)) + "-"
                                   + ((int)(c.b * 255f)) + "-" + ((int)(c.a * 255f));

        /// 竖直渐变（1px 宽），用来铺预览台底
        public static Sprite VGrad(Color top, Color bottom)
        {
            string key = "vg" + CK(top) + "_" + CK(bottom);
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            const int H = 64;
            var tex = new Texture2D(1, H, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[H];
            for (int y = 0; y < H; y++)
            {
                // 纹理第 0 行在底部
                px[y] = Color.Lerp(bottom, top, y / (float)(H - 1));
            }
            tex.SetPixels32(px);
            tex.Apply();

            var sp = Sprite.Create(tex, new Rect(0, 0, 1, H), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 水平一条：中间亮两端全透明（预览台地平线）。白色，alpha 由 Image.color 控
        public static Sprite HGlow()
        {
            const string key = "hg";
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            const int W = 96;
            var tex = new Texture2D(W, 1, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[W];
            for (int x = 0; x < W; x++)
            {
                float t = x / (float)(W - 1);
                float d = Mathf.Abs(t - 0.5f) * 2f;      // 0 中心 / 1 两端
                float a = 1f - d;
                a = a * a;
                px[x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply();

            var sp = Sprite.Create(tex, new Rect(0, 0, W, 1), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 径向渐变：中心实、边缘透明，用于预览台底部的柔光团
        public static Sprite Radial(int size = 128)
        {
            string key = "rd" + size;
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float a = Mathf.Clamp01(1f - d);
                    a = Mathf.Pow(a, 1.6f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();

            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 柔边阴影：圆角矩形向外模糊 blur 像素
        public static Sprite SoftShadow(int radius, int blur, float strength = 0.55f)
        {
            string key = "sh" + radius + "_" + blur + "_" + Mathf.RoundToInt(strength * 100f);
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            int pad = radius + blur;
            int size = pad * 2 + 8;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[size * size];
            float halfInner = size * 0.5f - pad;   // 中间实心区半宽
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 到圆角矩形边界的距离
                    float cx = Mathf.Abs(x + 0.5f - size * 0.5f);
                    float cy = Mathf.Abs(y + 0.5f - size * 0.5f);
                    float dx = Mathf.Max(0f, cx - (halfInner - radius));
                    float dy = Mathf.Max(0f, cy - (halfInner - radius));
                    float d = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    float a = d <= 0f ? 1f : Mathf.Clamp01(1f - d / blur);
                    a = Mathf.Pow(a, 1.7f) * strength;
                    px[y * size + x] = new Color32(0, 0, 0, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f,
                                   0, SpriteMeshType.FullRect,
                                   new Vector4(pad, pad, pad, pad));
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }

        /// 程序化齿轮图标（8 齿 + 中心孔），避免字体缺字时 "⚙" 渲染成小圆点
        public static Sprite GearIcon(int size = 48)
        {
            if (size < 12) size = 12;
            string key = "gear" + size;
            if (_cache.TryGetValue(key, out var s) && s != null) return s;

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var px = new Color32[size * size];
            float c = size * 0.5f;
            float rBase = size * 0.285f;
            float rTip = size * 0.435f;
            float rHole = size * 0.115f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float th = Mathf.Atan2(dy, dx);
                    // 8 个齿：cos(8θ) 的尖峰处外扩到齿顶
                    float k = Mathf.Clamp01(Mathf.Cos(th * 8f));
                    k = k * k; k = k * k;                 // ^4，让齿宽窄一些
                    float outer = rBase + (rTip - rBase) * k;
                    float aOut = Mathf.Clamp01(outer - r + 0.5f);
                    float aIn = Mathf.Clamp01(r - rHole + 0.5f);
                    float a = aOut * aIn;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _cache[key] = sp;
            return sp;
        }
    }
}
