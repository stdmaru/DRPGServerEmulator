using DRPG.Shared.Protocol;

namespace DRPG.Shared.Packets.Map;

/// <summary>
/// ✅ The 20-byte head of the <c>0x91</c> both ways (<c>0x00add290</c>, <c>0x00add878</c>): u8 source place, u8 target place (the
/// <c>ItemPlace</c> codes: 1 ground, 3 bag, 4..9 primary equipment, 0xb.. tail equipment), u16 0, i32 source row and column, i32
/// target row and column (0 for an equipment slot). The client takes the source from the held item (<c>cursor+0x2ce/+0x2d0/+0x2d2</c>).
/// </summary>
public readonly record struct ItemMoveRoute(byte From, byte To, int FromRow, int FromColumn, int ToRow, int ToColumn)
{
    public const int Length = 20;

    public static ItemMoveRoute Read(PacketReader r)
    {
        var from = r.ReadU8();
        var to = r.ReadU8();
        r.ReadU16();                            // 0
        return new(from, to, r.ReadI32(), r.ReadI32(), r.ReadI32(), r.ReadI32());
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8(From);
        w.WriteU8(To);
        w.WriteU16(0);
        w.WriteI32(FromRow);
        w.WriteI32(FromColumn);
        w.WriteI32(ToRow);
        w.WriteI32(ToColumn);
    }
}

/// <summary>
/// ✅ C2S <c>0x91</c> (250 B, v322; <c>0x00adfbad</c>: <c>0x009b4ab0(0x91, buffer, 0xec)</c> and the 14 zero bytes every request ends
/// with): the route, the held item (<c>cursor+0x260</c>) and the record that was in the target slot (zeros for an equipment slot).
/// </summary>
public sealed record MoveItemRequest(ItemMoveRoute Route, ItemData Item, ItemData Target) : ITwoWayPacket<MoveItemRequest>
{
    public const int BodyLength = ItemMoveRoute.Length + 2 * ItemData.Length;

    public static ushort Opcode => (ushort)MapOpcode.ItemDropGet;
    public static PacketLength Length => PacketLength.Exact(BodyLength + 14);

    public static MoveItemRequest Read(PacketReader r)
    {
        var route = ItemMoveRoute.Read(r);
        var item = ItemData.Read(r);
        var target = ItemData.Read(r);
        r.Skip(14);
        return new(route, item, target);
    }

    public void Write(PacketWriter w)
    {
        Route.Write(w);
        Item.Write(w);
        Target.Write(w);
        w.WriteZeros(14);
    }
}

/// <summary>
/// ✅ S2C <c>0x91</c> (236 B, v322; <c>0x00abe34a</c> → <c>0x00aefe40</c>): the route, the item as it now is in the target and the record
/// the target held before (zeros when it was empty; the client puts it in the cursor). An item uid of 0 is a refusal.
/// </summary>
public sealed record ItemMovedPacket(ItemMoveRoute Route, ItemData Item, ItemData Displaced) : ITwoWayPacket<ItemMovedPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.ItemDropGet;
    public static PacketLength Length => PacketLength.Exact(MoveItemRequest.BodyLength);

    public static ItemMovedPacket Read(PacketReader r) => new(ItemMoveRoute.Read(r), ItemData.Read(r), ItemData.Read(r));

    public void Write(PacketWriter w)
    {
        Route.Write(w);
        Item.Write(w);
        Displaced.Write(w);
    }
}
