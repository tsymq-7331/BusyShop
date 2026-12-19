using BusyShop.BusyShopCode.Config;

namespace BusyShop.BusyShopCode.Runtime;

internal sealed class RuntimeModeCoordinator
{
    public RuntimeMode Current { get; private set; } = RuntimeMode.SinglePlayerFull;

    public bool GameplayChangesAllowed
    {
        get
        {
            if (!BusyShopConfig.EnableMod)
                return false;

            if (Current == RuntimeMode.ModdedMultiplayerFull && !BusyShopConfig.EnableInMultiplayer)
                return false;

            return Current != RuntimeMode.VanillaCompatibleMultiplayer;
        }
    }

    public void EnterSinglePlayer() => SetMode(RuntimeMode.SinglePlayerFull);

    public void EnterMultiplayer(bool everyPeerConfirmedCompatible)
    {
        SetMode(everyPeerConfirmedCompatible
            ? RuntimeMode.ModdedMultiplayerFull
            : RuntimeMode.VanillaCompatibleMultiplayer);
    }

    private void SetMode(RuntimeMode mode)
    {
        if (Current == mode)
            return;

        Current = mode;
        if (BusyShopConfig.LogModeChanges)
            MainFile.Logger.Info($"运行模式已切换：{mode}");
    }
}
