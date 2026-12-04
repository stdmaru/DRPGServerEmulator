using DRPG.Client.Ui;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Data;

/// <summary>
/// ✅ The aura of a tamer on the field: the raw item id of tail slot 0 (<c>tamer+0x36ac</c>, byte 4724 of <c>S2C 0x02</c>).
/// <c>0x00b5af10</c> queues it after the partner and before the tamer through <c>0x00abade0</c>, which picks the queue type
/// (8..0x19) by the id; <c>0x00a0d340</c> draws <c>Effect\effect_aura_N.spr</c> (loaded by <c>0x00a159a0</c>, type − 8 → aura_1..13,
/// then aura_21..25) additively (mode 5, alpha 16) at the entity point − (160, 165), the frame the tamer's step in its animation
/// (<c>+0x182</c>, <see cref="World.FieldAnimator.Offset"/>) modulo the sprite's frame count. Any other id draws nothing.
/// </summary>
public sealed class TamerAura
{
    /// <summary>✅ <c>0x00a10900</c> / <c>0x00a10929</c>: the sprite's corner from the entity point.</summary>
    public const int OffsetX = 0xa0, OffsetY = 0xa5;

    /// <summary>✅ <c>push 0x10</c> before mode 5 in <c>0x00a10920</c>; the additive mode does not use it.</summary>
    public const int Alpha = 0x10;

    /// <summary>✅ <c>0x00a0cd80</c> sorts by its y: the entity's y − 165, the plain y for type 9 (still before the tamer, queued after it).</summary>
    public static int SortY(int item, int y) => Type(item) == 9 ? y : y - OffsetY;

    /// <summary>✅ <c>0x00abade0</c>: the queue type of an aura id, 0 for an id that is not one.</summary>
    public static int Type(int item) => item switch
    {
        0x193 or 0x210 => 8,
        0x194 or 0x20f => 9,
        0x195 or >= 0x211 and <= 0x217 => 10,
        0x26ac => 0xd,
        0x22b => 0xe,
        0x239 => 0xf,
        0x26ad => 0x10,
        0x26ae => 0x11,
        0x26af => 0x12,
        0x242 => 0x13,
        0x26b0 => 0x14,
        0x23aa or 0x5cc7 => 0x15,
        0x23a1 => 0x16,
        0x239a or 0x26ba or 0x23ab or 0x2ce => 0x17,
        0x2393 or 0x238f or 0x2394 => 0x18,
        0x238d or 0x238e => 0x19,
        _ => 0,
    };

    /// <summary>✅ <c>0x00a159a0</c>: the sprite of a queue type (aura_4 and aura_5 are loaded but no id reaches them).</summary>
    public static string? SpritePath(int item)
    {
        int type = Type(item);
        if (type == 0)
            return null;
        int index = type - 8;
        return $"Effect\\effect_aura_{(index < 13 ? index + 1 : index + 8)}.spr";
    }

    private readonly IReadOnlyList<ITexture> _frames;

    private TamerAura(int item, IReadOnlyList<ITexture> frames)
    {
        Item = item;
        _frames = frames;
    }

    public int Item { get; }

    /// <summary>The aura of <paramref name="item"/>, or null when the id is no aura or its sprite has no frames (nothing drawn, as with no surface).</summary>
    public static TamerAura? Open(int item, Func<string, IReadOnlyList<ITexture>?> open) =>
        SpritePath(item) is { } path && open(path) is { Count: > 0 } frames ? new TamerAura(item, frames) : null;

    /// <summary>✅ <c>0x00a10940..0x00a1094b</c>: the frame <c>(short)step % count</c> at the entity point (<paramref name="x"/>, <paramref name="y"/>) − (160, 165).</summary>
    public void Draw(IRenderer renderer, int x, int y, int step, SpriteOptions options)
    {
        int frame = (short)step % _frames.Count;
        if (frame < 0)
            return;
        TamerEffects.Blend(renderer, _frames[frame], x - OffsetX, y - OffsetY, TamerEffects.AdditiveMode, Alpha, options);
    }
}
