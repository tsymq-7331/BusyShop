using BaseLib.Abstracts;
using BaseLib.Utils;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Runtime;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

namespace BusyShop.BusyShopCode.Relics;

[Pool(typeof(BusyShopRelicPool))]
public sealed class PackageService : CustomRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Shop;
    public override bool IsAllowedInShops => false;
    public override int MerchantCost => BusyShopConfig.PackageServiceBasePrice;
    public override string PackedIconPath => "res://BusyShop/images/relics/package_service.png";
    protected override string PackedIconOutlinePath => PackedIconPath;
    protected override string BigIconPath => PackedIconPath;

    public override List<(string, string)>? Localization => LocManager.Instance.Language switch
    {
        "zhs" => new RelicLoc(
            "打包服务",
            "固定售价[gold]888[/gold]金币。拾起时，可从牌组中选择移除1张基础打击和1张基础防御。本商店[gold]刷新[/gold]后或下一家普通[gold]商店[/gold]中的同轮4件遗物变为[gold]0金币[/gold]（拿取任意件、再次刷新后失效；未拿直接离店不失效）。",
            "“全都要？好眼光，我这就帮您打包。”"),
        _ => new RelicLoc(
            "Package Service",
            "Fixed price of [gold]888[/gold] Gold. Upon pickup, you may choose to remove 1 basic Strike and 1 basic Defend from your deck. Relics in the next [gold]Shop[/gold] or after a [gold]Refresh[/gold] cost [gold]0 Gold[/gold] for one batch (expires after taking any or refreshing again; leaving untouched preserves it).",
            "\"Taking the whole shelf? Splendid taste—I'll wrap them right up.\"")
    };

    public override async Task AfterObtained()
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || Owner == null)
            return;

        Flash();
        ShopPackageService.GrantPendingCharge(Owner);
        Status = RelicStatus.Active;

        int removedCount = 0;
        removedCount += await PromptRemoveBasicCardAsync(CardTag.Strike);
        removedCount += await PromptRemoveBasicCardAsync(CardTag.Defend);

        ShopTestLog.Info($"打包服务拾起完成：Player={Owner.NetId}, 移除基础牌={removedCount}张，已进入Pending蓄能状态。");
    }

    private async Task<int> PromptRemoveBasicCardAsync(CardTag tag)
    {
        if (Owner == null)
            return 0;

        bool IsCandidate(CardModel c) =>
            c.Rarity == CardRarity.Basic && c.Tags.Contains(tag) && c.IsRemovable;

        if (!PileType.Deck.GetPile(Owner).Cards.Any(IsCandidate))
            return 0;

        CardSelectorPrefs prefs = new(CardSelectorPrefs.RemoveSelectionPrompt, 1)
        {
            Cancelable = true,
            RequireManualConfirmation = true
        };

        List<CardModel> selected = (await CardSelectCmd.FromDeckGeneric(Owner, prefs, IsCandidate)).ToList();
        if (selected.Count == 0)
            return 0;

        await CardPileCmd.RemoveFromDeck(selected);
        return selected.Count;
    }
}
