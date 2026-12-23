// GsCtxMenu.cs — 右键小菜单，对应 CSS .ctx / .ctx.edit / .bk-*
// 链路照 index.html 3624 起：
//   右键功能行 -> openCtx（绑定列表）
//     ├ 已有绑定行  -> openEditor(slot)  就地变成编辑器（不是打开大窗）
//     ├ ⊕ 新建绑定  -> openEditor(-1)    就地变成编辑器
//     ├ ≡ 快捷键    -> closeCtx + 打开大窗
//     └ − 重置      -> 清掉该功能的全部绑定
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Gamesense.UI
{
    /// 右键时把「这一行是什么控件、当前值多少」带给菜单，
    /// 对应 HTML 里 unitOf(id) 从 DOM 反查 __range / __options 的动作。
    public class GsCtxTarget
    {
        public string Key = "", Name = "", Path = "";
        public RowKind Kind = RowKind.Plain;
        public float Min, Max, Val;
        public string Unit = "";
        public List<string> Opts = new List<string>();
        public bool Multi;
        public List<bool> Checked = new List<bool>();
        public bool On;
        public int Idx;
    }

    public class GsCtxMenu : MonoBehaviour
    {
        // ---------- 尺寸（CSS .ctx）----------
        const float MinW = 176f;      // .ctx{min-width:170px}
        const float EditW = 238f;     // .ctx.edit{min-width:238px;width:238px}
        const float Pad = 5f;         // .ctx{padding:5px}
        const float EditPadX = 8f;    // .ctx.edit{padding:7px 8px 6px}
        const float EditPadT = 7f, EditPadB = 6f;
        const float ItemH = 30f;      // .item{height:30px}
        const float ItemPadH = 9f;    // .item{padding:0 9px}
        const float IcoW = 14f;       // .ico{width:14px}
        const float IcoGap = 9f;      // .item{gap:9px}
        const float SepBlock = 9f;    // .sep{height:1px;margin:4px 6px}
        const float BadgeW = 19f, BadgeH = 17f;

        // .bk-*
        const float BkRowH = 26f;
        const float BkLabelW = 30f;
        const float BkBtnW = 54f, BkBtnH = 22f;
        const float BkNumW = 38f;
        const float BkOptH = 24f;
        const float BkOptsMax = 172f;
        const float BkFootH = 24f;

        static readonly Color Danger = new Color(0.910f, 0.400f, 0.227f, 1f);     // #E8663A
        static readonly Color PanelBg = new Color(0.039f, 0.047f, 0.071f, 0.985f); // rgba(10,12,18,.985)
        static readonly Color BtnBg = GsTheme.Hex("#0D0F16");
        static readonly Color BtnBd = GsTheme.Hex("#1A1D26");
        static readonly Color SegBg = GsTheme.Hex("#0B0D14");
        static readonly Color Soft = new Color(0.66f, 0.70f, 0.78f, 1f);

        static GsCtxMenu _inst;
        RectTransform _box;
        CanvasGroup _cg;
        Image _mask;
        RectTransform _root;

        string _key = "", _name = "", _path = "";
        bool _open;

        // ---------- 编辑器状态（对应 ctxSlot / ctxEdit / ctxListen）----------
        GsCtxTarget _tgt;
        bool _editing;
        int _slot = -1;
        string _eKey = "";
        bool _eHold, _eOn;
        float _eVal;
        int _eIdx = -1;
        List<bool> _eChecks = new List<bool>();
        bool _listening;
        float _listenAt;
        Vector2 _ctxPos;
        bool _animIn;
        KeyCode _eCode = KeyCode.None;
        TextMeshProUGUI _bnumTxt;

        public static bool IsOpen => _inst != null && _inst._open;
        /// 编辑器正在等用户按键时，快捷键大窗要让路
        public static bool IsCapturing => _inst != null && _inst._editing && _inst._listening;

        static string L(string en, string zh) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);


        // ---------------------------------------------------------------- 开关
        public static void Show(Vector2 screenPos, string funcKey, string funcName, string path)
        {
            Show(screenPos, new GsCtxTarget { Key = funcKey, Name = funcName, Path = path ?? "" });
        }

        public static void Show(Vector2 screenPos, GsCtxTarget tgt)
        {
            if (tgt == null || string.IsNullOrEmpty(tgt.Key)) return;
            var inst = Inst;
            inst._tgt = tgt;
            inst._key = tgt.Key;
            inst._name = tgt.Name ?? "";
            inst._path = tgt.Path ?? "";
            inst._editing = false;
            inst._slot = -1;
            inst._dumped = false;
            inst._animIn = true;
            inst._listening = false;
            inst._open = true;
            inst._ctxPos = screenPos;
            GsTip.Hide();          // 右键时先把行上的悬停提示收掉，别和菜单叠着
            inst._mask.gameObject.SetActive(true);
            inst._box.gameObject.SetActive(true);
            inst._box.SetAsLastSibling();
            inst.RebuildAt(screenPos);
        }

        static GsCtxMenu Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsCtxMenu");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsCtxMenu>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        public static void Hide()
        {
            if (_inst == null) return;
            // HTML 里 .ctx 关闭就是 display:none，是同步的。
            _inst._open = false;
            _inst._editing = false;
            _inst._listening = false;
            GsTween.KillKey("ctx_out");
            if (_inst._mask != null) _inst._mask.gameObject.SetActive(false);
            if (_inst._box != null) _inst._box.gameObject.SetActive(false);
            if (_inst._cg != null) _inst._cg.alpha = 0f;
        }

        /// 当前菜单指向的功能是不是这一行（右键另一行时要换目标）
        public static bool Targets(string funcKey) => _inst != null && _inst._open && _inst._key == funcKey;

        // ---------------------------------------------------------------- 构建
        void Build()
        {
            var cv = GsUI.MakeCanvas("GsCtxCanvas", 9350, transform);
            _root = (RectTransform)cv.transform;

            // 全屏透明遮罩：点别处就关
            var maskGo = GsUI.Fill(_root, "mask", 0f, 0f, 0f, 0f);
            _mask = maskGo.gameObject.AddComponent<Image>();
            _mask.color = new Color(0f, 0f, 0f, 0.001f);
            _mask.raycastTarget = true;
            var mp = maskGo.gameObject.AddComponent<GsPointer>();
            mp.ClickE = _ => Hide();
            _mask.gameObject.SetActive(false);

            _box = GsUI.Rect(_root, "ctx");
            _box.anchorMin = _box.anchorMax = new Vector2(0f, 1f);
            _box.pivot = new Vector2(0f, 1f);      // transform-origin: top left
            var rootBg = _box.gameObject.AddComponent<Image>();
            rootBg.color = PanelBg;
            rootBg.sprite = GsSprites.RoundRect(7);
            rootBg.type = Image.Type.Sliced;
            rootBg.raycastTarget = false;
            _cg = _box.gameObject.AddComponent<CanvasGroup>();
            _box.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- 列表
        void RebuildAt(Vector2 screenPos)
        {
            if (_editing) { RenderEditor(screenPos); return; }

            GsUI.DestroyChildren(_box);

            // 该功能已有几条绑定
            var mine = Mine();
            float W = MinW;
            float H = Pad * 2f + ItemH * 2f;                        // 新建绑定 + 快捷键
            if (mine.Count > 0) H += mine.Count * ItemH + SepBlock * 2f + ItemH;

            _box.sizeDelta = new Vector2(W, H);
            Chrome(W, H);

            float y = Pad;

            // 已有绑定：每条一行，点开的是【编辑器】（HTML: openEditor(slot)）
            for (int i = 0; i < mine.Count; i++)
            {
                int slot = i;
                var b = mine[i];
                string mode = b.Hold ? L("Hold", "按住") : L("Toggle", "切换");
                string label = mode + " \"" + (string.IsNullOrEmpty(b.Key) ? "-" : b.Key) + "\"";
                Item(y, b.Hold ? "⇣" : "⇄", label, "›", false, () => OpenEditor(slot));
                y += ItemH;
            }
            if (mine.Count > 0) { Sep(y); y += SepBlock; }

            Item(y, "⊕", L("New bind", "新建绑定"), null, false, () => OpenEditor(-1));
            y += ItemH;

            Item(y, "≡", L("Keybinds", "快捷键"), GsKeybinds.Binds.Count.ToString(), false, () =>
            {
                Hide();
                GsKeybinds.Show();
            });
            y += ItemH;

            if (mine.Count > 0)
            {
                Sep(y); y += SepBlock;
                Item(y, "−", L("Reset", "重置"), null, true, () =>
                {
                    GsKeybinds.Binds.RemoveAll(x => x.FuncKey == _key);
                    GsKeybinds.Touch();
                    Hide();
                });
                y += ItemH;
            }

            Place(screenPos, W, H);
        }

        List<KbBind> Mine()
        {
            var mine = new List<KbBind>();
            foreach (var b in GsKeybinds.Binds) if (b.FuncKey == _key) mine.Add(b);
            return mine;
        }

        // ---------------------------------------------------------------- 编辑器
        void OpenEditor(int slot)
        {
            _editing = true;
            _slot = slot;
            _dumped = false;
            _animIn = true;
            if (slot >= 0)
            {
                var b = Mine()[slot];
                _eKey = b.Key ?? "";
                _eCode = b.Code;
                _eHold = b.Hold;
                _eOn = b.NewVal;
                _eVal = b.Num;
                _eIdx = b.Opt;
                _eChecks = b.Checks != null ? new List<bool>(b.Checks) : new List<bool>();
            }
            else
            {
                _eKey = "";
                _eCode = KeyCode.None;
                _eHold = _key == "snPulse";   // 感知触发键默认按住；可在「模式」里切成切换持续触发
                _eOn = _tgt != null && _tgt.On;
                _eVal = _tgt != null ? _tgt.Val : 0f;
                _eIdx = _tgt != null ? _tgt.Idx : 0;
                _eChecks = _tgt != null ? new List<bool>(_tgt.Checked) : new List<bool>();
            }
            _listening = false;
            RenderEditor(_ctxPos);
        }

        RowKind Kind => _tgt != null ? _tgt.Kind : RowKind.Plain;
        bool ShowMode => Kind == RowKind.Switch || Kind == RowKind.Slider || Kind == RowKind.Combo
            || (Kind == RowKind.Act && _key == "snPulse");
        bool ShowValue => ShowMode;

        void RenderEditor(Vector2 screenPos)
        {
            GsUI.DestroyChildren(_box);

            float W = EditW;
            float cw = W - EditPadX * 2f;      // 内容宽 222

            // 先算高度
            float H = EditPadT;
            H += BkRowH;                                    // Key
            if (ShowMode) H += BkRowH;                      // Mode
            if (Kind == RowKind.Switch) H += BkRowH;
            if (Kind == RowKind.Slider) H += BkRowH;
            if (Kind == RowKind.Combo)
            {
                H += BkRowH;                                // Value 标题
                H += OptsHeight(_tgt != null ? _tgt.Opts.Count : 0) + 2f;
            }
            H += 7f + 1f + 7f + BkFootH + EditPadB;         // .bk-foot

            _box.sizeDelta = new Vector2(W, H);
            Chrome(W, H);

            float y = EditPadT;

            // ---- Key 行 ----
            Label(L("Key", "按键"), EditPadX, y, cw);
            _keyBtnBg = Btn("", EditPadX + cw - BkBtnW, y + (BkRowH - BkBtnH) * 0.5f, BkBtnW, BkBtnH,
                false, false, ToggleListen);
            _keyBtnTxt = GsUI.TxtIn(_keyBtnBg.rectTransform, "t", "", 11.5f, GsTheme.Text, TextAlignmentOptions.Center);
            RefreshKeyBtn();
            y += BkRowH;

            // ---- Mode 行 ----
            if (ShowMode)
            {
                Label(L("Mode", "模式"), EditPadX, y, cw);
                Seg(EditPadX + cw - 86f, y + (BkRowH - 22f) * 0.5f, 86f,
                    new[] { L("Toggle", "切换"), L("Hold", "按住") },
                    new[] { !_eHold, _eHold },
                    i => { _eHold = i == 1; RenderEditor(screenPos); });
                y += BkRowH;
            }

            // ---- Value 行 ----
            if (Kind == RowKind.Switch)
            {
                Label(L("Value", "值"), EditPadX, y, cw);
                Seg(EditPadX + cw - 84f, y + (BkRowH - 22f) * 0.5f, 84f,
                    new[] { L("On", "开"), L("Off", "关") },
                    new[] { _eOn, !_eOn },
                    i => { _eOn = i == 0; RenderEditor(screenPos); });
                y += BkRowH;
            }
            else if (Kind == RowKind.Slider)
            {
                Label(L("Value", "值"), EditPadX, y, cw);
                BuildMiniSlider(EditPadX + BkLabelW + 10f, y + (BkRowH - 12f) * 0.5f,
                    cw - BkLabelW - 10f - BkNumW - 9f);
                var numHolder = GsUI.Place(_box, "bnumh", EditPadX + cw - BkNumW, y, BkNumW, BkRowH);
                _bnumTxt = GsUI.TxtIn(numHolder, "bnum", SliderText(), 11f, Soft, TextAlignmentOptions.Right);
                y += BkRowH;
            }
            else if (Kind == RowKind.Combo)
            {
                Label(L("Value", "值"), EditPadX, y, cw);
                y += BkRowH;

                int n = _tgt != null ? _tgt.Opts.Count : 0;
                bool multi = _tgt != null && _tgt.Multi;
                EnsureChecks(n);
                float oh = OptsHeight(n);
                if (oh > 0f && n > 0)
                {
                    float rh = BkOptH + 1f;
                    var sc = GsScroll.Create(_box, EditPadX, y, cw, oh, 0f);
                    sc.SetContentHeight(n * rh + 1f);
                    for (int i = 0; i < n; i++)
                    {
                        int idx = i;
                        bool sel = multi ? (idx < _eChecks.Count && _eChecks[idx]) : _eIdx == idx;
                        OptRow(sc.Content, idx * rh, cw, _tgt.Opts[idx], sel, () =>
                        {
                            if (multi) { EnsureChecks(n); _eChecks[idx] = !_eChecks[idx]; }
                            else _eIdx = idx;
                            RenderEditor(screenPos);
                        });
                    }
                }
                y += oh + 2f;
            }

            // ---- 底部按钮 ----
            y += 7f;
            var fsh = GsUI.Place(_box, "fseph", EditPadX, y, cw, 1f);
            var footLine = GsUI.Img(fsh, "fsep", GsTheme.Hex("#161A23"));
            footLine.rectTransform.anchorMin = Vector2.zero;
            footLine.rectTransform.anchorMax = Vector2.one;
            footLine.rectTransform.offsetMin = Vector2.zero;
            footLine.rectTransform.offsetMax = Vector2.zero;
            y += 1f + 7f;

            float bx = EditPadX;
            if (_slot >= 0)
            {
                float dw = 44f;
                Btn(L("Remove", "删除"), bx, y, dw, BkFootH, true, false, () => { DropSlot(); Hide(); });
                bx += dw + 6f;
            }
            Btn(L("Done", "完成"), bx, y, EditPadX + cw - bx, BkFootH, true, true, Commit);

            Place(screenPos, W, H);
            DumpOnce();
        }

        bool _dumped;

        /// 编辑器第一次摊开时打一条结构快照：谁在哪儿、多大、什么颜色。
        /// 出现异常色块时看这一条就能定位是哪一层。
        void DumpOnce()
        {
            if (_dumped) return;
            _dumped = true;
            var sb = new System.Text.StringBuilder();
            sb.Append("[Gamesense] ctx ").Append(_box.sizeDelta.x.ToString("0")).Append("x")
              .Append(_box.sizeDelta.y.ToString("0")).Append(" key=").Append(_key).Append("\\n");
            for (int i = 0; i < _box.childCount; i++)
            {
                var c = _box.GetChild(i) as RectTransform;
                if (c == null) continue;
                var img = c.GetComponent<Image>();
                var tmp = c.GetComponent<TextMeshProUGUI>();
                sb.Append("  ").Append(c.name)
                  .Append(" pos=").Append(c.anchoredPosition.x.ToString("0")).Append(",").Append(c.anchoredPosition.y.ToString("0"))
                  .Append(" size=").Append(c.sizeDelta.x.ToString("0")).Append("x").Append(c.sizeDelta.y.ToString("0"));
                if (img != null) sb.Append(" color=").Append(ColorUtility.ToHtmlStringRGBA(img.color));
                if (tmp != null) sb.Append(" text=\"").Append(tmp.text).Append("\"");
                sb.Append("\\n");
            }
            Debug.Log(sb.ToString());
        }

        float OptsHeight(int n)
        {
            if (n <= 0) return 0f;
            float h = n * BkOptH + (n - 1) * 1f;
            return Mathf.Min(h, BkOptsMax);
        }

        void EnsureChecks(int n)
        {
            while (_eChecks.Count < n) _eChecks.Add(false);
        }

        string SliderText()
        {
            if (_tgt == null) return _eVal.ToString("0");
            return _tgt.Kind == RowKind.Slider
                ? GsSlider.Fmt(_eVal, _tgt.Min, _tgt.Max) + _tgt.Unit
                : _eVal.ToString("0");
        }

        // ---------------------------------------------------------------- 提交
        void Commit()
        {
            var list = Mine();
            if (!string.IsNullOrEmpty(_eKey))
            {
                KbBind b = _slot >= 0 && _slot < list.Count ? list[_slot] : null;
                if (b == null) { b = new KbBind { FuncKey = _key, Path = _path }; GsKeybinds.Binds.Add(b); }
                b.FuncName = _name;
                b.Key = _eKey;
                b.Code = _eCode != KeyCode.None ? _eCode : GsHotkeys.ParseKey(_eKey);
                b.Hold = _eHold;
                b.NewVal = _eOn;
                b.Num = _eVal;
                b.Opt = _eIdx;
                b.Checks = new List<bool>(_eChecks);
                b.Kind = Kind;
                b.ValText = ValTextOf();
            }
            else if (_slot >= 0 && _slot < list.Count)
            {
                GsKeybinds.Binds.Remove(list[_slot]);
            }
            GsKeybinds.Touch();
            Hide();
        }

        /// 「新值」列显示什么：开关写 开/关，滑条写数值+单位，下拉写选项名
        string ValTextOf()
        {
            if (Kind == RowKind.Switch) return _eOn ? L("On", "开启") : L("Off", "关闭");
            if (Kind == RowKind.Slider)
            {
                string u = _tgt != null ? _tgt.Unit : "";
                return GsSlider.Fmt(_eVal, _tgt != null ? _tgt.Min : 0f, _tgt != null ? _tgt.Max : 100f) + u;
            }
            if (Kind == RowKind.Combo && _tgt != null)
            {
                if (_tgt.Multi)
                {
                    int n = 0;
                    for (int i = 0; i < _eChecks.Count; i++) if (_eChecks[i]) n++;
                    if (n == 0) return L("None", "无");
                    var parts = new List<string>();
                    for (int i = 0; i < _eChecks.Count && i < _tgt.Opts.Count; i++)
                        if (_eChecks[i]) parts.Add(_tgt.Opts[i]);
                    return string.Join(" · ", parts.ToArray());
                }
                if (_eIdx >= 0 && _eIdx < _tgt.Opts.Count) return _tgt.Opts[_eIdx];
            }
            return "";
        }

        void DropSlot()
        {
            var list = Mine();
            if (_slot >= 0 && _slot < list.Count) { GsKeybinds.Binds.Remove(list[_slot]); GsKeybinds.Touch(); }
        }

        // ---------------------------------------------------------------- 按键捕获
        void ToggleListen()
        {
            _listening = true;
            _listenAt = Time.unscaledTime;
            RefreshKeyBtn();
        }

        void SetKey(string k, KeyCode code = KeyCode.None)
        {
            _eKey = k;
            _eCode = code != KeyCode.None ? code : GsHotkeys.ParseKey(k);
            _listening = false;
            RefreshKeyBtn();
        }

        void RefreshKeyBtn()
        {
            if (_keyBtnTxt == null) return;
            _keyBtnTxt.text = _listening ? L("press…", "按下…") : (string.IsNullOrEmpty(_eKey) ? "-" : _eKey);
            _keyBtnTxt.color = _listening ? GsTheme.Hex("#8FB0FF") : GsTheme.Text;
            if (_keyBtnBg != null)
                _keyBtnBg.color = _listening ? new Color(0.302f, 0.490f, 1f, 0.15f) : BtnBg;
        }

        void Update()
        {
            if (!_open || !_editing || !_listening) return;
            // 刚点进来那一帧的右键不算
            if (Time.unscaledTime - _listenAt < 0.18f) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                GsKeybinds.LastEscAt = Time.unscaledTime;   // 别让 Esc 顺手把窗口关了
                _listening = false;
                RefreshKeyBtn();
                return;
            }
            if (Input.GetMouseButtonDown(1)) { SetKey("MouseRight", KeyCode.Mouse1); return; }
            if (Input.GetMouseButtonDown(0)) { SetKey("MouseLeft", KeyCode.Mouse0); return; }
            if (Input.GetMouseButtonDown(2)) { SetKey("MouseMiddle", KeyCode.Mouse2); return; }

            var ks = GsKeybinds.KeyListPublic;
            for (int i = 0; i < ks.Length; i++)
            {
                if (Input.GetKeyDown(ks[i])) { SetKey(GsKeybinds.Pretty(ks[i]), ks[i]); return; }
            }
        }

        // ---------------------------------------------------------------- 原子控件
        void Chrome(float w, float h)
        {
            var bg = GsUI.Img(_box, "bg", PanelBg);
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(7); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var bd = GsUI.Img(_box, "bd", GsTheme.Hex("#23262F"));
            var drt = bd.rectTransform;
            drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one;
            drt.offsetMin = Vector2.zero; drt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(7); bd.type = Image.Type.Sliced;
            bd.raycastTarget = false;
            bd.transform.SetAsFirstSibling();
            bg.transform.SetSiblingIndex(1);
        }

        void Label(string s, float x, float y, float w)
        {
            var holder = GsUI.Place(_box, "blh", x, y, BkLabelW, BkRowH);
            var t = GsUI.TxtIn(holder, "bl", s, 11.5f, Soft, TextAlignmentOptions.Left);
            t.overflowMode = TextOverflowModes.Overflow;
        }

        /// 描边小按钮：.bk-btn / .bk-foot button
        Image Btn(string s, float x, float y, float w, float h, bool border, bool primary, Action click)
        {
            var holder = GsUI.Place(_box, "btnh", x, y, w, h);
            var bd = GsUI.Img(holder, "bd", primary ? GsTheme.Accent : BtnBd);
            var bdrt = bd.rectTransform;
            bdrt.anchorMin = Vector2.zero; bdrt.anchorMax = Vector2.one;
            bdrt.offsetMin = Vector2.zero; bdrt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(4); bd.type = Image.Type.Sliced;
            bd.raycastTarget = false;

            var f = GsUI.Img(holder, "f", primary ? GsTheme.Accent : BtnBg);
            var frt = f.rectTransform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = new Vector2(1f, 1f); frt.offsetMax = new Vector2(-1f, -1f);
            f.sprite = GsSprites.RoundRect(3); f.type = Image.Type.Sliced;
            f.raycastTarget = true;
            var p = f.gameObject.AddComponent<GsPointer>();
            p.ClickE = _ => click();

            var t = GsUI.TxtIn(frt, "t", s, 11.5f, primary ? Color.white : GsTheme.Text, TextAlignmentOptions.Center);
            t.raycastTarget = false;
            return f;
        }

        /// 分段按钮 .bk-seg
        void Seg(float x, float y, float w, string[] labels, bool[] on, Action<int> pick)
        {
            var holder = GsUI.Place(_box, "seg", x, y, w, 22f);
            var hb = GsUI.Img(holder, "sbg", SegBg);
            var hbrt = hb.rectTransform;
            hbrt.anchorMin = Vector2.zero; hbrt.anchorMax = Vector2.one;
            hbrt.offsetMin = Vector2.zero; hbrt.offsetMax = Vector2.zero;
            hb.sprite = GsSprites.RoundRect(4); hb.type = Image.Type.Sliced;
            hb.raycastTarget = false;

            float inner = w - 4f;
            float seg = (inner - 2f) / Mathf.Max(1, labels.Length);
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var cell = GsUI.Place(holder, "s" + i, 2f + i * (seg + 1f), 2f, seg, 18f);
                if (on[i])
                {
                    var ob = GsUI.Img(cell, "on", GsTheme.Accent);
                    var ort = ob.rectTransform;
                    ort.anchorMin = Vector2.zero; ort.anchorMax = Vector2.one;
                    ort.offsetMin = Vector2.zero; ort.offsetMax = Vector2.zero;
                    ob.sprite = GsSprites.RoundRect(3); ob.type = Image.Type.Sliced;
                    ob.raycastTarget = true;
                }
                var hit = GsUI.Img(cell, "hit", new Color(1f, 1f, 1f, 0f));
                var hrt = hit.rectTransform;
                hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
                hrt.offsetMin = Vector2.zero; hrt.offsetMax = Vector2.zero;
                // GsUI.Img 默认 raycastTarget=false，这里必须自己打开，
                // 否则热区不接射线，分段按钮点了完全没反应
                hit.raycastTarget = true;
                var sp = hit.gameObject.AddComponent<GsPointer>();
                sp.ClickE = _ => pick(idx);

                var t = GsUI.TxtIn(cell, "t", labels[i], 11f, on[i] ? Color.white : Soft, TextAlignmentOptions.Center);
                t.raycastTarget = false;
                // hover 反馈：未选中的那格悬停变亮一点（对应 CSS .bk-seg button:hover）
                if (!on[i])
                {
                    var tint = t;
                    sp.Enter = () => { if (tint != null) tint.color = GsTheme.Text; };
                    sp.Exit = () => { if (tint != null) tint.color = Soft; };
                }
            }
        }

        /// 迷你滑条 .bk-mini：3px 轨道 + 填充 + 9px 点，可拖
        void BuildMiniSlider(float x, float y, float w)
        {
            if (w < 20f) w = 20f;
            var track = GsUI.Place(_box, "bmini", x, y + 4.5f, w, 3f);
            var tb = GsUI.Img(track, "tr", GsTheme.SliderTrack);
            var trt = tb.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            tb.sprite = GsSprites.RoundRect(4); tb.type = Image.Type.Sliced;
            tb.raycastTarget = false;

            float p = _tgt == null || _tgt.Max <= _tgt.Min
                ? 0f
                : Mathf.Clamp01((_eVal - _tgt.Min) / (_tgt.Max - _tgt.Min));

            var fill = GsUI.Img(track, "fl", GsTheme.Accent);
            var frt = fill.rectTransform;
            frt.anchorMin = new Vector2(0f, 0f); frt.anchorMax = new Vector2(0f, 1f);
            frt.pivot = new Vector2(0f, 0.5f);
            frt.sizeDelta = new Vector2(w * p, 0f); frt.anchoredPosition = Vector2.zero;
            fill.sprite = GsSprites.RoundRect(4); fill.type = Image.Type.Sliced;
            fill.raycastTarget = false;

            var dot = GsUI.Img(track, "dt", GsTheme.Accent);
            var drt = dot.rectTransform;
            drt.anchorMin = drt.anchorMax = new Vector2(0f, 0.5f);
            drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(9f, 9f);
            drt.anchoredPosition = new Vector2(w * p, 0f);
            dot.sprite = GsSprites.Circle(9);
            dot.raycastTarget = false;

            // 热区：比轨道高一圈，好点
            var hit = GsUI.Place(_box, "bhit", x, y - 4f, w, 12f);
            var hb = hit.gameObject.AddComponent<Image>();
            hb.color = new Color(1f, 1f, 1f, 0f);
            hb.raycastTarget = true;
            var sp = hit.gameObject.AddComponent<GsPointer>();
            Action<PointerEventData> apply = e =>
            {
                if (_tgt == null) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(hit, e.position, null, out var lp);
                float q = Mathf.Clamp01(lp.x / w);
                _eVal = Mathf.Round(_tgt.Min + (_tgt.Max - _tgt.Min) * q);
                float pp = Mathf.Clamp01((_eVal - _tgt.Min) / Mathf.Max(0.0001f, _tgt.Max - _tgt.Min));
                frt.sizeDelta = new Vector2(w * pp, 0f);
                drt.anchoredPosition = new Vector2(w * pp, 0f);
                if (_bnumTxt != null) _bnumTxt.text = SliderText();
            };
            sp.DownE = apply;
            sp.DragE = apply;
        }

        /// 选项行 .bk-opt：勾号 11 + 文字
        void OptRow(Transform parent, float y, float w, string text, bool sel, Action click)
        {
            var holder = GsUI.Place(parent, "bopt", 0f, y, w, BkOptH);
            var bg = GsUI.Img(holder, "bg", sel ? new Color(1f, 1f, 1f, 0.03f) : new Color(1f, 1f, 1f, 0f));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(4); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
            var sp = bg.gameObject.AddComponent<GsPointer>();
            sp.ClickE = _ => click();

            var tickHolder = GsUI.Place(holder, "tkh", 0f, 0f, 11f, BkOptH);
            var tick = GsUI.TxtIn(tickHolder, "tk", "✓", 10f, GsTheme.Accent, TextAlignmentOptions.Center);
            tick.alpha = sel ? 1f : 0f;

            var txtHolder = GsUI.Place(holder, "txh", 18f, 0f, w - 18f, BkOptH);
            GsUI.TxtIn(txtHolder, "t", text, 11.5f, sel ? GsTheme.Text : Soft, TextAlignmentOptions.Left);
        }

        Image _keyBtnBg;
        TextMeshProUGUI _keyBtnTxt;

        // ---------------------------------------------------------------- 列表原子
        void Place(Vector2 screenPos, float W, float H)
        {
            // 定位：贴光标右下，越界就翻到另一侧，最后整体夹进画布。
            // 尺寸走 GsUI.CanvasSize，画布一旦有缩放这里的算式不用改。
            var cv = GsUI.CanvasSize(_root);
            float s = GsUI.ScaleOf(_root);           // 菜单缩放：W/H 是本地单位，先换成屏幕像素
            float WS = W * s, HS = H * s;
            const float gap = 6f;

            float x = screenPos.x + 2f;
            if (x + WS > cv.x - gap) x = screenPos.x - WS - 2f;   // 右边放不下，翻到光标左侧
            float yy = screenPos.y - 2f;                          // 顶边贴光标，向下展开
            if (yy - HS < gap) yy = screenPos.y + HS + 2f;        // 下方放不下，翻到光标上方

            // 菜单比画布还高时 min 会超过 max，先各自收敛再夹，避免 Mathf.Clamp 反弹出屏
            x = Mathf.Clamp(x, gap, Mathf.Max(gap, cv.x - WS - gap));
            float yMax = Mathf.Max(gap, cv.y - gap);
            float yMin = Mathf.Min(HS + gap, yMax);
            yy = Mathf.Clamp(yy, yMin, yMax);

            _box.position = new Vector3(x, yy, 0f);

            // ctxIn 只在真正打开时播；编辑器里切 Toggle/On 是重排，不该每下都闪一次
            if (!_animIn)
            {
                _cg.alpha = 1f;
                _box.localScale = Vector3.one;
                return;
            }
            _animIn = false;
            _cg.alpha = 0f;
            _box.localScale = new Vector3(0.985f, 0.985f, 1f);
            GsTween.Run("ctx_in", 0f, 1f, 0.10f, t =>
            {
                if (_cg != null) _cg.alpha = t;
                if (_box != null)
                {
                    float s = Mathf.Lerp(0.985f, 1f, t);
                    _box.localScale = new Vector3(s, s, 1f);
                }
            }, () => { if (_box != null) _box.localScale = Vector3.one; }, GsEase.OutQuad);
        }

        void Item(float y, string ico, string text, string badge, bool danger, Action onClick)
        {
            var row = GsUI.Place(_box, "it", 0f, y, _box.sizeDelta.x, ItemH);

            var bg = GsUI.Img(row, "bg", new Color(1f, 1f, 1f, 0f));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(4); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
            var p = bg.gameObject.AddComponent<GsPointer>();
            p.ClickE = _ => onClick();
            p.Enter = () => bg.color = danger ? new Color(0.910f, 0.400f, 0.227f, 0.13f) : new Color(1f, 1f, 1f, 0.07f);
            p.Exit = () => bg.color = new Color(1f, 1f, 1f, 0f);

            Color fg = danger ? Danger : GsTheme.Text;
            float x = ItemPadH;

            var ich = GsUI.Place(row, "icoh", x, 0f, IcoW, ItemH);
            GsUI.TxtIn(ich, "ico", ico, 12f, danger ? Danger : Soft, TextAlignmentOptions.Center);
            x += IcoW + IcoGap;

            float badgeW = string.IsNullOrEmpty(badge) ? 0f : BadgeW + 8f;
            var txh = GsUI.Place(row, "txh", x, 0f, _box.sizeDelta.x - x - ItemPadH - badgeW, ItemH);
            var tx = GsUI.TxtIn(txh, "tx", text, 12f, fg, TextAlignmentOptions.Left);
            tx.overflowMode = TextOverflowModes.Ellipsis;

            if (!string.IsNullOrEmpty(badge))
            {
                var bd = GsUI.Panel(row, "kbd", _box.sizeDelta.x - ItemPadH - BadgeW, (ItemH - BadgeH) * 0.5f,
                    BadgeW, BadgeH, SegBg, 3, GsTheme.Hex("#23262F"), 1f);
                bd.raycastTarget = false;
                var bt = GsUI.TxtIn(bd.rectTransform.parent as RectTransform, "t", badge, 10f, Soft, TextAlignmentOptions.Center);
                bt.rectTransform.anchorMin = Vector2.zero; bt.rectTransform.anchorMax = Vector2.one;
                bt.rectTransform.offsetMin = Vector2.zero; bt.rectTransform.offsetMax = Vector2.zero;
                bt.raycastTarget = false;
            }
        }

        void Sep(float y)
        {
            var sh = GsUI.Place(_box, "seph", 6f, y + 4f, _box.sizeDelta.x - 12f, 1f);
            var line = GsUI.Img(sh, "sep", new Color(1f, 1f, 1f, 0.075f));
            line.rectTransform.anchorMin = Vector2.zero;
            line.rectTransform.anchorMax = Vector2.one;
            line.rectTransform.offsetMin = Vector2.zero;
            line.rectTransform.offsetMax = Vector2.zero;
            line.raycastTarget = false;
        }
    }
}
