using DRPG.Client.Features.Tamer;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// ✅ The place codes of an item (<c>0x00b3ee30</c>, <c>0x00b3f430</c>, <c>0x00aefe40</c>; docs/cliente/janelas.md#cursor-de-itens): 1 the
/// ground, 3 the item bag (row · 6 + column), 4..9 the six primary records of <c>0x02</c>, then the tail: 0xb aura, 0xc digivice,
/// 0xe..0x1c the tail records 2..16 and 0x51..0x56 the records 17..22.
/// </summary>
public static class ItemPlaces
{
    public const byte Ground = 1, Bag = 3, FirstPrimary = 4, Aura = 0xb, Digivice = 0xc, FirstClothes = 0xe, LastMiddle = 0x1c,
        FirstExtra = 0x51, LastExtra = 0x56;

    /// <summary>✅ The bag's six columns (<c>0x00b29b60</c>: index = row · 6 + column).</summary>
    public const int BagColumns = 6;

    /// <summary>✅ <c>0x00b0e960</c>: the aura slot takes an item of type 8 or 0x1b; any other type is ignored without a message.</summary>
    public const byte AuraType = 8, AuraEffectType = 0x1b;

    /// <summary>The place of an equipment record.</summary>
    public static byte Of(EquipmentSlot slot)
    {
        if (!slot.IsTail)
            return (byte)(FirstPrimary + slot.Index);
        return slot.Index switch
        {
            0 => Aura,
            1 => Digivice,
            >= 2 and <= 16 => (byte)(Digivice + slot.Index),
            _ => (byte)(FirstExtra + slot.Index - 17),
        };
    }

    /// <summary>The equipment record of a place; null for the bag, the ground and the places the client does not draw.</summary>
    public static EquipmentSlot? SlotOf(byte place) => place switch
    {
        >= FirstPrimary and <= FirstPrimary + 5 => EquipmentSlot.Primary(place - FirstPrimary),
        Aura => EquipmentSlot.Tail(0),
        Digivice => EquipmentSlot.Tail(1),
        >= FirstClothes and <= LastMiddle => EquipmentSlot.Tail(place - Digivice),
        >= FirstExtra and <= LastExtra => EquipmentSlot.Tail(17 + place - FirstExtra),
        _ => null,
    };

    /// <summary>
    /// ✅ The item type each equipment slot asks <c>0x00b10c90</c> for (<c>0x00b0e960</c>, <c>0x00b0e110</c>): crests 1, digimentals 2,
    /// digivice 9, the clothes the place + 1 (the set 0x1c), 0x16..0x18 the place + 1, the D-ark card 0x25, 0x1a..0x1c 0x26 and
    /// 0x51..0x56 0x28..0x2d. The aura is <see cref="AuraType"/> or <see cref="AuraEffectType"/>. Null for any other place.
    /// </summary>
    public static byte? RequiredType(byte place) => place switch
    {
        4 or 5 or 6 => 1,
        7 or 8 or 9 => 2,
        Digivice => 9,
        0xe or 0xf or 0x10 or 0x11 or 0x12 or 0x13 or 0x14 => (byte)(place + 1),
        0x15 => 0x1c,
        0x16 or 0x17 or 0x18 => (byte)(place + 1),
        0x19 => 0x25,
        0x1a or 0x1b or 0x1c => 0x26,
        >= FirstExtra and <= LastExtra => (byte)(0x28 + place - FirstExtra),
        _ => null,
    };

    /// <summary>✅ <c>0x00ad30a0</c>: the equipment types (a refused move of one of them blames the level).</summary>
    public static bool IsEquipmentType(byte type) => type is 1 or 2 or 9 or 8 or 0x1b or 0x17 or 0x18 or 0x19 or 0x26
        or 0x28 or 0x29 or 0x2a or 0x2b or 0x2c or 0x2d;
}
