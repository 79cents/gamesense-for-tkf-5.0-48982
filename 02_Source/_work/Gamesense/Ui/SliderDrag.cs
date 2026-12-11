using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Gamesense.Ui;

/// <summary>
/// 滑条拖拽/点击：把命中区鼠标 x 映射到 0~1，驱动填充与圆点。
/// 由 AddSliderRow 挂载到命中层；值变更回调 NotifyValueChanged 静默保存。
/// </summary>
public sealed class SliderDrag : MonoBehaviour, IDragHandler, IPointerClickHandler
{
    private RectTransform _track;
    private RectTransform _dot;
    private Image _fill;
    private float _frac;
    public System.Action<float> OnChanged;

    public void Init(RectTransform track, RectTransform dot, Image fill, float frac)
    {
        _track = track; _dot = dot; _fill = fill;
        _frac = Mathf.Clamp01(frac);
        ApplyVisual();
    }

    public void OnDrag(PointerEventData e) => Map(e);
    public void OnPointerClick(PointerEventData e) => Map(e);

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
