using DRPG.Client.Data;
using DRPG.Client.World;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ The per-species battle choreography: what happens on which frame of the attack (<c>0x007f55d0</c>), skill 1
/// (<c>0x007ff330</c>) and skill 2 (<c>0x0082a030</c>) — effects, sounds, the impact (<c>0x007f3b00</c>), moves, jumps and the
/// screen darkening. The steps come from <see cref="BattleChoreographyTable"/> (extracted from the binary); when a species has
/// no entry the default case of each function runs (hand-ported below).
/// </summary>
public static class BattleChoreography
{
    private const int AttackFired = 0x1a8 - 0x1a6;
    private const int Skill1Effect = 0x1a9 - 0x1a6, Skill1Impact = 0x1ac - 0x1a6;
    private const int Skill2Impact = 0x1b0 - 0x1a6;

    /// <summary>✅ <c>0x007ff330</c> default: base species that show <c>effect_attack_bb</c> (0x5b) and sound 0x1a on frame 7.</summary>
    private static readonly HashSet<int> Skill1Flash = [0xc, 0xd, 0xe, 0xf, 0x11, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x1c, 0x1d, 0x1e, 0x29, 0x2a, 0x2b, 0x2c];

    /// <summary>✅ <c>0x007ff330</c> default: base species whose skill 1 impact is <c>effect_damage_5</c> (0x28).</summary>
    private static readonly HashSet<int> Skill1HeavyImpact = [0xb, 0xc, 0xd, 0xe, 0xf, 0x11, 0x16, 0x17, 0x18, 0x1e, 0x29, 0x2b, 0x2c];

    /// <summary>Runs the step of the animation the digimon plays (state 6, 9 or 10), after the state machine (<c>0x007f3df0</c>).</summary>
    public static void Step(BattleCombatant c, IBattleWorld world)
    {
        int function = c.State switch
        {
            BattleCombatant.Attacking => 0,
            BattleCombatant.Skill1 => 1,
            BattleCombatant.Skill2 => 2,
            _ => -1,
        };
        if (function < 0)
        {
            Array.Clear(c.ChoreographyFlags);
            return;
        }
        var timeline = BattleChoreographyTable.Instance.Find(function, c.Status.SpeciesId, c.Direction, c.ChoreographyRoll);
        if (timeline is null)
        {
            Default(function, c, world);
            return;
        }
        int mask = c.FrameTick == 0 ? 1 : 2;
        for (int i = 0; i < timeline.Count; i++)
        {
            var e = timeline[i];
            if (e.Frame == c.FrameOffset && (e.Steps & mask) != 0)
                Run(e, c, world);
        }
    }

    private static void Run(ChoreographyEvent e, BattleCombatant c, IBattleWorld world)
    {
        switch (e.Action)
        {
            case ChoreographyAction.Effect:
                world.SpawnEffect(e.A, PixelX(e.Anchors >> 3, e.C, c), PixelY(e.Anchors & 7, e.D, c), (Shared.Protocol.Direction)e.E, c);
                break;
            case ChoreographyAction.Sound:
                world.PlaySound(e.A);
                break;
            case ChoreographyAction.Impact:
                c.Impact(e.A);
                break;
            case ChoreographyAction.MoveX:
                c.MoveTo(c.OriginX + e.A, c.WorldY);
                break;
            case ChoreographyAction.MoveY:
                c.MoveTo(c.WorldX, c.OriginY + e.A);
                break;
            case ChoreographyAction.DimOn:
                world.SetScreenDim(on: e.A != 0, level: null);
                break;
            case ChoreographyAction.DimLevel:
                world.SetScreenDim(on: null, level: e.A);
                break;
            case ChoreographyAction.Teleport:
                c.JumpTo(new Cell(AnchorCell(e.Anchors >> 3, c, x: true) + e.C, AnchorCell(e.Anchors & 7, c, x: false) + e.D));
                break;
        }
    }

    /// <summary>The cell of a cell anchor: 1..5 the attack cell of the action (<c>+0x212</c>/<c>+0x21c</c>), 7 the home slot, 6 none.</summary>
    private static int AnchorCell(int anchor, BattleCombatant c, bool x) => anchor switch
    {
        >= 1 and <= 5 => x ? c.AttackCell.X : c.AttackCell.Y,
        7 => x ? c.HomeCell.X : c.HomeCell.Y,
        _ => 0,
    };

    /// <summary>A pixel anchor: 0 the position at the start of the animation, 6 fixed, other anchors the centre of their cell (❓).</summary>
    private static int PixelX(int anchor, int k, BattleCombatant c) => anchor switch
    {
        0 => c.OriginX + k,
        6 => k,
        _ => new Cell(AnchorCell(anchor, c, x: true), 0).CenterX + k,
    };

    private static int PixelY(int anchor, int k, BattleCombatant c) => anchor switch
    {
        0 => c.OriginY + k,
        6 => k,
        _ => new Cell(0, AnchorCell(anchor, c, x: false)).CenterY + k,
    };

    private static void Default(int function, BattleCombatant c, IBattleWorld world)
    {
        switch (function)
        {
            case 0:
                Attack(c);
                break;
            case 1:
                Skill1(c, world);
                break;
            default:
                Skill2(c);
                break;
        }
    }

    /// <summary>✅ <c>0x007f55d0</c> default (<c>LAB_007fe328</c>): the impact on frame 7.</summary>
    private static void Attack(BattleCombatant c)
    {
        var flags = c.ChoreographyFlags;
        if (c.FrameOffset != 7)
        {
            flags[AttackFired] = false;
            return;
        }
        if (!flags[AttackFired])
        {
            c.Impact(BattleEffectSprites.DamageDefault);
            flags[AttackFired] = true;
        }
    }

    /// <summary>✅ <c>0x007ff330</c> default (<c>0x00828e60</c>).</summary>
    private static void Skill1(BattleCombatant c, IBattleWorld world)
    {
        var flags = c.ChoreographyFlags;
        int species = c.Status.SpeciesId;
        int baseSpecies = SpeciesTables.HeightSpecies(species);
        if (c.FrameOffset == 7 && !flags[Skill1Effect])
        {
            if (Skill1Flash.Contains(baseSpecies))
            {
                world.SpawnEffect(0x5b, c.WorldX, c.WorldY, c.Direction, c);
                world.PlaySound(0x1a);
            }
            if (species == 0xb)
            {
                world.SpawnEffect(0x61, c.WorldX, c.WorldY, c.Direction, c);
                world.PlaySound(0x1a);
            }
            flags[Skill1Effect] = true;
        }
        if (c.FrameOffset == 7 && !flags[Skill1Impact])
        {
            c.Impact(Skill1HeavyImpact.Contains(baseSpecies) ? 0x28 : BattleEffectSprites.DamageDefault);
            flags[Skill1Impact] = true;
        }
    }

    /// <summary>✅ <c>0x0082a030</c> default (<c>0x00857e12</c>): the impact on frame 8.</summary>
    private static void Skill2(BattleCombatant c)
    {
        var flags = c.ChoreographyFlags;
        if (c.FrameOffset == 8 && !flags[Skill2Impact])
        {
            c.Impact(BattleEffectSprites.DamageDefault);
            flags[Skill2Impact] = true;
        }
    }
}
