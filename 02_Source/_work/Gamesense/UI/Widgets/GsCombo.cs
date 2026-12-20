// GsCombo.cs — 下拉（高 24 / 宽 ≥138 / 圆角 4）+ 全局弹层
// 弹层挂在 Canvas 根，用世界坐标定位，所以不受 ScrollRect 裁剪
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsOptItem
    {
        public string Text;
        public bool Sel;
        public Action Click;
    }

    public class GsPopup : MonoBehaviour
    {
        static GsPopup _inst;
        RectTransform _layer;
        RectTransform _box;
        Image _mask;
        CanvasGroup _cg;
        int _session;          // 每次开关递增，用来作废上一条关闭回调

        // 已建出来的选项行，供多选原地刷新勾选态用（不关层重开）
        readonly System.Collections.Generic.List<GsOptItem> _optItems = new System.Collections.Generic.List<GsOptItem>();
        readonly System.Collections.Generic.List<Image> _optBg = new System.Collections.Generic.List<Image>();
        readonly System.Collections.Generic.List<TextMeshProUGUI> _optTxt = new System.Collections.Generic.List<TextMeshProUGUI>();
        readonly System.Collections.Generic.List<TextMeshProUGUI> _optCheck = new System.Collections.Generic.List<TextMeshProUGUI>();

        public static GsPopup Inst
        {
            get
            {
                if (_inst == null)
                {
                    var go = new GameObject("~GsPopupLayer");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    _inst = go.AddComponent<GsPopup>();
                    _inst.Build();
                }
                return _inst;
            }
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsPopupCanvas", 9400, transform);   // 要高于设置浮窗(9200)，否则面板里的下拉被压住
            _layer = (RectTransform)cv.transform;

            var maskGo = GsUI.Fill(_layer, "mask", 0, 0, 0, 0);
            _mask = maskGo.gameObject.AddComponent<Image>();
            _mask.color = new Color(0, 0, 0, 0.001f);
            _mask.raycastTarget = true;
            var mp = maskGo.gameObject.AddComponent<GsPointer>();
            mp.ClickE = _ => Hide();
            _mask.gameObject.SetActive(false);

            _box = GsUI.Place(_layer, "popup", 0, 0, 150, 100);
            _cg = _box.gameObject.AddComponent<CanvasGroup>();
            _box.gameObject.SetActive(false);
        }

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        public static void Show(RectTransform anchor, List<GsOptItem> items, float minW = 150f, float optH = 31f)
        {
            var p = Inst;
            p._session++;
            p._mask.gameObject.SetActive(true);
            p._box.gameObject.SetActive(true);
            p._box.SetAsLastSibling();

            GsUI.DestroyChildren(p._box);
            p._optItems.Clear(); p._optBg.Clear(); p._optTxt.Clear(); p._optCheck.Clear();
            p._cg.alpha = 0f;
            p._cg.blocksRaycasts = true;

            // 尺寸
            float w = Mathf.Max(minW, anchor != null ? anchor.rect.width : 150f);
            float pad = 5f;
            float contentH = items.Count * optH;
            float h = contentH + pad * 2f;
            // 高度上限跟着屏幕走。原来写死 260：齿轮弹层 12 行只会露出 8 行，
            // 多出来的部分既看不到也不能滚（content 只有 RectMask2D 没有 ScrollRect）。
            float maxH = Mathf.Min(420f, Screen.height * 0.8f);
            bool clipped = h > maxH;
            if (clipped) h = maxH;

            p._box.sizeDelta = new Vector2(w, h);
            p._box.anchorMin = p._box.anchorMax = new Vector2(0f, 1f);
            p._box.pivot = new Vector2(0f, 1f);

            // 背景
            var bg = GsUI.Img(p._box, "bg", GsTheme.Group);
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect(6);
            bg.type = Image.Type.Sliced;

            var content = GsUI.Fill(p._box, "content", pad, pad, pad, pad);
            if (clipped) content.gameObject.AddComponent<RectMask2D>();

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var row = GsUI.Place(content, "opt" + i, 0f, i * optH, w - pad * 2f, optH - 1f);
                var img = GsUI.Img(row, "bg", it.Sel ? GsTheme.AccentA(0.10f) : new Color(0, 0, 0, 0));
                var irt = img.rectTransform;
                irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
                irt.offsetMin = Vector2.zero; irt.offsetMax = Vector2.zero;
                img.sprite = GsSprites.RoundRect(4);
                img.type = Image.Type.Sliced;
                img.raycastTarget = true;

                var txt = GsUI.TxtIn(row, "t", it.Text, 13f,
                                     it.Sel ? GsTheme.Accent : GsTheme.TextSoft,
                                     TextAlignmentOptions.Left, 9f, 0f, 22f, 0f);

                // 右侧勾：.check 默认 opacity 0，选中才淡入
                var ck = GsUI.TxtIn(row, "ck", "✓", 11f, GsTheme.Accent,
                                    TextAlignmentOptions.Right, 0f, 0f, 9f, 0f);
                ck.raycastTarget = false;
                ck.alpha = it.Sel ? 1f : 0f;

                p._optItems.Add(it);
                p._optBg.Add(img);
                p._optTxt.Add(txt);
                p._optCheck.Add(ck);

                var ptr = GsUI.Pointer(img);
                var captured = it;
                ptr.Enter = () =>
                {
                    if (captured.Sel) img.color = GsTheme.AccentA(0.16f);
                    else img.color = new Color(1, 1, 1, 0.045f);
                };
                ptr.Exit = () =>
                {
                    img.color = captured.Sel ? GsTheme.AccentA(0.10f) : new Color(0, 0, 0, 0);
                };
                ptr.ClickE = _ =>
                {
                    captured.Click?.Invoke();
                };
            }

            // 定位：默认贴 anchor 左下角往下展开；下方放不下翻到上方；左右越界夹回屏幕内。
            // 四角用 GsUI.WorldCorners 手算（GetWorldCorners 在 interop 下 out 数组不回写，永远拿到 0,0,0）。
            // 注意单位：corners 是屏幕像素，w/h 是画布本地单位，菜单缩放不是 100% 时要乘上比例，
            // 否则边界判断会按缩小后的尺寸算，弹层会变得贴不住屏幕边。
            var corners = new Vector3[4];
            GsUI.WorldCorners(anchor, corners);   // 0 左下 / 1 左上 / 2 右上 / 3 右下
            var cv = GsUI.CanvasSize(p._layer);
            float s = GsUI.ScaleOf(p._layer);
            float ws = w * s, hs = h * s;
            const float gap = 2f;

            float left = corners[0].x;
            float bottom = corners[0].y;
            float topY = corners[1].y;
            float y;

            if (bottom - hs >= gap)
            {
                // 往下展开：框的左上角对准行左下角
                p._box.pivot = new Vector2(0f, 1f);
                y = bottom;
                if (y - hs < gap) y = Mathf.Min(cv.y - gap, hs + gap);   // anchor 本身贴着屏幕底时的兜底
            }
            else
            {
                // 翻上去：框的左下角对准行左上角，向上长
                p._box.pivot = new Vector2(0f, 0f);
                y = topY + gap;
                if (y + hs > cv.y - gap) y = Mathf.Max(gap, cv.y - hs - gap);
                if (y < gap) { p._box.pivot = new Vector2(0f, 1f); y = Mathf.Min(bottom, cv.y - gap); }
            }

            float x = Mathf.Clamp(left, gap, Mathf.Max(gap, cv.x - ws - gap));
            p._box.position = new Vector3(x, y, 0f);

            // popIn：淡入 + 从上方 4px 落下（CSS translateY(-4px) -> none）
            var pBase = p._box.localPosition;
            float pIn = 4f;
            GsTween.Run("popup_in", 0f, 1f, GsTheme.TPopIn, t =>
            {
                if (p._cg != null) p._cg.alpha = t;
                if (p._box != null) p._box.localPosition = pBase + new Vector3(0f, pIn * (1f - t), 0f);
            }, () =>
            {
                if (p._box != null) p._box.localPosition = pBase;
            });
        }

        /// 多选时不关层，直接把新的勾选态刷到已有行上（避免关掉再开那种闪烁）
        public static void RefreshChecked(System.Collections.Generic.List<bool> flags)
        {
            var p = _inst;
            if (p == null || p._box == null || !p._box.gameObject.activeSelf) return;
            for (int i = 0; i < p._optBg.Count; i++)
            {
                bool on = flags != null && i < flags.Count && flags[i];
                p.ApplySel(i, on);
            }
        }

        void ApplySel(int i, bool on)
        {
            if (i < 0 || i >= _optBg.Count) return;
            if (i < _optItems.Count) _optItems[i].Sel = on;

            var img = _optBg[i];
            if (img != null) img.color = on ? GsTheme.AccentA(0.10f) : new Color(0f, 0f, 0f, 0f);

            var tx = _optTxt[i];
            if (tx != null) tx.color = on ? GsTheme.Accent : GsTheme.TextSoft;

            var ck = _optCheck[i];
            if (ck != null) ck.alpha = on ? 1f : 0f;
        }

        /// <summary>不等 0.1s 淡出、立即收起（紧接着要弹输入框 / 其他浮层时用，避免遮罩继续挡点击）。</summary>
        public static void HideNow()
        {
            var p = _inst;
            if (p == null || p._box == null) return;
            p._session++;
            if (p._box != null) p._box.gameObject.SetActive(false);
            if (p._mask != null) p._mask.gameObject.SetActive(false);
        }

        public static void Hide()
        {
            var p = _inst;
            if (p == null || p._box == null) return;
            if (!p._box.gameObject.activeSelf) return;
            var box = p._box;
            var mask = p._mask;
            var cg = p._cg;
            int my = ++p._session;
            GsTween.Run("popup_out", 1f, 0f, 0.10f, t => { if (cg != null) cg.alpha = t; },
                () =>
                {
                    // 关闭动画只有 0.1s，期间如果又点开了一个下拉，这条回调不能把它关掉
                    if (p == null || p._session != my) return;
                    if (box != null) box.gameObject.SetActive(false);
                    if (mask != null) mask.gameObject.SetActive(false);
                });
        }
    }

    public class GsCombo : MonoBehaviour
    {
        public List<string> Opts = new List<string>();
        public int Idx;
        public bool Multi;
        public List<bool> Checked = new List<bool>();
        public string Empty;
        public string FallbackPreview = "";
        /// <summary>窄容器里的多选（网页 data-compact）：勾选超过两项时折叠成「前两项, +N」</summary>
        public bool Compact;

        public Action<int> OnIndex;
        public Action OnMultiChanged;

        TextMeshProUGUI _txt;
        CanvasGroup _pcg;
        Vector2? _pvHome;
        string _lastText;
        RectTransform _rt;
        Image _bg;
        readonly int _uid = GsUI.NextUid();

        public static GsCombo Create(Transform parent, float x, float y, float w, float h,
                                     List<string> opts, int idx, bool multi, List<bool> checkedFlags,
                                     string empty, string preview, Action<int> onIdx, Action onMulti,
                                     bool compact = false)
        {
            var rt = GsUI.Place(parent, "combo", x, y, w, h);
            var c = rt.gameObject.AddComponent<GsCombo>();
            c._rt = rt;
            c.Opts = opts ?? new List<string>();
            c.Idx = idx;
            c.Multi = multi;
            c.Checked = checkedFlags ?? new List<bool>();
            c.Empty = empty;
            c.FallbackPreview = preview ?? "";
            c.Compact = compact;
            c.OnIndex = onIdx;
            c.OnMultiChanged = onMulti;

            var bg = GsUI.Panel(rt, "box", 0f, 0f, w, h, GsTheme.ComboBg, 4, GsTheme.BorderSoft, 1f);
            c._bg = bg;
            var holder = bg.rectTransform.parent as RectTransform;

            c._txt = GsUI.TxtIn(holder, "t", "", 13f, GsTheme.TextSoft, TextAlignmentOptions.Left, 7f, 0f, 18f, 0f);

            var chev = GsUI.TxtIn(holder, "chev", "▾", 11f, GsTheme.TextDisabled, TextAlignmentOptions.Right, 0f, 0f, 7f, 0f);

            var hit = GsUI.Fill(rt, "hit", 0, 0, 0, 0).gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0.001f);
            hit.raycastTarget = true;
            var ptr = hit.gameObject.AddComponent<GsPointer>();
            ptr.ClickE = _ => c.Toggle();
            ptr.Enter = () => { if (c._bg != null) c._bg.color = GsTheme.FieldHover; };
            ptr.Exit = () => { if (c._bg != null) c._bg.color = GsTheme.ComboBg; };

            c.Refresh();
            return c;
        }

        public void Toggle()
        {
            if (GsPopup.IsOpen) { GsPopup.Hide(); return; }

            var items = new List<GsOptItem>();
            for (int i = 0; i < Opts.Count; i++)
            {
                int ii = i;
                bool sel = Multi ? (ii < Checked.Count && Checked[ii]) : (ii == Idx);
                items.Add(new GsOptItem
                {
                    Text = GsI18n.Opt(Opts[ii]),
                    Sel = sel,
                    Click = () =>
                    {
                        if (Multi)
                        {
                            while (Checked.Count < Opts.Count) Checked.Add(false);
                            // 第一项是「All」的多选：All 作为全选开关，勾/取消任一子项时自动同步 All
                            bool hasAll = Opts.Count > 1 && string.Equals(Opts[0], "All", StringComparison.OrdinalIgnoreCase);
                            if (hasAll)
                            {
                                if (ii == 0)
                                {
                                    bool allOn = true;
                                    for (int k = 1; k < Opts.Count; k++)
                                        if (k >= Checked.Count || !Checked[k]) { allOn = false; break; }
                                    for (int k = 0; k < Opts.Count; k++) Checked[k] = !allOn;
                                }
                                else
                                {
                                    Checked[ii] = !Checked[ii];
                                    bool allOn = true;
                                    for (int k = 1; k < Opts.Count; k++)
                                        if (!Checked[k]) { allOn = false; break; }
                                    Checked[0] = allOn;
                                }
                            }
                            else
                            {
                                Checked[ii] = !Checked[ii];
                            }
                            Refresh();
                            OnMultiChanged?.Invoke();
                            // 多选原地刷新，弹层保持打开，勾可以一项项累加
                            GsPopup.RefreshChecked(Checked);
                        }
                        else
                        {
                            Idx = ii;
                            Refresh();
                            OnIndex?.Invoke(ii);
                            GsPopup.Hide();
                        }
                    }
                });
            }
            GsPopup.Show(_rt, items, GsTheme.ComboMinW);
        }

        public void Refresh()
        {
            if (_txt == null) return;
            if (Multi)
            {
                var parts = new List<string>();
                bool hasAll = Opts.Count > 1 && string.Equals(Opts[0], "All", StringComparison.OrdinalIgnoreCase);
                if (hasAll && Checked.Count > 0 && Checked[0])
                {
                    parts.Add(GsI18n.Opt(Opts[0]));
                }
                else
                {
                    for (int i = hasAll ? 1 : 0; i < Opts.Count && i < Checked.Count; i++)
                        if (Checked[i]) parts.Add(GsI18n.Opt(Opts[i]));
                }
                if (parts.Count == 0)
                    _txt.text = GsI18n.Opt(string.IsNullOrEmpty(Empty) ? "Select" : Empty);
                else if (Compact && parts.Count > 2)
                    // 网页：窄面板里只显示前两项，其余折叠成 +N
                    _txt.text = parts[0] + ", " + parts[1] + " +" + (parts.Count - 2);
                else
                    _txt.text = string.Join(", ", parts.ToArray());
                _txt.color = parts.Count == 0 ? GsTheme.TextDisabled : GsTheme.Text;
            }
            else
            {
                if (Opts.Count == 0)
                {
                    _txt.text = string.IsNullOrEmpty(FallbackPreview) ? "—" : GsI18n.Opt(FallbackPreview);
                    _txt.color = GsTheme.TextSoft;
                }
                else
                {
                    int i = Mathf.Clamp(Idx, 0, Opts.Count - 1);
                    _txt.text = GsI18n.Opt(Opts[i]);
                    _txt.color = GsTheme.Text;
                }
            }
            if (!string.IsNullOrEmpty(_lastText) && _lastText != _txt.text) AnimPreview();
            _lastText = _txt.text;
        }

        /// 下拉预览文字变化时的过渡（对应 CSS previewIn：上浮 5px + 淡入，0.22s）
        void AnimPreview()
        {
            if (_txt == null) return;
            var rt = _txt.rectTransform;
            if (_pcg == null) _pcg = _txt.gameObject.AddComponent<CanvasGroup>();
            if (!_pvHome.HasValue) _pvHome = rt.anchoredPosition;
            var home = _pvHome.Value;
            var cg = _pcg;
            GsTween.Run("pv_" + _uid, 0f, 1f, 0.22f, t =>
            {
                if (cg != null) cg.alpha = t;
                if (rt != null) rt.anchoredPosition = Vector2.Lerp(home + new Vector2(0f, -5f), home, t);
            }, () =>
            {
                if (rt != null) rt.anchoredPosition = home;
                if (cg != null) cg.alpha = 1f;
            });
        }
    }
}
