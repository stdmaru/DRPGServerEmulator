using DRPG.Client.Startup;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// ✅ The right button on a bag item (<c>0x00b128c0</c> → <c>0x00b2a130</c>, the equipment part; docs/cliente/janelas.md#cursor-de-itens):
/// the item is equipped in the slot of its type without passing through the mouse.
/// </summary>
public sealed partial class ItemCursor
{
    /// <summary>✅ <c>0x00b2a130</c>'s texts: windows and states in yellow, the requirements in pink.</summary>
    public const int ExchangeEquipText = 0xaba, DepositEquipText = 0xabb, TradeEquipText = 0xabc, BattleRightText = 0xabd,
        MapEquipText = 0xab3, StallEquipText = 0xab9, Window1d4EquipText = 0xe29, TamerLevelText = 0xabf, TamerClassText = 0xe32,
        LeaderLevelText = 0xac0;

    /// <summary>✅ <c>0x00b2a130</c>: with one of these open the right button does nothing.</summary>
    public static readonly int[] RightSilentWindows = [0xa1, 0x3a, 0x5d];

    /// <summary>✅ <c>0x00b2a130</c>: the item type whose requirements are not checked (<c>+0x1c == 0x1a</c>).</summary>
    public const int NoRequirementType = 0x1a;

    /// <summary>
    /// ✅ <c>0x00b2a130(row, column, 3, record)</c> for the equipment of the item bag, in its order: nothing with an empty slot, an item
    /// without a table row or one of <see cref="RightSilentWindows"/>; the exchange (0x16), deposit (0x12) and trade (0xd, 0xc, 0xc6, 0xc8,
    /// 0xc9) windows, a battle, the stall (0x48) and window 0x1d4 refuse in yellow; a tamer level, class or leader level below the table's
    /// refuses in pink (not for type <see cref="NoRequirementType"/>); then the clothes and the equipment find their slot (<see cref="RightPlace"/>),
    /// the item is picked up without being drawn (<c>+0x2cd = 0</c>) and put down there with <c>C2S 0x91</c> (<c>0x00add290(place, 0, 0, 0)</c>)
    /// and the equipment points are counted again. ❓ The special ids (<c>0x22d</c>, <c>0x2726</c>, …), the items that are used rather than
    /// equipped, the map byte <c>DAT_011584f8+0x511c98</c> (−6: <see cref="MapEquipText"/>), <c>0x00b2ee10</c> and the types 0x1f/0x20 are not
    /// read. ❓ The original does not check that nothing is held; here a held item or a <c>0x91</c> out makes it do nothing.
    /// </summary>
    public void EquipFromBag(int row, int column)
    {
        var bags = _bags();
        int index = row * ItemPlaces.BagColumns + column;
        if (Holding || Waiting || bags is null || index < 0 || index >= bags.Items.Length)
            return;
        var item = bags.Items[index];
        if (item.ItemId == 0 || _items.Find(item.ItemId) is not { } info || _character() is not { } tamer)
            return;
        if (Array.Exists(RightSilentWindows, _windows.IsOpen))
            return;
        if (RefusedByWindow() is { } windowText)
        {
            Say(windowText, 0xff, 0xff, 0);
            return;
        }
        if (info.Type != NoRequirementType && RefusedByRequirement(info, tamer) is { } requirementText)
        {
            Say(requirementText, 0xff, 0x9f, 0xec);
            return;
        }
        if (RightPlace(item, info.Type, tamer) is not { } place)
            return;
        PickUp(item, ItemPlaces.Bag, row, column);
        Shown = false;
        Drop(place, 0, 0, ItemData.Empty);
        _equipmentChanged();
    }

    /// <summary>✅ <c>0x00b2a1e2..0x00b2a319</c>: the windows and states that refuse in yellow.</summary>
    private int? RefusedByWindow()
    {
        if (_windows.IsOpen(ExchangeWindow))
            return ExchangeEquipText;
        if (_windows.IsOpen(DepositWindow))
            return DepositEquipText;
        if (_windows.IsOpen(TradeWindow) || _windows.IsOpen(0xc) || _windows.IsOpen(0xc6) || _windows.IsOpen(0xc8) || _windows.IsOpen(0xc9))
            return TradeEquipText;
        if (_inBattle())
            return BattleRightText;
        if (_windows.IsOpen(StallWindow))
            return StallEquipText;
        if (_windows.IsOpen(0x1d4))
            return Window1d4EquipText;
        return null;
    }

    /// <summary>
    /// ✅ The table's tamer level (<c>+0x58</c>), class (<c>+0x5c</c> − 10 against <c>tamer+0x1c9</c>) and leader level (<c>+0x54</c>
    /// against the leader's <c>+0x2e</c>).
    /// </summary>
    private static int? RefusedByRequirement(ItemInfo info, CharacterDataPacket tamer)
    {
        if (tamer.Level < info.RequiredLevel)
            return TamerLevelText;
        if ((byte)tamer.TamerClass < info.RequiredClass - 10)
            return TamerClassText;
        if (tamer.Party.Length > 0 && tamer.Party[0].Level < info.RequiredLeaderLevel)
            return LeaderLevelText;
        return null;
    }

    /// <summary>
    /// ✅ The slot of the item's table type (<c>0x00b2a585..0x00b2aa1e</c>): the clothes (0xf..0x15 → place type − 1, 0x1c → 0x15,
    /// 0x28..0x2a → 0x51..0x53) refuse an expired one (<see cref="ExpiredWearText"/>) and one of the other sex in pink; crests (1) and
    /// digimentals (2) take the first empty of their three slots and the first one when all are taken; the aura (8, 0x1b), digivice (9),
    /// 0x17..0x19, the D-ark card (0x25, not <see cref="DarkCardRefused"/>) and the spirits (0x26, like the crests); 0x2c and 0x2d go to
    /// 0x55 and 0x56. Crests of the ids <c>0x00b10c90</c> also refuses say <see cref="NowText"/> in yellow. Null: nothing happens.
    /// </summary>
    private byte? RightPlace(ItemData item, int type, CharacterDataPacket tamer)
    {
        if (type is >= 0xf and <= 0x15 or 0x1c or >= 0x28 and <= 0x2a)
        {
            if (item.ItemId - 30_000_000u < 0x3938701u && (long)item.Amount - _serverNow() <= 0)
            {
                Refuse(ExpiredWearText);
                return null;
            }
            if (OtherSex(item) is { } sexText)
            {
                Say(sexText, 0xff, 0x9f, 0xec);
                return null;
            }
            return type switch
            {
                0x1c => 0x15,
                >= 0x28 => (byte)(ItemPlaces.FirstExtra + type - 0x28),
                _ => (byte)(type - 1),
            };
        }
        switch (type)
        {
            case 1:
                if (RightRefusedCrest(item.ItemId))
                {
                    Say(NowText, 0xff, 0xff, 0);
                    return null;
                }
                return FirstEmpty(tamer.PrimaryEquipment, 0, ItemPlaces.FirstPrimary);
            case 2:
                return FirstEmpty(tamer.PrimaryEquipment, 3, ItemPlaces.FirstPrimary + 3);
            case ItemPlaces.AuraType:
            case ItemPlaces.AuraEffectType:
                return ItemPlaces.Aura;
            case 9:
                return ItemPlaces.Digivice;
            case 0x17:
            case 0x18:
            case 0x19:
                return (byte)(type - 1);
            case 0x25:
                return item.ItemId == DarkCardRefused ? null : (byte)0x19;
            case 0x26:
                return FirstEmpty(tamer.TailEquipment, 14, 0x1a);
            case 0x2c:
                return 0x55;
            case 0x2d:
                return 0x56;
            default:
                return null;
        }
    }

    /// <summary>✅ The first record of three from <paramref name="first"/> without an item id (<c>tamer+0x1348</c>, …); the first one when all three are taken.</summary>
    private static byte FirstEmpty(ItemData[] records, int first, int firstPlace)
    {
        for (int i = 0; i < 3; i++)
        {
            if (first + i >= records.Length || records[first + i].ItemId == 0)
                return (byte)(firstPlace + i);
        }
        return (byte)firstPlace;
    }

    /// <summary>✅ <c>0x00b2a7c0..0x00b2a8a0</c>: the crest ids the right button refuses with <see cref="NowText"/>.</summary>
    private static bool RightRefusedCrest(uint id) => id is >= 0x36ba and <= 0x36bd or >= 0x371e and <= 0x3722 or >= 0x3782 and <= 0x3786
        or >= 0x37e6 and <= 0x37ea or >= 0x384a and <= 0x384e or >= 0x38ae and <= 0x38b2 or >= 0x3912 and <= 0x3916
        or >= 0x3976 and <= 0x397a or >= 0x39da and <= 0x39de or >= 0x3a3e and <= 0x3a41 or 0x3a4e;
}
