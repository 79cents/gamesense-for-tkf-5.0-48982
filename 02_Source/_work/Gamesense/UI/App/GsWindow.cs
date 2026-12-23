// GsWindow.cs — 窗口总装：阴影 + 圆角底 + 侧栏 + 顶栏 + 页面宿主 + 拖动 + 入场动画
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public class GsWindow : MonoBehaviour
    {
        public static GsWindow Instance { get; private set; }

        public Canvas Canvas { get; private set; }
        public UiSchema Schema { get; private set; }
        /// 主窗口体（830×580 那块）。外面的浮层要靠它的真实位置算落点，
        /// 不能拿 GsTheme.WinW 硬算 —— 菜单缩放不是 100% 时两者对不上。
        public RectTransform Win => _win;

        RectTransform _root;      // Canvas 根
        RectTransform _win;       // 830×580
        RectTransform _pageHost;
        GameObject _cfgPage;
        GameObject _scriptPage;
        GsSidebar _sidebar;
        readonly Dictionary<string, GsPageView> _pages = new Dictionary<string, GsPageView>();
        string _current;
        bool _dragging;
        Vector2 _dragOffset;

        float PageW => GsTheme.WinW - GsTheme.SideW - GsTheme.MainPadH * 2f;
        float PageH => GsTheme.WinH - GsTheme.TopbarH - 10f - GsTheme.MainPadH;

        /// 当前打开的页 id（供准星预览等功能判断是否停在某一页上）
        public string CurrentPageId => _current;

        /// 当前页的子页签下标（没有子页签 / 没建好都当 0）
        public int CurrentSubActive
        {
            get
            {
                if (string.IsNullOrEmpty(_current)) return 0;
                GsPageView v;
                if (_pages != null && _pages.TryGetValue(_current, out v) && v != null) return v.Active;
                return 0;
            }
        }

        public static GsWindow Create(UiSchema s, Transform parent = null)
        {
            if (Instance != null)
            {
                // Destroy 要等到帧末，先关掉，否则新旧两个窗口会同帧叠在一起
                Instance.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Instance.gameObject);
            }
            // 这里故意不建 EventSystem：建了就会常驻激活，GsPointerModule 每帧对整屏派发指针事件，
            // 把游戏自己的仓库/背包/右键菜单全抢掉。等真正开菜单时再由 ClaimEventSystem 现场建。
            GsRowFactory.BindActHandler(GsActions.Run);

            var go = new GameObject("GamesenseUI");
            if (parent != null) go.transform.SetParent(parent, false);
            // 必须常驻：不挂 DontDestroyOnLoad 的话，游戏切场景（主菜单 → 藏身处 → 战局）
            // 会把窗口连 Canvas 一起销毁，而 GsDriver 是常驻的，于是每切一次重建一次。
            // 首次进游戏的日志里「UI 就绪」打了三次就是这个原因。
            UnityEngine.Object.DontDestroyOnLoad(go);
            var w = go.AddComponent<GsWindow>();
            w.Schema = s;
            // 先挂 Instance 再 Build：构建期间 GsVars.B / ApplyRageLock 等要能读到本轮 schema，
            // 否则启动时有存档的暴力开关会被读成 false，自瞄页锁定状态要手动切换一次才生效。
            Instance = w;
            GsVars.Invalidate();
            w.Build();
            return w;
        }

        void Build()
        {
            Canvas = GsUI.MakeCanvas("GsCanvas", 8000, transform);
            Canvas.transform.SetParent(transform, false);
            _root = (RectTransform)Canvas.transform;

            // ---------- 阴影 ----------
            var shadow = GsUI.Img(_root, "shadow", Color.white);
            var sp = GsSprites.SoftShadow((int)GsTheme.WinRadius, 30, 0.62f);
            shadow.sprite = sp;
            shadow.type = Image.Type.Sliced;
            shadow.raycastTarget = false;
            var shRt = shadow.rectTransform;
            shRt.anchorMin = shRt.anchorMax = new Vector2(0.5f, 0.5f);
            shRt.pivot = new Vector2(0.5f, 0.5f);
            shRt.sizeDelta = new Vector2(GsTheme.WinW + 80f, GsTheme.WinH + 100f);
            shRt.anchoredPosition = new Vector2(0f, -18f);

            // ---------- 窗口体 ----------
            _win = GsUI.Rect(_root, "window");
            _win.anchorMin = _win.anchorMax = new Vector2(0.5f, 0.5f);
            _win.pivot = new Vector2(0.5f, 0.5f);
            _win.sizeDelta = new Vector2(GsTheme.WinW, GsTheme.WinH);
            _win.anchoredPosition = Vector2.zero;

            // 1px 外描边
            var edge = GsUI.Img(_win, "edge", new Color(1f, 1f, 1f, 0.04f));
            var ert = edge.rectTransform;
            ert.anchorMin = Vector2.zero; ert.anchorMax = Vector2.one;
            ert.offsetMin = Vector2.zero; ert.offsetMax = Vector2.zero;
            edge.sprite = GsSprites.RoundRect((int)GsTheme.WinRadius);
            edge.type = Image.Type.Sliced;

            var bg = GsUI.Img(_win, "bg", GsTheme.Bg);
            var brt = bg.rectTransform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(1f, 1f); brt.offsetMax = new Vector2(-1f, -1f);
            bg.sprite = GsSprites.RoundRect((int)GsTheme.WinRadius - 1);
            bg.type = Image.Type.Sliced;
            bg.raycastTarget = true;

            // 拖动
            var drag = bg.gameObject.AddComponent<GsPointer>();
            drag.DownE = e =>
            {
                _dragging = true;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _root, e.position, null, out var local);
                _dragOffset = _win.anchoredPosition - local;
            };
            drag.DragE = e =>
            {
                if (!_dragging) return;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _root, e.position, null, out var local);
                _win.anchoredPosition = ClampToCanvas(local + _dragOffset);
                if (shadow != null)
                    shRt.anchoredPosition = new Vector2(_win.anchoredPosition.x, _win.anchoredPosition.y - 18f);
                GsEspPreview.Place();          // 透视页的 ESP 预览侧窗跟着主窗口一起走
            };
            drag.UpE = e => _dragging = false;

            // ---------- 侧栏 ----------
            _sidebar = GsSidebar.Build(_win, Schema, SwitchPage);

            // ---------- 主区 ----------
            float mainX = GsTheme.SideW;
            float mainW = GsTheme.WinW - mainX;
            var main = GsUI.Place(_win, "main", mainX, 0f, mainW, GsTheme.WinH);

            var topHolder = GsUI.Place(main, "top", GsTheme.MainPadH, 0f,
                                       mainW - GsTheme.MainPadH * 2f, GsTheme.TopbarH);
            GsTopbar.Build(topHolder, OnSave, OnSettings, OnExportLog);

            _pageHost = GsUI.Place(main, "pages", GsTheme.MainPadH,
                                   GsTheme.TopbarH + 10f, PageW, PageH);

            // 首页
            string first = null;
            for (int i = 0; i < Schema.Tabs.Count; i++)
                if (Schema.Tabs[i].Active) { first = Schema.Tabs[i].Page; break; }
            if (string.IsNullOrEmpty(first) && Schema.Tabs.Count > 0) first = Schema.Tabs[0].Page;
            if (!string.IsNullOrEmpty(first)) SwitchPage(first);

            // 透视页右侧的「交互式 ESP 预览」侧窗：建好后接上主窗口，位置靠它算
            GsEspPreview.Attach(_win);
            GsEspPreview.SetPage(_current);

            // ---------- 入场 ----------
            var cg = _win.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 0f;
            var start = new Vector2(0f, -6f);
            _win.anchoredPosition = start;
            GsTween.Run("winin", 0f, 1f, GsTheme.TWinIn, t =>
            {
                if (cg == null) return;
                cg.alpha = t;
                if (_win != null) _win.anchoredPosition = Vector2.Lerp(start, Vector2.zero, t);
            }, () =>
            {
                if (cg != null) cg.alpha = 1f;
                if (_win != null) _win.anchoredPosition = Vector2.zero;
            });
        }

        /// 把窗口中心夹在画布内。菜单缩放到 200% 时窗体会比屏幕还大，
        /// 没有这道夹取就能把窗口整个拖出屏幕、再也拖不回来。
        Vector2 ClampToCanvas(Vector2 pos)
        {
            float s = GsUI.ScaleOf(_root);
            if (s <= 0.0001f) s = 1f;
            float cw = Screen.width / s, ch = Screen.height / s;    // 画布本地尺寸
            float hw = Mathf.Max(0f, (cw - GsTheme.WinW) * 0.5f);   // 允许偏移的上限
            float hh = Mathf.Max(0f, (ch - GsTheme.WinH) * 0.5f);
            return new Vector2(Mathf.Clamp(pos.x, -hw, hw), Mathf.Clamp(pos.y, -hh, hh));
        }

        public void SwitchPage(string id)
        {
            if (string.IsNullOrEmpty(id) || id == _current) return;
            if (GsPrompt.IsOpen) GsPrompt.Close();      // 切页时把输入弹窗一起收掉，免得残留
            var page = Schema.FindPage(id);

            // configs / scripts 页不是 schema 驱动的：内容由 C# 单独建。
            if (page == null)
            {
                if (id != "configs" && id != "scripts") return;
                for (int i = 0; i < _pageHost.childCount; i++)
                    _pageHost.GetChild(i).gameObject.SetActive(false);
                GameObject target;
                if (id == "configs")
                {
                    if (_cfgPage == null)
                        _cfgPage = GsConfigs.Build(_pageHost, PageW, PageH);
                    target = _cfgPage;
                    var cp = target != null ? target.GetComponent<GsConfigs>() : null;
                    if (cp != null) cp.RefreshFromDisk();   // 回到配置页时刷新创建者/最后修改时间/磁盘新增
                }
                else
                {
                    if (_scriptPage == null)
                        _scriptPage = GsScripts.Build(_pageHost, PageW, PageH);
                    target = _scriptPage;
                    var sp = target != null ? target.GetComponent<GsScripts>() : null;
                    if (sp != null) sp.RefreshFromDisk();
                }
                if (target == null) return;
                target.SetActive(true);
                target.transform.SetAsLastSibling();
                _current = id;
                _sidebar.SetActive(id);
                GsEspPreview.SetPage(id);      // 只有 players 页才显示 ESP 预览侧窗
                return;
            }

            for (int i = 0; i < _pageHost.childCount; i++)
                _pageHost.GetChild(i).gameObject.SetActive(false);

            if (!_pages.TryGetValue(id, out var view) || view == null)
            {
                view = GsPageView.Build(_pageHost, page, PageW, PageH,
                                        OnRowChanged, OnRowGear, OnRowAxis, null);
                _pages[id] = view;
            }
            view.gameObject.SetActive(true);
            view.transform.SetAsLastSibling();
            _current = id;
            _sidebar.SetActive(id);
            GsEspPreview.SetPage(id);              // 只有 players 页才显示 ESP 预览侧窗
            if (id == "misc") { GsFleaLive.RefreshFromServer(); GsFleaSettings.RefreshFromServer(); }
            ReapplyFilter();                       // 切页后重新套用顶栏搜索词
        }

        void OnSave()
        {
            // 网页顶栏 Save 的真值：persist() 写盘 + notify("配置","配置保存成功")
            // 存的是配置页当前选中的那份，不是写死 default —— 否则在 cfg 页选中 my_esp 改了一堆，
            // 回来点顶栏保存会全部落进 default.cfg，my_esp 一个字节没动。
            bool ok = GsConfigIO.Save(GsConfigs.Cur);
            // 存过哪份就记住哪份，下次启动 GsBootstrap 直接读它
            if (ok)
            {
                GsPrefs.SetString("gs_last_cfg", GsConfigs.Cur); GsPrefs.Save();
                if (_cfgPage != null && _current == "configs")
                {
                    var cp = _cfgPage.GetComponent<GsConfigs>();
                    if (cp != null) cp.RefreshFromDisk();     // 保存后马上刷新行里的最后修改时间
                }
            }
            GsNotify.Notify(
                GsI18n.T("cfgTitle", "Configs"),
                ok ? GsI18n.T("cfgSavedMsg", "Config successfully saved.")
                   : GsI18n.T("cfgSaveFail", "Save failed."),
                ok ? 3f : 3.5f);
        }

        void OnSettings()
        {
            GsSettings.Show();
        }

        // 顶栏「导出日志」：和原来杂项页的「导出对局诊断」是同一个动作（GsGame.Dump）
        void OnExportLog()
        {
            GsActions.RunDiag();
        }

        void OnRowChanged(RowDef r)
        {
            // 预览稿只维护状态，真实功能在插件侧
            GsFleaSettings.OnRowChanged(r);
            GsFleaLive.OnRowChanged(r);
            GsItemTint.OnRowChanged(r);
        }

        void OnRowGear(RowDef r)
        {
            if (string.IsNullOrEmpty(r.Gear)) return;
            if (Schema.Gear == null || !Schema.Gear.ContainsKey(r.Gear)) return;
            GsGearPop.Show(r.Gear, Schema.Gear[r.Gear]);
        }

        void OnRowAxis(RowDef r)
        {
            if (string.IsNullOrEmpty(r.Axis) || Schema.Axis == null) return;
            if (!Schema.Axis.ContainsKey(r.Axis)) return;
            GsAxisPop.Show(r.Axis, Schema.Axis[r.Axis], GsI18n.T(r.Key, r.Text));
        }

        /// 语言切换后整体重建
        /// 顶栏搜索：按功能名筛当前可见的行（对应 CSS .row.filtered{display:none}）
        public static string CurQuery = "";
        static bool _filterJumping;

        /// <summary>按当前搜索词重套过滤（切页 / 切子页 / 重建列后调用，不再自动跳页）。</summary>
        public static void ReapplyFilter() => ApplyFilter(CurQuery, false);

        public static void ApplyFilter(string q) => ApplyFilter(q, true);

        static void ApplyFilter(string q, bool allowJump)
        {
            q = (q ?? "").Trim();
            CurQuery = q;
            GsRowFilter.All.RemoveAll(x => x == null);
            bool anyCurrent = false;
            for (int i = 0; i < GsRowFilter.All.Count; i++)
            {
                var f = GsRowFilter.All[i];
                if (f == null) continue;
                bool ok = GsRowFilter.Match(f.Text, q);
                if (f.gameObject.activeSelf != ok) f.gameObject.SetActive(ok);
                if (ok && f.gameObject.activeInHierarchy) anyCurrent = true;
            }

            // 当前可见页签一条都没命中：去其它页/子页找第一处命中的位置并跳过去。
            // 只在用户正在输入时触发；切页/重建时用 ReapplyFilter 避免来回弹。
            if (!allowJump || q.Length == 0 || anyCurrent || _filterJumping) return;
            var w = Instance;
            if (w == null || w.Schema == null || string.IsNullOrEmpty(w._current)) return;
            // 配置 / JS 加载器是动态页，不参与功能行搜索，别把用户从当前页硬拽走
            if (w.Schema.FindPage(w._current) == null) return;
            string pageId; int blockIdx;
            if (!w.FindFirstSearchMatch(q, out pageId, out blockIdx)) return;
            _filterJumping = true;
            try
            {
                if (pageId != w._current) w.SwitchPage(pageId);
                if (w._pages.TryGetValue(pageId, out var view) && view != null)
                    view.Select(blockIdx, true);
                ApplyFilter(q, false);
            }
            finally { _filterJumping = false; }
        }

        /// <summary>搜索匹配打分：整词/开头命中优先，卡片标题命中再加权，避免短词先撞上别的功能。</summary>
        static int SearchScore(string text, string q, bool title)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int idx = text.IndexOf(q, System.StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return 0;
            int sc = 1;
            if (idx == 0 || !char.IsLetterOrDigit(text[idx - 1])) sc += 2;
            int end = idx + q.Length;
            if (end >= text.Length || !char.IsLetterOrDigit(text[end])) sc += 2;
            if (title) sc += 2;
            return sc;
        }

        /// <summary>按 schema 顺序找最匹配的 页 + 子页 block（隐藏行和提示条不参与，同分取靠前的）。</summary>
        bool FindFirstSearchMatch(string q, out string pageId, out int blockIdx)
        {
            pageId = null; blockIdx = 0;
            if (Schema == null || Schema.Pages == null) return false;
            int best = 0; bool found = false;
            for (int pi = 0; pi < Schema.Pages.Count; pi++)
            {
                var pg = Schema.Pages[pi];
                if (pg == null || string.IsNullOrEmpty(pg.Id)) continue;
                for (int bi = 0; bi < pg.Blocks.Count; bi++)
                {
                    var blk = pg.Blocks[bi];
                    if (blk == null || blk.Cols == null) continue;
                    for (int ci = 0; ci < blk.Cols.Count; ci++)
                    {
                        var col = blk.Cols[ci];
                        if (col == null) continue;
                        for (int ki = 0; ki < col.Count; ki++)
                        {
                            var card = col[ki];
                            if (card == null || card.Rows == null) continue;
                            for (int ri = 0; ri < card.Rows.Count; ri++)
                            {
                                var r = card.Rows[ri];
                                if (r == null || r.Hidden || r.Kind == RowKind.Note) continue;
                                int sc = SearchScore(GsI18n.SearchText(r.Key, r.Text), q, false)
                                       + SearchScore(GsI18n.SearchText(card.Title, card.TitleText), q, true);
                                if (sc > best)
                                {
                                    best = sc; pageId = pg.Id; blockIdx = bi; found = true;
                                }
                            }
                        }
                    }
                }
            }
            return found;
        }

        public void RebuildAll()
        {
            GsHotkeys.Clear();      // 旧 Entry 指向即将销毁的控件，先清干净
            foreach (var kv in _pages)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value.gameObject);
            _pages.Clear();
            if (GsPrompt.IsOpen) GsPrompt.Close();
            _cfgPage = null;      // 配置页挂在 main 下面，会一起被销毁，这里不清就会指向已销毁对象
            _scriptPage = null;   // JS 加载器页同理

            var pos = _win.anchoredPosition;
            string cur = _current;
            _current = null;

            // 先收集再销毁，避免边遍历边改层级
            var doomed = new List<GameObject>();
            for (int i = 0; i < _win.childCount; i++)
            {
                var c = _win.GetChild(i);
                if (c.name == "sidebar" || c.name == "main") doomed.Add(c.gameObject);
            }
            for (int i = 0; i < doomed.Count; i++) UnityEngine.Object.Destroy(doomed[i]);

            _sidebar = GsSidebar.Build(_win, Schema, SwitchPage);
            float mainX = GsTheme.SideW;
            float mainW = GsTheme.WinW - mainX;
            var main = GsUI.Place(_win, "main", mainX, 0f, mainW, GsTheme.WinH);
            var topHolder = GsUI.Place(main, "top", GsTheme.MainPadH, 0f,
                                       mainW - GsTheme.MainPadH * 2f, GsTheme.TopbarH);
            GsTopbar.Build(topHolder, OnSave, OnSettings, OnExportLog);
            _pageHost = GsUI.Place(main, "pages", GsTheme.MainPadH,
                                   GsTheme.TopbarH + 10f, PageW, PageH);
            if (!string.IsNullOrEmpty(cur)) SwitchPage(cur);
            _win.anchoredPosition = pos;
            // 重建后行都是新的，之前输入的搜索词要重新套一遍，否则搜索框有字但列表全显示
            if (!string.IsNullOrEmpty(CurQuery)) ApplyFilter(CurQuery);
        }

        CursorLockMode _prevLock = CursorLockMode.None;
        bool _prevCursorVisible = true;

        public void SetVisible(bool v)
        {
            if (gameObject.activeSelf == v) return;

            if (v)
            {
                // 游戏里鼠标被 EFT 锁在准星上，不解锁的话窗口弹出来也是拖不动、点不着。
                // 记下开窗口之前的状态，关的时候原样还回去，免得把游戏的锁定逻辑打乱。
                _prevLock = Cursor.lockState;
                _prevCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                gameObject.SetActive(true);
                GsUI.ClaimEventSystem();              // 战局里游戏的 EventSystem 是停的，得用自己的那份
                GsEspPreview.SetWinVisible(true);     // 预览侧窗挂在常驻节点上，得显式叫醒
                return;
            }

            CloseFloatingLayers();
            // 关菜单是最自然的「改完了」信号，不在这里刷一次就白等那 0.5 秒
            GsAutoSave.Force();
            gameObject.SetActive(false);
            // 侧窗不跟着主窗一起 SetActive（它自己一张画布），不显式收掉就会孤零零留在屏幕上
            GsEspPreview.SetWinVisible(false);
            Cursor.lockState = _prevLock;
            Cursor.visible = _prevCursorVisible;
            GsUI.ReleaseEventSystem();                // 派发权还给游戏的 UI
            GsUI.SleepEventSystem();                  // 再把自己的 EventSystem 停掉，别继续抢指针事件
        }

        /// <summary>关主窗时把挂在独立 canvas 上的浮层一起收掉，免得下次打开还叠着上一轮的弹层。</summary>
        static void CloseFloatingLayers()
        {
            GsTip.Hide();                       // 功能简介挂在常驻节点上，不跟着窗口一起隐藏
            if (GsPrompt.IsOpen) GsPrompt.Close();
            if (GsItemBrowser.IsOpen) GsItemBrowser.Hide();
            if (GsPopup.IsOpen) GsPopup.Hide();
            if (GsCtxMenu.IsOpen) GsCtxMenu.Hide();
            if (GsKeybinds.IsOpen) GsKeybinds.Hide();
            if (GsSettings.IsOpen) GsSettings.Hide();
            if (GsColorPop.IsOpen) GsColorPop.Hide();
            if (GsGearPop.IsOpen) GsGearPop.Hide();
            if (GsAxisPop.IsOpen) GsAxisPop.Hide();
            GsEspPreview.CloseTopLayer();
        }

        public bool Visible => gameObject.activeSelf;
        public void Toggle() => SetVisible(!Visible);

        // ---------------------------------------------------------------- 自动保存

        void Update() => GsAutoSave.Tick();

        void OnApplicationQuit() => GsAutoSave.ForceSync();

        /// <summary>窗口被销毁（换图重载、插件卸载）时把没落盘的改动刷出去。</summary>
        void OnDestroy() => GsAutoSave.ForceSync();
    }
}
