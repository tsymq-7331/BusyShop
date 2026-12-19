using BusyShop.BusyShopCode.Diagnostics;
using HarmonyLib;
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

        MainFile.ShopState.PrepareShopVisit(runState);
        ShopTestLog.Info($"进入普通商店：Act={runState.CurrentActIndex + 1}, TotalFloor={runState.TotalFloor}");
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
