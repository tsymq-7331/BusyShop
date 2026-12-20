using System.Reflection;
using BusyShop.BusyShopCode.Config;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Relics;
using BusyShop.BusyShopCode.Runtime;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Random;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class ShopRelicSlotPatches
{
    private static readonly FieldInfo? RelicContainerField =
        AccessTools.Field(typeof(NMerchantInventory), "_relicContainer");

    [HarmonyPatch(typeof(MerchantInventory), "GetDefaultRelicEntries")]
    [HarmonyPostfix]
    private static void ExpandNormalShopRelicSlots(Player player, ref List<MerchantRelicEntry> __result)
    {
        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return;

        if (__result == null)
            return;

        int targetCount = Math.Clamp(BusyShopConfig.ShopRelicSlotCount, 3, 6);
        if (__result.Count < targetCount)
        {
            HashSet<RelicModel> blacklist = __result
                .Select(e => e.Model?.CanonicalInstance)
                .OfType<RelicModel>()
                .ToHashSet();

            Rng extraRng = ShopDeterministicRng.Create(player, ShopRngStream.ExtraRelicSlot);
            int added = 0;

            while (__result.Count < targetCount)
            {
                RelicRarity rarity = RelicFactory.RollRarity(extraRng);
                RelicModel relic = RelicFactory
                    .PullNextRelicFromBack(player, rarity, r => !blacklist.Contains(r) && r.IsAllowedInShops)
                    .ToMutable();

                blacklist.Add(relic.CanonicalInstance);
                MerchantRelicEntry extraEntry = new(relic, player);

                // 保持原版商店专属遗物位于最后一个槽位，新增普通遗物插在其前方。
                int insertIndex = Math.Max(0, __result.Count - 1);
                __result.Insert(insertIndex, extraEntry);
                added++;
            }

            ShopTestLog.Info($"普通商店遗物槽位已扩容：+{added}（当前总槽位={__result.Count}）。");
        }

        EnsureGuaranteedPackageService(player, __result);
    }

    private static void EnsureGuaranteedPackageService(Player player, List<MerchantRelicEntry> entries)
    {
        if (entries.Count == 0 || !ShopPackageService.ShouldGuaranteeInShop(player))
            return;

        if (entries.Any(e => e.Model is PackageService))
            return;

        RelicModel packageRelic = ModelDb.Relic<PackageService>().ToMutable();
        entries[^1] = new MerchantRelicEntry(packageRelic, player);
        ShopPackageService.MarkAppearedInShop(player);
        ShopTestLog.Info($"已满足打包服务出现条件（当前金币{player.Gold}），普通商店必出打包服务遗物（本局仅1次）。");
    }

    [HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Initialize))]
    [HarmonyPrefix]
    private static void EnsureRelicSlotNodesBeforeInitialize(
        NMerchantInventory __instance,
        MerchantInventory inventory)
    {
        if (inventory == null || inventory.IsBlitzShop || inventory.RelicEntries.Count <= 3)
            return;

        if (RelicContainerField?.GetValue(__instance) is not Control relicContainer)
            return;

        List<NMerchantRelic> existing = relicContainer
            .GetChildren()
            .OfType<NMerchantRelic>()
            .ToList();

        int needed = inventory.RelicEntries.Count;
        if (existing.Count == 0 || existing.Count >= needed)
            return;

        int originalCount = existing.Count;
        float minX = existing.Min(n => n.Position.X);
        float maxX = existing.Max(n => n.Position.X);
        float baseY = existing[0].Position.Y;
        Vector2 baseScale = existing[0].Scale;

        NMerchantRelic template = existing[^1];
        for (int i = existing.Count; i < needed; i++)
        {
            if (template.Duplicate() is not NMerchantRelic clone)
                break;

            clone.Name = $"BusyShopRelicSlot{i + 1}";
            relicContainer.AddChild(clone);
            existing.Add(clone);
        }

        AdjustRelicContainerLayout(relicContainer, existing, originalCount, minX, maxX, baseY, baseScale);
    }

    private static void AdjustRelicContainerLayout(
        Control relicContainer,
        List<NMerchantRelic> slots,
        int originalCount,
        float minX,
        float maxX,
        float baseY,
        Vector2 baseScale)
    {
        int count = slots.Count;
        float scaleFactor = count switch
        {
            <= 4 => 0.94f,
            5 => 0.84f,
            _ => 0.76f
        };

        if (relicContainer is BoxContainer box)
        {
            int currentSep = box.GetThemeConstant("separation");
            int adjustedSep = Math.Max(4, (int)Math.Round(currentSep * (float)originalCount / count));
            box.AddThemeConstantOverride("separation", adjustedSep);
            foreach (NMerchantRelic slot in slots)
            {
                slot.Scale = baseScale * scaleFactor;
            }
            return;
        }

        // 非 BoxContainer 时按原始遗物区左右边界均匀重排 X 坐标。
        float origSpan = Math.Max(1f, maxX - minX);
        float origStep = originalCount > 1 ? origSpan / (originalCount - 1) : 128f;
        float extraMargin = origStep * 0.12f;
        float startX = minX - extraMargin;
        float endX = maxX + extraMargin;
        float step = count > 1 ? (endX - startX) / (count - 1) : 0f;

        for (int i = 0; i < count; i++)
        {
            NMerchantRelic slot = slots[i];
            slot.Position = new Vector2(startX + step * i, baseY);
            slot.Scale = baseScale * scaleFactor;
        }
    }
}
