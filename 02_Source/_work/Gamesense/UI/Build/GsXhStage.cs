// GsXhStage.cs — 准星实时预览台，对应 CSS 的 .xh-stage
// 读同卡内 xhOn / xhStyle / xhColor / xhSize / xhThick / xhGap / xhOutline 七个控件，改哪个立刻重画
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsXhStage : MonoBehaviour
    {
        /// 占用的总高度（台高 + 上下间距）
        public static float Total => GsTheme.XhH + GsTheme.XhMt + GsTheme.XhMb;

        CardDef _card;
        RectTransform _root;

        RectTransform _vt, _vb, _hl, _hr, _dot, _ring, _chev;
        Image _vtC, _vbC, _hlC, _hrC, _dotC, _ringC;
        Image _chvLc, _chvTc, _chvLk, _chvTk;
        Image _vtK, _vbK, _hlK, _hrK, _dotK, _ringK;
        GameObject _offGo;
        Image[] _colA, _blkA;

        // ---------------------------------------------------------------- 创建
        public static GsXhStage Create(RectTransform inner, CardDef card, float y, float w)
        {
            var rt = GsUI.Place(inner, "xhStage", 0f, y + GsTheme.XhMt, w, GsTheme.XhH);
            var st = rt.gameObject.AddComponent<GsXhStage>();
            st._card = card;
            st._root = rt;
            st.Build(w);
            st.Refresh();
            return st;
        }

        void Build(float w)
        {
            float H = GsTheme.XhH;

            // 1px 内描边
            var bc = GsUI.Img(_root, "bc", GsTheme.RowSep);
            Stretch(bc.rectTransform, 0f, 0f);
            bc.sprite = GsSprites.RoundRect(6); bc.type = Image.Type.Sliced; bc.raycastTarget = false;

            // 底：竖直渐变
            var bg = GsUI.Img(_root, "bg", Color.white);
            Stretch(bg.rectTransform, 1f, 1f);
            bg.sprite = GsSprites.VGrad(GsTheme.XhBgTop, GsTheme.XhBgBottom);
            bg.type = Image.Type.Simple; bg.raycastTarget = false;

            // 底部柔光（CSS: radial-gradient(135% 92% at 50% 120%)）
            var glow = GsUI.Img(_root, "glow", GsTheme.XhGlow);
            var grt = glow.rectTransform;
            Center(grt);
            grt.sizeDelta = new Vector2(w * 2.7f, H * 1.84f);
            grt.anchoredPosition = new Vector2(0f, -(H * 0.5f) - 26f);
            glow.sprite = GsSprites.Radial(); glow.type = Image.Type.Simple; glow.raycastTarget = false;

            // 地平线
            var hz = GsUI.Img(_root, "horizon", new Color(1f, 1f, 1f, GsTheme.XhHorizonA));
            var hrt = hz.rectTransform;
            Center(hrt);
            hrt.sizeDelta = new Vector2(w - 2f, 1f);
            hrt.anchoredPosition = new Vector2(0f, -(H * 0.5f) + GsTheme.XhHorizonY);
            hz.sprite = GsSprites.HGlow(); hz.type = Image.Type.Simple; hz.raycastTarget = false;

            // 超出部分裁掉（柔光团会溢出）
            var mask = gameObject.AddComponent<RectMask2D>();
            mask.padding = Vector4.zero;

            // ---- 准星本体 ----
            _vt = Part("vt"); _vtC = Plate(_vt, "k", out _vtK);
            _vb = Part("vb"); _vbC = Plate(_vb, "k", out _vbK);
            _hl = Part("hl"); _hlC = Plate(_hl, "k", out _hlK);
            _hr = Part("hr"); _hrC = Plate(_hr, "k", out _hrK);
            _dot = Part("dot"); _dotC = Plate(_dot, "k", out _dotK);
            _ring = Part("ring"); _ringC = Plate(_ring, "k", out _ringK);

            // 箭头：两条边拼成 Γ，整体转 45° 变 ∧
            _chev = Part("chev");
            _chev.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _chvLk = Edge(_chev, "kl", true, new Vector2(-1f, 0f), GsTheme.XhOutline);
            _chvTk = Edge(_chev, "kt", false, new Vector2(0f, 1f), GsTheme.XhOutline);
            _chvLc = Edge(_chev, "cl", true, Vector2.zero, Color.white);
            _chvTc = Edge(_chev, "ct", false, Vector2.zero, Color.white);

            // "准星未显示"
            var off = GsUI.TxtIn(_root, "off", GsI18n.T("xhPrevOff", "Crosshair hidden"), GsTheme.XhOffFs,
                                 GsTheme.TextDisabled, TextAlignmentOptions.Center, 0f, 0f, 0f, 0f);
            var ort = off.rectTransform;
            ort.anchorMin = new Vector2(0f, 0.5f); ort.anchorMax = new Vector2(1f, 0.5f);
            ort.pivot = new Vector2(0.5f, 0.5f);
            ort.offsetMin = new Vector2(0f, -10f); ort.offsetMax = new Vector2(0f, 10f);
            _offGo = off.gameObject;
            _offGo.SetActive(false);

            _colA = new[] { _vtC, _vbC, _hlC, _hrC, _dotC, _ringC, _chvLc, _chvTc };
            _blkA = new[] { _vtK, _vbK, _hlK, _hrK, _dotK, _ringK, _chvLk, _chvTk };
        }

        // ---------------------------------------------------------------- 刷新
        public void Refresh()
        {
            if (_card == null) return;

            bool  on      = GetOn("xhOn", true);
            int   style   = GetIdx("xhStyle", 1);      // 0 Dot / 1 Cross / 2 Circle / 3 Chevron / 4 T / 5 Off
            float len     = GetVal("xhSize", 12f);
            float thick   = GetVal("xhThick", 2f);
            float gap     = GetVal("xhGap", 6f);
            bool  outline = GetOn("xhOutline", true);
            Color col     = GsTheme.Hex(GetStr("xhColor", "#3DE08A"));

            bool off = !on || style == 5;
            if (_offGo != null && _offGo.activeSelf != off) _offGo.SetActive(off);

            bool vUp   = !off && (style == 1 || style == 4);
            bool vDown = !off && style == 1;
            bool hLeft = !off && (style == 1 || style == 4);
            bool hRight= !off && (style == 1 || style == 4);
            bool showDot  = !off && (style == 0 || style == 2);
            bool showRing = !off && style == 2;
            bool showChev = !off && style == 3;

            float arm = gap + len * 0.5f;

            Arm(_vt, vUp,   0f,   +arm, thick, len);
            Arm(_vb, vDown, 0f,   -arm, thick, len);
            Arm(_hl, hLeft, -arm,  0f,  len,  thick);
            Arm(_hr, hRight,+arm,  0f,  len,  thick);

            // 中心圆点：CSS 直径 = thick + 2
            float dd = thick + 2f;
            int ddI = Mathf.Max(3, Mathf.RoundToInt(dd));
            Box(_dot, showDot, dd);
            if (showDot && _dotC != null) _dotC.sprite = GsSprites.Circle(ddI);
            if (showDot && _dotK != null) _dotK.sprite = GsSprites.Circle(ddI + 2);

            // 圆环：直径 (gap + len) * 2，粗细 thick
            float ro = (gap + len) * 2f;
            int roI = Mathf.Max(8, Mathf.RoundToInt(ro / 4f) * 4);   // 4px 台阶，避免贴图缓存爆量
            int tkI = Mathf.Clamp(Mathf.RoundToInt(thick), 1, 8);
            Box(_ring, showRing, ro);
            if (showRing && _ringC != null) _ringC.sprite = GsSprites.Ring(roI, tkI);
            if (showRing && _ringK != null) _ringK.sprite = GsSprites.Ring(roI + 2, tkI + 2);

            // 箭头：边长 len*0.95，元素中心 = 上方 gap + len - 半边长
            float cs = len * 0.95f;
            if (_chev != null)
            {
                bool was = _chev.gameObject.activeSelf;
                if (was != showChev) _chev.gameObject.SetActive(showChev);
                if (showChev)
                {
                    _chev.anchoredPosition = new Vector2(0f, gap + len - cs * 0.5f);
                    _chev.sizeDelta = new Vector2(cs, cs);
                    EdgeSize(_chvLc, _chvLk, thick, true);
                    EdgeSize(_chvTc, _chvTk, thick, false);
                }
            }

            Paint(col);
            PaintOutline(outline);
        }

        // ---------------------------------------------------------------- 零件
        RectTransform Part(string n)
        {
            var go = new GameObject(n);
            go.AddComponent<RectTransform>();
            go.transform.SetParent(_root, false);
            var r = (RectTransform)go.transform;
            Center(r);
            return r;
        }

        /// 部件 = 外扩 1px 的黑底 + 原尺寸彩色块
        Image Plate(RectTransform host, string kn, out Image black)
        {
            black = GsUI.Img(host, kn, GsTheme.XhOutline);
            var b = black.rectTransform;
            b.anchorMin = Vector2.zero; b.anchorMax = Vector2.one;
            b.offsetMin = new Vector2(-1f, -1f); b.offsetMax = new Vector2(1f, 1f);
            black.sprite = GsSprites.White; black.type = Image.Type.Simple; black.raycastTarget = false;

            var col = GsUI.Img(host, "c", Color.white);
            var c = col.rectTransform;
            c.anchorMin = Vector2.zero; c.anchorMax = Vector2.one;
            c.offsetMin = Vector2.zero; c.offsetMax = Vector2.zero;
            col.sprite = GsSprites.White; col.type = Image.Type.Simple; col.raycastTarget = false;
            return col;
        }

        /// 箭头的一条边：竖边贴左、横边贴顶
        Image Edge(RectTransform host, string n, bool vertical, Vector2 inset, Color col)
        {
            var img = GsUI.Img(host, n, col);
            var r = img.rectTransform;
            if (vertical)
            {
                r.anchorMin = new Vector2(0f, 0f); r.anchorMax = new Vector2(0f, 1f);
                r.pivot = new Vector2(0f, 0.5f);
            }
            else
            {
                r.anchorMin = new Vector2(0f, 1f); r.anchorMax = new Vector2(1f, 1f);
                r.pivot = new Vector2(0.5f, 1f);
            }
            r.anchoredPosition = inset;
            r.sizeDelta = Vector2.zero;
            img.sprite = GsSprites.White; img.type = Image.Type.Simple; img.raycastTarget = false;
            return img;
        }

        static void EdgeSize(Image col, Image black, float thick, bool vertical)
        {
            if (col != null)
            {
                var r = col.rectTransform;
                r.sizeDelta = vertical ? new Vector2(thick, 0f) : new Vector2(0f, thick);
            }
            if (black != null)
            {
                var r = black.rectTransform;
                r.sizeDelta = vertical ? new Vector2(thick + 2f, 2f) : new Vector2(2f, thick + 2f);
            }
        }

        void Arm(RectTransform rt, bool show, float x, float y, float w, float h)
        {
            if (rt == null) return;
            if (rt.gameObject.activeSelf != show) rt.gameObject.SetActive(show);
            if (!show) return;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        void Box(RectTransform rt, bool show, float vis)
        {
            if (rt == null) return;
            if (rt.gameObject.activeSelf != show) rt.gameObject.SetActive(show);
            if (!show) return;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(vis, vis);
        }

        void Paint(Color c)
        {
            for (int i = 0; i < _colA.Length; i++)
                if (_colA[i] != null) _colA[i].color = c;
        }

        void PaintOutline(bool on)
        {
            for (int i = 0; i < _blkA.Length; i++)
            {
                if (_blkA[i] == null) continue;
                if (_blkA[i].gameObject.activeSelf != on) _blkA[i].gameObject.SetActive(on);
            }
        }

        // ---------------------------------------------------------------- 取值
        RowDef R(string key)
        {
            var rows = _card.Rows;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Key == key) return rows[i];
            return null;
        }

        bool GetOn(string k, bool d)   { var r = R(k); return r == null ? d : r.On; }
        int GetIdx(string k, int d)    { var r = R(k); return r == null ? d : r.Idx; }
        float GetVal(string k, float d){ var r = R(k); return r == null ? d : r.Val; }
        string GetStr(string k, string d) { var r = R(k); return r == null || string.IsNullOrEmpty(r.Bg) ? d : r.Bg; }

        // ---------------------------------------------------------------- 小工具
        static void Center(RectTransform r)
        {
            r.anchorMin = new Vector2(0.5f, 0.5f);
            r.anchorMax = new Vector2(0.5f, 0.5f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = Vector2.zero;
        }

        static void Stretch(RectTransform r, float padMin, float padMax)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(padMin, padMin);
            r.offsetMax = new Vector2(-padMax, -padMax);
        }
    }
}
