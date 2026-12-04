using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>The map packets of the inventory: the server's answer to a put-down (✅ <c>0x91</c>, <c>0x00abe34a</c>).</summary>
public sealed class InventoryHandlers(ItemCursor cursor)
{
    /// <summary>Applies <paramref name="packet"/>; false when it is not an inventory packet.</summary>
    public bool Handle(object packet)
    {
        if (packet is not ItemMovedPacket moved)
            return false;
        cursor.Settle(moved);
        return true;
    }
}
