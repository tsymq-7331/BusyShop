using BaseLib.Abstracts;
using BaseLib.Utils;
using BusyShop.BusyShopCode.Diagnostics;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;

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

    public override async Task AfterObtained()
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || Owner == null)
            return;

        List<CardModel> eternalCards = PileType.Deck
            .GetPile(Owner)
            .Cards
            .Where(c => c.Keywords.Contains(CardKeyword.Eternal))
            .ToList();

        if (eternalCards.Count == 0)
        {
            ShopTestLog.Info($"永恒毁灭拾起：牌组中无可移除的永恒牌（Player={Owner.NetId}）。");
            return;
        }

        CardSelectorPrefs prefs = new(CardSelectorPrefs.RemoveSelectionPrompt, 1)
        {
            Cancelable = true,
            RequireManualConfirmation = true
        };

        IEnumerable<CardModel> selected = await CardSelectCmd.FromDeckGeneric(
            Owner,
            prefs,
            c => c.Keywords.Contains(CardKeyword.Eternal));

        List<CardModel> toRemove = selected.ToList();
        if (toRemove.Count == 0)
        {
            ShopTestLog.Info($"永恒毁灭拾起：玩家取消了永恒牌移除（Player={Owner.NetId}）。");
            return;
        }

        Flash();
        foreach (CardModel card in toRemove)
        {
            // 先剥离 Eternal 关键词再移除，防止底层删牌校验拦截不可移除卡牌。
            card.RemoveKeyword(CardKeyword.Eternal);
        }

        await CardPileCmd.RemoveFromDeck(toRemove);
        string names = string.Join(", ", toRemove.Select(c => c.Id.Entry));
        ShopTestLog.Info($"永恒毁灭已永久移除永恒牌：Player={Owner.NetId}, Cards={names}");
    }
}
