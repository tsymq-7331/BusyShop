using BaseLib.Abstracts;
using BusyShop.BusyShopCode.Diagnostics;
using BusyShop.BusyShopCode.Runtime;
using Godot;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Runs;

namespace BusyShop.BusyShopCode.Multiplayer;

/// <summary>
/// 联机商店刷新同步消息：基于 BaseLib 的位置定向消息队列，确保所有端在进入对应商店房间后按顺序确定性刷新。
/// </summary>
public struct ShopRefreshNetMessage : ICustomTargetedMessage
{
    public RunLocation Location { get; set; }

    public bool IsRewardMessage => false;
    public bool ShouldBroadcast => true;
    public bool ShouldBuffer => true;
    public NetTransferMode Mode => NetTransferMode.Reliable;
    public LogLevel LogLevel => LogLevel.Debug;

    public void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
    }

    public void Deserialize(PacketReader reader)
    {
        Location = reader.Read<RunLocation>();
    }

    public void HandleMessage(ulong senderId)
    {
        _ = ShopMultiplayerSync.HandleRemoteRefreshAsync(senderId);
    }
}

/// <summary>
/// 联机讨价还价铃同步消息：同步砍价目标商品 ID，各端以确定性 RNG 得出完全一致的折扣或涨价倍率。
/// </summary>
public struct ShopBargainNetMessage : ICustomTargetedMessage
{
    public RunLocation Location { get; set; }
    public uint EntryId { get; set; }

    public bool IsRewardMessage => false;
    public bool ShouldBroadcast => true;
    public bool ShouldBuffer => true;
    public NetTransferMode Mode => NetTransferMode.Reliable;
    public LogLevel LogLevel => LogLevel.Debug;

    public void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteUInt(EntryId, 32);
    }

    public void Deserialize(PacketReader reader)
    {
        Location = reader.Read<RunLocation>();
        EntryId = reader.ReadUInt(32);
    }

    public void HandleMessage(ulong senderId)
    {
        ShopMultiplayerSync.HandleRemoteBargain(senderId, EntryId);
    }
}

internal static class ShopMultiplayerSync
{
    public static void BroadcastRefresh(RunLocation location)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null || !netService.Type.IsMultiplayer())
            return;

        ShopRefreshNetMessage message = new() { Location = location };
        CustomTargetedMessageWrapper.Send(message, netService);
        ShopTestLog.Info($"已广播联机商店刷新消息：Location={location}");
    }

    public static void BroadcastBargain(RunLocation location, uint entryId)
    {
        INetGameService? netService = RunManager.Instance?.NetService;
        if (netService == null || !netService.Type.IsMultiplayer())
            return;

        ShopBargainNetMessage message = new() { Location = location, EntryId = entryId };
        CustomTargetedMessageWrapper.Send(message, netService);
        ShopTestLog.Info($"已广播联机讨价还价消息：Location={location}, EntryId={entryId}");
    }

    public static MerchantInventory? ResolveInventory(Player player)
    {
        MerchantInventory? synced = RunManager.Instance?.MerchantSynchronizer?.GetInventoryFor(player);
        if (synced != null)
            return synced;

        MerchantInventory? local = NMerchantRoom.Instance?.Inventory?.Inventory;
        if (local != null && ReferenceEquals(local.Player, player))
            return local;

        return null;
    }

    public static NMerchantInventory? ResolveLocalUiIfMatches(MerchantInventory inventory)
    {
        NMerchantInventory? ui = NMerchantRoom.Instance?.Inventory;
        if (ui != null && GodotObject.IsInstanceValid(ui) && ReferenceEquals(ui.Inventory, inventory))
            return ui;

        return null;
    }

    internal static async Task HandleRemoteRefreshAsync(ulong senderId)
    {
        try
        {
            if (!TryResolveRemotePlayerAndInventory(senderId, out Player? player, out MerchantInventory? inventory))
                return;

            ShopTestLog.Info($"收到远端商店刷新同步消息：Sender={player!.NetId}");
            NMerchantInventory? ui = ResolveLocalUiIfMatches(inventory!);
            await ShopRefreshService.ExecuteRefreshAsync(inventory!, ui, broadcast: false);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"处理远端商店刷新同步消息失败（Sender={senderId}）：{ex}");
        }
    }

    internal static void HandleRemoteBargain(ulong senderId, uint entryId)
    {
        try
        {
            if (!TryResolveRemotePlayerAndInventory(senderId, out Player? player, out MerchantInventory? inventory))
                return;

            MerchantEntry? target = inventory!.AllEntries.FirstOrDefault(e => e.Id == entryId);
            if (target == null)
            {
                ShopTestLog.Info($"远端讨价还价同步忽略：未找到商品（Sender={player!.NetId}, EntryId={entryId}）。");
                return;
            }

            ShopTestLog.Info($"收到远端讨价还价同步消息：Sender={player!.NetId}, EntryId={entryId}");
            ShopBargainService.ExecuteHaggle(inventory, target, slot: null, broadcast: false, out _);
        }
        catch (Exception ex)
        {
            MainFile.Logger.Error($"处理远端讨价还价同步消息失败（Sender={senderId}, EntryId={entryId}）：{ex}");
        }
    }

    private static bool TryResolveRemotePlayerAndInventory(
        ulong senderId,
        out Player? player,
        out MerchantInventory? inventory)
    {
        player = null;
        inventory = null;

        if (!MainFile.RuntimeMode.GameplayChangesAllowed)
            return false;

        RunManager? runManager = RunManager.Instance;
        INetGameService? netService = runManager?.NetService;
        if (runManager == null || netService == null || !netService.Type.IsMultiplayer())
            return false;

        if (senderId == netService.NetId)
            return false;

        player = runManager.DebugOnlyGetState()?.GetPlayer(senderId);
        if (player == null)
            return false;

        inventory = ResolveInventory(player);
        return inventory != null;
    }
}
