using System.Reflection;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Multiplayer;
using BusyShop.BusyShopCode.Patches;
using BusyShop.BusyShopCode.Relics;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Runtime;

internal static class ShopRefreshService
{
    private static readonly CardType[] DefaultColoredCardTypes =
    [
        CardType.Attack,
        CardType.Attack,
        CardType.Skill,
        CardType.Skill,
        CardType.Power
    ];

    private static readonly CardRarity[] DefaultColorlessCardRarities =
    [
        CardRarity.Uncommon,
        CardRarity.Rare
    ];

    private static readonly FieldInfo? CharacterCardContainerField =
        AccessTools.Field(typeof(NMerchantInventory), "_characterCardContainer");
    private static readonly FieldInfo? ColorlessCardContainerField =
        AccessTools.Field(typeof(NMerchantInventory), "_colorlessCardContainer");
    private static readonly FieldInfo? RelicContainerField =
        AccessTools.Field(typeof(NMerchantInventory), "_relicContainer");
    private static readonly FieldInfo? PotionContainerField =
        AccessTools.Field(typeof(NMerchantInventory), "_potionContainer");
    private static readonly MethodInfo? UpdateNavigationMethod =
        AccessTools.Method(typeof(NMerchantInventory), "UpdateNavigation");

    private static readonly FieldInfo? CardEntryTypeField =
        AccessTools.Field(typeof(MerchantCardEntry), "_cardType");
    private static readonly MethodInfo? CardCreationResultSetter =
        AccessTools.PropertySetter(typeof(MerchantCardEntry), nameof(MerchantCardEntry.CreationResult));
    private static readonly MethodInfo? CardIsOnSaleSetter =
        AccessTools.PropertySetter(typeof(MerchantCardEntry), nameof(MerchantCardEntry.IsOnSale));
    private static readonly MethodInfo? PotionModelSetter =
        AccessTools.PropertySetter(typeof(MerchantPotionEntry), nameof(MerchantPotionEntry.Model));
    private static readonly MethodInfo? RelicSetModelMethod =
        AccessTools.Method(typeof(MerchantRelicEntry), "SetModel", [typeof(RelicModel)]);
    private static readonly MethodInfo? EntryUpdateMethod =
        AccessTools.Method(typeof(MerchantEntry), "UpdateEntry");
    private static readonly MethodInfo? SlotUpdateVisualMethod =
        AccessTools.Method(typeof(NMerchantSlot), "UpdateVisual");

    private static readonly HashSet<ulong> RefreshInFlightPlayers = new();

    public static bool IsRefreshing(Player? player) => player != null && RefreshInFlightPlayers.Contains(player.NetId);

    public static void ClearTransientState() => RefreshInFlightPlayers.Clear();

    public static bool IsNormalShopSupported(MerchantInventory? inventory)
    {
        if (inventory == null || inventory.IsBlitzShop)
            return false;

        if (!MainFile.RuntimeMode.GameplayChangesAllowed || !BusyShopConfig.EnableShopRefresh)
            return false;

        IRunState runState = inventory.Player.RunState;
        return runState.CurrentRoom is MerchantRoom && runState.GameMode != GameMode.Blitz;
    }

    public static int GetRefreshCost(Player player, out bool isFree)
    {
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        if (visit.HasFreeRefreshFromParasol)
        {
            isFree = true;
            return 0;
        }

        isFree = false;
        int baseCost = Math.Max(0, BusyShopConfig.ShopRefreshBaseCost);
        int stepCost = Math.Max(0, BusyShopConfig.ShopRefreshCostIncrease);
        return baseCost + visit.RefreshCount * stepCost;
    }

    public static bool CanRefresh(MerchantInventory? inventory, out int cost, out bool isFree)
    {
        cost = 0;
        isFree = false;
        if (!IsNormalShopSupported(inventory))
            return false;

        Player player = inventory!.Player;
        if (RefreshInFlightPlayers.Contains(player.NetId))
            return false;

        cost = GetRefreshCost(player, out isFree);
        return isFree || player.Gold >= cost;
    }

    public static bool NeedsRefreshConfirmation(Player player)
    {
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);
        return visit.FreeRelicSlotIndices.Count > 0 || visit.BargainTargetEntryId.HasValue;
    }

    public static Task<bool> TryRefreshAsync(NMerchantInventory ui)
    {
        MerchantInventory? inventory = ui.Inventory;
        if (inventory == null)
            return Task.FromResult(false);

        return ExecuteRefreshAsync(inventory, ui, broadcast: true);
    }

    public static async Task<bool> ExecuteRefreshAsync(
        MerchantInventory inventory,
        NMerchantInventory? ui,
        bool broadcast)
    {
        if (!CanRefresh(inventory, out int cost, out bool isFree))
            return false;

        Player player = inventory.Player;
        RefreshInFlightPlayers.Add(player.NetId);
        if (ui != null)
        {
            ShopUiPatches.RefreshShopUi(ui);
        }

        try
        {
            if (broadcast)
            {
                ShopMultiplayerSync.BroadcastRefresh(player.RunState.RunLocation);
            }

            PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);

            if (isFree)
            {
                visit.HasFreeRefreshFromParasol = false;
            }
            else
            {
                if (cost > 0)
                {
                    await PlayerCmd.LoseGold(cost, player, GoldLossType.Spent);
                }
                visit.RefreshCount++;
            }

            visit.TotalRefreshAttempts++;
            if (ui != null)
            {
                ShopBargainService.CancelSelectMode();
            }

            bool shouldActivatePackage = ShopPackageService.HandleBeforeShopRefresh(player);
            visit.FreeRelicSlotIndices.Clear();
            visit.BargainTargetEntryId = null;
            visit.BargainMultiplier = 1.0;

            Rng refreshRng = ShopDeterministicRng.Create(player, ShopRngStream.Refresh, visit.TotalRefreshAttempts);
            RegenerateCharacterCards(inventory, player, refreshRng);
            RegenerateColorlessCards(inventory, player, refreshRng);
            RegenerateRelics(inventory, player, refreshRng);
            if (shouldActivatePackage)
            {
                ShopPackageService.ActivateAfterShopRefresh(inventory);
            }
            RegeneratePotions(inventory, player, refreshRng);
            inventory.CardRemovalEntry?.CalcCost();

            if (ui != null && GodotObject.IsInstanceValid(ui))
            {
                RebindUiSlots(ui, inventory);
            }

            ShopTestLog.Info(
                $"商店刷新完成：Player={player.NetId}, Free={isFree}, Cost={cost}, RefreshCount={visit.RefreshCount}, GoldSpent={visit.GoldSpent}, Broadcast={broadcast}");

            return true;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"商店刷新失败（Player={player.NetId}）：{ex}");
            return false;
        }
        finally
        {
            RefreshInFlightPlayers.Remove(player.NetId);
            if (ui != null)
            {
                ShopUiPatches.RefreshShopUi(ui);
            }
        }
    }

    private static void RegenerateCharacterCards(MerchantInventory inventory, Player player, Rng rng)
    {
        IReadOnlyList<MerchantCardEntry> entries = inventory.CharacterCardEntries;
        if (entries.Count == 0)
            return;

        List<CardModel> blacklist = new();
        CardPoolModel charPool = player.Character.CardPool;

        for (int i = 0; i < entries.Count; i++)
        {
            MerchantCardEntry entry = entries[i];
            CardType targetType = (CardType?)CardEntryTypeField?.GetValue(entry)
                ?? DefaultColoredCardTypes[i % DefaultColoredCardTypes.Length];

            CardCreationOptions options = new CardCreationOptions(
                [charPool],
                CardCreationSource.Shop,
                CardRarityOddsType.Shop,
                c => c.Type == targetType).WithRngOverride(rng);

            CardCreationResult creationResult = CreateCardWithFallback(player, blacklist, options);
            blacklist.Add(creationResult.Card.CanonicalInstance);

            CardCreationResultSetter?.Invoke(entry, [creationResult]);
            CardIsOnSaleSetter?.Invoke(entry, [false]);
        }

        int saleIndex = rng.NextInt(entries.Count);
        entries[saleIndex].SetOnSale();

        foreach (MerchantCardEntry entry in entries)
        {
            entry.CalcCost();
            EntryUpdateMethod?.Invoke(entry, null);
        }
    }

    private static void RegenerateColorlessCards(MerchantInventory inventory, Player player, Rng rng)
    {
        IReadOnlyList<MerchantCardEntry> entries = inventory.ColorlessCardEntries;
        if (entries.Count == 0)
            return;

        List<CardModel> blacklist = new();
        CardPoolModel colorlessPool = ModelDb.CardPool<ColorlessCardPool>();

        for (int i = 0; i < entries.Count; i++)
        {
            MerchantCardEntry entry = entries[i];
            CardRarity targetRarity = DefaultColorlessCardRarities[i % DefaultColorlessCardRarities.Length];

            CardCreationOptions options = new CardCreationOptions(
                [colorlessPool],
                CardCreationSource.Shop,
                CardRarityOddsType.Uniform,
                c => c.Rarity == targetRarity).WithRngOverride(rng);

            CardCreationResult creationResult = CreateCardWithFallback(player, blacklist, options);
            blacklist.Add(creationResult.Card.CanonicalInstance);

            CardCreationResultSetter?.Invoke(entry, [creationResult]);
            CardIsOnSaleSetter?.Invoke(entry, [false]);
            entry.CalcCost();
            EntryUpdateMethod?.Invoke(entry, null);
        }
    }

    private static CardCreationResult CreateCardWithFallback(Player player, List<CardModel> blacklist, CardCreationOptions options)
    {
        HashSet<CardModel> blocked = blacklist.ToHashSet();
        Func<CardModel, bool>? baseFilter = options.CardPoolFilter;
        CardCreationOptions filteredOptions = options.WithFilter(
            card => !blocked.Contains(card.CanonicalInstance) && (baseFilter == null || baseFilter(card)));

        CardCreationResult? picked = CardFactory.CreateForReward(player, 1, filteredOptions).FirstOrDefault();
        if (picked != null)
            return picked;

        return CardFactory.CreateForReward(player, 1, options).First();
    }

    private static void RegenerateRelics(MerchantInventory inventory, Player player, Rng rng)
    {
        IReadOnlyList<MerchantRelicEntry> entries = inventory.RelicEntries;
        if (entries.Count == 0)
            return;

        HashSet<RelicModel> blacklist = new();
        for (int i = 0; i < entries.Count; i++)
        {
            MerchantRelicEntry entry = entries[i];
            bool isShopSlot = i == entries.Count - 1;
            RelicModel relic;
            if (isShopSlot
                && ShopPackageService.ShouldGuaranteeInShop(player)
                && !blacklist.Contains(ModelDb.Relic<PackageService>()))
            {
                relic = ModelDb.Relic<PackageService>().ToMutable();
                ShopPackageService.MarkAppearedInShop(player);
                ShopTestLog.Info($"已满足打包服务出现条件（当前金币{player.Gold}），商店刷新必出打包服务遗物（本局仅1次）。");
            }
            else
            {
                RelicRarity rarity = isShopSlot ? RelicRarity.Shop : RelicFactory.RollRarity(rng);
                relic = RelicFactory
                    .PullNextRelicFromBack(player, rarity, r => !blacklist.Contains(r) && r.IsAllowedInShops)
                    .ToMutable();
            }

            blacklist.Add(relic.CanonicalInstance);
            RelicSetModelMethod?.Invoke(entry, [relic]);
            entry.CalcCost();
            EntryUpdateMethod?.Invoke(entry, null);
        }
    }

    private static void RegeneratePotions(MerchantInventory inventory, Player player, Rng rng)
    {
        IReadOnlyList<MerchantPotionEntry> entries = inventory.PotionEntries;
        if (entries.Count == 0)
            return;

        List<PotionModel> potions = PotionFactory
            .CreateRandomPotionsOutOfCombat(player, entries.Count, rng)
            .ToList();

        for (int i = 0; i < entries.Count; i++)
        {
            MerchantPotionEntry entry = entries[i];
            if (i < potions.Count)
            {
                PotionModelSetter?.Invoke(entry, [potions[i].ToMutable()]);
            }
            entry.CalcCost();
            EntryUpdateMethod?.Invoke(entry, null);
        }
    }

    private static void RebindUiSlots(NMerchantInventory ui, MerchantInventory inventory)
    {
        RebindSlots<NMerchantCard, MerchantCardEntry>(
            CharacterCardContainerField?.GetValue(ui) as Control,
            inventory.CharacterCardEntries,
            (slot, entry) => slot.FillSlot(entry));

        RebindSlots<NMerchantCard, MerchantCardEntry>(
            ColorlessCardContainerField?.GetValue(ui) as Control,
            inventory.ColorlessCardEntries,
            (slot, entry) => slot.FillSlot(entry));

        RebindSlots<NMerchantRelic, MerchantRelicEntry>(
            RelicContainerField?.GetValue(ui) as Control,
            inventory.RelicEntries,
            (slot, entry) => slot.FillSlot(entry));

        RebindSlots<NMerchantPotion, MerchantPotionEntry>(
            PotionContainerField?.GetValue(ui) as Control,
            inventory.PotionEntries,
            (slot, entry) => slot.FillSlot(entry));

        UpdateNavigationMethod?.Invoke(ui, null);
    }

    private static void RebindSlots<TSlot, TEntry>(
        Control? container,
        IReadOnlyList<TEntry> entries,
        Action<TSlot, TEntry> fillAction)
        where TSlot : NMerchantSlot
        where TEntry : MerchantEntry
    {
        if (container == null)
            return;

        List<TSlot> slots = container.GetChildren().OfType<TSlot>().ToList();
        int count = Math.Min(slots.Count, entries.Count);
        for (int i = 0; i < count; i++)
        {
            TSlot slot = slots[i];
            TEntry entry = entries[i];
            slot.Visible = true;
            fillAction(slot, entry);
            SlotUpdateVisualMethod?.Invoke(slot, null);
        }
    }
}
