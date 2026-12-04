using DRPG.Client.World;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ Where a digimon runs to before it attacks or casts (<c>0x00859340</c> cases 6, 9 and 10). The packet handler gives the
/// base cell (the target's slot ± 1, <c>0x00af4f60</c> line 1974); the species then shifts it.
/// The per-species tables are extracted from the binary: attack by <c>tools/re/extract_battle_attack_cells.py</c>, skills by
/// <c>tools/re/extract_battle_skill_cells.py</c> (which runs each case of <c>0x0085c584</c> / <c>0x0085cb24</c> for directions 3 and 7).
/// </summary>
public static partial class BattleAttackCells
{
    /// <summary>One case of the attack table: the shift when facing NW (3) and otherwise.</summary>
    private readonly record struct AttackCase(int Dx3, int Dy3, int DxElse, int DyElse, AttackCaseRule Rule = AttackCaseRule.Shift);

    private enum AttackCaseRule : byte
    {
        /// <summary>Facing 3 adds (Dx3, Dy3), any other direction (DxElse, DyElse).</summary>
        Shift,

        /// <summary>Only facing 7 moves, by (DxElse, DyElse) (cases 0x14).</summary>
        ShiftWhenSouthEast,

        /// <summary>Three cells on each axis towards the actor's side (cases 8 and 0x0b).</summary>
        TowardsActor,

        /// <summary>Case 4: <see cref="TowardsActor"/> twice.</summary>
        TowardsActorTwice,

        /// <summary>Case 0x3e: facing 7 the cell is (7, 12).</summary>
        FixedWhenSouthEast,
    }

    /// <summary>✅ <c>0x00859340</c> case 6, cases 0..0x48 (jump table <c>0x0085c0a4</c>; 1 and 0x49 are the default: no shift).</summary>
    private static readonly AttackCase[] AttackCases =
    [
        new(1, 1, -1, -2), new(0, 0, 0, 0), new(3, 3, -3, -3), new(2, 2, -2, -2),
        new(0, 0, 0, 0, AttackCaseRule.TowardsActorTwice), new(0, 2, 0, 0), new(1, 1, -1, -1), new(1, 1, -1, -1),
        new(0, 0, 0, 0, AttackCaseRule.TowardsActor), new(1, 2, -1, 1), new(1, 1, -2, -2), new(0, 0, 0, 0, AttackCaseRule.TowardsActor),
        new(2, 2, -3, -3), new(4, 4, -4, -4), new(1, 1, 0, 0), new(1, 2, -1, 0),
        new(4, 5, -4, -5), new(1, 1, -1, 2), new(0, 1, -1, 0), new(2, 2, -2, -2),
        new(0, 0, -1, -1, AttackCaseRule.ShiftWhenSouthEast), new(1, 1, -1, 0), new(0, 1, -1, -1), new(0, 2, -1, 0),
        new(2, 2, -1, -1), new(1, 3, -1, 1), new(3, 5, -3, -3), new(0, 1, 0, -1),
        new(0, 0, 0, -1), new(0, 1, 0, 0), new(2, 3, -3, -1), new(3, 4, -2, -1),
        new(2, 2, -2, -1), new(2, 2, -3, -1), new(2, 3, -1, -1), new(2, 4, -3, -1),
        new(1, 3, -2, 0), new(1, 3, -1, 0), new(3, 4, -4, -2), new(2, 3, -2, -1),
        new(2, 4, -3, 1), new(1, 2, -1, -1), new(2, 4, -2, 0), new(2, 5, -2, 1),
        new(1, 2, -2, 0), new(3, 4, -3, -1), new(1, 3, -1, -1), new(0, 2, 0, 1),
        new(0, 1, 0, 1), new(2, 0, -2, -2), new(2, 3, -2, 0), new(2, 1, -1, -2),
        new(3, 5, -3, -2), new(1, 2, -1, -2), new(3, 3, -3, -2), new(1, 0, -1, -1),
        new(5, 4, -4, -4), new(0, 0, -1, 1), new(1, 1, -1, 1), new(1, 2, -2, -1),
        new(2, 1, -2, -2), new(3, 3, -2, -2), new(0, 0, 0, 0, AttackCaseRule.FixedWhenSouthEast), new(1, 1, -2, -1),
        new(1, 2, 0, 1), new(2, 3, -2, -2), new(1, 0, -1, 0), new(3, 3, -2, -3),
        new(3, 2, -3, -3), new(0, 0, -1, -1), new(1, 2, -2, -2), new(3, 2, -3, -2),
        new(3, 4, -3, -2),
    ];

    /// <summary>✅ <c>0x00859340</c> case 6: the species' case shifts the base cell (direction = <c>+0x164</c>, actor = <c>+0x178</c>).</summary>
    public static Cell Attack(ushort species, Direction direction, Cell actor, Cell target)
    {
        int index = species - FirstAttackSpecies;
        if (index < 0 || index >= AttackCaseBySpecies.Length || AttackCaseBySpecies[index] >= AttackCases.Length)
            return target;
        var rule = AttackCases[AttackCaseBySpecies[index]];
        int x = target.X, y = target.Y;
        switch (rule.Rule)
        {
            case AttackCaseRule.Shift when direction == Direction.NorthWest:
                return new Cell(x + rule.Dx3, y + rule.Dy3);
            case AttackCaseRule.Shift:
                return new Cell(x + rule.DxElse, y + rule.DyElse);
            case AttackCaseRule.ShiftWhenSouthEast:
                return direction == Direction.SouthEast ? new Cell(x + rule.DxElse, y + rule.DyElse) : target;
            case AttackCaseRule.TowardsActor:
                return TowardsActor(actor, target);
            case AttackCaseRule.TowardsActorTwice:
                return TowardsActor(actor, TowardsActor(actor, target));
            default:
                return direction == Direction.SouthEast ? new Cell(7, 12) : target;
        }
    }

    /// <summary>✅ <c>0x00859e11</c>: three cells towards the actor on each axis (actor before the cell → −3, else +3).</summary>
    private static Cell TowardsActor(Cell actor, Cell target) => new(
        actor.X - target.X < 0 ? target.X - 3 : target.X + 3,
        actor.Y - target.Y < 0 ? target.Y - 3 : target.Y + 3);

    /// <summary>✅ <c>0x0085ab82</c> (skill 1: 0x34, 200, 0x291) and <c>0x0085ae20</c> (skill 2: 0xbd): the skill plays in place.</summary>
    public static bool CastsInPlace(ushort species, bool skill2) =>
        skill2 ? species == 0xbd : species is 0x34 or 200 or 0x291;

    /// <summary>One case of a skill table: for facing 3 and facing 7, each axis is the base plus a shift or a fixed cell.</summary>
    private readonly record struct SkillCase(bool FixedX3, int X3, bool FixedY3, int Y3, bool FixedX7, int X7, bool FixedY7, int Y7)
    {
        public Cell Apply(Direction direction, Cell target) => direction == Direction.NorthWest
            ? new Cell(FixedX3 ? X3 : target.X + X3, FixedY3 ? Y3 : target.Y + Y3)
            : new Cell(FixedX7 ? X7 : target.X + X7, FixedY7 ? Y7 : target.Y + Y7);
    }

    /// <summary>✅ <c>0x00859e74</c> / <c>0x0085ad3a</c>: the species' skill case (species outside 0x3a..0x3fb: none).</summary>
    private static Cell SkillTable(ushort species, bool skill2, Direction direction, Cell target)
    {
        var table = skill2 ? Skill2CaseBySpecies : Skill1CaseBySpecies;
        var cases = skill2 ? Skill2Cases : Skill1Cases;
        int index = species - (skill2 ? FirstSkill2Species : FirstSkill1Species);
        if (index < 0 || index >= table.Length)
            return target;
        return cases[table[index]].Apply(direction, target);
    }

    /// <summary>✅ <c>0x00859340</c> cases 9 (table, then <c>0x0085ab82</c>) and 10 (table, then <c>0x0085ae20</c>).</summary>
    public static Cell Skill(ushort species, bool skill2, bool ranged, Direction direction, Cell actor, Cell target)
    {
        var shifted = SkillTable(species, skill2, direction, target);
        int x = shifted.X, y = shifted.Y;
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
