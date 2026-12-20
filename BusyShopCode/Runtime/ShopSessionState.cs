using System.Text.Json;
using BusyShop.BusyShopCode.Diagnostics;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;

namespace BusyShop.BusyShopCode.Runtime;

internal enum PackageServiceChargeState
{
    None = 0,
    Pending = 1,
    ActiveInCurrentShop = 2,
    Consumed = 3
}

[Flags]
internal enum SpendingRewardTierFlags
{
    None = 0,
    Potion = 1,
    Card = 2,
    Relic = 4
}

internal sealed class PlayerShopVisitState
{
    public int ActIndex { get; set; } = -1;
    public int TotalFloor { get; set; } = -1;

    public int TotalPurchases { get; set; }
    public int ConsecutivePaidCardPurchases { get; set; }
    public int GoldSpent { get; set; }
    public SpendingRewardTierFlags ClaimedRewardTiers { get; set; }

    public int RefreshCount { get; set; }
    public int TotalRefreshAttempts { get; set; }
    public bool HasFreeRefreshFromParasol { get; set; }
    public bool HasPaidPurchaseThisVisit { get; set; }

    public bool HasPurchasedFreePackageRelicThisVisit { get; set; }
    public HashSet<int> FreeRelicSlotIndices { get; set; } = new();

    public bool BargainUsed { get; set; }
    public uint? BargainTargetEntryId { get; set; }
    public double BargainMultiplier { get; set; } = 1.0;

    public bool MatchesFloor(IRunState runState)
    {
        return ActIndex == runState.CurrentActIndex && TotalFloor == runState.TotalFloor;
    }

    public void ResetForFloor(IRunState runState)
    {
        ActIndex = runState.CurrentActIndex;
        TotalFloor = runState.TotalFloor;
        TotalPurchases = 0;
        ConsecutivePaidCardPurchases = 0;
        GoldSpent = 0;
        ClaimedRewardTiers = SpendingRewardTierFlags.None;
        RefreshCount = 0;
        TotalRefreshAttempts = 0;
        HasFreeRefreshFromParasol = false;
        HasPaidPurchaseThisVisit = false;
        HasPurchasedFreePackageRelicThisVisit = false;
        FreeRelicSlotIndices.Clear();
        BargainUsed = false;
        BargainTargetEntryId = null;
        BargainMultiplier = 1.0;
    }
}

internal sealed class PlayerRunShopState
{
    public int MawBankDormantFloorsRemaining { get; set; }
    public PackageServiceChargeState PackageServiceState { get; set; } = PackageServiceChargeState.None;
    public bool HasAct3Gold888Reward { get; set; }
    public bool HasAct2TreasureMapChest { get; set; }
    public bool HasPackageServiceAppearedInShop { get; set; }
    public PlayerShopVisitState CurrentVisit { get; set; } = new();
}

internal sealed class BusyShopRunSnapshot
{
    public ulong RunSeed { get; set; }
    public Dictionary<ulong, PlayerRunShopState> Players { get; set; } = new();
}

/// <summary>
/// 管理本局内所有玩家的商店跨房间状态与当前商店会话状态，并与原版存档同步持久化。
/// </summary>
internal sealed class BusyShopStateStore
{
    private const string SnapshotFileName = "busyshop_run_state.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private BusyShopRunSnapshot? _snapshot;

    public PlayerRunShopState GetPlayerState(Player player)
    {
        EnsureLoadedForRun(player.RunState);
        if (!_snapshot!.Players.TryGetValue(player.NetId, out PlayerRunShopState? state))
        {
            state = new PlayerRunShopState();
            _snapshot.Players[player.NetId] = state;
        }
        return state;
    }

    public PlayerShopVisitState GetVisitState(Player player)
    {
        PlayerRunShopState state = GetPlayerState(player);
        if (!state.CurrentVisit.MatchesFloor(player.RunState))
        {
            state.CurrentVisit.ResetForFloor(player.RunState);
        }
        return state.CurrentVisit;
    }

    public void EnsureLoadedForRun(IRunState runState)
    {
        ulong seed = runState.Rng.Seed;
        if (_snapshot != null && _snapshot.RunSeed == seed)
            return;

        BusyShopRunSnapshot? loaded = TryLoadFromDisk(seed);
        if (loaded != null)
        {
            _snapshot = loaded;
            ShopTestLog.Info($"已从存档恢复商店状态快照（Seed={seed}, Players={loaded.Players.Count}）。");
            return;
        }

        _snapshot = new BusyShopRunSnapshot { RunSeed = seed };
        ShopTestLog.Info($"已初始化新局商店状态快照（Seed={seed}）。");
    }

    public void PrepareShopVisit(IRunState runState)
    {
        EnsureLoadedForRun(runState);
        foreach (Player player in runState.Players)
        {
            PlayerRunShopState state = GetPlayerState(player);
            if (!state.CurrentVisit.MatchesFloor(runState))
            {
                state.CurrentVisit.ResetForFloor(runState);
            }
        }
    }

    public void SaveToDisk()
    {
        if (_snapshot == null)
            return;

        string? path = TryGetSnapshotPath();
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(_snapshot, JsonOptions);
            File.WriteAllText(path, json);
            ShopTestLog.Info($"已保存商店状态快照至 {path}（Seed={_snapshot.RunSeed}）。");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"保存商店状态快照失败：{ex.Message}");
        }
    }

    public void ClearInMemory()
    {
        _snapshot = null;
    }

    public void DeleteDiskSnapshot()
    {
        _snapshot = null;
        string? path = TryGetSnapshotPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;

        try
        {
            File.Delete(path);
            ShopTestLog.Info($"已清理旧局商店状态快照：{path}");
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"清理商店状态快照失败：{ex.Message}");
        }
    }

    private static BusyShopRunSnapshot? TryLoadFromDisk(ulong expectedSeed)
    {
        string? path = TryGetSnapshotPath();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            string json = File.ReadAllText(path);
            BusyShopRunSnapshot? parsed = JsonSerializer.Deserialize<BusyShopRunSnapshot>(json, JsonOptions);
            if (parsed != null && parsed.RunSeed == expectedSeed)
                return parsed;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"读取商店状态快照失败：{ex.Message}");
        }

        return null;
    }

    private static string? TryGetSnapshotPath()
    {
        try
        {
            return SaveManager.Instance.GetProfileScopedPath(SnapshotFileName);
        }
        catch
        {
            return null;
        }
    }
}
