using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Runtime;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class ShopStateLifecyclePatches
{
    [HarmonyPatch(typeof(MerchantRoom), nameof(MerchantRoom.EnterInternal))]
    [HarmonyPrefix]
    private static void BeforeMerchantRoomEntered(IRunState? runState)
    {
        if (runState == null || runState.GameMode == GameMode.Blitz)
            return;

        ShopBargainService.CancelSelectMode();
        MainFile.ShopState.PrepareShopVisit(runState);
        ShopTestLog.Info($"进入普通商店：Act={runState.CurrentActIndex + 1}, TotalFloor={runState.TotalFloor}");
    }

    [HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.OnMerchantEntered))]
    [HarmonyPostfix]
    private static void AfterMerchantInventoriesCreated(List<MerchantInventory>? inventories)
    {
        if (inventories == null)
            return;

        // 联机模式下为所有玩家同步激活待命中的打包服务，避免仅在本地玩家 UI 初始化时生效。
        foreach (MerchantInventory inventory in inventories)
        {
            ShopPackageService.TryActivateForInventory(inventory);
        }
    }

    [HarmonyPatch(typeof(MerchantRoom), nameof(MerchantRoom.BeforeExit))]
    [HarmonyPrefix]
    private static void BeforeMerchantRoomExited(IRunState? runState)
    {
        ShopBargainService.CancelSelectMode();
        if (runState == null || runState.GameMode == GameMode.Blitz)
            return;

        ShopPackageService.HandleShopExit(runState);
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SaveRun))]
    [HarmonyPostfix]
    private static void AfterSaveRun()
    {
        MainFile.ShopState.SaveToDisk();
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DeleteCurrentRun))]
    [HarmonyPostfix]
    private static void AfterDeleteCurrentRun()
    {
        MainFile.ShopState.DeleteDiskSnapshot();
    }

    [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.DeleteCurrentMultiplayerRun))]
    [HarmonyPostfix]
    private static void AfterDeleteCurrentMultiplayerRun()
    {
        MainFile.ShopState.DeleteDiskSnapshot();
    }
}
