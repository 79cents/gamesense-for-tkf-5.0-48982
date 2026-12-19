// GsRepairEnh.cs — 修理增强：右键武器/护甲直接列出全部修理方式与价格并一键修理
// 局内使用随身修理包本地修理（可选无视区域限制）；大厅/仓库走原版修理策略提交。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsRepairEnh
    {
        public static void Init() { }
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BepInEx;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Repairing;
using EFT.Trading;
using EFT.UI;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace Gamesense.UI
{
    public static class GsRepairEnh
    {
        static bool CfgOn => GsVars.B("rpOn", true);
        static bool CfgNoZone => GsVars.B("rpNoZone", true);
        static bool CfgRaid => GsVars.B("rpRaid", true);

        public static void Init() { }
        public static void Tick(float dt) { }

        static bool InRaid()
        {
            try { if (GsWorld.InRaid) return true; } catch { }
            try { return InGameStatus.InRaid; } catch { return false; }
        }

        public static void Install(object harmonyObj)
        {
            var h = harmonyObj as Harmony;
            if (h == null) return;
            try
            {
                MethodInfo target = null;
                foreach (var m in typeof(ItemUiContext).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                {
                    if (m.Name != "GetItemContextInteractions") continue;
                    var ps = m.GetParameters();
                    if (ps.Length >= 1 && ps[0].ParameterType == typeof(ItemContext)) { target = m; break; }
                }
                if (target == null)
                {
                    Debug.LogWarning("[Gamesense] 修理增强：找不到 ItemUiContext.GetItemContextInteractions");
                    return;
                }
                var post = new HarmonyMethod(typeof(GsRepairEnh).GetMethod(nameof(GetInteractionsPostfix), BindingFlags.Static | BindingFlags.NonPublic));
                h.Patch(target, postfix: post);
                Debug.Log("[Gamesense] 修理增强：补丁已挂载");
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 修理增强挂载失败：" + e.Message); }
        }

        static void GetInteractionsPostfix(ItemUiContext __instance, ItemContext __0, ref ContextInteractions<EItemInfoButton> __result)
        {
            try
            {
                if (!CfgOn || __instance == null || __0 == null || __result == null) return;
                Item item = __0.Item;
                if (item == null || !IsRepairable(item)) return;
                string view = __0.ViewType.ToString();
                if (view != "Inventory" && view != "ScavInventory") return;
                if (!InRaid() && !GsWorld.InRaid)
                {
                    // 大厅/仓库正常可用；背包内也允许（原版策略会自己校验）
                }
                var dict = __result._dynamicInteractions;
                if (dict == null) return;
                BuildAndInject(__instance, item, __result, dict);
            }
            catch (Exception e) { Debug.LogWarning("[Gamesense] 修理增强：注入菜单异常 " + e.Message); }
        }

        public static bool IsRepairable(Item item)
        {
            if (item == null) return false;
            try { if (item.GetItemComponent<RepairableComponent>() != null) return true; } catch { }
            try
            {
                ArmorHolderComponent ah;
                if (item.TryGetItemComponent<ArmorHolderComponent>(out ah) && ah != null && ah.ArmorPlates != null)
                {
                    foreach (var p in ah.ArmorPlates) if (p != null) return true;
                }
            }
            catch { }
            return false;
        }

        class StrategyPair
        {
            public IRepairStrategy Strategy;
            public Item Item;
        }

        static void BuildAndInject(ItemUiContext ui, Item item, ContextInteractions<EItemInfoButton> interactions, Il2CppSystem.Collections.Generic.Dictionary<string, DynamicContextInteraction> dict)
        {
            bool raid = InRaid();
            var session = ui.Session;
            if (session == null) return;
            RepairController rc = null;
            try
            {
                var iface = session.TryCast<IRepairController>();
                rc = iface != null ? iface.RepairController as RepairController : null;
            }
            catch { }
            if (rc == null) return;

            var pairs = new List<StrategyPair>();
            IRepairStrategy strategy;
            try
            {
                if (item.GetItemComponent<ArmorHolderComponent>() != null)
                    strategy = new ArmorRepairStrategy(item, rc);
                else
                    strategy = new DefaultRepairStrategy(item, rc);
            }
            catch { return; }
            if (strategy == null) return;
            pairs.Add(new StrategyPair { Strategy = strategy, Item = item });

            // 局内/允许时注入随身修理包
            if (raid && CfgRaid)
            {
                try
                {
                    InventoryController invController = ui._inventoryController;
                    Inventory inv = invController != null ? invController.Inventory : null;
                    if (inv == null) { var mp = MainPlayer(); if (mp != null) inv = mp.Inventory; }
                    if (inv != null)
                    {
                        var all = inv.GetPlayerItems((EPlayerItems)6);
                        if (all != null)
                        {
                            foreach (var it in all)
                            {
                                if (it == null) continue;
                                RepairKit kit = it.TryCast<RepairKit>();
                                if (kit == null || kit.RepairKitComponent == null || kit.RepairKitComponent.Resource <= 0.01f) continue;
                                if (!CfgNoZone && !kit.CanRepair(item)) continue;
                                if (strategy is DefaultRepairStrategy ds) ds.AddRepairKitToRepairers(kit);
                                if (strategy is ArmorRepairStrategy ars) ars.AddRepairKitToRepairers(kit);
                            }
                        }
                    }
                }
                catch (Exception e) { Debug.LogWarning("[Gamesense] 修理增强：注入修理包异常 " + e.Message); }
            }

            int rubles = raid ? 0 : GetPlayerRubles(ui);
            var seen = new HashSet<string>();
            List<IRepairer> repairers = new List<IRepairer>();
            try
            {
                foreach (var r in strategy.Repairers)
                {
                    if (r == null) continue;
                    string id = r.RepairerId ?? "";
                    if (!seen.Add(id)) continue;
                    repairers.Add(r);
                }
            }
            catch { }

            int added = 0;
            foreach (var repairer in repairers)
            {
                try
                {
                    if (repairer == null) continue;
                    var kitCol = repairer.TryCast<RepairKitsCollection>();
                    bool isKit = kitCol != null;
                    if (raid && !isKit) continue;
                    if (!raid && isKit && !CfgNoZone) continue;
                    strategy.CurrentRepairer = repairer;
                    bool can = false;
                    try { can = strategy.CanRepair(repairer, repairer.Targets); } catch { can = false; }
                    if (!can) continue;
                    float amount = 0f;
                    try { amount = strategy.HowMuchRepairScoresCanAccept(); } catch { }
                    if (amount <= 0.01f) continue;
                    double total = 0;
                    int cur = 0;
                    if (isKit)
                    {
                        try { total = strategy.GetRepairPrice(amount, kitCol); } catch { total = 0; }
                    }
                    else
                    {
                        try { cur = strategy.GetCurrencyPrice(amount); } catch { cur = 0; }
                    }
                    string name = "";
                    try { name = repairer.LocalizedName; } catch { }
                    if (string.IsNullOrEmpty(name)) name = isKit ? "修理包" : "商人";

                    string label;
                    if (isKit && total > 0.001)
                    {
                        float rp = 0f; try { rp = kitCol.GetRepairPoints(); } catch { }
                        string col = total > rp ? "#FF5555" : "#9BC3A0";
                        label = GsI18n.IsZh
                            ? "修理 · " + name + " <color=" + col + ">(" + Math.Round(total, 1).ToString(CultureInfo.InvariantCulture) + " RP)</color>"
                            : "Repair · " + name + " <color=" + col + ">(" + Math.Round(total, 1).ToString(CultureInfo.InvariantCulture) + " RP)</color>";
                    }
                    else if (cur > 0)
                    {
                        string col = cur > rubles && !raid ? "#FF5555" : "#9BC3A0";
                        label = GsI18n.IsZh
                            ? "修理 · " + name + " <color=" + col + ">(" + cur + " ₽)</color>"
                            : "Repair · " + name + " <color=" + col + ">(" + cur + " ₽)</color>";
                    }
                    else
                    {
                        label = (GsI18n.IsZh ? "修理 · " : "Repair · ") + name;
                    }

                    string key = "gs_repair_" + (repairer.RepairerId ?? added.ToString());
                    int suffix = 1;
                    string uniq = key;
                    while (dict.ContainsKey(uniq)) { suffix++; uniq = key + "_" + suffix; }

                    var capturedStrategy = strategy;
                    var capturedRepairer = repairer;
                    float capturedAmount = amount;
                    string rname = name;
                    bool capturedKit = isKit;
                    Item capturedItem = item;
                    System.Action act = () => DoRepair(capturedStrategy, capturedRepairer, capturedAmount, rname, capturedKit, capturedItem);
                    Il2CppSystem.Action native = act;
                    var entry = new DynamicContextInteraction(uniq, label, native, null, null, null);
                    dict[uniq] = entry;
                    added++;
                }
                catch (Exception e) { Debug.LogWarning("[Gamesense] 修理增强：生成条目异常 " + e.Message); }
            }
            if (added > 0) Debug.Log("[Gamesense] 修理增强：注入 " + added + " 个修理选项");
        }

        static Player MainPlayer()
        {
            try { return Singleton<GameWorld>.Instance != null ? Singleton<GameWorld>.Instance.MainPlayer : null; } catch { return null; }
        }

        static int GetPlayerRubles(ItemUiContext ui)
        {
            try
            {
                InventoryController ic = ui != null ? ui._inventoryController : null;
                Inventory inv = ic != null ? ic.Inventory : null;
                Stash stash = inv != null ? inv.Stash : null;
                if (stash == null) return 0;
                var list = new Il2CppSystem.Collections.Generic.List<Item>();
                foreach (var it in ItemExtensions.GetAllItems(stash)) if (it != null) list.Add(it);
                var sums = InventoryExtension.GetMoneySums(list);
                if (sums != null && sums.ContainsKey((ECurrencyType)0)) return sums[(ECurrencyType)0];
            }
            catch { }
            return 0;
        }

        static void DoRepair(IRepairStrategy strategy, IRepairer repairer, float amount, string name, bool isKit, Item targetItem)
        {
            try
            {
                if (strategy == null || repairer == null) return;
                if (InRaid() && CfgRaid)
                {
                    if (!isKit) return;
                    RepairInRaidLocal(strategy, repairer, amount, targetItem);
                    return;
                }
                strategy.CurrentRepairer = repairer;
                float amt = strategy.HowMuchRepairScoresCanAccept();
                if (amt <= 0.01f) return;
                strategy.RepairItem(amt, null);
                GsNotify.Toast(GsI18n.IsZh ? "已提交修理：" + name : "Repair requested: " + name, 2.2f);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 修理增强：执行修理异常 " + e.Message);
                try { GsNotify.Toast(GsI18n.IsZh ? "修理失败" : "Repair failed", 2f); } catch { }
            }
        }

        static void RepairInRaidLocal(IRepairStrategy strategy, IRepairer repairer, float amount, Item targetItem)
        {
            try
            {
                var kitCol = repairer.TryCast<RepairKitsCollection>();
                if (kitCol == null || kitCol._repairKits == null)
                {
                    GsNotify.Toast(GsI18n.IsZh ? "没有可用的修理包" : "No repair kit available", 2.2f);
                    return;
                }
                var kits = new List<RepairKit>();
                foreach (var k in kitCol._repairKits)
                    if (k != null && k.RepairKitComponent != null && k.RepairKitComponent.Resource > 0.01f) kits.Add(k);
                kits.Sort((a, b) => a.RepairKitComponent.Resource.CompareTo(b.RepairKitComponent.Resource));
                if (kits.Count == 0)
                {
                    GsNotify.Toast(GsI18n.IsZh ? "修理包点数不足" : "Repair kit is empty", 2.2f);
                    return;
                }
                // 目标物品：当前修理对象
                strategy.CurrentRepairer = repairer;
                Item target = targetItem;
                if (target == null) return;

                var comps = new List<RepairableComponent>();
                RepairableComponent rootComp = target.GetItemComponent<RepairableComponent>();
                if (rootComp != null) comps.Add(rootComp);
                else
                {
                    var child = new Il2CppSystem.Collections.Generic.List<RepairableComponent>();
                    ItemExtensions.GetItemComponentsInChildrenNonAlloc<RepairableComponent>(target, child, true);
                    foreach (var c in child) if (c != null) comps.Add(c);
                }
                int fixedCount = 0;
                float before = 0f, after = 0f;
                foreach (var comp in comps)
                {
                    Item compItem = comp.Item ?? target;
                    float missing = comp.MaxDurability - comp.Durability;
                    if (missing <= 0.01f) continue;
                    float avail = 0f;
                    foreach (var k in kits)
                        if (k.RepairKitComponent.Resource > 0.01f && (CfgNoZone || k.CanRepair(compItem)))
                            avail += k.RepairKitComponent.Resource;
                    if (avail <= 0.01f) continue;

                    IRepairStrategy st = strategy;
                    if (!ReferenceEquals(compItem, target))
                    {
                        var rc = GetRepairController();
                        if (rc != null) st = new DefaultRepairStrategy(compItem, rc);
                        else st = strategy;
                    }
                    st.CurrentRepairer = repairer;
                    float price = 0f;
                    try { price = (float)st.GetRepairPrice(missing, kitCol); } catch { price = missing; }
                    if (price <= 0.001f || float.IsNaN(price) || float.IsInfinity(price)) price = missing;
                    float repairAmt = missing;
                    if (price > avail) { repairAmt = missing * (avail / price); price = avail; }
                    if (repairAmt <= 0.01f) continue;
                    float loss = 0f;
                    try
                    {
                        Vector2 deg = st.GetDegradationValues(repairAmt);
                        float lo = Mathf.Max(0f, Mathf.Min(deg.x, deg.y));
                        float hi = Mathf.Max(lo, Mathf.Max(deg.x, deg.y));
                        loss = Mathf.Clamp(hi > lo ? UnityEngine.Random.Range(lo, hi) : lo, 0f, missing * 0.9f);
                    }
                    catch { loss = 0f; }
                    float oldDur = comp.Durability;
                    float oldMax = comp.MaxDurability;
                    float newMax = Mathf.Max(oldDur, oldMax - loss);
                    float newDur = Mathf.Min(newMax, oldDur + repairAmt);
                    comp.MaxDurability = newMax;
                    comp.Durability = newDur;
                    compItem.UpdateAttributes();
                    compItem.RaiseRefreshEvent(true, false);

                    float cost = price;
                    foreach (var k in kits)
                    {
                        if (cost <= 0.001f) break;
                        if (k.RepairKitComponent.Resource <= 0.001f) continue;
                        if (!CfgNoZone && !k.CanRepair(compItem)) continue;
                        float take = Mathf.Min(k.RepairKitComponent.Resource, cost);
                        k.RepairKitComponent.Resource = Mathf.Max(0f, k.RepairKitComponent.Resource - take);
                        cost -= take;
                        try { k.UpdateAttributes(); k.RaiseRefreshEvent(true, false); } catch { }
                    }
                    fixedCount++;
                    before += oldDur; after += newDur;
                }
                if (fixedCount > 0)
                    GsNotify.Toast((GsI18n.IsZh ? "修理完成：耐久 " : "Repaired: ") + before.ToString("0.0") + " → " + after.ToString("0.0"), 2.5f);
                else
                    GsNotify.Toast(GsI18n.IsZh ? "无需修理或修理包不足" : "Nothing repaired", 2.2f);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 修理增强：局内修理异常 " + e.Message);
            }
        }

        static RepairController GetRepairController()
        {
            try
            {
                var ui = ItemUiContext.Instance;
                var session = ui != null ? ui.Session : null;
                if (session == null) return null;
                var iface = session.TryCast<IRepairController>();
                return iface != null ? iface.RepairController as RepairController : null;
            }
            catch { return null; }
        }
    }
}
#endif