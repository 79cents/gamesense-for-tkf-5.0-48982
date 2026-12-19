// GsQuickDeposit.cs — 快速归仓 / 一键转移（仓库管理）
// 参考 LostMod：ContainersPanel.Show 后在弹挂/口袋/背包/安全箱的 ContainedGridsView 节点上直接挂按钮，
// 按钮跟容器视图同一个 Canvas 渲染，不会出现独立覆盖画布排序层级被游戏 UI 压住、或坐标换算偏移的问题。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsQuickDeposit
    {
        public static void Init() { }
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using Comfort.Common;
using Diz.LanguageExtensions;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsQuickDeposit
    {
        static bool CfgOn => GsVars.B("qdpOn", true);
        static bool CfgRig => GsVars.B("qdpRig", true);
        static bool CfgPockets => GsVars.B("qdpPockets", true);
        static bool CfgBackpack => GsVars.B("qdpBackpack", true);
        static bool CfgSec => GsVars.B("qdpSec", true);
        static bool CfgTransfer => GsVars.B("qdpTrans", true);

        static readonly List<RectTransform> _holders = new List<RectTransform>();
        static ContainersPanel _panel;
        static float _nextScan;
        static float _nextFind;
        static string _scanSig = "";

        public static void Init() { }

        public static void Tick(float dt)
        {
            try
            {
                if (!CfgOn)
                {
                    _panel = null;
                    if (_holders.Count > 0) { ClearButtons(); _scanSig = ""; }
                    return;
                }
                if (Time.unscaledTime >= _nextScan)
                {
                    _nextScan = Time.unscaledTime + 0.25f;
                    ScanPanels();
                }
            }
            catch { }
        }

        public static void Install(object harmonyObj)
        {
            var h = harmonyObj as Harmony;
            if (h == null) return;
            try
            {
                MethodInfo target = null;
                foreach (var m in typeof(ContainersPanel).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                {
                    if (m.Name != "Show") continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 6) { target = m; break; }
                }
                if (target == null) { Debug.LogWarning("[Gamesense] 快速归仓：找不到 ContainersPanel.Show"); return; }
                var post = new HarmonyMethod(typeof(GsQuickDeposit).GetMethod(nameof(ContainersPanelShowPostfix), BindingFlags.Static | BindingFlags.NonPublic));
                h.Patch(target, postfix: post);
                Debug.Log("[Gamesense] 快速归仓：补丁已挂载");
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 快速归仓挂载失败：" + e.Message); }
        }

        static void ContainersPanelShowPostfix(ContainersPanel __instance, bool inRaid)
        {
            try
            {
                _scanSig = "";
                _nextScan = 0f;
                _panel = inRaid ? null : __instance;
                if (!CfgOn || inRaid) { ClearButtons(); return; }
                // 藏身处/仓库的 ContextType 不一定是 0/2，不做过滤；只排除战局
                Rebuild(__instance);
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 快速归仓：注入按钮异常 " + e.Message); }
        }

        // 每 0.25s 兜底扫描：Show 后缀时机/面板复用时也能自动补上按钮
        static void ScanPanels()
        {
            if (!CfgOn) return;
            if (GsWorld.InRaid)
            {
                if (_holders.Count > 0) { ClearButtons(); _scanSig = ""; }
                return;
            }
            // 优先复用 ContainersPanel.Show 后缀记录的实例，藏身处关着仓库时不再每 0.25 秒全场景 FindObjectsOfType。
            var panel = _panel;
            if (panel != null && (panel.gameObject == null || !panel.gameObject.activeInHierarchy))
            {
                _panel = null;
                panel = null;
            }
            if (panel == null)
            {
                if (_holders.Count > 0) { ClearButtons(); _scanSig = ""; }
                // 兜底扫描只在仓库/背包界面打开时低频跑，避免藏身处挂机时反复扫全场景
                bool invOpen = false;
                try { var mp = GsWorld.MainPlayer; invOpen = mp != null && mp.IsInventoryOpened; } catch { }
                if (!invOpen || Time.unscaledTime < _nextFind) return;
                _nextFind = Time.unscaledTime + 1.5f;
                try
                {
                    var arr = UnityEngine.Object.FindObjectsOfType<ContainersPanel>(true);
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            var p = arr[i];
                            if (p != null && p.gameObject.activeInHierarchy && p._slotViews != null)
                            { panel = p; _panel = p; break; }
                        }
                    }
                }
                catch { }
                if (panel == null) return;
            }
            Rebuild(panel);
        }

        static bool HoldersAlive()
        {
            for (int i = 0; i < _holders.Count; i++)
            {
                var h = _holders[i];
                if (h != null && h.gameObject != null && h.gameObject.activeInHierarchy) return true;
            }
            return false;
        }

        static void Rebuild(ContainersPanel panel)
        {
            if (panel == null || panel._slotViews == null) return;
            string sig = BuildSig(panel);
            if (sig == _scanSig && _holders.Count > 0 && HoldersAlive()) return;
            ClearButtons();
            _scanSig = sig;
            Inject(panel, panel._slotViews, EquipmentSlot.TacticalVest, CfgRig);
            Inject(panel, panel._slotViews, EquipmentSlot.Pockets, CfgPockets);
            Inject(panel, panel._slotViews, EquipmentSlot.Backpack, CfgBackpack);
            Inject(panel, panel._slotViews, EquipmentSlot.SecuredContainer, CfgSec);
            Debug.Log("[Gamesense] 快速归仓：面板注入完成，按钮=" + _holders.Count);
        }

        static string BuildSig(ContainersPanel panel)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(((long)panel.Pointer).ToString());
            sb.Append(CfgRig ? '1' : '0'); sb.Append(CfgPockets ? '1' : '0');
            sb.Append(CfgBackpack ? '1' : '0'); sb.Append(CfgSec ? '1' : '0');
            sb.Append(CfgTransfer ? '1' : '0');
            AppendSlotSig(sb, panel._slotViews, EquipmentSlot.TacticalVest);
            AppendSlotSig(sb, panel._slotViews, EquipmentSlot.Pockets);
            AppendSlotSig(sb, panel._slotViews, EquipmentSlot.Backpack);
            AppendSlotSig(sb, panel._slotViews, EquipmentSlot.SecuredContainer);
            return sb.ToString();
        }

        static void AppendSlotSig(System.Text.StringBuilder sb, Il2CppSystem.Collections.Generic.Dictionary<EquipmentSlot, SlotView> map, EquipmentSlot slot)
        {
            try
            {
                SlotView sv;
                if (!map.TryGetValue(slot, out sv) || sv == null) { sb.Append("|x"); return; }
                var siv = ResolveSiv(null, sv);
                if (siv == null) { sb.Append("|s"); return; }
                var gv = siv._containedGridsView;
                sb.Append('|').Append(((long)siv.Pointer).ToString());
                sb.Append(':').Append(gv != null ? ((long)gv.Pointer).ToString() : "0");
                sb.Append(':').Append(siv._item != null ? ((long)siv._item.Pointer).ToString() : "0");
            }
            catch { sb.Append("|e"); }
        }

        static SearchableItemView ResolveSiv(ContainersPanel panel, SlotView sv)
        {
            if (sv == null) return null;
            try
            {
                var ssv = sv.TryCast<SearchableSlotView>();
                if (ssv != null && ssv._searchableItemView != null) return ssv._searchableItemView;
            }
            catch { }
            try
            {
                var child = sv.GetComponentInChildren<SearchableItemView>(true);
                if (child != null) return child;
            }
            catch { }
            try
            {
                var item = sv.Slot != null ? sv.Slot.ContainedItem : null;
                if (item == null || panel == null) return null;
                var views = panel.GetComponentsInChildren<SearchableItemView>(true);
                if (views != null)
                {
                    for (int i = 0; i < views.Length; i++)
                    {
                        var v = views[i];
                        if (v != null && v._item != null && SameItem(v._item, item)) return v;
                    }
                }
            }
            catch { }
            return null;
        }

        static void Inject(ContainersPanel panel, Il2CppSystem.Collections.Generic.Dictionary<EquipmentSlot, SlotView> map, EquipmentSlot slot, bool enabled)
        {
            if (!enabled) return;
            try
            {
                SlotView sv;
                if (!map.TryGetValue(slot, out sv) || sv == null) return;
                var siv = ResolveSiv(panel, sv);
                if (siv == null)
                {
                    Debug.LogWarning("[Gamesense] 快速归仓：" + slot + " 槽位未找到 SearchableItemView");
                    return;
                }
                var grids = siv._containedGridsView;
                if (grids == null) grids = siv.GetComponentInChildren<ContainedGridsView>(true);
                CompoundItem container = siv._item;
                if (container == null)
                {
                    try { container = sv.Slot != null ? sv.Slot.ContainedItem as CompoundItem : null; } catch { }
                }
                if (grids == null || container == null) return;
                CreateButtons(grids, container);
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 快速归仓：" + slot + " 异常 " + e.Message); }
        }

        static void ClearButtons()
        {
            for (int i = 0; i < _holders.Count; i++)
            {
                var h = _holders[i];
                if (h != null) { try { UnityEngine.Object.Destroy(h.gameObject); } catch { } }
            }
            _holders.Clear();
        }

        static void CreateButtons(ContainedGridsView gridsView, CompoundItem container)
        {
            try
            {
                if (gridsView == null) return;
                Transform parent = gridsView.transform;
                if (parent == null) return;

                // 清掉旧按钮（同容器切换/重开时可能残留同名节点）
                try
                {
                    var old = parent.Find("GsQuickButtons");
                    if (old != null) UnityEngine.Object.Destroy(old.gameObject);
                }
                catch { }

                float bw = 54f, bh = 24f, gap = 4f;
                float totalW = CfgTransfer ? (bw * 2f + gap) : bw;

                var holder = GsUI.Rect(parent, "GsQuickButtons");
                var le = holder.gameObject.AddComponent<LayoutElement>();
                le.ignoreLayout = true;
                // 跟 LostMod 一样直接挂在 ContainedGridsView 内，位置贴容器网格右上角上方
                holder.anchorMin = holder.anchorMax = new Vector2(1f, 1f);
                holder.pivot = new Vector2(1f, 0f);
                holder.sizeDelta = new Vector2(totalW, bh);
                holder.anchoredPosition = new Vector2(-4f, 4f);

                MakeBtn(holder, GsI18n.IsZh ? "归仓" : "Store", 0f, bw, bh, () => DepositAll(container));
                if (CfgTransfer)
                    MakeBtn(holder, GsI18n.IsZh ? "转移" : "To Stash", bw + gap, bw, bh, () => TransferAll(container));

                _holders.Add(holder);
                try
                {
                    var prt = parent as RectTransform;
                    Debug.Log("[Gamesense] 快速归仓：挂载 " + container.StringTemplateId + " -> " + parent.name
                              + " rect=" + (prt != null ? (prt.rect.width.ToString("0") + "x" + prt.rect.height.ToString("0")) : "?"));
                }
                catch { }
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 快速归仓：创建按钮异常 " + e.Message); }
        }

        static void MakeBtn(RectTransform parent, string text, float x, float w, float h, Action act)
        {
            var rt = GsUI.Rect(parent, "btn" + x);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = GsSprites.RoundRect(5);
            img.type = Image.Type.Sliced;
            img.color = new Color(0.16f, 0.40f, 0.66f, 0.96f);
            img.raycastTarget = true;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.25f, 1.25f, 1.25f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            btn.colors = cb;
            var t = GsUI.Txt(rt, "t", text, 12f, Color.white, TMPro.TextAlignmentOptions.Center);
            var trt = t.rectTransform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero; trt.offsetMax = Vector2.zero;
            t.raycastTarget = false;
            UnityAction ua = (Action)(() => { try { act(); } catch (Exception e) { Debug.LogWarning("[Gamesense] 快速归仓执行异常 " + e.Message); } });
            btn.onClick.AddListener(ua);
        }

        static bool SameItem(Item a, Item b)
        {
            try { return a != null && b != null && ((Il2CppObjectBase)a).Pointer == ((Il2CppObjectBase)b).Pointer; } catch { return false; }
        }

        static bool HasContents(CompoundItem compound)
        {
            try
            {
                foreach (var it in ItemExtensions.GetNotMergedItems(compound))
                    if (!SameItem(it, compound)) return true;
            }
            catch { }
            return false;
        }

        static List<Item> Collect(Item item)
        {
            var list = new List<Item>();
            try
            {
                foreach (var it in ItemExtensions.GetNotMergedItems(item)) if (it != null) list.Add(it);
            }
            catch { }
            return list;
        }

        static bool ExecuteMove(Item item, ItemAddress addr, InventoryController inv)
        {
            try
            {
                var res = ItemManipulator.Move(item, addr, inv, true);
                if (res == null || res.Failed) return false;
                if (!inv.CanExecute(res.Value)) return false;
                inv.RunNetworkTransaction(res.Value, null);
                return true;
            }
            catch { return false; }
        }

        static bool ExecuteMerge(Item item, Item target, InventoryController inv)
        {
            try
            {
                var res = ItemManipulator.Merge(item, target, inv, true);
                if (res == null || res.Failed) return false;
                if (!inv.CanExecute(res.Value)) return false;
                inv.RunNetworkTransaction(res.Value, null);
                return true;
            }
            catch { return false; }
        }

        static void TryPutInGrid(Item item, Grid grid, InventoryController inv)
        {
            // 优先并入同款堆叠
            try
            {
                foreach (var other in grid.Items)
                {
                    if (other == null || SameItem(other, item)) continue;
                    if (!string.Equals(other.StringTemplateId, item.StringTemplateId, StringComparison.Ordinal)) continue;
                    if (ExecuteMerge(item, other, inv)) return;
                }
            }
            catch { }
            try
            {
                ItemAddress addr;
                if (grid.TryFindLocationForItem(item, out addr) && addr != null)
                    ExecuteMove(item, addr, inv);
            }
            catch { }
        }

        static Grid ParentGrid(Item item)
        {
            try
            {
                var p = item.Parent;
                if (p == null) return null;
                return p.Container != null ? p.Container.TryCast<Grid>() : null;
            }
            catch { return null; }
        }

        static void DepositAll(CompoundItem container)
        {
            var ui = ItemUiContext.Instance;
            var inv = ui != null ? ui._inventoryController : null;
            if (container == null || inv == null || inv.Inventory == null) return;
            var stash = inv.Inventory.Stash;
            if (stash == null) return;

            var stashItems = Collect(stash);
            var items = Collect(container);
            items.Reverse();
            int moved = 0, failed = 0;

            foreach (var item in items)
            {
                if (item == null || SameItem(item, container)) continue;
                var ci = item as CompoundItem;
                if (ci != null && HasContents(ci)) continue;

                var grids = new List<Grid>();
                foreach (var si in stashItems)
                {
                    if (si == null || SameItem(si, item)) continue;
                    if (!string.Equals(si.StringTemplateId, item.StringTemplateId, StringComparison.Ordinal)) continue;
                    var g = ParentGrid(si);
                    if (g == null) continue;
                    CompoundItem parentItem = null;
                    try { parentItem = g.ParentItem; } catch { }
                    if (parentItem == null || SameItem(parentItem, stash)) continue;
                    if (parentItem is Weapon || parentItem is Magazine) continue;
                    bool dup = false;
                    for (int i = 0; i < grids.Count; i++) if (((Il2CppObjectBase)grids[i]).Pointer == ((Il2CppObjectBase)g).Pointer) { dup = true; break; }
                    if (!dup) grids.Add(g);
                }
                if (grids.Count == 0) { failed++; continue; }
                int before = CountItemsIn(container);
                for (int i = 0; i < grids.Count; i++)
                {
                    if (SameItem((Item)grids[i].ParentItem, container)) continue;
                    TryPutInGrid(item, grids[i], inv);
                    if (CountItemsIn(container) < before) break;
                }
                if (CountItemsIn(container) < before) moved++; else failed++;
            }
            GsNotify.Toast(GsI18n.IsZh ? "快速归仓：已归仓 " + moved + " 件" + (failed > 0 ? "，" + failed + " 件未放入" : "") : "Stored " + moved + " item(s)" + (failed > 0 ? ", " + failed + " skipped" : ""), 2.6f);
        }

        static void TransferAll(CompoundItem container)
        {
            var ui = ItemUiContext.Instance;
            var inv = ui != null ? ui._inventoryController : null;
            if (container == null || inv == null || inv.Inventory == null) return;
            var stash = inv.Inventory.Stash;
            if (stash == null) return;

            var stashGrids = new List<Grid>();
            try
            {
                var grid = stash.TryCast<Grid>();
                if (grid != null) stashGrids.Add(grid);
            }
            catch { }
            try
            {
                var ownerGrids = stash.Grids;
                if (ownerGrids != null)
                {
                    foreach (var g in ownerGrids)
                        if (g != null) stashGrids.Add(g);
                }
            }
            catch { }

            var items = Collect(container);
            items.Reverse();
            int moved = 0, failed = 0;
            foreach (var item in items)
            {
                if (item == null || SameItem(item, container)) continue;
                var ci = item as CompoundItem;
                if (ci != null && HasContents(ci)) continue;
                int before = CountItemsIn(container);
                foreach (var g in stashGrids)
                {
                    TryPutInGrid(item, g, inv);
                    if (CountItemsIn(container) < before) break;
                }
                if (CountItemsIn(container) < before) moved++; else failed++;
            }
            GsNotify.Toast(GsI18n.IsZh ? "一键转移：已移入仓库 " + moved + " 件" + (failed > 0 ? "，" + failed + " 件未放入" : "") : "Moved " + moved + " item(s) to stash" + (failed > 0 ? ", " + failed + " skipped" : ""), 2.6f);
        }

        static int CountItemsIn(Item container)
        {
            try
            {
                int n = 0;
                foreach (var it in ItemExtensions.GetNotMergedItems(container)) if (it != null) n++;
                return n;
            }
            catch { return 0; }
        }
    }
}
#endif