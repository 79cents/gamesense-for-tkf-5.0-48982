using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Ragfair;

namespace Gamesense.Server;

/// <summary>
/// 跳蚤价格护栏：挂到 RagfairController.GetOffers(MongoId, SearchRequestData) 的后缀，
/// 返回前把超过上限的非玩家（商人 / NPC）挂单剔掉，避免天价单把客户端搜索挤爆。
/// 补丁常驻挂载，开关由 FleaSettingsService.FilterOffers 里的标志控制。
/// </summary>
public sealed class FleaPriceGuardPatch : AbstractPatch
{
    public FleaPriceGuardPatch() : base("gamesense.flea.priceguard")
    {
    }

    protected override MethodBase? GetTargetMethod()
    {
        return typeof(RagfairController).GetMethod("GetOffers", new[] { typeof(MongoId), typeof(SearchRequestData) })
               ?? throw new InvalidOperationException("RagfairController.GetOffers(MongoId, SearchRequestData) not found — SPT update? price guard disabled.");
    }

    [PatchPostfix]
    public static void Postfix(GetOffersResult __result)
    {
        FleaSettingsService.Instance?.FilterOffers(__result);
    }
}