using DRPG.Client.Net;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>What the inventory asks of the server, the only place of the feature that sends a packet.</summary>
public sealed class InventoryActions(WorldSession session)
{
    /// <summary>✅ <c>0x00adfbad</c>: <c>C2S 0x91</c>, the held item put down.</summary>
    public void MoveItem(MoveItemRequest request) => session.SendItemMove(request);

    /// <summary>✅ <c>0x00ad6730</c>: <c>C2S 0x90</c>, the held card put down.</summary>
    public void MoveCard(MoveCardRequest request) => session.SendCardMove(request);

    /// <summary>✅ <c>0x00ae3820</c>: <c>C2S 0x148</c>, sort a bag.</summary>
    public void SortBag(SortBagRequest request) => session.SendSortBag(request);
}
