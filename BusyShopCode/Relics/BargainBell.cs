using BaseLib.Abstracts;
using BaseLib.Utils;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization;

namespace BusyShop.BusyShopCode.Relics;

[Pool(typeof(BusyShopRelicPool))]
public sealed class BargainBell : CustomRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override int MerchantCost => 200;
    public override string PackedIconPath => "res://BusyShop/images/relics/bargain_bell.png";
    protected override string PackedIconOutlinePath => PackedIconPath;
    protected override string BigIconPath => PackedIconPath;

    public override List<(string, string)>? Localization => LocManager.Instance.Language switch
    {
        "zhs" => new RelicLoc(
            "讨价还价铃",
            "每个普通[gold]商店[/gold]可对一件商品讨价还价1次：可能降低[green]30%[/green]价格、保持不变或提高[red]15%[/red]价格。",
            "清脆的铃声响起，商人的眉头轻轻一皱。"),
        _ => new RelicLoc(
            "Bargain Bell",
            "Once per normal [gold]Shop[/gold], haggle over one item: its price may drop by [green]30%[/green], stay unchanged, or rise by [red]15%[/red].",
            "A crisp chime rings out, and the Merchant raises an eyebrow.")
    };
}
