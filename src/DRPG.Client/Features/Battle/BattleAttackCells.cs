using DRPG.Client.World;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ Where a digimon runs to before it attacks or casts (<c>0x00859340</c> cases 6, 9 and 10). The packet handler gives the
/// base cell (the target's slot ± 1, <c>0x00af4f60</c> line 1974); the species then shifts it.
/// ❓ The per-species tables (attack <c>0x0085c186</c>, skill 1 <c>0x0085c726</c>, skill 2 <c>0x0085ccda</c>) are not ported yet:
/// every species uses the default case.
/// </summary>
public static class BattleAttackCells
{
    /// <summary>✅ <c>0x00859340</c> case 6.</summary>
    public static Cell Attack(ushort species, Direction direction, Cell actor, Cell target) => target;

    /// <summary>✅ <c>0x0085ab82</c> (skill 1: 0x34, 200, 0x291) and <c>0x0085ae20</c> (skill 2: 0xbd): the skill plays in place.</summary>
    public static bool CastsInPlace(ushort species, bool skill2) =>
        skill2 ? species == 0xbd : species is 0x34 or 200 or 0x291;

    /// <summary>✅ <c>0x00859340</c> cases 9 (from <c>0x0085ab82</c>) and 10 (from <c>0x0085ae20</c>).</summary>
    public static Cell Skill(ushort species, bool skill2, bool ranged, Direction direction, Cell actor, Cell target)
    {
        int x = target.X, y = target.Y;
        bool northWest = direction == Direction.NorthWest;
        int shift = 0;
        if (!skill2)
        {
            switch (species)
            {
                case 0xae or 0xba:
                    x += northWest ? 4 : -4;
                    y += northWest ? 4 : -4;
                    break;
                case 0x12:
                    shift = 1;
                    break;
                case 0x84 or 0x365:
                    shift = -1;
                    break;
                case 0x90 or 0x36f:
                    if (northWest)
                        y += 2;
                    break;
            }
        }

        if (ranged)
        {
            // ✅ range 2: three cells short of the target, on the actor's side (ties go back for direction 7)
            x = Away(actor.X, x, direction, shift);
            y = Away(actor.Y, y, direction, shift);
            return new Cell(x, y);
        }

        int step = 0;
        if (!skill2)
        {
            step = species switch
            {
                0x94 or 0x65 => 1,
                0x83 or 0x34c => 2,
                _ => 0,
            };
        }
        else
        {
            step = species switch
            {
                0xbb or 0xc6 or 0x161 => 4,
                0xd1 => 1,
                _ => 0,
            };
        }
        return northWest ? new Cell(x + step, y + step) : new Cell(x - step, y - step);
    }

    private static int Away(int actor, int target, Direction direction, int shift)
    {
        if (actor < target || (actor == target && direction == Direction.SouthEast))
            return target - 3 + shift;
        return target + (3 - shift);
    }
}
