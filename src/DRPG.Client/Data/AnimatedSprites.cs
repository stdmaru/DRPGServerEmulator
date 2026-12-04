using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Engine.Assets;
using DRPG.Engine.Rendering;
using DRPG.Shared.Formats.Pack;
using DRPG.Shared.Formats.Sprite;

namespace DRPG.Client.Data;

/// <summary>Opens the <c>.ani</c> + <c>.spr</c> pairs of the pack for the scenes. A missing or broken pair is null, never an error.</summary>
public sealed class AnimatedSprites(PackArchive resource, SpriteStore sprites, Action<string> log, AvatarTable? avatars = null) : IFieldSprites
{
    /// <summary>✅ <c>0x00b46120</c>: the file used when a species has no animation of its own.</summary>
    public const string FallbackDigimon = "Sprite\\065_1.ani";

    /// <summary>✅ <c>0x00b46120</c>: the sprite id of this one is a tamer body, not a digimon.</summary>
    public const int TamerSpriteId = 610;
    public const string TamerBody = "Sprite\\tamer_09.ani";

    public SpriteAnimator? Open(string aniPath)
    {
        if (!resource.Contains(aniPath))
            return null;
        try
        {
            var ani = AniFile.Parse(resource.ReadEntry(aniPath));
            // ✅ 0x0086e8c0 lines 25–37: the original strips ".ani" and appends ".spr", ignoring the .ani header's SpriteName
            // (many v322 .ani files keep stale template names like "npc_doruphin.spr" in npc_princemamemon.ani or "1111.spr" in 401_1.ani).
            var sprPath = aniPath.EndsWith(".ani", StringComparison.OrdinalIgnoreCase)
                ? aniPath[..^4] + ".spr"
                : aniPath + ".spr";
            var frames = sprites.LoadLazy(sprPath);
            return new SpriteAnimator(ani, frames, frames.Shadow, frames.Edge);
        }
        catch (Exception e) when (e is AniFormatException or SpriteFormatException or PackFormatException or InvalidDataException)
        {
            log($"{aniPath}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// ✅ The digimon of a species (<c>0x00b23d20</c> and <c>0x00b46120</c>): <c>Sprite\%03d_1.ani</c> of the table's sprite
    /// id, <c>tamer_09</c> for id 610, and <c>065_1</c> when the file does not exist. ❓ The case of 817 (<c>+0x80 == 2</c>) is not handled.
    /// </summary>
    public SpriteAnimator? OpenDigimon(int species)
    {
        int id = SpeciesTables.SpriteId(species);
        var path = id == TamerSpriteId ? TamerBody : $"Sprite\\{id:000}_1.ani";
        return Open(path) ?? Open(FallbackDigimon);
    }

    /// <summary>
    /// ✅ <c>0x00b40d30</c>: opens an NPC animation <c>Sprite\&lt;name&gt;.ani</c>, falling back to <see cref="FallbackDigimon"/>
    /// (<c>Sprite\065_1.ani</c>) when missing or malformed.
    /// </summary>
    public SpriteAnimator? OpenNpc(string spriteName)
    {
        if (string.IsNullOrWhiteSpace(spriteName))
            return Open(FallbackDigimon);
        return Open($"Sprite\\{spriteName}.ani") ?? Open(FallbackDigimon);
    }

    /// <summary>
    /// ✅ The default clothes of a tamer (<c>0x00b21cd0</c> loads them for tamers 1–4, <c>0x0099fb90</c> draws them),
    /// in the order they are drawn over the body: <c>a_15</c> (<c>0x00b1e630</c>), <c>a_16</c> behind (<c>0x00b1e460</c>),
    /// <c>a_17</c> (<c>0x00b1e120</c>), <c>a_16</c> again in front, <c>a_18</c> (<c>0x00b1da70</c>), <c>a_19</c>
    /// (<c>0x00b1e2c0</c>), <c>a_20</c> (<c>0x00b1cf10</c>) and <c>a_21</c> (<c>0x00b1df90</c>). Each is
    /// <c>Sprite\a_NN_%02d_00.spr</c> of the tamer id, with the same frames as the body.
    /// </summary>
    public static readonly int[] TamerLayers = [15, 16, 17, 16, 18, 19, 20, 21];

    /// <summary>
    /// ✅ The tamer body <c>Sprite\a_%02d.ani</c> of <c>tamerId − 1</c> (<c>0x00b21cd0</c>) dressed by <paramref name="outfit"/> through the
    /// <c>Avatar</c> table (<see cref="TamerDresser"/>, <c>0x0099fb90</c>); the default outfit is <see cref="TamerLayers"/> of <c>tamerId</c>.
    /// </summary>
    public TamerDoll? OpenTamer(int tamerId, TamerOutfit outfit = default)
    {
        if (tamerId < 1 || Open($"Sprite\\a_{tamerId - 1:00}.ani") is not { } body)
            return null;
        var dressed = new TamerDresser(tamerId, avatars ?? AvatarTable.Empty, OpenSprite).Dress(outfit);
        return new TamerDoll(body, dressed.Parts, dressed.Shadow, dressed.HasShadow);
    }

    public IReadOnlyList<ITexture>? OpenEffect(string path) => OpenSprite(path);

    private IReadOnlyList<ITexture>? OpenSprite(string path)
    {
        if (!resource.Contains(path))
        {
            log($"{path} not found");
            return null;
        }
        try
        {
            return sprites.LoadLazy(path);
        }
        catch (Exception e) when (e is SpriteFormatException or PackFormatException or InvalidDataException)
        {
            log($"{path}: {e.Message}");
            return null;
        }
    }
}

/// <summary>
/// A tamer as the field and the character selection draw it: the animated body (its timing drives every part) and the parts drawn
/// by its frame, in order; a null part is the body's own frame (a costume may replace it or draw it between other parts).
/// </summary>
public sealed class TamerDoll(
    SpriteAnimator body, IReadOnlyList<IReadOnlyList<ITexture>?> parts, IReadOnlyList<ITexture>? shadow = null, bool hasShadow = true)
{
    public SpriteAnimator Body { get; } = body;

    public IReadOnlyList<IReadOnlyList<ITexture>?> Parts { get; } = parts;

    /// <summary>The clothes and costume frames, without the body.</summary>
    public IEnumerable<IReadOnlyList<ITexture>> Layers => Parts.OfType<IReadOnlyList<ITexture>>();

    /// <summary>
    /// ✅ <c>0x0099fb90</c>: every part by the top-left corner of the frame at the same point; a part without that frame is skipped.
    /// With the <c>shadow</c> option, on a map that allows it (<paramref name="mapHasShadow"/>, <see cref="World.SpriteEffects.TamerHasShadow"/>),
    /// <c>0x00b1d0f0</c> first draws the shadow layer at the same corner, blended at 14/32 (<see cref="SpriteOptions.DrawBlended"/>):
    /// the costume's when its sprite has one, the body's otherwise; the clothes have none of their own.
    /// </summary>
    public void Draw(IRenderer renderer, int x, int y, SpriteOptions options, bool mapHasShadow)
    {
        int frame = Body.Frame;
        if (hasShadow && options.Shadow && mapHasShadow && (FrameOf(shadow, frame) ?? Body.ShadowTexture) is { } bodyShadow)
            options.DrawBlended(renderer, bodyShadow, x, y, World.SpriteEffects.NormalAlpha);
        foreach (var part in Parts)
        {
            if ((part is null ? Body.Texture : FrameOf(part, frame)) is { } texture)
                renderer.Draw(texture, x, y);
        }
    }

    private static ITexture? FrameOf(IReadOnlyList<ITexture>? frames, int frame) =>
        frames is not null && frame >= 0 && frame < frames.Count ? frames[frame] : null;
}
