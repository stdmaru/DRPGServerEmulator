using DRPG.Client.Data;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ The per-species battle choreography: what happens on which frame of the attack (<c>0x007f55d0</c>), skill 1
/// (<c>0x007ff330</c>) and skill 2 (<c>0x0082a030</c>) animations — effects, sounds and the impact (<c>0x007f3b00</c>).
/// ❓ Only the default case of each is ported. The original switches on the species (<c>0x007e7470</c>) over ~400 KB of code
/// (≈500 attack cases, ≈470 distinct skill 1 bodies); those species use the default here until the tables are extracted.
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

    /// <summary>Runs the three choreography functions in the original order (<c>0x007f3df0</c>).</summary>
    public static void Step(BattleCombatant c, IBattleWorld world)
    {
        Attack(c);
        Skill1(c, world);
        Skill2(c);
    }

    /// <summary>✅ <c>0x007f55d0</c> default (<c>LAB_007fe328</c>): the impact on frame 7.</summary>
    private static void Attack(BattleCombatant c)
    {
        var flags = c.ChoreographyFlags;
        if (c.State != BattleCombatant.Attacking)
        {
            flags[0] = flags[1] = flags[AttackFired] = false;
            return;
        }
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
        if (c.State != BattleCombatant.Skill1)
        {
            for (int i = Skill1Effect; i <= Skill1Impact; i++)
                flags[i] = false;
            return;
        }
        int species = c.Status.SpeciesId;
        int baseSpecies = SpeciesTables.HeightSpecies(species);
        if (c.FrameOffset == 7 && !flags[Skill1Effect])
        {
            if (Skill1Flash.Contains(baseSpecies))
            {
                world.SpawnEffect(0x5b, c.WorldX, c.WorldY, c.Direction);
                world.PlaySound(0x1a);
            }
            if (species == 0xb)
            {
                world.SpawnEffect(0x61, c.WorldX, c.WorldY, c.Direction);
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
        if (c.State != BattleCombatant.Skill2)
        {
            for (int i = Skill2Impact - 3; i <= Skill2Impact; i++)
                flags[i] = false;
            return;
        }
        if (c.FrameOffset == 8 && !flags[Skill2Impact])
        {
            c.Impact(BattleEffectSprites.DamageDefault);
            flags[Skill2Impact] = true;
        }
    }
}
