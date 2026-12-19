using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Services.Ragfair;

namespace Gamesense.Server;

/// <summary>
/// 解除跳蚤黑名单的时机锚：挂到 RagfairPriceService.Load() 后缀。
/// SPT 的 RagfairCallbacks（TypePriority=900000）启动很晚，Load() 之后紧接着就是 RagfairServer.Load() 生成首轮挂单；
/// 在这里再确认一次解锁（幂等），保证价格表 / 首轮挂单看到的是已解锁的模板。
/// </summary>
public sealed class FleaUnlockPatch : AbstractPatch
{
    public FleaUnlockPatch() : base("gamesense.flea.unlock")
    {
    }

    protected override MethodBase? GetTargetMethod()
    {
        return typeof(RagfairPriceService).GetMethod("Load", Type.EmptyTypes)
               ?? throw new InvalidOperationException("RagfairPriceService.Load() not found — SPT update? blacklist unlock relies on OnLoad only.");
    }

    [PatchPostfix]
    public static void Postfix()
    {
        FleaSettingsService.Instance?.OnPriceServiceLoaded();
    }
}