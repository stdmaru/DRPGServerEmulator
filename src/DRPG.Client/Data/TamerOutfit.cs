using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Data;

/// <summary>
/// ✅ The item ids that dress a tamer (<c>tamer+0x224..</c>, filled from the tail slots of <c>S2C 0x02</c> by <c>0x00b5bb50</c>), already
/// reduced the way <c>0x0099fb90</c> reads them: an id above its slot's limit carries the item id in its top digits and is divided by 10000.
/// Zero is the tamer's default piece.
/// </summary>
public readonly record struct TamerOutfit(int Socks, int Shoes, int Pants, int Gloves, int Shirt, int Jacket, int Hat, int Costume)
{
    /// <summary>✅ Tail slots 2..9 of <see cref="CharacterDataPacket.TailEquipment"/> (socks at byte 224 of the tail … costume at 980).</summary>
    public const int FirstTailSlot = 2;

    /// <summary>✅ <c>0x0099fb90</c>: the limit of each slot, socks to costume (the costume's is lower than the hat's).</summary>
    private static readonly int[] Limits = [0x1315474, 0x1c9eaf4, 0x2628174, 0x2fb17f4, 0x393ae74, 0x42c44f4, 0x4c4db74, 0x4789034];

    public static TamerOutfit Of(CharacterDataPacket character)
    {
        var tail = character.TailEquipment;
        int Id(int index)
        {
            int slot = FirstTailSlot + index;
            if (slot >= tail.Length)
                return 0;
            int id = unchecked((int)tail[slot].ItemId);
            return id > Limits[index] ? id / 10000 : id;
        }
        return new TamerOutfit(Id(0), Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7));
    }
}
