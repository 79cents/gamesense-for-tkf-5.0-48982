// GsScriptDraw.cs — JS 脚本屏幕绘制覆盖层
//
// 脚本只负责往宿主丢纯数值命令（文字 / 线段 / 矩形），这里用对象池把它们画出来。
// 画布 sortingOrder=6900：压住游戏画面，但低于 ESP（7000）和菜单（8000），
// 所以打开菜单时菜单仍然盖在脚本绘制上面，不会抢焦点。
//
// 坐标系：脚本 API 使用屏幕像素，左上角为原点，x 向右、y 向下，和 canvas 网页习惯一致。
// 宿主内部按 GsUI.UiScale 换算成画布单位。
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsScriptDraw
    {
        const int MaxCommands = 600;
        const int MaxTexts = 120;
        const int MaxLines = 320;
        const int MaxRects = 160;
        const int MaxTextLen = 240;

        struct Cmd
        {
            public int Type;          // 0 text / 1 line / 2 rect
            public float X, Y, X2, Y2, W, H, Size, Thick;
            public Color Color;
            public string Text;
            public int Align;         // 0 left / 1 center / 2 right
        }

        static readonly List<Cmd> _cmds = new List<Cmd>(128);
        static Canvas _canvas;
        static readonly List<TextMeshProUGUI> _textPool = new List<TextMeshProUGUI>();
        static readonly List<Image> _linePool = new List<Image>();
        static readonly List<Image> _rectPool = new List<Image>();
        static int _fc;

        public static void BeginFrame()
        {
            _cmds.Clear();
        }

        public static void AddText(float x, float y, string text, float size, Color color, int align)
        {
            if (_cmds.Count >= MaxCommands || string.IsNullOrEmpty(text)) return;
            if (!Fit(x) || !Fit(y)) return;
            if (size < 6f) size = 6f;
            if (size > 72f) size = 72f;
            if (text.Length > MaxTextLen) text = text.Substring(0, MaxTextLen);
            _cmds.Add(new Cmd
            {
                Type = 0, X = x, Y = y, Text = text, Size = size,
                Color = color, Align = align
            });
        }

        public static void AddLine(float x1, float y1, float x2, float y2, Color color, float thick)
        {
            if (_cmds.Count >= MaxCommands) return;
            if (!Fit(x1) || !Fit(y1) || !Fit(x2) || !Fit(y2)) return;
            if (thick < 0.5f) thick = 0.5f;
            if (thick > 20f) thick = 20f;
            _cmds.Add(new Cmd
            {
                Type = 1, X = x1, Y = y1, X2 = x2, Y2 = y2,
                Thick = thick, Color = color
            });
        }

        public static void AddRect(float x, float y, float w, float h, Color color)
        {
            if (_cmds.Count >= MaxCommands) return;
            if (!Fit(x) || !Fit(y) || !Fit(w) || !Fit(h)) return;
            if (w < 0f) { x += w; w = -w; }
            if (h < 0f) { y += h; h = -h; }
            if (w <= 0f || h <= 0f) return;
            if (w > 20000f) w = 20000f;
            if (h > 20000f) h = 20000f;
            _cmds.Add(new Cmd { Type = 2, X = x, Y = y, W = w, H = h, Color = color });
        }

        static bool Fit(float v) => !float.IsNaN(v) && !float.IsInfinity(v) && Mathf.Abs(v) < 100000f;

        static void EnsureCanvas()
        {
            if (_canvas != null) return;
            _canvas = GsUI.MakeCanvas("GsScriptCanvas", 6950);
            Object.DontDestroyOnLoad(_canvas.gameObject);
            var ray = _canvas.GetComponent<GraphicRaycaster>();
            if (ray != null) ray.enabled = false;      // 纯展示层，不接鼠标事件
            var rt = (RectTransform)_canvas.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        }

        static TextMeshProUGUI GetText(int index)
        {
            while (_textPool.Count <= index && _textPool.Count < MaxTexts)
            {
                var go = new GameObject("js_t");
                var rt = go.AddComponent<RectTransform>();
                go.transform.SetParent(_canvas.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                var tx = go.AddComponent<TextMeshProUGUI>();
                tx.font = GsFonts.Main;
                tx.richText = false;
                tx.raycastTarget = false;
                tx.alignment = TextAlignmentOptions.TopLeft;
                tx.enableWordWrapping = false;
                tx.overflowMode = TextOverflowModes.Overflow;
                tx.horizontalAlignment = HorizontalAlignmentOptions.Left;
                tx.verticalAlignment = VerticalAlignmentOptions.Top;
                _textPool.Add(tx);
            }
            return index < _textPool.Count ? _textPool[index] : null;
        }

        static Image GetImage(List<Image> pool, int index, int cap)
        {
            while (pool.Count <= index && pool.Count < cap)
            {
                var go = new GameObject("js_i");
                var rt = go.AddComponent<RectTransform>();
                go.transform.SetParent(_canvas.transform, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                var img = go.AddComponent<Image>();
                img.color = Color.white;
                img.raycastTarget = false;
                pool.Add(img);
            }
            return index < pool.Count ? pool[index] : null;
        }

        /// <summary>帧末调用：消费本帧累积的命令并绘制。脚本里没调用 draw 的帧会全部隐藏。</summary>
        public static void Render()
        {
            _fc++;
            if (_cmds.Count == 0)
            {
                HideUnused();
                return;
            }
            EnsureCanvas();
            if (_canvas == null) return;
            float s = GsUI.UiScale > 0.0001f ? GsUI.UiScale : 1f;

            int ti = 0, li = 0, ri = 0;
            for (int i = 0; i < _cmds.Count; i++)
            {
                var c = _cmds[i];
                if (c.Type == 0)
                {
                    var tx = GetText(ti);
                    if (tx == null) continue;
                    tx.gameObject.SetActive(true);
                    var rt = tx.rectTransform;
                    tx.font = GsFonts.Main;
                    tx.fontSize = c.Size / s;
                    tx.color = c.Color;
                    tx.text = c.Text ?? "";
                    tx.alignment = c.Align == 1 ? TextAlignmentOptions.Top
                                 : c.Align == 2 ? TextAlignmentOptions.TopRight
                                 : TextAlignmentOptions.TopLeft;
                    rt.pivot = c.Align == 1 ? new Vector2(0.5f, 1f)
                              : c.Align == 2 ? new Vector2(1f, 1f)
                              : new Vector2(0f, 1f);
                    rt.anchoredPosition = new Vector2(c.X / s, -c.Y / s);
                    Vector2 pref = tx.GetPreferredValues(tx.text);
                    rt.sizeDelta = new Vector2(Mathf.Min(pref.x + 4f / s, 1600f), pref.y + 2f / s);
                    ti++;
                }
                else if (c.Type == 1)
                {
                    var img = GetImage(_linePool, li, MaxLines);
                    if (img == null) continue;
                    img.gameObject.SetActive(true);
                    img.sprite = null;
                    img.type = Image.Type.Simple;
                    img.color = c.Color;
                    float dx = (c.X2 - c.X) / s, dy = -(c.Y2 - c.Y) / s;
                    float len = Mathf.Sqrt(dx * dx + dy * dy);
                    var rt = img.rectTransform;
                    rt.pivot = new Vector2(0f, 0.5f);
                    rt.anchoredPosition = new Vector2(c.X / s, -c.Y / s);
                    rt.sizeDelta = new Vector2(len, c.Thick / s);
                    rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
                    li++;
                }
                else
                {
                    var img = GetImage(_rectPool, ri, MaxRects);
                    if (img == null) continue;
                    img.gameObject.SetActive(true);
                    img.sprite = null;
                    img.type = Image.Type.Simple;
                    img.color = c.Color;
                    var rt = img.rectTransform;
                    rt.pivot = new Vector2(0f, 1f);
                    rt.localRotation = Quaternion.identity;
                    rt.anchoredPosition = new Vector2(c.X / s, -c.Y / s);
                    rt.sizeDelta = new Vector2(c.W / s, c.H / s);
                    ri++;
                }
            }
            for (int i = ti; i < _textPool.Count; i++)
                if (_textPool[i] != null && _textPool[i].gameObject.activeSelf) _textPool[i].gameObject.SetActive(false);
            for (int i = li; i < _linePool.Count; i++)
                if (_linePool[i] != null && _linePool[i].gameObject.activeSelf) _linePool[i].gameObject.SetActive(false);
            for (int i = ri; i < _rectPool.Count; i++)
                if (_rectPool[i] != null && _rectPool[i].gameObject.activeSelf) _rectPool[i].gameObject.SetActive(false);
        }

        static void HideUnused()
        {
            for (int i = 0; i < _textPool.Count; i++)
                if (_textPool[i] != null && _textPool[i].gameObject.activeSelf) _textPool[i].gameObject.SetActive(false);
            for (int i = 0; i < _linePool.Count; i++)
                if (_linePool[i] != null && _linePool[i].gameObject.activeSelf) _linePool[i].gameObject.SetActive(false);
            for (int i = 0; i < _rectPool.Count; i++)
                if (_rectPool[i] != null && _rectPool[i].gameObject.activeSelf) _rectPool[i].gameObject.SetActive(false);
        }

        public static void Shutdown()
        {
            _cmds.Clear();
            if (_canvas != null) { Object.Destroy(_canvas.gameObject); _canvas = null; }
            _textPool.Clear(); _linePool.Clear(); _rectPool.Clear();
        }

        // ------------------------------------------------------------------ 颜色
        /// <summary>把脚本传入的 #RGB / #RRGGBB / #RRGGBBAA 解析成 Color；失败返回白。</summary>
        public static Color ParseColor(string s)
        {
            if (string.IsNullOrEmpty(s)) return Color.white;
            s = s.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            else if (s.StartsWith("0x") || s.StartsWith("0X")) s = s.Substring(2);
            if (s.Length == 3)
                s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            if (s.Length == 4)
                s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2], s[3], s[3] });
            if (s.Length != 6 && s.Length != 8) return Color.white;
            int r = Hex2(s, 0), g = Hex2(s, 2), b = Hex2(s, 4);
            int a = s.Length == 8 ? Hex2(s, 6) : 255;
            if (r < 0 || g < 0 || b < 0 || a < 0) return Color.white;
            return new Color(r / 255f, g / 255f, b / 255f, a / 255f);
        }

        static int Hex2(string s, int at)
        {
            int hi = Hex(s[at]), lo = Hex(s[at + 1]);
            if (hi < 0 || lo < 0) return -1;
            return (hi << 4) | lo;
        }

        static int Hex(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }
    }
}