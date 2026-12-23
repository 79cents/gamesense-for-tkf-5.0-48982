// GsChrome.cs — 外壳：左侧导航 + 顶栏
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsSidebar : MonoBehaviour
    {
        public Action<string> OnPage;
        readonly List<TabEntry> _tabs = new List<TabEntry>();
        TextMeshProUGUI _userTx;

        class TabEntry
        {
            public string Page;
            public Image Bg;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Icon;
            public bool Active;
        }

        public static GsSidebar Build(RectTransform parent, UiSchema s, Action<string> onPage)
        {
            float w = GsTheme.SideW, h = GsTheme.WinH;
            var rt = GsUI.Place(parent, "sidebar", 0f, 0f, w, h);
            var sb = rt.gameObject.AddComponent<GsSidebar>();
            sb.OnPage = onPage;

            var divider = GsUI.Img(rt, "divider", GsTheme.Divider);
            var drt = divider.rectTransform;
            drt.anchorMin = new Vector2(1f, 0f);
            drt.anchorMax = new Vector2(1f, 1f);
            drt.pivot = new Vector2(1f, 0.5f);
            drt.offsetMin = new Vector2(-1f, 0f);
            drt.offsetMax = new Vector2(0f, 0f);

            float padV = GsTheme.SidePadV, padH = GsTheme.SidePadH;
            float innerW = w - padH * 2f;

            // ---------- 品牌 ----------
            var brand = GsUI.Place(rt, "brand", padH, padV, innerW, 40f);
            var nRow = GsUI.Place(brand, "nameRow", 0f, 0f, innerW, 26f);
            var name = GsUI.TxtIn(nRow, "t", "Gamesense", GsTheme.FsBrandName, Color.white,
                                  TextAlignmentOptions.Left);
            name.characterSpacing = 1.5f;

            var sRow = GsUI.Place(brand, "subRow", 0f, 26f, innerW, 14f);
            var sub = GsUI.TxtIn(sRow, "t", "best mod", GsTheme.FsBrandSub,
                                 new Color(1f, 1f, 1f, 0.45f), TextAlignmentOptions.Left);
            sub.characterSpacing = 2f;

            // ---------- 导航 ----------
            // 底部要给用户条留位：HTML 里 .userbar 是 margin-top:auto 贴底的一条 50px 高的控件
            float navTop = padV + 40f + 4f;
            float navH = h - navTop - padV - GsTheme.UserbarH - 2f;
            var nav = GsUI.Place(rt, "nav-scroll", padH, navTop, innerW, navH);

            var navContent = GsUI.Place(nav, "content", 0f, 0f, innerW, navH);
            var mask = nav.gameObject.AddComponent<RectMask2D>();

            float y = 0f;
            int curGroup = int.MinValue;
            for (int i = 0; i < s.Tabs.Count; i++)
            {
                var t = s.Tabs[i];
                if (t.G != curGroup)
                {
                    curGroup = t.G;
                    string gt = "";
                    if (t.G >= 0 && t.G < s.Groups.Count)
                        gt = GsI18n.T(s.Groups[t.G].Key, s.Groups[t.G].Text);
                    if (!string.IsNullOrEmpty(gt))
                    {
                        var gRow = GsUI.Place(navContent, "gt" + t.G, 0f, y + 8f, innerW, 16f);
                        var gl = GsUI.TxtIn(gRow, "t", gt, GsTheme.FsGroupTitle, GsTheme.TextHalf,
                                            TextAlignmentOptions.Left, 8f, 0f, 0f, 0f);
                        gl.characterSpacing = 0.6f;
                        y += 28f;
                    }
                }
                sb.AddTab(navContent, t, y, innerW);
                y += GsTheme.TabH + 1f;
            }
            navContent.sizeDelta = new Vector2(innerW, y);

            // ---------- 底部用户条 ----------
            sb.BuildUserbar(rt, padH, h - padV - GsTheme.UserbarH, innerW);

            // 默认选中
            string startPage = null;
            for (int i = 0; i < s.Tabs.Count; i++)
                if (s.Tabs[i].Active) { startPage = s.Tabs[i].Page; break; }
            if (string.IsNullOrEmpty(startPage) && s.Tabs.Count > 0) startPage = s.Tabs[0].Page;
            sb.SetActive(startPage);
            return sb;
        }

        /// <summary>
        /// 侧栏底部用户条，对应 CSS：
        ///   .userbar{margin-top:auto;display:flex;align-items:center;gap:10px;
        ///            padding:10px 8px;border-top:1px solid var(--border)}
        ///   .avatar{30×30;border-radius:50%;background:#262B38}
        /// 头像里的 ◉ 不走字体：TMP 的中文字体不保证带 U+25C9 这个字形，
        /// 缺字形就会渲染成一个方块。这里用「圆底 + 圆环 + 中心点」三张贴图叠出同样的形状。
        /// </summary>
        void BuildUserbar(RectTransform parent, float x, float top, float w)
        {
            float hh = GsTheme.UserbarH;
            var ub = GsUI.Place(parent, "userbar", x, top, w, hh);

            // 整条可点：点击弹出「自定义名字」，用于 cfg 创建者和 JS @author 署名
            var hit = GsUI.Img(ub, "hit", new Color(0f, 0f, 0f, 0.001f));
            hit.raycastTarget = true;
            hit.transform.SetAsFirstSibling();
            var hp = hit.gameObject.AddComponent<GsPointer>();
            hp.Enter = () =>
            {
                if (hit != null) hit.color = new Color(1f, 1f, 1f, 0.02f);
                if (_userTx != null) _userTx.color = Color.white;
            };
            hp.Exit = () =>
            {
                if (hit != null) hit.color = new Color(0f, 0f, 0f, 0.001f);
                if (_userTx != null) _userTx.color = GsTheme.Text;
            };
            hp.ClickE = _ => OpenUserPrompt(ub);

            // 顶部 1px 分隔线
            var line = GsUI.Img(ub, "line", GsTheme.Border);
            var lrt = line.rectTransform;
            lrt.anchorMin = new Vector2(0f, 1f);
            lrt.anchorMax = new Vector2(1f, 1f);
            lrt.pivot = new Vector2(0.5f, 1f);
            lrt.offsetMin = new Vector2(0f, -1f);
            lrt.offsetMax = Vector2.zero;

            float avD = GsTheme.AvatarD;
            float px = GsTheme.UserbarPadH;                 // .userbar padding-left:8
            float avY = (hh - avD) * 0.5f;                  // 垂直居中

            var av = GsUI.Img(ub, "avatar", px, avY, avD, avD, GsTheme.AvatarBg);
            av.sprite = GsSprites.Circle((int)avD);
            av.type = Image.Type.Simple;

            float ringD = 12f, dotD = 3f;
            var ring = GsUI.Img(ub, "avRing",
                                px + (avD - ringD) * 0.5f, avY + (avD - ringD) * 0.5f,
                                ringD, ringD, GsTheme.TextDisabled);
            ring.sprite = GsSprites.Ring((int)ringD, 1);
            ring.type = Image.Type.Simple;

            var dot = GsUI.Img(ub, "avDot",
                               px + (avD - dotD) * 0.5f, avY + (avD - dotD) * 0.5f,
                               dotD, dotD, GsTheme.TextDisabled);
            dot.sprite = GsSprites.Circle((int)dotD);
            dot.type = Image.Type.Simple;

            // .userbar .u{flex:1} + .n{font-size:13px;color:var(--text)}
            float tx = px + avD + GsTheme.UserbarGap;       // padding + 头像 + gap 10
            _userTx = GsUI.TxtIn(ub, "n", GsUser.Name, 13f, GsTheme.Text, TextAlignmentOptions.Left,
                       tx, 0f, 25f, 0f);
            _userTx.raycastTarget = false;
            _userTx.overflowMode = TextOverflowModes.Ellipsis;

            // 行尾箭头 ›
            GsUI.TxtIn(ub, "chev", "›", 12f, GsTheme.TextDisabled, TextAlignmentOptions.Right,
                       0f, 0f, GsTheme.UserbarPadH, 0f);
        }

        void OpenUserPrompt(RectTransform ub)
        {
            bool zh = GsI18n.IsZh;
            GsPrompt.ShowOnMain(
                zh ? "自定义名字" : "Custom name",
                GsUser.Name,
                zh ? "确认" : "Confirm",
                zh ? "取消" : "Cancel",
                zh ? "输入名字（用于配置和脚本署名，留空恢复默认）" : "Your name for cfg/script credits (empty = default)",
                nm =>
                {
                    GsUser.SetName(nm);
                    if (_userTx != null) _userTx.text = GsUser.Name;
                    GsNotify.Notify(zh ? "用户名" : "User name",
                        zh ? "已设置为：" + GsUser.Name : "Set to: " + GsUser.Name, 2f);
                    // 重建界面：侧栏名字以及打开着的配置 / JS 页的署名一起刷新
                    if (GsWindow.Instance != null) GsWindow.Instance.RebuildAll();
                });
        }

        /// emoji 在 TMP 里没有字形，换成几何符号
        /// 坑：不能用 foreach(char) + c >= 0x1F000 判断 —— 超 BMP 的 emoji 在 C# 里是代理对，
        /// 拆开后两个 char 分别是 0xD83D / 0xDCC1 这种，都远小于 0x1F000，会原样漏过去。
        /// 表现是 TMP 日志刷 "Unicode value \U0001F4C1 was not found"。
        static string IconSafe(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsHighSurrogate(c))
                {
                    sb.Append('▤');
                    if (i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) i++;   // 连带吃掉低位代理
                    continue;
                }
                if (char.IsLowSurrogate(c)) { sb.Append('▤'); continue; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        void AddTab(RectTransform parent, TabDef t, float top, float w)
        {
            var rt = GsUI.Place(parent, "tab_" + t.Page, 0f, top, w, GsTheme.TabH);

            var bg = GsUI.Img(rt, "bg", new Color(0, 0, 0, 0));
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bg.sprite = GsSprites.RoundRect((int)GsTheme.TabRadius);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            var ic = GsUI.TxtIn(rt, "ico", IconSafe(t.Icon), 13f, GsTheme.TextDisabled, TextAlignmentOptions.Left,
                                10f, 0f, 0f, 0f);
            var icrt = ic.rectTransform;
            icrt.anchorMin = new Vector2(0f, 0f);
            icrt.anchorMax = new Vector2(0f, 1f);
            icrt.offsetMin = new Vector2(10f, 0f);
            icrt.offsetMax = new Vector2(26f, 0f);

            var lb = GsUI.TxtIn(rt, "label", GsI18n.U(t.Text), GsTheme.FsTab, GsTheme.TextDisabled,
                                TextAlignmentOptions.Left, 36f, 0f, 8f, 0f);

            var entry = new TabEntry { Page = t.Page, Bg = bg, Label = lb, Icon = ic };
            _tabs.Add(entry);

            var ptr = bg.gameObject.AddComponent<GsPointer>();
            ptr.Enter = () =>
            {
                if (entry.Active) return;
                bg.color = new Color(1f, 1f, 1f, 0.02f);
                lb.color = GsTheme.TextSoft;
            };
            ptr.Exit = () =>
            {
                if (entry.Active) return;
                bg.color = new Color(0f, 0f, 0f, 0f);
                lb.color = GsTheme.TextDisabled;
            };
            ptr.ClickE = _ =>
            {
                if (entry.Active) return;
                SetActive(t.Page);
                OnPage?.Invoke(t.Page);
            };
        }

        public void SetActive(string page)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                var e = _tabs[i];
                bool on = e.Page == page;
                e.Active = on;
                var fromC = e.Bg.color;
                var toC = on ? GsTheme.TabActive : new Color(0f, 0f, 0f, 0f);
                var lf = e.Label.color;
                var lt = on ? Color.white : GsTheme.TextDisabled;
                var icoFrom = e.Icon.color;
                var icoTo = on ? GsTheme.AccentA(0.85f) : GsTheme.TextDisabled;

                GsTween.Run("tab_" + e.Page, 0f, 1f, GsTheme.TTabBg, t =>
                {
                    if (e.Bg != null) e.Bg.color = Color.Lerp(fromC, toC, t);
                    if (e.Label != null) e.Label.color = Color.Lerp(lf, lt, t);
                    if (e.Icon != null) e.Icon.color = Color.Lerp(icoFrom, icoTo, t);
                });
            }
        }
    }

    public static class GsTopbar
    {
        public static RectTransform Build(RectTransform parent, Action onSave, Action onSettings, Action onExportLog)
        {
            float w = GsTheme.WinW - GsTheme.SideW - GsTheme.MainPadH * 2f;
            var rt = GsUI.Place(parent, "topbar", 0f, 0f, w, GsTheme.TopbarH);

            var line = GsUI.Img(rt, "line", GsTheme.Divider);
            var lrt = line.rectTransform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(1f, 0f);
            lrt.pivot = new Vector2(0.5f, 0f);
            lrt.offsetMin = new Vector2(0f, 0f);
            lrt.offsetMax = new Vector2(0f, 1f);

            var saveRt = NlBtn(rt, 0f, "▣", GsI18n.U("Save"), onSave, 100f, false);

            // 导出日志：从「杂项 → 性能 → 导出对局诊断」挪到顶栏保存按钮右侧，
            // 和保存按钮同一套 NlBtn 样式；存档 / 诊断这类全局操作在哪儿都能点。
            if (onExportLog != null)
            {
                float saveW = saveRt != null ? saveRt.sizeDelta.x : 100f;
                NlBtn(rt, saveW + 8f, "", GsI18n.U("Export Log"), onExportLog, 0f, false);
            }

            // 右侧从右往左排：齿轮 / 配置文件夹 / 搜索框（三者不能重叠）
            float gearW = 26f;
            float icoW = 26f;
            float gapSG = 7f;
            float sw = 116f;                        // 原 152，让出 36px 给配置文件夹图标
            float gx = w - gearW;
            float ix = gx - gapSG - icoW;
            float sx = ix - gapSG - sw;
            float sy = (GsTheme.TopbarH - 28f) * 0.5f;

            // 配置文件夹：直接拉资源管理器到 %APPDATA%\Gamesense\cfg
            var fb = GsUI.Place(rt, "configdir", ix, sy, icoW, 28f);
            var fbHit = fb.gameObject.AddComponent<Image>();
            fbHit.color = new Color(0f, 0f, 0f, 0.001f);
            fbHit.raycastTarget = true;

            // 悬停底色：对应 CSS 的 background:var(--field) + transition .15s
            var fbBg = GsUI.Panel(fb, "hoverbg", 0f, 0f, icoW, 28f,
                                  new Color(GsTheme.Field.r, GsTheme.Field.g, GsTheme.Field.b, 0f), 6);
            fbBg.raycastTarget = false;

            // 图标是「tab + 主体」两块圆角矩形拼的。
            // 📁（U+1F4C1）在微软雅黑和 seguisym 里都没有字形，用字符会渲染成豆腐块，只能画。
            var ink = GsTheme.TextDisabled;
            var tabRt = GsUI.Place(fb, "icotab", 7f, 7f, 7f, 4f);
            var tabIm = tabRt.gameObject.AddComponent<Image>();
            tabIm.sprite = GsSprites.RoundRect(1); tabIm.type = Image.Type.Sliced;
            tabIm.color = ink; tabIm.raycastTarget = false;

            var bodyRt = GsUI.Place(fb, "icobody", 5.5f, 10.5f, 15f, 11f);
            var bodyIm = bodyRt.gameObject.AddComponent<Image>();
            bodyIm.sprite = GsSprites.RoundRect(2); bodyIm.type = Image.Type.Sliced;
            bodyIm.color = ink; bodyIm.raycastTarget = false;

            // 三级一起补间：两层图标色 + 底色 alpha，走同一条 OutQuint
            var fh = fb.gameObject.AddComponent<GsIconHover>();
            fh.OnK = k =>
            {
                var c = Color.Lerp(ink, Color.white, k);
                tabIm.color = c;
                bodyIm.color = c;
                fbBg.color = new Color(GsTheme.Field.r, GsTheme.Field.g, GsTheme.Field.b, k);
            };

            var fp = fb.gameObject.AddComponent<GsPointer>();
            fp.Enter = fh.Hot;
            fp.Exit = fh.Rest;
            fp.ClickE = _ =>
            {
                bool ok = GsConfigIO.OpenFolder();
                GsNotify.Toast(ok ? (GsI18n.IsZh ? "已打开配置文件夹" : "Config folder opened")
                                  : (GsI18n.IsZh ? "打开失败，详见日志" : "Open failed, see log"), 1.8f);
            };

            var box = GsUI.Panel(rt, "search", sx, sy, sw, 28f, GsTheme.Field, 4, GsTheme.Border, 1f);
            box.raycastTarget = false;

            // 真输入框：输入即筛行（.row.filtered）
            // 结构必须跟 TMP 官方 Preset 一致：
            //   input(A 热区 + TMP_InputField)
            //     └ textArea(RectMask2D = textViewport)
            //         ├ text(TMP)
            //         └ ph(TMP)
            // textViewport 和 textComponent 绝不能是同一个 RectTransform，
            // 否则 TMP_InputField 在 OnEnable 里会自引用直接空引用，后面整块都不建。
            // 热区铺满整个搜索框（含最右侧放大镜区域），点框内任意位置都能聚焦；
            // 文本视口自己留出左边距 9px 和右侧放大镜的 30px。
            var inRt = GsUI.Fill(box.rectTransform, "input", 0f, 0f, 0f, 0f);
            var inBg = inRt.gameObject.AddComponent<Image>();
            inBg.color = new Color(0f, 0f, 0f, 0.001f);
            inBg.raycastTarget = true;

            var areaRt = GsUI.Fill(inRt, "textArea", 9f, 0f, 30f, 0f);
            areaRt.gameObject.AddComponent<RectMask2D>();

            var txRt = GsUI.Fill(areaRt, "text", 0f, 0f, 0f, 0f);
            var tx = txRt.gameObject.AddComponent<TextMeshProUGUI>();
            tx.font = GsFonts.Main;
            tx.fontSize = 12.5f;
            tx.color = GsTheme.Text;
            tx.alignment = TextAlignmentOptions.Left;
            tx.raycastTarget = true;
            tx.overflowMode = TextOverflowModes.Ellipsis;
            tx.text = "";

            var phRt = GsUI.Fill(areaRt, "ph", 0f, 0f, 0f, 0f);
            var ph = phRt.gameObject.AddComponent<TextMeshProUGUI>();
            ph.font = GsFonts.Main;
            ph.fontSize = 12.5f;
            ph.color = GsTheme.TextDisabled;
            ph.alignment = TextAlignmentOptions.Left;
            ph.raycastTarget = false;
            ph.text = GsI18n.U("Search options…");

            // 关键：AddComponent 前先关掉，配好字段再打开，避免 OnEnable 撞空
            inRt.gameObject.SetActive(false);
            var inf = inRt.gameObject.AddComponent<TMP_InputField>();
            inf.textViewport = areaRt;
            inf.textComponent = tx;
            inf.placeholder = ph;
            inf.fontAsset = GsFonts.Main;
            inf.lineType = TMP_InputField.LineType.SingleLine;
            inf.caretWidth = 1;
            inf.customCaretColor = true;
            inf.caretColor = GsTheme.Accent;
            inf.selectionColor = new Color(GsTheme.Accent.r, GsTheme.Accent.g, GsTheme.Accent.b, 0.28f);
            inf.onValueChanged.AddListener(s => GsWindow.ApplyFilter(s));
            inRt.gameObject.SetActive(true);

            var mag = GsUI.TxtIn(box.rectTransform, "mag", "⌕", 13f, GsTheme.TextDisabled,
                                 TextAlignmentOptions.Right, 0f, 0f, 9f, 0f);
            // 悬停：底色提亮 + placeholder 变亮，跟别的输入框一样走 .15s 补间
            var sh = inRt.gameObject.AddComponent<GsIconHover>();
            sh.OnK = k =>
            {
                box.color = Color.Lerp(GsTheme.Field, GsTheme.FieldHover, k);
                ph.color = Color.Lerp(GsTheme.TextDisabled, GsTheme.TextSoft, k);
            };
            var hit = inRt.gameObject.AddComponent<GsPointer>();
            hit.Enter = sh.Hot;
            hit.Exit = sh.Rest;
            // 主动聚焦：不能只依赖 TMP 自己的点击处理，鼠标按在热区任何位置都选中并激活输入框
            hit.DownE = _ =>
            {
                if (!inf.isFocused) inf.Select();
                inf.ActivateInputField();
            };

            // 齿轮
            var g = GsUI.Place(rt, "settings", gx, sy, gearW, 28f);
            var gHit = g.gameObject.AddComponent<Image>();
            gHit.color = new Color(0f, 0f, 0f, 0.001f);
            gHit.raycastTarget = true;

            var gBg = GsUI.Panel(g, "hoverbg", 0f, 0f, gearW, 28f,
                                 new Color(GsTheme.Field.r, GsTheme.Field.g, GsTheme.Field.b, 0f), 6);
            gBg.raycastTarget = false;

            var gIcon = GsUI.Place(g, "t", 6f, 6f, 16f, 16f);
            var gt = gIcon.gameObject.AddComponent<Image>();
            gt.sprite = GsSprites.GearIcon(48);
            gt.color = GsTheme.TextDisabled;
            gt.raycastTarget = false;

            var gh = g.gameObject.AddComponent<GsIconHover>();
            gh.OnK = k =>
            {
                gt.color = Color.Lerp(GsTheme.TextDisabled, Color.white, k);
                gBg.color = new Color(GsTheme.Field.r, GsTheme.Field.g, GsTheme.Field.b, k);
            };

            var gp = g.gameObject.AddComponent<GsPointer>();
            gp.Enter = gh.Hot;
            gp.Exit = gh.Rest;
            gp.ClickE = _ => onSettings?.Invoke();

            return rt;
        }

        public static RectTransform NlBtn(RectTransform parent, float x, string icon, string label, Action onClick,
                                 float minW, bool primary)
        {
            var probe = GsUI.Txt(parent, "probe", label, 12.5f, Color.white);
            float tw = probe.GetPreferredValues(label, 0f, 0f).x;
            UnityEngine.Object.Destroy(probe.gameObject);

            float w = Mathf.Max(minW, Mathf.Ceil(tw + 20f + (string.IsNullOrEmpty(icon) ? 0f : 18f)));
            float y = (GsTheme.TopbarH - 30f) * 0.5f;
            var rt = GsUI.Place(parent, "btn_" + label, x, y, w, 30f);

            var bd = GsUI.Img(rt, "bd", primary ? GsTheme.AccentA(0.5f) : GsTheme.Border);
            var brt = bd.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
            bd.sprite = GsSprites.RoundRect(4); bd.type = Image.Type.Sliced;

            var bg = GsUI.Img(rt, "bg", primary ? GsTheme.AccentA(0.18f) : GsTheme.Field);
            var grt = bg.rectTransform;
            grt.anchorMin = Vector2.zero; grt.anchorMax = Vector2.one;
            grt.offsetMin = new Vector2(1f, 1f); grt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect(3); bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            float tx = 12f;
            if (!string.IsNullOrEmpty(icon))
            {
                var ic = GsUI.TxtIn(rt, "ico", icon, 11f, GsTheme.TextDisabled, TextAlignmentOptions.Left,
                                    12f, 0f, 0f, 0f);
                ic.rectTransform.anchorMin = new Vector2(0f, 0f);
                ic.rectTransform.anchorMax = new Vector2(0f, 1f);
                ic.rectTransform.offsetMin = new Vector2(12f, 0f);
                ic.rectTransform.offsetMax = new Vector2(26f, 0f);
                tx = 28f;
            }

            var txt = GsUI.TxtIn(rt, "t", label, 12.5f,
                                 primary ? GsTheme.AccentHi : GsTheme.TextDisabled,
                                 TextAlignmentOptions.Left, tx, 0f, 6f, 0f);

            var ptr = bg.gameObject.AddComponent<GsPointer>();
            ptr.Enter = () =>
            {
                bg.color = primary ? GsTheme.AccentA(0.3f) : GsTheme.FieldHover;
                txt.color = Color.white;
            };
            ptr.Exit = () =>
            {
                bg.color = primary ? GsTheme.AccentA(0.18f) : GsTheme.Field;
                txt.color = primary ? GsTheme.AccentHi : GsTheme.TextDisabled;
            };
            ptr.ClickE = _ => onClick?.Invoke();
            return rt;
        }
    }
}
