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

    /// <summary>Where and how an effect is drawn.</summary>
    public readonly record struct Placement(BattleEffectSpace Space, int OffsetX, int OffsetY, int StepsPerFrame, BattleEffectBlend Blend);

    /// <summary>
    /// The placement of an effect id: ✅ evolution <c>0x00a4a865</c> (−150, −400); level up <c>0x00a4b5bc</c> and damage
    /// <c>0x00a4f63e</c> centred (damage 1 step per frame); capture <c>0x00a4b069</c> (−100, −300), result (−125, −200);
    /// Card Slash <c>0x00a1bdaa</c> screen centre; blends from <c>0x00a47e80</c>.
    /// ❓ The other ids use the centred, 2 steps per frame, additive default until the effect manager is ported.
    /// </summary>
    public static Placement PlacementOf(int id) => id switch
    {
        Evolution => new(BattleEffectSpace.WorldOffset, -0x96, -0x190, 2, BattleEffectBlend.Additive),
        CardSlashLight => new(BattleEffectSpace.ScreenCenter, 0, 0, 2, BattleEffectBlend.Additive),
        CardSlashBlue => new(BattleEffectSpace.ScreenCenter, 0, 0, 2, BattleEffectBlend.Opaque),
        >= DamageDefault and <= 0x57 => new(BattleEffectSpace.WorldCentered, 0, 0, 1, BattleEffectBlend.Additive),
        CaptureA => new(BattleEffectSpace.WorldOffset, -0x64, -0x12c, 2, BattleEffectBlend.Opaque),
        CaptureB => new(BattleEffectSpace.WorldOffset, -0x64, -0x12c, 2, BattleEffectBlend.Additive),
        CaptureSuccess or CaptureFail => new(BattleEffectSpace.WorldOffset, -0x7d, -0xc8, 2, BattleEffectBlend.Additive),
        _ => new(BattleEffectSpace.WorldCentered, 0, 0, 2, BattleEffectBlend.Additive),
    };
}
