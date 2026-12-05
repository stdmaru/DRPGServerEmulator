using DRPG.Client.Net;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// The map packets of the inventory: the server's answer to a put-down (✅ <c>0x91</c>, <c>0x00abe34a</c>) and the bags sent again
/// (✅ <c>0xFC</c>, <c>0xabf7ef</c>).
/// </summary>
public sealed class InventoryHandlers(ItemCursor cursor, WorldSession session)
{
    /// <summary>Applies <paramref name="packet"/>; false when it is not an inventory packet.</summary>
    public bool Handle(object packet)
    {
        switch (packet)
        {
            case ItemMovedPacket moved:
                cursor.Settle(moved);
                return true;
            case CardMovedPacket moved:
                cursor.SettleCard(moved);
                return true;
            case InventoryRefreshS2CPacket refresh:
                // ✅ 0xabf7ef: the held card (0x00b3f2d0) and the held item (0x00b3f430) go back first, then 0x00af3860 writes the BITs
                // and both bags
                cursor.CancelCard();
                cursor.Cancel();
                session.UpdateInventory(refresh);
                return true;
            default:
                return false;
        }
    }
}
