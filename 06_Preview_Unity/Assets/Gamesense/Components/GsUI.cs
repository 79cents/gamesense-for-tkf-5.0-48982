using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 悬停高亮（带 CSS transition 过渡，0.16s 缓出）：鼠标进入补间到 hover 色，离开补间回 normal 色。
    /// 可同时带一个 TMP_Text（文字色一起过渡），对应 .nl-btn / .tab / .esp-gear 这类"底色+字色"同时变的效果。
    /// </summary>
    public class GsHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image Target;
        public Color Normal = Color.white;
        public Color Hover = Color.white;
        public TMP_Text Text;
        public Color TextNormal = Color.white;
        public Color TextHover = Color.white;
        public bool HasText;
        public float Dur = 0.16f;
        public bool UseAlpha = true;

        private Coroutine _co;
        private bool _on;

        public void OnPointerEnter(PointerEventData e) { _on = true; Fade(true); }
        public void OnPointerExit(PointerEventData e) { _on = false; Fade(false); }

        public void Fade(bool hover) => Tween(hover ? Hover : Normal, hover ? TextHover : TextNormal);

        private void Tween(Color to, Color toText)
        {
            if (_co != null) StopCoroutine(_co);
            if (!isActiveAndEnabled) { Apply(to, toText); return; }
            _co = StartCoroutine(Co(to, toText));
        }

        private void Apply(Color to, Color toText)
        {
            if (Target != null) Target.color = to;
            if (HasText && Text != null) Text.color = toText;
        }

        private IEnumerator Co(Color to, Color toText)
        {
            float d = Mathf.Max(0.01f, Dur / GsAnim.Speed);
            Color from = Target != null ? Target.color : Color.clear;
            Color fromT = Text != null ? Text.color : Color.white;
            float t = 0f;
            while (t < d)
            {
                if (Target == null && Text == null) { _co = null; yield break; }
                t += Time.unscaledDeltaTime;
                float k = GsAnim.EaseOut(Mathf.Clamp01(t / d));
                if (Target != null) Target.color = Color.Lerp(from, to, k);
                if (HasText && Text != null) Text.color = Color.Lerp(fromT, toText, k);
                yield return null;
            }
            Apply(to, toText);
            _co = null;
        }

        public static GsHover Attach(Image img, Color normal, Color hover)
        {
            var h = img.gameObject.AddComponent<GsHover>();
            h.Target = img;
            h.Normal = normal;
            h.Hover = hover;
            return h;
        }

        /// <summary>底色 + 文字色一起悬停。</summary>
        public static GsHover Attach(Image img, Color normal, Color hover, TMP_Text text, Color textNormal, Color textHover, float dur = 0.16f)
        {
            var h = img.gameObject.AddComponent<GsHover>();
            h.Target = img;
            h.Normal = normal;
            h.Hover = hover;
            h.Text = text;
            h.TextNormal = textNormal;
            h.TextHover = textHover;
            h.HasText = text != null;
            h.Dur = dur;
            return h;
        }
    }

    /// <summary>
    /// 三态悬停（normal / hover / active），对应 CSS 里 .tab、.subtab、.nl-btn 这类
    /// "常态一色、悬停一色、选中一色"的控件。选中态由代码 SetActive 切换，悬停只在其上叠加。
    /// </summary>
    public class GsStateHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public Image Bg;
        public TMP_Text Label;
        public Color BgNormal = Color.clear, BgHover = Color.clear, BgActive = Color.clear;
        public Color LbNormal = Color.white, LbHover = Color.white, LbActive = Color.white;
        public bool PaintText;
        public bool IsActive;
        public float Dur = 0.16f;

        private Coroutine _co;
        private bool _hover;

        public void OnPointerEnter(PointerEventData e) { _hover = true; Fade(); }
        public void OnPointerExit(PointerEventData e) { _hover = false; Fade(); }

        public void SetActive(bool on, bool animate = true)
        {
            IsActive = on;
            if (animate) Fade(); else { ApplyNow(); }
        }

        private void ApplyNow()
        {
            Color bg = IsActive ? BgActive : BgNormal;
            if (_hover && !IsActive) bg = BgHover;
            Color lb = IsActive ? LbActive : (_hover ? LbHover : LbNormal);
            if (Bg != null) Bg.color = bg;
            if (PaintText && Label != null) Label.color = lb;
        }

        private void Fade()
        {
            Color bg = IsActive ? BgActive : (_hover ? BgHover : BgNormal);
            Color lb = IsActive ? LbActive : (_hover ? LbHover : LbNormal);
            if (_co != null) StopCoroutine(_co);
            if (!isActiveAndEnabled) { if (Bg != null) Bg.color = bg; if (PaintText && Label != null) Label.color = lb; return; }
            _co = StartCoroutine(Co(bg, lb));
        }

        private IEnumerator Co(Color bg, Color lb)
        {
            float d = Mathf.Max(0.01f, Dur / GsAnim.Speed);
            Color bg0 = Bg != null ? Bg.color : Color.clear;
            Color lb0 = Label != null ? Label.color : Color.white;
            float t = 0f;
            while (t < d)
            {
                if (Bg == null && Label == null) { _co = null; yield break; }
                t += Time.unscaledDeltaTime;
                float k = GsAnim.EaseOut(Mathf.Clamp01(t / d));
                if (Bg != null) Bg.color = Color.Lerp(bg0, bg, k);
                if (PaintText && Label != null) Label.color = Color.Lerp(lb0, lb, k);
                yield return null;
            }
            if (Bg != null) Bg.color = bg;
            if (PaintText && Label != null) Label.color = lb;
            _co = null;
        }
    }

    /// <summary>悬停放大（.dotcol:hover / .sw-dot:hover → scale 1.15，0.16s）。</summary>
    public class GsHoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public float Normal = 1f, Hover = 1.15f;
        public float Dur = 0.16f;
        private Coroutine _co;
        private RectTransform _rt;

        private void Awake() { _rt = transform as RectTransform; }

        public void OnPointerEnter(PointerEventData e) { To(Hover); }
        public void OnPointerExit(PointerEventData e) { To(Normal); }

        private void To(float s)
        {
            if (_rt == null) _rt = transform as RectTransform;
            if (_rt == null) return;
            if (_co != null) StopCoroutine(_co);
            if (!isActiveAndEnabled) { _rt.localScale = new Vector3(s, s, 1f); return; }
            _co = StartCoroutine(Co(s));
        }

        private IEnumerator Co(float s)
        {
            float d = Mathf.Max(0.01f, Dur / GsAnim.Speed);
            float from = _rt.localScale.x;
            float t = 0f;
            while (t < d)
            {
                if (_rt == null) { _co = null; yield break; }
                t += Time.unscaledDeltaTime;
                float k = Mathf.Lerp(from, s, GsAnim.EaseOut(Mathf.Clamp01(t / d)));
                _rt.localScale = new Vector3(k, k, 1f);
                yield return null;
            }
            _rt.localScale = new Vector3(s, s, 1f);
            _co = null;
        }
    }

    /// <summary>轻量 Toast：底部居中短暂提示，预览占位反馈（真实版可换通知条）。</summary>
    public class GsToast : MonoBehaviour
    {
        private static GsToast _inst;
        private TMP_Text _label;
        private CanvasGroup _cg;
        private Coroutine _cur;

        public static void Init(Transform parent)
        {
            var go = new GameObject("Toast");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0, 28);
            rt.sizeDelta = new Vector2(360, 34);
            var cg = go.AddComponent<CanvasGroup>();
            cg.alpha = 0;
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.09f, 0.13f, 0.95f);
            bg.raycastTarget = false;
            _inst = go.AddComponent<GsToast>();
            _inst._cg = cg;
            var txtGo = new GameObject("Txt");
            txtGo.transform.SetParent(go.transform, false);
            var tr = txtGo.AddComponent<RectTransform>();
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(12, 0); tr.offsetMax = new Vector2(-12, 0);
            var t = txtGo.AddComponent<TextMeshProUGUI>();
            t.alignment = TextAlignmentOptions.Center;
            t.fontSize = 13;
            t.color = PreviewTheme.Text;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            if (UiFactory.CjkFont != null) t.font = UiFactory.CjkFont;
            _inst._label = t;
            go.transform.SetAsLastSibling();
        }

        public static void Show(string msg)
        {
            if (_inst == null) return;
            _inst.transform.SetAsLastSibling();   // 永远压在最上层（窗口/侧窗后建也不遮它）
            _inst.Run(msg);
        }

        private void Run(string msg)
        {
            if (_cur != null) StopCoroutine(_cur);
            _cur = StartCoroutine(Co(msg));
        }

        private IEnumerator Co(string msg)
        {
            _label.text = msg;
            float t = 0;
            while (t < 0.15f) { t += Time.deltaTime; _cg.alpha = Mathf.Lerp(0, 1, t / 0.15f); yield return null; }
            yield return new WaitForSeconds(1.1f);
            t = 0;
            while (t < 0.25f) { t += Time.deltaTime; _cg.alpha = Mathf.Lerp(1, 0, t / 0.25f); yield return null; }
            _cg.alpha = 0;
        }
    }
}
