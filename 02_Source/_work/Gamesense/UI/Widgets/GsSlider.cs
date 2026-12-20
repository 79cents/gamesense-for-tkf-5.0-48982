// GsSlider.cs — 3px 轨道 + 11px 白点 + 右侧数值框，可拖动
// 结构对应 .slider-row：label(flex:1) | .slider(flex:1) | .slider-val(46×23)
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsSlider : MonoBehaviour
    {
        public float Min = 1f, Max = 100f, Val = 50f;
        readonly int _uid = GsUI.NextUid();
        public string Unit = "";
        public Action<float> Changed;

        RectTransform _trackRt, _fillRt, _dotRt;
        Image _fill, _dot;
        TextMeshProUGUI _valTxt;
        TMP_InputField _valIn;
        bool _pendingSelectAll;
        float _prevVal;
        float _sentVal;
        bool _edgeHit;
        bool _dragging;

        static bool IsInt(float lo, float hi) => (hi - lo) >= 10f;

        public static GsSlider Create(Transform parent, float x, float y,
                                      float sliderW, float valW, float rowH, float gap,
                                      float min, float max, float val, string unit,
                                      Action<float> onChange)
        {
            var rt = GsUI.Place(parent, "slider", x, y, sliderW, rowH);
            var s = rt.gameObject.AddComponent<GsSlider>();
            s.Min = min; s.Max = Mathf.Max(max, min + 0.0001f);
            s.Val = Mathf.Clamp(val, s.Min, s.Max);
            s.Unit = unit ?? "";
            s.Changed = onChange;

            float trackH = GsTheme.SliderH;
            float trackY = (rowH - trackH) * 0.5f;

            // 轨道
            var track = GsUI.Img(rt, "track", GsTheme.SliderTrack);
            var trt = track.rectTransform;
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = new Vector2(0f, -trackY);
            trt.sizeDelta = new Vector2(sliderW, trackH);
            track.sprite = GsSprites.RoundRect(1);   // 3px 高的条只能用 1px 圆角，2px 会超边框被压没
            track.type = Image.Type.Sliced;
            track.raycastTarget = true;
            s._trackRt = trt;

            track.raycastTarget = false;

            // 已选段：必须挂在 track 下，垂直拉伸才只有 3px；挂 rt 下会被拉成整行高的大蓝块
            var fill = GsUI.Img(trt, "fill", GsTheme.Accent);
            var frt = fill.rectTransform;
            frt.anchorMin = new Vector2(0f, 0f);
            frt.anchorMax = new Vector2(0f, 1f);
            frt.pivot = new Vector2(0f, 0.5f);
            frt.anchoredPosition = Vector2.zero;
            frt.sizeDelta = new Vector2(0f, 0f);
            fill.sprite = GsSprites.RoundRect(1);
            fill.type = Image.Type.Sliced;
            fill.raycastTarget = false;
            s._fill = fill;
            s._fillRt = frt;

            // 圆点：同样挂 track 下，11px 会自然溢出 3px 轨道，居中对齐
            var dot = GsUI.Img(trt, "dot", Color.white);
            var drt = dot.rectTransform;
            drt.anchorMin = new Vector2(0f, 0.5f);
            drt.anchorMax = new Vector2(0f, 0.5f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.anchoredPosition = Vector2.zero;
            drt.sizeDelta = new Vector2(GsTheme.SliderDotD, GsTheme.SliderDotD);
            dot.sprite = GsSprites.Circle((int)GsTheme.SliderDotD);
            dot.type = Image.Type.Simple;
            dot.raycastTarget = false;
            s._dot = dot;
            s._dotRt = drt;

            // 数值框：可点击直接输入数字（回车或点别处提交），单位作为后缀保留显示
            var vbox = GsUI.Panel(rt, "val", sliderW + gap, (rowH - 23f) * 0.5f,
                                  valW, 23f, GsTheme.Field, 4, GsTheme.Border, 1f);
            var vrt = vbox.rectTransform.parent as RectTransform;
            float unitPad = string.IsNullOrEmpty(s.Unit) ? 0f
                : Mathf.Clamp(3f + s.Unit.Length * 5f, 6f, Mathf.Max(6f, valW - 18f));
            if (!string.IsNullOrEmpty(s.Unit))
            {
                var ut = GsUI.TxtIn(vrt, "unit", s.Unit, 9.5f, GsTheme.TextSoft,
                                     TextAlignmentOptions.Right, 0f, 0f, 4f, 0f);
                ut.raycastTarget = false;
            }

            var inRt = GsUI.Fill(vrt, "input", 1f, 1f, unitPad, 1f);
            var inBg = inRt.gameObject.AddComponent<Image>();
            inBg.color = new Color(0f, 0f, 0f, 0.001f);
            inBg.raycastTarget = true;

            var areaRt = GsUI.Fill(inRt, "textArea", 0f, 0f, 0f, 0f);
            areaRt.gameObject.AddComponent<RectMask2D>();

            var txRt = GsUI.Fill(areaRt, "text", 0f, 0f, 0f, 0f);
            var tx = txRt.gameObject.AddComponent<TextMeshProUGUI>();
            tx.font = GsFonts.Main;
            tx.fontSize = GsTheme.FsSliderVal;
            tx.color = GsTheme.Text;
            tx.alignment = TextAlignmentOptions.Center;
            tx.raycastTarget = true;
            tx.richText = false;
            tx.enableWordWrapping = false;
            tx.overflowMode = TextOverflowModes.Overflow;
            tx.text = "";

            var ph = GsUI.TxtIn(areaRt, "ph", "", GsTheme.FsSliderVal, GsTheme.TextDisabled,
                                 TextAlignmentOptions.Center);
            ph.raycastTarget = false;

            // 关键：AddComponent 前先关掉，配好字段再打开，避免 TMP_InputField 在 OnEnable 里撞空引用
            inRt.gameObject.SetActive(false);
            var inf = inRt.gameObject.AddComponent<TMP_InputField>();
            inf.textViewport = areaRt;
            inf.textComponent = tx;
            inf.placeholder = ph;
            inf.fontAsset = GsFonts.Main;
            inf.caretWidth = 1;
            inf.customCaretColor = true;
            inf.caretColor = GsTheme.Accent;
            inf.selectionColor = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.28f);
            inf.contentType = IsInt(s.Min, s.Max) ? TMP_InputField.ContentType.IntegerNumber
                                              : TMP_InputField.ContentType.DecimalNumber;
            inf.lineType = TMP_InputField.LineType.SingleLine;
            var self = s;
            inf.onSelect.AddListener(_ =>
            {
                self._pendingSelectAll = true;
                self._prevVal = self.Val;
            });
            inf.onEndEdit.AddListener(txt => self.CommitInput(txt));
            inRt.gameObject.SetActive(true);

            s._valIn = inf;
            s._valTxt = tx;
            s._prevVal = s.Val;
            s._sentVal = s.Val;
            s.ApplyVisual(s.Val, false);

            // 拖动热区：比 3px 轨道大一圈，方便点
            var hot = GsUI.Img(rt, "hot", new Color(0, 0, 0, 0.001f));
            var hrt = hot.rectTransform;
            hrt.anchorMin = new Vector2(0f, 1f);
            hrt.anchorMax = new Vector2(0f, 1f);
            hrt.pivot = new Vector2(0f, 1f);
            hrt.anchoredPosition = new Vector2(0f, -trackY + 8f);
            hrt.sizeDelta = new Vector2(sliderW, Mathf.Max(18f, trackH + 16f));
            hot.raycastTarget = true;

            s.BindDrag(hot);
            return s;
        }

        void BindDrag(Image track)
        {
            var ptr = GsUI.Pointer(track);

            ptr.DownE = e =>
            {
                _dragging = true;
                _prevVal = Val;
                UpdateFromPointer(e);
            };
            ptr.DragE = e =>
            {
                if (_dragging) UpdateFromPointer(e);
            };
            ptr.UpE = e => FinishDrag();
            ptr.EndDragE = e => FinishDrag();
            ptr.Exit = () =>
            {
                // 指针移出但仍在拖：靠 EndDragE 收尾，这里不动值
            };
        }

        void FinishDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            // 松手时兜底一次：即使抬在滑条热区外（自定义输入模块只在按下目标上派发 EndDrag），
            // 也要保证当前值已经写回并刷新一次
            if (!Mathf.Approximately(Val, _sentVal))
            {
                _sentVal = Val;
                Changed?.Invoke(Val);
            }
        }

        void UpdateFromPointer(PointerEventData e)
        {
            var cam = e.pressEventCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_trackRt, e.position, cam, out var local))
                return;
            float w = _trackRt.sizeDelta.x;
            if (w <= 0.01f) return;
            float t = Mathf.Clamp01(local.x / w);
            float raw = Mathf.Lerp(Min, Max, t);
            float v = IsInt(Min, Max) ? Mathf.Round(raw) : Mathf.Round(raw * 100f) / 100f;
            v = Mathf.Clamp(v, Min, Max);

            // 拖到两端：数值闪一下红（对应 CSS clampFlash），只在刚触边那一下闪
            float eps = IsInt(Min, Max) ? 0.5f : Mathf.Max((Max - Min) * 0.002f, 0.0001f);
            bool atEdge = raw >= Max - eps || raw <= Min + eps;
            if (atEdge && !_edgeHit) { _edgeHit = true; FlashClamp(raw >= Max - eps); }
            else if (!atEdge) _edgeHit = false;

            if (Mathf.Approximately(v, Val)) return;
            Val = v;
            ApplyVisual(v, false);
            // 拖动过程中就写回并通知（原来只在松手时通知，且松到滑条外时根本收不到 Up）
            _sentVal = v;
            Changed?.Invoke(v);
        }

        public void ApplyVisual(float v, bool animate)
        {
            float w = _trackRt != null ? _trackRt.sizeDelta.x : 0f;
            if (w <= 0.01f) w = 100f;
            float t = Mathf.InverseLerp(Min, Max, v);
            float targetW = w * t;

            if (animate)
            {
                float fromT = Mathf.InverseLerp(Min, Max, _prevVal);
                GsTween.Run("sl_" + _uid, fromT, t, GsTheme.TSlider, x =>
                {
                    if (_fillRt == null) return;
                    _fillRt.sizeDelta = new Vector2(w * x, 0f);
                    _dotRt.anchoredPosition = new Vector2(w * x, 0f);
                });
            }
            else
            {
                _fillRt.sizeDelta = new Vector2(targetW, 0f);
                _dotRt.anchoredPosition = new Vector2(targetW, 0f);
            }

            if (_valTxt != null && !(_valIn != null && _valIn.isFocused))
            {
                if (_valIn != null) _valIn.SetTextWithoutNotify(Fmt(v));
                else _valTxt.text = Fmt(v) + Unit;
            }
            _prevVal = v;
        }

        void Update()
        {
            // 点进数值框后下一帧全选，直接敲数字即可覆盖旧值
            if (_pendingSelectAll && _valIn != null)
            {
                if (_valIn.isFocused)
                {
                    _pendingSelectAll = false;
                    string t = _valIn.text ?? "";
                    _valIn.selectionAnchorPosition = 0;
                    _valIn.selectionFocusPosition = t.Length;
                    _valIn.caretPosition = t.Length;
                }
                else if (Time.frameCount % 30 == 0) _pendingSelectAll = false;
            }
        }

        void SetValText(string raw)
        {
            if (_valIn != null) _valIn.SetTextWithoutNotify(raw ?? "");
            else if (_valTxt != null) _valTxt.text = (raw ?? "") + Unit;
        }

        /// <summary>手动输入提交：解析数字、取整、夹到 [Min,Max]，越界闪红提示并写回。</summary>
        void CommitInput(string raw)
        {
            string t = (raw ?? "").Trim().Replace(",", ".");
            if (t.EndsWith(".", StringComparison.Ordinal)) t = t.Substring(0, t.Length - 1);
            float v;
            if (string.IsNullOrEmpty(t) ||
                !float.TryParse(t, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out v) ||
                float.IsNaN(v) || float.IsInfinity(v))
            {
                SetValText(Fmt(Val));
                return;
            }
            bool clamped = false, upper = false;
            if (v < Min) { v = Min; clamped = true; upper = false; }
            else if (v > Max) { v = Max; clamped = true; upper = true; }
            if (IsInt(Min, Max)) v = Mathf.Round(v);
            v = Mathf.Clamp(v, Min, Max);
            _prevVal = v;
            Val = v;
            _sentVal = v;
            ApplyVisual(v, false);
            SetValText(Fmt(v));
            Changed?.Invoke(v);
            if (clamped) FlashClamp(upper);
        }

        public static string Fmt(float v, float lo = 1f, float hi = 100f)
        {
            if (IsInt(lo, hi)) return Mathf.RoundToInt(v).ToString();
            return v.ToString("0.##");
        }

        string Fmt(float v) => IsInt(Min, Max) ? Mathf.RoundToInt(v).ToString() : v.ToString("0.##");

        public void SetValue(float v, bool animate = true)
        {
            _prevVal = Val;
            Val = Mathf.Clamp(v, Min, Max);
            _sentVal = Val;
            ApplyVisual(Val, animate);
        }

        /// 超范围闪烁（对应 CSS 的 clampFlash），并在底部给一句轻提示
        public void FlashClamp(bool upper = true)
        {
            string edge = (upper ? Max : Min).ToString(IsInt(Min, Max) ? "0" : "0.##");
            GsNotify.Toast(GsI18n.IsZh
                ? (upper ? "已达上限：" : "已达下限：") + edge + Unit
                : (upper ? "Clamped to max: " : "Clamped to min: ") + edge + Unit, 1.4f);

            if (_valTxt == null) return;
            var red = new Color(1f, 0.36f, 0.36f, 1f);
            var orig = GsTheme.Text;
            GsTween.Run("flash_" + _uid, 0f, 1f, 0.45f, t =>
            {
                if (_valTxt == null) return;
                float k = t < 0.5f ? t * 2f : (1f - t) * 2f;
                _valTxt.color = Color.Lerp(orig, red, Mathf.Clamp01(k));
            }, () => { if (_valTxt != null) _valTxt.color = orig; });
        }
    }
}
