using BusyShop.BusyShopCode.Runtime;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class RunModePatches
{
    [HarmonyPatch(typeof(RunManager), "InitializeRunLobby")]
    [HarmonyPostfix]
    private static void AfterRunLobbyInitialized(INetGameService netService)
    {
        if (!netService.Type.IsMultiplayer())
        {
            MainFile.RuntimeMode.EnterSinglePlayer();
        }
        else
        {
            // BusyShop 声明了 affects_gameplay，游戏原生联机大厅会自动校验所有玩家版本一致。
            MainFile.RuntimeMode.EnterMultiplayer(everyPeerConfirmedCompatible: true);
        }

        MainFile.Logger.Info($"本局运行模式：{MainFile.RuntimeMode.Current}");
    }

    [HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
    [HarmonyPostfix]
    private static void AfterRunCleanUp()
    {
        MainFile.RuntimeMode.EnterSinglePlayer();
        MainFile.ShopState.ClearInMemory();
        ShopRefreshService.ClearTransientState();
        ShopPurchaseFlowPatches.ClearTransientState();
        ShopBargainService.CancelSelectMode();
    }
}
