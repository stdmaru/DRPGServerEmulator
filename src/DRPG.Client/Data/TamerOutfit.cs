using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Data;

/// <summary>
/// ✅ The item ids that dress a tamer (<c>tamer+0x224..</c>, filled from the tail slots of <c>S2C 0x02</c> by <c>0x00b5bb50</c>), already
/// reduced the way <c>0x0099fb90</c> reads them: an id above its slot's limit carries the item id in its top digits and is divided by 10000.
/// Zero is the tamer's default piece. The effect slots and the raw ids are read unreduced, as the effect functions compare them.
/// </summary>
/// <param name="Wings">✅ Raw outfit <c>[8]</c> (item type 40, tail slot 17).</param>
/// <param name="Floating">✅ Raw outfit <c>[9]</c> (item type 41, tail slot 18).</param>
/// <param name="Emblem">✅ Raw outfit <c>[10]</c> (item type 42, tail slot 19).</param>
/// <param name="RawGloves">✅ Raw outfit <c>[3]</c>: <c>0x009a6b00</c> looks the glove effect up by it.</param>
/// <param name="RawCostume">✅ Raw outfit <c>[7]</c>: <c>0x009a1ff0</c> compares it with the cycle costumes.</param>
/// <param name="Aura">✅ Raw tail slot 0 (<c>tamer+0x36ac</c>), drawn by the field queue (<see cref="TamerAura"/>), not by the doll.</param>
public readonly record struct TamerOutfit(
    int Socks, int Shoes, int Pants, int Gloves, int Shirt, int Jacket, int Hat, int Costume,
    int Wings = 0, int Floating = 0, int Emblem = 0, int RawGloves = 0, int RawCostume = 0, int Aura = 0)
{
    /// <summary>✅ Tail slots 2..9 of <see cref="CharacterDataPacket.TailEquipment"/> (socks at byte 224 of the tail … costume at 980).</summary>
    public const int FirstTailSlot = 2;

    /// <summary>✅ The wings, floating effect and emblem are tail slots 17, 18 and 19 (bytes 2144, 2252 and 2360 of the tail).</summary>
    public const int WingsTailSlot = 17, FloatingTailSlot = 18, EmblemTailSlot = 19;

    /// <summary>✅ The aura is tail slot 0 (byte 4724 of the packet, the start of the tail).</summary>
    public const int AuraTailSlot = 0;

    /// <summary>✅ <c>0x0099fb90</c>: the limit of each slot, socks to costume (the costume's is lower than the hat's).</summary>
    private static readonly int[] Limits = [0x1315474, 0x1c9eaf4, 0x2628174, 0x2fb17f4, 0x393ae74, 0x42c44f4, 0x4c4db74, 0x4789034];

    public static TamerOutfit Of(CharacterDataPacket character)
    {
        var tail = character.TailEquipment;
        int Raw(int slot) => slot < tail.Length ? unchecked((int)tail[slot].ItemId) : 0;
        int Id(int index)
        {
            int id = Raw(FirstTailSlot + index);
            return id > Limits[index] ? id / 10000 : id;
        }
        return new TamerOutfit(Id(0), Id(1), Id(2), Id(3), Id(4), Id(5), Id(6), Id(7),
            Raw(WingsTailSlot), Raw(FloatingTailSlot), Raw(EmblemTailSlot), Raw(FirstTailSlot + 3), Raw(FirstTailSlot + 7),
            Raw(AuraTailSlot));
    }
}
