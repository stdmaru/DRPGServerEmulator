using DRPG.Shared.Packets.Map;

namespace DRPG.Client.World;

/// <summary>
/// ✅ <c>0x00b4d290</c> lines 350-386: the move state a ground click gives the tamer, from the costume (<c>tamer+0x3a80</c>, item id of
/// the CostumeSet slot, tail slot 9 of <c>S2C 0x02</c> at byte 5708; the Digivice at <c>+0x3714</c> is byte 4832, so the tamer
/// object is the packet at <c>+0x2434</c>). <c>+0xc168</c> == 0 would walk (4), but only <c>0x00b5a240</c> writes it, with 1.
/// </summary>
public static class TamerSpeed
{
    /// <summary>✅ Index of the CostumeSet slot in <see cref="CharacterDataPacket.TailEquipment"/> (tail offset 980).</summary>
    public const int CostumeSlot = 9;

    /// <summary>✅ The ids that always run fast: 0x5cc9, 0x1d69, 0x1d6b, 0x1d6c, 0x6003, 0x6017.</summary>
    private static readonly HashSet<int> FastCostumes = [0x5cc9, 0x1d69, 0x1d6b, 0x1d6c, 0x6003, 0x6017];

    public static MoveState StateFor(CharacterDataPacket character, long serverUnixNow)
    {
        var tail = character.TailEquipment;
        if (tail.Length <= CostumeSlot)
            return MoveState.Run;
        var costume = tail[CostumeSlot];
        int id = unchecked((int)costume.ItemId);
        // ✅ ids 75 010 501..89 999 999 carry the item id in their top digits
        if (unchecked((uint)id + 0xfb876e3bu) < 0xe4b8bbu)
            id /= 10000;
        if (unchecked((uint)(id - 0x1db1)) < 399)
        {
            // ✅ 7601..7999: fast while the expiry (+12, Unix UTC, on the server's clock) is at least 1 s away; 7610..7615 run
            if (unchecked((uint)(id - 0x1dba)) < 6)
                return MoveState.Run;
            int remaining = Math.Max(0, unchecked((int)costume.Amount - (int)serverUnixNow));
            return remaining < 1 ? MoveState.Run : MoveState.Fast;
        }
        return FastCostumes.Contains(id) ? MoveState.Fast : MoveState.Run;
    }
}
