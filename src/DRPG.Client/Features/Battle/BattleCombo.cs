using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ The combo chains of <c>CGameMgr</c> (<c>0x00af4f60</c> lines 337-352, <c>0x007f4080</c> step 9): an S2C <c>0x67</c> marked
/// beforehand is kept instead of played, and the actor plays it at the end of its action instead of running back.
/// <list type="bullet">
/// <item>A (<c>+0x33b8</c> → <c>+0x33bc</c>): EC 100 (Alpha inForce, shown as 0x14), replayed by Alphamon Ouryuken (0xe2, 0x3f3).</item>
/// <item>B (<c>+0x3918</c> → <c>+0x391c</c>): the boss cards 0x254, 0x298, 0x2a0 ("attacks once more"), replayed by Pinochimon
/// (0xb2), Piemon (0xb5) and Apocalymon (0x11e).</item>
/// </list>
/// </summary>
public sealed class BattleCombo
{
    /// <summary>✅ <c>+0x33b8</c>: keep the next <c>0x67</c> in A.</summary>
    public bool StoreNextA { get; set; }

    /// <summary>✅ <c>+0x3918</c>: keep the next <c>0x67</c> in B.</summary>
    public bool StoreNextB { get; set; }

    /// <summary>✅ <c>+0x3e7d</c>: a <c>0x67</c> is kept (also holds the end counter).</summary>
    public bool Holding { get; set; }

    /// <summary>✅ <c>+0x3e7f</c>: the <c>0x67</c> being played is a replay (the actor keeps its gauge).</summary>
    public bool Replaying { get; set; }

    public BattleActionResultsS2CPacket? StoredA { get; private set; }
    public BattleActionResultsS2CPacket? StoredB { get; private set; }

    /// <summary>✅ Lines 337-352: with nothing kept and a buffer armed, the packet goes there and is not played.</summary>
    public bool TryKeep(BattleActionResultsS2CPacket packet)
    {
        if (Holding)
            return false;
        if (StoreNextA)
            StoredA = packet;
        else if (StoreNextB)
            StoredB = packet;
        else
            return false;
        Holding = true;
        return true;
    }

    public void ClearA() => StoredA = null;
    public void ClearB() => StoredB = null;

    public void Reset()
    {
        StoreNextA = StoreNextB = Holding = Replaying = false;
        StoredA = StoredB = null;
    }
}
