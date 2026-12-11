using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Gamesense.Preview
{
    /// <summary>
    /// 预览台轻量补间运行器：开关滑动 / 颜色过渡用协程 easeOut，避免瞬间跳变的生硬感。
    /// 回灌插件时可换成 DOTween 或原生补间，调用点不变。
    /// </summary>
    public class GsAnimRunner : MonoBehaviour
    {
        public static GsAnimRunner Instance;
        private void Awake() { Instance = this; }
        public void Run(IEnumerator c) { StartCoroutine(c); }
    }

    public static class GsAnim
    {
        public const float Dur = 0.18f;
        // NL 主曲线 cubic-bezier(0.22,1,0.36,1) 的 OutQuint 近似：起手快、收尾柔，比 cubic 顺滑。
        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - Mathf.Pow(1f - t, 5f);
        }

        /// <summary>开关：旋钮水平滑动 + 轨道颜色 + 圆点颜色同步过渡。</summary>
        public static void Switch(RectTransform knob, Image track, Image knobDot,
            float fromX, float toX, Color trackFrom, Color trackTo, Color dotFrom, Color dotTo)
        {
            if (GsAnimRunner.Instance == null)
            {
                knob.anchoredPosition = new Vector2(toX, 0);
                track.color = trackTo;
                knobDot.color = dotTo;
                return;
            }
            GsAnimRunner.Instance.Run(SwitchCo(knob, track, knobDot, fromX, toX, trackFrom, trackTo, dotFrom, dotTo));
        }

        private static IEnumerator SwitchCo(RectTransform knob, Image track, Image knobDot,
            float fromX, float toX, Color trackFrom, Color trackTo, Color dotFrom, Color dotTo)
        {
            float effDur = Dur / Mathf.Max(0.1f, GsSettings.AnimSpeed);
            float t = 0f;
            while (t < effDur)
            {
                t += Time.deltaTime;
                float k = EaseOut(t / effDur);
                knob.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, k), 0);
                track.color = Color.Lerp(trackFrom, trackTo, k);
                knobDot.color = Color.Lerp(dotFrom, dotTo, k);
                yield return null;
            }
            knob.anchoredPosition = new Vector2(toX, 0);
            track.color = trackTo;
            knobDot.color = dotTo;
        }

        /// <summary>面板/弹出层淡入：alpha 0→1 + 轻微缩放(0.96→1)，OutQuint。</summary>
        public static void PanelIn(CanvasGroup cg, RectTransform rt, float dur = 0.16f)
        {
            if (GsAnimRunner.Instance == null) { cg.alpha = 1f; return; }
            GsAnimRunner.Instance.Run(PanelInCo(cg, rt, dur));
        }

        private static IEnumerator PanelInCo(CanvasGroup cg, RectTransform rt, float dur)
        {
            float effDur = dur / Mathf.Max(0.1f, GsSettings.AnimSpeed);
            cg.alpha = 0f;
            rt.localScale = new Vector3(0.96f, 0.96f, 1f);
            float t = 0f;
            while (t < effDur)
            {
                t += Time.deltaTime;
                float k = EaseOut(t / effDur);
                cg.alpha = k;
                float s = Mathf.Lerp(0.96f, 1f, k);
                rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            cg.alpha = 1f;
            rt.localScale = Vector3.one;
        }
    }

    /// <summary>滑条拖拽/点击：把命中区鼠标 x 映射到 0~1，驱动填充与圆点。</summary>
    public class GsSlider : MonoBehaviour, IDragHandler, IBeginDragHandler, IPointerClickHandler
    {
        private RectTransform _track;
        private RectTransform _dot;
        private Image _fill;
        private float _frac;
        public System.Action<float> OnChanged;

        public void Init(RectTransform track, RectTransform dot, Image fill, float frac)
        {
            _track = track; _dot = dot; _fill = fill; _frac = Mathf.Clamp01(frac);
            ApplyVisual();
        }

        public void OnBeginDrag(PointerEventData e) { Map(e); }
        public void OnDrag(PointerEventData e) { Map(e); }
        public void OnPointerClick(PointerEventData e) { Map(e); }

        private void Map(PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                _track, e.position, e.pressEventCamera, out var p)) return;
            float w = _track.rect.width;
            if (w < 1f) return;
            SetFrac((p.x + w * 0.5f) / w); // track 居中锚点，local x 范围 [-w/2, w/2]
        }

        public void SetFrac(float f)
        {
            _frac = Mathf.Clamp01(f);
            ApplyVisual();
            OnChanged?.Invoke(_frac);
        }

        private void ApplyVisual()
        {
            _fill.rectTransform.anchorMax = new Vector2(_frac, 0.5f);
            _dot.anchorMin = new Vector2(_frac, 0.5f);
            _dot.anchorMax = new Vector2(_frac, 0.5f);
        }
    }
}
