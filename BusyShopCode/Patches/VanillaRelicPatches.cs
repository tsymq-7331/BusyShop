using System.Reflection;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Runtime;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class VanillaRelicPatches
{
    private static readonly MethodInfo? InvokeDisplayAmountChangedMethod =
        AccessTools.Method(typeof(RelicModel), "InvokeDisplayAmountChanged");

    // ------------------------------------------------------------
    // 1. 餐券（MealTicket）：离开普通商店时额外触发一次回血（含视觉缓冲）
    // ------------------------------------------------------------
    [HarmonyPatch(typeof(MerchantRoom), nameof(MerchantRoom.BeforeExit))]
    [HarmonyPostfix]
    private static void MealTicketExitHeal(IRunState? runState, ref Task __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        if (runState == null || runState.GameMode == GameMode.Blitz)
            return;

        if (BusyShopConfig.MealTicketExitHealMultiplier <= 0.0)
            return;

        __result = RunMealTicketExitHealBeforeExitAsync(runState, __result);
    }

    private static async Task RunMealTicketExitHealBeforeExitAsync(IRunState runState, Task originalExitTask)
    {
        bool healedAny = false;
        decimal multiplier = (decimal)Math.Max(0.0, BusyShopConfig.MealTicketExitHealMultiplier);

        foreach (Player player in runState.Players)
        {
            if (player.Creature.IsDead)
                continue;

            MealTicket? mealTicket = player.Relics.OfType<MealTicket>().FirstOrDefault();
            if (mealTicket == null)
                continue;

            decimal healAmount = Math.Round(mealTicket.DynamicVars.Heal.BaseValue * multiplier);
            if (healAmount <= 0m)
                continue;

            mealTicket.Flash();
            await CreatureCmd.Heal(player.Creature, healAmount);
            healedAny = true;
            ShopTestLog.Info($"餐券离店回血：Player={player.NetId}, +{healAmount}生命");
        }

        if (healedAny && TestMode.IsOff)
        {
            await Cmd.Wait(0.4f);
        }

        await originalExitTask;
    }

    // ------------------------------------------------------------
    // 2. 巨口储蓄罐（MawBank）：每爬升1层改为15金币；商店消费后进入N层休眠（默认5层），角标倒计时，归零后自动恢复
    // ------------------------------------------------------------
    private const decimal MawBankGoldPerFloor = 15m;
    private const decimal OldCoinPickupGold = 500m;

    [HarmonyPatch(typeof(MawBank), "get_CanonicalVars")]
    [HarmonyPostfix]
    private static void MawBankBuffGoldPerFloor(ref IEnumerable<DynamicVar> __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        __result = ReplaceGoldVar(__result, MawBankGoldPerFloor);
    }

    [HarmonyPatch(typeof(OldCoin), "get_CanonicalVars")]
    [HarmonyPostfix]
    private static void OldCoinBuffPickupGold(ref IEnumerable<DynamicVar> __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        __result = ReplaceGoldVar(__result, OldCoinPickupGold);
    }

    [HarmonyPatch(typeof(OldCoin), nameof(OldCoin.AfterObtained))]
    [HarmonyPrefix]
    private static void OldCoinSyncDynamicGoldBeforeObtain(OldCoin __instance)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        __instance.DynamicVars.Gold.BaseValue = OldCoinPickupGold;
    }

    [HarmonyPatch(typeof(SignetRing), nameof(SignetRing.AfterObtained))]
    [HarmonyPostfix]
    private static void SignetRingMarkPackageServiceTrigger(SignetRing __instance)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || __instance.Owner == null)
            return;

        MainFile.ShopState.GetPlayerState(__instance.Owner).HasAct3Gold888Reward = true;
        ShopTestLog.Info($"已获得第三幕888金币遗物（SignetRing），解锁打包服务商店出现条件：Player={__instance.Owner.NetId}");
    }

    [HarmonyPatch(typeof(SpoilsMap), nameof(SpoilsMap.OnQuestComplete))]
    [HarmonyPostfix]
    private static void SpoilsMapMarkPackageServiceTrigger(SpoilsMap __instance)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || __instance.Owner == null)
            return;

        MainFile.ShopState.GetPlayerState(__instance.Owner).HasAct2TreasureMapChest = true;
        ShopTestLog.Info($"已完成藏宝图宝箱任务（SpoilsMap），解锁打包服务商店出现条件：Player={__instance.Owner.NetId}");
    }

    private static IEnumerable<DynamicVar> ReplaceGoldVar(IEnumerable<DynamicVar> vars, decimal goldAmount)
    {
        foreach (DynamicVar v in vars)
        {
            if (v is GoldVar)
            {
                v.BaseValue = goldAmount;
            }
            yield return v;
        }
    }

    [HarmonyPatch(typeof(MawBank), nameof(MawBank.AfterItemPurchased))]
    [HarmonyPostfix]
    private static void MawBankStartDormancy(MawBank __instance, Player player, int goldSpent)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        if (player != __instance.Owner || goldSpent <= 0 || !__instance.HasItemBeenBought)
            return;

        PlayerRunShopState state = MainFile.ShopState.GetPlayerState(player);
        if (state.MawBankDormantFloorsRemaining > 0)
            return;

        int dormantFloors = Math.Max(1, BusyShopConfig.MawBankDormantFloors);
        state.MawBankDormantFloorsRemaining = dormantFloors;
        NotifyDisplayAmountChanged(__instance);
        ShopTestLog.Info($"巨口储蓄罐进入休眠：Player={player.NetId}, 剩余{dormantFloors}层");
    }

    [HarmonyPatch(typeof(MawBank), nameof(MawBank.AfterRoomEntered))]
    [HarmonyPrefix]
    private static void MawBankTickDormancy(MawBank __instance, AbstractRoom room)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        __instance.DynamicVars.Gold.BaseValue = MawBankGoldPerFloor;

        if (__instance.Owner == null || __instance.Owner.RunState.BaseRoom != room)
            return;

        if (!__instance.HasItemBeenBought)
            return;

        PlayerRunShopState state = MainFile.ShopState.GetPlayerState(__instance.Owner);
        if (state.MawBankDormantFloorsRemaining <= 0)
            return;

        state.MawBankDormantFloorsRemaining--;
        if (state.MawBankDormantFloorsRemaining <= 0)
        {
            state.MawBankDormantFloorsRemaining = 0;
            __instance.HasItemBeenBought = false;
            __instance.Status = RelicStatus.Normal;
            NotifyDisplayAmountChanged(__instance);
            ShopTestLog.Info($"巨口储蓄罐休眠结束并恢复激活：Player={__instance.Owner.NetId}");
        }
        else
        {
            NotifyDisplayAmountChanged(__instance);
            ShopTestLog.Info($"巨口储蓄罐休眠倒计时：Player={__instance.Owner.NetId}, 剩余{state.MawBankDormantFloorsRemaining}层");
        }
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.ShowCounter), MethodType.Getter)]
    [HarmonyPostfix]
    private static void MawBankShowDormantCounter(RelicModel __instance, ref bool __result)
    {
        if (__instance is not MawBank mawBank || !mawBank.IsMutable || mawBank.Owner == null)
            return;

        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        int remaining = MainFile.ShopState.GetPlayerState(mawBank.Owner).MawBankDormantFloorsRemaining;
        if (remaining > 0)
            __result = true;
    }

    [HarmonyPatch(typeof(RelicModel), nameof(RelicModel.DisplayAmount), MethodType.Getter)]
    [HarmonyPostfix]
    private static void MawBankDormantDisplayAmount(RelicModel __instance, ref int __result)
    {
        if (__instance is not MawBank mawBank || !mawBank.IsMutable || mawBank.Owner == null)
            return;

        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        int remaining = MainFile.ShopState.GetPlayerState(mawBank.Owner).MawBankDormantFloorsRemaining;
        if (remaining > 0)
            __result = remaining;
    }

    // ------------------------------------------------------------
    // 3. 领主的阳伞（LordsParasol）：自动购买上下文隔离、可取消删牌、完成后赠送1次免费刷新
    // ------------------------------------------------------------
    [HarmonyPatch(typeof(LordsParasol), "PurchaseEverything")]
    [HarmonyPrefix]
    private static void BeforeParasolPurchaseEverything(LordsParasol __instance)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || __instance.Owner == null)
            return;

        ShopPurchaseFlowPatches.BeginParasolAutoPurchase(__instance.Owner);
    }

    [HarmonyPatch(typeof(LordsParasol), "PurchaseEverything")]
    [HarmonyPostfix]
    private static void AfterParasolPurchaseEverything(
        LordsParasol __instance,
        MerchantInventory inventory,
        ref Task __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || __instance.Owner == null)
            return;

        __result = WrapParasolPurchaseAsync(__instance.Owner, inventory, __result);
    }

    private static async Task WrapParasolPurchaseAsync(Player owner, MerchantInventory inventory, Task originalTask)
    {
        try
        {
            await originalTask;
        }
        finally
        {
            ShopPurchaseFlowPatches.EndParasolAutoPurchase(owner);
        }

        if (!inventory.IsBlitzShop && owner.RunState.GameMode != GameMode.Blitz)
        {
            PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(owner);
            visit.HasFreeRefreshFromParasol = true;
            ShopUiPatches.RefreshActiveShopUi();
            ShopTestLog.Info($"领主的阳伞自动购买完成，已授予1次免费商店刷新：Player={owner.NetId}");
        }
    }

    [HarmonyPatch(typeof(MerchantCardRemovalEntry), nameof(MerchantCardRemovalEntry.SetPurchaseUncancelable))]
    [HarmonyPrefix]
    private static bool KeepParasolCardRemovalCancelable(MerchantCardRemovalEntry __instance)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return true;

        if (ShopPurchaseFlowPatches.IsParasolAutoPurchasing(__instance.Player))
        {
            ShopTestLog.Info($"领主的阳伞删牌保持可取消：Player={__instance.Player.NetId}");
            return false;
        }

        return true;
    }

    private static void NotifyDisplayAmountChanged(RelicModel relic)
    {
        InvokeDisplayAmountChangedMethod?.Invoke(relic, null);
    }
}
