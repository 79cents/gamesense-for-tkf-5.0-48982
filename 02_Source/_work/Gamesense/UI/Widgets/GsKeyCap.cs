using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    /// <summary>
    /// 弹层里内嵌的胶囊改键格（和快捷键窗口同款）：
    /// 绑定=蓝底蓝点在右，未绑定=深底灰点在左，等待改键=蓝框高亮；
    /// 左键开始等待按键，右键清空，等待时按 Esc/Delete/Backspace 取消；支持鼠标键。
    /// </summary>
    public class GsKeyCap : MonoBehaviour
    {
        static GsKeyCap _active;
        public static bool IsCapturing => _active != null && _active._waiting && _active.gameObject.activeInHierarchy;

        KbBind _bind;
        Image _fill, _borderImg, _knob;
        RectTransform _knobRt;
        TextMeshProUGUI _txt;
        float _capW, _capH, _knobSize;
        bool _waiting, _hover;
        float _waitAt, _lastBindAt = -100f;

        public static GsKeyCap Create(Transform host, float x, float y, float w, float h,
                                      string funcKey, string funcName)
        {
            var rt = GsUI.Place(host, "keycap", x, y, w, h);
            var cap = rt.gameObject.AddComponent<GsKeyCap>();
            cap._capW = w; cap._capH = h;
            cap._knobSize = Mathf.Clamp(h - 8f, 12f, 18f);
            cap._bind = GsKeybinds.EnsureBind(funcKey, funcName, "");
            cap.Build();
            cap.Refresh();
            return cap;
        }

        void Build()
        {
            float r = _capH * 0.5f;
            int rad = Mathf.RoundToInt(r);
            _fill = GsUI.Panel(transform, "cap", 0f, 0f, _capW, _capH,
                               GsTheme.Hex("#161A24"), rad, new Color(1f, 1f, 1f, 0.07f), 1f);
            _fill.raycastTarget = true;
            var holder = _fill.rectTransform.parent;
            var bd = holder != null ? holder.Find("bd") : null;
            _borderImg = bd != null ? bd.GetComponent<Image>() : null;

            _knobRt = GsUI.Place(transform, "knob", 4f, 4f, _knobSize, _knobSize);
            _knob = _knobRt.gameObject.AddComponent<Image>();
            _knob.sprite = GsSprites.Circle(Mathf.RoundToInt(_knobSize));
            _knob.type = Image.Type.Simple;
            _knob.raycastTarget = false;

            _txt = GsUI.TxtIn((RectTransform)transform, "t", "", 11.5f, GsTheme.TextDisabled,
                              TextAlignmentOptions.Center, 20f, 0f, 20f, 0f);

            var p = _fill.gameObject.AddComponent<GsPointer>();
            p.ClickE = _ =>
            {
                if (Time.unscaledTime - _lastBindAt < 0.25f) return;
                BeginWait();
            };
            p.RightE = _ =>
            {
                if (Time.unscaledTime - _lastBindAt < 0.25f) return;
                if (_waiting) return;
                ClearKey();
            };
            p.Enter = () => { _hover = true; Refresh(); };
            p.Exit = () => { _hover = false; Refresh(); };
        }

        void OnDisable()
        {
            if (_waiting) CancelWait();
        }

        public void BeginWait()
        {
            if (_active != null && _active != this) _active.CancelWait();
            _waiting = true;
            _waitAt = Time.unscaledTime;
            _active = this;
            Refresh();
        }

        void CancelWait()
        {
            _waiting = false;
            if (_active == this) _active = null;
            Refresh();
        }

        void ClearKey()
        {
            if (_bind == null) return;
            _bind.Key = ""; _bind.Code = KeyCode.None;
            _lastBindAt = Time.unscaledTime;
            GsKeybinds.Touch();
            Refresh();
        }

        void SetKey(string keyText, KeyCode code)
        {
            if (_bind == null) return;
            _bind.Key = keyText; _bind.Code = code;
            _lastBindAt = Time.unscaledTime;
            _waiting = false;
            if (_active == this) _active = null;
            GsKeybinds.Touch();
            Refresh();
        }

        void Update()
        {
            if (!_waiting || !gameObject.activeInHierarchy) return;
            if (GsCtxMenu.IsCapturing) return;
            if (Time.unscaledTime - _waitAt < 0.18f) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                GsKeybinds.LastEscAt = Time.unscaledTime;
                CancelWait();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))
            {
                ClearKey();
                CancelWait();
                return;
            }

            // 鼠标键优先（右键可绑 MouseRight；刚点进来的那次不算）
            if (Input.GetMouseButtonDown(1)) { SetKey("MouseRight", KeyCode.Mouse1); return; }
            if (Input.GetMouseButtonDown(0)) { SetKey("MouseLeft", KeyCode.Mouse0); return; }
            if (Input.GetMouseButtonDown(2)) { SetKey("MouseMiddle", KeyCode.Mouse2); return; }

            var ks = GsKeybinds.KeyListPublic;
            for (int i = 0; i < ks.Length; i++)
            {
                if (Input.GetKeyDown(ks[i]))
                {
                    SetKey(GsKeybinds.Pretty(ks[i]), ks[i]);
                    return;
                }
            }
        }

        void Refresh()
        {
            if (_txt == null) return;
            bool bound = _bind != null && !string.IsNullOrEmpty(_bind.Key);
            string keyText = _waiting ? (GsI18n.IsZh ? "按任意键…" : "Press any key…")
                            : (bound ? _bind.Key : (GsI18n.IsZh ? "未绑定" : "Unbound"));

            Color capFill = _waiting ? GsTheme.AccentA(0.16f)
                          : (bound ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.20f)
                                   : GsTheme.Hex("#161A24"));
            Color capBorder = _waiting ? GsTheme.Accent
                            : (bound ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.42f)
                                     : new Color(1f, 1f, 1f, 0.07f));
            Color knobCol = _waiting ? GsTheme.AccentHi
                          : (bound ? GsTheme.Accent : GsTheme.Hex("#555C6B"));
            Color capTx = _waiting ? GsTheme.AccentHi
                        : (bound ? GsTheme.Text : GsTheme.TextDisabled);
            if (_hover && !_waiting) capTx = bound ? Color.white : GsTheme.Text;

            if (_fill != null) _fill.color = capFill;
            if (_borderImg != null) _borderImg.color = capBorder;
            if (_knob != null) _knob.color = knobCol;
            _txt.color = capTx;
            _txt.text = GsFonts.Sanitize(keyText);

            if (_knobRt != null)
            {
                float kx = (bound || _waiting) ? (_capW - 4f - _knobSize) : 4f;
                _knobRt.anchoredPosition = new Vector2(kx, (_capH - _knobSize) * 0.5f);
            }
        }
    }
}
