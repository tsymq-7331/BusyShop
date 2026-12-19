using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Runtime;

internal enum ShopRngStream
{
    ExtraRelicSlot,
    Refresh,
    Haggle,
    Reward
}

/// <summary>
/// 独立确定性随机流生成器。
/// 所有随机结果均从本局种子、玩家槽位、幕数、总楼层与独立流盐值派生，
/// 绝不消耗原版 Player.PlayerRng.Shops，确保单机/联机/存读档完全一致。
/// </summary>
internal static class ShopDeterministicRng
{
    public static Rng Create(Player player, ShopRngStream stream, int step = 0)
    {
        IRunState runState = player.RunState;
        ulong baseSeed = runState.Rng.Seed;
        int playerSlot = runState.GetPlayerSlotIndex(player);
        int actIndex = runState.CurrentActIndex;
        int totalFloor = runState.TotalFloor;

        string salt = $"BusyShop.{stream}.p{playerSlot}.a{actIndex}.f{totalFloor}.s{step}";
        return new Rng(baseSeed, salt);
    }
}
