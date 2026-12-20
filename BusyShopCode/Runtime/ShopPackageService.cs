using System.Reflection;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Multiplayer;
using BusyShop.BusyShopCode.Relics;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Runtime;

/// <summary>
/// 管理“打包服务”遗物的免费遗物批次状态机：
/// - 拾起后进入 Pending。
/// - 本商店刷新后或进入下一家普通商店时激活为 ActiveInCurrentShop，本轮全部遗物槽位变为 0 金币。
/// - 拿走任意件免费遗物后标记 HasPurchasedFreePackageRelicThisVisit，并移除对应槽位索引（防止补货员新补遗物白嫖）。
/// - 再次刷新直接失效为 Consumed；离店时若已拿取任意件则失效为 Consumed，一件未拿则回退为 Pending 保留到下一家商店。
/// </summary>
internal static class ShopPackageService
{
    private static readonly MethodInfo? EntryUpdateMethod =
        AccessTools.Method(typeof(MerchantEntry), "UpdateEntry");

    public static bool ShouldGuaranteeInShop(Player player)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || player.RunState.GameMode == GameMode.Blitz)
            return false;

        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        if (runState.HasPackageServiceAppearedInShop || player.Relics.Any(r => r is PackageService))
            return false;

        return player.Gold >= BusyShopConfig.PackageServiceBasePrice
            || runState.HasAct2TreasureMapChest
            || runState.HasAct3Gold888Reward
            || player.Relics.Any(r => r is MegaCrit.Sts2.Core.Models.Relics.OldCoin or MegaCrit.Sts2.Core.Models.Relics.SignetRing);
    }

    public static void MarkAppearedInShop(Player player)
    {
        MainFile.ShopState.GetPlayerState(player).HasPackageServiceAppearedInShop = true;
    }

    public static void GrantPendingCharge(Player player)
    {
        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        runState.PackageServiceState = PackageServiceChargeState.Pending;
        SyncRelicStatus(player, RelicStatus.Active);
    }

    public static void TryActivateForInventory(MerchantInventory? inventory)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || inventory == null || inventory.IsBlitzShop)
            return;

        Player player = inventory.Player;
        if (player.RunState.GameMode == GameMode.Blitz || player.RunState.CurrentRoom is not MerchantRoom)
            return;

        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        if (runState.PackageServiceState == PackageServiceChargeState.Pending)
        {
            ActivateBatch(player, runState, inventory);
            return;
        }

        // 读档或重复初始化商店 UI 时，确保已激活批次内的遗物价格被重新计算为 0 金币。
        if (runState.PackageServiceState == PackageServiceChargeState.ActiveInCurrentShop)
        {
            PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
            if (visit.FreeRelicSlotIndices.Count > 0)
            {
                foreach (MerchantRelicEntry entry in inventory.RelicEntries)
                {
                    entry.CalcCost();
                    EntryUpdateMethod?.Invoke(entry, null);
                }
            }
        }
    }

    /// <summary>
    /// 商店刷新前/中处理打包服务状态流转：
    /// - 若刷新前已激活（ActiveInCurrentShop）：再次刷新直接失效为 Consumed。
    /// - 若刷新前处于 Pending：标记需在本次刷新生成新遗物后激活。
    /// </summary>
    public static bool HandleBeforeShopRefresh(Player player)
    {
        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);

        if (runState.PackageServiceState == PackageServiceChargeState.ActiveInCurrentShop)
        {
            runState.PackageServiceState = PackageServiceChargeState.Consumed;
            visit.FreeRelicSlotIndices.Clear();
            SyncRelicStatus(player, RelicStatus.Disabled);
            ShopTestLog.Info($"打包服务因再次刷新商店失效：Player={player.NetId}");
            return false;
        }

        return runState.PackageServiceState == PackageServiceChargeState.Pending;
    }

    public static void ActivateAfterShopRefresh(MerchantInventory inventory)
    {
        Player player = inventory.Player;
        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        ActivateBatch(player, runState, inventory);
    }

    public static bool IsFreePackageRelic(Player player, MerchantRelicEntry entry)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return false;

        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        if (runState.PackageServiceState != PackageServiceChargeState.ActiveInCurrentShop)
            return false;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        if (visit.FreeRelicSlotIndices.Count == 0)
            return false;

        MerchantInventory? inventory = ShopMultiplayerSync.ResolveInventory(player);
        if (inventory == null)
            return false;

        int slotIndex = FindRelicSlotIndex(inventory, entry);
        return slotIndex >= 0 && visit.FreeRelicSlotIndices.Contains(slotIndex);
    }

    public static void OnRelicPurchased(Player player, MerchantRelicEntry entry)
    {
        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        if (runState.PackageServiceState != PackageServiceChargeState.ActiveInCurrentShop)
            return;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        MerchantInventory? inventory = ShopMultiplayerSync.ResolveInventory(player);
        int slotIndex = inventory != null ? FindRelicSlotIndex(inventory, entry) : -1;

        if (slotIndex >= 0 && visit.FreeRelicSlotIndices.Remove(slotIndex))
        {
            visit.HasPurchasedFreePackageRelicThisVisit = true;
            ShopTestLog.Info($"打包服务免费遗物已拿取：Player={player.NetId}, Slot={slotIndex}, 剩余免费槽位={visit.FreeRelicSlotIndices.Count}");

            if (visit.FreeRelicSlotIndices.Count == 0)
            {
                runState.PackageServiceState = PackageServiceChargeState.Consumed;
                SyncRelicStatus(player, RelicStatus.Disabled);
                ShopTestLog.Info($"打包服务本轮免费遗物已全部拿取，状态转为Consumed：Player={player.NetId}");
            }
        }
    }

    public static void HandleShopExit(IRunState runState)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || runState.GameMode == GameMode.Blitz)
            return;

        foreach (Player player in runState.Players)
        {
            PlayerRunShopState playerState = MainFile.ShopState.GetPlayerState(player);
            if (playerState.PackageServiceState != PackageServiceChargeState.ActiveInCurrentShop)
                continue;

            PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
            visit.FreeRelicSlotIndices.Clear();

            if (visit.HasPurchasedFreePackageRelicThisVisit)
            {
                playerState.PackageServiceState = PackageServiceChargeState.Consumed;
                SyncRelicStatus(player, RelicStatus.Disabled);
                ShopTestLog.Info($"离店结算打包服务：本轮已拿取免费遗物，状态转为Consumed（Player={player.NetId}）。");
            }
            else
            {
                playerState.PackageServiceState = PackageServiceChargeState.Pending;
                SyncRelicStatus(player, RelicStatus.Active);
                ShopTestLog.Info($"离店结算打包服务：本轮未拿取任何免费遗物，状态保留为Pending（Player={player.NetId}）。");
            }
        }
    }

    private static void ActivateBatch(Player player, PlayerRunShopState runState, MerchantInventory inventory)
    {
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        runState.PackageServiceState = PackageServiceChargeState.ActiveInCurrentShop;
        visit.HasPurchasedFreePackageRelicThisVisit = false;
        visit.FreeRelicSlotIndices.Clear();

        for (int i = 0; i < inventory.RelicEntries.Count; i++)
        {
            if (inventory.RelicEntries[i].IsStocked)
            {
                visit.FreeRelicSlotIndices.Add(i);
            }
        }

        foreach (MerchantRelicEntry entry in inventory.RelicEntries)
        {
            entry.CalcCost();
            EntryUpdateMethod?.Invoke(entry, null);
        }

        PackageService? relic = player.Relics.OfType<PackageService>().FirstOrDefault();
        relic?.Flash();
        SyncRelicStatus(player, RelicStatus.Active);
        ShopTestLog.Info($"打包服务已激活：Player={player.NetId}, 本轮0金币遗物槽位数={visit.FreeRelicSlotIndices.Count}");
    }

    private static int FindRelicSlotIndex(MerchantInventory inventory, MerchantRelicEntry entry)
    {
        for (int i = 0; i < inventory.RelicEntries.Count; i++)
        {
            if (ReferenceEquals(inventory.RelicEntries[i], entry))
                return i;
        }
        return -1;
    }

    private static void SyncRelicStatus(Player player, RelicStatus status)
    {
        PackageService? relic = player.Relics.OfType<PackageService>().FirstOrDefault();
        if (relic != null)
        {
            relic.Status = status;
        }
    }
}
