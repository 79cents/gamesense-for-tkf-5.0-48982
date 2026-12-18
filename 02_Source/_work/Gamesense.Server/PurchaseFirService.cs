using System.Reflection;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace Gamesense.Server;

/// <summary>
/// 跳蚤市场购买物是否标为「战局中发现」(FiR / 对勾)。
/// 走的是 SPT 自带的 ragfair.dynamic.purchasesAreFoundInRaid —— 购买时由 TradeController
/// 每次实时读这个配置，所以改内存值立即生效，不用重启、不用改 configs/ragfair.json。
/// 关掉时还原成服务器启动时的原值，不会把玩家自己的配置改坏。
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class PurchaseFirService(
    ISptLogger<PurchaseFirService> logger,
    RagfairConfig ragfairConfig,
    ModHelper modHelper) : IOnLoad
{
    private sealed class StoredConfig
    {
        public bool Enabled { get; set; }
    }

    private readonly object _gate = new();
    private string _dir = string.Empty;
    private bool _enabled;
    private bool _vanilla;

    private string ConfigPath => System.IO.Path.Combine(_dir, "PurchaseFir.json");

    private static bool IsZh(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return false;
        var l = lang.Trim().ToLowerInvariant();
        return l == "zh" || l.StartsWith("zh-") || l == "ch" || l == "cn";
    }

    private static string LocText(string? lang, string zh, string en) => IsZh(lang) ? zh : en;

    public bool Enabled => _enabled;

    public bool Active => ragfairConfig.Dynamic.PurchasesAreFoundInRaid;

    public bool Vanilla => _vanilla;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try { _dir = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()); }
        catch { _dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty; }
        if (string.IsNullOrWhiteSpace(_dir)) _dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";

        _vanilla = ragfairConfig.Dynamic.PurchasesAreFoundInRaid;

        lock (_gate)
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var cfg = JsonSerializer.Deserialize<StoredConfig>(File.ReadAllText(ConfigPath), ConfigIO.CamelCase);
                    _enabled = cfg?.Enabled ?? false;
                }
            }
            catch (Exception ex)
            {
                logger.Warning(ServerInfo.LogTag + "PurchaseFir config read failed, using default: " + ex.Message, null);
            }

            if (_enabled) ragfairConfig.Dynamic.PurchasesAreFoundInRaid = true;
        }

        logger.Info(ServerInfo.LogTag + $"PurchaseFir loaded: enabled={_enabled} active={Active} vanilla={_vanilla}", null);
        return Task.CompletedTask;
    }

    public PurchaseFirResponse Apply(PurchaseFirPayload payload)
    {
        string lang = payload.Lang ?? "zh";

        lock (_gate)
        {
            bool enabled = payload.Enabled ?? _enabled;
            _enabled = enabled;
            ragfairConfig.Dynamic.PurchasesAreFoundInRaid = enabled ? true : _vanilla;

            try { ConfigIO.WriteAtomicReplace(ConfigPath, JsonSerializer.Serialize(new StoredConfig { Enabled = enabled }, ConfigIO.CamelCase)); }
            catch (Exception ex) { logger.Warning(ServerInfo.LogTag + "PurchaseFir config write failed: " + ex.Message, null); }

            string message = enabled
                ? LocText(lang,
                    "已开启：现在从跳蚤市场买到的物品都标为「战局中发现」（带对勾），即时生效",
                    "Enabled: items bought on the flea market are now marked Found in Raid (with the check mark), effective immediately")
                : LocText(lang,
                    "已关闭：跳蚤市场购买物恢复为不带「战局中发现」标记",
                    "Disabled: flea market purchases are no longer marked Found in Raid");

            logger.Info(ServerInfo.LogTag + $"PurchaseFir set: enabled={_enabled} active={Active}", null);
            return new PurchaseFirResponse { Ok = true, Enabled = _enabled, Active = Active, Message = message };
        }
    }

    /// <summary>把当前状态填进跳蚤行情视图，客户端打开页面时一次请求就能回填所有开关。</summary>
    public void Fill(FleaLiveView view)
    {
        view.BuyFir = _enabled;
        view.BuyFirActive = Active;
        view.BuyFirVanilla = _vanilla;
    }
}