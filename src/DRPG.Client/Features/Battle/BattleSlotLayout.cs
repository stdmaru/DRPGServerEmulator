using DRPG.Client.World;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>Side of a combatant on the battlefield.</summary>
public enum BattleTeamSide : byte
{
    /// <summary>Player party (bottom-right, facing NorthWest).</summary>
    Player = 1,

    /// <summary>Enemy team (top-left, facing SouthEast).</summary>
    Enemy = 2,
}

/// <summary>
/// Exact 10-slot battlefield layout from <c>CGameMgr</c> (✅ v322 <c>0x00abc1f0</c>, <c>0x00ad0160</c>, <c>0x00ad0300</c>,
/// <c>0x00afaae0</c>, <c>0x00afe310</c>). Every cell and direction matches the decompiled client 1:1.
/// </summary>
public static class BattleSlotLayout
{
    public const int MaxSlotsPerSide = 5;

    /// <summary>✅ <c>0x00afe310</c> / docs/cliente/cena-jogo.md: fixed battle camera scroll in 800×600.</summary>
    public const int CameraScrollX = 250;
    public const int CameraScrollY = 206;

    /// <summary>✅ <c>0x00abc1f0</c> (+0x26..+0x40): enemy facing direction (SouthEast = 7).</summary>
    public const Direction EnemyDirection = Direction.SouthEast;

    /// <summary>✅ <c>0x00abc1f0</c> (+0x44..+0x5e): player party facing direction (NorthWest = 3).</summary>
    public const Direction PlayerDirection = Direction.NorthWest;

    /// <summary>✅ <c>0x00ad0160</c> / <c>0x00ad0300</c>: walk-in entry offset (±4 cells on both axes).</summary>
    public const int EntryWalkOffset = 4;

    /// <summary>✅ <c>0x00afaae0</c>: player flee walk-out offset (+6, +6) and enemy flee offset (-5, -5).</summary>
    public const int PlayerFleeOffset = 6;
    public const int EnemyFleeOffset = -5;

    /// <summary>✅ <c>0x00abc1f0</c> (+0x28..+0x40): Team B (enemies) 5 slot cells.</summary>
    public static readonly Cell[] EnemySlots =
    [
        new(7, 12),     // +0x28 = 0x000c0007
        new(5, 14),     // +0x2e = 0x000e0005
        new(9, 10),     // +0x34 = 0x000a0009
        new(7, 10),     // +0x3a = 0x000a0007
        new(5, 12),     // +0x40 = 0x000c0005
    ];

    /// <summary>✅ <c>0x00abc1f0</c> (+0x46..+0x5e): Team A (player party) 5 slot cells.</summary>
    public static readonly Cell[] PlayerSlots =
    [
        new(12, 18),    // +0x46 = 0x0012000c
        new(14, 16),    // +0x4c = 0x0010000e
        new(10, 20),    // +0x52 = 0x0014000a
        new(12, 20),    // +0x58 = 0x0014000c
        new(14, 18),    // +0x5e = 0x0012000e
    ];

    public static Cell SlotCell(BattleTeamSide side, int slot)
    {
        int index = Math.Clamp(slot, 0, MaxSlotsPerSide - 1);
        return side == BattleTeamSide.Player ? PlayerSlots[index] : EnemySlots[index];
    }

    public static Direction SlotDirection(BattleTeamSide side) =>
        side == BattleTeamSide.Player ? PlayerDirection : EnemyDirection;

    /// <summary>✅ <c>0x00ad0160</c> / <c>0x00ad0300</c>: starting cell before walking into the battle slot.</summary>
    public static Cell EntryStartCell(BattleTeamSide side, int slot)
    {
        var target = SlotCell(side, slot);
        int delta = side == BattleTeamSide.Player ? EntryWalkOffset : -EntryWalkOffset;
        return new Cell(target.X + delta, target.Y + delta);
    }

    /// <summary>✅ <c>0x00afaae0</c>: off-screen destination cell when fleeing.</summary>
    public static Cell FleeTargetCell(BattleTeamSide side, Cell current)
    {
        int delta = side == BattleTeamSide.Player ? PlayerFleeOffset : EnemyFleeOffset;
        return new Cell(current.X + delta, current.Y + delta);
    }
}
