using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Relics;
using BusyShop.BusyShopCode.Runtime;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rooms;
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

    [HarmonyPatch(typeof(Hook), nameof(Hook.ModifyMerchantPrice))]
    [HarmonyPostfix]
    private static void ApplyBusyShopPriceModifiers(
        IRunState runState,
        Player player,
        MerchantEntry entry,
        ref decimal __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        if (runState.GameMode == GameMode.Blitz || runState.CurrentRoom is not MerchantRoom)
            return;

        // 打包服务：售价死锁为固定配置价（默认888），不受随机浮动、会员卡或砍价等任何折扣影响。
        if (entry is MerchantRelicEntry { Model: PackageService })
        {
            __result = BusyShopConfig.PackageServiceBasePrice;
            return;
        }

        // 打包服务：激活批次内的遗物直接变为 0 金币。
        if (entry is MerchantRelicEntry relicEntry && ShopPackageService.IsFreePackageRelic(player, relicEntry))
        {
            __result = 0m;
            return;
        }

        // 讨价还价铃：对已砍价目标应用折扣或涨价倍率（免费商品保持 0 金币，付费商品最低 1 金币）。
        if (__result <= 0m || !entry.Id.HasValue)
            return;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        if (visit.BargainTargetEntryId == entry.Id && Math.Abs(visit.BargainMultiplier - 1.0) > 0.0001)
        {
            __result = Math.Max(1m, Math.Floor(__result * (decimal)visit.BargainMultiplier));
        }
    }
}
