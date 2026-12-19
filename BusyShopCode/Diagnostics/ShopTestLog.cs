using BusyShop.BusyShopCode.Config;

namespace BusyShop.BusyShopCode.Diagnostics;

internal static class ShopTestLog
{
    public static void Info(string message)
    {
        if (BusyShopConfig.EnableDetailedTestLogs)
            MainFile.Logger.Info($"[BusyShop] {message}");
    }

    public static void Warn(string message)
    {
        MainFile.Logger.Warn($"[BusyShop] {message}");
    }
}
