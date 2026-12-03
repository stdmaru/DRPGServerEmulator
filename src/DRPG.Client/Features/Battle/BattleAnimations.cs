using DRPG.Client.Data;
using DRPG.Shared.Formats.Sprite;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// The <c>.ani</c> numbers the battle logic reads (the original keeps them in the logic, not in the drawing): how many frames an
/// animation has in a direction and how many extra steps each frame stays.
/// </summary>
public interface IBattleAnimations
{
    /// <summary>✅ <c>0x00b1ecd0</c> (<c>0x0086d240</c>): frames of <paramref name="animation"/> in <paramref name="direction"/> (0 when absent).</summary>
    int FrameCount(ushort species, int animation, Direction direction);

    /// <summary>✅ <c>0x00b1ed20</c> + <c>0x00b1ed70</c>: extra steps the frame at <paramref name="offset"/> stays (the frame lasts this + 1 steps).</summary>
    int FrameDelay(ushort species, int animation, Direction direction, int offset);

    /// <summary>✅ <c>0x00a1b470</c>: frames of an effect sprite (0 when missing: the effect ends at once).</summary>
    int EffectFrameCount(string spritePath);
}

/// <summary>The digimon <c>.ani</c> files opened through <see cref="IFieldSprites.OpenDigimon"/>, cached per species.</summary>
public sealed class BattleAnimations(IFieldSprites sprites) : IBattleAnimations
{
    /// <summary>✅ <c>0x00b1ed70</c>: the sprites whose frames always last 2 extra steps, whatever the file says.</summary>
    private static readonly HashSet<int> TwoStepSprites = [0x11b, 0x11c, 0x15d, 0x343, 0x360];

    private readonly Dictionary<ushort, AniFile?> _files = [];

    public int FrameCount(ushort species, int animation, Direction direction)
        => File(species)?.Range(animation, (int)direction).Count ?? 0;

    public int FrameDelay(ushort species, int animation, Direction direction, int offset)
    {
        if (TwoStepSprites.Contains(SpeciesTables.SpriteId(species)))
            return 2;
        if (File(species) is not { } ani)
            return 0;
        int frame = ani.Range(animation, (int)direction).Start + offset;
        return frame >= 0 && frame < ani.Frames.Count ? (short)ani.Frames[frame].Unknown : 0;
    }

    public int EffectFrameCount(string spritePath)
    {
        if (!_effects.TryGetValue(spritePath, out int count))
        {
            count = sprites.OpenEffect(spritePath)?.Count ?? 0;
            _effects[spritePath] = count;
        }
        return count;
    }

    private readonly Dictionary<string, int> _effects = new(StringComparer.OrdinalIgnoreCase);

    private AniFile? File(ushort species)
    {
        if (!_files.TryGetValue(species, out var ani))
        {
            ani = sprites.OpenDigimon(species)?.Ani;
            _files[species] = ani;
        }
        return ani;
    }
}
