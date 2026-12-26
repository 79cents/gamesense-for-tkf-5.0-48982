using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Utils;

namespace Gamesense.Server;

public static class ServerInfo
{
    public const string Version = "1.0.0";
    public const int ApiVersion = 1;
    public const string LogTag = "[Gamesense.Server] ";
}

public class EmptyRequest : IRequestData
{
}

public class HealthResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("name")] public string Name { get; set; } = "Gamesense.Server";
    [JsonPropertyName("version")] public string Version { get; set; } = ServerInfo.Version;
    [JsonPropertyName("api")] public int Api { get; set; } = ServerInfo.ApiVersion;
    [JsonPropertyName("spt")] public string Spt { get; set; } = "5.0.0";
    [JsonPropertyName("features")] public string[] Features { get; set; } = { "give", "flea_live", "purchase_fir", "flea_settings", "flea_prices", "hideout_materials" };
}

public class HideoutMaterialsRequest : IRequestData
{
    [JsonPropertyName("lang")] public string? Lang { get; set; }
}

public class HideoutMaterialEntry
{
    [JsonPropertyName("tpl")] public string Tpl { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("count")] public int Count { get; set; }
}

public class HideoutMaterialsResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    [JsonPropertyName("areas")] public int Areas { get; set; }
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("items")] public List<HideoutMaterialEntry> Items { get; set; } = new();
}

public class FleaPricesResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("prices")] public Dictionary<string, double> Prices { get; set; } = new();
}

public class GiveRequest : IRequestData
{
    [JsonPropertyName("tpl")] public string? Tpl { get; set; }
    [JsonPropertyName("count")] public int? Count { get; set; }
    [JsonPropertyName("fir")] public bool? Fir { get; set; }
    [JsonPropertyName("lang")] public string? Lang { get; set; }
    [JsonPropertyName("kind")] public string? Kind { get; set; }
    [JsonPropertyName("buildId")] public string? BuildId { get; set; }
}

public class BasicResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("applied")] public int? Applied { get; set; }
}

public class ItemsRequest : IRequestData
{
    [JsonPropertyName("lang")] public string? Lang { get; set; }
}

public class ItemListEntry
{
    [JsonPropertyName("tpl")] public string Tpl { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("short")] public string Short { get; set; } = string.Empty;
    [JsonPropertyName("cat")] public string Cat { get; set; } = string.Empty;
    [JsonPropertyName("w")] public int W { get; set; } = 1;
    [JsonPropertyName("h")] public int H { get; set; } = 1;
    [JsonPropertyName("price")] public double Price { get; set; }
}

public class ItemCategoryEntry
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("parent")] public string Parent { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("icon")] public string Icon { get; set; } = string.Empty;
    [JsonPropertyName("count")] public int Count { get; set; }
}

public class ItemCatalogView
{
    public List<ItemListEntry> Items { get; set; } = new();
    public List<ItemCategoryEntry> Categories { get; set; } = new();
    public Dictionary<string, string> Icons { get; set; } = new();
}

public class ItemsResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("items")] public List<ItemListEntry> Items { get; set; } = new();
    [JsonPropertyName("categories")] public List<ItemCategoryEntry> Categories { get; set; } = new();
    [JsonPropertyName("icons")] public Dictionary<string, string> Icons { get; set; } = new();
}

public class FleaLiveSyncPayload : IRequestData
{
    [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
    [JsonPropertyName("mode")] public string? Mode { get; set; }
    [JsonPropertyName("proxyPrefix")] public string? ProxyPrefix { get; set; }
    [JsonPropertyName("lang")] public string? Lang { get; set; }
}

public class FleaLiveSyncRecord
{
    public string Time { get; set; } = string.Empty;
    public string Type { get; set; } = "sync";
    public bool Ok { get; set; }
    public string Mode { get; set; } = string.Empty;
    public int Applied { get; set; }
    public string DataTs { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string DetailZh { get; set; } = string.Empty;
    public string DetailEn { get; set; } = string.Empty;
    public double Ms { get; set; }
}

public class FleaLiveHistoryEntry
{
    [JsonPropertyName("time")] public string Time { get; set; } = string.Empty;
    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("mode")] public string Mode { get; set; } = string.Empty;
    [JsonPropertyName("applied")] public int Applied { get; set; }
    [JsonPropertyName("dataTs")] public string DataTs { get; set; } = string.Empty;
    [JsonPropertyName("detail")] public string Detail { get; set; } = string.Empty;
    [JsonPropertyName("detailZh")] public string DetailZh { get; set; } = string.Empty;
    [JsonPropertyName("detailEn")] public string DetailEn { get; set; } = string.Empty;
    [JsonPropertyName("ms")] public double Ms { get; set; }
}

public class FleaLiveView
{
    [JsonPropertyName("online")] public bool Online { get; set; }
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("marketLive")] public bool MarketLive { get; set; }
    [JsonPropertyName("mode")] public string Mode { get; set; } = "pve";
    [JsonPropertyName("proxyPrefix")] public string ProxyPrefix { get; set; } = string.Empty;
    [JsonPropertyName("hasSnapshot")] public bool HasSnapshot { get; set; }
    [JsonPropertyName("snapshotCount")] public int SnapshotCount { get; set; }
    [JsonPropertyName("lastSyncTime")] public string? LastSyncTime { get; set; }
    [JsonPropertyName("dataTimestamp")] public string? DataTimestamp { get; set; }
    [JsonPropertyName("liveCover")] public int? LiveCover { get; set; }
    [JsonPropertyName("vanillaCount")] public int VanillaCount { get; set; }
    [JsonPropertyName("history")] public List<FleaLiveHistoryEntry> History { get; set; } = new();
    [JsonPropertyName("buyFir")] public bool BuyFir { get; set; }
    [JsonPropertyName("buyFirActive")] public bool BuyFirActive { get; set; }
    [JsonPropertyName("buyFirVanilla")] public bool BuyFirVanilla { get; set; }
    [JsonPropertyName("fleaSettings")] public FleaSettingsView? FleaSettings { get; set; }
}

public class FleaSettingsView
{
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("unlockMarket")] public bool UnlockMarket { get; set; }
    [JsonPropertyName("unlockBlacklist")] public bool UnlockBlacklist { get; set; }
    [JsonPropertyName("unlockLevels")] public bool UnlockLevels { get; set; }
    [JsonPropertyName("unlockAmmo")] public bool UnlockAmmo { get; set; }
    [JsonPropertyName("offerSlots")] public bool OfferSlots { get; set; }
    [JsonPropertyName("priceGuard")] public bool PriceGuard { get; set; }
    [JsonPropertyName("priceGuardLimit")] public int PriceGuardLimit { get; set; }
}

public class FleaSettingsPayload : IRequestData
{
    [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
    [JsonPropertyName("unlockMarket")] public bool? UnlockMarket { get; set; }
    [JsonPropertyName("unlockBlacklist")] public bool? UnlockBlacklist { get; set; }
    [JsonPropertyName("unlockLevels")] public bool? UnlockLevels { get; set; }
    [JsonPropertyName("unlockAmmo")] public bool? UnlockAmmo { get; set; }
    [JsonPropertyName("offerSlots")] public bool? OfferSlots { get; set; }
    [JsonPropertyName("priceGuard")] public bool? PriceGuard { get; set; }
    [JsonPropertyName("priceGuardLimit")] public int? PriceGuardLimit { get; set; }
    [JsonPropertyName("lang")] public string? Lang { get; set; }
}

public class FleaSettingsResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("saved")] public bool Saved { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    [JsonPropertyName("settings")] public FleaSettingsView? Settings { get; set; }
}

public class PurchaseFirPayload : IRequestData
{
    [JsonPropertyName("enabled")] public bool? Enabled { get; set; }
    [JsonPropertyName("lang")] public string? Lang { get; set; }
}

public class PurchaseFirResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("enabled")] public bool Enabled { get; set; }
    [JsonPropertyName("active")] public bool Active { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
}

public class FleaLiveConfigResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; } = true;
    [JsonPropertyName("saved")] public bool Saved { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = string.Empty;
    [JsonPropertyName("view")] public FleaLiveView? View { get; set; }
}