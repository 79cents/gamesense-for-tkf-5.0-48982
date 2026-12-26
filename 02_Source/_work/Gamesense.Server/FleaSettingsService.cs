using System.Globalization;
using System.Reflection;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Gamesense.Server;

/// <summary>
/// 跳蚤市场设置（对照 LostMod「跳蚤设置」移植）：
///   总开关 + 解除市场解锁等级 / 解除跳蚤黑名单 / 解除物品买卖等级限制 / 解除弹药专属限制 / 挂单名额拉满 / 价格护栏。
/// 「购买物带搜刮标记」是独立模块（PurchaseFirService，跳蚤页 flBuyFir）。
/// 所有改动都在服务端内存里的配置 / 模板表上做，启动时先拍一份基线快照，关掉开关按快照还原，
/// 不写 SPT 的 configs/*.json / db/*.json，不会弄脏玩家的原始文件。
/// </summary>
[Injectable(InjectionType.Singleton, TypePriority = 850000)]
public sealed class FleaSettingsService(
    ISptLogger<FleaSettingsService> logger,
    ModHelper modHelper,
    TemplateTable templateTable,
    RagfairConfig ragfairConfig,
    GlobalTable globalTable) : IOnLoad
{
    private sealed class StoredConfig
    {
        public bool Enabled { get; set; }
        public bool UnlockMarket { get; set; } = true;
        public bool UnlockBlacklist { get; set; } = true;
        public bool UnlockLevels { get; set; } = true;
        public bool UnlockAmmo { get; set; } = true;
        public bool OfferSlots { get; set; }
        public bool PriceGuard { get; set; } = true;
        public int PriceGuardLimit { get; set; } = DefaultLimit;
    }

    public const int DefaultLimit = 100_000_000;
    public const int MinLimit = 1_000_000;
    public const int MaxLimit = 1_000_000_000;

    private static readonly JsonSerializerOptions CfgWriteOpts = new(ConfigIO.CamelCase) { WriteIndented = true };

    private readonly object _gate = new();
    private string _dir = string.Empty;
    private string ConfigPath => System.IO.Path.Combine(_dir, "FleaSettings.json");

    // ---- 玩家请求的开关（落盘在 FleaSettings.json） ----
    private bool _enabled;
    private bool _unlockMarket = true;
    private bool _unlockBlacklist = true;
    private bool _unlockLevels = true;
    private bool _unlockAmmo = true;
    private bool _offerSlots;
    private bool _priceGuard = true;
    private int _priceGuardLimit = DefaultLimit;

    // ---- 价格护栏运行时状态（FilterOffers 在请求线程上读） ----
    private bool _guardActive;
    private int _guardLimit = DefaultLimit;
    private long _guardTotal;
    private int _guardWindowCount;
    private double _guardWindowMax;
    private long _guardWindowTicks;
    private string _guardWindowSample = string.Empty;

    // ---- 启动基线快照 ----
    private bool _captured;
    private bool _enableBsgListBase;
    private bool _enableCustomCatBase;
    private readonly HashSet<MongoId> _customBase = new();
    private readonly HashSet<MongoId> _baselineLocked = new();
    private readonly HashSet<MongoId> _keepCurrency = new();
    private readonly HashSet<MongoId> _customKeep = new();
    private readonly List<TemplateItem> _blacklistUnlockItems = new();
    private readonly List<(TemplateItem Item, bool CanSell, int Level)> _ammoBase = new();
    private readonly HashSet<MongoId> _ammoIds = new();
    private readonly List<(TemplateItem Item, int Value)> _levelTplBase = new();
    private readonly List<(int Index, int? Value)> _levelCatBase = new();
    private readonly List<(int Index, int? Value)> _ammoCatBase = new();
    private double _marketBase;
    private readonly List<(int Count, int Special)> _slotsBase = new();
    private int _slotsMaxCount;
    private int _slotsMaxSpecial;
    private bool _slotsCaptured;

    // ---- 补丁（在本程序集内 new + Enable，AbstractPatch 会校验调用方程序集） ----
    private FleaPriceGuardPatch? _guardPatch;
    private FleaUnlockPatch? _unlockPatch;
    private bool _guardMounted;
    private bool _unlockMounted;
    private int _unlockAnchorLogged;

    internal static FleaSettingsService? Instance { get; private set; }

    private static bool IsZh(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return false;
        var l = lang.Trim().ToLowerInvariant();
        return l == "zh" || l.StartsWith("zh-") || l == "ch" || l == "cn";
    }

    // ================================================================== 启动

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        Instance = this;

        try { _dir = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()); }
        catch { _dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty; }
        if (string.IsNullOrWhiteSpace(_dir)) _dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";

        lock (_gate)
        {
            LoadConfigLocked();
            CaptureBaselineLocked();
            MountPatchesLocked();
            ApplyAllLocked();
            SaveConfigLocked();
        }

        logger.Success(ServerInfo.LogTag +
            $"FleaSettings loaded: enabled={_enabled} market={_unlockMarket} blacklist={_unlockBlacklist} levels={_unlockLevels} ammo={_unlockAmmo} slots={_offerSlots} guard={_priceGuard}@{_priceGuardLimit:N0}; " +
            $"baseline locked={_baselineLocked.Count}, unlockable={_blacklistUnlockItems.Count}, keepCurrency={_keepCurrency.Count}, ammoItems={_ammoBase.Count}, " +
            $"levelTpl={_levelTplBase.Count}, levelCat={_levelCatBase.Count}, ammoCat={_ammoCatBase.Count}, " +
            $"marketBase={_marketBase}, slotsBase={_slotsBase.Count}(max {_slotsMaxCount}/{_slotsMaxSpecial})", null);
        return Task.CompletedTask;
    }

    private void MountPatchesLocked()
    {
        try
        {
            _unlockPatch ??= new FleaUnlockPatch();
            _unlockPatch.Enable();
            _unlockMounted = _unlockPatch.IsActive;
            if (!_unlockMounted) logger.Warning(ServerInfo.LogTag + "FleaUnlockPatch not active after Enable() — blacklist unlock relies on OnLoad only", null);
        }
        catch (Exception ex)
        {
            _unlockMounted = false;
            logger.Error(ServerInfo.LogTag + "FleaUnlockPatch mount failed (blacklist unlock still applied at OnLoad): " + ex.Message, null);
        }

        try
        {
            _guardPatch ??= new FleaPriceGuardPatch();
            if (_guardActive || _guardMounted)
            {
                _guardPatch.Enable();
                _guardMounted = _guardPatch.IsActive;
                if (!_guardMounted) logger.Warning(ServerInfo.LogTag + "FleaPriceGuardPatch not active after Enable()", null);
            }
        }
        catch (Exception ex)
        {
            _guardMounted = false;
            logger.Error(ServerInfo.LogTag + "FleaPriceGuardPatch construct failed: " + ex.Message, null);
        }
    }

    // ================================================================== 基线快照

    private void CaptureBaselineLocked()
    {
        if (_captured) return;
        _captured = true;

        var blacklist = ragfairConfig.Dynamic.Blacklist;
        _enableBsgListBase = blacklist.EnableBsgList;
        _enableCustomCatBase = blacklist.EnableCustomItemCategoryList;
        _customBase.Clear();
        foreach (var id in blacklist.Custom) _customBase.Add(id);

        // 1) 开服时跳蚤不可上架的物品（黑名单基线）
        foreach (var item in templateTable.Items.Values)
        {
            var p = item.Properties;
            if (p != null && !p.CanSellOnRagfair) _baselineLocked.Add(item.Id);
        }

        // 2) 货币必须留在黑名单里（钱不能挂跳蚤）
        foreach (var item in templateTable.Items.Values)
        {
            var p = item.Properties;
            if (p != null && p.IsRagfairCurrency == true && _baselineLocked.Contains(item.Id)) _keepCurrency.Add(item.Id);
        }

        // 2.5) 原版 Custom 里本就应该继续保留的特殊项（货币 / 狗牌 / 剧情 / 未知模板）
        _customKeep.Clear();
        foreach (var id in _customBase)
        {
            if (_keepCurrency.Contains(id)) { _customKeep.Add(id); continue; }
            if (!templateTable.Items.TryGetValue(id, out var customItem)) { _customKeep.Add(id); continue; }
            if (customItem.IsDogtag() || customItem.IsStoryItem()) _customKeep.Add(id);
        }

        // 2.6) 弹药与弹药盒基线（“解除弹药限制”现在直接解除这些物品的上架限制）
        _ammoBase.Clear();
        _ammoIds.Clear();
        foreach (var item in templateTable.Items.Values)
        {
            var p = item.Properties;
            if (p == null) continue;
            if (item.Parent != BaseClasses.AMMO && item.Parent != BaseClasses.AMMO_BOX) continue;
            if (_keepCurrency.Contains(item.Id) || item.IsDogtag() || item.IsStoryItem()) continue;
            _ammoBase.Add((item, p.CanSellOnRagfair, p.RagfairLevelToTrade));
            _ammoIds.Add(item.Id);
        }

        // 3) 解锁候选：手册里有 + 基线锁定 + 非货币 + 非狗牌/剧情
        var seen = new HashSet<MongoId>();
        foreach (var h in templateTable.Handbook.Items)
        {
            if (!seen.Add(h.Id)) continue;
            if (!templateTable.Items.TryGetValue(h.Id, out var item)) continue;
            if (!_baselineLocked.Contains(item.Id)) continue;
            if (_keepCurrency.Contains(item.Id)) continue;
            if (item.Properties == null) continue;
            if (item.IsDogtag() || item.IsStoryItem()) continue;
            _blacklistUnlockItems.Add(item);
        }

        // 4) 物品/类别等级门槛（正数）与弹药永久锁定（负数）
        foreach (var item in templateTable.Items.Values)
        {
            var p = item.Properties;
            if (p != null && p.RagfairLevelToTrade > 0) _levelTplBase.Add((item, p.RagfairLevelToTrade));
        }
        var cats = templateTable.Handbook.Categories;
        for (int i = 0; i < cats.Count; i++)
        {
            int? v = cats[i].RagfairLevelToTrade;
            if (v.GetValueOrDefault() > 0) _levelCatBase.Add((i, v));
            else if (v.GetValueOrDefault() < 0) _ammoCatBase.Add((i, v));
        }

        // 5) 市场解锁等级
        _marketBase = globalTable.Configuration.RagFair.MinUserLevel;

        // 6) 挂单名额表
        try
        {
            var list = globalTable.Configuration.RagFair.MaxActiveOfferCount;
            if (list != null)
            {
                foreach (var e in list)
                {
                    _slotsBase.Add((e.Count, e.CountForSpecialEditions));
                    if (e.Count > _slotsMaxCount) _slotsMaxCount = e.Count;
                    if (e.CountForSpecialEditions > _slotsMaxSpecial) _slotsMaxSpecial = e.CountForSpecialEditions;
                }
            }
            _slotsCaptured = _slotsBase.Count > 0 && _slotsMaxCount > 0;
        }
        catch (Exception ex)
        {
            _slotsCaptured = false;
            _slotsBase.Clear();
            logger.Error(ServerInfo.LogTag + "MaxActiveOfferCount snapshot failed (offer slots switch disabled): " + ex.Message, null);
        }
    }

    // ================================================================== 应用（幂等：每次都按基线 + 目标值重算）

    private void ApplyAllLocked()
    {
        bool on = _enabled;
        bool blacklistOn = on && _unlockBlacklist;
        bool levelsOn = on && _unlockLevels;
        bool ammoOn = on && _unlockAmmo;
        ApplyBlacklistLocked(blacklistOn, ammoOn);
        ApplyLevelsLocked(levelsOn);
        ApplyAmmoLocked(ammoOn, levelsOn);
        ApplyMarketLocked(on && _unlockMarket);
        ApplySlotsLocked(on && _offerSlots && _slotsCaptured);

        _guardActive = on && _priceGuard;
        _guardLimit = _priceGuardLimit;
        if (_guardActive && !_guardMounted) MountGuardLocked();
    }

    private void ApplyBlacklistLocked(bool on, bool ammoOn)
    {
        var bl = ragfairConfig.Dynamic.Blacklist;

        // 黑名单解锁与弹药解锁激活时都保留 SPT 的 CanSellOnRagfair 校验，
        // 只放开我们应该放开的模板；狗牌/剧情/非手册物品仍由原字段拦截。
        bl.EnableBsgList = (on || ammoOn) ? true : _enableBsgListBase;

        bl.Custom.Clear();
        if (!on && !ammoOn)
        {
            foreach (var id in _customBase) bl.Custom.Add(id);
        }
        else if (on)
        {
            // 黑名单解锁：只保留货币/狗牌/剧情等特殊项，原版 8 个自定义黑名单物品全部移出
            foreach (var id in _customKeep) bl.Custom.Add(id);
            foreach (var id in _keepCurrency) bl.Custom.Add(id);
        }
        else
        {
            // 仅弹药解锁：保留非弹药的自定义黑名单项
            foreach (var id in _customBase)
            {
                if (!_ammoIds.Contains(id)) bl.Custom.Add(id);
            }
            foreach (var id in _keepCurrency) bl.Custom.Add(id);
        }

        // 非弹药的手册解锁项跟随黑名单开关
        foreach (var item in _blacklistUnlockItems)
        {
            if (item.Properties == null || _ammoIds.Contains(item.Id)) continue;
            item.Properties.CanSellOnRagfair = on;
        }

        // 弹药/弹药盒：基线锁定项由黑名单或弹药开关任一放行；基线可售项保持 true
        foreach (var (item, baseCanSell, _) in _ammoBase)
        {
            if (item.Properties == null) continue;
            if (!baseCanSell)
                item.Properties.CanSellOnRagfair = on || ammoOn;
            else
                item.Properties.CanSellOnRagfair = baseCanSell;
        }
    }

    private void ApplyLevelsLocked(bool on)
    {
        foreach (var (item, value) in _levelTplBase)
        {
            if (item.Properties != null) item.Properties.RagfairLevelToTrade = on ? 0 : value;
        }
        var cats = templateTable.Handbook.Categories;
        foreach (var (index, value) in _levelCatBase)
        {
            if (index >= 0 && index < cats.Count) cats[index].RagfairLevelToTrade = on ? 0 : value;
        }
    }

    private void ApplyAmmoLocked(bool on, bool levelsOn)
    {
        // 弹药/弹药盒的模板等级门槛：等级解锁或弹药解锁任一开都清零，否则还原基线
        foreach (var (item, _, baseLevel) in _ammoBase)
        {
            if (item.Properties != null)
                item.Properties.RagfairLevelToTrade = (on || levelsOn) ? 0 : baseLevel;
        }
        // 旧数据里的负值类别（永封弹药）仍兼容清零；同时关掉自定义类别闸
        var cats = templateTable.Handbook.Categories;
        foreach (var (index, value) in _ammoCatBase)
        {
            if (index >= 0 && index < cats.Count) cats[index].RagfairLevelToTrade = on ? 0 : value;
        }
        ragfairConfig.Dynamic.Blacklist.EnableCustomItemCategoryList = on ? false : _enableCustomCatBase;
    }

    private void ApplyMarketLocked(bool on)
    {
        globalTable.Configuration.RagFair.MinUserLevel = on ? 1.0 : _marketBase;
    }

    private void ApplySlotsLocked(bool on)
    {
        if (!_slotsCaptured) return;
        var list = globalTable.Configuration.RagFair.MaxActiveOfferCount;
        int n = Math.Min(list.Count, _slotsBase.Count);
        for (int i = 0; i < n; i++)
        {
            list[i].Count = on ? _slotsMaxCount : _slotsBase[i].Count;
            list[i].CountForSpecialEditions = on ? _slotsMaxSpecial : _slotsBase[i].Special;
        }
    }

    private void MountGuardLocked()
    {
        if (_guardPatch == null) return;
        try
        {
            _guardPatch.Enable();
            _guardMounted = _guardPatch.IsActive;
            if (_guardMounted) logger.Success(ServerInfo.LogTag + $"FleaPriceGuard mounted (limit {_guardLimit:N0} RUB)", null);
            else logger.Error(ServerInfo.LogTag + "FleaPriceGuard patch not active after Enable()", null);
        }
        catch (Exception ex)
        {
            _guardMounted = false;
            logger.Error(ServerInfo.LogTag + "FleaPriceGuard mount failed: " + ex.Message, null);
        }
    }

    /// <summary>RagfairPriceService.Load() 之后再由补丁调一次：保证解锁在 SPT 初始化完价格表之后仍成立。</summary>
    internal void OnPriceServiceLoaded()
    {
        lock (_gate)
        {
            if (_captured) ApplyAllLocked();
        }
        if (Interlocked.Exchange(ref _unlockAnchorLogged, 1) == 0)
            logger.Info(ServerInfo.LogTag + "flea unlock pass applied after RagfairPriceService.Load", null);
    }

    // ================================================================== 价格护栏过滤

    /// <summary>由 FleaPriceGuardPatch 在 RagfairController.GetOffersForSearchType 返回后调用：剔除超过上限的非玩家挂单，后续分类统计/排序/分页基于过滤后的列表。</summary>
    internal void FilterOffers(IList<RagfairOffer>? offers)
    {
        if (offers == null || offers.Count == 0) return;

        bool active;
        int limit;
        lock (_gate)
        {
            active = _guardActive;
            limit = _guardLimit;
        }
        if (!active) return;

        int intercepted = 0;
        double maxCost = 0;
        string sample = string.Empty;

        for (int i = offers.Count - 1; i >= 0; i--)
        {
            var offer = offers[i];
            if (offer == null || offer.IsPlayerOffer()) continue;
            double cost = offer.RequirementsCost.GetValueOrDefault();
            if (cost <= limit) continue;
            offers.RemoveAt(i);
            intercepted++;
            if (cost > maxCost)
            {
                maxCost = cost;
                sample = offer.Id.ToString();
            }
        }

        if (intercepted <= 0) return;
        RecordIntercepted(intercepted, maxCost, sample);
    }

    private void RecordIntercepted(int count, double maxCost, string sample)
    {
        int flushCount = 0;
        double flushMax = 0;
        long total = 0;
        string flushSample = string.Empty;
        int limitSnap;

        lock (_gate)
        {
            limitSnap = _guardLimit;
            _guardTotal += count;
            long now = DateTime.UtcNow.Ticks;
            bool roll = _guardWindowTicks == 0L || now - _guardWindowTicks >= TimeSpan.FromSeconds(10).Ticks;
            if (roll)
            {
                flushCount = _guardWindowCount;
                flushMax = _guardWindowMax;
                flushSample = _guardWindowSample;
                _guardWindowTicks = now;
                _guardWindowCount = count;
                _guardWindowMax = maxCost;
                _guardWindowSample = sample;
                if (flushCount > 0) total = _guardTotal;
            }
            else
            {
                _guardWindowCount += count;
                if (maxCost > _guardWindowMax)
                {
                    _guardWindowMax = maxCost;
                    _guardWindowSample = sample;
                }
            }
        }

        if (flushCount > 0)
            logger.Info(ServerInfo.LogTag +
                $"FleaPriceGuard intercepted {flushCount} offer(s) above limit {limitSnap:N0} RUB (max {flushMax:N0}, e.g. {flushSample}); total {total:N0}", null);
    }

    // ================================================================== 对外：读取 / 应用

    public FleaSettingsView Snapshot()
    {
        lock (_gate)
        {
            return new FleaSettingsView
            {
                Enabled = _enabled,
                UnlockMarket = _unlockMarket,
                UnlockBlacklist = _unlockBlacklist,
                UnlockLevels = _unlockLevels,
                UnlockAmmo = _unlockAmmo,
                OfferSlots = _offerSlots,
                PriceGuard = _priceGuard,
                PriceGuardLimit = _priceGuardLimit
            };
        }
    }

    public void Fill(FleaLiveView view)
    {
        view.FleaSettings = Snapshot();
    }

    /// <summary>带任何设置字段 = 应用并保存；只带 lang（全是 null）= 只读当前设置。</summary>
    public FleaSettingsResponse ApplyOrGet(FleaSettingsPayload? payload)
    {
        payload ??= new FleaSettingsPayload();
        bool hasAny = payload.Enabled.HasValue || payload.UnlockMarket.HasValue || payload.UnlockBlacklist.HasValue ||
                      payload.UnlockLevels.HasValue || payload.UnlockAmmo.HasValue || payload.OfferSlots.HasValue ||
                      payload.PriceGuard.HasValue || payload.PriceGuardLimit.HasValue;

        if (!hasAny)
            return new FleaSettingsResponse { Ok = true, Saved = false, Message = string.Empty, Settings = Snapshot() };

        string lang = payload.Lang ?? "zh";
        string message;
        lock (_gate)
        {
            _enabled = payload.Enabled ?? _enabled;
            _unlockMarket = payload.UnlockMarket ?? _unlockMarket;
            _unlockBlacklist = payload.UnlockBlacklist ?? _unlockBlacklist;
            _unlockLevels = payload.UnlockLevels ?? _unlockLevels;
            _unlockAmmo = payload.UnlockAmmo ?? _unlockAmmo;
            _offerSlots = payload.OfferSlots ?? _offerSlots;
            _priceGuard = payload.PriceGuard ?? _priceGuard;
            int lim = payload.PriceGuardLimit ?? _priceGuardLimit;
            _priceGuardLimit = Math.Clamp(lim, MinLimit, MaxLimit);

            ApplyAllLocked();
            SaveConfigLocked();
            message = BuildMessageLocked(lang);
        }

        logger.Info(ServerInfo.LogTag +
            $"FleaSettings applied: enabled={_enabled} market={_unlockMarket} blacklist={_unlockBlacklist} levels={_unlockLevels} ammo={_unlockAmmo} slots={_offerSlots} guard={_priceGuard}@{_priceGuardLimit:N0}", null);
        return new FleaSettingsResponse { Ok = true, Saved = true, Message = message, Settings = Snapshot() };
    }

    private string BuildMessageLocked(string? lang)
    {
        bool zh = IsZh(lang);
        string num(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

        if (!_enabled)
            return zh
                ? "已保存并生效：跳蚤设置总开关已关闭，全部恢复原版"
                : "Saved and applied: master switch off, everything restored to vanilla";

        var parts = new List<string>();
        if (_unlockMarket) parts.Add(zh ? "市场 1 级可用" : "market L1");
        if (_unlockBlacklist) parts.Add(zh ? $"黑名单解锁 {num(_blacklistUnlockItems.Count)} 项" : $"blacklist +{num(_blacklistUnlockItems.Count)}");
        if (_unlockLevels) parts.Add(zh ? $"等级门槛解除 {num(_levelTplBase.Count + _levelCatBase.Count)} 项" : $"level gates +{num(_levelTplBase.Count + _levelCatBase.Count)}");
        if (_unlockAmmo) parts.Add(zh ? $"弹药解锁 {num(_ammoBase.Count)} 项" : $"ammo unlocked {num(_ammoBase.Count)}");
        if (_offerSlots && _slotsCaptured) parts.Add(zh ? $"挂单名额 {_slotsMaxCount}" : $"offer slots {_slotsMaxCount}");
        if (_priceGuard) parts.Add((zh ? "价格护栏 " : "price guard ") + num(_priceGuardLimit) + " ₽");

        if (parts.Count == 0)
            return zh
                ? "已保存：总开关已开，但子开关全部关闭——没有启用任何改动"
                : "Saved: master is on but every sub-switch is off — nothing changed";

        return (zh ? "已保存并生效：" : "Saved and applied: ") + string.Join(zh ? "、" : ", ", parts);
    }

    // ================================================================== 配置文件

    private void LoadConfigLocked()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return;
            var cfg = JsonSerializer.Deserialize<StoredConfig>(File.ReadAllText(ConfigPath), ConfigIO.CamelCase);
            if (cfg == null) return;
            _enabled = cfg.Enabled;
            _unlockMarket = cfg.UnlockMarket;
            _unlockBlacklist = cfg.UnlockBlacklist;
            _unlockLevels = cfg.UnlockLevels;
            _unlockAmmo = cfg.UnlockAmmo;
            _offerSlots = cfg.OfferSlots;
            _priceGuard = cfg.PriceGuard;
            _priceGuardLimit = Math.Clamp(cfg.PriceGuardLimit <= 0 ? DefaultLimit : cfg.PriceGuardLimit, MinLimit, MaxLimit);
        }
        catch (Exception ex)
        {
            logger.Error(ServerInfo.LogTag + "FleaSettings.json read failed, falling back to defaults: " + ex.Message, null);
        }
    }

    private void SaveConfigLocked()
    {
        try
        {
            var cfg = new StoredConfig
            {
                Enabled = _enabled,
                UnlockMarket = _unlockMarket,
                UnlockBlacklist = _unlockBlacklist,
                UnlockLevels = _unlockLevels,
                UnlockAmmo = _unlockAmmo,
                OfferSlots = _offerSlots,
                PriceGuard = _priceGuard,
                PriceGuardLimit = _priceGuardLimit
            };
            ConfigIO.WriteAtomicReplace(ConfigPath, JsonSerializer.Serialize(cfg, CfgWriteOpts));
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + "FleaSettings.json write failed: " + ex.Message, null);
        }
    }
}