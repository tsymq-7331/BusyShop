using BusyShop.BusyShopCode.Relics;
using BusyShop.BusyShopCode.Runtime;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;

namespace BusyShop.BusyShopCode.Diagnostics;

/// <summary>
/// 控制台测试命令：
/// - busyshop_test / busyshop_test relics：发放所有商店增强相关的原版与新增遗物
/// - busyshop_test gold [数量]：发放测试金币（默认 2000）
/// - busyshop_test state：输出当前玩家商店会话与跨房间状态
/// </summary>
public sealed class BusyShopTestConsoleCmd : AbstractConsoleCmd
{
    public override string CmdName => "busyshop_test";
    public override string Args => "[relics|gold [amount]|state]";
    public override string Description => "Provides test relics, gold, or state diagnostics for BusyShop.";
    public override bool IsNetworked => true;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        if (issuingPlayer == null)
            return new CmdResult(false, "A run is currently not in progress!");

        string mode = args.Length == 0 ? "relics" : args[0].ToLowerInvariant();
        return mode switch
        {
            "relics" => GiveTestRelics(issuingPlayer),
            "gold" => GiveGold(issuingPlayer, args),
            "state" => DumpState(issuingPlayer),
            _ => new CmdResult(false, $"Usage: {CmdName} {Args}")
        };
    }

    private static CmdResult GiveTestRelics(Player player)
    {
        List<RelicModel> relics = TestRelics().ToList();
        List<RelicModel> missing = relics
            .Where(relic => player.GetRelicById(relic.Id) == null)
            .ToList();

        if (missing.Count == 0)
            return new CmdResult(true, "All BusyShop test relics are already owned.");

        Task obtainTask = ObtainAll(missing, player);
        string added = string.Join(", ", missing.Select(r => r.Id.Entry));
        return new CmdResult(obtainTask, true, $"Adding {missing.Count} BusyShop test relics: {added}");
    }

    private static CmdResult GiveGold(Player player, string[] args)
    {
        int amount = 2000;
        if (args.Length >= 2 && (!int.TryParse(args[1], out amount) || amount <= 0))
            return new CmdResult(false, $"Invalid gold amount: {args[1]}");

        Task goldTask = PlayerCmd.GainGold(amount, player);
        return new CmdResult(goldTask, true, $"Granting {amount} gold to player {player.NetId}.");
    }

    private static CmdResult DumpState(Player player)
    {
        PlayerRunShopState runState = MainFile.ShopState.GetPlayerState(player);
        PlayerShopVisitState visit = MainFile.ShopState.GetVisitState(player);

        string summary =
            $"BusyShop State (Player={player.NetId}, Act={visit.ActIndex + 1}, Floor={visit.TotalFloor}):\n" +
            $"  Mode={MainFile.RuntimeMode.Current} (Enabled={MainFile.RuntimeMode.GameplayChangesAllowed})\n" +
            $"  MawBankDormant={runState.MawBankDormantFloorsRemaining}, PackageState={runState.PackageServiceState}\n" +
            $"  Purchases={visit.TotalPurchases}, ConsecutivePaidCards={visit.ConsecutivePaidCardPurchases}, GoldSpent={visit.GoldSpent}\n" +
            $"  ClaimedTiers={visit.ClaimedRewardTiers}, Refreshes={visit.RefreshCount}, ParasolFreeRefresh={visit.HasFreeRefreshFromParasol}\n" +
            $"  BargainUsed={visit.BargainUsed}, TargetEntry={visit.BargainTargetEntryId}, Mult={visit.BargainMultiplier:0.##}";

        return new CmdResult(true, summary);
    }

    private static IEnumerable<RelicModel> TestRelics()
    {
        yield return ModelDb.Relic<MealTicket>();
        yield return ModelDb.Relic<MembershipCard>();
        yield return ModelDb.Relic<TheCourier>();
        yield return ModelDb.Relic<MawBank>();
        yield return ModelDb.Relic<LuckyFysh>();
        yield return ModelDb.Relic<LordsParasol>();
        yield return ModelDb.Relic<OldCoin>();
        yield return ModelDb.Relic<BargainBell>();
        yield return ModelDb.Relic<PackageService>();
        yield return ModelDb.Relic<EternalRuin>();
    }

    private static async Task ObtainAll(IEnumerable<RelicModel> relics, Player player)
    {
        foreach (RelicModel relic in relics)
        {
            await RelicCmd.Obtain(relic.ToMutable(), player);
        }
    }
}
