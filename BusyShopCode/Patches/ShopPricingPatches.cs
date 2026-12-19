using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Runtime;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class ShopPricingPatches
{
    [HarmonyPatch(typeof(MembershipCard), nameof(MembershipCard.ModifyMerchantPrice))]
    [HarmonyPostfix]
    private static void ApplyMembershipStackedDiscount(
        MembershipCard __instance,
        Player player,
        MerchantEntry entry,
        ref decimal __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        if (player != __instance.Owner || player.RunState.GameMode == GameMode.Blitz)
            return;

        // 已免费的商品（0金币）保持0金币。
        if (__result <= 0m)
            return;

        int everyPurchases = Math.Max(1, BusyShopConfig.MembershipBonusEveryPurchases);
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        int stacks = visit.TotalPurchases / everyPurchases;
        if (stacks <= 0)
            return;

        decimal stepDiscount = (decimal)Math.Clamp(BusyShopConfig.MembershipBonusDiscount, 0.01, 0.90);
        decimal factor = 1m - stepDiscount;
        decimal discounted = __result;

        for (int i = 0; i < stacks; i++)
        {
            discounted *= factor;
        }

        // 付费商品最低保留1金币。
        __result = Math.Max(1m, Math.Floor(discounted));
    }
}
