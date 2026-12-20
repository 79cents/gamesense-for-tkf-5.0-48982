// GsItemTint.cs — 视觉 · 物品背景
// 按 LostMod 的 ItemValueTint / ItemTiers 移植：
//   · 普通物品 / 弹药盒以外的物品：按跳蚤单格价（快照价 ÷ 占格数）分 6 档；
//   · 子弹 / 弹药盒：按穿透力（弹药盒取第一种子弹）分 6 档；
//   · 不可上架跳蚤市场的物品优先染禁售警示色（默认暗红 #660415）；
//   · 6 档颜色、透明度、5 条价格档线、5 条穿深档线、禁售开关/颜色都可在齿轮里自定义；
//   · 货币不染，其余所有有跳蚤价格的物品（含护甲 / 头盔 / 插板 / 胸挂 / 武器等装备类）统一按单格价分档。
// 跳蚤价格表由服务端 /gamesense/flea/prices 提供（FleaLivePrices.json 快照）。
//
// 性能约定：不做周期性全场景扫描。只通过 Harmony 锚点按需重染 + 维护一个轻量视图表，
// 改配置/价格表加载时再统一刷新一次；颜色没变不写 ColorPanel，避免每 0.25 秒把整个仓库的
// UGUI Canvas 全部标脏重建（这是之前藏身处掉帧/卡顿的主要原因）。
#if UNITY_EDITOR
namespace Gamesense.UI
{
    public static class GsItemTint
    {
        public static void Install(object harmony) { }
        public static void Tick(float dt) { }
        public static void OnRowChanged(RowDef r) { }
        public static void RefreshAll() { }
        public static void RequestRefresh() { }
    }
}
#else
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Gamesense.UI
{
    public static class GsItemTint
    {
        // 6 档默认色：灰白 / 绿 / 蓝 / 紫 / 金 / 红（与 LostMod 默认一致）
        static readonly string[] DefaultHex = { "#E2E2E2", "#56C266", "#4A98E8", "#B268E8", "#E6BC5C", "#E84B50" };
        // 默认档线（与 LostMod ModConfig 默认一致）；价格单位：千卢布
        static readonly float[] DefaultPriceLinesK = { 5f, 10f, 20f, 50f, 80f };
        static readonly float[] DefaultPenLines = { 15f, 25f, 35f, 45f, 55f };

        static readonly Color[] _cols = new Color[6];
        static readonly float[] _priceLines = new float[5];
        static readonly float[] _penLines = new float[5];
        static bool _curOn;
        static bool _curBan = true;
        static float _curAlpha = 0.3f;
        static Color _banCol = new Color(0.4f, 0.0157f, 0.0824f, 1f);
        static string _sig = null;
        static bool _cfgDirty = true;
        static bool _cacheReady;
        static int _cfgRev;

        static readonly Dictionary<string, double> _prices = new Dictionary<string, double>(4096, StringComparer.Ordinal);
        static int _priceVer;
        static float _nextFetchAt;

        // 按模板 ID 缓存分档结果：-1=无价格，0..5=档位；配置/价格变动时整体失效
        static readonly Dictionary<string, sbyte> _tierCache = new Dictionary<string, sbyte>(8192, StringComparer.Ordinal);
        static int _tierStamp = -1;

        // 只记录真正出现过的 ItemView（Init 后缀登记），刷新时不再 FindObjectsOfType 全场景扫
        static readonly Dictionary<int, ItemView> _views = new Dictionary<int, ItemView>(512);
        static readonly List<int> _deadTmp = new List<int>(64);
        static float _nextPrune;

        static bool _pending;
        static float _nextAt;
        static bool _wasOn;
        static bool _errLogged;
        static int _dbgAmmo, _dbgOther, _dbgExcl, _dbgBan, _dbgComp;
        static readonly HashSet<string> _dbgExclTypes = new HashSet<string>();
        static readonly HashSet<string> _dbgCompSeen = new HashSet<string>();

        // 挂载锚点：和 LostMod 的 13 个锚一致（方法参数无所谓，postfix 只声明 __instance）
        static readonly (string Label, Type Type, string Method)[] Anchors =
        {
            ("UpdateStaticInfo", typeof(GridItemView), "UpdateStaticInfo"),
            ("UpdateInfo", typeof(GridItemView), "UpdateInfo"),
            ("UpdateItemValue", typeof(GridItemView), "UpdateItemValue"),
            ("OnItemAdded", typeof(GridItemView), "OnItemAdded"),
            ("CheckAcceptHandler", typeof(GridItemView), "CheckAcceptHandler"),
            ("Init", typeof(ItemView), "Init"),
            ("GridOnPointerExit", typeof(GridItemView), "OnPointerExit"),
            ("OnPointerExit", typeof(ItemView), "OnPointerExit"),
            ("UpdateColor", typeof(ItemView), "UpdateColor"),
            ("SetUnloadMagazineStatus", typeof(ItemView), "SetUnloadMagazineStatus"),
            ("SetLoadMagazineStatus", typeof(ItemView), "SetLoadMagazineStatus"),
            ("SetBeingExaminedState", typeof(ItemView), "SetBeingExaminedState"),
            ("SetLoadAmmoStatus", typeof(ItemView), "SetLoadAmmoStatus"),
        };

        public static void Install(Harmony h)
        {
            if (h == null) return;
            var postfix = new HarmonyMethod(typeof(GsItemTint).GetMethod("AnchorPostfix",
                BindingFlags.Static | BindingFlags.NonPublic));
            var initPostfix = new HarmonyMethod(typeof(GsItemTint).GetMethod("InitPostfix",
                BindingFlags.Static | BindingFlags.NonPublic));
            int ok = 0;
            for (int i = 0; i < Anchors.Length; i++)
            {
                var a = Anchors[i];
                try
                {
                    var m = AccessTools.Method(a.Type, a.Method);
                    if (m == null)
                    {
                        Debug.LogWarning("[Gamesense] 物品背景：找不到 " + a.Type.Name + "." + a.Method);
                        continue;
                    }
                    h.Patch(m, postfix: a.Method == "Init" ? initPostfix : postfix);
                    ok++;
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Gamesense] 物品背景：挂 " + a.Label + " 失败：" + e.Message);
                }
            }
            Debug.Log("[Gamesense] 物品背景补丁已挂 " + ok + "/" + Anchors.Length);
        }

        static void AnchorPostfix(ItemView __instance)
        {
            Apply(__instance);
        }

        static void InitPostfix(ItemView __instance)
        {
            Register(__instance);
            Apply(__instance);
        }

        static void Register(ItemView v)
        {
            if (v == null) return;
            try { _views[v.GetInstanceID()] = v; }
            catch { }
        }

        static void PruneViews()
        {
            if (_views.Count == 0) return;
            _deadTmp.Clear();
            foreach (var kv in _views)
            {
                if (kv.Value == null) _deadTmp.Add(kv.Key);
            }
            for (int i = 0; i < _deadTmp.Count; i++) _views.Remove(_deadTmp[i]);
        }

        static void ScanExistingOnce()
        {
            try
            {
                var views = UnityEngine.Object.FindObjectsOfType<ItemView>(true);
                if (views == null) return;
                for (int i = 0; i < views.Length; i++) Register(views[i]);
            }
            catch { }
        }

        static void SetPanelColor(Image cp, Color c)
        {
            var cur = cp.color;
            if (cur.r == c.r && cur.g == c.g && cur.b == c.b && cur.a == c.a) return;
            cp.color = c;
        }

        static void Apply(ItemView view)
        {
            try
            {
                EnsureCache();
                if (!_curOn) return;
                if (view == null) return;
                var item = view.Item;
                if (item == null) return;
                if (view.Highlighted || view.HighlightedGlobally) return;
                var cp = view.ColorPanel;
                if (cp == null) return;

                string tid = null;
                try { tid = item.StringTemplateId; } catch { }

                if (IsExcluded(item))
                {
                    ClearNativeColor(view, cp, item, tid, "排除");
                    return;
                }

                // 不可上架跳蚤市场的物品（如六级甲 NFM THOR、TacTec 胸挂、Altyn 头盔）：按 LostMod 的跳蚤黑名单规则
                // 染禁售警示色，优先于价值档 / 穿透档，避免拿基线价误算成最低档灰白。
                if (_curBan && IsFleaBanned(item))
                {
                    if (_dbgBan < 6)
                    {
                        _dbgBan++;
                        Debug.Log("[Gamesense] 物品背景：禁售 " + tid + " 类型=" + item.GetType().Name + " -> 禁售色 " + FmtColor(_banCol));
                    }
                    var bc = _banCol;
                    bc.a = _curAlpha;
                    SetPanelColor(cp, bc);
                    return;
                }

                int tier = GetTier(item, tid);
                if (tier < 0)
                {
                    ClearNativeColor(view, cp, item, tid, "无价格");
                    return;
                }

                var c = _cols[tier];
                c.a = _curAlpha;
                SetPanelColor(cp, c);
            }
            catch (Exception e)
            {
                if (!_errLogged)
                {
                    _errLogged = true;
                    Debug.LogWarning("[Gamesense] 物品背景：Apply 异常 " + e.GetType().Name + ": " + e.Message);
                }
            }
        }

        static int GetTier(Item item, string tid)
        {
            bool compound = false;
            try { compound = item is CompoundItem; } catch { }

            int stamp = _cfgRev * 31 + _priceVer;
            if (stamp != _tierStamp)
            {
                _tierStamp = stamp;
                _tierCache.Clear();
            }
            if (!compound && !string.IsNullOrEmpty(tid))
            {
                sbyte cached;
                if (_tierCache.TryGetValue(tid, out cached)) return cached;
            }
            int t = ComputeTier(item, tid);
            if (!compound && !string.IsNullOrEmpty(tid)) _tierCache[tid] = (sbyte)t;
            return t;
        }

        static int ComputeTier(Item item, string tid)
        {
            double pen = GetPenetration(item);
            if (pen >= 0.0)
            {
                // 子弹 / 弹药盒：按穿透力分档
                int t = TierIndex(pen, _penLines);
                if (_dbgAmmo < 8)
                {
                    _dbgAmmo++;
                    Debug.Log("[Gamesense] 物品背景：弹药 " + tid + " 穿深=" + pen.ToString("0.#", CultureInfo.InvariantCulture) + " -> 档位 " + t);
                }
                return t;
            }

            int cells = Math.Max(1, SlotCount(item));
            double basePrice = TemplatePrice(item, tid);

            // 组合物品（改装的武器 / 装了插板和软甲的护甲胸挂头盔 / 装了东西的容器）：
            // 价值 = 本体价 + 所有已安装配件/插板/软甲 + 容器内物品的递归总价，按整件占格数折算单格价。
            double extra = 0.0;
            int parts = 0;
            try
            {
                var comp = item as CompoundItem;
                if (comp != null)
                {
                    int nodes = 0;
                    SumContainerItems(comp, 1, ref extra, ref parts, ref nodes);
                }
            }
            catch { }

            double full = basePrice + extra;
            if (full <= 0.0) return -1;

            int tier = TierIndex(full / cells, _priceLines);
            if (parts > 0)
            {
                if (_dbgComp < 24 && !string.IsNullOrEmpty(tid) && _dbgCompSeen.Add(tid))
                {
                    _dbgComp++;
                    Debug.Log("[Gamesense] 物品背景：组合 " + tid + " 本体=" + basePrice.ToString("0", CultureInfo.InvariantCulture)
                        + " 附加=" + extra.ToString("0", CultureInfo.InvariantCulture) + "（" + parts + " 件）合计=" + full.ToString("0", CultureInfo.InvariantCulture)
                        + " 占格=" + cells + " 单格价=" + (full / cells).ToString("0", CultureInfo.InvariantCulture) + " -> 档位 " + tier);
                }
                return tier;
            }

            if (_dbgOther < 8)
            {
                _dbgOther++;
                Debug.Log("[Gamesense] 物品背景：物品 " + tid + " 单格价=" + (full / cells).ToString("0", CultureInfo.InvariantCulture)
                          + " -> 档位 " + tier + "（价格表 " + _prices.Count + " 条）");
            }
            return tier;
        }

        /// <summary>模板单价：优先跳蚤行情表，缺失时退回模板基准价。</summary>
        static double TemplatePrice(Item item, string tid)
        {
            if (!string.IsNullOrEmpty(tid) && _prices.Count > 0)
            {
                double p;
                if (_prices.TryGetValue(tid, out p) && p > 0.0) return p;
                string low = tid.ToLowerInvariant();
                if (!string.Equals(low, tid, StringComparison.Ordinal) && _prices.TryGetValue(low, out p) && p > 0.0) return p;
            }
            int price = 0;
            try { price = item != null && item.Template != null ? item.Template.CreditsPrice : 0; } catch { price = 0; }
            return price > 0 ? price : 0.0;
        }

        /// <summary>
        /// 供战局收益 HUD 复用同一份跳蚤价格表：返回单件（不乘堆叠数量、不递归容器内容）的价值。
        /// 战局收益会遍历玩家当前全部物品逐件累加，所以这里不能递归子物品，否则父容器 + 子物品会重复计算。
        /// </summary>
        public static double ItemUnitPrice(Item item)
        {
            if (item == null) return 0.0;
            if (_prices.Count == 0 && Time.unscaledTime >= _nextFetchAt) FetchPrices();
            string tid = null;
            try { tid = item.StringTemplateId; } catch { }
            return TemplatePrice(item, tid);
        }

        /// <summary>
        /// 供 ESP 战利品显示：整件价值 = 本体模板价 + 组合物品内已安装配件/插板/弹匣等全部附加价值。
        /// 与物品背景分档时的 full 口径一致，单件不乘堆叠数。
        /// </summary>
        public static double ItemFullPrice(Item item)
        {
            if (item == null) return 0.0;
            if (_prices.Count == 0 && Time.unscaledTime >= _nextFetchAt) FetchPrices();
            string tid = null;
            try { tid = item.StringTemplateId; } catch { }
            double full = TemplatePrice(item, tid);
            try
            {
                var comp = item as CompoundItem;
                if (comp != null)
                {
                    double extra = 0.0;
                    int parts = 0, nodes = 0;
                    SumContainerItems(comp, 1, ref extra, ref parts, ref nodes);
                    full += extra;
                }
            }
            catch { }
            return full;
        }

        /// <summary>
        /// 供 ESP 战利品标记复用同一套分档规则（子弹按穿深，其余按单格价），
        /// 不依赖"物品背景"开关是否打开。返回 -1 表示无价格/无法分档。
        /// </summary>
        public static int EspTier(Item item, out bool banned)
        {
            banned = false;
            if (item == null) return -1;
            try { EnsureCache(); } catch { }
            try { banned = IsFleaBanned(item); } catch { banned = false; }
            string tid = null;
            try { tid = item.StringTemplateId; } catch { }
            try { return GetTier(item, tid); } catch { return -1; }
        }

        /// <summary>ESP 档位颜色：与物品背景同一份 6 档色板（跟随配置）。</summary>
        public static Color EspTierColor(int tier)
        {
            try { EnsureCache(); } catch { }
            if (tier >= 0 && tier < 6) return _cols[tier];
            return new Color(0.89f, 0.89f, 0.89f, 1f);
        }

        static double ChildUnitPrice(Item item)
        {
            if (item == null) return 0.0;
            string tid = null;
            try { tid = item.StringTemplateId; } catch { }
            return TemplatePrice(item, tid);
        }

        /// <summary>
        /// 递归累加组合物品所有容器（槽位/插板槽/弹匣/网格/背包格子等）内的物品价值。
        /// 包含已安装配件、插板、软甲以及容器内物品；depth/节点数封顶避免异常数据导致卡顿。
        /// </summary>
        static void SumContainerItems(CompoundItem comp, int depth, ref double sum, ref int parts, ref int nodes)
        {
            if (comp == null || depth > 12 || nodes >= 256) return;
            Il2CppSystem.Collections.Generic.IEnumerable<IContainer> containers = null;
            try { containers = comp.Containers; } catch { return; }
            if (containers == null) return;

            var ce = containers.GetEnumerator();
            try
            {
                while (ce.MoveNext())
                {
                    if (nodes >= 256) break;
                    IContainer c = ce.Current;
                    if (c == null) continue;
                    Il2CppSystem.Collections.Generic.IEnumerable<Item> items = null;
                    try { items = c.Items; } catch { continue; }
                    if (items == null) continue;
                    var ie = items.GetEnumerator();
                    try
                    {
                        while (ie.MoveNext())
                        {
                            if (nodes >= 256) break;
                            Item child = ie.Current;
                            if (child == null) continue;
                            nodes++;
                            parts++;
                            double unit = ChildUnitPrice(child);
                            int count = 1;
                            try { int sc = child.StackObjectsCount; if (sc > 1) count = Math.Min(sc, 999); } catch { }
                            if (unit > 0.0) sum += unit * count;
                            var sub = child as CompoundItem;
                            if (sub != null) SumContainerItems(sub, depth + 1, ref sum, ref parts, ref nodes);
                        }
                    }
                    finally
                    {
                        try { ((IDisposable)ie).Dispose(); } catch { }
                    }
                }
            }
            finally
            {
                try { ((IDisposable)ce).Dispose(); } catch { }
            }
        }

        static bool IsFleaBanned(Item item)
        {
            try { return item != null && !item.CanSellOnRagfair; }
            catch { return false; }
        }

        static bool IsExcluded(Item item)
        {
            // 只保留货币不染；护甲 / 头盔 / 插板 / 胸挂 / 防弹衣 / 武器 / 近战武器等全部按规则染色。
            return item is Money;
        }

        /// <summary>
        /// SPT 5.0 原版会给物品格按模板 BackgroundColor（blue/violet/red...）铺底色；
        /// 被排除 / 无价格的物品如果直接 return，会保留原版彩色底，看起来像仍被本插件染色。
        /// 这里明确把 ColorPanel 清成透明，露出格子本身的深色底。
        /// </summary>
        static void ClearNativeColor(ItemView view, Image cp, Item item, string tid, string reason)
        {
            if (cp == null) return;
            if (_dbgExcl < 12)
            {
                try
                {
                    string key = reason + "|" + (item != null ? item.GetType().FullName : "") + "|" + tid;
                    if (_dbgExclTypes.Add(key))
                    {
                        _dbgExcl++;
                        var old = cp.color;
                        string tplBg = "?";
                        try { tplBg = item.BackgroundColor.ToString(); } catch { }
                        var ob = view.OriginalBackgroundColor;
                        var bc = view.BackgroundColor;
                        Debug.Log("[Gamesense] 物品背景：" + reason + " " + (tid ?? "?") + " 类型=" + (item != null ? item.GetType().Name : "?")
                            + " 模板底色=" + tplBg + " 原始=" + FmtColor(ob) + " 当前底=" + FmtColor(bc) + " 面板=" + FmtColor(old));
                    }
                }
                catch { }
            }
            SetPanelColor(cp, new Color(0f, 0f, 0f, 0f));
        }

        static string FmtColor(Color c)
        {
            return "(" + c.r.ToString("0.##", CultureInfo.InvariantCulture) + "," + c.g.ToString("0.##", CultureInfo.InvariantCulture) + ","
                + c.b.ToString("0.##", CultureInfo.InvariantCulture) + "," + c.a.ToString("0.##", CultureInfo.InvariantCulture) + ")";
        }

        static int TierIndex(double value, float[] lines)
        {
            double prev = 0.0;
            for (int i = 0; i < lines.Length; i++)
            {
                double lim = Math.Max(lines[i], prev + 1.0);
                if (value < lim) return i;
                prev = lim;
            }
            return 5;
        }

        static int SlotCount(Item item)
        {
            try
            {
                var s = item.CalculateCellSize();
                int n = s.X * s.Y;
                if (n > 0) return n;
            }
            catch { }
            try
            {
                if (item.Template != null)
                {
                    int n = item.Template.Width * item.Template.Height;
                    if (n > 0) return n;
                }
            }
            catch { }
            return 1;
        }

        /// <summary>子弹取自身穿透力；弹药盒取盒内第一种子弹；其他返回 -1。</summary>
        static double GetPenetration(Item item)
        {
            try
            {
                var ammo = item as Ammo;
                if (ammo != null) return ammo.PenetrationPower;

                var box = item as AmmoBox;
                if (box != null)
                {
                    var cart = box.Cartridges;
                    if (cart != null)
                    {
                        var items = cart.Items;
                        if (items != null)
                        {
                            var en = items.GetEnumerator();
                            try
                            {
                                while (en.MoveNext())
                                {
                                    var a = en.Current as Ammo;
                                    if (a != null) return a.PenetrationPower;
                                }
                            }
                            finally
                            {
                                try { ((IDisposable)en).Dispose(); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
            return -1.0;
        }

        // ------------------------------------------------------------ 配置缓存
        static void EnsureCache()
        {
            if (_cacheReady && !_cfgDirty) return;
            _cfgDirty = false;
            _cacheReady = true;

            bool on = GsVars.B("ibOn", false);
            bool ban = GsVars.B("ibBan", true);
            var banRow = GsVars.Get("ibBanCol");
            string banHex = (banRow != null && !string.IsNullOrEmpty(banRow.Col)) ? banRow.Col : "#660415";
            float alpha = Mathf.Clamp01(GsVars.F("ibAlpha", 30f) / 100f);
            var hex = new string[6];
            var sig = new System.Text.StringBuilder(160);
            sig.Append(on ? '1' : '0').Append('|').Append(ban ? '1' : '0').Append('|').Append(banHex).Append('|').Append(alpha.ToString("R"));
            for (int i = 0; i < 6; i++)
            {
                var r = GsVars.Get("ibC" + (i + 1));
                string h = (r != null && !string.IsNullOrEmpty(r.Col)) ? r.Col : DefaultHex[i];
                hex[i] = h;
                sig.Append('|').Append(h);
            }
            for (int i = 0; i < 5; i++)
            {
                float p = GsVars.F("ibP" + (i + 1), DefaultPriceLinesK[i]) * 1000f;
                float n = GsVars.F("ibN" + (i + 1), DefaultPenLines[i]);
                sig.Append('|').Append(p.ToString("R")).Append(':').Append(n.ToString("R"));
            }
            string s = sig.ToString();
            if (s == _sig) return;
            _sig = s;
            _cfgRev++;
            _curOn = on;
            _curBan = ban;
            _curAlpha = alpha;
            {
                Color bc;
                if (!GsTheme.TryHex(banHex, out bc)) bc = new Color(0.4f, 0.0157f, 0.0824f, 1f);
                bc.a = 1f;
                _banCol = bc;
            }
            for (int i = 0; i < 6; i++)
            {
                Color c;
                if (!GsTheme.TryHex(hex[i], out c)) GsTheme.TryHex(DefaultHex[i], out c);
                c.a = 1f;
                _cols[i] = c;
            }
            for (int i = 0; i < 5; i++)
            {
                _priceLines[i] = Math.Max(0f, GsVars.F("ibP" + (i + 1), DefaultPriceLinesK[i]) * 1000f);
                _penLines[i] = Math.Max(0f, GsVars.F("ibN" + (i + 1), DefaultPenLines[i]));
            }
        }

        // ------------------------------------------------------------ 跳蚤价格表（服务端快照）
        static void FetchPrices()
        {
            _nextFetchAt = Time.unscaledTime + 4f;
            try
            {
                string resp = null, err = null;
                bool ok = GsServerClient.Post("/gamesense/flea/prices", "{}", out resp, out err);
                if (ok && TryApplyPrices(resp, "服务端"))
                    return;

                // 服务端还是旧进程（/gamesense/flea/prices 404）时，直接读本地快照兜底，
                // 免得物品背景一直空等；服务端重启后仍优先走接口。
                if (TryLoadLocalSnapshot()) return;
            }
            catch (Exception e)
            {
                if (!_errLogged)
                {
                    _errLogged = true;
                    Debug.LogWarning("[Gamesense] 物品背景：读取跳蚤价格表失败：" + e.Message);
                }
            }
        }

        static bool TryApplyPrices(string resp, string source)
        {
            var root = GsJson.Obj(GsJson.Parse(resp ?? ""));
            if (root == null) return false;
            object pv = null;
            if (!root.TryGetValue("prices", out pv) || pv == null) return false;
            return ApplyPriceMap(GsJson.Obj(pv), source);
        }

        static bool TryLoadLocalSnapshot()
        {
            string[] rels =
            {
                Path.Combine("SPT_Runtime", "user", "mods", "Gamesense", "FleaLivePrices.json"),
                Path.Combine("..", "SPT_Runtime", "user", "mods", "Gamesense", "FleaLivePrices.json"),
            };
            string data = Application.dataPath;
            for (int i = 0; i < rels.Length; i++)
            {
                try
                {
                    string p = Path.GetFullPath(Path.Combine(data, "..", rels[i]));
                    if (!File.Exists(p)) continue;
                    string text = File.ReadAllText(p);
                    var map = GsJson.Obj(GsJson.Parse(text));
                    if (ApplyPriceMap(map, "本地快照")) return true;
                }
                catch { }
            }
            return false;
        }

        static bool ApplyPriceMap(Dictionary<string, object> pd, string source)
        {
            if (pd == null || pd.Count == 0) return false;
            var map = new Dictionary<string, double>(pd.Count, StringComparer.Ordinal);
            foreach (var kv in pd)
            {
                double v = 0.0;
                if (kv.Value is double) v = (double)kv.Value;
                else
                {
                    try { v = Convert.ToDouble(kv.Value, CultureInfo.InvariantCulture); }
                    catch { continue; }
                }
                if (v > 0.0 && !double.IsNaN(v) && !double.IsInfinity(v)) map[kv.Key.ToLowerInvariant()] = v;
            }
            if (map.Count == 0) return false;
            _prices.Clear();
            foreach (var kv in map) _prices[kv.Key] = kv.Value;
            _priceVer++;
            _tierStamp = -1;
            _dbgOther = 0;
            RequestRefresh();
            Debug.Log("[Gamesense] 物品背景：跳蚤价格表已加载 " + map.Count + " 条（" + source + "）");
            return true;
        }

        // ------------------------------------------------------------ 实时刷新
        public static void RequestRefresh()
        {
            _pending = true;
        }

        public static void OnRowChanged(RowDef r)
        {
            if (r == null || string.IsNullOrEmpty(r.Key)) return;
            if (!r.Key.StartsWith("ib", StringComparison.Ordinal)) return;
            _cfgDirty = true;
            if (r.Key == "ibOn" && r.On)
            {
                // 重新打开时拉一次最新行情快照
                _prices.Clear();
                _nextFetchAt = 0f;
                _tierStamp = -1;
            }
            RequestRefresh();
        }

        /// <summary>由主循环每帧调用：只做开关状态/价格表拉取，不再周期性扫描/重刷所有物品格</summary>
        public static void Tick(float dt)
        {
            bool on = GsVars.B("ibOn", false);
            if (on && _prices.Count == 0 && Time.unscaledTime >= _nextFetchAt)
                FetchPrices();

            float now = Time.unscaledTime;
            if (on != _wasOn)
            {
                _wasOn = on;
                if (!on) RestoreAll();
                else RequestRefresh();
            }

            if (now >= _nextPrune)
            {
                _nextPrune = now + 15f;
                PruneViews();
            }

            if (!on || !_pending) return;
            if (now < _nextAt) return;
            _nextAt = now + 0.12f;
            _pending = false;
            RefreshAll();
        }

        static void RestoreAll()
        {
            try
            {
                EnsureCache();
                _curOn = false;
                if (_views.Count == 0) ScanExistingOnce();
                _deadTmp.Clear();
                foreach (var kv in _views)
                {
                    var v = kv.Value;
                    if (v == null) { _deadTmp.Add(kv.Key); continue; }
                    try { v.UpdateColor(); } catch { }
                }
                for (int i = 0; i < _deadTmp.Count; i++) _views.Remove(_deadTmp[i]);
            }
            catch { }
        }

        public static void RefreshAll()
        {
            try
            {
                if (_views.Count == 0) ScanExistingOnce();
                _deadTmp.Clear();
                foreach (var kv in _views)
                {
                    var v = kv.Value;
                    if (v == null) { _deadTmp.Add(kv.Key); continue; }
                    Apply(v);
                }
                for (int i = 0; i < _deadTmp.Count; i++) _views.Remove(_deadTmp[i]);
            }
            catch { }
        }
    }
}
#endif