using BaseLib.Config;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Relics;
using BusyShop.BusyShopCode.Runtime;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;

namespace BusyShop.BusyShopCode;

[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "BusyShop";
    public const string ModVersion = "0.2.0-alpha";

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } = new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);
    internal static RuntimeModeCoordinator RuntimeMode { get; private set; } = null!;
    internal static BusyShopStateStore ShopState { get; private set; } = null!;
    internal static bool IsInitialized { get; private set; }

    public static void Initialize()
    {
        _ = new BargainBell();
        _ = new PackageService();
        _ = new EternalRuin();
        _ = new BusyShopRelicPool();

        BusyShopConfig config = new();
        ModConfigRegistry.Register(ModId, config);

        RuntimeMode = new RuntimeModeCoordinator();
        ShopState = new BusyShopStateStore();

        Harmony harmony = new(ModId);
        harmony.PatchAll();

        IsInitialized = true;
        Logger.Info($"商店更加忙碌 v{ModVersion} 已成功加载。");
    }
}
