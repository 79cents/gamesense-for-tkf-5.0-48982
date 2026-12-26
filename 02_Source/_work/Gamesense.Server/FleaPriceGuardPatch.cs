using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Ragfair;

namespace Gamesense.Server;

/// <summary>
/// 跳蚤价格护栏：挂到 RagfairController.GetOffersForSearchType(...) 的后缀，
/// 直接过滤其返回的原始挂单列表，让后续的分类计数、排序、总数、分页都基于过滤后的结果。
/// 补丁常驻挂载，开关由 FleaSettingsService.FilterOffers 里的标志控制。
/// </summary>
public sealed class FleaPriceGuardPatch : AbstractPatch
{
    public FleaPriceGuardPatch() : base("gamesense.flea.priceguard")
    {
    }

    protected override MethodBase? GetTargetMethod()
    {
        var flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var method = typeof(RagfairController).GetMethod(
            "GetOffersForSearchType",
            flags,
            null,
            new[]
            {
                typeof(SearchRequestData),
                typeof(HashSet<MongoId>),
                typeof(Dictionary<MongoId, TraderAssort>),
                typeof(PmcData)
            },
            null);
        return method
               ?? throw new InvalidOperationException("RagfairController.GetOffersForSearchType(SearchRequestData, HashSet<MongoId>, Dictionary<MongoId, TraderAssort>, PmcData) not found — SPT update? price guard disabled.");
    }

    [PatchPostfix]
    public static void Postfix(List<RagfairOffer>? __result)
    {
        FleaSettingsService.Instance?.FilterOffers(__result);
    }
}