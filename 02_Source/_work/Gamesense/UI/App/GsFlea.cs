// GsFlea.cs — 跳蚤市场快捷出售（移植并适配 Katrin0522/SPT-FastInFleaSell + LostMod 快捷出售到 SPT 5.0 / 48982 IL2CPP）
//
// 保留的行为：
//   1. 右键仓库物品打开菜单时按住「右键快捷上架」键（默认 LeftShift）：把「新增报价 x/y」按钮改成「新增报价 价格RUB」，
//      此时点击该按钮直接按该价格上架，不再弹原版报价界面。
//   2. 右键仓库物品菜单额外注入两条快捷出售：
//      · 出售跳蚤：按当前市场平均价 - 1 RUB 自动定价，点击直接挂单（鼠标悬停时会预取价格，显示预计总价）；
//      · 出售商人：把根物品连同全部子物品（配件/弹匣内子弹/容器内容物/护甲板）作为整包出售；
//        逐件按手册价 × (100 - 商人首档收购系数) / 100 × 成色修正取最高商人价求和，无商人收购的零件用手册价兜底；
//        请求只发根物品 ID，服务端删根物品时会连子物品一起删除并按整包总价给钱。
//
// 菜单：杂项 → 跳蚤市场。配置键 flOn / flHold。
// 外部源码参考：D:\gamesense-beta\_ref\SPT-FastInFleaSell（MIT）、D:\gamesense-beta\_ref\LostMod_new（反编译参考）。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsFlea
    {
        public static void Init() { }
        public static void Tick(float dt) { }
        public static void Install(object harmony) { }
    }
}
#else

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Comfort.Common;
using Diz.Binding;
using EFT;
using EFT.Communications;
using EFT.HandBook;
using EFT.InventoryLogic;
using EFT.InventoryLogic.Operations;
using EFT.Trading;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Ragfair;
using EFT.UI.Screens;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using Il2CppCollections = Il2CppSystem.Collections.Generic;

namespace Gamesense.UI
{
    public static class GsFlea
    {
        public static bool Enabled => GsVars.B("flOn", true);

        // 跨帧缓存（对应原 Mod 的静态字段）
        internal static bool IsKeySellModeHold;
        internal static double LastCachePrice;
        internal static Item LastCacheItem;
        internal static string CachedOriginalText = "";
        internal static string CachedNewText = "";
        internal static TextMeshProUGUI CachedTextButton;
        internal static SimpleContextMenu MainContextMenu;

        static bool _bindsReady;

        public static void Init()
        {
            EnsureDefaultBinds();
        }

        /// <summary>把默认快捷键预置进 GsKeybinds（修饰键不在绑键捕获列表里，必须这里建）。</summary>
        static void EnsureDefaultBinds()
        {
            if (_bindsReady) return;
            _bindsReady = true;
            try
            {
                var list = GsKeybinds.Binds;
                // 旧版「悬停一键上架」已删除，清掉遗留绑定
                list.RemoveAll(b => b != null && b.FuncKey == "flPress");

                bool zh = GsI18n.IsZh;
                string name = zh ? "跳蚤：右键快捷上架（按住）" : "Flea: Quick Offer in Menu (Hold)";
                bool found = false;
                for (int i = 0; i < list.Count; i++)
                {
                    var b = list[i];
                    if (b == null || b.FuncKey != "flHold") continue;
                    b.FuncName = name;
                    b.Path = "Misc / Flea";
                    found = true;
                    break;
                }
                if (!found)
                {
                    list.Add(new KbBind
                    {
                        FuncKey = "flHold",
                        FuncName = name,
                        Path = "Misc / Flea",
                        Key = "LeftShift",
                        Code = KeyCode.LeftShift,
                        Hold = true,
                        Show = true,
                        NewVal = true,
                        Kind = RowKind.Act,
                        ValText = ""
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤默认快捷键初始化失败：" + e.Message);
            }
        }

        public static void Tick(float dt)
        {
            if (!Enabled)
            {
                // 关闭功能时把可能被改过的菜单文字还原，并清掉按键状态
                if (CachedTextButton != null && !string.IsNullOrEmpty(CachedOriginalText))
                {
                    try { CachedTextButton.text = CachedOriginalText.ToUpper(); } catch { }
                }
                CachedTextButton = null;
                CachedOriginalText = "";
                CachedNewText = "";
                LastCachePrice = 0.0;
                IsKeySellModeHold = false;
                return;
            }

            EnsureDefaultBinds();

            bool blocked = GsKeybinds.IsOpen || GsCtxMenu.IsOpen || GsSplash.IsPlaying;
            var wnd = GsWindow.Instance;
            if (wnd != null && wnd.Visible) blocked = true;
            if (blocked)
            {
                IsKeySellModeHold = false;
            }
            else
            {
                IsKeySellModeHold = KeyHeld("flHold");
            }

            // 对应原 Mod Update()：按住显示价格键时，把缓存的菜单按钮文字换成「新增报价 价格RUB」
            if (CachedTextButton != null)
            {
                if (FleaPlayer.FleaIsAvailable())
                {
                    if (IsKeySellModeHold && !string.IsNullOrEmpty(CachedNewText) && LastCachePrice > 0)
                    {
                        CachedTextButton.text = (CachedNewText + " " + FormatPrice(LastCachePrice) + "RUB").ToUpper();
                    }
                    else if (!string.IsNullOrEmpty(CachedOriginalText))
                    {
                        CachedTextButton.text = CachedOriginalText.ToUpper();
                    }
                }
            }
        }

        public static void Install(object harmonyObj)
        {
            FleaPatches.Apply(harmonyObj as Harmony);
        }

        internal static string FormatPrice(double p)
        {
            if (double.IsNaN(p) || double.IsInfinity(p)) return "0";
            return ((long)Math.Round(p)).ToString(CultureInfo.InvariantCulture);
        }

        internal static string FormatMoney(double p)
        {
            if (double.IsNaN(p) || double.IsInfinity(p) || p < 0) p = 0;
            return ((long)Math.Round(p)).ToString("#,0", CultureInfo.InvariantCulture);
        }

        internal static bool SameItem(Item a, Item b)
        {
            if (a == null || b == null) return a == null && b == null;
            try
            {
                if (ReferenceEquals(a, b)) return true;
                if (a.Pointer == b.Pointer) return true;
                return !string.IsNullOrEmpty(a.Id) && a.Id == b.Id;
            }
            catch { return false; }
        }

        internal static bool KeyHeld(string funcKey)
        {
            var list = GsKeybinds.Binds;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b == null || b.FuncKey != funcKey) continue;
                KeyCode kc = b.Code != KeyCode.None ? b.Code : GsHotkeys.ParseKey(b.Key);
                if (kc == KeyCode.None) continue;
                if (kc >= KeyCode.Mouse0 && kc <= KeyCode.Mouse6)
                {
                    if (Input.GetMouseButton(kc - KeyCode.Mouse0)) return true;
                }
                else if (Input.GetKey(kc)) return true;
            }
            return false;
        }
    }

    internal static class FleaPlayer
    {
        public static IEftSession Session
        {
            get
            {
                try
                {
                    var app = Singleton<ClientApplication<IEftSession>>.Instance;
                    return app != null ? app.Session : null;
                }
                catch { return null; }
            }
        }

        public static bool HasRaidStarted()
        {
            try
            {
                var game = Singleton<AbstractGame>.Instance;
                return game != null && game.InRaid;
            }
            catch { return false; }
        }

        public static bool FleaIsAvailable()
        {
            try
            {
                var s = Session;
                if (s == null) return false;
                var rag = s.RagFair;
                return rag != null && rag.Available;
            }
            catch { return false; }
        }

        public static bool IsExamined(Item item)
        {
            try
            {
                var s = Session;
                if (s == null || item == null || s.Profile == null) return false;
                return s.Profile.Examined(item);
            }
            catch { return false; }
        }

        public static bool CanBeSelectedAtRagfair(Item item)
        {
            if (!CanQuickSell(item)) return false;
            try
            {
                var owner = item.Owner;
                var itemController = owner != null ? owner.TryCast<ItemController>() : null;
                if (itemController == null) return false;

                var s = Session;
                var rag = s != null ? s.RagFair : null;
                if (rag == null || !rag.Available) return false;
                if (rag.MyOffersCount >= rag.MaxOffersCount) return false;
                if (item.PinLockState != EItemPinLockState.Free) return false;

                string err;
                return rag.CanBeSelectedAtRagfair(item, itemController, out err);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤上架资格判断失败：" + e.Message);
                return false;
            }
        }

        public static bool CanQuickSell(Item item)
        {
            if (item == null) return false;
            if (IsTextInputFocused()) return false;
            if (IsPostRaidScavTransferOpen()) return false;
            try
            {
                if (!IsExamined(item)) return false;
                if (item.PinLockState != EItemPinLockState.Free) return false;

                var s = Session;
                if (s == null || s.Profile == null || s.Profile.Inventory == null) return false;
                var items = s.Profile.Inventory.GetPlayerItems(EPlayerItems.All);
                if (items == null) return false;
                foreach (var it in items)
                {
                    if (it == null) continue;
                    if (GsFlea.SameItem(it, item)) return true;
                }
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤仓库物品判断失败：" + e.Message);
                return false;
            }
        }

        
        public static bool IsTextInputFocused()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null) return false;
                var go = es.currentSelectedGameObject;
                if (go == null) return false;

                var tmp = go.GetComponentInParent<TMP_InputField>();
                if (tmp != null && tmp.isActiveAndEnabled && tmp.isFocused) return true;

                var ui = go.GetComponentInParent<UnityEngine.UI.InputField>();
                if (ui != null && ui.isActiveAndEnabled && ui.isFocused) return true;
            }
            catch { }
            return false;
        }

        public static bool IsPostRaidScavTransferOpen()
        {
            try
            {
                var mgr = EftScreenManager.Instance;
                if (mgr == null) return false;
                var ctrl = mgr.CurrentBaseScreenController;
                if (ctrl == null) return false;
                return ctrl.ScreenType == EEftScreenType.ScavInventory;
            }
            catch { return false; }
        }

        /// <summary>对应 LostMod SearchGate：物品还在被搜索时不要注入出售菜单。</summary>
        public static bool IsSearching(ItemUiContext ctx)
        {
            try
            {
                var itemController = ctx != null ? ctx._itemController : null;
                if (itemController == null) return false;
                var searchController = itemController.SearchController;
                if (searchController == null) return false;
                var playerSearch = searchController.TryCast<IPlayerSearchController>();
                if (playerSearch == null) return false;
                var ops = playerSearch.SearchOperations;
                if (ops == null) return false;

                var list = ops.TryCast<BindableList<SearchContentOperation>>();
                if (list != null) return list.Count > 0;
                var ilist = ops.TryCast<Il2CppSystem.Collections.IList>();
                if (ilist != null) return ilist.Count > 0;
                return false;
            }
            catch { return false; }
        }

            }

    /// <summary>跳蚤价格短缓存：悬停/右键时预取，菜单打开即可显示「出售跳蚤 预计 ₽xxx」。</summary>
    internal static class FleaPriceCache
    {
        class Entry
        {
            public double Price;
            public long StampMs;
        }

        const long TtlMs = 20000;
        static readonly Dictionary<string, Entry> Cache = new Dictionary<string, Entry>();
        static readonly HashSet<string> Pending = new HashSet<string>();
        static readonly object Gate = new object();

        public static bool TryGet(Item item, out double price)
        {
            price = 0.0;
            string tpl = FleaUtils.GetTemplateId(item);
            if (!FleaUtils.IsMongoId(tpl)) return false;
            lock (Gate)
            {
                Entry e;
                if (!Cache.TryGetValue(tpl, out e) || e == null) return false;
                if (Environment.TickCount64 - e.StampMs > TtlMs) return false;
                if (e.Price <= 0) return false;
                price = e.Price;
                return true;
            }
        }

        public static void Store(string tpl, double price)
        {
            if (!FleaUtils.IsMongoId(tpl) || price <= 0 || double.IsNaN(price) || double.IsInfinity(price)) return;
            lock (Gate)
            {
                Cache[tpl] = new Entry { Price = price, StampMs = Environment.TickCount64 };
            }
        }

        public static void Invalidate(Item item)
        {
            string tpl = FleaUtils.GetTemplateId(item);
            if (!FleaUtils.IsMongoId(tpl)) return;
            lock (Gate)
            {
                Cache.Remove(tpl);
            }
        }

        public static void Prefetch(Item item)
        {
            if (!GsFlea.Enabled || item == null) return;
            string tpl = FleaUtils.GetTemplateId(item);
            if (!FleaUtils.IsMongoId(tpl)) return;

            double ignored;
            if (TryGet(item, out ignored)) return;

            lock (Gate)
            {
                if (Pending.Contains(tpl)) return;
                Pending.Add(tpl);
            }
            FleaUtils.TryGetPrice(item, _ =>
            {
                lock (Gate)
                {
                    Pending.Remove(tpl);
                }
            });
        }
    }

    internal static class FleaUtils
    {
        const string RoubleTpl = "5449016a4bdc2d6f028b456f";
        static readonly List<object> KeepCallbacks = new List<object>(64);
        static readonly List<PendingOffer> PendingOffers = new List<PendingOffer>();

        class PendingOffer
        {
            public Item Item;
            public ItemAddress Address;
            public ItemController Controller;
        }

        internal static string GetTemplateId(Item item)
        {
            if (item == null) return null;
            string templateId = null;
            try { templateId = item.TemplateId.ToString(); } catch { }
            if (string.IsNullOrEmpty(templateId))
            {
                try { templateId = item.StringTemplateId; } catch { }
            }
            return templateId;
        }

        internal static bool IsMongoId(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 24) return false;
            for (int i = 0; i < s.Length; i++)
                if (!Uri.IsHexDigit(s[i])) return false;
            return true;
        }

        /// <summary>固定自动定价：市场平均价 - 1 RUB。</summary>
        public static void TryGetPrice(Item item, Action<double> callback)
        {
            if (callback == null) return;
            var session = FleaPlayer.Session;
            if (session == null || item == null) { callback(0.0); return; }

            string templateId = GetTemplateId(item);
            if (!IsMongoId(templateId)) { callback(0.0); return; }

            try
            {
                System.Action<Result<ItemMarketPrices>> cb = result =>
                {
                    double price = 0.0;
                    try
                    {
                        if (result != null && result.Succeed && result.Value != null)
                        {
                            var prices = result.Value;
                            float pmin = prices.min;
                            float pavg = prices.avg;
                            float pmax = prices.max;
                            if (!float.IsNaN(pmin) && !float.IsInfinity(pmin)
                                && !float.IsNaN(pavg) && !float.IsInfinity(pavg)
                                && !float.IsNaN(pmax) && !float.IsInfinity(pmax)
                                && pavg > 0)
                            {
                                // 缓存保持模板均价（按模板共享），成色修正由调用方用实际物品单独计算
                                price = Math.Round((double)pavg);
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[Gamesense] 跳蚤价格回调异常：" + e);
                        price = 0.0;
                    }
                    FleaPriceCache.Store(templateId, price);
                    try { callback(price); }
                    catch (Exception e) { Debug.LogWarning("[Gamesense] 跳蚤价格回调处理异常：" + e); }
                };

                Callback<ItemMarketPrices> nativeCb = cb;
                KeepCallbacks.Add(nativeCb);
                if (KeepCallbacks.Count > 64) KeepCallbacks.RemoveAt(0);

                session.GetMarketPrices(templateId, nativeCb);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤市场价格查询失败：" + e);
                callback(0.0);
            }
        }

        /// <summary>按物品成色（耐久/护甲板/医疗包/食物/钥匙次数等）修正跳蚤模板均价，最低 1 RUB。</summary>
        public static double ApplyQuality(Item item, double rawAvgPrice)
        {
            if (double.IsNaN(rawAvgPrice) || double.IsInfinity(rawAvgPrice) || rawAvgPrice <= 0.0) return 0.0;
            double quality = 1.0;
            try { quality = TraderPricing.QualityModifier(item); } catch { quality = 1.0; }
            if (double.IsNaN(quality) || double.IsInfinity(quality) || quality <= 0.0 || quality > 1.0)
                quality = 1.0;
            double price = Math.Round(rawAvgPrice * quality);
            if (price < 1.0) price = 1.0;
            return price;
        }

        public static void TryAddOfferToFlea(Item item, double adjustedPrice)
        {
            TryAddOfferToFlea(item, adjustedPrice, null);
        }

        public static void TryAddOfferToFlea(Item item, double adjustedPrice, Action<bool> callback)
        {
            if (item == null)
            {
                if (callback != null) callback(false);
                return;
            }

            PendingOffer pending = null;
            bool finished = false;
            try
            {
                var owner = item.Owner;
                var itemController = owner != null ? owner.TryCast<ItemController>() : null;
                if (itemController == null)
                {
                    if (callback != null) callback(false);
                    return;
                }

                var parent = item.Parent;
                var session = FleaPlayer.Session;
                var rag = session != null ? session.RagFair : null;
                if (parent == null || rag == null)
                {
                    if (callback != null) callback(false);
                    return;
                }

                int stackCount = Math.Max(1, item.StackObjectsCount);

                // 发送客户端算好的手续费给服务端（对应原 Mod 的 /client/ragfair/offerfees）；
                // 手续费计算失败时不上报 0 税，让服务端按自己的公式计算。
                try
                {
                    double tax = PriceCalculator.CalculateTaxPrice(item, stackCount, adjustedPrice, true);
                    int fee = Mathf.CeilToInt((float)tax);
                    if (!double.IsNaN(tax) && !double.IsInfinity(tax) && fee >= 0)
                        PutOfferFee(item, stackCount, fee);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Gamesense] 跳蚤手续费计算失败（改由服务端计算）：" + e.Message);
                }

                var dataOffer = new BarterTemplate
                {
                    count = adjustedPrice,
                    _tpl = RoubleTpl
                };

                parent.RaiseRemoveEvent(item, CommandStatus.Begin, itemController);

                pending = new PendingOffer { Item = item, Address = parent, Controller = itemController };
                PendingOffers.Add(pending);

                System.Action onDone = () =>
                {
                    if (finished) return;
                    bool ok = false;
                    try
                    {
                        finished = true;
                        PendingOffers.Remove(pending);
                        bool sameAddress = false;
                        try
                        {
                            var current = pending.Item != null ? pending.Item.CurrentAddress : null;
                            sameAddress = current != null && pending.Address != null && pending.Address.Equals(current);
                        }
                        catch { }
                        ok = !sameAddress;
                        try
                        {
                            pending.Address.RaiseRemoveEvent(pending.Item,
                                sameAddress ? CommandStatus.Failed : CommandStatus.Succeed, pending.Controller);
                        }
                        catch (Exception e)
                        {
                            Debug.LogWarning("[Gamesense] 跳蚤上架移除事件回执异常：" + e);
                        }

                        if (ok)
                        {
                            NotificationManager.DisplayMessageNotification(
                                FleaText.OfferAdded(adjustedPrice, stackCount),
                                ENotificationDurationType.Default,
                                ENotificationIconType.EntryPoint);
                        }
                        else
                        {
                            NotificationManager.DisplayWarningNotification(
                                FleaText.OfferRejected,
                                ENotificationDurationType.Long);
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[Gamesense] 跳蚤上架回调异常：" + e);
                    }
                    finally
                    {
                        try { if (callback != null) callback(ok); } catch { }
                    }
                };

                Il2CppSystem.Action nativeDone = onDone;
                KeepCallbacks.Add(nativeDone);
                if (KeepCallbacks.Count > 64) KeepCallbacks.RemoveAt(0);

                var ids = new Il2CppStringArray(new[] { item.Id });
                var offers = new Il2CppReferenceArray<BarterTemplate>(new[] { dataOffer });
                rag.AddOffer(false, ids, offers, nativeDone);
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 跳蚤快速上架失败：" + e);
                if (!finished)
                {
                    finished = true;
                    if (pending != null)
                    {
                        try { PendingOffers.Remove(pending); } catch { }
                        try
                        {
                            if (pending.Item != null && pending.Address != null)
                                pending.Address.RaiseRemoveEvent(pending.Item, CommandStatus.Failed, pending.Controller);
                        }
                        catch { }
                    }
                    try { NotificationManager.DisplayWarningNotification(FleaText.ErrorAddOffer, ENotificationDurationType.Long); } catch { }
                    if (callback != null) callback(false);
                }
            }
        }

        /// <summary>把物品直接出售给指定商人（纯客户端：价格由 TraderPricing 用本地手册数据计算）。</summary>
        public static void TrySellToTrader(Item item, Trader trader, string traderName, double totalRouble, int itemCount = 1, Action<bool> callback = null)
        {
            try
            {
                if (item == null || trader == null)
                {
                    if (callback != null) callback(false);
                    return;
                }
                if (double.IsNaN(totalRouble) || double.IsInfinity(totalRouble) || totalRouble <= 0.0)
                {
                    if (callback != null) callback(false);
                    return;
                }
                int total = Math.Max(1, (int)Math.Round(totalRouble));
                ITradingSession trading = trader._trading;
                if (trading == null)
                {
                    var s = FleaPlayer.Session;
                    trading = s != null ? s as ITradingSession : null;
                }
                if (trading == null)
                {
                    NotificationManager.DisplayWarningNotification(FleaText.TraderSessionUnavailable, ENotificationDurationType.Long);
                    if (callback != null) callback(false);
                    return;
                }

                int count = Math.Max(1, item.StackObjectsCount);
                var references = new Il2CppReferenceArray<TradingItemReference>(new[]
                {
                    new TradingItemReference { Item = item, Count = count }
                });

                string name = string.IsNullOrEmpty(traderName) ? "?" : traderName;
                Action<IResult> handler = result =>
                {
                    bool ok = false;
                    try
                    {
                        ok = result != null && result.Succeed;
                        if (ok)
                        {
                            NotificationManager.DisplayMessageNotification(
                                FleaText.SoldToTrader(name, total, itemCount),
                                ENotificationDurationType.Default,
                                ENotificationIconType.EntryPoint);
                        }
                        else
                        {
                            string err = result != null ? result.Error : null;
                            Debug.LogWarning("[Gamesense] 商人出售失败：" + (err ?? "结果为空"));
                            NotificationManager.DisplayWarningNotification(FleaText.TraderSellFailed, ENotificationDurationType.Long);
                        }
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning("[Gamesense] 商人出售回执处理异常：" + e.Message);
                    }
                    try { if (callback != null) callback(ok); } catch { }
                };
                Callback nativeCb = handler;
                KeepCallbacks.Add(nativeCb);
                if (KeepCallbacks.Count > 64) KeepCallbacks.RemoveAt(0);

                trading.ConfirmSell(trader.Id, references, total, nativeCb);
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 商人快捷出售失败：" + e);
                NotificationManager.DisplayWarningNotification(FleaText.TraderSellFailed, ENotificationDurationType.Long);
                if (callback != null) callback(false);
            }
        }

        static void PutOfferFee(Item item, int count, int fee)
        {
            try
            {
                string id = item.Id ?? "";
                string tpl = GetTemplateId(item);
                if (string.IsNullOrEmpty(tpl)) tpl = "";
                string json = "{\"id\":" + JsonString(id)
                              + ",\"tpl\":" + JsonString(tpl)
                              + ",\"count\":" + count.ToString(CultureInfo.InvariantCulture)
                              + ",\"fee\":" + fee.ToString(CultureInfo.InvariantCulture) + "}";
                RequestBridge.PutJson("/client/ragfair/offerfees", json);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤手续费上报失败（不影响上架，服务端会自行计算）：" + e.Message);
            }
        }

        static string JsonString(string s)
        {
            if (s == null) return "\"\"";
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }

    /// <summary>
    /// 纯客户端商人收购价计算，口径对齐 LostMod.Server/TraderQuoteService：
    /// 手册价 × (100 - 首档 LoyaltyLevels[0].SellToTraderPriceCoef) / 100（结果四舍五入），
    /// 仅考虑 Available/Unlocked/未 Disabled 且 BuysItems 匹配的商人，取最高价，再乘物品成色修正和堆叠数量。
    /// 注意：BuysItems.Categories 匹配的是物品模板继承链（Item.Template.Parent，如 Ammo 基类），
    /// 不是 Handbook 的分类树（Handbook.ParentId），两者 ID 体系不同。
    /// </summary>
    internal static class TraderPricing
    {
        internal sealed class Quote
        {
            public Trader Trader;
            public string TraderName;
            public double UnitRouble;
            public double TotalRouble;
            public int StackCount;
            public int ItemCount = 1;
            public int UnpricedCount;
        }

        struct BhNode
        {
            public double Price;
        }

        static readonly object Gate = new object();
        static IntPtr _handbookPtr;
        static long _builtMs;
        static Dictionary<string, BhNode> _index;
        static string _lastMissKey;

        static bool EnsureIndex(Handbook handbook)
        {
            if (handbook == null) return false;
            IntPtr ptr = IntPtr.Zero;
            try { ptr = handbook.Pointer; } catch { }
            long now = Environment.TickCount64;
            lock (Gate)
            {
                if (_index != null && _handbookPtr == ptr && now - _builtMs < 60000) return true;
            }

            var idx = new Dictionary<string, BhNode>(6144);
            try
            {
                AddHandbookArray(idx, handbook.Items);
                AddHandbookArray(idx, handbook.Categories);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 商人报价读取手册数据失败：" + e.Message);
                return false;
            }
            if (idx.Count == 0)
            {
                lock (Gate)
                {
                    _index = idx;
                    _handbookPtr = ptr;
                    _builtMs = now;
                }
                DiagOnce("empty_handbook", "手册索引为空（handbook 无效或未加载）");
                return false;
            }
            lock (Gate)
            {
                _index = idx;
                _handbookPtr = ptr;
                _builtMs = now;
            }
            return true;
        }

        static void AddHandbookArray(Dictionary<string, BhNode> idx, Il2CppReferenceArray<HandbookData> arr)
        {
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                HandbookData hd = null;
                try { hd = arr[i]; } catch { }
                if (hd == null) continue;
                string id = null;
                double price = 0.0;
                try { id = hd.Id; } catch { }
                if (string.IsNullOrEmpty(id)) continue;
                try { price = hd.Price; } catch { }
                idx[id] = new BhNode { Price = price };
            }
        }

        static bool MatchesEntities(GlobalConfiguration.TraderSettings.HandbookEntities entities, string tpl, HashSet<string> chain)
        {
            if (entities == null) return false;
            try
            {
                var items = entities.Items;
                if (items != null)
                {
                    foreach (var id in items)
                    {
                        string s = null;
                        try { s = id.ToString(); } catch { }
                        if (!string.IsNullOrEmpty(s) && s == tpl) return true;
                    }
                }
            }
            catch { }
            try
            {
                var cats = entities.Categories;
                if (cats != null && chain != null && chain.Count > 0)
                {
                    foreach (var id in cats)
                    {
                        string s = null;
                        try { s = id.ToString(); } catch { }
                        if (!string.IsNullOrEmpty(s) && chain.Contains(s)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static void DiagOnce(string key, string msg)
        {
            try
            {
                if (_lastMissKey == key) return;
                _lastMissKey = key;
                Debug.LogWarning("[Gamesense] 商人报价未命中(" + key + ")：" + msg);
            }
            catch { }
        }

        /// <summary>取物品模板继承链（items.json 的 _parent 链，经由 Item.Template.Parent 逐级上溯）。</summary>
        static HashSet<string> GetTemplateChain(Item item, string tpl)
        {
            var chain = new HashSet<string>();
            if (!string.IsNullOrEmpty(tpl)) chain.Add(tpl);
            try
            {
                ItemTemplate t = item != null ? item.Template : null;
                int guard = 0;
                while (t != null && guard++ < 48)
                {
                    string id = null;
                    try { id = t.StringId; } catch { }
                    if (string.IsNullOrEmpty(id))
                    {
                        try { id = t._id.ToString(); } catch { }
                    }
                    if (!string.IsNullOrEmpty(id))
                    {
                        // 首个模板就是物品自身（与 tpl 相同），重复也不能中断，必须继续向父类上溯
                        chain.Add(id);
                    }
                    ItemTemplate parent = null;
                    try { parent = t.Parent; } catch { }
                    if (parent == null) break;
                    try { if (parent.Pointer == t.Pointer) break; } catch { }
                    t = parent;
                }
            }
            catch (Exception e)
            {
                try { Debug.LogWarning("[Gamesense] 读取物品模板链失败：" + e.Message); } catch { }
            }
            return chain;
        }

        public static bool TryGetBest(Item item, Handbook handbook, out Quote quote)
        {
            quote = null;
            if (item == null) return false;
            if (handbook == null)
            {
                string rootTpl = FleaUtils.GetTemplateId(item);
                DiagOnce("no_handbook_" + rootTpl, "ItemUiContext.Handbook 为 null");
                return false;
            }
            if (!EnsureIndex(handbook)) return false;

            // 收集根物品 + 全部子物品（配件、弹匣内子弹、容器内容物、护甲板等），按实例 ID 去重
            const int MaxTreeItems = 2000;
            var items = new List<Item>(8);
            var seen = new HashSet<string>();
            items.Add(item);
            string rootKey = ItemKey(item);
            if (!string.IsNullOrEmpty(rootKey)) seen.Add(rootKey);

            try
            {
                foreach (var child in ItemExtensions.GetAllItems(item))
                {
                    if (child == null) continue;
                    string key = ItemKey(child);
                    if (!string.IsNullOrEmpty(key) && !seen.Add(key)) continue;
                    if (items.Count >= MaxTreeItems)
                    {
                        Debug.LogWarning("[Gamesense] 整包估价物品数量超过上限 " + MaxTreeItems + "，已取消快速出售");
                        return false;
                    }
                    items.Add(child);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 读取整包物品树失败，已取消快速出售：" + e.Message);
                return false;
            }

            double total = 0.0;
            Quote rootQuote = null;
            Quote fallbackQuote = null;
            int unpriced = 0;

            for (int i = 0; i < items.Count; i++)
            {
                Quote one;
                if (TryQuoteSingle(items[i], handbook, out one, i > 0) && one != null && one.TotalRouble > 0.0)
                {
                    total += one.TotalRouble;
                    if (i == 0) rootQuote = one;
                    if (fallbackQuote == null || one.TotalRouble > fallbackQuote.TotalRouble) fallbackQuote = one;
                }
                else
                {
                    // 没有商人收购的零件（如货币/特殊物品）：有手册价按手册价兜底，避免整包白送；
                    // 手册也没有价的才计入 unpriced，在菜单/提示里标出来。
                    double fallback = FallbackHandbookValue(items[i]);
                    if (fallback > 0.0)
                        total += fallback;
                    else
                        unpriced++;
                }
            }

            var recipient = rootQuote ?? fallbackQuote;
            if (recipient == null || recipient.Trader == null || total <= 0.0)
            {
                string rootTpl = FleaUtils.GetTemplateId(item);
                DiagOnce("no_bundle_trader_" + rootTpl, "整包没有可用商人报价 items=" + items.Count);
                return false;
            }

            quote = new Quote
            {
                Trader = recipient.Trader,
                TraderName = recipient.TraderName,
                UnitRouble = total,
                TotalRouble = Math.Max(1.0, Math.Round(total)),
                StackCount = 1,
                ItemCount = items.Count,
                UnpricedCount = unpriced
            };
            return true;
        }

        static string ItemKey(Item item)
        {
            if (item == null) return null;
            try { if (!string.IsNullOrEmpty(item.Id)) return "id:" + item.Id; } catch { }
            try { return "p:" + item.Pointer.ToInt64(); } catch { }
            return null;
        }

        static double FallbackHandbookValue(Item item)
        {
            if (item == null) return 0.0;
            string tpl = FleaUtils.GetTemplateId(item);
            if (!FleaUtils.IsMongoId(tpl)) return 0.0;
            BhNode node;
            lock (Gate)
            {
                if (_index == null || !_index.TryGetValue(tpl, out node)) return 0.0;
            }
            if (node.Price <= 0.0) return 0.0;
            double quality = GetQualityModifier(item);
            if (double.IsNaN(quality) || double.IsInfinity(quality) || quality <= 0.0) quality = 1.0;
            int stack = Math.Max(1, item.StackObjectsCount);
            double value = Math.Round(node.Price * quality * stack);
            return value > 0.0 ? value : 0.0;
        }

        static bool TryQuoteSingle(Item item, Handbook handbook, out Quote quote, bool quiet = false)
        {
            quote = null;
            if (item == null) return false;
            string tpl = FleaUtils.GetTemplateId(item);
            if (!FleaUtils.IsMongoId(tpl)) return false;
            if (handbook == null)
            {
                if (!quiet) DiagOnce("no_handbook_" + tpl, "ItemUiContext.Handbook 为 null");
                return false;
            }
            if (!EnsureIndex(handbook)) return false;

            BhNode selfNode;
            lock (Gate)
            {
                if (_index == null || !_index.TryGetValue(tpl, out selfNode))
                {
                    if (!quiet) DiagOnce("no_price_" + tpl, "手册索引中找不到该模板 tpl=" + tpl + " idx=" + (_index != null ? _index.Count : 0));
                    return false;
                }
            }
            if (selfNode.Price <= 0)
            {
                if (!quiet) DiagOnce("zero_price_" + tpl, "手册价为 0 tpl=" + tpl);
                return false;
            }

            var chain = GetTemplateChain(item, tpl);

            var session = FleaPlayer.Session;
            if (session == null) return false;
            var traders = session.Traders;
            if (traders == null) return false;

            double bestBase = 0.0;
            Trader bestTrader = null;
            string bestName = null;
            int traderCount = 0;

            foreach (var trader in traders)
            {
                try
                {
                    if (trader == null) continue;
                    traderCount++;
                    var info = trader.Info;
                    if (info == null || !info.Available || info.Disabled || !info.Unlocked) continue;

                    var settings = trader.Settings;
                    if (settings == null) continue;

                    var buys = settings.BuysItems;
                    if (buys == null || !MatchesEntities(buys, tpl, chain)) continue;

                    var noBuy = settings.DoesNotBuyItems;
                    if (noBuy != null && MatchesEntities(noBuy, tpl, chain)) continue;

                    var loyalty = settings.LoyaltyLevels;
                    if (loyalty == null || loyalty.Length == 0) continue;
                    double coef = loyalty[0].SellToTraderPriceCoef;
                    if (double.IsNaN(coef) || double.IsInfinity(coef) || coef < 0.0) continue;

                    // 对齐 LostMod 服务端：先按商人系数向下取整（四舍五入）得到单件基准价，再比较最高价
                    double price = Math.Round(selfNode.Price * (100.0 - coef) / 100.0);
                    if (price <= bestBase) continue;

                    string name = null;
                    try { name = trader.LocalizedName; } catch { }
                    if (string.IsNullOrEmpty(name))
                    {
                        try { name = trader.Id; } catch { }
                    }
                    if (string.IsNullOrEmpty(name)) name = "Trader";

                    bestBase = price;
                    bestTrader = trader;
                    bestName = name;
                }
                catch (Exception e)
                {
                    try { Debug.LogWarning("[Gamesense] 计算商人收购价跳过：" + e.Message); } catch { }
                }
            }

            if (bestTrader == null || bestBase <= 0.0)
            {
                if (!quiet) DiagOnce("no_trader_" + tpl, "无商人匹配 tpl=" + tpl + " chain=" + string.Join(",", chain) + " traders=" + traderCount);
                return false;
            }

            double quality = GetQualityModifier(item);
            if (double.IsNaN(quality) || quality <= 0.0) quality = 1.0;
            double unit = bestBase * quality;
            if (double.IsNaN(unit) || double.IsInfinity(unit) || unit <= 0.0) return false;

            int stack = Math.Max(1, item.StackObjectsCount);
            double total = Math.Max(1.0, Math.Round(unit * stack));

            quote = new Quote
            {
                Trader = bestTrader,
                TraderName = bestName,
                UnitRouble = unit,
                TotalRouble = total,
                StackCount = stack,
                ItemCount = 1
            };
            return true;
        }

        // —— 以下成色修正逻辑移植自 LostMod.Features/ItemPriceCalc.cs ——
        internal static double QualityModifier(Item item) => GetQualityModifier(item);

        static double GetQualityModifier(Item item)
        {
            double num = 1.0;
            try
            {
                RepairableComponent repairable = item.GetItemComponent<RepairableComponent>();
                ArmorHolderComponent armorHolder = item.GetItemComponent<ArmorHolderComponent>();
                Meds meds = item as Meds;
                if (meds != null)
                {
                    MedKitComponent medKit = meds.GetItemComponent<MedKitComponent>();
                    num = medKit != null ? (double)medKit.RelativeValue : 1.0;
                }
                else if (repairable != null && armorHolder == null)
                {
                    num = GetRepairableQuality(repairable);
                }
                else if (armorHolder != null && HasAny(armorHolder.ArmorPlates))
                {
                    num = GetArmorQuality(item, armorHolder);
                }
                else
                {
                    FoodDrink food = item as FoodDrink;
                    if (food != null)
                    {
                        FoodDrinkComponent fd = food.GetItemComponent<FoodDrinkComponent>();
                        num = fd != null ? (double)fd.RelativeValue : 1.0;
                    }
                    else
                    {
                        KeyComponent key = item.GetItemComponent<KeyComponent>();
                        if (key != null && key.NumberOfUsages > 0 && key.Template != null && key.Template.MaximumNumberOfUsage > 0)
                        {
                            num = (double)(key.Template.MaximumNumberOfUsage - key.NumberOfUsages) / (double)key.Template.MaximumNumberOfUsage;
                        }
                        else
                        {
                            ResourceComponent rc = item.GetItemComponent<ResourceComponent>();
                            if (rc != null)
                            {
                                num = rc.MaxResource != 0f ? (double)(rc.Value / rc.MaxResource) : 1.0;
                            }
                            else
                            {
                                RepairKit kit = item as RepairKit;
                                if (kit != null)
                                {
                                    num = kit.MaxRepairResource != 0f ? (double)(kit.Resource / kit.MaxRepairResource) : 1.0;
                                }
                            }
                        }
                    }
                }
            }
            catch { num = 1.0; }
            if (double.IsNaN(num) || double.IsInfinity(num)) num = 1.0;
            if (num == 0.0) num = 0.01;
            if (num > 1.0) num = 1.0;
            return num;
        }

        static double GetRepairableQuality(RepairableComponent repairable)
        {
            float denom = Math.Max(repairable.MaxDurability, repairable.Durability);
            if (repairable.TemplateDurability > 0f) denom = repairable.TemplateDurability;
            float q = denom != 0f ? repairable.Durability / denom : 1f;
            if (q < 0f) q = 0f;
            if (q > 1f) q = 1f;
            return Math.Sqrt(q);
        }

        static double GetArmorQuality(Item rootItem, ArmorHolderComponent armorHolder)
        {
            double sum = 0.0;
            double count = 0.0;
            try
            {
                if (HasAny(armorHolder.MoveAbleArmorSlots) || rootItem.GetItemComponent<HelmetComponent>() != null)
                {
                    sum += 1.0;
                    count += 1.0;
                }
            }
            catch { }
            try
            {
                var plates = armorHolder.ArmorPlates;
                if (plates != null)
                {
                    foreach (var plate in plates)
                    {
                        if (plate == null) continue;
                        RepairableComponent rep = plate.GetItemComponent<RepairableComponent>();
                        if (rep == null) continue;
                        sum += GetRepairableQuality(rep);
                        count += 1.0;
                    }
                }
            }
            catch { }
            double q = count > 0.0 ? sum / count : 1.0;
            if (double.IsNaN(q) || double.IsInfinity(q)) q = 1.0;
            return Math.Min(q, 1.0);
        }

        static bool HasAny<T>(Il2CppReferenceArray<T> source) where T : Il2CppObjectBase
        {
            if (source == null) return false;
            return source.Length > 0;
        }

        static bool HasAny<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> source)
        {
            if (source == null) return false;
            try
            {
                foreach (var _ in source) return true;
            }
            catch { }
            return false;
        }
    }

    /// <summary>48982 的 HTTP 请求在 SPTushonka.Common.Http.RequestHandler 里（会做 zlib + shuffle），写死引用版本不兼容风险大，用反射调。</summary>
    internal static class RequestBridge
    {
        static bool _inited;
        static MethodInfo _putJson;

        public static bool PutJson(string path, string json)
        {
            if (!_inited) Init();
            if (_putJson == null) return false;
            try
            {
                _putJson.Invoke(null, new object[] { path, json });
                return true;
            }
            catch (Exception e)
            {
                var inner = e.InnerException ?? e;
                Debug.LogWarning("[Gamesense] 跳蚤 HTTP 请求异常：" + inner.Message);
                return false;
            }
        }

        static void Init()
        {
            _inited = true;
            try
            {
                Type t = null;
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var a = asms[i];
                    if (a == null) continue;
                    string n = null;
                    try { n = a.GetName().Name; } catch { }
                    if (n != "SPTushonka.Common") continue;
                    t = a.GetType("SPTushonka.Common.Http.RequestHandler", false);
                    if (t != null) break;
                }
                if (t == null)
                    t = Type.GetType("SPTushonka.Common.Http.RequestHandler, SPTushonka.Common", false);
                if (t == null)
                {
                    Debug.LogWarning("[Gamesense] 未找到 SPTushonka.Common.Http.RequestHandler，跳蚤手续费改由服务端计算");
                    return;
                }
                _putJson = t.GetMethod("PutJson", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(string), typeof(string) }, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 解析 SPTushonka 请求器失败：" + e.Message);
            }
        }
    }

    internal static class FleaText
    {
        static bool Zh => GsI18n.IsZh;

        public static string OfferAdded(double unitPrice, int stackCount)
        {
            if (stackCount > 1)
            {
                string fmt2 = Zh ? "已挂单 {0} 件，合计 {1}RUB" : "Offer listed for {0}x, total {1}RUB";
                return string.Format(fmt2, stackCount, GsFlea.FormatPrice(unitPrice * stackCount));
            }
            string fmt = Zh ? "已添加报价，金额 {0}RUB" : "Offer added for {0}RUB";
            return string.Format(fmt, GsFlea.FormatPrice(unitPrice));
        }

        public static string SellFlea => Zh ? "出售跳蚤" : "Sell on Flea";

        public static string SellFleaEst(double total)
        {
            string fmt = Zh ? "出售跳蚤 预计 ₽{0}" : "Sell on Flea ~₽{0}";
            return string.Format(fmt, GsFlea.FormatMoney(total));
        }

        public static string SellTrader(double total, int itemCount = 1, int unpriced = 0)
        {
            string fmt;
            if (itemCount > 1)
                fmt = Zh ? "出售商人（整包 {1} 件）₽{0}" : "Sell to Trader (bundle {1}) ₽{0}";
            else
                fmt = Zh ? "出售商人 ₽{0}" : "Sell to Trader ₽{0}";
            string s = string.Format(fmt, GsFlea.FormatMoney(total), itemCount);
            if (unpriced > 0)
                s += Zh ? string.Format("（{0} 件无价）", unpriced) : string.Format(" ({0} unpriced)", unpriced);
            return s;
        }

        public static string SoldToTrader(string name, double total, int itemCount = 0)
        {
            string fmt;
            if (itemCount > 1)
                fmt = Zh ? "已售给 {0}，整包 {2} 件，₽{1}" : "Sold {2} items to {0} for ₽{1}";
            else
                fmt = Zh ? "已售给 {0}，₽{1}" : "Sold to {0} for ₽{1}";
            return string.Format(fmt, name, GsFlea.FormatMoney(total), itemCount);
        }

        public static string TraderSellFailed => Zh ? "商人交易失败，物品未售出" : "Trader sale failed; item not sold";

        public static string OfferRejected => Zh ? "挂单被服务器拒绝，物品已放回" : "Offer rejected by server; item returned";

        public static string TraderSessionUnavailable => Zh ? "无法访问商人交易会话" : "Trader trading session unavailable";

        public static string CannotSell => Zh ? "该物品当前无法快速出售" : "This item cannot be quick-sold right now";

        public static string PriceUnavailable => Zh ? "暂时拿不到跳蚤价格" : "Couldn't fetch flea price";

        public static string ErrorAddOffer => Zh ? "添加报价时出错" : "Error when adding offer";
    }

    internal static class FleaPatches
    {
        struct InjectedEntry
        {
            public ContextInteractions<EItemInfoButton> Interactions;
            public string Key;
        }

        static readonly List<InjectedEntry> Injected = new List<InjectedEntry>(16);

        public static void Apply(Harmony harmony)
        {
            if (harmony == null) return;
            TryPatch(harmony, "AddOffer",
                AccessTools.Method(typeof(BaseItemContextInteractions), "AddOffer", Type.EmptyTypes),
                prefix: nameof(Patch_AddOffer_Prefix));
            TryPatch(harmony, "ContextMenuButton.Show",
                AccessTools.Method(typeof(ContextMenuButton), "Show"),
                postfix: nameof(Patch_ContextMenuButtonShow_Postfix));
            TryPatch(harmony, "GridItemView.OnClick",
                AccessTools.Method(typeof(GridItemView), "OnClick",
                    new[] { typeof(PointerEventData.InputButton), typeof(Vector2), typeof(bool) }),
                prefix: nameof(Patch_GridItemOnClick_Prefix));
            TryPatch(harmony, "GridItemView.OnPointerEnter",
                AccessTools.Method(typeof(GridItemView), "OnPointerEnter", new[] { typeof(PointerEventData) }),
                prefix: nameof(Patch_GridItemOnPointerEnter_Prefix));
            TryPatch(harmony, "GridItemView.OnPointerExit",
                AccessTools.Method(typeof(GridItemView), "OnPointerExit", new[] { typeof(PointerEventData) }),
                prefix: nameof(Patch_GridItemOnPointerExit_Prefix));
            TryPatch(harmony, "ItemUiContext.ShowContextMenu",
                AccessTools.Method(typeof(ItemUiContext), "ShowContextMenu", new[] { typeof(ItemContext), typeof(Vector2) }),
                prefix: nameof(Patch_ItemUiContextShowContextMenu_Prefix),
                postfix: nameof(Patch_ItemUiContextShowContextMenu_Postfix));
            TryPatch(harmony, "SimpleContextMenu.Close",
                AccessTools.Method(typeof(SimpleContextMenu), "Close", Type.EmptyTypes),
                postfix: nameof(Patch_SimpleContextMenuClose_Postfix));
        }

        static void TryPatch(Harmony harmony, string label, MethodBase target,
            string prefix = null, string postfix = null)
        {
            if (target == null)
            {
                Debug.LogWarning("[Gamesense] 跳蚤补丁跳过（方法不存在）：" + label);
                return;
            }
            try
            {
                var hm = new HarmonyMethod(typeof(FleaPatches).GetMethod(prefix ?? postfix,
                    BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));
                if (!string.IsNullOrEmpty(prefix) && !string.IsNullOrEmpty(postfix))
                {
                    var hmPre = new HarmonyMethod(typeof(FleaPatches).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic));
                    var hmPost = new HarmonyMethod(typeof(FleaPatches).GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic));
                    harmony.Patch(target, prefix: hmPre, postfix: hmPost);
                }
                else if (prefix != null)
                    harmony.Patch(target, prefix: hm);
                else
                    harmony.Patch(target, postfix: hm);
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 跳蚤补丁失败 " + label + "：" + e);
            }
        }

        static void CleanupInjected()
        {
            for (int i = 0; i < Injected.Count; i++)
            {
                try
                {
                    var e = Injected[i];
                    if (e.Interactions != null && !string.IsNullOrEmpty(e.Key))
                        e.Interactions.RemoveDynamicInteraction(e.Key);
                }
                catch { }
            }
            Injected.Clear();
        }

        static void RegisterInjected(ContextInteractions<EItemInfoButton> interactions, string key)
        {
            if (interactions == null || string.IsNullOrEmpty(key)) return;
            if (Injected.Count >= 128) Injected.RemoveAt(0);
            Injected.Add(new InjectedEntry { Interactions = interactions, Key = key });
        }

        static void SetDynamicInteraction(ContextInteractions<EItemInfoButton> interactions, string key, Il2CppSystem.Action action)
        {
            if (interactions == null || string.IsNullOrEmpty(key)) return;
            var entry = new DynamicContextInteraction(key, key, action, null, null, null);
            try
            {
                var dict = interactions._dynamicInteractions;
                if (dict != null)
                {
                    dict[key] = entry;
                    return;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 写入动态菜单字典失败，改用 AddDynamicInteraction：" + e.Message);
            }
            interactions.AddDynamicInteraction(key, key, action, null, null, null);
        }

        static void SellFleaFromMenu(Item item)
        {
            try
            {
                if (!GsFlea.Enabled || item == null) return;
                if (!FleaPlayer.CanBeSelectedAtRagfair(item))
                {
                    NotificationManager.DisplayWarningNotification(FleaText.CannotSell, ENotificationDurationType.Long);
                    return;
                }

                double cached;
                if (FleaPriceCache.TryGet(item, out cached) && cached > 0)
                {
                    double listed = FleaUtils.ApplyQuality(item, cached);
                    if (listed > 0)
                    {
                        FleaPriceCache.Invalidate(item);
                        FleaUtils.TryAddOfferToFlea(item, listed);
                        return;
                    }
                }

                FleaUtils.TryGetPrice(item, rawPrice =>
                {
                    double price = FleaUtils.ApplyQuality(item, rawPrice);
                    if (price <= 0)
                    {
                        NotificationManager.DisplayWarningNotification(FleaText.PriceUnavailable, ENotificationDurationType.Long);
                        return;
                    }
                    if (!GsFlea.Enabled || !FleaPlayer.CanBeSelectedAtRagfair(item))
                    {
                        NotificationManager.DisplayWarningNotification(FleaText.CannotSell, ENotificationDurationType.Long);
                        return;
                    }
                    FleaPriceCache.Invalidate(item);
                    FleaUtils.TryAddOfferToFlea(item, price);
                });
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 右键出售跳蚤异常：" + e);
            }
        }

        static void SellTraderFromMenu(Item item, TraderPricing.Quote quote)
        {
            try
            {
                if (!GsFlea.Enabled || item == null || quote == null || quote.Trader == null) return;
                if (!FleaPlayer.CanQuickSell(item))
                {
                    NotificationManager.DisplayWarningNotification(FleaText.CannotSell, ENotificationDurationType.Long);
                    return;
                }
                FleaUtils.TrySellToTrader(item, quote.Trader, quote.TraderName, quote.TotalRouble, Math.Max(1, quote.ItemCount));
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 右键出售商人异常：" + e);
            }
        }

        /// <summary>右键菜单前缀：在仓库物品菜单里注入「出售跳蚤」「出售商人」，然后自己收尾显示菜单。</summary>
        static bool Patch_ItemUiContextShowContextMenu_Prefix(ItemUiContext __instance, ItemContext itemContext, Vector2 position)
        {
            try
            {
                if (!GsFlea.Enabled) return true;
                if (__instance == null || itemContext == null || itemContext.Item == null) return true;
                if (FleaPlayer.HasRaidStarted()) return true;
                if (FleaPlayer.IsTextInputFocused()) return true;
                if (FleaPlayer.IsSearching(__instance)) return true;

                var interactions = __instance.GetItemContextInteractions(itemContext);
                if (interactions == null) return true;
                if (interactions.TryCast<InventoryItemContextInteractions>() == null) return true;

                var baseInteractions = interactions.TryCast<BaseItemContextInteractions>();
                if (baseInteractions == null || baseInteractions.ItemContext == null) return true;
                string view = baseInteractions.ItemContext.ViewType.ToString();
                if (view != "Inventory" && view != "ScavInventory") return true;

                var item = itemContext.Item;
                if (!FleaPlayer.CanQuickSell(item)) return true;

                CleanupInjected();
                GsFlea.LastCacheItem = item;

                bool added = false;
                bool canFlea = FleaPlayer.CanBeSelectedAtRagfair(item);
                if (canFlea)
                {
                    string key = FleaText.SellFlea;
                    double cachedUnit;
                    if (FleaPriceCache.TryGet(item, out cachedUnit) && cachedUnit > 0)
                        key = FleaText.SellFleaEst(FleaUtils.ApplyQuality(item, cachedUnit) * Math.Max(1, item.StackObjectsCount));

                    System.Action act = () => SellFleaFromMenu(item);
                    Il2CppSystem.Action nativeAct = act;
                    SetDynamicInteraction(interactions, key, nativeAct);
                    RegisterInjected(interactions, key);
                    added = true;

                    FleaPriceCache.Prefetch(item);
                }

                try
                {
                    TraderPricing.Quote quote;
                    if (TraderPricing.TryGetBest(item, __instance.Handbook, out quote) && quote != null && quote.TotalRouble > 0)
                    {
                        string traderKey = FleaText.SellTrader(quote.TotalRouble, quote.ItemCount, quote.UnpricedCount);
                        var capturedQuote = quote;
                        System.Action act2 = () => SellTraderFromMenu(item, capturedQuote);
                        Il2CppSystem.Action nativeAct2 = act2;
                        SetDynamicInteraction(interactions, traderKey, nativeAct2);
                        RegisterInjected(interactions, traderKey);
                        added = true;
                    }
                }
                catch (Exception te)
                {
                    Debug.LogWarning("[Gamesense] 商人收购价计算异常（跳过出售商人条目）：" + te.Message);
                }

                if (!added) return true;

                var menu = __instance.ContextMenu;
                if (menu == null)
                {
                    CleanupInjected();
                    return true;
                }

                var customNames = __instance._contextMenuCustomNames;
                Il2CppCollections.IReadOnlyDictionary<EItemInfoButton, string> names = null;
                if (customNames != null)
                    names = customNames.TryCast<Il2CppCollections.IReadOnlyDictionary<EItemInfoButton, string>>();

                // 提前记录，防止 Show 内部触发的关闭/回调清空状态
                GsFlea.MainContextMenu = menu;
                menu.Show<EItemInfoButton>(position, interactions, names, item);
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤右键菜单前缀异常（放行原版菜单）：" + e);
                try { CleanupInjected(); } catch { }
                return true;
            }
        }

        static bool Patch_AddOffer_Prefix(BaseItemContextInteractions __instance)
        {
            try
            {
                if (!GsFlea.Enabled) return true;
                if (!GsFlea.IsKeySellModeHold) return true;

                // 必须用当前交互上下文自己的物品，不能用全局悬停缓存，避免卖错物品
                Item item = null;
                try { item = __instance != null && __instance.ItemContext != null ? __instance.ItemContext.Item : null; } catch { }
                if (item == null) item = GsFlea.LastCacheItem;
                if (item == null)
                {
                    Debug.LogWarning("[Gamesense] 跳蚤快捷上架：没有可用的物品");
                    NotificationManager.DisplayWarningNotification(FleaText.ErrorAddOffer, ENotificationDurationType.Long);
                    return true;
                }
                if (!FleaPlayer.CanQuickSell(item)) return true;
                if (!FleaPlayer.CanBeSelectedAtRagfair(item)) return true;
                if (GsFlea.LastCachePrice <= 0) return true;

                FleaPriceCache.Invalidate(item);
                FleaUtils.TryAddOfferToFlea(item, GsFlea.LastCachePrice);
                return false;
            }
            catch (Exception e)
            {
                Debug.LogError("[Gamesense] 跳蚤 AddOffer Prefix 异常：" + e);
                return true;
            }
        }

        static void Patch_ContextMenuButtonShow_Postfix(ContextMenuButton __instance, string caption)
        {
            try
            {
                if (!GsFlea.Enabled) return;
                if (__instance == null) return;

                var session = FleaPlayer.Session;
                var ragFair = session != null ? session.RagFair : null;
                var item = GsFlea.LastCacheItem;
                var text = __instance._text;
                if (ragFair == null || !ragFair.Available) return;
                if (!FleaPlayer.CanQuickSell(item)) return;
                if (text == null) return;

                int myOffersCount = ragFair.MyOffersCount;
                int maxOffersCount = ragFair.MaxOffersCount;
                string textWithCount = string.Format("AddOfferButton{0}/{1}".Localized(), myOffersCount, maxOffersCount);
                string clearText = "ADDOFFER".Localized();

                GsFlea.CachedOriginalText = textWithCount;
                GsFlea.CachedNewText = clearText;

                if (caption != null && caption.Contains(clearText))
                {
                    var button = text;
                    GsFlea.CachedTextButton = button;
                    GsFlea.LastCachePrice = 0.0;

                    FleaUtils.TryGetPrice(item, price =>
                    {
                        try
                        {
                            if (button == null) return;
                            if (GsFlea.CachedTextButton == null || GsFlea.CachedTextButton.Pointer != button.Pointer) return;
                            if (!GsFlea.SameItem(GsFlea.LastCacheItem, item)) return;
                            if (!FleaPlayer.CanBeSelectedAtRagfair(item)) return;

                            double listedPrice = FleaUtils.ApplyQuality(item, price);
                            GsFlea.LastCachePrice = listedPrice;
                            if (GsFlea.IsKeySellModeHold && listedPrice > 0)
                                button.text = (clearText + " " + GsFlea.FormatPrice(listedPrice) + "RUB").ToUpper();
                            else
                                button.text = textWithCount.ToUpper();
                        }
                        catch (Exception e)
                        {
                            Debug.LogWarning("[Gamesense] 跳蚤菜单文字回调异常：" + e.Message);
                        }
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Gamesense] 跳蚤菜单按钮 Postfix 异常：" + e.Message);
            }
        }

        static void Patch_GridItemOnClick_Prefix(GridItemView __instance)
        {
            try
            {
                if (!GsFlea.Enabled) return;
                if (__instance != null && __instance.Item != null)
                {
                    var item = __instance.Item;
                    GsFlea.LastCacheItem = item;
                    if (FleaPlayer.FleaIsAvailable() && !FleaPlayer.HasRaidStarted() && FleaPlayer.CanBeSelectedAtRagfair(item))
                        FleaPriceCache.Prefetch(item);
                }
            }
            catch { }
        }

        static void Patch_GridItemOnPointerEnter_Prefix(GridItemView __instance)
        {
            try
            {
                if (!GsFlea.Enabled) return;
                if (__instance == null) return;
                var item = __instance.Item;
                if (item != null)
                {
                    GsFlea.LastCacheItem = item;
                    if (FleaPlayer.FleaIsAvailable() && !FleaPlayer.HasRaidStarted() && FleaPlayer.CanBeSelectedAtRagfair(item))
                        FleaPriceCache.Prefetch(item);
                }
            }
            catch { }
        }

        static void Patch_GridItemOnPointerExit_Prefix()
        {
            try
            {
                if (GsFlea.MainContextMenu == null)
                {
                    GsFlea.LastCacheItem = null;
                }
            }
            catch { }
        }

        static void Patch_ItemUiContextShowContextMenu_Postfix(ItemUiContext __instance, ItemContext itemContext)
        {
            try
            {
                if (!GsFlea.Enabled) return;
                if (__instance == null || __instance.ContextMenu == null) return;
                GsFlea.MainContextMenu = __instance.ContextMenu;
                if (itemContext != null && itemContext.Item != null)
                    GsFlea.LastCacheItem = itemContext.Item;
            }
            catch { }
        }

        static void Patch_SimpleContextMenuClose_Postfix(SimpleContextMenu __instance)
        {
            try
            {
                if (__instance == null) return;
                if (GsFlea.MainContextMenu == null) return;
                if (GsFlea.MainContextMenu.Pointer != __instance.Pointer) return;

                CleanupInjected();
                GsFlea.CachedTextButton = null;
                GsFlea.CachedOriginalText = "";
                GsFlea.CachedNewText = "";
                GsFlea.LastCacheItem = null;
                GsFlea.LastCachePrice = 0.0;
                GsFlea.MainContextMenu = null;
            }
            catch { }
        }
    }
}
#endif