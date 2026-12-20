using BaseLib.Config;

namespace BusyShop.BusyShopCode.Config;

/// <summary>
/// 所有配置项通过 BaseLib 持久化并显示在 设置（Settings）-> Mods 中。
/// 游戏性改动同时受 RuntimeModeCoordinator 门控。
/// </summary>
internal sealed class BusyShopConfig : SimpleModConfig
{
    [ConfigSection("General")]
    public static bool EnableMod { get; set; } = true;
    public static bool EnableInMultiplayer { get; set; } = true;

    [ConfigSection("ShopRules")]
    [ConfigSlider(3, 6, 1)]
    public static int ShopRelicSlotCount { get; set; } = 4;

    [ConfigSection("VanillaRelics")]
    [ConfigSlider(0.0, 2.0, 0.1)]
    public static double MealTicketExitHealMultiplier { get; set; } = 1.0;

    [ConfigSlider(1, 10, 1)]
    public static int MembershipBonusEveryPurchases { get; set; } = 3;

    [ConfigSlider(0.05, 0.50, 0.05)]
    public static double MembershipBonusDiscount { get; set; } = 0.10;

    public static bool MembershipCountCardRemoval { get; set; } = true;

    [ConfigSlider(1, 15, 1)]
    public static int MawBankDormantFloors { get; set; } = 5;

    [ConfigSection("ShopRefresh")]
    public static bool EnableShopRefresh { get; set; } = true;

    [ConfigSlider(0, 200, 5)]
    public static int ShopRefreshBaseCost { get; set; } = 25;

    [ConfigSlider(0, 100, 5)]
    public static int ShopRefreshCostIncrease { get; set; } = 25;

    [ConfigSection("NewRelics")]
    [ConfigSlider(200, 1500, 10)]
    public static int PackageServiceBasePrice { get; set; } = 888;

    [ConfigSlider(0, 100, 5)]
    public static int BargainSuccessChancePercent { get; set; } = 50;

    [ConfigSlider(0, 100, 5)]
    public static int BargainNeutralChancePercent { get; set; } = 30;

    [ConfigSection("SpendingRewards")]
    public static bool EnableSpendingRewards { get; set; } = true;

    [ConfigSlider(0, 500, 10)]
    public static int SpendingRewardPotion { get; set; } = 150;

    [ConfigSlider(0, 800, 10)]
    public static int SpendingRewardCard { get; set; } = 300;

    [ConfigSlider(0, 1200, 10)]
    public static int SpendingRewardRelic { get; set; } = 500;

    [ConfigSection("Diagnostics")]
    public static bool EnableDetailedTestLogs { get; set; } = true;
    public static bool LogModeChanges { get; set; } = true;
}
