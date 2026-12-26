using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;

namespace Gamesense.Server;

[Injectable(InjectionType.Singleton)]
public sealed class GamesenseRouter : StaticRouter
{
    private static readonly JsonSerializerOptions JsonOpts = ConfigIO.CamelCase;

    public GamesenseRouter(
        JsonUtil jsonUtil,
        ISptLogger<GamesenseRouter> logger,
        GiveMailService giveMailService,
        ItemCatalogService itemCatalog,
        LiveFleaPriceStore fleaStore,
        PurchaseFirService purchaseFir,
        FleaSettingsService fleaSettings,
        HideoutMaterialsService hideoutMaterials)
        : base(jsonUtil, BuildRoutes(logger, giveMailService, itemCatalog, fleaStore, purchaseFir, fleaSettings, hideoutMaterials))
    {
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, JsonOpts);

    /// <summary>
    /// 任何单条路由抛异常都转成 200 + {ok:false, message}，客户端拿到的是可读提示，
    /// 而不是裸的 HTTP 500（500 在客户端只能显示 InternalServerError，看不出原因）。
    /// </summary>
    private static async ValueTask<string> GuardAsync(
        string route,
        ISptLogger<GamesenseRouter> logger,
        Func<Task<string>> body)
    {
        try
        {
            return await body();
        }
        catch (Exception ex)
        {
            logger.Error(ServerInfo.LogTag + $"{route} failed: {ex.GetType().Name}: {ex.Message}", null);
            return Json(new BasicResponse
            {
                Ok = false,
                Message = $"服务端内部错误 / Server error: {ex.GetType().Name}: {ex.Message}"
            });
        }
    }

    private static List<RouteAction> BuildRoutes(
        ISptLogger<GamesenseRouter> logger,
        GiveMailService giveMailService,
        ItemCatalogService itemCatalog,
        LiveFleaPriceStore fleaStore,
        PurchaseFirService purchaseFir,
        FleaSettingsService fleaSettings,
        HideoutMaterialsService hideoutMaterials)
    {
        return new List<RouteAction>
        {
            new RouteAction<EmptyRequestData>("/gamesense/health",
                (url, info, sessionId, output, ct) =>
                    new ValueTask<string>(Json(new HealthResponse()))),

            new RouteAction<ItemsRequest>("/gamesense/items",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/items", logger, () =>
                    {
                        var req = info as ItemsRequest;
                        var catalog = itemCatalog.GetCatalog(req?.Lang);
                        var resp = new ItemsResponse
                        {
                            Ok = true,
                            Items = catalog.Items,
                            Categories = catalog.Categories,
                            Icons = catalog.Icons
                        };
                        return Task.FromResult(Json(resp));
                    })),

            new RouteAction<GiveRequest>("/gamesense/give",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/give", logger, async () =>
                    {
                        var res = await giveMailService.GiveAsync(info, sessionId, ct);
                        return Json(res);
                    })),

            new RouteAction<HideoutMaterialsRequest>("/gamesense/hideout/materials",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/hideout/materials", logger, async () =>
                    {
                        var res = await hideoutMaterials.FillAsync(info as HideoutMaterialsRequest, sessionId, ct);
                        return Json(res);
                    })),

            new RouteAction<FleaLiveSyncPayload>("/gamesense/flea/status",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/flea/status", logger, () =>
                    {
                        var view = fleaStore.BuildView();
                        purchaseFir.Fill(view);
                        fleaSettings.Fill(view);
                        return Task.FromResult(Json(view));
                    })),

            new RouteAction<FleaSettingsPayload>("/gamesense/flea/settings",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/flea/settings", logger, () =>
                        Task.FromResult(Json(fleaSettings.ApplyOrGet(info ?? new FleaSettingsPayload()))))),

            new RouteAction<FleaLiveSyncPayload>("/gamesense/flea/config",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/flea/config", logger, async () =>
                    {
                        var (saved, message, view) = await fleaStore.ApplyConfigAsync(info, ct);
                        purchaseFir.Fill(view);
                        fleaSettings.Fill(view);
                        return Json(new FleaLiveConfigResponse { Ok = saved, Saved = saved, Message = message, View = view });
                    })),

            new RouteAction<FleaLiveSyncPayload>("/gamesense/flea/sync",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/flea/sync", logger, async () =>
                    {
                        var res = await fleaStore.SyncAsync(info?.Lang, ct);
                        return Json(res);
                    })),

            new RouteAction<FleaLiveSyncPayload>("/gamesense/flea/prices",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/flea/prices", logger, () =>
                    {
                        var prices = fleaStore.GetPriceSnapshot();
                        return Task.FromResult(Json(new FleaPricesResponse
                        {
                            Ok = true,
                            Count = prices.Count,
                            Prices = prices
                        }));
                    })),

            new RouteAction<PurchaseFirPayload>("/gamesense/purchase/fir",
                (url, info, sessionId, output, ct) =>
                    GuardAsync("/gamesense/purchase/fir", logger, () =>
                        Task.FromResult(Json(purchaseFir.Apply(info ?? new PurchaseFirPayload())))))
        };
    }
}