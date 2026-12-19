using BaseLib.Abstracts;
using BaseLib.Utils;
using BusyShop.BusyShopCode.Config;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization;

namespace BusyShop.BusyShopCode.Relics;

[Pool(typeof(BusyShopRelicPool))]
public sealed class PackageService : CustomRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override int MerchantCost => BusyShopConfig.PackageServiceBasePrice;
    public override string PackedIconPath => "res://BusyShop/images/relics/package_service.png";
    protected override string PackedIconOutlinePath => PackedIconPath;
    protected override string BigIconPath => PackedIconPath;

    public override List<(string, string)>? Localization => LocManager.Instance.Language switch
    {
        "zhs" => new RelicLoc(
            "打包服务",
            "拾起时，从牌组中移除1张基础打击和1张基础防御。本商店[gold]刷新[/gold]后或下一家普通[gold]商店[/gold]中的同轮4件遗物变为[gold]0金币[/gold]（拿取任意件、再次刷新后失效；未拿直接离店不失效）。",
            "“全都要？好眼光，我这就帮您打包。”"),
        _ => new RelicLoc(
            "Package Service",
            "Upon pickup, remove 1 basic Strike and 1 basic Defend from your deck. Relics in the next [gold]Shop[/gold] or after a [gold]Refresh[/gold] cost [gold]0 Gold[/gold] for one batch (expires after taking any or refreshing again; leaving untouched preserves it).",
            "\"Taking the whole shelf? Splendid taste—I'll wrap them right up.\"")
    };
}
