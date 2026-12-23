// GsKeybinds.cs — 快捷键窗口，对应 CSS .kw-window（NL 的 Keybinds 页）
// 入口：右键任意功能行（HTML: document contextmenu -> openCtx -> Keybinds）
// 表结构照抄 HTML：功能 / 按键 / 模式 / 显示在快捷键列表 / 新值 / 删除
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    /// 一条快捷键绑定
    public class KbBind
    {
        public string FuncKey;      // RowDef.Key，稳定标识
        public string FuncName;     // 当前语言下的显示名
        public string Path;         // 所属页/卡，空则归「全局」
        public string Key;          // "MouseRight" / "F" / "" 表示未绑定
        public KeyCode Code = KeyCode.None;   // 同上，运行时派发用
        public bool Hold;           // false = 切换，true = 按住
        public bool Show = true;    // 显示在快捷键列表
        public bool NewVal = true;  // 触发时写入的新值（开关类）
        public float Num;           // 滑条类：触发时写入的数值
        public int Opt = -1;        // 下拉类：触发时选中的项
        public List<bool> Checks;   // 多选类：触发时勾选的项
        public RowKind Kind = RowKind.Switch;   // 这一行是什么控件
        public string ValText = "";             // 「新值」列的文字
    }

    public class GsKeybinds : MonoBehaviour
    {
        // ---------- 尺寸（全部取自 CSS）----------
        const float BarH = 38f;
        const float TopGap = 56f;       // .kw-window{top:56px}
        const float MaxW = 1076f;       // width:min(1076px, calc(100vw - 96px))
        const float SidePad = 96f;
        const float BodyPadL = 10f, BodyPadR = 10f, BodyPadT = 8f, BodyPadB = 12f;
        const float CardPadX = 4f, CardPadT = 2f, CardPadB = 5f;
        const float PathH = 30f, HeadH = 26f, RowH = 38f;
        const float ColGap = 10f;
        const float DelW = 24f;
        const float KeyH = 26f;
        static readonly float[] ColFr = { 1.32f, 0.96f, 1.16f, 1.12f };  // 后四列，第一列单独算

        static GsKeybinds _inst;
        public static readonly List<KbBind> Binds = new List<KbBind>();

        RectTransform _box;
        CanvasGroup _cg;
        TextMeshProUGUI _title;
        GsScroll _scroll;

        int _session;                   // 每次开关递增，作废上一条关闭回调
        int _waitIdx = -1;              // 正在等按键的绑定下标
        float _waitAt;                  // 进入等待的时刻，防止同一帧的右键立刻被吃掉
        bool _drag; Vector2 _dragOff;
        Vector2 _home;

        public static bool IsOpen => _inst != null && _inst._box != null && _inst._box.gameObject.activeSelf;

        /// 等按键时按 Esc 只取消等待，不该把窗口一起关掉；GsDriver 靠这个时间戳让路
        public static float LastEscAt = -100f;

        static string L(string en, string zh) => GsFonts.Sanitize(GsI18n.IsZh ? zh : en);

        /// <summary>快捷键绑定改动了：通知自动保存，把改动写进当前 cfg。</summary>
        public static void Touch()
        {
            try { GsAutoSave.Mark(); } catch { }
        }

        // ---------------------------------------------------------------- 开关
        public static void Show()
        {
            if (_inst == null)
            {
                var go = new GameObject("~GsKeybinds");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _inst = go.AddComponent<GsKeybinds>();
                _inst.Build();
            }
            _inst.Rebuild();
            _inst._box.gameObject.SetActive(true);
            _inst.PlaceTopOnce();
            _inst._box.SetAsLastSibling();
            _inst._session++;
            _inst._cg.alpha = 0f;
            var b = _inst._box;
            _inst._home = b.anchoredPosition;
            var from = _inst._home + new Vector2(0f, 4f);
            GsTween.Run("kw_in", 0f, 1f, GsTheme.TPopIn, t =>
            {
                if (_inst == null || _inst._cg == null) return;
                _inst._cg.alpha = t;
                if (_inst._box != null) _inst._box.anchoredPosition = Vector2.Lerp(from, _inst._home, t);
            }, () =>
            {
                if (_inst != null && _inst._box != null) _inst._box.anchoredPosition = _inst._home;
            });
        }

        public static void Hide()
        {
            if (_inst == null || _inst._box == null) return;
            _inst._waitIdx = -1;
            var box = _inst._box; var cg = _inst._cg;
            int my = ++_inst._session;
            GsTween.Run("kw_out", 1f, 0f, 0.10f, t => { if (cg != null) cg.alpha = t; },
                () =>
                {
                    if (_inst == null || _inst._session != my) return;
                    if (box != null) box.gameObject.SetActive(false);
                });
        }

        /// 保证某个功能在绑定表里有一条记录，没有就新建；供窗口和内嵌胶囊共用
        public static KbBind EnsureBind(string funcKey, string funcName, string path)
        {
            if (string.IsNullOrEmpty(funcKey)) return null;
            int idx = Binds.FindIndex(b => b != null && b.FuncKey == funcKey);
            if (idx < 0)
            {
                var nb = new KbBind
                {
                    FuncKey = funcKey, FuncName = funcName ?? "", Path = path ?? "",
                    Kind = RowKind.Switch, NewVal = true
                };
                Binds.Add(nb);
                return nb;
            }
            var e = Binds[idx];
            if (!string.IsNullOrEmpty(funcName)) e.FuncName = funcName;   // 语言可能切过
            if (!string.IsNullOrEmpty(path)) e.Path = path;
            return e;
        }

        /// 右键某功能行：没有绑定就建一条空的，然后打开窗口
        public static void OpenFor(string funcKey, string funcName, string path)
        {
            if (string.IsNullOrEmpty(funcKey)) return;
            EnsureBind(funcKey, funcName, path);
            Show();
        }

        // ---------------------------------------------------------------- 构建
        bool _placed;
        bool _userMoved;                   // 用户手动拖过位置：重算高度时保留拖动结果

        /// 首次显示时按 .kw-window 的 top:56px 贴顶居中；之后用户拖过就尊重拖动结果
        void PlaceTopOnce()
        {
            if (_placed || _box == null) return;
            _placed = true;
            float h = _box.sizeDelta.y;
            var cr = ScreenRect();
            _box.anchoredPosition = new Vector2(0f, Mathf.Max(0f, cr.height * 0.5f - TopGap - h * 0.5f));
        }

        /// 画布可见区域（本地单位）。Canvas 是 ConstantPixelSize，scaleFactor=UiScale 时
        /// Screen.width/height 是像素，和 anchoredPosition 的单位对不上，直接用会把窗口顶出屏幕。
        Rect ScreenRect()
        {
            try
            {
                var prt = _box != null ? _box.parent as RectTransform : null;
                if (prt != null && prt.rect.width > 1f && prt.rect.height > 1f) return prt.rect;
            }
            catch { }
            return new Rect(0f, 0f, Screen.width, Screen.height);
        }

        void Build()
        {
            var cv = GsUI.MakeCanvas("GsKeybindsCanvas", 9300, transform);
            var root = (RectTransform)cv.transform;

            _box = GsUI.Rect(root, "kw");
            _box.anchorMin = _box.anchorMax = new Vector2(0.5f, 0.5f);
            _box.pivot = new Vector2(0.5f, 0.5f);
            _box.sizeDelta = new Vector2(MaxW, 300f);
            _box.anchoredPosition = Vector2.zero;
            _cg = _box.gameObject.AddComponent<CanvasGroup>();

            // 外阴影 + 1px 边框 + 底
            var sh = GsUI.Img(_box, "shadow", Color.white);
            var srt = sh.rectTransform;
            srt.anchorMin = Vector2.zero; srt.anchorMax = Vector2.one;
            srt.offsetMin = new Vector2(-22f, -30f); srt.offsetMax = new Vector2(22f, 24f);
            sh.sprite = GsSprites.SoftShadow(6, 30, 0.80f);
            sh.type = Image.Type.Sliced;
            sh.raycastTarget = false;

            var bd = GsUI.Img(_box, "bd", new Color(1f, 1f, 1f, 0.13f));
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(6); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(_box, "bg", GsTheme.Hex("#080A11"));
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(5); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            // ---------- 标题条 ----------
            var bar = GsUI.Place(_box, "bar", 1f, 1f, MaxW - 2f, BarH);
            var hit = bar.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;
            var cvRt = (RectTransform)cv.transform;
            var pd = bar.gameObject.AddComponent<GsPointer>();
            pd.DownE = e =>
            {
                _drag = true;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cvRt, e.position, null, out var lp);
                _dragOff = _box.anchoredPosition - lp;
            };
            pd.DragE = e =>
            {
                if (!_drag || _box == null) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cvRt, e.position, null, out var lp);
                var p = lp + _dragOff;
                var cr = ScreenRect();
                float hx = Mathf.Max(0f, cr.width * 0.5f - _box.sizeDelta.x * 0.5f);
                float hy = Mathf.Max(0f, cr.height * 0.5f - _box.sizeDelta.y * 0.5f);
                p.x = Mathf.Clamp(p.x, -hx, hx);
                p.y = Mathf.Clamp(p.y, -hy, hy);
                _box.anchoredPosition = p;
                _home = p;
                _userMoved = true;
            };
            pd.UpE = e => _drag = false;

            var bl = GsUI.Img(bar, "line", new Color(1f, 1f, 1f, 0.055f));
            var blrt = bl.rectTransform;
            blrt.anchorMin = new Vector2(0f, 0f); blrt.anchorMax = new Vector2(1f, 0f);
            blrt.pivot = new Vector2(0.5f, 0f);
            blrt.offsetMin = Vector2.zero; blrt.offsetMax = new Vector2(0f, 1f);
            bl.raycastTarget = false;

            _title = GsUI.TxtIn(bar, "t", "", 12.5f, GsTheme.Text, TextAlignmentOptions.Center,
                                60f, 0f, 60f, 0f);
            _title.characterSpacing = 0.3f / 12.5f * 100f;

            var xRt = GsUI.Place(bar, "x", MaxW - 2f - 10f - 24f, (BarH - 24f) * 0.5f, 24f, 24f);
            var xBg = GsUI.Img(xRt, "bg", new Color(0f, 0f, 0f, 0f));
            var xbrt = xBg.rectTransform;
            xbrt.anchorMin = Vector2.zero; xbrt.anchorMax = Vector2.one;
            xbrt.offsetMin = Vector2.zero; xbrt.offsetMax = Vector2.zero;
            xBg.sprite = GsSprites.RoundRect(4); xBg.type = Image.Type.Sliced;
            xBg.raycastTarget = true;
            var xTx = GsUI.TxtIn(xRt, "t", "✕", 13f, GsTheme.TextSoft, TextAlignmentOptions.Center);
            var xp = xBg.gameObject.AddComponent<GsPointer>();
            xp.ClickE = _ => Hide();
            xp.Enter = () => { xTx.color = GsTheme.Text; xBg.color = new Color(1f, 1f, 1f, 0.07f); };
            xp.Exit = () => { xTx.color = GsTheme.TextSoft; xBg.color = new Color(0f, 0f, 0f, 0f); };

            _box.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- 表内容
        void Rebuild()
        {
            if (_box == null) return;
            if (_title != null) _title.text = L("Keybinds", "快捷键");

            var cr = ScreenRect();
            float vbW = cr.width, vbH = cr.height;
            float W = Mathf.Min(MaxW, vbW - SidePad);
            float bodyW = W - BodyPadL - BodyPadR;

            // 内置绑定的显示名/分组跟着语言走（初始化时定死会停在旧语言）
            for (int i = 0; i < Binds.Count; i++)
            {
                var b = Binds[i];
                if (b == null) continue;
                if (b.FuncKey == "tpToggle")
                {
                    b.FuncName = L("Visual: Third Person Toggle", "视觉：第三人称开关");
                    b.Path = L("Visual / Third Person", "视觉 / 第三人称");
                }
                else if (b.FuncKey == "flHold")
                {
                    b.FuncName = L("Flea: Quick Offer in Menu (Hold)", "跳蚤：右键快捷上架（按住）");
                    b.Path = L("Misc / Flea", "杂项 / 跳蚤市场");
                }
            }

            // 先按内容算高度
            var groups = GroupByPath();
            float contentH = 0f;
            foreach (var g in groups)
                contentH += PathH + CardPadT + CardPadB + HeadH + g.Value.Count * RowH + 6f;

            float maxBody = Mathf.Max(80f, vbH - 128f - BarH);
            float bodyH = Mathf.Max(60f, Mathf.Min(contentH, maxBody));
            float H = BarH + bodyH;

            // 位置：默认贴顶居中；拖过就保留拖动位置；一律夹在画布可见范围内（按画布单位，不再用像素）
            _box.sizeDelta = new Vector2(W, H);
            float hx2 = Mathf.Max(0f, vbW * 0.5f - W * 0.5f);
            float hy2 = Mathf.Max(0f, vbH * 0.5f - H * 0.5f);
            Vector2 pos = _userMoved ? _box.anchoredPosition : new Vector2(0f, vbH * 0.5f - TopGap - H * 0.5f);
            pos.x = Mathf.Clamp(pos.x, -hx2, hx2);
            pos.y = Mathf.Clamp(pos.y, -hy2, hy2);
            _box.anchoredPosition = pos;
            _home = pos;

            // 标题条宽度跟随
            var bar = _box.Find("bar") as RectTransform;
            if (bar != null) bar.sizeDelta = new Vector2(W - 2f, BarH);
            var xRt2 = bar != null ? bar.Find("x") as RectTransform : null;
            if (xRt2 != null) xRt2.anchoredPosition = new Vector2(W - 2f - 10f - 24f, xRt2.anchoredPosition.y);

            // 清掉旧的滚动区
            var old = _box.Find("kb_body");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            if (Binds.Count == 0)
            {
                var emptyHost = GsUI.Place(_box, "kb_body", BodyPadL, BarH + BodyPadT, bodyW, bodyH);
                GsUI.TxtIn(emptyHost, "empty",
                           L("No keybinds yet — right-click any option to create one.",
                             "还没有绑定 —— 右键任意选项即可创建。"),
                           12f, GsTheme.TextDisabled, TextAlignmentOptions.Top, 10f, 26f, 10f, 0f);
                return;
            }

            _scroll = GsScroll.Create(_box, BodyPadL, BarH + BodyPadT, bodyW, bodyH, 0f);
            _scroll.gameObject.name = "kb_body";
            var croot = _scroll.Content;
            _scroll.SetContentHeight(contentH + BodyPadB);

            float y = 0f;
            foreach (var g in groups)
            {
                float cardH = PathH + CardPadT + CardPadB + HeadH + g.Value.Count * RowH;
                var card = GsUI.Panel(croot, "card", 0f, y + PathH, bodyW - 6f, cardH - PathH,
                                      new Color(1f, 1f, 1f, 0.022f), 6, new Color(1f, 1f, 1f, 0.05f), 1f);
                card.raycastTarget = false;
                var cardRt = card.rectTransform;

                // 路径行
                var pathRow = GsUI.Place(croot, "pathrow", 0f, y, bodyW - 6f, PathH);
                var pathTx = GsUI.TxtIn(pathRow, "p", "⌄  " + g.Key, 11f, GsTheme.TextDisabled,
                                        TextAlignmentOptions.Left, 10f, 0f, 10f, 0f);
                pathTx.characterSpacing = 0.02f * 100f;

                // 表头
                float innerW = bodyW - 6f - CardPadX * 2f - 20f;
                float[] cw = ColWidths(innerW);
                float hx = CardPadX + 10f;
                string[] heads =
                {
                    L("Function", "功能"), L("Key", "按键"), L("Mode", "模式"),
                    L("Show in keybind list", "显示在快捷键列表"), L("New value", "新值")
                };
                var headRow = GsUI.Place(cardRt, "head", CardPadX + 10f, CardPadT, innerW, HeadH);
                hx = 0f;
                for (int c = 0; c < 5; c++)
                {
                    var hc = GsUI.Place(headRow, "h" + c, hx, 0f, cw[c], HeadH);
                    GsUI.TxtIn(hc, "t", heads[c], 11f, GsTheme.TextDisabled, TextAlignmentOptions.Center);
                    hx += cw[c] + ColGap;
                }

                // 行
                for (int i = 0; i < g.Value.Count; i++)
                {
                    DrawRow(cardRt, g.Value[i], CardPadT + HeadH + i * RowH, cw);
                }

                y += cardH + 6f;
            }
        }

        /// 的 5 列宽度（第一列 1.32fr，其余四列按比例，删除列固定 24）
        float[] ColWidths(float innerW)
        {
            float avail = innerW - DelW - ColGap * 5f;
            float sum = 1.32f + 0.96f + 1.16f + 1.12f + 1.00f;
            float first = Mathf.Max(150f, avail * 1.32f / sum);
            float rest = avail - first;
            float restSum = 0.96f + 1.16f + 1.12f + 1.00f;
            var w = new float[5];
            w[0] = first;
            w[1] = rest * 0.96f / restSum;
            w[2] = rest * 1.16f / restSum;
            w[3] = rest * 1.12f / restSum;
            w[4] = rest * 1.00f / restSum;
            return w;
        }

        void DrawRow(RectTransform card, KbBind b, float y, float[] cw)
        {
            float x = CardPadX + 10f;
            int bi = Binds.IndexOf(b);

            // 功能名
            var fCell = GsUI.Place(card, "f" + bi, x, y, cw[0], RowH);
            GsUI.TxtIn(fCell, "t", b.FuncName, 12.5f, GsTheme.Text, TextAlignmentOptions.Center);
            x += cw[0] + ColGap;

            // 按键格：照着主菜单开关做成胶囊按钮（绑定=蓝点在右，未绑定=灰点在左），点击仍是改键
            bool waiting = _waitIdx == bi;
            bool bound = !string.IsNullOrEmpty(b.Key);
            string keyText = waiting ? L("Press any key…", "按任意键…")
                            : (bound ? b.Key : L("Unbound", "未绑定"));
            float capW = Mathf.Min(cw[1], 132f);
            float capX = x + (cw[1] - capW) * 0.5f;
            Color capFill = waiting ? GsTheme.AccentA(0.16f)
                          : (bound ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.20f)
                                   : GsTheme.Hex("#161A24"));
            Color capBorder = waiting ? GsTheme.Accent
                            : (bound ? new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.42f)
                                     : new Color(1f, 1f, 1f, 0.07f));
            Color knobCol = waiting ? GsTheme.AccentHi
                          : (bound ? GsTheme.Accent : GsTheme.Hex("#555C6B"));
            Color capTx = waiting ? GsTheme.AccentHi
                        : (bound ? GsTheme.Text : GsTheme.TextDisabled);
            var keyBg = GsUI.Panel(card, "k" + bi, capX, y + (RowH - KeyH) * 0.5f, capW, KeyH,
                                   capFill, 13, capBorder, 1f);
            var keyHolder = keyBg.rectTransform.parent as RectTransform;
            var knobRt = GsUI.Place(keyHolder, "knob", bound || waiting ? capW - 4f - 18f : 4f, 4f, 18f, 18f);
            var knob = knobRt.gameObject.AddComponent<Image>();
            knob.sprite = GsSprites.Circle(18);
            knob.color = knobCol;
            knob.raycastTarget = false;
            var keyTx = GsUI.TxtIn(keyHolder, "t", keyText, 11.5f, capTx,
                                   TextAlignmentOptions.Center, 24f, 0f, 24f, 0f);
            // GsUI.Panel 返回的填充图默认 raycastTarget=false，不打开的话整块点不到（点文字没反应）
            keyBg.raycastTarget = true;
            var kp = keyBg.gameObject.AddComponent<GsPointer>();
            kp.ClickE = _ =>
            {
                _waitIdx = bi;
                _waitAt = Time.unscaledTime;
                Rebuild();
            };
            kp.RightE = _ =>
            {
                // 右键清空绑定（恢复「未绑定」）
                if (_waitIdx == bi) _waitIdx = -1;
                b.Key = ""; b.Code = KeyCode.None;
                Touch();
                Rebuild();
            };
            kp.Enter = () => { if (!waiting) keyTx.color = bound ? Color.white : GsTheme.Text; };
            kp.Exit = () => { if (!waiting) keyTx.color = capTx; };
            x += cw[1] + ColGap;

            // 模式
            string modeText = (b.Hold ? L("Hold", "按住") : L("Toggle", "切换")) + "  ▾";
            DrawSel(card, "m" + bi, x, y, cw[2], modeText, cell =>
            {
                var items = new List<GsOptItem>
                {
                    new GsOptItem { Text = L("Toggle", "切换"), Sel = !b.Hold, Click = () => { b.Hold = false; Touch(); Rebuild(); } },
                    new GsOptItem { Text = L("Hold", "按住"),   Sel = b.Hold,  Click = () => { b.Hold = true;  Touch(); Rebuild(); } },
                };
                GsPopup.Show(cell, items, cw[2], 30f);
            });
            x += cw[2] + ColGap;

            // 显示在列表
            string showText = (b.Show ? L("Shown", "显示") : L("Hidden", "隐藏")) + "  ▾";
            DrawSel(card, "s" + bi, x, y, cw[3], showText, cell =>
            {
                var items = new List<GsOptItem>
                {
                    new GsOptItem { Text = L("Shown", "显示"),  Sel = b.Show,  Click = () => { b.Show = true;  Touch(); Rebuild(); } },
                    new GsOptItem { Text = L("Hidden", "隐藏"), Sel = !b.Show, Click = () => { b.Show = false; Touch(); Rebuild(); } },
                };
                GsPopup.Show(cell, items, cw[3], 30f);
            });
            x += cw[3] + ColGap;

            // 新值（开关类只有 开/关）
            string valText;
            if (!string.IsNullOrEmpty(b.ValText)) valText = b.ValText;
            else valText = (b.NewVal ? L("On", "开启") : L("Off", "关闭"));
            if (b.Kind == RowKind.Switch) valText += "  ▾";
            DrawSel(card, "v" + bi, x, y, cw[4], valText, cell =>
            {
                // 只有开关类在这一列能直接改；滑条/下拉的值走功能行右键菜单
                if (b.Kind != RowKind.Switch) return;
                var items = new List<GsOptItem>
                {
                    new GsOptItem { Text = L("On", "开启"),  Sel = b.NewVal,  Click = () => { b.NewVal = true;  b.ValText = L("On", "开启"); Touch(); Rebuild(); } },
                    new GsOptItem { Text = L("Off", "关闭"), Sel = !b.NewVal, Click = () => { b.NewVal = false; b.ValText = L("Off", "关闭"); Touch(); Rebuild(); } },
                };
                GsPopup.Show(cell, items, cw[4], 30f);
            });
            x += cw[4] + ColGap;

            // 删除
            var delRt = GsUI.Place(card, "d" + bi, x, y + (RowH - 20f) * 0.5f, 20f, 20f);
            var delTx = GsUI.TxtIn(delRt, "t", "✕", 13f, GsTheme.TextDisabled, TextAlignmentOptions.Center);
            var delBg = delRt.gameObject.AddComponent<Image>();
            delBg.color = new Color(0f, 0f, 0f, 0f);
            delBg.raycastTarget = true;
            var dp = delBg.gameObject.AddComponent<GsPointer>();
            dp.ClickE = _ =>
            {
                Binds.Remove(b);
                // 删掉之后后面所有元素前移一位，正在等按键的那个下标要跟着调整，否则会指到别人
                if (_waitIdx == bi) _waitIdx = -1;
                else if (_waitIdx > bi) _waitIdx--;
                Touch();
                Rebuild();
            };
            dp.Enter = () => { delTx.color = new Color(1f, 0.42f, 0.42f, 1f); };
            dp.Exit = () => { delTx.color = GsTheme.TextDisabled; };
        }

        /// .kw-sel 那种透明下拉：hover 才出底
        void DrawSel(RectTransform host, string name, float x, float y, float w, string text, Action<RectTransform> onClick)
        {
            var rt = GsUI.Place(host, name, x, y + (RowH - KeyH) * 0.5f, w, KeyH);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0f);
            bg.sprite = GsSprites.RoundRect(3);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;
            var tx = GsUI.TxtIn(rt, "t", text, 11.5f, GsTheme.TextSoft, TextAlignmentOptions.Center, 8f, 0f, 8f, 0f);
            var p = bg.gameObject.AddComponent<GsPointer>();
            p.ClickE = _ => onClick(rt);
            p.Enter = () => { bg.color = new Color(1f, 1f, 1f, 0.06f); tx.color = GsTheme.Text; };
            p.Exit = () => { bg.color = new Color(0f, 0f, 0f, 0f); tx.color = GsTheme.TextSoft; };
        }

        /// 按 Path 分组，空路径归「全局」
        Dictionary<string, List<KbBind>> GroupByPath()
        {
            var d = new Dictionary<string, List<KbBind>>();
            string all = L("Global", "全局");
            foreach (var b in Binds)
            {
                if (!b.Show) continue;
                string k = string.IsNullOrEmpty(b.Path) ? all : b.Path;
                if (!d.TryGetValue(k, out var list)) { list = new List<KbBind>(); d[k] = list; }
                list.Add(b);
            }
            // 全局永远排最后
            var ordered = new Dictionary<string, List<KbBind>>();
            foreach (var kv in d) if (kv.Key != all) ordered[kv.Key] = kv.Value;
            if (d.TryGetValue(all, out var g)) ordered[all] = g;
            return ordered;
        }

        // ---------------------------------------------------------------- 按键捕获
        static KeyCode[] _keyList;
        static KeyCode[] KeyList
        {
            get
            {
                if (_keyList != null) return _keyList;
                var src = (KeyCode[])Enum.GetValues(typeof(KeyCode));
                var list = new List<KeyCode>();
                foreach (var k in src)
                {
                    if (k == KeyCode.None) continue;
                    if (k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6) continue;
                    if (k == KeyCode.Escape) continue;
                    string s = k.ToString();
                    // 修饰键单独按不出来，跳过
                    if (s == "LeftShift" || s == "RightShift" || s == "LeftControl" || s == "RightControl"
                        || s == "LeftAlt" || s == "RightAlt" || s == "LeftCommand" || s == "RightCommand"
                        || s == "CapsLock" || s == "Numlock" || s == "ScrollLock") continue;
                    list.Add(k);
                }
                _keyList = list.ToArray();
                return _keyList;
            }
        }

        void Update()
        {
            if (_waitIdx < 0 || _waitIdx >= Binds.Count) return;
            if (GsCtxMenu.IsCapturing) return;      // 其他改键控件正在收键
            // 刚点进来那一帧的右键不算
            if (Time.unscaledTime - _waitAt < 0.18f) return;

            if (Input.GetKeyDown(KeyCode.Escape)) { LastEscAt = Time.unscaledTime; _waitIdx = -1; Rebuild(); return; }
            if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))
            {
                var wb = Binds[_waitIdx];
                wb.Key = ""; wb.Code = KeyCode.None; _waitIdx = -1; Touch(); Rebuild(); return;
            }

            // 鼠标键优先——用户要能把右键绑上去
            if (Input.GetMouseButtonDown(1)) { SetKey(Binds[_waitIdx], "MouseRight", KeyCode.Mouse1); return; }
            if (Input.GetMouseButtonDown(0)) { SetKey(Binds[_waitIdx], "MouseLeft", KeyCode.Mouse0); return; }
            if (Input.GetMouseButtonDown(2)) { SetKey(Binds[_waitIdx], "MouseMiddle", KeyCode.Mouse2); return; }

            var ks = KeyList;
            for (int i = 0; i < ks.Length; i++)
            {
                if (Input.GetKeyDown(ks[i])) { SetKey(Binds[_waitIdx], Pretty(ks[i]), ks[i]); return; }
            }
        }

        void SetKey(KbBind b, string key, KeyCode code = KeyCode.None)
        {
            b.Key = key;
            b.Code = code != KeyCode.None ? code : ParseKeyPublic(key);
            _waitIdx = -1;
            Touch();
            Rebuild();
        }

        /// 编辑器捕键要复用同一份键表
        public static KeyCode[] KeyListPublic => KeyList;
        public static KeyCode ParseKeyPublic(string s) => GsHotkeys.ParseKey(s);

        public static string Pretty(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Space: return "Space";
                case KeyCode.Return: case KeyCode.KeypadEnter: return "Enter";
                case KeyCode.Backspace: return "Backspace";
                case KeyCode.Tab: return "Tab";
                case KeyCode.Delete: return "Del";
                case KeyCode.Insert: return "Ins";
                case KeyCode.Home: return "Home";
                case KeyCode.End: return "End";
                case KeyCode.PageUp: return "PgUp";
                case KeyCode.PageDown: return "PgDn";
                case KeyCode.UpArrow: return "Up";
                case KeyCode.DownArrow: return "Down";
                case KeyCode.LeftArrow: return "Left";
                case KeyCode.RightArrow: return "Right";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Quote: return "'";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.BackQuote: return "`";
            }
            string s = k.ToString();
            if (s.StartsWith("Alpha")) return s.Substring(5);
            if (s.StartsWith("Keypad")) return "Num" + s.Substring(6);
            return s;
        }
    }
}
