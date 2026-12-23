// GsSearchEnh.cs — 杂项 · 搜索增强（2026-12-19 新建）
//
// 移植 LostMod「搜索增强」两块：
//   ① srCorpse 尸体自动搜索：打开别人尸体/容器的 InventoryScreen 时，按顺序把身上还没搜过的
//      SearchableItem（弹挂/口袋/背包）逐个交给 SearchController 搜索，一次只占一个搜索槽；
//      离开界面/手动取消/超时自动停。挂点：InventoryScreen.Show(InventoryController, CompoundItem) 后缀、
//      InventoryScreen.Close 前缀。
//   ② srCtx 搜索时右键菜单：搜索进行中（Player.SearchController.SearchOperations 非空）也能正常弹出
//      物品右键菜单（原版在搜东西时禁用右键菜单）。挂点：ItemUiContext.ShowContextMenu 前缀。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsSearchEnh
    {
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using Diz.Binding;
using EFT;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsSearchEnh
    {
        static bool CorpseOn => GsVars.B("srCorpse", false);
        static bool CtxOn => GsVars.B("srCtx", false);

        public static void Install(Harmony h)
        {
            if (h == null) return;
            int ok = 0;
            try
            {
                var show = typeof(InventoryScreen).GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .FirstOrDefault(m => m.Name == "Show" && m.GetParameters().Any(p => p.ParameterType == typeof(CompoundItem)));
                if (show != null)
                {
                    h.Patch(show, postfix: new HarmonyMethod(typeof(GsSearchEnh).GetMethod("InventoryScreenShowPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                    ok++;
                }
                else Debug.LogWarning("[Gamesense] 搜索增强：找不到 InventoryScreen.Show(CompoundItem)");
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 搜索增强 Show 补丁失败：" + e.Message); }
            try
            {
                var close = AccessTools.Method(typeof(InventoryScreen), "Close");
                if (close != null)
                {
                    h.Patch(close, prefix: new HarmonyMethod(typeof(GsSearchEnh).GetMethod("InventoryScreenClosePrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                    ok++;
                }
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 搜索增强 Close 补丁失败：" + e.Message); }
            try
            {
                var ctx = AccessTools.Method(typeof(ItemUiContext), "ShowContextMenu");
                if (ctx != null)
                {
                    h.Patch(ctx, prefix: new HarmonyMethod(typeof(GsSearchEnh).GetMethod("ShowContextMenuPrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                    ok++;
                }
                else Debug.LogWarning("[Gamesense] 搜索增强：找不到 ItemUiContext.ShowContextMenu");
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 搜索增强 右键菜单补丁失败：" + e.Message); }
            Debug.Log("[Gamesense] 搜索增强补丁已挂 " + ok + "/3");
        }

        // ================= ① 尸体自动搜索 =================
        static int _phase; // 0 空闲 1 正常 2 等槽位
        static List<SearchableItem> _pending;
        static List<SearchableItem> _started;
        static int _index;
        static float _waitDeadline;

        static void InventoryScreenShowPostfix(InventoryController controller, CompoundItem lootItem)
        {
            try
            {
                if (!CorpseOn) return;
                var eq = lootItem != null ? lootItem.TryCast<InventoryEquipment>() : null;
                if (eq == null) return;
                var pic = controller != null ? controller.TryCast<EFT.Player.PlayerInventoryController>() : null;
                var mine = pic != null && pic.Inventory != null ? pic.Inventory.Equipment : null;
                if (mine != null && mine.Pointer == eq.Pointer) return; // 自己的装备不搜
                StartChain(eq);
            }
            catch { }
        }

        static void InventoryScreenClosePrefix()
        {
            try { StopChain(); } catch { }
        }

        static void StopChain()
        {
            _phase = 0; _pending = null; _started = null; _index = 0;
        }

        static void StartChain(InventoryEquipment eq)
        {
            StopChain();
            try
            {
                if (!CorpseOn) return;
                var psc = ResolveSearchController();
                if (psc == null) return;
                var list = new List<SearchableItem>();
                foreach (var st in OrderedSlots())
                {
                    var slot = GetSlotSafe(eq, st);
                    if (slot == null) continue;
                    var ci = slot.ContainedItem;
                    if (ci == null) continue;
                    var si = ci.TryCast<SearchableItem>();
                    if (si != null && NeedsSearch(psc, si)) list.Add(si);
                }
                if (list.Count > 0)
                {
                    _pending = list; _started = new List<SearchableItem>(); _index = 0; _phase = 1;
                }
            }
            catch { StopChain(); }
        }

        public static void Tick(float dt)
        {
            if (_phase == 0) return;
            if (!CorpseOn) { StopChain(); return; }
            try
            {
                var psc = ResolveSearchController();
                if (psc == null || !psc.CanSearch) { StopChain(); return; }
                if (UserCancelled(psc, _started)) { StopChain(); return; }
                if (!psc.CanStartNewSearchOperation())
                {
                    if (_phase != 2) { _waitDeadline = Time.unscaledTime + 300f; _phase = 2; }
                    else if (Time.unscaledTime > _waitDeadline) StopChain();
                    return;
                }
                if (_phase == 2) _phase = 1;
                if (_pending == null || _index >= _pending.Count) { StopChain(); return; }
                var it = _pending[_index];
                if (it == null || it.CurrentAddress == null || !NeedsSearch(psc, it)) { Advance(); return; }
                try { psc.SearchContents(it); }
                catch { StopChain(); return; }
                _started.Add(it);
                Advance();
            }
            catch { StopChain(); }
        }

        static void Advance()
        {
            _index++;
            _phase = 1;
            if (_pending == null || _index >= _pending.Count) StopChain();
        }

        static bool UserCancelled(IPlayerSearchController psc, List<SearchableItem> started)
        {
            if (started == null) return false;
            for (int i = started.Count - 1; i >= 0; i--)
            {
                var it = started[i];
                if (it == null) { started.RemoveAt(i); continue; }
                if (!ContainsOperationFor(psc, it))
                {
                    if (!psc.IsSearched(it) || psc.ContainsUnknownItems(it)) return true;
                    started.RemoveAt(i);
                }
            }
            return false;
        }

        static bool ContainsOperationFor(IPlayerSearchController psc, SearchableItem item)
        {
            try
            {
                var ops = psc.SearchOperations;
                if (ops == null) return false;
                var en = ((Il2CppSystem.Collections.Generic.IEnumerable<SearchContentOperation>)ops).GetEnumerator();
                try
                {
                    while (en.MoveNext())
                    {
                        var cur = en.Current;
                        var si = cur != null ? cur.Item : null;
                        if (si != null && si.Pointer == item.Pointer) return true;
                    }
                }
                finally { en.Dispose(); }
            }
            catch { }
            return false;
        }

        static bool NeedsSearch(IPlayerSearchController psc, SearchableItem item)
        {
            try
            {
                if (psc.IsSearched(item)) return psc.ContainsUnknownItems(item);
                return true;
            }
            catch { return false; }
        }

        static IPlayerSearchController ResolveSearchController()
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return null;
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null) return null;
                var mp = gw.MainPlayer;
                if (mp == null) return null;
                return mp.SearchController;
            }
            catch { return null; }
        }

        // 搜索顺序：srOrder 0=弹挂→口袋→背包（默认） 1=背包→弹挂→口袋 2=口袋→背包→弹挂
        static EquipmentSlot[] OrderedSlots()
        {
            int idx = GsVars.I("srOrder", 0);
            if (idx == 1) return new[] { EquipmentSlot.Backpack, EquipmentSlot.TacticalVest, EquipmentSlot.Pockets };
            if (idx == 2) return new[] { EquipmentSlot.Pockets, EquipmentSlot.Backpack, EquipmentSlot.TacticalVest };
            return new[] { EquipmentSlot.TacticalVest, EquipmentSlot.Pockets, EquipmentSlot.Backpack };
        }

        static Slot GetSlotSafe(InventoryEquipment eq, EquipmentSlot st)
        {
            try { return eq != null ? eq.GetSlot(st) : null; }
            catch { return null; }
        }

        // ================= ② 搜索时右键菜单 =================
        static bool IsSearching(ItemUiContext ctx)
        {
            try
            {
                var ic = ctx._itemController;
                if (ic == null) return false;
                var sc = ic.SearchController;
                var psc = sc != null ? sc.TryCast<IPlayerSearchController>() : null;
                if (psc == null) return false;
                var ops = psc.SearchOperations;
                if (ops == null) return false;
                // 48982 里 SearchOperations 实际是 BindableList<SearchContentOperation>，
                // 它只实现了泛型 ICollection<T>，没有实现非泛型 Il2CppSystem.Collections.ICollection；
                // 之前 TryCast<ICollection> 永远得到 null，导致搜索中右键一直放行原版并弹「搜索时无法打开快捷菜单」。
                var bl = ops.TryCast<BindableList<SearchContentOperation>>();
                if (bl != null) return bl.Count > 0;
                var il = ops.TryCast<Il2CppSystem.Collections.IList>();
                if (il != null) return il.Count > 0;
                return false;
            }
            catch { return false; }
        }

        static bool ShowContextMenuPrefix(ItemUiContext __instance, ItemContext itemContext, Vector2 position)
        {
            if (!CtxOn) return true;
            try
            {
                if (__instance == null || itemContext == null || itemContext.Item == null) return true;
                if (!IsSearching(__instance)) return true;
                var inter = __instance.GetItemContextInteractions(itemContext);
                if (inter == null) return true;
                var names = __instance._contextMenuCustomNames;
                Il2CppSystem.Collections.Generic.IReadOnlyDictionary<EItemInfoButton, string> ro = null;
                try { if (names != null) ro = names.TryCast<Il2CppSystem.Collections.Generic.IReadOnlyDictionary<EItemInfoButton, string>>(); } catch { }
                __instance.ContextMenu.Show<EItemInfoButton>(position, inter, ro, itemContext.Item);
                return false;
            }
            catch { return true; }
        }
    }
}
#endif