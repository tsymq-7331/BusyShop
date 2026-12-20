using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Runtime;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class ShopPurchaseFlowPatches
{
    private static readonly HashSet<ulong> ActiveParasolPlayers = new();

    internal static void BeginParasolAutoPurchase(Player player) => ActiveParasolPlayers.Add(player.NetId);
    internal static void EndParasolAutoPurchase(Player player) => ActiveParasolPlayers.Remove(player.NetId);
    internal static bool IsParasolAutoPurchasing(Player player) => ActiveParasolPlayers.Contains(player.NetId);
    internal static void ClearTransientState() => ActiveParasolPlayers.Clear();

    [HarmonyPatch(typeof(Hook), nameof(Hook.AfterItemPurchased))]
    [HarmonyPostfix]
    private static void AfterItemPurchasedPostfix(
        IRunState runState,
        Player player,
        MerchantEntry itemPurchased,
        int goldSpent,
        ref Task __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        if (runState.CurrentRoom is not MerchantRoom || runState.GameMode == GameMode.Blitz)
            return;

        __result = HandleAfterItemPurchasedAsync(__result, player, itemPurchased, goldSpent);
    }

    private static async Task HandleAfterItemPurchasedAsync(
        Task originalTask,
        Player player,
        MerchantEntry itemPurchased,
        int goldSpent)
    {
        await originalTask;

        bool isParasol = IsParasolAutoPurchasing(player);
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);

        if (goldSpent > 0)
        {
            visit.HasPaidPurchaseThisVisit = true;
            visit.GoldSpent += goldSpent;
        }

        // 打包服务：拿取免费遗物后记录状态并移除对应槽位索引，防止补货员补出新遗物继续白嫖。
        if (itemPurchased is MerchantRelicEntry purchasedRelic)
        {
            ShopPackageService.OnRelicPurchased(player, purchasedRelic);
        }

        // 讨价还价铃：已砍价商品买走后清除目标标记，避免后续刷新误触发防误刷确认。
        if (itemPurchased.Id.HasValue && visit.BargainTargetEntryId == itemPurchased.Id)
        {
            visit.BargainTargetEntryId = null;
            visit.BargainMultiplier = 1.0;
        }

        // 会员卡累计购买次数：阳伞自动白嫖不计入，删牌受配置开关控制。
        if (!isParasol)
        {
            bool countsForMembership = itemPurchased is not MerchantCardRemovalEntry
                || BusyShopConfig.MembershipCountCardRemoval;
            if (countsForMembership)
            {
                visit.TotalPurchases++;
                ShopTestLog.Info($"商店购买计数+1：Player={player.NetId}, TotalPurchases={visit.TotalPurchases}, GoldSpent={visit.GoldSpent}");
            }
        }

        // 招财鱼：同一商店内每购买3张付费卡牌，额外触发一次招财鱼金币奖励。
        // 购买非卡牌商品（遗物/药水/删牌）不打断计数；免费牌与阳伞自动购买不计入。
        if (!isParasol && itemPurchased is MerchantCardEntry && goldSpent > 0)
        {
            visit.ConsecutivePaidCardPurchases++;
            if (visit.ConsecutivePaidCardPurchases % 3 == 0)
            {
                LuckyFysh? luckyFysh = player.Relics.OfType<LuckyFysh>().FirstOrDefault();
                if (luckyFysh != null)
                {
                    decimal bonusGold = luckyFysh.DynamicVars.Gold.BaseValue;
                    luckyFysh.Flash();
                    await PlayerCmd.GainGold(bonusGold, player);
                    ShopTestLog.Info($"招财鱼连买3张付费牌额外触发：Player={player.NetId}, +{bonusGold}金币");
                }
            }
        }

        // 消费里程奖励检测（150/300/500）与商店HUD同步
        ShopUiPatches.RefreshActiveShopUi();
        if (goldSpent > 0)
        {
            try
            {
                await ShopSpendingRewardService.CheckAndOfferRewardsAsync(player);
            }
            finally
            {
                ShopUiPatches.RefreshActiveShopUi();
            }
        }
    }
}
