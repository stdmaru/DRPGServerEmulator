using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>Battle effect ids of the effect manager (<c>0x00a1b670</c>) used by the battle code, and their sprites.</summary>
public static partial class BattleEffectSprites
{
    /// <summary>✅ <c>0x00af9e30</c>: evolution.</summary>
    public const int Evolution = 0x01;

    /// <summary>✅ <c>0x00af4f60</c> lines 397-400: Card Slash light (additive) and blue (opaque).</summary>
    public const int CardSlashLight = 0x05, CardSlashBlue = 0x06;

    /// <summary>✅ <c>0x0085d3c0</c>: level up.</summary>
    public const int LevelUp = 0x22;

    /// <summary>✅ <c>0x007f55d0</c> / <c>0x007ff330</c> / <c>0x0082a030</c> default impact: <c>effect_damage_1</c>.</summary>
    public const int DamageDefault = 0x24;

    /// <summary>✅ <c>0x00b4e550</c>: victory and defeat marks.</summary>
    public const int WinMark = 0x59, DefeatMark = 0x5a;

    /// <summary>✅ <c>0x00af4f60</c> (heal): recovery A and B.</summary>
    public const int RecoveryA = 0x77, RecoveryB = 0x78;

    /// <summary>✅ <c>0x00af9a30</c> / <c>0x00a4b1a3</c>: capture beam, ring, success and failure.</summary>
    public const int CaptureA = 0x79, CaptureB = 0x7a, CaptureSuccess = 0x7b, CaptureFail = 0x7c;

    /// <summary>The sprite of an effect id, or null when the original names it at run time (not extracted yet).</summary>
    public static string? Path(int id) => Paths.GetValueOrDefault(id);

    private static readonly Dictionary<(int, int), EffectMotion> MotionsById = Motions.ToDictionary(m => (m.Id, m.Direction));

    /// <summary>
    /// ✅ How effect <paramref name="id"/> moves and draws facing <paramref name="direction"/> (extracted, see <see cref="EffectMotion"/>);
    /// ❓ ids the extractor could not model use <see cref="EffectMotion.Default"/>.
    /// </summary>
    public static EffectMotion MotionOf(int id, Direction direction)
    {
        int dir = direction == Direction.NorthWest ? 3 : 7;
        if (MotionsById.TryGetValue((id, dir), out var motion))
            return motion;
        if (id is CardSlashBlue or CardSlashLight)
        {
            // ✅ 0x00a1bf04/0x00a9f7ec for 5 and 6: speed 1 at (400 − W/2, 300 − H/2); 6 drawn colour-key (0x00b56ff0), 5 additive
            int blend = id == CardSlashBlue ? (int)BattleEffectBlend.Opaque : (int)BattleEffectBlend.Additive;
            return EffectMotion.Default with { Id = id, Direction = dir, Speed = 1, Blend = blend, Exact = 1 };
        }
        return EffectMotion.Default with { Id = id, Direction = dir };
    }
}

/// <summary>
/// ✅ An effect's motion from <c>tools/re/extract_battle_effect_motion.py</c> (init <c>0x00a1bf04</c>, update <c>0x00a9f7ec</c>,
/// draw <c>0x00a47e80</c>): first frame <c>StartHalves·N/2 + StartK</c>, end frame <c>EndHalves·N/2 + EndK</c> (N = sprite frames);
/// speed (frame lasts speed + 1 steps; −1 = the owner's current <c>.ani</c> frame delay); screen
/// <c>x = (owner or spawn X) − camera + XHalves·W/2 + XK</c> (W/H = frame size), likewise y; blend 0 additive, 1 colour-key,
/// 2 alpha; <see cref="Exact"/> 0 when the effect also does things the model leaves out (moves, fades, holds).
/// </summary>
public readonly record struct EffectMotion(int Id, int Direction, int StartHalves, int StartK, int EndHalves, int EndK, int Speed,
    int FollowsOwner, int XHalves, int XK, int YHalves, int YK, int Blend, int Alpha, int Exact)
{
    /// <summary>❓ The record defaults of <c>0x00a1b670</c> (speed 2, whole sprite) drawn centred and additive.</summary>
    public static EffectMotion Default { get; } = new(0, 7, 0, 0, 2, 0, 2, 0, -1, 0, -1, 0, 0, 0x10, 0);
}
