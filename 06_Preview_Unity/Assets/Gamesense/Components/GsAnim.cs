using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>补间运行器（需要一个常驻 MonoBehaviour）。</summary>
    public class GsAnimRunner : MonoBehaviour
    {
        public static GsAnimRunner Instance;
        private void Awake() { Instance = this; }
        public void Run(IEnumerator c) { StartCoroutine(c); }
    }

    /// <summary>
    /// 补间：时长与曲线全部对齐 CSS——时长 = CSS 值 / AnimSpeed，
    /// 曲线 = cubic-bezier(.22,1,.36,1)（GsEase 精确求解，不用 OutQuint 近似）。
    /// </summary>
    public static class GsAnim
    {
        public static float Speed => Mathf.Max(0.1f, GsSettings.AnimSpeed);

        public static float EaseOut(float t) => GsEase.OutQuint01(t);

        public static float Dur(float cssSeconds) => cssSeconds / Speed;

        // ---------------- 开关 ----------------
        public static void Knob(RectTransform knob, Image fill, float fromX, float toX,
            Color fillFrom, Color fillTo, Image dot, Color dotFrom, Color dotTo)
        {
            if (GsAnimRunner.Instance == null)
            {
                knob.anchoredPosition = new Vector2(toX, knob.anchoredPosition.y);
                if (fill != null) fill.color = fillTo;
                if (dot != null) dot.color = dotTo;
                return;
            }
            GsAnimRunner.Instance.Run(KnobCo(knob, fill, fromX, toX, fillFrom, fillTo, dot, dotFrom, dotTo));
        }

        private static IEnumerator KnobCo(RectTransform knob, Image fill, float fromX, float toX,
            Color fillFrom, Color fillTo, Image dot, Color dotFrom, Color dotTo)
        {
            float d = Dur(PreviewTheme.DurSwitch);
            float t = 0f;
            float y = knob.anchoredPosition.y;
            while (t < d)
            {
                if (knob == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                knob.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, k), y);
                if (fill != null) fill.color = Color.Lerp(fillFrom, fillTo, k);
                if (dot != null) dot.color = Color.Lerp(dotFrom, dotTo, k);
                yield return null;
            }
            knob.anchoredPosition = new Vector2(toX, y);
            if (fill != null) fill.color = fillTo;
            if (dot != null) dot.color = dotTo;
        }

        // ---------------- 面板/弹层 ----------------
        public static void PanelIn(CanvasGroup cg, RectTransform rt, float cssDur = PreviewTheme.DurPanel)
        {
            if (cg == null) return;
            if (GsAnimRunner.Instance == null) { cg.alpha = 1f; return; }
            GsAnimRunner.Instance.Run(PanelInCo(cg, rt, Dur(cssDur)));
        }

        private static IEnumerator PanelInCo(CanvasGroup cg, RectTransform rt, float d)
        {
            cg.alpha = 0f;
            Vector3 baseScale = rt != null ? rt.localScale : Vector3.one;
            if (rt != null) rt.localScale = baseScale * 0.97f;
            float t = 0f;
            while (t < d)
            {
                if (cg == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                cg.alpha = k;
                if (rt != null) rt.localScale = baseScale * Mathf.Lerp(0.97f, 1f, k);
                yield return null;
            }
            cg.alpha = 1f;
            if (rt != null) rt.localScale = baseScale;
        }

        /// <summary>弹层出现：淡入 + 上移 4px（对应 @keyframes popIn）。</summary>
        public static void PopIn(GameObject go)
        {
            if (go == null) return;
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) cg = go.AddComponent<CanvasGroup>();
            if (GsAnimRunner.Instance == null) { cg.alpha = 1f; return; }
            GsAnimRunner.Instance.Run(PopInCo(cg, go.transform as RectTransform, Dur(PreviewTheme.DurPanel)));
        }

        private static IEnumerator PopInCo(CanvasGroup cg, RectTransform rt, float d)
        {
            cg.alpha = 0f;
            Vector2 basePos = rt != null ? rt.anchoredPosition : Vector2.zero;
            float t = 0f;
            while (t < d)
            {
                if (cg == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                cg.alpha = k;
                if (rt != null) rt.anchoredPosition = basePos + new Vector2(0f, Mathf.Lerp(-4f, 0f, k));
                yield return null;
            }
            cg.alpha = 1f;
            if (rt != null) rt.anchoredPosition = basePos;
        }

        /// <summary>从下方升起（对应 .esp-manage 的 translateY(16px) → 0）。</summary>
        public static void SlideUp(GameObject go, float px = 16f)
        {
            if (go == null) return;
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) cg = go.AddComponent<CanvasGroup>();
            if (GsAnimRunner.Instance == null) { cg.alpha = 1f; return; }
            GsAnimRunner.Instance.Run(SlideUpCo(cg, go.transform as RectTransform, Dur(PreviewTheme.DurPanel), px));
        }

        private static IEnumerator SlideUpCo(CanvasGroup cg, RectTransform rt, float d, float px)
        {
            cg.alpha = 0f;
            Vector2 basePos = rt != null ? rt.anchoredPosition : Vector2.zero;
            float t = 0f;
            while (t < d)
            {
                if (cg == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                cg.alpha = k;
                if (rt != null) rt.anchoredPosition = basePos + new Vector2(0f, Mathf.Lerp(-px, 0f, k));
                yield return null;
            }
            cg.alpha = 1f;
            if (rt != null) rt.anchoredPosition = basePos;
        }

        /// <summary>页切换入场（@keyframes pageIn：opacity 0→1、上移 10px、scale .994→1，0.30s）。</summary>
        public static void PageIn(GameObject go)
        {
            if (go == null) return;
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) cg = go.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = true;
            if (GsAnimRunner.Instance == null) { cg.alpha = 1f; return; }
            GsAnimRunner.Instance.Run(PageInCo(cg, go.transform as RectTransform, Dur(PreviewTheme.DurPage)));
        }

        private static IEnumerator PageInCo(CanvasGroup cg, RectTransform rt, float d)
        {
            cg.alpha = 0f;
            Vector2 basePos = rt != null ? rt.anchoredPosition : Vector2.zero;
            Vector3 baseScale = rt != null ? rt.localScale : Vector3.one;
            float t = 0f;
            while (t < d)
            {
                if (cg == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                cg.alpha = k;
                if (rt != null)
                {
                    rt.anchoredPosition = basePos + new Vector2(0f, Mathf.Lerp(10f, 0f, k));
                    rt.localScale = baseScale * Mathf.Lerp(0.994f, 1f, k);
                }
                yield return null;
            }
            cg.alpha = 1f;
            if (rt != null) { rt.anchoredPosition = basePos; rt.localScale = baseScale; }
        }

        /// <summary>浮层从上方落下（.esp-pop / .esp-tip：translateY(-7px) + scale(.985)）。</summary>
        public static void DropIn(GameObject go, float px = 7f, float scaleFrom = 0.985f)
        {
            if (go == null) return;
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) cg = go.AddComponent<CanvasGroup>();
            if (GsAnimRunner.Instance == null) { cg.alpha = 1f; return; }
            GsAnimRunner.Instance.Run(DropInCo(cg, go.transform as RectTransform, Dur(PreviewTheme.DurPanel), px, scaleFrom));
        }

        private static IEnumerator DropInCo(CanvasGroup cg, RectTransform rt, float d, float px, float scaleFrom)
        {
            cg.alpha = 0f;
            Vector2 basePos = rt != null ? rt.anchoredPosition : Vector2.zero;
            Vector3 baseScale = rt != null ? rt.localScale : Vector3.one;
            float t = 0f;
            while (t < d)
            {
                if (cg == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                cg.alpha = k;
                if (rt != null)
                {
                    rt.anchoredPosition = basePos + new Vector2(0f, Mathf.Lerp(px, 0f, k));
                    rt.localScale = baseScale * Mathf.Lerp(scaleFrom, 1f, k);
                }
                yield return null;
            }
            cg.alpha = 1f;
            if (rt != null) { rt.anchoredPosition = basePos; rt.localScale = baseScale; }
        }

        /// <summary>本子页之外的状态复位：把残留的 CanvasGroup 清掉（避免多次进场叠加 alpha）。</summary>
        public static void ResetPage(GameObject go)
        {
            if (go == null) return;
            var cg = go.GetComponent<CanvasGroup>();
            if (cg == null) return;
            cg.alpha = 1f;
            var rt = go.transform as RectTransform;
            if (rt != null) rt.localScale = Vector3.one;
        }

        /// <summary>下拉预览文字变化时轻微淡入（对应 .preview.anim-in）。</summary>
        public static void PulsePreview(TMP_Text text)
        {
            if (text == null) return;
            if (GsAnimRunner.Instance == null) return;
            GsAnimRunner.Instance.Run(PulseCo(text, Dur(PreviewTheme.DurPreview)));
        }

        private static IEnumerator PulseCo(TMP_Text text, float d)
        {
            Color c = text.color;
            float t = 0f;
            while (t < d)
            {
                if (text == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                var cc = c; cc.a = Mathf.Lerp(0.35f, 1f, k);
                text.color = cc;
                yield return null;
            }
            text.color = c;
        }

        /// <summary>整窗出现（对应 @keyframes windowIn：opacity + translateY 6px）。</summary>
        public static void WindowIn(CanvasGroup cg, RectTransform rt)
        {
            if (GsAnimRunner.Instance == null || cg == null) return;
            GsAnimRunner.Instance.Run(WindowInCo(cg, rt, Dur(PreviewTheme.DurWindow)));
        }

        private static IEnumerator WindowInCo(CanvasGroup cg, RectTransform rt, float d)
        {
            cg.alpha = 0f;
            Vector2 basePos = rt.anchoredPosition;
            float t = 0f;
            while (t < d)
            {
                if (cg == null || rt == null) yield break;
                t += Time.unscaledDeltaTime;
                float k = EaseOut(t / d);
                cg.alpha = k;
                rt.anchoredPosition = basePos + new Vector2(0f, Mathf.Lerp(6f, 0f, k));
                yield return null;
            }
            cg.alpha = 1f;
            rt.anchoredPosition = basePos;
        }
    }
}
