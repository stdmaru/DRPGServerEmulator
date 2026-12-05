using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Engine.Assets;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Data;

/// <summary>
/// ✅ The wings, floating effect, emblem and glove effects of a tamer on the field (<c>0x0099fb90</c>; none in the character selection,
/// <c>0x00b50370</c> scene 4). Positions are from the entity point (the body's corner + (120, 162)). The three counters advance once per
/// logic step, as <c>0x00864810</c> does before each draw, and go back to 0 at the frame count of their item's wrap sprites.
/// </summary>
public sealed class TamerEffects
{
    /// <summary>✅ <c>0x009a1ff0</c>: the cycle costumes (raw <c>+0x1c</c> 7601, 7604, 7607) hide the old wings.</summary>
    private static readonly int[] CycleCostumes = [0x1db1, 0x1db4, 0x1db7];

    /// <summary>✅ <c>0x009a6b00</c> / <c>0x00b1dce0</c>: these gloves draw blended and 120 px up and to the left.</summary>
    private static bool IsLargeGlove(int item) => item is 0x1393 or 0x1394 or 0x1395;

    /// <summary>✅ <c>0x00b569f0</c> on the 565 surface: the modes the effects use.</summary>
    public const int AlphaMode = -1, InverseMultiplyMode = 2, AdditiveMode = 5, HalfAdditiveMode = 14, SoftAdditiveMode = 15;

    /// <summary>✅ Mode 15 (<c>0x00876a30</c> case 0xf): <c>dst + src · (1 − 0.3 · dst)</c>, the 0.3 of <c>DAT_01009c74</c> = 0.7.</summary>
    public const byte SoftAdditiveDarken = 77;

    /// <summary>✅ <c>0x00864810</c>: the emblem counter steps every logic step for these, every second one otherwise.</summary>
    private static bool EmblemEveryStep(int item) =>
        item is >= 0x254f and <= 0x2551 or >= 0x255b and <= 0x255d or >= 0x257b and <= 0x257d or >= 0x257f and <= 0x2581;

    private readonly OutfitEffectTable _table;
    private readonly Func<string, IReadOnlyList<ITexture>?> _open;
    private readonly Dictionary<int, IReadOnlyList<ITexture>?> _sprites = [];
    private readonly AvatarRow? _gloves;
    private readonly IReadOnlyList<ITexture>?[] _gloveSprites = new IReadOnlyList<ITexture>?[3];
    private readonly SpriteAnimator? _gloveAnimation;
    private int _emblemDelay = -1, _wingsDelay = -1, _floatingToggle;

    public TamerEffects(OutfitEffectTable table, int emblem, int floating, int wings, int rawCostume, AvatarRow? gloves,
        Func<string, IReadOnlyList<ITexture>?> open, Func<string, SpriteAnimator?> openAnimation)
    {
        _table = table;
        _open = open;
        Emblem = emblem;
        Floating = floating;
        Wings = wings;
        RawCostume = rawCostume;
        _gloves = gloves;
        if (gloves is null)
            return;
        if (gloves.Mode == 7)
            _gloveAnimation = openAnimation($"Sprite\\{gloves.Sprite}.ani");        // ✅ 0x00b23350
        else if (gloves.Mode != 4 && OpenNamed(gloves.AltSprite) is { } hand)       // ✅ 0x00b22e90: the hand, then its two glows
        {
            _gloveSprites[0] = hand;
            _gloveSprites[1] = OpenNamed(gloves.Effect1);
            _gloveSprites[2] = OpenNamed(gloves.Effect2);
        }

        // "0" is the table's empty column: Sprite "0.spr" does not exist, so the original loads nothing either
        IReadOnlyList<ITexture>? OpenNamed(string name) => name is "" or "0" ? null : open($"{name}.spr");
    }

    public int Emblem { get; }
    public int Floating { get; }
    public int Wings { get; }
    public int RawCostume { get; }

    public int EmblemFrame { get; private set; }
    public int FloatingFrame { get; private set; }
    public int WingsFrame { get; private set; }

    /// <summary>Nothing to draw: no item of the three slots and no glove with an effect.</summary>
    public bool IsEmpty => Emblem == 0 && Floating == 0 && Wings == 0 && _gloves is null;

    /// <summary>✅ <c>0x00864810</c>: one step of the three counters, each then wrapped (<c>0x009a77c0</c>, <c>0x009a8510</c>, <c>0x009a7fe0</c>).</summary>
    public void Step()
    {
        if (Floating != 0)
        {
            if (_floatingToggle != 0)
                FloatingFrame++;
            _floatingToggle = _floatingToggle == 0 ? 1 : 0;
            FloatingFrame = Wrap(EffectFrame.Floating, Floating, FloatingFrame);
        }
        if (Emblem != 0)
        {
            int delay = EmblemEveryStep(Emblem) ? 0 : 1;
            EmblemFrame += Advance(ref _emblemDelay, delay, 1);
            EmblemFrame = Wrap(EffectFrame.Emblem, Emblem, EmblemFrame);
        }
        if (Wings != 0)
        {
            int step = Wings is >= 0x2463 and <= 0x2466 ? 2 : 1;
            int delay = Wings is >= 0x248b and <= 0x248e ? 1 : 0;
            WingsFrame += Advance(ref _wingsDelay, delay, step);
            WingsFrame = Wrap(EffectFrame.Wings, Wings, WingsFrame);
        }
    }

    /// <summary>✅ <c>0x00864810</c>: the counter moves by <paramref name="step"/> when the sub-counter has waited <paramref name="delay"/> steps.</summary>
    private static int Advance(ref int wait, int delay, int step)
    {
        if (wait < 0 || delay <= wait)
        {
            wait = 0;
            return step;
        }
        wait++;
        return 0;
    }

    /// <summary>✅ A counter below 0 or at the frame count of a wrap sprite goes back to 0 (a sprite the pack lacks has no frames).</summary>
    private int Wrap(EffectFrame counter, int item, int value)
    {
        foreach (int sprite in _table.Wraps(counter, item))
        {
            if (value < 0 || value >= (Sprite(sprite)?.Count ?? 0))
                value = 0;
        }
        return value;
    }

    /// <summary>
    /// ✅ <c>0x0099fb90</c> before the body: the floating effect behind the emblem, the emblem, the floating effect behind the wings and
    /// the old wings' back pass, the floating effect, the wings.
    /// </summary>
    public void DrawBack(IRenderer renderer, int x, int y, int bodyFrame, int direction, SpriteOptions options)
    {
        if (Emblem != 0)
        {
            DrawLayer(renderer, OutfitLayer.FloatBehindEmblem, Floating, x, y, bodyFrame, options);
            DrawLayer(renderer, OutfitLayer.EmblemBack, Emblem, x, y, bodyFrame, options);
        }
        if (Wings != 0)
        {
            if (Emblem == 0)
                DrawLayer(renderer, OutfitLayer.FloatBehindWings, Floating, x, y, bodyFrame, options);
            DrawOldWings(renderer, 0, x, y, bodyFrame, direction, options);
        }
        if (Floating != 0)
            DrawLayer(renderer, OutfitLayer.FloatBack, Floating, x, y, bodyFrame, options);
        if (Wings != 0)
            DrawLayer(renderer, OutfitLayer.WingsBack, Wings, x, y, bodyFrame, options);
    }

    /// <summary>✅ <c>0x0099fb90</c> after the body and the clothes: the emblem, the old wings' front pass, the floating effect, the wings.</summary>
    public void DrawFront(IRenderer renderer, int x, int y, int bodyFrame, int direction, SpriteOptions options)
    {
        if (Emblem != 0)
            DrawLayer(renderer, OutfitLayer.EmblemFront, Emblem, x, y, bodyFrame, options);
        if (Wings != 0)
            DrawOldWings(renderer, 1, x, y, bodyFrame, direction, options);
        if (Floating != 0)
            DrawLayer(renderer, OutfitLayer.FloatFront, Floating, x, y, bodyFrame, options);
        if (Wings != 0)
            DrawLayer(renderer, OutfitLayer.WingsFront, Wings, x, y, bodyFrame, options);
    }

    private void DrawOldWings(IRenderer renderer, int pass, int x, int y, int bodyFrame, int direction, SpriteOptions options)
    {
        if (Array.IndexOf(CycleCostumes, RawCostume) >= 0)
            return;
        // ✅ by the body's .ani anchor, (120, 162) for every tamer frame: the body's corner
        foreach (var draw in _table.OldWings(Wings, pass, direction))
            Draw(renderer, draw, x - TamerDresser.AnchorX, y - TamerDresser.AnchorY, bodyFrame, options);
    }

    private void DrawLayer(IRenderer renderer, OutfitLayer layer, int item, int x, int y, int bodyFrame, SpriteOptions options)
    {
        if (item == 0)
            return;
        bool alone = Emblem == 0 && Wings == 0;
        foreach (var draw in _table.Draws(layer, item))
        {
            if (!draw.Alone || alone)
                Draw(renderer, draw, x + draw.Dx, y + draw.Dy, bodyFrame, options);
        }
    }

    private void Draw(IRenderer renderer, EffectDraw draw, int x, int y, int bodyFrame, SpriteOptions options)
    {
        int frame = draw.Frame switch
        {
            EffectFrame.Emblem => EmblemFrame,
            EffectFrame.Floating => FloatingFrame,
            EffectFrame.Wings => WingsFrame,
            EffectFrame.Body => bodyFrame,
            _ => draw.FixedFrame,
        };
        if (Sprite(draw.Sprite) is not { } frames || frame < 0 || frame >= frames.Count)
            return;
        Blend(renderer, frames[frame], x, y, draw.Mode, draw.Alpha, options);
    }

    /// <summary>
    /// ✅ <c>0x00b569f0</c> → <c>0x00876a30</c> (565): −1 the alpha mix of the <c>alpha</c> option, 2 <c>dst · (1 − src)</c>, 5 additive,
    /// 14 additive mixed at alpha/32 (32 in every v322 effect), 15 the soft add; 1, 3 and 4 fall to the switch's default and draw nothing.
    /// ❓ The 2's table writes 1 where it gives 0, invisible here.
    /// </summary>
    public static void Blend(IRenderer renderer, ITexture texture, int x, int y, int mode, int alpha, SpriteOptions options)
    {
        switch (mode)
        {
            case EffectDraw.PlainMode:
                renderer.Draw(texture, x, y);
                break;
            case AlphaMode:
                options.DrawBlended(renderer, texture, x, y, alpha);
                break;
            case InverseMultiplyMode:
                renderer.DrawInverseMultiply(texture, x, y);
                break;
            case AdditiveMode:
            case HalfAdditiveMode:
                renderer.DrawAdditive(texture, x, y);
                break;
            case SoftAdditiveMode:
                renderer.DrawInverseMultiply(texture, x, y, SoftAdditiveDarken);
                renderer.DrawAdditive(texture, x, y);
                break;
        }
    }

    /// <summary>
    /// ✅ <c>0x009a6b00</c> (<paramref name="front"/> false, before the clothes) and <c>0x009a6d00</c> (after them): a glove with an effect
    /// is drawn behind or in front of the body by the direction and, while walking (<paramref name="animation"/> ≥ 5), by the frame's
    /// distance from the start of animation 4 in that direction. ❓ The original reads the animation of the local player for every tamer.
    /// </summary>
    public void DrawGloves(IRenderer renderer, bool front, int x, int y, int bodyFrame, int direction, int animation, int walkStart, SpriteOptions options)
    {
        if (_gloves is not { } row)
            return;
        if (row.Mode == 7)
        {
            bool behind = direction is >= 3 and <= 5;
            if (behind != front)
                DrawGloveAnimation(renderer, x, y, bodyFrame, options);
            return;
        }
        if (!GloveShows(front, row.ItemId, bodyFrame - walkStart, direction, animation))
            return;
        if (_gloveSprites[0] is null)
            return;
        bool large = IsLargeGlove(row.ItemId);
        int left = x - TamerDresser.AnchorX - (large ? 0x78 : 0), top = y - TamerDresser.AnchorY - (large ? 0x78 : 0);
        DrawFrame(renderer, _gloveSprites[0]!, bodyFrame, left, top, large ? AlphaMode : EffectDraw.PlainMode, 0x10, options);
        if (_gloveSprites[1] is { } first)
            DrawFrame(renderer, first, bodyFrame, left, top, large ? AlphaMode : AdditiveMode, 0x10, options);
        if (_gloveSprites[2] is { } second)
            DrawFrame(renderer, second, bodyFrame, left, top, AdditiveMode, 0x10, options);
    }

    private static void DrawFrame(IRenderer renderer, IReadOnlyList<ITexture> frames, int frame, int x, int y, int mode, int alpha, SpriteOptions options)
    {
        if (frame >= 0 && frame < frames.Count)
            Blend(renderer, frames[frame], x, y, mode, alpha, options);
    }

    /// <summary>✅ <c>0x00b1e7c0</c> (mode 7): the glove's own <c>.ani</c> by the body frame and its anchor, its shadow first (only the <c>alpha</c> option matters).</summary>
    private void DrawGloveAnimation(IRenderer renderer, int x, int y, int bodyFrame, SpriteOptions options)
    {
        if (_gloveAnimation is not { } glove)
            return;
        glove.ShowFrame(glove.Animation, bodyFrame);
        var (ax, ay) = glove.Anchor;
        if (glove.ShadowTexture is { } shadow)
            options.DrawBlended(renderer, shadow, x - ax, y - ay, World.SpriteEffects.NormalAlpha);
        if (glove.Texture is { } texture)
            renderer.Draw(texture, x - ax, y - ay);
    }

    /// <summary>The frame windows of <c>0x009a6b00</c> (behind) and <c>0x009a6d00</c> (in front); <paramref name="k"/> = frame − walk start.</summary>
    internal static bool GloveShows(bool front, int item, int k, int direction, int animation)
    {
        bool large = IsLargeGlove(item);
        if (!front)
        {
            if (direction == 7)
                return false;
            if (animation < 5)
                return direction is 1 or 2 or 3;
            return direction switch
            {
                0 => k < 1 || k >= 6,
                1 => large || k < 2 || k >= 6,
                2 => large || !(k > 1 && k < 5),
                4 => !large && k is >= 1 and <= 5,
                5 or 6 => !large && k is >= 2 and <= 5,
                _ => true,
            };
        }
        if (direction == 3)
            return false;
        if (animation < 5)
            return direction is not (1 or 2);
        return direction switch
        {
            0 => k is >= 1 and <= 5,
            1 => !large && k is >= 2 and <= 5,
            2 => !large && k is >= 2 and <= 4,
            4 => large || k < 1 || k >= 6,
            5 or 6 => large || k < 2 || k >= 6,
            _ => true,
        };
    }

    private IReadOnlyList<ITexture>? Sprite(int index)
    {
        if (!_sprites.TryGetValue(index, out var frames))
            _sprites[index] = frames = _table.SpritePath(index) is { } path ? _open(path) : null;
        return frames;
    }
}
