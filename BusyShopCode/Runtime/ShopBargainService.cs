using System.Reflection;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Runtime;

internal static class ShopBargainService
{
    private static readonly MethodInfo? EntryUpdateMethod =
        AccessTools.Method(typeof(MerchantEntry), "UpdateEntry");
    private static readonly MethodInfo? SlotUpdateVisualMethod =
        AccessTools.Method(typeof(NMerchantSlot), "UpdateVisual");

    public static bool IsSelectingTarget { get; private set; }

    public static bool HasBargainBell(Player? player)
    {
        return player != null && player.Relics.OfType<BargainBell>().Any();
    }

    public static bool IsNormalShopSupported(MerchantInventory? inventory)
    {
        if (inventory == null || inventory.IsBlitzShop || !MainFile.RuntimeMode.GameplayChangesAllowed)
            return false;

        IRunState runState = inventory.Player.RunState;
        return runState.CurrentRoom is MerchantRoom
            && runState.GameMode != GameMode.Blitz
            && HasBargainBell(inventory.Player);
    }

    public static bool CanBargain(MerchantInventory? inventory)
    {
        if (!IsNormalShopSupported(inventory))
            return false;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(inventory!.Player);
        return !visit.BargainUsed;
    }

    public static void ToggleSelectMode(MerchantInventory? inventory)
    {
        if (!CanBargain(inventory))
        {
            IsSelectingTarget = false;
            return;
        }

        IsSelectingTarget = !IsSelectingTarget;
    }

    public static void CancelSelectMode()
    {
        IsSelectingTarget = false;
    }

    public static bool CanHaggleEntry(MerchantEntry? entry)
    {
        return entry != null && entry.IsStocked && entry.Cost > 0 && entry.Id.HasValue;
    }

    public static bool TryHaggleSlot(NMerchantSlot slot, out string feedbackText)
    {
        feedbackText = string.Empty;
        MerchantEntry? entry = slot.Entry;
        Player? player = entry?.Player;
        if (player == null || !CanHaggleEntry(entry))
            return false;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        if (visit.BargainUsed)
        {
            IsSelectingTarget = false;
            return false;
        }

        IsSelectingTarget = false;
        visit.BargainUsed = true;
        visit.BargainTargetEntryId = entry!.Id;

        int successChance = Math.Clamp(BusyShopConfig.BargainSuccessChancePercent, 0, 100);
        int neutralChance = Math.Clamp(BusyShopConfig.BargainNeutralChancePercent, 0, 100 - successChance);
        Rng rng = ShopDeterministicRng.Create(player, ShopRngStream.Haggle, visit.TotalRefreshAttempts);
        int roll = rng.NextInt(100);

        if (roll < successChance)
        {
            visit.BargainMultiplier = 0.70;
            feedbackText = ShopSpendingRewardService.GetLocText("BUSYSHOP.bargain.success", "砍价成功！价格降低30%");
        }
        else if (roll < successChance + neutralChance)
        {
            visit.BargainMultiplier = 1.00;
            feedbackText = ShopSpendingRewardService.GetLocText("BUSYSHOP.bargain.neutral", "商人不为所动，价格不变");
        }
        else
        {
            visit.BargainMultiplier = 1.15;
            feedbackText = ShopSpendingRewardService.GetLocText("BUSYSHOP.bargain.fail", "商人有些不满，价格提高15%");
        }

        BargainBell? bell = player.Relics.OfType<BargainBell>().FirstOrDefault();
        bell?.Flash();

        entry.CalcCost();
        EntryUpdateMethod?.Invoke(entry, null);
        SlotUpdateVisualMethod?.Invoke(slot, null);

        ShopTestLog.Info(
            $"讨价还价铃结算：Player={player.NetId}, EntryId={entry.Id}, Roll={roll}, Multiplier={visit.BargainMultiplier:0.##}, NewCost={entry.Cost}");
        return true;
    }
}
