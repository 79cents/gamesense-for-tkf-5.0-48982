// GsCabinet.cs — 「连锁开抽屉」（移植并适配 JoelHauser/CabinetSearch 到 SPT 5.0 / 48982 IL2CPP）
//
// 功能：
//   - 打开一个文件柜抽屉时，把同一个柜子里所有可用抽屉一并显示在拾取面板里；
//   - 按顺序自动搜索其余抽屉（可关），搜索时按原版方式把抽屉滑开（可关）；
//   - 可继续搜索被中断、还有未识别物品的抽屉（可关）；
//   - 可选把紧挨着的同排文件柜（中间无遮挡）合并进来（默认关）；
//   - 右键/快速移动时把全部抽屉登记为战利品侧，Ctrl+点击从别的抽屉拿物品会进背包而不是塞回打开的抽屉。
//
// 菜单：战斗 → 杂项 → 连锁开抽屉。配置键 cbOn / cbAuto / cbSlide / cbResume / cbNear。
// 外部源码参考：D:\gamesense-beta\_ref\CabinetSearch（SPT 4.1 Mono 版，本文件按 48982 的 API 重写）。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsCabinet
    {
        public static void Init() { }
        public static void Tick(float dt) { }
        public static void Install(object harmony) { }
    }
}
#else

using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsCabinet
    {
        public static void Init() { }

        public static void Tick(float dt)
        {
            CabinetSession.TickCurrent();
        }

        public static void Install(Harmony harmony)
        {
            CabinetPatches.Apply(harmony);
        }
    }

    // ------------------------------------------------------------------ Harmony 挂钩

    static class CabinetPatches
    {
        public static void Apply(Harmony harmony)
        {
            try
            {
                MethodInfo open = FindMethod(typeof(InteractionContextHelper), "OnContainerOpen", 4);
                if (open != null)
                {
                    harmony.Patch(open, prefix: new HarmonyMethod(typeof(CabinetPatches), nameof(OnContainerOpenPrefix)));
                }
                else Debug.LogWarning("[Gamesense] Cabinet: 找不到 InteractionContextHelper.OnContainerOpen，连锁开抽屉可能不生效");

                MethodInfo configure = null;
                foreach (var m in AccessTools.GetDeclaredMethods(typeof(ItemUiContext)))
                {
                    if (m.Name != "Configure") continue;
                    var ps = m.GetParameters();
                    if (ps.Length >= 7 && ps[6].ParameterType == typeof(Il2CppReferenceArray<CompoundItem>))
                    {
                        configure = m;
                        break;
                    }
                }
                if (configure != null)
                {
                    harmony.Patch(configure, postfix: new HarmonyMethod(typeof(CabinetPatches), nameof(ConfigurePostfix)));
                }
                else Debug.LogWarning("[Gamesense] Cabinet: 找不到 ItemUiContext.Configure（抽屉登记），快捷移动可能把物品塞回打开的抽屉");

                MethodInfo show = FindMethod(typeof(SimpleStashPanel), "Show", 7);
                if (show != null)
                {
                    harmony.Patch(show, postfix: new HarmonyMethod(typeof(CabinetPatches), nameof(ShowPostfix)));
                }
                else Debug.LogWarning("[Gamesense] Cabinet: 找不到 SimpleStashPanel.Show，连锁开抽屉未挂载");

                MethodInfo close = AccessTools.DeclaredMethod(typeof(SimpleStashPanel), "Close", Type.EmptyTypes);
                if (close != null)
                {
                    harmony.Patch(close, prefix: new HarmonyMethod(typeof(CabinetPatches), nameof(ClosePrefix)));
                }

                MethodInfo updateSearch = AccessTools.DeclaredMethod(typeof(SearchableView), "UpdateSearchState", Type.EmptyTypes);
                if (updateSearch != null)
                {
                    harmony.Patch(updateSearch, postfix: new HarmonyMethod(typeof(CabinetPatches), nameof(UpdateSearchStatePostfix)));
                }

                MethodInfo quickFind = FindMethod(typeof(ItemUiContext), "QuickFindAppropriatePlace", 5);
                if (quickFind != null)
                {
                    harmony.Patch(quickFind, prefix: new HarmonyMethod(typeof(CabinetPatches), nameof(QuickFindPrefix)));
                }

                Debug.Log("[Gamesense] Cabinet: 连锁开抽屉挂钩完成（"
                          + (open != null ? "open " : "")
                          + (configure != null ? "configure " : "")
                          + (show != null ? "show " : "")
                          + (close != null ? "close " : "")
                          + (updateSearch != null ? "search " : "")
                          + (quickFind != null ? "quick " : "") + "）");
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 挂钩异常（功能可能不可用）：" + e);
            }
        }

        static MethodInfo FindMethod(Type type, string name, int paramCount)
        {
            foreach (var m in AccessTools.GetDeclaredMethods(type))
            {
                if (m.Name == name && m.GetParameters().Length == paramCount) return m;
            }
            return AccessTools.Method(type, name);
        }

        static void OnContainerOpenPrefix(GamePlayerOwner owner, LootableContainer lootableContainer)
        {
            try
            {
                if (owner != null && owner.Player != null && owner.Player.IsYourPlayer)
                    CabinetSession.Prepare(lootableContainer);
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 识别文件柜失败（这个抽屉按原版打开）：" + e);
            }
        }

        static void ConfigurePostfix(ItemUiContext __instance, Il2CppReferenceArray<CompoundItem> rightPanelItems)
        {
            try
            {
                var all = CabinetSession.RightPanelItemsFor(rightPanelItems);
                if (all != null && __instance != null) __instance._rightPanelItem = all;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 登记抽屉失败：" + e);
            }
        }

        static void ShowPostfix(SimpleStashPanel __instance, CompoundItem item, ItemContext itemContext)
        {
            try
            {
                CabinetSession.Attach(__instance, item, itemContext);
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 扩展拾取面板失败：" + e);
            }
        }

        static void ClosePrefix(SimpleStashPanel __instance)
        {
            try { CabinetSession.PanelClosing(__instance); }
            catch (Exception e) { Debug.LogError("[Gamesense] Cabinet: 关闭面板清理失败：" + e); }
        }

        static void UpdateSearchStatePostfix(SearchableView __instance)
        {
            try { CabinetSession.SearchStateUpdated(__instance); }
            catch (Exception e) { Debug.LogError("[Gamesense] Cabinet: 隐藏未搜索遮罩失败：" + e); }
        }

        static void QuickFindPrefix(ItemUiContext __instance, ItemContext itemContext, ItemController controller)
        {
            try
            {
                if (itemContext == null || __instance == null) return;
                var ordered = CabinetSession.RightPanelItemsForMoving(itemContext.Item, controller);
                if (ordered != null) __instance._rightPanelItem = ordered;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 选择目标抽屉失败：" + e);
            }
        }
    }

    // ------------------------------------------------------------------ 文件柜识别

    sealed class CabinetInfo
    {
        public Transform Root;
        public List<LootableContainer> Drawers;
        public Bounds Bounds;
    }

    static class CabinetFinder
    {
        public const string DrawerTemplateId = "578f87b7245977356274f2cd";

        public static bool IsDrawer(LootableContainer container)
        {
            if (container == null) return false;
            if (container.Template == DrawerTemplateId) return true;
            var owner = container.ItemOwner;
            var root = owner != null ? owner.RootItem : null;
            return root != null && root.TemplateId.ToString() == DrawerTemplateId;
        }

        public static bool IsUsable(LootableContainer container)
        {
            if (container == null) return false;
            var owner = container.ItemOwner;
            if (owner == null) return false;
            var root = owner.RootItem;
            if (root == null || root.TryCast<SearchableItem>() == null) return false;
            if (!container.gameObject.activeInHierarchy) return false;
            try { if (container.DoorState == EDoorState.Locked) return false; } catch { }
            return true;
        }

        public static CabinetInfo FindCabinet(LootableContainer drawer)
        {
            Transform parent = drawer.transform.parent;
            var drawers = new List<LootableContainer>();
            if (parent != null)
            {
                for (int i = 0; i < parent.childCount; i++)
                {
                    var child = parent.GetChild(i);
                    if (child == null) continue;
                    var sibling = child.GetComponent<LootableContainer>();
                    if (IsDrawer(sibling) && IsUsable(sibling)) drawers.Add(sibling);
                }
            }
            if (!Contains(drawers, drawer)) drawers.Add(drawer);

            drawers.Sort(delegate (LootableContainer a, LootableContainer b)
            {
                float ay = DrawerBounds(a).center.y;
                float by = DrawerBounds(b).center.y;
                if (ay > by) return -1;
                if (ay < by) return 1;
                return string.CompareOrdinal(a.name, b.name);
            });

            Bounds bounds = DrawerBounds(drawers[0]);
            for (int i = 1; i < drawers.Count; i++) bounds.Encapsulate(DrawerBounds(drawers[i]));

            var cab = new CabinetInfo();
            cab.Root = parent != null ? parent : drawer.transform;
            cab.Drawers = drawers;
            cab.Bounds = bounds;
            return cab;
        }

        static bool Contains(List<LootableContainer> list, LootableContainer item)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == item) return true;
            return false;
        }

        public static List<CabinetInfo> FindCluster(CabinetInfo start, LootableContainer openedDrawer, float gap, int maxCabinets)
        {
            var cluster = new List<CabinetInfo>();
            var seen = new List<Transform>();
            var queue = new Queue<CabinetInfo>();
            cluster.Add(start);
            seen.Add(start.Root);
            queue.Enqueue(start);

            int drawerMask = 1 << openedDrawer.gameObject.layer;

            while (queue.Count > 0 && cluster.Count < maxCabinets * 2)
            {
                CabinetInfo current = queue.Dequeue();
                Bounds search = current.Bounds;
                search.Expand(gap * 2f);

                Il2CppReferenceArray<Collider> hits = Physics.OverlapBox(
                    search.center, search.extents, Quaternion.identity, drawerMask, QueryTriggerInteraction.Collide);
                if (hits == null) continue;

                var found = new List<CabinetInfo>();
                for (int i = 0; i < hits.Length; i++)
                {
                    var col = hits[i];
                    if (col == null) continue;
                    var container = col.GetComponentInParent<LootableContainer>();
                    if (!IsDrawer(container) || !IsUsable(container)) continue;
                    Transform root = container.transform.parent != null ? container.transform.parent : container.transform;
                    if (ContainsTransform(seen, root)) continue;
                    seen.Add(root);

                    CabinetInfo neighbour = FindCabinet(container);
                    if (!neighbour.Bounds.Intersects(search)) continue;
                    if (!NothingBetween(current, neighbour)) continue;
                    found.Add(neighbour);
                }
                for (int i = 0; i < found.Count; i++)
                {
                    cluster.Add(found[i]);
                    queue.Enqueue(found[i]);
                }
            }

            Vector3 origin = start.Bounds.center;
            // start 固定第一位，其余按距离排序
            var rest = new List<CabinetInfo>();
            for (int i = 1; i < cluster.Count; i++) rest.Add(cluster[i]);
            rest.Sort(delegate (CabinetInfo a, CabinetInfo b)
            {
                float da = (a.Bounds.center - origin).sqrMagnitude;
                float db = (b.Bounds.center - origin).sqrMagnitude;
                return da.CompareTo(db);
            });
            var result = new List<CabinetInfo>();
            result.Add(start);
            for (int i = 0; i < rest.Count && result.Count < maxCabinets; i++) result.Add(rest[i]);
            return result;
        }

        static bool ContainsTransform(List<Transform> list, Transform t)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == t) return true;
            return false;
        }

        static bool NothingBetween(CabinetInfo a, CabinetInfo b)
        {
            Vector3 from = a.Bounds.center;
            Vector3 to = b.Bounds.center;
            Vector3 direction = to - from;
            float distance = direction.magnitude;
            if (distance < 0.001f) return true;

            int mask = LayersMaskController.HighPolyWithTerrainMask;
            Il2CppStructArray<RaycastHit> rays = Physics.RaycastAll(from, direction / distance, distance, mask, QueryTriggerInteraction.Ignore);
            if (rays == null) return true;
            for (int i = 0; i < rays.Length; i++)
            {
                Transform hit = rays[i].transform;
                if (hit == null) continue;
                if (!hit.IsChildOf(a.Root) && !hit.IsChildOf(b.Root)) return false;
            }
            return true;
        }

        static Bounds DrawerBounds(LootableContainer drawer)
        {
            var collider = drawer.GetComponent<Collider>();
            if (collider != null && collider.enabled) return collider.bounds;
            return new Bounds(drawer.transform.position, Vector3.zero);
        }
    }

    // ------------------------------------------------------------------ 会话状态

    sealed class CabinetSession
    {
        sealed class Entry
        {
            public LootableContainer Container;
            public SearchableItem Item;
            public int CabinetIndex;
            public int DrawerIndex;
            public bool IsOpened;
            public DrawerHeading Heading;
            public ContainedGridsView Grids;
            public ItemContext RawContext;
            public InventorySelectableItemContext Context;
            public bool GridsShown;
            public bool WasSearching;
            public bool Stopped;
            public bool Started;
        }

        static CabinetSession _pending;
        static CabinetSession _current;

        readonly List<Entry> _display;
        readonly List<Entry> _searchOrder;
        readonly int _cabinetCount;
        readonly List<GameObject> _decorations = new List<GameObject>();
        readonly List<Entry> _queue = new List<Entry>();

        SimpleStashPanel _panel;
        SearchableView _searchableView;
        InventoryController _inventoryController;
        IPlayerSearchController _searcher;
        FilterPanel _filterPanel;
        Transform _content;
        ContainedGridsView _openedGrids;
        bool _chainStopped;

        const float ColumnSpacing = 8f;
        const float MinColumnWidth = 132f;
        const float GridCellSize = 63f;
        const float GridFrameHeight = 2f;

        static bool CfgOn { get { return GsVars.B("cbOn", false); } }
        static bool CfgAuto { get { return GsVars.B("cbAuto", true); } }
        static bool CfgSlide { get { return GsVars.B("cbSlide", true); } }
        static bool CfgResume { get { return GsVars.B("cbResume", true); } }
        static bool CfgNear { get { return GsVars.B("cbNear", false); } }

        static bool SameItem(Item a, Item b)
        {
            if (a == null || b == null) return false;
            try { return a.Pointer == b.Pointer; }
            catch { return ReferenceEquals(a, b); }
        }

        static long Ptr(Il2CppSystem.Object o)
        {
            if (o == null) return 0;
            try { return (long)o.Pointer; } catch { return 0; }
        }

        static bool IsZh { get { return GsI18n.IsZh; } }
        static string L(string en, string zh) { return IsZh ? zh : en; }

        CabinetSession(List<Entry> display, int cabinetCount)
        {
            _display = display;
            _cabinetCount = cabinetCount;
            Entry opened = null;
            for (int i = 0; i < display.Count; i++) if (display[i].IsOpened) { opened = display[i]; break; }
            _searchOrder = new List<Entry>();
            if (opened != null) _searchOrder.Add(opened);
            for (int i = 0; i < display.Count; i++) if (display[i] != opened) _searchOrder.Add(display[i]);
        }

        SearchableItem OpenedItem
        {
            get
            {
                for (int i = 0; i < _display.Count; i++) if (_display[i].IsOpened) return _display[i].Item;
                return null;
            }
        }

        Il2CppReferenceArray<CompoundItem> AllItems
        {
            get
            {
                var arr = new Il2CppReferenceArray<CompoundItem>(_searchOrder.Count);
                for (int i = 0; i < _searchOrder.Count; i++) arr[i] = _searchOrder[i].Item;
                return arr;
            }
        }

        Player LocalPlayer
        {
            get
            {
                if (_inventoryController == null) return null;
                var pic = _inventoryController.TryCast<Player.PlayerInventoryController>();
                return pic != null ? pic.Player : null;
            }
        }

        // ------------------------------------------------------------------ 生命周期

        public static void Prepare(LootableContainer opened)
        {
            _pending = null;
            if (!CfgOn || !CabinetFinder.IsDrawer(opened) || !CabinetFinder.IsUsable(opened)) return;

            CabinetInfo cabinet = CabinetFinder.FindCabinet(opened);
            List<CabinetInfo> cabinets;
            if (CfgNear)
                cabinets = CabinetFinder.FindCluster(cabinet, opened, 0.3f, 4);
            else
            {
                cabinets = new List<CabinetInfo>();
                cabinets.Add(cabinet);
            }

            var display = new List<Entry>();
            for (int c = 0; c < cabinets.Count; c++)
            {
                var drawers = cabinets[c].Drawers;
                for (int d = 0; d < drawers.Count; d++)
                {
                    var drawer = drawers[d];
                    var owner = drawer.ItemOwner;
                    var item = owner != null ? owner.RootItem : null;
                    var searchable = item != null ? item.TryCast<SearchableItem>() : null;
                    if (searchable == null) continue;
                    var e = new Entry();
                    e.Container = drawer;
                    e.Item = searchable;
                    e.CabinetIndex = c;
                    e.DrawerIndex = d;
                    e.IsOpened = SameItem(drawer.ItemOwner.RootItem, opened.ItemOwner.RootItem) || drawer == opened;
                    display.Add(e);
                }
            }
            if (display.Count < 2) return;

            // 确保被打开的抽屉排在每个柜子里的真实顺序上（如果被过滤掉会漏掉 IsOpened，这里兜底）
            bool anyOpened = false;
            for (int i = 0; i < display.Count; i++) if (display[i].IsOpened) { anyOpened = true; break; }
            if (!anyOpened) return;

            _pending = new CabinetSession(display, cabinets.Count);
            try
            {
                Debug.Log("[Gamesense] Cabinet: 准备连锁打开 " + display.Count + " 个抽屉（" + cabinets.Count + " 个柜子）");
            }
            catch { }
        }

        public static Il2CppReferenceArray<CompoundItem> RightPanelItemsFor(Il2CppReferenceArray<CompoundItem> rightPanelItems)
        {
            if (rightPanelItems == null || rightPanelItems.Length != 1) return null;
            var first = rightPanelItems[0];
            if (first == null) return null;
            if (_pending != null && SameItem(first, _pending.OpenedItem)) return _pending.AllItems;
            if (_current != null && SameItem(first, _current.OpenedItem)) return _current.AllItems;
            _pending = null;
            return null;
        }

        public static Il2CppReferenceArray<CompoundItem> RightPanelItemsForMoving(Item item, ItemController controller)
        {
            CabinetSession current = _current;
            if (current == null || current._searcher == null || item == null) return null;
            for (int i = 0; i < current._searchOrder.Count; i++)
            {
                if (ItemExtensions.IsChildOf(item, current._searchOrder[i].Item)) return null;
            }

            var all = current.AllItems;
            if (all.Length == 0) return null;
            if (CanTake(item, controller, all[0])) return all;

            Entry other = null;
            for (int i = 1; i < current._searchOrder.Count; i++)
            {
                var e = current._searchOrder[i];
                if (current._searcher.IsSearched(e.Item) && CanTake(item, controller, e.Item))
                {
                    other = e;
                    break;
                }
            }
            if (other == null) return all;

            var ordered = new Il2CppReferenceArray<CompoundItem>(all.Length);
            ordered[0] = other.Item;
            int k = 1;
            for (int i = 0; i < all.Length && k < all.Length; i++)
            {
                if (SameItem(all[i], other.Item)) continue;
                ordered[k++] = all[i];
            }
            return ordered;
        }

        static bool CanTake(Item item, ItemController controller, CompoundItem drawer)
        {
            try
            {
                var targets = new Il2CppSystem.Collections.Generic.List<CompoundItem>();
                targets.Add(drawer);
                var res = ItemManipulator.QuickFindAppropriatePlace(
                    item, controller, targets, ItemManipulator.EMoveItemOrder.MoveToAnotherSide, true);
                return res != null && res.Succeeded;
            }
            catch
            {
                return false;
            }
        }

        public static void Attach(SimpleStashPanel panel, CompoundItem item, ItemContext itemContext)
        {
            CabinetSession pending = _pending;
            if (pending == null || panel == null || item == null || !SameItem(item, pending.OpenedItem)) return;
            _pending = null;

            if (_current != null) _current.Detach();
            _current = pending;
            try
            {
                pending.Build(panel, itemContext);
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 把其余抽屉加到面板失败：" + e);
                pending.Detach();
            }
        }

        public static void PanelClosing(SimpleStashPanel panel)
        {
            CabinetSession current = _current;
            if (current != null && current._panel == panel)
            {
                current.Detach();
                // 切 Gear/Health 标签会先 Close 再对同一抽屉 Show，保留会话等它重挂
                _pending = current;
            }
        }

        public static void SearchStateUpdated(SearchableView view)
        {
            CabinetSession current = _current;
            if (current != null && current._searchableView == view) current.HideOverlay();
        }

        public static void TickCurrent()
        {
            CabinetSession current = _current;
            if (current == null) return;
            try
            {
                current.Tick();
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 搜索链异常，已停止自动搜索：" + e);
                current.Detach();
            }
        }

        // ------------------------------------------------------------------ 搭建面板

        void Build(SimpleStashPanel panel, ItemContext openedContext)
        {
            for (int i = 0; i < _display.Count; i++)
            {
                var entry = _display[i];
                entry.Started = false;
                entry.WasSearching = false;
                entry.GridsShown = false;
            }

            _chainStopped = false;
            _queue.Clear();
            _panel = panel;
            _searchableView = panel.GetComponent<SearchableView>();
            SearchableItemView view = panel._simplePanel;
            if (_searchableView == null && view != null) _searchableView = view._searchableView;
            _inventoryController = panel._inventoryController;
            ISearchController sc = _inventoryController != null ? _inventoryController.SearchController : null;
            _searcher = sc as IPlayerSearchController;
            if (_searcher == null && sc != null)
            {
                try { _searcher = sc.TryCast<PlayerSearchController>(); } catch { }
            }
            _filterPanel = panel._filterPanel;

            if (view == null) throw new InvalidOperationException("SimpleStashPanel._simplePanel is null");
            Transform content = view._gridsContainer;
            _content = content;
            if (_searcher == null || content == null)
                throw new InvalidOperationException("panel not as expected: searcher=" + (_searcher != null) + " content=" + (content != null));

            ItemContext screenContext = openedContext != null ? openedContext.Source : null;

            float available = content.parent is RectTransform viewport ? viewport.rect.width - 8f : 0f;
            if (available < 300f) available = 600f;

            int maxDrawerIndex = 0;
            int maxGridW = 0;
            int maxGridH = 0;
            for (int i = 0; i < _display.Count; i++)
            {
                var e = _display[i];
                if (e.DrawerIndex > maxDrawerIndex) maxDrawerIndex = e.DrawerIndex;
                var gs = e.Item.Grids;
                if (gs != null)
                {
                    for (int g = 0; g < gs.Length; g++)
                    {
                        var grid = gs[g];
                        if (grid == null) continue;
                        if (grid.GridWidth > maxGridW) maxGridW = grid.GridWidth;
                        if (grid.GridHeight > maxGridH) maxGridH = grid.GridHeight;
                    }
                }
            }
            int drawersPerCabinet = Math.Max(1, maxDrawerIndex + 1);
            float gridWidth = GridCellSize * maxGridW;
            float minColumnWidth = Mathf.Max(MinColumnWidth, gridWidth);
            int perRow = Mathf.Clamp(Mathf.FloorToInt((available + ColumnSpacing) / (minColumnWidth + ColumnSpacing)), 1, drawersPerCabinet);
            float columnWidth = Mathf.Max(minColumnWidth, Mathf.Floor((available - ColumnSpacing * (perRow - 1)) / perRow));

            int index = 0;
            Transform row = null;
            int inRow = 0;
            for (int i = 0; i < _display.Count; i++)
            {
                Entry entry = _display[i];
                if (entry.DrawerIndex == 0 || inRow >= perRow)
                {
                    if (entry.DrawerIndex == 0 && i > 0)
                        AddDecoration(DrawerHeading.CreateSpacer(content, 10f), ref index);
                    if (entry.DrawerIndex == 0 && _cabinetCount > 1)
                        AddDecoration(DrawerHeading.CreateTitle(content, available, L("CABINET ", "文件柜 ") + (entry.CabinetIndex + 1)), ref index);
                    GameObject rowObject = DrawerHeading.CreateRow(content, ColumnSpacing);
                    AddDecoration(rowObject, ref index);
                    row = rowObject.transform;
                    inRow = 0;
                }
                inRow++;

                int gridRows = 0;
                var egrids = entry.Item.Grids;
                if (egrids != null)
                {
                    for (int g = 0; g < egrids.Length; g++)
                        if (egrids[g] != null && egrids[g].GridHeight > gridRows) gridRows = egrids[g].GridHeight;
                }
                float gridHeight = gridRows > 0 ? GridCellSize * gridRows + GridFrameHeight : 0f;
                Transform column = DrawerHeading.CreateColumn(row, columnWidth, gridHeight).transform;
                Entry captured = entry;
                entry.Heading = DrawerHeading.Create(column, columnWidth, entry.IsOpened, delegate { HeadingClicked(captured); });

                if (entry.IsOpened)
                {
                    _openedGrids = view._containedGridsView;
                    if (_openedGrids != null) _openedGrids.transform.SetParent(column, false);
                    continue;
                }

                try
                {
                    entry.RawContext = screenContext != null
                        ? screenContext.CreateChild(entry.Item)
                        : new DefaultItemContext(entry.Item, openedContext != null ? openedContext.ViewType : EItemViewType.Inventory);
                    entry.Context = entry.RawContext as InventorySelectableItemContext;
                    if (entry.Context == null)
                        entry.Context = InventorySelectableItemContext.CreateFromDefaultContext(entry.RawContext);

                    ContainedGridsView grids = ContainedGridsView.CreateGrids(entry.Item, view._containedGridsTemplate);
                    if (grids != null)
                    {
                        grids.gameObject.SetActive(false);
                        grids.transform.SetParent(column, false);
                        entry.Grids = grids;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError("[Gamesense] Cabinet: 创建抽屉网格失败：" + e);
                }
            }

            GameObject catcher = DrawerHeading.CreateScrollCatcher(content);
            catcher.transform.SetAsFirstSibling();
            _decorations.Add(catcher);

            if (_searchableView != null) HideOverlay();

            Tick();
        }

        void AddDecoration(GameObject decoration, ref int index)
        {
            if (decoration == null) return;
            decoration.transform.SetSiblingIndex(index++);
            _decorations.Add(decoration);
        }

        void HideOverlay()
        {
            var v = _searchableView;
            if (v == null) return;
            try
            {
                if (v._unsearchedPanel != null && v._unsearchedPanel.gameObject.activeSelf)
                    v._unsearchedPanel.gameObject.SetActive(false);
            }
            catch { }
        }

        void Detach()
        {
            if (_current == this) _current = null;

            if (_openedGrids != null && _content != null)
            {
                try { _openedGrids.transform.SetParent(_content, false); } catch { }
            }
            _openedGrids = null;

            for (int i = 0; i < _display.Count; i++)
            {
                var entry = _display[i];
                try
                {
                    if (!entry.IsOpened && _searcher != null && IsSearching(entry))
                        _searcher.StopSearching(entry.Item.Id);
                    if (entry.Grids != null)
                    {
                        if (entry.GridsShown)
                        {
                            try { entry.Grids.Close(); } catch { }
                        }
                        UnityEngine.Object.Destroy(entry.Grids.gameObject);
                    }
                    entry.Grids = null;
                    if (entry.Context != null) entry.Context.Dispose();
                    if (entry.RawContext != null) entry.RawContext.Dispose();
                    entry.Context = null;
                    entry.RawContext = null;
                    if (entry.Heading != null && entry.Heading.Root != null)
                        UnityEngine.Object.Destroy(entry.Heading.Root);
                    entry.Heading = null;
                }
                catch (Exception e)
                {
                    Debug.LogError("[Gamesense] Cabinet: 清理抽屉失败：" + e);
                }
            }

            for (int i = 0; i < _decorations.Count; i++)
                if (_decorations[i] != null) UnityEngine.Object.Destroy(_decorations[i]);
            _decorations.Clear();

            _panel = null;
            _searchableView = null;
        }

        // ------------------------------------------------------------------ 自动搜索

        void Tick()
        {
            if (_panel == null)
            {
                Detach();
                return;
            }
            try
            {
                if (!_panel.gameObject.activeInHierarchy) return;
            }
            catch
            {
                Detach();
                return;
            }

            HideOverlay();

            for (int i = 0; i < _display.Count; i++)
            {
                var entry = _display[i];
                if (entry.Item == null) continue;
                bool searching = IsSearching(entry);
                if (searching)
                {
                    entry.WasSearching = true;
                }
                else if (entry.WasSearching)
                {
                    entry.WasSearching = false;
                    if (NeedsSearch(entry))
                    {
                        entry.Stopped = true;   // 玩家手动停止或失败，不自动重开
                        Debug.Log("[Gamesense] Cabinet: 抽屉提前停止，不再自动重启");
                    }
                }

                if (!entry.GridsShown && entry.Grids != null && _searcher.IsSearched(entry.Item))
                {
                    try
                    {
                        entry.Grids.Show(entry.Item, entry.Context, _inventoryController, _filterPanel, ItemUiContext.Instance);
                        entry.GridsShown = true;
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("[Gamesense] Cabinet: 显示抽屉网格失败：" + e);
                    }
                }

                UpdateHeading(entry, searching);
            }

            if (CanStartSearch())
            {
                Entry next = NextSearch();
                if (next != null)
                {
                    _queue.Remove(next);
                    StartSearch(next);
                }
            }
        }

        Entry NextSearch()
        {
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                var q = _queue[i];
                if (IsSearching(q) || !IsUnfinished(q)) _queue.RemoveAt(i);
            }
            if (_queue.Count > 0) return _queue[0];
            if (!CfgAuto || _chainStopped) return null;
            for (int i = 0; i < _searchOrder.Count; i++)
            {
                var e = _searchOrder[i];
                if (e == null || e.Item == null) continue;
                if (!e.Started && !e.Stopped && !IsSearching(e) && NeedsSearch(e)) return e;
            }
            return null;
        }

        bool CanStartSearch()
        {
            if (_searcher == null) return false;
            try
            {
                if (!_searcher.CanSearch || !_searcher.CanStartNewSearchOperation()) return false;
            }
            catch { return false; }
            Player player = LocalPlayer;
            if (player == null) return true;
            var hc = player.HealthController;
            return hc == null || hc.IsAlive;
        }

        void HeadingClicked(Entry entry)
        {
            if (_searcher == null || _panel == null || entry == null) return;
            try
            {
                if (IsSearching(entry))
                {
                    entry.Stopped = true;
                    _searcher.StopSearching(entry.Item.Id);
                }
                else if (_queue.Remove(entry))
                {
                    entry.Stopped = true;
                }
                else if (IsUnfinished(entry))
                {
                    entry.Stopped = false;
                    if (CanStartSearch()) StartSearch(entry);
                    else if (!_queue.Contains(entry)) _queue.Add(entry);
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] Cabinet: 点击抽屉标题失败：" + e);
            }
        }

        void StartSearch(Entry entry)
        {
            entry.Started = true;
            entry.WasSearching = true;
            try
            {
                _searcher.SearchContents(entry.Item);
                SlideOpen(entry);
            }
            catch (Exception e)
            {
                entry.Stopped = true;
                Debug.LogError("[Gamesense] Cabinet: 启动抽屉搜索失败：" + e);
            }
        }

        void SlideOpen(Entry entry)
        {
            if (!CfgSlide || entry.IsOpened || entry.Container == null) return;
            try
            {
                if (entry.Container.DoorState != EDoorState.Shut) return;
                Player player = LocalPlayer;
                if (player == null) return;
                entry.Container.SetUser(player);
                entry.Container.LockForInteraction();
                entry.Container.Interact(new InteractionResult(EInteractionType.Open));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] Cabinet: 滑开抽屉失败（不影响搜索）：" + e.Message);
            }
        }

        bool IsSearching(Entry entry)
        {
            if (_searcher == null || entry == null || entry.Item == null) return false;
            try
            {
                var ops = _searcher.SearchOperations;
                if (ops == null) return false;
                foreach (var op in ops)
                {
                    if (op != null && SameItem(op.Item, entry.Item)) return true;
                }
            }
            catch { }
            return false;
        }

        bool NeedsSearch(Entry entry)
        {
            if (_searcher == null || entry == null || entry.Item == null) return false;
            try
            {
                if (!_searcher.IsSearched(entry.Item)) return true;
                return CfgResume && _searcher.ContainsUnknownItems(entry.Item);
            }
            catch { return false; }
        }

        bool IsUnfinished(Entry entry)
        {
            if (_searcher == null || entry == null || entry.Item == null) return false;
            try
            {
                return !_searcher.IsSearched(entry.Item) || _searcher.ContainsUnknownItems(entry.Item);
            }
            catch { return false; }
        }

        int CountItems(SearchableItem item)
        {
            int n = 0;
            try
            {
                foreach (var _ in ItemExtensions.GetFirstLevelItems(item)) n++;
            }
            catch { }
            return n;
        }

        void UpdateHeading(Entry entry, bool searching)
        {
            if (entry.Heading == null) return;
            string label = L("DRAWER ", "抽屉 ") + (entry.DrawerIndex + 1)
                           + (entry.IsOpened ? " (" + L("OPENED", "已打开") + ")" : "");
            string state;
            Color color;
            if (searching)
            {
                state = L("SEARCHING", "搜索中");
                color = DrawerHeading.SearchingColor;
            }
            else if (_queue.Contains(entry))
            {
                state = L("QUEUED", "排队中");
                color = DrawerHeading.QueuedColor;
            }
            else if (!_searcher.IsSearched(entry.Item))
            {
                state = L("NOT SEARCHED", "未搜索");
                color = DrawerHeading.NotSearchedColor;
            }
            else if (_searcher.ContainsUnknownItems(entry.Item))
            {
                state = L("PARTLY SEARCHED", "部分搜索");
                color = DrawerHeading.PartlyColor;
            }
            else
            {
                int count = CountItems(entry.Item);
                if (count == 0)
                {
                    state = L("EMPTY", "空");
                    color = DrawerHeading.EmptyColor;
                }
                else
                {
                    state = count + L(" ITEMS", " 件物品");
                    color = DrawerHeading.FoundColor;
                }
            }
            entry.Heading.Set(label, state, color);
        }
    }

    // ------------------------------------------------------------------ 抽屉标题 UI

    public sealed class HeadingClick : MonoBehaviour, IPointerClickHandler
    {
        public Action Clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.button == PointerEventData.InputButton.Left && Clicked != null)
                Clicked();
        }
    }

    sealed class DrawerHeading
    {
        public static readonly Color LabelColor = new Color(0.77f, 0.76f, 0.70f);
        public static readonly Color SearchingColor = new Color(0.90f, 0.78f, 0.35f);
        public static readonly Color QueuedColor = new Color(0.75f, 0.70f, 0.50f);
        public static readonly Color NotSearchedColor = new Color(0.60f, 0.60f, 0.58f);
        public static readonly Color PartlyColor = new Color(0.90f, 0.55f, 0.25f);
        public static readonly Color EmptyColor = new Color(0.45f, 0.45f, 0.44f);
        public static readonly Color FoundColor = new Color(0.62f, 0.62f, 0.58f);

        public const float Height = 32f;

        public GameObject Root;
        RectTransform _bar;
        TextMeshProUGUI _label;
        TextMeshProUGUI _state;
        string _labelText;
        string _stateText;

        public static DrawerHeading Create(Transform parent, float width, bool highlighted, Action clicked)
        {
            GameObject root = NewRect("GS Cabinet Heading", parent, width, Height);
            var hc = root.AddComponent<HeadingClick>();
            hc.Clicked = clicked;

            RectTransform bar = GsUI.Rect(root.transform, "Bar");
            bar.anchorMin = Vector2.zero;
            bar.anchorMax = Vector2.one;
            bar.offsetMin = Vector2.zero;
            bar.offsetMax = Vector2.zero;

            Image background = GsUI.Img(bar, "Bg", new Color(1f, 1f, 1f, highlighted ? 0.13f : 0.06f));
            background.raycastTarget = true;

            TextMeshProUGUI label = GsUI.Txt(bar, "Label", "", 12f, LabelColor, TextAlignmentOptions.BottomLeft);
            var lr = label.rectTransform;
            lr.anchorMin = new Vector2(0f, 0.5f);
            lr.anchorMax = new Vector2(1f, 1f);
            lr.offsetMin = new Vector2(6f, 0f);
            lr.offsetMax = new Vector2(-6f, 0f);

            TextMeshProUGUI state = GsUI.Txt(bar, "State", "", 10f, NotSearchedColor, TextAlignmentOptions.TopLeft);
            var sr = state.rectTransform;
            sr.anchorMin = new Vector2(0f, 0f);
            sr.anchorMax = new Vector2(1f, 0.5f);
            sr.offsetMin = new Vector2(6f, 0f);
            sr.offsetMax = new Vector2(-6f, 0f);

            var heading = new DrawerHeading();
            heading.Root = root;
            heading._bar = bar;
            heading._label = label;
            heading._state = state;
            return heading;
        }

        public static GameObject CreateRow(Transform parent, float spacing)
        {
            RectTransform rt = GsUI.Rect(parent, "GS Cabinet Row");
            HorizontalLayoutGroup row = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = spacing;
            row.childAlignment = TextAnchor.UpperLeft;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;
            row.childForceExpandHeight = false;
            return rt.gameObject;
        }

        public static GameObject CreateColumn(Transform parent, float width, float gridHeight)
        {
            RectTransform rt = GsUI.Rect(parent, "GS Cabinet Drawer");
            VerticalLayoutGroup column = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            column.spacing = 2f;
            column.childAlignment = TextAnchor.UpperLeft;
            column.childControlWidth = true;
            column.childControlHeight = true;
            column.childForceExpandWidth = false;
            column.childForceExpandHeight = false;

            LayoutElement layout = rt.gameObject.AddComponent<LayoutElement>();
            layout.minWidth = width;
            layout.preferredWidth = width;
            layout.minHeight = Height + column.spacing + gridHeight;
            return rt.gameObject;
        }

        public void Set(string label, string state, Color stateColor)
        {
            if (label != _labelText)
            {
                _labelText = label;
                if (_label != null) _label.text = label;
            }
            if (state != _stateText)
            {
                _stateText = state;
                if (_state != null) _state.text = state ?? string.Empty;
            }
            if (_state != null) _state.color = stateColor;
        }

        public static GameObject CreateTitle(Transform parent, float width, string text)
        {
            GameObject root = NewRect("GS Cabinet Title", parent, width, 22f);
            // 之前这里是 GsUI.Txt(root.transform, ...)：文字节点没有铺满整行，默认居中锚点把
            // "文件柜 N" 画到了行中央，正好压在下方中间抽屉的标题上（截图里的叠字）。
            // 用 TxtIn 撑满标题行后，它就是正常的一行分组标题，不再和抽屉标题重叠。
            TextMeshProUGUI title = GsUI.TxtIn((RectTransform)root.transform, "Text", text, 13f, LabelColor,
                TextAlignmentOptions.BottomLeft, 4f, 0f, 4f, 2f);
            title.fontStyle = FontStyles.Bold;
            return root;
        }

        public static GameObject CreateScrollCatcher(Transform parent)
        {
            RectTransform rt = GsUI.Rect(parent, "GS Cabinet ScrollCatcher");
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            Image image = GsUI.Img(rt, "Hit", new Color(0f, 0f, 0f, 0f));
            image.raycastTarget = true;
            return rt.gameObject;
        }

        public static GameObject CreateSpacer(Transform parent, float height)
        {
            return NewRect("GS Cabinet Spacer", parent, 1f, height);
        }

        static GameObject NewRect(string name, Transform parent, float width, float height)
        {
            RectTransform rt = GsUI.Rect(parent, name);
            rt.sizeDelta = new Vector2(width, height);
            LayoutElement layout = rt.gameObject.AddComponent<LayoutElement>();
            layout.minHeight = height;
            layout.preferredHeight = height;
            layout.preferredWidth = width;
            return rt.gameObject;
        }
    }
}
#endif