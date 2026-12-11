using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace Gamesense.Preview
{
    /// <summary>
    /// 右侧控件右对齐游标：从右往左取位置，和 CSS 的 flex-end 排布等价。
    /// </summary>
    public struct RightStack
    {
        public float Right;
        public RightStack(float right) { Right = right; }
        public float Take(float w, float gap = 7f) { Right -= w; float x = Right; Right -= gap; return x; }
        public float TakeNoGap(float w) { Right -= w; return Right; }
    }

    /// <summary>
    /// 行 / 卡片 / 开关 / 滑条 / 色点 / 齿轮 的绝对定位工厂。
    /// 全部尺寸取自 CSS：卡片 head 20、body padding 8/12/10、行高 34（世界页 31）、
    /// 开关 30×17、滑条 3px、值框 42×23、色点 12、齿轮 16。
    /// </summary>
    public static class GsControls
    {
        public const float RowH = 34f;      // .row min-height:34
        public const float WrH = 31f;       // .wr min-height:31
        public const float ValueBoxW = 42f;      // .wr .slider-val width:42
        public const float ValueBoxWMain = 46f;  // .slider-row .slider-val width:46
        public const float ValueBoxH = 23f;
        public const float SliderW = 104f;  // .wr .slider width:104

        // ---------------- 卡片 ----------------
        /// <summary>卡片：返回卡片根，content 为 body 内容区（已扣掉 padding）。</summary>
        public static RectTransform Card(Transform parent, string title, float x, float y, float w,
            int rows, float rowH, out RectTransform content)
        {
            float bodyH = PreviewTheme.CardBodyPadTop + rows * rowH + PreviewTheme.CardBodyPadBottom;
            var root = UiFactory.Panel(parent, "Card_" + title, x, y, w, PreviewTheme.CardHeadH + bodyH);

            var ico = UiFactory.Text(root, "Ico", "◈", 10f, PreviewTheme.Accent,
                TextAlignmentOptions.Left, 12f, 0f, 12f, PreviewTheme.CardHeadH);
            ico.alignment = TextAlignmentOptions.Center;
            UiFactory.Text(root, "Head", GsI18n.T(title), PreviewTheme.FsCardHead,
                new Color(1f, 1f, 1f, 0.5f), TextAlignmentOptions.Left, 25f, 0f, w - 37f, PreviewTheme.CardHeadH);

            var bodyFill = UiFactory.Bordered(root, "Body", PreviewTheme.Group, PreviewTheme.CardBodyBorder,
                PreviewTheme.CardRadius, 1f, 0f, PreviewTheme.CardHeadH, w, bodyH);
            content = UiFactory.Panel(bodyFill, "Content", PreviewTheme.CardBodyPadX, PreviewTheme.CardBodyPadTop,
                w - PreviewTheme.CardBodyPadX * 2f, rows * rowH);
            return root;
        }

        /// <summary>行容器 + 顶部 1px 分隔线（首行不画，对应 .row:first-child{border-top:none}）。</summary>
        public static RectTransform Row(RectTransform content, int index, float width, float rowH, bool sep)
        {
            float y = index * rowH;
            if (sep) UiFactory.Line(content, "Sep" + index, PreviewTheme.RowSep, 0f, y, width);
            return UiFactory.Panel(content, "Row" + index, 0f, y, width, rowH);
        }

        /// <summary>行内文字（普通页 13.5px / 世界页 12.5px）。world=true 时按 CSS 加 nowrap+ellipsis。</summary>
        public static TMP_Text RowLabel(RectTransform row, string text, float width, float rowH, Color? color = null,
            bool ellipsis = false)
        {
            float size = rowH >= 34f ? PreviewTheme.FsRow : PreviewTheme.FsWr;
            if (ellipsis)
                return UiFactory.Ellipsis(row, "Label", GsI18n.T(text), size,
                    color ?? PreviewTheme.Text, TextAlignmentOptions.Left, 0f, 0f, width, rowH);
            return UiFactory.Text(row, "Label", GsI18n.T(text), size,
                color ?? PreviewTheme.Text, TextAlignmentOptions.Left, 0f, 0f, width, rowH);
        }

        // ---------------- 开关（30×17，旋钮 14）----------------
        public static GsSwitchBox Switch(Transform parent, float x, float y, bool on, Action<bool> changed = null)
        {
            var holder = UiFactory.Panel(parent, "Switch", x, y - 0.5f, PreviewTheme.SwitchW, PreviewTheme.SwitchH);
            var box = holder.gameObject.AddComponent<GsSwitchBox>();
            box.Build(on, changed);
            return box;
        }

        /// <summary>右侧区域里的开关：给定右缘 x，自动右对齐。</summary>
        public static GsSwitchBox SwitchAt(Transform parent, float right, float rowY, float rowH, bool on, Action<bool> changed = null)
        {
            float x = right - PreviewTheme.SwitchW;
            float y = rowY + (rowH - PreviewTheme.SwitchH) * 0.5f;
            return Switch(parent, x, y, on, changed);
        }

        // ---------------- 滑条 + 值框 ----------------
        public static GsSliderBox Slider(Transform parent, float x, float y, float w, float min, float max,
            float value, string unit, Action<float> changed, bool timeFormat = false, bool showBox = true,
            float boxW = ValueBoxWMain, float gapToBox = 12f, float step = 0f, int decimals = 0,
            bool flatBox = false)
        {
            var holder = UiFactory.Panel(parent, "Slider", x, y, w + (showBox ? gapToBox + boxW : 0f), 18f);
            var box = holder.gameObject.AddComponent<GsSliderBox>();
            box.Build(holder, w, min, max, value, unit, showBox, boxW, timeFormat, changed, gapToBox, step,
                decimals, flatBox);
            return box;
        }

        /// <summary>右侧区域的滑条：从右缘往左排 值框 + 滑条（CSS .wr .slider 104 + .slider-val 42，间距 7）。</summary>
        public static GsSliderBox SliderAt(Transform parent, float right, float rowY, float rowH, float w,
            float min, float max, float value, string unit, Action<float> changed,
            bool timeFormat = false, float boxW = ValueBoxW)
        {
            float y = rowY + (rowH - 18f) * 0.5f;
            float x = right - (w + 7f + boxW);
            return Slider(parent, x, y, w, min, max, value, unit, changed, timeFormat, true, boxW, 7f);
        }

        // ---------------- 下拉 / 多选 ----------------
        public static GsComboBox Combo(Transform parent, float x, float y, float w, string[] options, int index,
            Action<int> onPick, float h = 0f, float fontSize = 0f)
        {
            float hh = h > 0f ? h : PreviewTheme.ComboH;
            var holder = UiFactory.Panel(parent, "Combo", x, y, w, hh);
            var box = holder.gameObject.AddComponent<GsComboBox>();
            box.Build(holder, w, options, index, onPick, fontSize > 0f ? fontSize : PreviewTheme.FsCombo);
            return box;
        }

        public static GsComboBox ComboAt(Transform parent, float right, float rowY, float rowH, float w,
            string[] options, int index, Action<int> onPick)
        {
            // 普通页 .combo 高 24；世界页 .wr .combo 高 28
            float ch = rowH >= RowH ? PreviewTheme.ComboH : PreviewTheme.ComboHWr;
            float fs = rowH >= RowH ? PreviewTheme.FsCombo : PreviewTheme.FsWr;
            float y = rowY + (rowH - ch) * 0.5f;
            return Combo(parent, right - w, y, w, options, index, onPick, ch, fs);
        }

        public static GsComboBox MultiAt(Transform parent, float right, float rowY, float rowH, float w,
            string[] options, bool[] state, string emptyText, Action<bool[]> onChanged)
        {
            float ch = rowH >= RowH ? PreviewTheme.ComboH : PreviewTheme.ComboHWr;
            float y = rowY + (rowH - ch) * 0.5f;
            var holder = UiFactory.Panel(parent, "Multi", right - w, y, w, ch);
            var box = holder.gameObject.AddComponent<GsComboBox>();
            box.BuildMulti(holder, w, options, state, emptyText, onChanged,
                rowH >= RowH ? PreviewTheme.FsCombo : PreviewTheme.FsWr);
            return box;
        }

        // ---------------- 颜色点 ----------------
        public static GsDotBox Dot(Transform parent, float x, float y, Color color)
        {
            var holder = UiFactory.Panel(parent, "Dot", x, y, PreviewTheme.DotCol, PreviewTheme.DotCol);
            var box = holder.gameObject.AddComponent<GsDotBox>();
            box.Build(holder, color);
            return box;
        }

        public static GsDotBox DotAt(Transform parent, float right, float rowY, float rowH, Color color)
        {
            float x = right - PreviewTheme.DotCol;
            float y = rowY + (rowH - PreviewTheme.DotCol) * 0.5f;
            return Dot(parent, x, y, color);
        }

        // ---------------- 齿轮 ----------------
        /// <summary>行内齿轮（.gear：18×18、radius 3、13px、白 .42 → hover 白 + 白 .08 底）。</summary>
        public static RectTransform GearAt(Transform parent, float right, float rowY, float rowH, Action onClick)
        {
            float x = right - PreviewTheme.GearSize;
            float y = rowY + (rowH - PreviewTheme.GearSize) * 0.5f;
            var holder = UiFactory.Panel(parent, "Gear", x, y, PreviewTheme.GearSize, PreviewTheme.GearSize);
            var bgImg = UiFactory.Round(holder, "Bg", PreviewTheme.WhiteA(0f), 3f, false);
            UiFactory.Stretch(bgImg.gameObject);
            var t = UiFactory.Text(holder, "Ico", "⚙", 13f, PreviewTheme.WhiteA(0.42f),
                TextAlignmentOptions.Center, 0f, 0f, PreviewTheme.GearSize, PreviewTheme.GearSize);
            UiFactory.Hit(holder, "Hit", 0f, 0f, PreviewTheme.GearSize, PreviewTheme.GearSize, onClick);
            GsHover.Attach(bgImg, PreviewTheme.WhiteA(0f), PreviewTheme.WhiteA(0.08f), t,
                PreviewTheme.WhiteA(0.42f), PreviewTheme.Text, PreviewTheme.DurFast);
            return holder;
        }

        // ---------------- 小工具 ----------------
        public static TMP_Text ValueBox(Transform parent, float x, float y, float w, float h, string text, float size = PreviewTheme.FsSmall)
        {
            // CSS .slider-val：底 field + 1px border + radius 4，悬停边框转 accent .45
            var inner = UiFactory.Bordered(parent, "ValBox", PreviewTheme.Field, PreviewTheme.Border,
                PreviewTheme.RCombo, 1f, x, y, w, h);
            var outerImg = inner.parent.GetComponent<Image>();
            if (outerImg != null)
                GsHover.Attach(outerImg, PreviewTheme.Border, PreviewTheme.AccentA(0.45f), null, Color.white, Color.white, PreviewTheme.DurFast);
            return UiFactory.Text(inner, "T", text, size, PreviewTheme.Text,
                TextAlignmentOptions.Center, 0f, 0f, w - 2f, h - 2f);
        }
    }

    // ================= 开关 =================
    /// <summary>30×17 胶囊开关：轨道 frame_inactive↔accent、旋钮 14px，0.28s OutQuint。</summary>
    public class GsSwitchBox : MonoBehaviour
    {
        public bool On { get; private set; }
        /// <summary>状态变化的视觉订阅（行文字跟随等）；避免每行一个 Update 轮询。</summary>
        public Action<bool> Visual;
        private Image _fill;
        private Image _knobImg;
        private RectTransform _knob;
        private Action<bool> _changed;

        public void Build(bool on, Action<bool> changed)
        {
            _changed = changed;
            On = on;
            // 30×17 胶囊（HTML border-radius:10 + inset 1px 描边 + 旋钮 14）：
            // 用精确尺寸贴图，9-slice 在这个高度上会把圆角压扁成方块
            var rim = UiFactory.RoundExact(transform, "Rim", PreviewTheme.Border, 10f,
                PreviewTheme.SwitchW, PreviewTheme.SwitchH);
            rim.name = "Rim";
            var track = UiFactory.RoundExact(transform, "Track",
                on ? PreviewTheme.SwitchOn : PreviewTheme.SwitchOff, 9f,
                PreviewTheme.SwitchW - 2f, PreviewTheme.SwitchH - 2f);
            UiFactory.SetRect((RectTransform)track.transform, 1f, 1f,
                PreviewTheme.SwitchW - 2f, PreviewTheme.SwitchH - 2f);
            _fill = track;

            var knobImg = UiFactory.RoundExact(transform, "Knob",
                on ? PreviewTheme.Accent : PreviewTheme.KnobOff, PreviewTheme.SwitchKnob * 0.5f,
                PreviewTheme.SwitchKnob, PreviewTheme.SwitchKnob);
            _knob = (RectTransform)knobImg.transform;
            _knobImg = knobImg;
            float kx = on ? PreviewTheme.SwitchW - PreviewTheme.SwitchKnob - 1.5f : 1.5f;
            UiFactory.SetRect(_knob, kx, 1.5f, PreviewTheme.SwitchKnob, PreviewTheme.SwitchKnob);

            UiFactory.Hit(transform, "Hit", 0f, 0f, PreviewTheme.SwitchW, PreviewTheme.SwitchH, Toggle);
        }

        // HTML：开=轨道 #0B1223 + 旋钮 accent；关=轨道 #060A12 + 旋钮 #82858F（轨道不染主题色）
        private static Color TrackColor(bool on) => on ? PreviewTheme.SwitchOn : PreviewTheme.SwitchOff;
        private static Color KnobColor(bool on) => on ? PreviewTheme.Accent : PreviewTheme.KnobOff;

        public void Toggle()
        {
            On = !On;
            _changed?.Invoke(On);
            Visual?.Invoke(On);
            GsSettings.RequestAutoSave();
            float fromX = _knob.anchoredPosition.x;
            float toX = On ? PreviewTheme.SwitchW - PreviewTheme.SwitchKnob - 1.5f : 1.5f;
            GsAnim.Knob(_knob, _fill, fromX, toX, _fill.color, TrackColor(On),
                _knobImg, _knobImg != null ? _knobImg.color : Color.white, KnobColor(On));
        }

        public void SetOn(bool on, bool animate = false)
        {
            if (on == On && animate) return;
            On = on;
            Visual?.Invoke(On);
            float toX = on ? PreviewTheme.SwitchW - PreviewTheme.SwitchKnob - 1.5f : 1.5f;
            if (!animate)
            {
                _knob.anchoredPosition = new Vector2(toX, _knob.anchoredPosition.y);
                _fill.color = TrackColor(on);
                var k = _knob.GetComponent<Image>();
                if (k != null) k.color = KnobColor(on);
                return;
            }
            GsAnim.Knob(_knob, _fill, _knob.anchoredPosition.x, toX, _fill.color, TrackColor(on),
                _knobImg, _knobImg != null ? _knobImg.color : Color.white, KnobColor(on));
        }
    }

    // ================= 滑条 =================
    /// <summary>滑条：3px 轨道 + accent 填充 + 圆点，右侧 42×23 值框可键入（时间型显示 HH:00）。</summary>
    public class GsSliderBox : MonoBehaviour
    {
        public float Value { get; private set; }
        public float Min, Max;
        public float Step;
        public int Decimals;
        public bool IsTime;
        public string Unit;

        private RectTransform _trackArea, _fill, _dot;
        private RectTransform _sliderW;
        private TMP_Text _valueText;
        private float _w;
        private Action<float> _changed;

        public void Build(RectTransform holder, float sliderW, float min, float max, float value, string unit,
            bool showBox, float boxW, bool timeFormat, Action<float> changed, float gapToBox = 12f,
            float step = 0f, int decimals = 0, bool flatBox = false)
        {
            Min = min; Max = max; Value = Mathf.Clamp(value, min, max);
            Unit = unit; IsTime = timeFormat; _changed = changed; _w = sliderW;
            Step = step; Decimals = decimals;

            // 轨道 / 填充 / 圆点全部绝对定位（不用 anchor 拉伸，尺寸一目了然，不会被 9-slice 拉伸搞变形）
            float trackY = (18f - PreviewTheme.SliderH) * 0.5f;      // 3px 轨道在 18px 容器里居中
            var area = UiFactory.Panel(holder, "Area", 0f, trackY, sliderW, PreviewTheme.SliderH);
            _trackArea = area;
            var track = area.gameObject.AddComponent<Image>();
            track.color = PreviewTheme.SliderTrack;
            track.raycastTarget = false;

            // 填充条只有 3px 高，9-slice 圆角在这个高度会塌掉，用纯色矩形（HTML 的 border-radius 在这个高度上肉眼不可见）
            var fillImg = UiFactory.Image(_trackArea, "Fill", PreviewTheme.SliderFill, false);
            _fill = (RectTransform)fillImg.transform;
            UiFactory.SetRect(_fill, 0f, 0f, 1f, PreviewTheme.SliderH);

            var dotImg = UiFactory.RoundExact(holder, "Dot", Color.white, PreviewTheme.SliderDot * 0.5f,
                PreviewTheme.SliderDot, PreviewTheme.SliderDot);
            _dot = (RectTransform)dotImg.transform;
            UiFactory.SetRect(_dot, 0f, (18f - PreviewTheme.SliderDot) * 0.5f, PreviewTheme.SliderDot, PreviewTheme.SliderDot);

            if (showBox)
            {
                if (flatBox)
                    // .sw-slider-val：纯文字右对齐，无底无框
                    _valueText = UiFactory.Text(holder, "Val", "—", 12f, PreviewTheme.Text,
                        TextAlignmentOptions.Right, sliderW + gapToBox, (18f - PreviewTheme.ValueBoxH) * 0.5f,
                        boxW, PreviewTheme.ValueBoxH);
                else
                    _valueText = GsControls.ValueBox(holder, sliderW + gapToBox, (18f - PreviewTheme.ValueBoxH) * 0.5f,
                        boxW, PreviewTheme.ValueBoxH, "—");
            }

            var hit = UiFactory.Hit(holder, "Hit", 0f, 0f, sliderW, 18f, null, false);
            var drag = hit.gameObject.AddComponent<GsSliderDrag>();
            drag.Init(_trackArea, f => SetValue(Min + (Max - Min) * f, true), hold =>
            {
                _hold = hold;
                if (hold) { _fracNow = _fracTarget; ApplyAt(_fracNow); }   // 按下即贴住鼠标
            });

            _fracNow = -1f;
            SetValue(Value, false);
        }

        // 圆点/填充：默认阻尼跟随（点轨道才有一小段滑行）；按住拖动时 _hold=true，直接 1:1 跟手
        private float _fracNow = -1f;
        private float _fracTarget;
        private float _smooth = 30f;
        private bool _hold;

        private void Update()
        {
            if (_fill == null) return;
            if (_fracNow < 0f) { _fracNow = _fracTarget; ApplyAt(_fracNow); return; }
            // 拖动/按住期间必须 1:1 跟手：这里也每帧贴一次，别等 OnDrag 的回调链
            if (_hold)
            {
                if (!Mathf.Approximately(_fracNow, _fracTarget)) { _fracNow = _fracTarget; ApplyAt(_fracNow); }
                return;
            }
            if (Mathf.Abs(_fracNow - _fracTarget) <= 0.0008f)
            {
                if (!Mathf.Approximately(_fracNow, _fracTarget)) { _fracNow = _fracTarget; ApplyAt(_fracNow); }
                return;
            }
            float k = 1f - Mathf.Exp(-_smooth * Time.unscaledDeltaTime);
            _fracNow = Mathf.Lerp(_fracNow, _fracTarget, Mathf.Clamp01(k));
            ApplyAt(_fracNow);
        }

        private void Apply() => ApplyAt(_fracNow < 0f ? _fracTarget : _fracNow);

        private void ApplyAt(float frac)
        {
            if (_fill != null) UiFactory.SetRect(_fill, 0f, 0f, Mathf.Max(1f, frac * _w), PreviewTheme.SliderH);
            if (_dot != null)
                UiFactory.SetRect(_dot, frac * _w - PreviewTheme.SliderDot * 0.5f,
                    (18f - PreviewTheme.SliderDot) * 0.5f, PreviewTheme.SliderDot, PreviewTheme.SliderDot);
        }

        public string Format(float v)
        {
            if (IsTime)
            {
                int h = Mathf.Clamp(Mathf.RoundToInt(v), 0, 24);
                return h.ToString("00") + ":00";
            }
            // 动画速度那种小范围量：一位小数（1.0），别再四舍五入成 0/1/2
            if (Decimals > 0)
                return v.ToString("0." + new string('0', Decimals), System.Globalization.CultureInfo.InvariantCulture);
            return Mathf.RoundToInt(v) + Unit;
        }

        public void SetValue(float v, bool notify)
        {
            if (Step > 0f) v = Mathf.Round(v / Step) * Step;    // 0.1 一档
            Value = Mathf.Clamp(v, Min, Max);
            _fracTarget = Mathf.Approximately(Max, Min) ? 0f : Mathf.Clamp01((Value - Min) / (Max - Min));
            // 拖动中（_hold）直接贴住目标，圆点和填充当帧就跟手；只有点轨道跳转才走阻尼
            if (_fracNow < 0f || _hold) { _fracNow = _fracTarget; ApplyAt(_fracNow); }
            if (_valueText != null) _valueText.text = Format(Value);   // 数字跟手，圆点阻尼追上
            if (notify) { _changed?.Invoke(Value); GsSettings.RequestAutoSave(); }
        }
    }

    /// <summary>滑条命中层：按下/拖动把 x 映射到 0..1。</summary>
    public class GsSliderDrag : MonoBehaviour, IDragHandler, IBeginDragHandler, IEndDragHandler,
        IPointerDownHandler, IPointerUpHandler
    {
        private RectTransform _area;
        private Action<float> _cb;
        private Action<bool> _hold;
        private bool _down;

        public void Init(RectTransform area, Action<float> cb, Action<bool> hold = null)
        {
            _area = area; _cb = cb; _hold = hold;
        }

        // 指针一按下就贴住：拖动期间值/圆点必须和鼠标 1:1，不能有缓动滞后
        public void OnPointerDown(PointerEventData e) { _down = true; _hold?.Invoke(true); MapAt(e.position); }
        public void OnBeginDrag(PointerEventData e) { _down = true; _hold?.Invoke(true); MapAt(e.position); }
        public void OnDrag(PointerEventData e) => MapAt(e.position);
        public void OnEndDrag(PointerEventData e) { _down = false; _hold?.Invoke(false); }
        public void OnPointerUp(PointerEventData e) { _down = false; _hold?.Invoke(false); }

        // 每帧再按真实指针位置算一次：只靠 OnDrag 事件的话，刷新频率跟不上，拖动看着一顿一顿像没实时渲染
        private void Update()
        {
            if (!_down) return;
            if (!Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
            {
                _down = false;
                _hold?.Invoke(false);
                return;
            }
            MapAt(Input.mousePosition);
        }

        private void OnDisable()
        {
            if (_down) { _down = false; _hold?.Invoke(false); }
        }

        private void MapAt(Vector2 screenPos)
        {
            if (_area == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_area, screenPos, null, out var p)) return;
            // 轨道 pivot 是左上（UiFactory.Panel / SetRect），local 原点在左边缘，直接按 rect.xMin 归一化；
            // 以前这里写的是 p.x + w*0.5，等于把比例整体推了半格再 clamp，拖到一半就顶到底，鼠标和圆点永远对不上
            var r = _area.rect;
            if (r.width < 1f) return;
            _cb?.Invoke(Mathf.Clamp01((p.x - r.xMin) / r.width));
        }
    }

    // ================= 下拉/多选视觉 =================
    /// <summary>.combo 外观：field 底、圆角 4、13px 文本、右侧 ▾。</summary>
    public class GsComboBox : MonoBehaviour
    {
        public TMP_Text Preview;
        public int Index;
        public bool[] Checked;
        public string[] Options;
        private RectTransform _rt;
        private float _w;

        public void Build(RectTransform holder, float w, string[] options, int index, Action<int> onPick, float fontSize = 0f)
        {
            _rt = holder; _w = w; Options = options; Index = index;
            float h = holder.sizeDelta.y;
            float fs = fontSize > 0f ? fontSize : PreviewTheme.FsCombo;
            var bgRt = UiFactory.Bordered(holder, "Bg", PreviewTheme.ComboBg, PreviewTheme.ComboBorder,
                PreviewTheme.ComboRadius, 1f, 0f, 0f, w, h);
            var bg = bgRt.GetComponent<Image>();
            Preview = UiFactory.Ellipsis(holder, "T", GsI18n.T(options[index]), fs,
                PreviewTheme.TextSoft, TextAlignmentOptions.Left, PreviewTheme.ComboPadX, 0f, w - 24f, h);
            UiFactory.Text(holder, "Chev", "▾", 11f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Right, w - 18f, 0f, 12f, h);

            UiFactory.Button(holder.gameObject, () => GsCombo.OpenSingle(holder, options, Index, i =>
            {
                Index = i;
                Preview.text = GsI18n.T(options[i]);
                GsAnim.PulsePreview(Preview);
                onPick?.Invoke(i);
            }));
            var hov = holder.gameObject.AddComponent<GsHover>();
            hov.Target = bg; hov.Normal = PreviewTheme.ComboBg; hov.Hover = PreviewTheme.FieldHover;
        }

        public void BuildMulti(RectTransform holder, float w, string[] options, bool[] state,
            string emptyText, Action<bool[]> onChanged, float fontSize = 0f)
        {
            _rt = holder; _w = w; Options = options; Checked = state;
            float h = holder.sizeDelta.y;
            var bgRt = UiFactory.Bordered(holder, "Bg", PreviewTheme.ComboBg, PreviewTheme.ComboBorder,
                PreviewTheme.ComboRadius, 1f, 0f, 0f, w, h);
            var bg = bgRt.GetComponent<Image>();
            Preview = UiFactory.Ellipsis(holder, "T", "", fontSize > 0f ? fontSize : PreviewTheme.FsCombo, PreviewTheme.TextSoft,
                TextAlignmentOptions.Left, PreviewTheme.ComboPadX, 0f, w - 24f, h);
            UiFactory.Text(holder, "Chev", "▾", 10f, PreviewTheme.TextDisabled,
                TextAlignmentOptions.Right, w - 18f, 0f, 12f, h);

            void Refresh()
            {
                var names = new List<string>();
                for (int i = 0; i < options.Length; i++) if (state[i]) names.Add(GsI18n.T(options[i]));
                Preview.text = names.Count > 0 ? string.Join(", ", names) : GsI18n.T(emptyText);
            }
            Refresh();

            UiFactory.Button(holder.gameObject, () => GsCombo.OpenMulti(holder, options, state, emptyText, Preview, arr =>
            {
                Refresh();
                onChanged?.Invoke(arr);
            }));
            var hov = holder.gameObject.AddComponent<GsHover>();
            hov.Target = bg; hov.Normal = PreviewTheme.ComboBg; hov.Hover = PreviewTheme.FieldHover;
        }
    }

    // ================= 颜色点 =================
    /// <summary>12×12 圆点（.dotcol：外 1px 白环 + accent 悬停环），点开色板（8 色，4 列）选色。</summary>
    public class GsDotBox : MonoBehaviour
    {
        public Color Color { get; private set; }
        private Image _img, _ring;
        private RectTransform _rt;

        public void Build(RectTransform holder, Color color)
        {
            _rt = holder;
            Color = color;
            // 外环（16×16，默认透明；悬停时淡入 white .14 的 1px 环效果用 accent .0 起步）
            _ring = UiFactory.RoundExact(holder, "Ring", PreviewTheme.WhiteA(0f), PreviewTheme.DotCol * 0.5f,
                PreviewTheme.DotCol + 4f, PreviewTheme.DotCol + 4f);
            UiFactory.SetRect((RectTransform)_ring.transform, -2f, -2f, PreviewTheme.DotCol + 4f, PreviewTheme.DotCol + 4f);
            _img = UiFactory.RoundExact(holder, "Dot", color, PreviewTheme.DotCol * 0.5f,
                PreviewTheme.DotCol, PreviewTheme.DotCol);
            UiFactory.SetRect((RectTransform)_img.transform, 0f, 0f, PreviewTheme.DotCol, PreviewTheme.DotCol);
            UiFactory.Button(holder.gameObject, OpenPalette);
            holder.gameObject.AddComponent<GsHoverScale>();
            var hv = GsHover.Attach(_ring, PreviewTheme.WhiteA(0f), PreviewTheme.WhiteA(0.14f), null,
                Color.white, Color.white, PreviewTheme.DurFast);
            hv.Target = _ring;
        }

        private void OpenPalette()
        {
            GsPalette.Open(_rt, c =>
            {
                Color = c;
                _img.color = c;
                GsSettings.RequestAutoSave();
            });
        }
    }

    /// <summary>色板浮层：4 列 × 2 行，点选即关。</summary>
    public static class GsPalette
    {
        private static GameObject _pop, _mask;

        public static void Open(RectTransform anchor, Action<Color> onPick)
        {
            Close();
            var canvas = anchor.GetComponentInParent<Canvas>();
            var mask = UiFactory.Image(canvas.transform, "PaletteMask", new Color(0, 0, 0, 0), true);
            UiFactory.Stretch(mask.gameObject);
            mask.gameObject.transform.SetAsLastSibling();
            UiFactory.Button(mask.gameObject, Close);
            _mask = mask.gameObject;

            var pop = UiFactory.Round(canvas.transform, "Palette", PreviewTheme.Field, PreviewTheme.RGear, true);
            var pr = (RectTransform)pop.transform;
            pr.pivot = new Vector2(0f, 1f);
            pr.anchorMin = pr.anchorMax = new Vector2(0f, 1f);
            const float cell = 20f, pad = 6f;
            pr.sizeDelta = new Vector2(pad * 2 + cell * 4, pad * 2 + cell * 2);
            var c = new Vector3[4];
            anchor.GetWorldCorners(c);
            Vector2 below = RectTransformUtility.WorldToScreenPoint(null, c[0]);
            float x = Mathf.Clamp(below.x, 8f, Screen.width - pr.sizeDelta.x - 8f);
            float y = below.y - 6f;
            if (y - pr.sizeDelta.y < 8f) y = below.y + 6f + pr.sizeDelta.y + anchor.rect.height;
            UiFactory.PlaceScreenTopLeft(pr, canvas.transform, x, y);
            pr.SetAsLastSibling();
            _pop = pop.gameObject;
            GsAnim.PopIn(pop.gameObject);

            for (int i = 0; i < PreviewTheme.Palette.Length; i++)
            {
                var col = PreviewTheme.Palette[i];
                int ix = i % 4, iy = i / 4;
                var cellImg = UiFactory.Round(pr, "C" + i, col, 4f, true);
                UiFactory.SetRect((RectTransform)cellImg.transform, pad + ix * cell, pad + iy * cell, cell - 2f, cell - 2f);
                UiFactory.Button(cellImg.gameObject, () => { onPick?.Invoke(col); Close(); });
            }
        }

        public static void Close()
        {
            if (_pop != null) { UnityEngine.Object.Destroy(_pop); _pop = null; }
            if (_mask != null) { UnityEngine.Object.Destroy(_mask); _mask = null; }
        }
    }

    /// <summary>文本悬停变色（齿轮等纯字控件用）。</summary>
    public class GsHoverText : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public TMP_Text Target;
        public Color Normal = Color.gray, Hover = Color.white;
        public void OnPointerEnter(PointerEventData e) { if (Target != null) Target.color = Hover; }
        public void OnPointerExit(PointerEventData e) { if (Target != null) Target.color = Normal; }
    }
}
