using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>Battle effect ids of the effect manager (<c>0x00a1b670</c>) used by the battle code, and their sprites.</summary>
public static partial class BattleEffectSprites
{
    /// <summary>✅ <c>0x00af9e30</c>: evolution.</summary>
    public const int Evolution = 0x01;

    /// <summary>✅ <c>0x00af4f60</c> lines 397-400: Card Slash light (additive) and blue (opaque).</summary>
    public const int CardSlashLight = 0x05, CardSlashBlue = 0x06;

    /// <summary>✅ <c>0x00af4f60</c> cases 0x0b..0x14: the Card Slash skins, pairs from 0x0e to 0x21 (RK1..RK6, MK, US, UF, Emotional Runaway).</summary>
    public const int CardSlashSkinFirst = 0x0e, CardSlashLast = 0x21;

    /// <summary>✅ Init <c>0x00a1bdaa</c> (ids 6..0x21) and <c>0x00a1be09</c> (5): centred in 800×600 and <c>+0x2cfd</c> on.</summary>
    public static bool IsCardSlash(int id) => id is >= CardSlashLight and <= CardSlashLast;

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

    /// <summary>
    /// ✅ <c>0x00ad05b0</c>: the effect of each characteristic (<c>attribute_us</c>) when it fires; 0 = none. Attack ones
    /// (1..4, 9..0x0c, 0x11..0x14, 0x1b..0x1f, 0x21, 0x23..0x25, 0x28) and defense ones (5..8, 0x0d..0x10, 0x15..0x1a, 0x20).
    /// </summary>
    public static int CharacteristicEffect(uint characteristic) => characteristic switch
    {
        >= 1 and <= 4 => (int)(0x174 + characteristic - 1),
        >= 5 and <= 8 => (int)(0x178 + characteristic - 5),
        >= 9 and <= 0x0c => (int)(0x17c + characteristic - 9),
        >= 0x0d and <= 0x10 => (int)(0x180 + characteristic - 0x0d),
        >= 0x11 and <= 0x14 => (int)(0x184 + characteristic - 0x11),
        >= 0x15 and <= 0x1a => (int)(0x188 + characteristic - 0x15),
        >= 0x1b and <= 0x1e => (int)(0x18e + characteristic - 0x1b),
        0x1f => 0x1b8,
        0x20 => 0x1e4,
        0x21 => 0x1e5,
        >= 0x23 and <= 0x25 => (int)(0x192 + characteristic - 0x23),
        0x28 => 0x195,
        _ => 0,
    };

    /// <summary>
    /// ✅ Update <c>0x00a4f74a</c>/<c>0x00a4fb97</c>/<c>0x00a4f8b8</c>/<c>0x00a4fa26</c>: these characteristic effects hold the
    /// digimons (<c>+0x2cff</c>, cleared on their last frame); the defense ones (<c>0x00a4fd0b</c>) do not.
    /// </summary>
    public static bool HoldsDigimons(int id) => IsCharacteristicEffect(id) && !IsDefenseCharacteristicEffect(id);

    private static bool IsCharacteristicEffect(int id) => id is >= 0x174 and <= 0x195 or 0x1b8 or 0x1e4 or 0x1e5;

    private static bool IsDefenseCharacteristicEffect(int id) => id is >= 0x178 and <= 0x17b or >= 0x180 and <= 0x183 or >= 0x188 and <= 0x18d;

    /// <summary>
    /// ✅ Characteristic effects (init <c>0x00a1bb1d</c>: record defaults, speed 2, every frame; draw <c>0x00a46e0a</c>, additive):
    /// <c>x = X − W/2 + dx</c>, <c>y = Y − H/2 + dy</c> by the digimon's side — facing 7: (−5, −0x32), facing 3: (+5, −0x2d);
    /// 0x195 (+0x64, −0x96); 0x1e4 (−5, −0x50) / (+5, −0x4b); 0x1e5 (−5, −0x96) / (0, −0x96).
    /// </summary>
    private static EffectMotion CharacteristicMotion(int id, int dir)
    {
        bool seven = dir == 7;
        (int dx, int dy) = id switch
        {
            0x195 => (0x64, -0x96),
            0x1e4 => seven ? (-5, -0x50) : (5, -0x4b),
            0x1e5 => seven ? (-5, -0x96) : (0, -0x96),
            _ => seven ? (-5, -0x32) : (5, -0x2d),
        };
        return EffectMotion.Default with { Id = id, Direction = dir, XK = dx, YK = dy, Exact = 1 };
    }

    /// <summary>✅ <c>0x00a24680</c>: the exclusive characteristic banners drawn at the top of the screen (y 0) instead of y 0x96.</summary>
    public static bool BannerAtTop(int id) => id is 0x16 or 0x28 or 0x5a or 0x75 or 0x85 or >= 0xb2 and <= 0xb5 or 0xb9 or 0xbe or 0xd8
        or 0xda or 0xf0 or 0xf1 or >= 0xf5 and <= 0xf8 or 0x113 or 0x114 or 0x116 or 0x118 or >= 0x11b and <= 0x11e or 0x121 or 0x125
        or 0x126 or 0x12d;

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
        if (IsCharacteristicEffect(id))
            return CharacteristicMotion(id, dir);
        if (IsCardSlash(id))
        {
            // ✅ 0x00a1bf04/0x00a9f7ec for 5..0x21: speed 1 at (400 − W/2, 300 − H/2); draw 0x00a452b6 colour-key (6, 7 and the
            //    even skin ids) or 0x00a46e0a additive (5 and the odd skin ids)
            bool opaque = id is CardSlashBlue or 7 || (id >= CardSlashSkinFirst && id % 2 == 0);
            int blend = opaque ? (int)BattleEffectBlend.Opaque : (int)BattleEffectBlend.Additive;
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
