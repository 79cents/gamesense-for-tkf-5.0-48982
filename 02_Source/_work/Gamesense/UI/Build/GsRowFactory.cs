// GsRowFactory.cs — 一行。对应 .row / .wr / .slider-row
// 排布：label 占左侧剩余宽度，右侧控件从右往左依次 [chev][switch/combo/act/slider][gear][dot]
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsRowFactory
    {
        public const float GapWide = 12f;
        public const float GapNarrow = 7f;

        /// 建一行，返回行高
        public static float Build(RectTransform parent, RowDef r, float top, float w, bool compact, bool first,
                                  Action<RowDef> onChanged, Action<RowDef> onGear, Action<RowDef> onAxis,
                                  bool bindable = true)
        {
            float h = compact ? GsTheme.WrH : GsTheme.RowH;
            float fs = compact ? GsTheme.FsWr : GsTheme.FsRow;
            float gap = compact ? GapNarrow : GapWide;

            // 任何一行的值变化都记一笔「已脏」，交给 GsAutoSave 统一防抖落盘。
            // 包在工厂里而不是各页面：187 个开关 + 全部滑条/下拉/色点都从这里出，
            // 一处覆盖，以后加新控件类型也不用再补。
            {
                var inner = onChanged;
                onChanged = rr => { GsAutoSave.Mark(); if (inner != null) inner(rr); };
            }

            string labelText = GsI18n.T(r.Key, r.Text);

            // 提示条的高度由文字换行数决定，不能用固定行高
            if (r.Kind == RowKind.Note) h = GsUI.NoteH(labelText, w);

            var rt = GsUI.Place(parent, "row_" + (string.IsNullOrEmpty(r.Key) ? r.Kind.ToString() : r.Key), 0f, top, w, h);
            float cy = h * 0.5f;

            // 右键任意功能行 -> 快捷键窗口（对应 HTML 的 contextmenu -> openCtx -> Keybinds）
            // kbhit 铺在最底层补齐 label 空白区的射线；行内控件的右键由 GsPointer 沿父链
            // 找到行上的 GsRowRightClick，两条路都归到同一个回调
            if (r.Kind != RowKind.Note)
            {
                var kbHit = GsUI.Img(rt, "kbhit", new Color(0f, 0f, 0f, 0f));
                var kbrt = kbHit.rectTransform;
                kbrt.anchorMin = Vector2.zero; kbrt.anchorMax = Vector2.one;
                kbrt.offsetMin = Vector2.zero; kbrt.offsetMax = Vector2.zero;
                kbHit.raycastTarget = true;
                kbHit.transform.SetAsFirstSibling();
                var kbPtr = kbHit.gameObject.AddComponent<GsPointer>();   // 接住射线，左键什么都不做
                // 简介不挂这里：换成悬停 label 触发（见下方 label 那段）

                string kf = string.IsNullOrEmpty(r.Key) ? ("L:" + labelText) : r.Key;
                string kn = labelText;
                if (bindable)
                {
                    var rc = rt.gameObject.AddComponent<GsRowRightClick>();
                    rc.OnRight = e => GsCtxMenu.Show(e.position, new GsCtxTarget
                    {
                        Key = kf, Name = kn, Path = "",
                        Kind = r.Kind, Min = r.Min, Max = r.Max, Val = r.Val, Unit = r.Unit,
                        Opts = r.Opts, Multi = r.Multi, Checked = r.Checked,
                        On = r.On, Idx = r.Idx
                    });
                }
            }

            // 行分隔线（首行不画）
            if (!first)
            {
                var sep = GsUI.Img(rt, "sep", GsTheme.RowSep);
                var srt = sep.rectTransform;
                srt.anchorMin = new Vector2(0f, 1f);
                srt.anchorMax = new Vector2(1f, 1f);
                srt.pivot = new Vector2(0.5f, 1f);
                srt.offsetMin = new Vector2(0f, -1f);
                srt.offsetMax = new Vector2(0f, 0f);
            }

            // ---------- 锁卡提示条（CSS .card .lock-note：accent 底 + accent 边框 + accent 文字）----------
            if (r.Kind == RowKind.Note)
            {
                float boxH = h - GsTheme.LockNoteMb;
                var box = GsUI.Panel(rt, "noteBox", 0f, 0f, w, boxH,
                                     GsTheme.AccentA(GsTheme.LockNoteBgA), (int)GsTheme.LockNoteR,
                                     GsTheme.AccentA(GsTheme.LockNoteBdA), 1f);
                var holder = box.rectTransform.parent as RectTransform;

                var note = GsUI.TxtIn(holder, "note", labelText, GsTheme.FsLockNote, GsTheme.Accent,
                                      TextAlignmentOptions.TopLeft,
                                      GsTheme.LockNotePadH, GsTheme.LockNotePadV,
                                      GsTheme.LockNotePadH, GsTheme.LockNotePadV);
                note.enableWordWrapping = true;
                note.overflowMode = TextOverflowModes.Overflow;
                note.lineSpacing = GsTheme.FsLockNote * (GsTheme.LockNoteLh - 1.18f);
                return h;
            }

            // ---------- 计算右侧总宽 ----------
            float rightW = 0f;
            float actW = 0f;
            float sliderW = 0f, valW = compact ? GsTheme.WrSliderValW : 46f;

            switch (r.Kind)
            {
                case RowKind.Switch: rightW = GsTheme.SwitchW; break;
                case RowKind.Combo:
                    rightW = compact ? ComboWidth(r, fs, true) : Mathf.Max(GsTheme.ComboMinW, ComboWidth(r, fs, false));
                    break;
                case RowKind.Act:
                    if (r.Oval) rightW = GsTheme.SwitchW;
                    else { actW = ActWidth(labelTextForAct(r), rt); rightW = actW; }
                    break;
                case RowKind.Dot: rightW = GsTheme.DotSize; break;
                case RowKind.Audio: rightW = 112f + 6f + 24f; break;
                case RowKind.Slider:
                    sliderW = compact ? GsTheme.WrSliderW : 0f;   // 0 表示后面按剩余算
                    rightW = compact ? (sliderW + gap + valW) : valW;
                    break;
            }

            // 轴行（物资感知 / 声音指示）也有齿轮：点齿轮直接开轴配置。
            // 这两行的 › 已经按需求删掉了，所以只有齿轮这一个入口。
            bool showGear = !string.IsNullOrEmpty(r.Gear) || !string.IsNullOrEmpty(r.Axis);
            if (showGear) rightW += (rightW > 0f ? gap : 0f) + GsTheme.GearSize;
            if (r.Chev) rightW += (rightW > 0f ? gap : 0f) + 14f;
            if (r.Dot != null && r.Kind != RowKind.Dot) rightW += (rightW > 0f ? gap : 0f) + GsTheme.DotSize;

            // ---------- 标签 ----------
            float labelW = w - rightW - (rightW > 0f ? gap : 0f);
            bool hasSwitch = r.Kind == RowKind.Switch;

            if (r.Kind == RowKind.Slider && !compact)
            {
                // .slider-row：label 按文字自然宽，滑条 flex:1 吃满剩余（原先是硬切一半）
                float avail = w - valW - gap * 2f;
                labelW = Mathf.Min(avail - 60f, GsUI.TextW(labelText, fs) + 4f);
                sliderW = avail - labelW;
            }

            labelW = Mathf.Max(40f, labelW);
            var lab = GsUI.TxtIn(rt, "label", labelText, fs,
                                 hasSwitch ? (r.On ? GsTheme.Text : GsTheme.TextDisabled) : GsTheme.Text,
                                 TextAlignmentOptions.Left, 0f, 0f, 0f, 0f);
            var lrt = lab.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(0f, 1f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = Vector2.zero;
            lrt.sizeDelta = new Vector2(labelW, 0f);

            // 功能简介：网页是悬停 .label 才弹（不是整行），所以射线只开在标签这块。
            // 挂在整行上会在扫过开关/下拉时也弹，而且贴着控件挡视线
            if (!string.IsNullOrEmpty(r.Tip))
            {
                lab.raycastTarget = true;
                var lp = lab.gameObject.AddComponent<GsPointer>();
                lp.Enter = () => GsTip.ShowAfterHover(rt, GsI18n.T(r.Key, r.Text), GsI18n.Tip(r.Tip));
                lp.Exit = () => GsTip.Hide();
            }

            // ---------- 右侧：从右往左 ----------
            float right = w;

            if (r.Chev)
            {
                right -= 14f;
                var rr = r;
                GsMisc.Chev(rt, right, cy, () => onAxis?.Invoke(rr));
                right -= gap;
            }

            switch (r.Kind)
            {
                case RowKind.Switch:
                {
                    right -= GsTheme.SwitchW;
                    var sw = GsSwitch.Create(rt, right, cy - GsTheme.SwitchH * 0.5f, r.On, v =>
                    {
                        r.On = v;
                        r.Value = v;
                        lab.color = v ? GsTheme.Text : GsTheme.TextDisabled;
                        onChanged?.Invoke(r);
                    });
                    sw.name = "sw_" + r.Key;
                    if (bindable) GsHotkeys.Register(r.Key, new GsHotkeys.Entry { Kind = r.Kind, Sw = sw, Label = lab, Row = r });
                    right -= gap;
                    break;
                }
                case RowKind.Combo:
                {
                    float cw = compact ? ComboWidth(r, fs, true) : Mathf.Max(GsTheme.ComboMinW, ComboWidth(r, fs, false));
                    float chh = compact ? GsTheme.WrComboH : GsTheme.ComboH;
                    right -= cw;
                    var combo = GsCombo.Create(rt, right, cy - chh * 0.5f, cw, chh, r.Opts, r.Idx, r.Multi,
                        r.Checked, r.Empty, r.Preview,
                        i => { r.Idx = i; onChanged?.Invoke(r); },
                        () => onChanged?.Invoke(r), compact);
                    if (bindable) GsHotkeys.Register(r.Key, new GsHotkeys.Entry { Kind = r.Kind, Cb = combo, Row = r });
                    right -= gap;
                    break;
                }
                case RowKind.Slider:
                {
                    right -= valW;
                    right -= gap;
                    right -= sliderW;
                    float sx = right;
                    var sl = GsSlider.Create(rt, sx, cy - h * 0.5f, sliderW, valW, h, gap,
                                    r.Min, r.Max, r.Val, r.Unit,
                                    v => { r.Val = v; onChanged?.Invoke(r); });
                    if (bindable) GsHotkeys.Register(r.Key, new GsHotkeys.Entry { Kind = r.Kind, Sl = sl, Row = r });
                    right -= gap;
                    break;
                }
                case RowKind.Act:
                {
                    var rr = r;
                    if (r.Oval)
                    {
                        right -= GsTheme.SwitchW;
                        GsMisc.OvalBtn(rt, right + GsTheme.SwitchW, cy, () => onAct(rr));
                    }
                    else
                    {
                        string actLabel = GsI18n.T(r.ActKey, string.IsNullOrEmpty(r.ActText) ? r.Act : r.ActText);
                        float aw = actW > 0f ? actW : ActWidth(actLabel, rt);
                        right -= aw;
                        GsMisc.Act(rt, right + aw, cy, actLabel, () => onAct(rr));
                    }
                    if (bindable && r.Key != "snPulse" && r.Key != "flHold")
                        GsHotkeys.Register(r.Key, new GsHotkeys.Entry { Kind = r.Kind, OnTab = () => onAct(rr), Row = r });
                    right -= gap;
                    break;
                }
                case RowKind.Dot:
                {
                    right -= GsTheme.DotSize;
                    Color c = GsTheme.Accent;
                    string hex0 = !string.IsNullOrEmpty(r.Col) ? r.Col : "#4DA3FF";
                    GsTheme.TryHex(hex0, out c);
                    Image dotImg = null;
                    dotImg = GsMisc.Dot(rt, right, cy, c, () =>
                    {
                        GsColorPop.Show(r.Col, hex =>
                        {
                            r.Col = hex;
                            Color nc;
                            if (dotImg != null && GsTheme.TryHex(hex, out nc)) dotImg.color = nc;
                            GsAutoSave.Mark();
                            onChanged?.Invoke(r);
                        });
                    });
                    right -= gap;
                    break;
                }
                case RowKind.Audio:
                {
                    string cur = r.File ?? "";
                    right -= 24f;
                    var playBtn = GsUI.Panel(rt, "ap", right, cy - 12f, 24f, 24f,
                                             GsTheme.AccentA(0.10f), 5,
                                             new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.28f), 1f);
                    playBtn.raycastTarget = true;
                    var playTx = GsUI.TxtIn(playBtn.rectTransform, "t", "▶", 10.5f, GsTheme.AccentHi,
                                            TextAlignmentOptions.Center);
                    var pp = playBtn.gameObject.AddComponent<GsPointer>();
                    pp.Enter = () => { playTx.color = Color.white; };
                    pp.Exit = () => { playTx.color = GsTheme.AccentHi; };
                    pp.ClickE = _ =>
                    {
                        string f = r.File;
                        if (string.IsNullOrEmpty(f)) return;
                        GsSound.PlayFile(f, GsSound.VolumeOf(r.VolK, 60f));
                    };
                    right -= 6f;
                    float bw = 112f;
                    right -= bw;
                    var fileBtn = GsUI.Panel(rt, "af", right, cy - 12f, bw, 24f,
                                             GsTheme.Hex("#0C0F16"), 5,
                                             new Color(1f, 1f, 1f, 0.10f), 1f);
                    fileBtn.raycastTarget = true;
                    var fileTx = GsUI.TxtIn(fileBtn.rectTransform, "t", cur, 11f, GsTheme.TextSoft,
                                            TextAlignmentOptions.Left, 8f, 0f, 8f, 0f);
                    fileTx.enableWordWrapping = false;
                    fileTx.overflowMode = TextOverflowModes.Ellipsis;
                    var fp = fileBtn.gameObject.AddComponent<GsPointer>();
                    fp.Enter = () => { fileTx.color = GsTheme.Text; };
                    fp.Exit = () => { fileTx.color = GsTheme.TextSoft; };
                    var fileAnchor = fileBtn.rectTransform;
                    fp.ClickE = _ =>
                    {
                        var items = new List<GsOptItem>();
                        var files = GsSound.ListFiles();
                        string now = r.File;
                        if (!string.IsNullOrEmpty(now) && !files.Contains(now)) files.Insert(0, now);
                        for (int fi = 0; fi < files.Count; fi++)
                        {
                            string fn = files[fi];
                            items.Add(new GsOptItem
                            {
                                Text = fn,
                                Sel = string.Equals(fn, now, StringComparison.OrdinalIgnoreCase),
                                Click = () =>
                                {
                                    r.File = fn;
                                    fileTx.text = GsFonts.Sanitize(fn);
                                    GsSound.ClearCache();
                                    GsPopup.Hide();
                                    GsSound.PlayFile(fn, GsSound.VolumeOf(r.VolK, 60f));
                                    onChanged?.Invoke(r);
                                }
                            });
                        }
                        items.Add(new GsOptItem
                        {
                            Text = GsI18n.T("audioOpenFolder", "打开音效文件夹…"),
                            Sel = false,
                            Click = () => { GsPopup.Hide(); GsSound.OpenFolder(); }
                        });
                        GsPopup.Show(fileAnchor, items, Mathf.Max(180f, bw), 28f);
                    };
                    right -= gap;
                    break;
                }
            }

            if (r.Dot != null && r.Kind != RowKind.Dot)
            {
                right -= GsTheme.DotSize;
                Color c = GsTheme.Accent;
                GsTheme.TryHex(r.Dot.Bg, out c);
                GsMisc.Dot(rt, right, cy, c, null);
                right -= gap;
            }

            if (showGear)
            {
                right -= GsTheme.GearSize;
                var rr = r;
                RectTransform gAnchor = null;
                gAnchor = GsMisc.Gear(rt, right, cy, () =>
                {
                    // 弹层贴着齿轮按钮弹出（NL 同款），不是跟着鼠标乱飘
                    GsGearPop.NextAnchor = gAnchor;
                    // 轴行：齿轮和右侧 › 打开同一个轴配置窗
                    if (!string.IsNullOrEmpty(rr.Axis)) onAxis?.Invoke(rr);
                    else onGear?.Invoke(rr);
                });
            }


            // 顶栏搜索过滤的锚点（每行都要挂，不只是带提示的那些）
            var rf = rt.gameObject.AddComponent<GsRowFilter>();
            rf.Text = GsRowFilter.TextFor(r, null);

            return h;
        }

        static Action<RowDef> _onAct;
        public static void BindActHandler(Action<RowDef> h) => _onAct = h;
        static void onAct(RowDef r) => _onAct?.Invoke(r);

        static string labelTextForAct(RowDef r)
        {
            return GsI18n.T(r.ActKey, string.IsNullOrEmpty(r.ActText) ? r.Act : r.ActText);
        }

        static float ActWidth(string label, RectTransform ctx)
        {
            if (string.IsNullOrEmpty(label)) label = "Open";
            var probe = GsUI.Txt(ctx, "probe", label, GsTheme.FsAct, GsTheme.AccentHi);
            float tw = probe.GetPreferredValues(label, 0f, 0f).x;
            probe.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(probe.gameObject);
            return Mathf.Ceil(tw + 30f);
        }

        static float ComboWidth(RowDef r, float fs, bool compact)
        {
            if (compact) return 96f;
            // 单选：按最长选项估宽；多选：固定 138
            if (r.Multi) return GsTheme.ComboMinW;
            if (r.Opts == null || r.Opts.Count == 0) return GsTheme.ComboMinW;
            int maxLen = 4;
            for (int i = 0; i < r.Opts.Count; i++)
                maxLen = Mathf.Max(maxLen, r.Opts[i].Length);
            float est = maxLen * (fs * 0.56f) + 26f;
            return Mathf.Clamp(Mathf.Max(GsTheme.ComboMinW, est), GsTheme.ComboMinW, 210f);
        }
    }
}
