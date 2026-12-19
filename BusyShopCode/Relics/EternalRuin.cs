using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization;

namespace BusyShop.BusyShopCode.Relics;

[Pool(typeof(BusyShopRelicPool))]
public sealed class EternalRuin : CustomRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override int MerchantCost => 225;
    public override string PackedIconPath => "res://BusyShop/images/relics/eternal_ruin.png";
    protected override string PackedIconOutlinePath => PackedIconPath;
    protected override string BigIconPath => PackedIconPath;

    public override List<(string, string)>? Localization => LocManager.Instance.Language switch
    {
        "zhs" => new RelicLoc(
            "永恒毁灭",
            "拾起时，可从牌组中选择1张带有[gold]永恒[/gold]特性的牌并将其永久移除。",
            "所谓永恒，不过是尚未遇见足够锋利的裂隙。"),
        _ => new RelicLoc(
            "Eternal Ruin",
            "Upon pickup, you may choose 1 card with [gold]Eternal[/gold] from your deck and permanently remove it.",
            "Eternity lasts only until it meets a sharp enough fracture.")
    };
}
