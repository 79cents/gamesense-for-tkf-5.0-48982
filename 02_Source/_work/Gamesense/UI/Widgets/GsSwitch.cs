// GsSwitch.cs — 30×17 开关，轨道 .28s 变色，圆钮 1.5px → 14.5px 位移
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsSwitch : MonoBehaviour
    {
        public bool Value;
        readonly int _uid = GsUI.NextUid();
        public Action<bool> Changed;

        Image _track, _knob;
        RectTransform _knobRt;

        public static GsSwitch Create(Transform parent, float x, float y, bool on, Action<bool> cb, bool valueOnlyLabel = false)
        {
            var rt = GsUI.Place(parent, "switch", x, y, GsTheme.SwitchW, GsTheme.SwitchH);
            var s = rt.gameObject.AddComponent<GsSwitch>();
            s.Value = on;

            // 外描边（1px），轨道内缩 1px 叠在上面
            var ring = GsUI.Img(rt, "ring", new Color(1f, 1f, 1f, 0.07f));
            var rrt = ring.rectTransform;
            rrt.anchorMin = Vector2.zero; rrt.anchorMax = Vector2.one;
            rrt.offsetMin = Vector2.zero; rrt.offsetMax = Vector2.zero;
            ring.sprite = GsSprites.RoundRect(10);
            ring.type = Image.Type.Sliced;
            ring.raycastTarget = false;

            var track = GsUI.Img(rt, "track", on ? GsTheme.SwitchOn : GsTheme.SwitchOff);
            var trt = track.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(1f, 1f); trt.offsetMax = new Vector2(-1f, -1f);
            track.sprite = GsSprites.RoundRect(9);
            track.type = Image.Type.Sliced;
            track.raycastTarget = true;
            s._track = track;

            var knob = GsUI.Img(rt, "knob", on ? GsTheme.Accent : GsTheme.KnobOff);
            var krt = knob.rectTransform;
            krt.anchorMin = krt.anchorMax = new Vector2(0f, 1f);
            krt.pivot = new Vector2(0f, 1f);
            krt.sizeDelta = new Vector2(GsTheme.KnobD, GsTheme.KnobD);
            krt.anchoredPosition = new Vector2(on ? 14.5f : 1.5f, -1.5f);
            knob.sprite = GsSprites.Circle((int)GsTheme.KnobD);
            knob.type = Image.Type.Simple;
            s._knob = knob;
            s._knobRt = krt;

            var ptr = GsUI.Pointer(track);
            ptr.ClickE = _ =>
            {
                s.Set(!s.Value, true);
                s.Changed?.Invoke(s.Value);
            };

            s.Changed = cb;
            return s;
        }

        public void Set(bool v, bool animate)
        {
            Value = v;
            float fromX = _knobRt.anchoredPosition.x;
            float toX = v ? 14.5f : 1.5f;
            Color fromC = _knob.color;
            Color toC = v ? GsTheme.Accent : GsTheme.KnobOff;
            Color trackFrom = _track.color;
            Color trackTo = v ? GsTheme.SwitchOn : GsTheme.SwitchOff;

            if (!animate || gameObject.activeInHierarchy == false)
            {
                _knobRt.anchoredPosition = new Vector2(toX, -1.5f);
                _knob.color = toC;
                _track.color = trackTo;
                return;
            }

            string key = "sw_" + _uid;
            GsTween.Run(key, 0f, 1f, GsTheme.TSwitch, t =>
            {
                if (_knobRt == null) return;
                _knobRt.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, t), -1.5f);
                _knob.color = Color.Lerp(fromC, toC, t);
                _track.color = Color.Lerp(trackFrom, trackTo, t);
            });
        }

        public void SetSilent(bool v) => Set(v, false);
    }
}
