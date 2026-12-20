using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Runtime;

internal static class ShopSpendingRewardService
{
    // STS2 LocManager 仅加载原版已注册的本地化表，自定义词条合并到 settings_ui 中。
    private const string UiLocTable = "settings_ui";

    private readonly record struct RewardTier(
        SpendingRewardTierFlags Flag,
        int Threshold,
        string LabelKey,
        string FallbackLabel);

    public static async Task CheckAndOfferRewardsAsync(Player player)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || !BusyShopConfig.EnableSpendingRewards)
            return;

        if (player.RunState.CurrentRoom is not MerchantRoom || player.RunState.GameMode == GameMode.Blitz)
            return;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        List<Reward> rewardsToOffer = new();

        if (ShouldGrantTier(visit, SpendingRewardTierFlags.Potion, BusyShopConfig.SpendingRewardPotion))
        {
            visit.ClaimedRewardTiers |= SpendingRewardTierFlags.Potion;
            Rng rng = ShopDeterministicRng.Create(player, ShopRngStream.Reward, 1);
            PotionModel? potion = PotionFactory.CreateRandomPotionOutOfCombat(player, rng)?.ToMutable();
            if (potion != null)
            {
                rewardsToOffer.Add(new PotionReward(potion, player));
                ShopTestLog.Info($"消费里程达成（药水，累计{visit.GoldSpent}金币）：Player={player.NetId}, Potion={potion.Id}");
            }
        }

        if (ShouldGrantTier(visit, SpendingRewardTierFlags.Card, BusyShopConfig.SpendingRewardCard))
        {
            visit.ClaimedRewardTiers |= SpendingRewardTierFlags.Card;
            Rng rng = ShopDeterministicRng.Create(player, ShopRngStream.Reward, 2);
            CardCreationOptions options = CardCreationOptions
                .ForNonCombatWithDefaultOdds([player.Character.CardPool])
                .WithRngOverride(rng);
            rewardsToOffer.Add(new CardReward(options, 3, player));
            ShopTestLog.Info($"消费里程达成（卡牌3选1，累计{visit.GoldSpent}金币）：Player={player.NetId}");
        }

        if (ShouldGrantTier(visit, SpendingRewardTierFlags.Relic, BusyShopConfig.SpendingRewardRelic))
        {
            visit.ClaimedRewardTiers |= SpendingRewardTierFlags.Relic;
            Rng rng = ShopDeterministicRng.Create(player, ShopRngStream.Reward, 3);
            RelicRarity rarity = RelicFactory.RollRarity(rng);
            RelicModel relic = RelicFactory.PullNextRelicFromBack(player, rarity, _ => true).ToMutable();
            rewardsToOffer.Add(new RelicReward(relic, player, rng));
            ShopTestLog.Info($"消费里程达成（遗物，累计{visit.GoldSpent}金币）：Player={player.NetId}, Relic={relic.Id}");
        }

        if (rewardsToOffer.Count > 0)
        {
            await RewardsCmd.OfferCustom(player, rewardsToOffer);
        }
    }

    public static string? GetProgressText(Player player)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed || !BusyShopConfig.EnableSpendingRewards)
            return null;

        List<RewardTier> enabledTiers = GetEnabledTiers();
        if (enabledTiers.Count == 0)
            return null;

        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        int nextIndex = enabledTiers.FindIndex(t => !visit.ClaimedRewardTiers.HasFlag(t.Flag));
        if (nextIndex < 0)
        {
            return GetLocText("BUSYSHOP.spending.done", "消费奖励：已全部领取");
        }

        RewardTier nextTier = enabledTiers[nextIndex];
        string rewardName = GetLocText(nextTier.LabelKey, nextTier.FallbackLabel);
        try
        {
            LocString? loc = LocString.GetIfExists(UiLocTable, "BUSYSHOP.spending.progress");
            if (loc != null)
            {
                loc.Add("Spent", visit.GoldSpent);
                loc.Add("Target", nextTier.Threshold);
                loc.Add("Reward", rewardName);
                string formatted = loc.GetFormattedText();
                if (!string.IsNullOrWhiteSpace(formatted))
                    return formatted;
            }
        }
        catch (LocException)
        {
        }

        return $"消费奖励：{visit.GoldSpent}/{nextTier.Threshold}（{rewardName}）";
    }

    internal static string GetLocText(string key, string fallback)
    {
        try
        {
            LocString? loc = LocString.GetIfExists(UiLocTable, key);
            if (loc == null)
                return fallback;

            string text = loc.GetFormattedText();
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }
        catch (LocException)
        {
            return fallback;
        }
    }

    private static bool ShouldGrantTier(PlayerShopVisitState visit, SpendingRewardTierFlags flag, int threshold)
    {
        return threshold > 0
            && visit.GoldSpent >= threshold
            && !visit.ClaimedRewardTiers.HasFlag(flag);
    }

    private static List<RewardTier> GetEnabledTiers()
    {
        List<RewardTier> tiers = new();
        if (BusyShopConfig.SpendingRewardPotion > 0)
            tiers.Add(new RewardTier(SpendingRewardTierFlags.Potion, BusyShopConfig.SpendingRewardPotion, "BUSYSHOP.spending.potion", "药水"));
        if (BusyShopConfig.SpendingRewardCard > 0)
            tiers.Add(new RewardTier(SpendingRewardTierFlags.Card, BusyShopConfig.SpendingRewardCard, "BUSYSHOP.spending.card", "卡牌"));
        if (BusyShopConfig.SpendingRewardRelic > 0)
            tiers.Add(new RewardTier(SpendingRewardTierFlags.Relic, BusyShopConfig.SpendingRewardRelic, "BUSYSHOP.spending.relic", "遗物"));

        tiers.Sort((a, b) => a.Threshold.CompareTo(b.Threshold));
        return tiers;
    }
}
