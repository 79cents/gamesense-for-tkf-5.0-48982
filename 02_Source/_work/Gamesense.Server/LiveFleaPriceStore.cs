using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Generators.Ragfair;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Utils;

namespace Gamesense.Server;

[Injectable(InjectionType.Singleton)]
public sealed class LiveFleaPriceStore(
    ISptLogger<LiveFleaPriceStore> logger,
    TemplateTable templateTable,
    RagfairConfig ragfairConfig,
    RagfairOfferHolder ragfairOfferHolder,
    RagfairOfferService ragfairOfferService,
    RagfairOfferGenerator ragfairOfferGenerator,
    ModHelper modHelper) : IOnLoad
{
    private sealed record ProcessResult(Dictionary<string, double> Prices, int Fetched, int WithPrice, int Applied, int Skipped, int BoxRecalc, DateTime? DataTs);

    private const int HistoryCap = 10;
    private const string SourceUrl = "https://json.tarkov.dev/{0}/items";
    private const long MaxPullBytes = 67108864L;

    private static readonly HttpClient Http = CreateHttp();

    private readonly object _gate = new();
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private string _dir = string.Empty;
    private bool _enabled;
    private string _mode = "pve";
    private string _proxyPrefix = string.Empty;
    private Dictionary<MongoId, double> _originalPrices = new();
    private readonly HashSet<MongoId> _addedKeys = new();
    private bool _handbookOriginal = true;
    private bool _marketLive;
    private readonly List<FleaLiveSyncRecord> _history = new();

    private string ConfigPath => System.IO.Path.Combine(_dir, "FleaLiveConfig.json");
    private string LegacySnapshotPath => System.IO.Path.Combine(_dir, "FleaLivePrices.json");
    private string SnapshotPath(string mode) => System.IO.Path.Combine(_dir, $"FleaLivePrices.{mode}.json");
    private string HistoryPath => System.IO.Path.Combine(_dir, "FleaLiveHistory.json");

    private static HttpClient CreateHttp()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
    }

    private static bool IsZh(string? lang)
    {
        if (string.IsNullOrWhiteSpace(lang)) return false;
        var l = lang.Trim().ToLowerInvariant();
        return l == "zh" || l.StartsWith("zh-") || l == "ch" || l == "cn";
    }

    private static string LocText(string? lang, string zh, string en) => IsZh(lang) ? zh : en;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try { _dir = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly()); }
        catch { _dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty; }
        if (string.IsNullOrWhiteSpace(_dir)) _dir = System.IO.Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";

        LoadConfig();
        LoadHistory();
        _originalPrices = new Dictionary<MongoId, double>(templateTable.Prices);
        _handbookOriginal = ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice;

        MigrateLegacySnapshotIfNeeded();

        if (_enabled)
        {
            var snapshot = TryReadSnapshot(_mode);
            if (snapshot != null && snapshot.Count > 0)
            {
                ApplyLiveMap(snapshot);
                ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice = false;
                _marketLive = true;
                RegenerateOffers();
                AddHistory(new FleaLiveSyncRecord
                {
                    Type = "startupApply",
                    Ok = true,
                    Mode = _mode,
                    Applied = snapshot.Count,
                    Detail = "startup snapshot replay (offline)",
                    DetailZh = $"快照回放 {snapshot.Count} 条（零联网）",
                    DetailEn = $"Snapshot replayed: {snapshot.Count} entries (offline)"
                });
                logger.Info(ServerInfo.LogTag + $"FleaLive snapshot replayed ({_mode}): {snapshot.Count} entries (offline, offers regenerated)", null);
            }
            else
            {
                logger.Info(ServerInfo.LogTag + $"FleaLive enabled but no {_mode} snapshot yet; market stays vanilla until a sync", null);
            }
        }

        logger.Info(ServerInfo.LogTag + $"FleaLive loaded: enabled={_enabled} mode={_mode} history={_history.Count}", null);
        return Task.CompletedTask;
    }

    /// <summary>旧版共用 FleaLivePrices.json 按当前配置模式迁移为分模式文件，并剔掉原版基线价只保留 live 条目。</summary>
    private void MigrateLegacySnapshotIfNeeded()
    {
        try
        {
            if (!File.Exists(LegacySnapshotPath)) return;
            if (File.Exists(SnapshotPath("pve")) || File.Exists(SnapshotPath("regular"))) return;

            var raw = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(LegacySnapshotPath), ConfigIO.CamelCase);
            if (raw == null || raw.Count == 0) return;

            var live = new Dictionary<string, double>();
            foreach (var kv in raw)
            {
                if (!IsValidHex24(kv.Key)) continue;
                var tpl = new MongoId(kv.Key);
                if (!templateTable.Items.ContainsKey(tpl)) continue;
                if (_originalPrices.TryGetValue(tpl, out var baseline) && Math.Abs(baseline - kv.Value) < 0.001) continue;
                live[kv.Key.ToLowerInvariant()] = kv.Value;
            }
            if (live.Count == 0) return;

            PersistSnapshot(_mode, live);
            logger.Info(ServerInfo.LogTag + $"FleaLive migrated legacy snapshot to {_mode}: {live.Count} live entries (removed {raw.Count - live.Count} baseline entries)", null);
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + "FleaLive legacy snapshot migration failed (legacy file kept): " + ex.Message, null);
        }
    }

    public async Task<(bool Saved, string Message, FleaLiveView View)> ApplyConfigAsync(FleaLiveSyncPayload payload, CancellationToken ct)
    {
        payload ??= new FleaLiveSyncPayload();
        string lang = payload.Lang ?? "zh";
        string mode = (payload.Mode == "regular" || payload.Mode == "pve") ? payload.Mode! : "pve";
        bool enabled = payload.Enabled ?? _enabled;
        string oldMode;
        bool wasLive;

        lock (_gate)
        {
            oldMode = _mode;
            wasLive = _marketLive;
            _enabled = enabled;
            _mode = mode;
            if (payload.ProxyPrefix != null) _proxyPrefix = payload.ProxyPrefix.Trim();
            PersistConfig();
        }

        await _syncLock.WaitAsync(ct);
        try
        {
            string message;
            string modeName = ModeDisplay(mode);
            if (!enabled)
            {
                if (_marketLive)
                {
                    var sw = Stopwatch.StartNew();
                    RestoreVanillaPrices();
                    ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice = _handbookOriginal;
                    RegenerateOffers();
                    _marketLive = false;
                    AddHistory(new FleaLiveSyncRecord
                    {
                        Type = "disableRestore",
                        Ok = true,
                        Mode = mode,
                        Applied = _originalPrices.Count,
                        Detail = "disabled and restored vanilla prices",
                        DetailZh = "停用并还原 SPT 原版价格，挂单池已重生成",
                        DetailEn = "Disabled and restored vanilla prices; offers regenerated",
                        Ms = sw.Elapsed.TotalMilliseconds
                    });
                    message = LocText(lang,
                        "已停用：市场已还原为 SPT 原版价格，即时生效",
                        "Disabled: restored vanilla prices, effective now");
                }
                else
                {
                    message = LocText(lang, "已保存（市场维持原版行情）", "Saved (market stays vanilla)");
                }
            }
            else if (mode != oldMode)
            {
                var snapshot = TryReadSnapshot(mode);
                if (snapshot != null && snapshot.Count > 0)
                {
                    var sw = Stopwatch.StartNew();
                    ApplyLiveMap(snapshot);
                    ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice = false;
                    RegenerateOffers();
                    _marketLive = true;
                    AddHistory(new FleaLiveSyncRecord
                    {
                        Type = "modeSwitch",
                        Ok = true,
                        Mode = mode,
                        Applied = snapshot.Count,
                        Detail = $"switched to {mode} and applied its snapshot: {snapshot.Count}",
                        DetailZh = $"已切换到 {modeName} 并应用该模式快照 {snapshot.Count} 条，挂单池已重生成",
                        DetailEn = $"Switched to {modeName} and applied that mode's snapshot ({snapshot.Count} entries); offers regenerated",
                        Ms = sw.Elapsed.TotalMilliseconds
                    });
                    message = LocText(lang,
                        $"已切换到 {modeName}：已应用该模式快照 {snapshot.Count} 条，即时生效",
                        $"Switched to {modeName}: applied that mode's snapshot ({snapshot.Count} entries), effective now");
                }
                else
                {
                    if (_marketLive || wasLive)
                    {
                        RestoreVanillaPrices();
                        ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice = _handbookOriginal;
                        RegenerateOffers();
                    }
                    _marketLive = false;
                    message = LocText(lang,
                        $"已切换为 {modeName}：本地暂无该模式快照，市场已恢复原版；请点「立即同步」拉取该模式行情",
                        $"Switched to {modeName}: no snapshot for this mode yet, market restored to vanilla. Click Sync to pull this mode's prices.");
                }
            }
            else if (!_marketLive)
            {
                var snapshot = TryReadSnapshot(mode);
                if (snapshot != null && snapshot.Count > 0)
                {
                    var sw = Stopwatch.StartNew();
                    ApplyLiveMap(snapshot);
                    ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice = false;
                    RegenerateOffers();
                    _marketLive = true;
                    AddHistory(new FleaLiveSyncRecord
                    {
                        Type = "enableApply",
                        Ok = true,
                        Mode = mode,
                        Applied = snapshot.Count,
                        Detail = $"snapshot applied on enable: {snapshot.Count}",
                        DetailZh = $"启用并应用快照 {snapshot.Count} 条，挂单池已重生成",
                        DetailEn = $"Enabled and applied snapshot ({snapshot.Count} entries); offers regenerated",
                        Ms = sw.Elapsed.TotalMilliseconds
                    });
                    message = LocText(lang,
                        $"已启用：应用当前快照 {snapshot.Count} 条，即时生效",
                        $"Enabled: applied current snapshot ({snapshot.Count} entries), effective now");
                }
                else
                {
                    message = LocText(lang,
                        "已启用：尚无本地快照，市场维持原版；请点「立即同步」拉取行情",
                        "Enabled: no local snapshot yet; market stays vanilla until you click Sync");
                }
            }
            else
            {
                message = LocText(lang, "已保存（行情已处于快照状态）", "Saved (market already using snapshot prices)");
            }

            return (true, message, BuildView());
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private static string ModeDisplay(string mode) => mode == "regular" ? "PVP" : "PVE";

    public async Task<BasicResponse> SyncAsync(string? lang, CancellationToken ct)
    {
        if (!await _syncLock.WaitAsync(0, ct))
            return new BasicResponse { Ok = false, Message = LocText(lang, "已有同步进行中，请稍候。", "A sync is already running, please wait.") };

        try
        {
            var sw = Stopwatch.StartNew();
            string mode, proxyPrefix;
            bool enabled;
            lock (_gate)
            {
                mode = _mode;
                proxyPrefix = _proxyPrefix;
                enabled = _enabled;
            }

            if (proxyPrefix.Length > 0 && (!Uri.TryCreate(proxyPrefix, UriKind.Absolute, out var proxyUri) ||
                                         (proxyUri.Scheme != Uri.UriSchemeHttp && proxyUri.Scheme != Uri.UriSchemeHttps)))
            {
                return await FailAsync(sw, mode, lang,
                    "代理前缀非法（仅支持 http/https）·市场维持现状，零改动",
                    "Invalid proxy prefix (only http/https is allowed). Market unchanged.");
            }

            string baseUrl = $"https://json.tarkov.dev/{mode}/items";
            string url = proxyPrefix.Length == 0 ? baseUrl : proxyPrefix.TrimEnd('/') + "/" + baseUrl;
            string? json = null;
            string? err = null;
            for (int attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    logger.Info(ServerInfo.LogTag + $"FleaLive pulling ({mode}) {attempt}/2: {url}", null);
                    json = await PullCappedAsync(url, ct);
                    break;
                }
                catch (Exception ex)
                {
                    err = ex.GetType().Name + ": " + ex.Message;
                    if (attempt < 2) await Task.Delay(2000, ct);
                }
            }

            if (json == null)
            {
                return await FailAsync(sw, mode, lang,
                    $"拉取失败（{err}）·市场维持现状，零改动",
                    $"Fetch failed ({err}). Market unchanged.");
            }

            ProcessResult proc;
            try
            {
                proc = Process(json, mode);
            }
            catch (Exception ex)
            {
                return await FailAsync(sw, mode, lang,
                    $"解析/加工失败：{ex.Message}·市场维持现状，零改动",
                    $"Parse/process failed: {ex.Message}. Market unchanged.");
            }

            string dataTs = proc.DataTs?.ToLocalTime().ToString("HH:mm") ?? string.Empty;
            if (proc.Applied <= 0)
            {
                return await FailAsync(sw, mode, lang,
                    "拉取成功但没有任何本地物品匹配到有效报价 · 市场维持现状，零改动",
                    "Fetched successfully but no local items matched valid prices. Market unchanged.");
            }

            // 只有有效行情才落盘，避免零匹配把上一份好快照覆盖成空/基线数据
            bool snapshotSaved = PersistSnapshot(mode, proc.Prices);
            string modeName = ModeDisplay(mode);
            string detailZh = $"拉取 {proc.Fetched} · live 覆盖 {proc.Applied} · 跳过 {proc.Skipped} · 弹药盒重算 {proc.BoxRecalc}" +
                              (dataTs.Length > 0 ? $" · 数据时点 {dataTs}" : string.Empty);
            string detailEn = $"Fetched {proc.Fetched} · live applied {proc.Applied} · skipped {proc.Skipped} · ammo boxes recalculated {proc.BoxRecalc}" +
                              (dataTs.Length > 0 ? $" · data time {dataTs}" : string.Empty);

            if (enabled)
            {
                ApplyLiveMap(proc.Prices);
                ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice = false;
                RegenerateOffers();
                _marketLive = true;
                detailZh += " · 挂单池已重生成";
                detailEn += " · offers regenerated";
            }
            else
            {
                detailZh += $" · 已保存 {modeName} 快照未应用（未启用）";
                detailEn += $" · {modeName} snapshot saved but not applied (disabled)";
            }

            if (!snapshotSaved)
            {
                detailZh += " · 快照文件写入失败（价格仍已应用，离线回放仍用旧快照）";
                detailEn += " · snapshot file write failed (prices applied, offline replay keeps the previous snapshot)";
            }

            var rec = new FleaLiveSyncRecord
            {
                Type = "sync",
                Ok = true,
                Mode = mode,
                Applied = proc.Applied,
                DataTs = dataTs,
                Detail = detailEn,
                DetailZh = detailZh,
                DetailEn = detailEn,
                Ms = sw.Elapsed.TotalMilliseconds
            };
            AddHistory(rec);
            logger.Info(ServerInfo.LogTag + $"FleaLive sync ok ({sw.ElapsedMilliseconds}ms): {detailEn}", null);

            string msg = enabled
                ? LocText(lang, $"同步成功：live 覆盖 {proc.Applied} 条，挂单池已重生成", $"Sync succeeded: {proc.Applied} live prices applied, offers regenerated")
                : LocText(lang, $"已获取最新行情并保存快照（live 覆盖 {proc.Applied} 条）——当前未启用，开启后生效", $"Downloaded and saved snapshot ({proc.Applied} live prices) — disabled, enable it to apply");

            if (!snapshotSaved)
            {
                msg += LocText(lang,
                    "；注意：快照文件这次没写成功，价格已生效但离线回放还是用上一份快照，可再点一次同步",
                    "; note: the snapshot file could not be written this time, prices are applied but offline replay keeps the previous snapshot. Try syncing again");
            }
            return new BasicResponse { Ok = true, Message = msg, Count = proc.Applied, Applied = proc.Applied };
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task<BasicResponse> FailAsync(Stopwatch sw, string mode, string? lang, string zh, string en)
    {
        string detail = LocText(lang, zh, en);
        var rec = new FleaLiveSyncRecord
        {
            Type = "sync",
            Ok = false,
            Mode = mode,
            Detail = en,
            DetailZh = zh,
            DetailEn = en,
            Ms = sw.Elapsed.TotalMilliseconds
        };
        AddHistory(rec);
        logger.Warning(ServerInfo.LogTag + $"FleaLive sync failed ({sw.ElapsedMilliseconds}ms): {en}", null);
        await Task.CompletedTask;
        return new BasicResponse { Ok = false, Message = detail };
    }

    private static async Task<string> PullCappedAsync(string url, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        if (resp.Content.Headers.ContentLength is long declared && declared > MaxPullBytes)
            throw new InvalidOperationException($"response length {declared} exceeds {MaxPullBytes} bytes limit");

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buffer = new byte[65536];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            total += read;
            if (total > MaxPullBytes) throw new InvalidOperationException($"response exceeds {MaxPullBytes} bytes limit");
            await ms.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private ProcessResult Process(string json, string mode)
    {
        using var doc = JsonDocument.Parse(json);
        var items = doc.RootElement.GetProperty("data").GetProperty("items");

        // 只保存真正的 live 覆盖项（不再把整份原版基线价混进快照里）
        var live = new Dictionary<string, double>();
        int fetched = 0, withPrice = 0, applied = 0, skipped = 0, boxRecalc = 0;
        DateTime? dataTs = null;
        var boxes = new List<(string Tpl, JsonElement El)>();

        foreach (var prop in items.EnumerateObject())
        {
            fetched++;
            var value = prop.Value;
            if (!value.TryGetProperty("avg24hPrice", out var priceEl) ||
                priceEl.ValueKind != JsonValueKind.Number ||
                !double.IsFinite(priceEl.GetDouble()) || priceEl.GetDouble() <= 0)
            {
                if (IsAmmoBox(value)) boxes.Add((prop.Name, value));
                continue;
            }
            withPrice++;

            if (value.TryGetProperty("updated", out var updatedEl) && updatedEl.ValueKind == JsonValueKind.String &&
                DateTime.TryParse(updatedEl.GetString(), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var dt))
            {
                if (!dataTs.HasValue || dt > dataTs.Value) dataTs = dt;
            }

            string key = prop.Name.ToLowerInvariant();
            if (!(IsValidHex24(key) && templateTable.Items.ContainsKey(new MongoId(key))))
            {
                skipped++;
                continue;
            }
            live[key] = priceEl.GetDouble();
            applied++;
        }

        foreach (var (boxTpl, el) in boxes)
        {
            if (!el.TryGetProperty("containsItems", out var contains) || contains.ValueKind != JsonValueKind.Array || contains.GetArrayLength() == 0)
                continue;
            var first = contains[0];
            string? inner = first.TryGetProperty("item", out var itemEl) ? itemEl.GetString() : null;
            int count = first.TryGetProperty("count", out var countEl) && countEl.ValueKind == JsonValueKind.Number ? countEl.GetInt32() : 0;
            if (string.IsNullOrEmpty(inner) || count <= 0) continue;
            if (!IsValidHex24(inner) || !IsValidHex24(boxTpl)) continue;
            string innerKey = inner.ToLowerInvariant();
            string boxKey = boxTpl.ToLowerInvariant();
            double innerPrice;
            if (!live.TryGetValue(innerKey, out innerPrice) &&
                !_originalPrices.TryGetValue(new MongoId(innerKey), out innerPrice))
                continue;
            if (!templateTable.Items.ContainsKey(new MongoId(boxKey))) continue;
            live[boxKey] = innerPrice * count;
            boxRecalc++;
        }

        logger.Info(ServerInfo.LogTag + $"FleaLive processed ({mode}): entries {fetched} · priced {withPrice} · applied {applied} · skipped {skipped} · ammoBox {boxRecalc} · live {live.Count}", null);
        return new ProcessResult(live, fetched, withPrice, applied, skipped, boxRecalc, dataTs);
    }

    private static bool IsAmmoBox(JsonElement el)
    {
        if (!el.TryGetProperty("types", out var types) || types.ValueKind != JsonValueKind.Array) return false;
        foreach (var t in types.EnumerateArray())
            if (t.ValueKind == JsonValueKind.String && t.GetString() == "ammoBox") return true;
        return false;
    }

    private void ApplyLiveMap(Dictionary<string, double> map)
    {
        // 先还原原版价再套 live 覆盖，避免上一模式/上一轮快照里已不存在的条目残留
        RestoreVanillaPrices();
        ApplyMap(map);
    }

    private void ApplyMap(Dictionary<string, double> map)
    {
        int bad = 0;
        foreach (var kv in map)
        {
            if (!IsValidHex24(kv.Key)) { bad++; continue; }
            var tpl = new MongoId(kv.Key);
            if (!templateTable.Items.ContainsKey(tpl)) { bad++; continue; }
            if (!templateTable.Prices.ContainsKey(tpl)) _addedKeys.Add(tpl);
            templateTable.Prices[tpl] = kv.Value;
        }
        if (bad > 0) logger.Warning(ServerInfo.LogTag + $"FleaLive snapshot had {bad} invalid keys (skipped)", null);
    }

    private void RestoreVanillaPrices()
    {
        foreach (var added in _addedKeys) templateTable.Prices.Remove(added);
        _addedKeys.Clear();
        foreach (var kv in _originalPrices) templateTable.Prices[kv.Key] = kv.Value;
    }

    private void RegenerateOffers()
    {
        try
        {
            var stale = ragfairOfferHolder.GetStaleOfferIds();
            foreach (var offer in ragfairOfferHolder.GetOffers())
            {
                if (!offer.IsTraderOffer() && !offer.IsPlayerOffer() && !stale.Contains(offer.Id))
                    ragfairOfferHolder.FlagOfferAsExpired(offer.Id);
            }
            ragfairOfferService.RemoveExpiredOffers();
            ragfairOfferGenerator.GenerateDynamicOffers(null);
            logger.Info(ServerInfo.LogTag + "FleaLive offer pool regenerated", null);
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + $"FleaLive offer regeneration failed (prices still applied, offers will cycle out): {ex.GetType().Name}: {ex.Message}", null);
        }
    }

    public Dictionary<string, double> GetPriceSnapshot()
    {
        string mode;
        lock (_gate) { mode = _mode; }

        // 给物品背景/战局收益接口返回「原版基线 + 当前模式 live 覆盖」的完整价格表；
        // 快照文件本身只存 live 条目，避免把基线混进快照计数。
        var full = new Dictionary<string, double>(_originalPrices.Count);
        foreach (var kv in _originalPrices) full[kv.Key.ToString()] = kv.Value;
        var live = TryReadSnapshot(mode);
        if (live != null)
        {
            foreach (var kv in live) full[kv.Key.ToLowerInvariant()] = kv.Value;
        }
        return full;
    }

    public FleaLiveView BuildView()
    {
        string mode;
        lock (_gate) { mode = _mode; }
        int count = TryReadSnapshot(mode)?.Count ?? 0;

        lock (_gate)
        {
            var last = _history.FirstOrDefault(r => r.Ok && r.Type == "sync" && r.Mode == mode);
            return new FleaLiveView
            {
                Online = true,
                Enabled = _enabled,
                MarketLive = _marketLive,
                Mode = _mode,
                ProxyPrefix = _proxyPrefix,
                HasSnapshot = count > 0,
                SnapshotCount = count,
                LastSyncTime = last?.Time,
                DataTimestamp = last?.DataTs,
                LiveCover = last?.Applied,
                VanillaCount = _originalPrices.Count,
                History = _history.Select(r => new FleaLiveHistoryEntry
                {
                    Time = r.Time,
                    Type = r.Type,
                    Ok = r.Ok,
                    Mode = r.Mode,
                    Applied = r.Applied,
                    DataTs = r.DataTs,
                    Detail = r.Detail,
                    DetailZh = r.DetailZh,
                    DetailEn = r.DetailEn,
                    Ms = r.Ms
                }).ToList()
            };
        }
    }

    private FleaLiveSyncPayload CurrentPayload() => new()
    {
        Enabled = _enabled,
        Mode = _mode,
        ProxyPrefix = _proxyPrefix
    };

    private void LoadConfig()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return;
            var cfg = JsonSerializer.Deserialize<FleaLiveSyncPayload>(File.ReadAllText(ConfigPath), ConfigIO.CamelCase);
            if (cfg != null)
            {
                _enabled = cfg.Enabled ?? false;
                _mode = (cfg.Mode == "regular" || cfg.Mode == "pve") ? cfg.Mode! : "pve";
                _proxyPrefix = cfg.ProxyPrefix ?? string.Empty;
            }
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + "FleaLive config read failed, using defaults: " + ex.Message, null);
        }
    }

    private void PersistConfig()
    {
        try { ConfigIO.WriteAtomicReplace(ConfigPath, JsonSerializer.Serialize(CurrentPayload(), ConfigIO.CamelCase)); }
        catch (Exception ex) { logger.Warning(ServerInfo.LogTag + "FleaLive config write failed: " + ex.Message, null); }
    }

    private Dictionary<string, double>? TryReadSnapshot(string mode)
    {
        try
        {
            string path = SnapshotPath(mode);
            if (!File.Exists(path)) return null;
            var snapshot = JsonSerializer.Deserialize<Dictionary<string, double>>(File.ReadAllText(path), ConfigIO.CamelCase);
            return snapshot;
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + $"FleaLive {mode} snapshot read failed (treated as missing): " + ex.Message, null);
            return null;
        }
    }

    private bool PersistSnapshot(string mode, Dictionary<string, double> map)
    {
        try
        {
            ConfigIO.WriteAtomicReplace(SnapshotPath(mode), JsonSerializer.Serialize(map, ConfigIO.CamelCase));
            return true;
        }
        catch (Exception ex)
        {
            // 快照落盘失败不该让整次同步变成 500：价格本身已经拿到，照常应用
            logger.Warning(ServerInfo.LogTag + $"FleaLive {mode} snapshot write failed (prices will still be applied): " + ex.Message, null);
            return false;
        }
    }

    private void LoadHistory()
    {
        try
        {
            if (!File.Exists(HistoryPath)) return;
            var list = JsonSerializer.Deserialize<List<FleaLiveSyncRecord>>(File.ReadAllText(HistoryPath), ConfigIO.CamelCase);
            if (list != null) _history.AddRange(list.Take(HistoryCap));
        }
        catch (Exception ex)
        {
            logger.Warning(ServerInfo.LogTag + "FleaLive history read failed (treated as empty): " + ex.Message, null);
        }
    }

    private void AddHistory(FleaLiveSyncRecord rec)
    {
        rec.Time = DateTime.Now.ToString("MM-dd HH:mm");
        lock (_gate)
        {
            _history.Insert(0, rec);
            if (_history.Count > HistoryCap) _history.RemoveRange(HistoryCap, _history.Count - HistoryCap);
            try { ConfigIO.WriteAtomicReplace(HistoryPath, JsonSerializer.Serialize(_history, ConfigIO.CamelCase)); }
            catch (Exception ex) { logger.Warning(ServerInfo.LogTag + "FleaLive history write failed: " + ex.Message, null); }
        }
    }

    private static bool IsValidHex24(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length != 24) return false;
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!ok) return false;
        }
        return true;
    }
}