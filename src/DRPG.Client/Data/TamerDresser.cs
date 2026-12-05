using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Engine.Assets;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Data;

/// <summary>What a part of the paper doll draws.</summary>
public enum TamerPartKind
{
    /// <summary>The shadow layer (the costume's, or the body's), with the <c>shadow</c> option on a map that has it.</summary>
    Shadow,
    /// <summary>The body's own frame.</summary>
    Body,
    /// <summary>A piece of clothing or a costume, by the body's frame.</summary>
    Frames,
    /// <summary>✅ <c>0x009a6b00</c>: the glove effect drawn behind.</summary>
    GlovesBack,
    /// <summary>✅ <c>0x009a6d00</c>: the glove effect drawn in front.</summary>
    GlovesFront,
}

public readonly record struct TamerPart(TamerPartKind Kind, IReadOnlyList<ITexture>? Frames = null)
{
    public static TamerPart Shadow { get; } = new(TamerPartKind.Shadow);
    public static TamerPart Body { get; } = new(TamerPartKind.Body);
    public static TamerPart GlovesBack { get; } = new(TamerPartKind.GlovesBack);
    public static TamerPart GlovesFront { get; } = new(TamerPartKind.GlovesFront);

    public static TamerPart Of(IReadOnlyList<ITexture> frames) => new(TamerPartKind.Frames, frames);
}

/// <summary>The parts of a dressed tamer in draw order and the shadow frames to draw for <see cref="TamerPartKind.Shadow"/>.</summary>
/// <param name="Shadow">The costume's shadow frames; null draws the body's.</param>
/// <param name="Gloves">✅ The row of the raw glove id (<c>0x00b1ec30</c>), for the glove effects; null without one.</param>
public sealed record DressedTamer(IReadOnlyList<TamerPart> Parts, IReadOnlyList<ITexture>? Shadow, AvatarRow? Gloves);

/// <summary>
/// ✅ <c>0x0099fb90</c> with the map drawn plainly (mode 0): which sprites dress a tamer, in order. Each piece is the tamer's default
/// <c>Sprite\a_NN_%02d_00.spr</c> when its id is 0, the <c>Avatar</c> row's <c>Sprite\&lt;name&gt;.spr</c> otherwise
/// (<c>0x00b229e0</c>, formatted with the tamer id when the row is per tamer). The wings, floating effect, emblem and glove effects are
/// <see cref="TamerEffects"/>. ❓ The map draw modes 1 and 2 (blended passes) are not done.
/// </summary>
public sealed class TamerDresser(int tamerId, AvatarTable avatars, Func<string, IReadOnlyList<ITexture>?> open)
{
    /// <summary>✅ The tamer bodies' <c>.ani</c> anchor (every frame of <c>a_00..a_03</c>): the entity point is the body corner + this.</summary>
    public const int AnchorX = 120, AnchorY = 162;

    private readonly Dictionary<string, IReadOnlyList<ITexture>?> _loaded = new(StringComparer.OrdinalIgnoreCase);

    public DressedTamer Dress(TamerOutfit outfit)
    {
        var parts = new List<TamerPart>();
        var gloves = outfit.RawGloves == 0 ? null : avatars.Find(AvatarTable.Gloves, outfit.RawGloves);
        if (outfit.Costume != 0)
        {
            // ✅ 0x00b1d0f0: a costume the table does not know draws nothing, not even the body, its shadow or the glove effects
            if (avatars.Find(AvatarTable.Costume, outfit.Costume) is not { } costume)
                return new DressedTamer(parts, null, null);
            // ✅ column 5 == 0: the body and the clothes, as without a costume
            if (costume.Visible)
                return InCostume(costume, outfit, gloves, parts);
        }
        parts.Add(TamerPart.Shadow);
        parts.Add(TamerPart.Body);
        if (gloves is not null)
            parts.Add(TamerPart.GlovesBack);                    // ✅ 0x0099fb90: before the shoes
        Shoes(parts, outfit.Shoes, outfit.Socks, front: false);
        Add(parts, Pants(outfit.Pants));
        Shoes(parts, outfit.Shoes, outfit.Socks, front: true);
        Gloves(parts, outfit.Gloves);
        Jacket(parts, outfit.Jacket, outfit.Shirt);
        Add(parts, Hat(outfit.Hat));
        if (gloves is not null)
            parts.Add(TamerPart.GlovesFront);
        return new DressedTamer(parts, null, gloves);
    }

    /// <summary>
    /// ✅ <c>0x00b1d0f0</c>: a costume replaces the body and the clothes (a missing sprite leaves the body alone). Modes 5, 6 and 10 draw
    /// the bare hands, then the body unless the costume is per tamer, then the costume, then a sprite of the hat cache (<c>DAT_010e8444</c>,
    /// <c>0x00b1d6f0</c>): mode 5 its overlay (column 11, put there by <c>0x00b22b90</c> under tamer + item·10, so found only when the
    /// costume is not per tamer), mode 6 the default hat (key = tamer id) and mode 10 the equipped hat (<c>0x00b1df90</c>). Except in mode 9,
    /// the glove effects come before the shadow and after everything.
    /// </summary>
    private DressedTamer InCostume(AvatarRow costume, TamerOutfit outfit, AvatarRow? gloves, List<TamerPart> parts)
    {
        var frames = Equipped(costume);
        bool gloveEffects = gloves is not null && costume.Mode != 9;
        if (gloveEffects)
            parts.Add(TamerPart.GlovesBack);
        parts.Add(TamerPart.Shadow);
        if (costume.Mode is 5 or 6 or 10)
        {
            Add(parts, Default(AvatarTable.Gloves));
            if (!costume.PerTamer)
                parts.Add(TamerPart.Body);
        }
        parts.Add(frames is null ? TamerPart.Body : TamerPart.Of(frames));
        if (costume.Mode == 5 && !costume.PerTamer)
            Add(parts, Load(SpritePath(costume.AltSprite, formatted: true)));
        else if (costume.Mode == 6)
            Add(parts, Default(AvatarTable.Hat));
        else if (costume.Mode == 10)
            Add(parts, Hat(outfit.Hat));
        if (gloveEffects)
            parts.Add(TamerPart.GlovesFront);
        return new DressedTamer(parts, (frames as SpriteFrames)?.Shadow, gloves);
    }

    /// <summary>✅ <c>0x00b1e630</c>: no visibility column; a missing sprite draws nothing.</summary>
    private IReadOnlyList<ITexture>? Socks(int item) =>
        item == 0 ? Default(AvatarTable.Socks) : avatars.Find(AvatarTable.Socks, item) is { } row ? Equipped(row) : null;

    /// <summary>
    /// ✅ <c>0x00b1e460</c>, called behind the pants and again in front: the default shoes are drawn in both passes, an equipped pair in
    /// front with mode 1 and behind otherwise. The socks come just before the shoes behind, unless the shoes are mode 1 or 2.
    /// </summary>
    private void Shoes(List<TamerPart> parts, int item, int socks, bool front)
    {
        if (item == 0)
        {
            if (!front)
                Add(parts, Socks(socks));
            Add(parts, Default(AvatarTable.Shoes));
            return;
        }
        if (avatars.Find(AvatarTable.Shoes, item) is not { } row || front != (row.Mode == 1))
            return;
        var frames = row.Visible ? Equipped(row) : Default(AvatarTable.Shoes);
        if (row.Visible && frames is null)
            return;
        if (!front && row.Mode != 2)
            Add(parts, Socks(socks));
        Add(parts, frames);
    }

    /// <summary>✅ <c>0x00b1e120</c>: column 5 == 0 is the default pants; a missing sprite draws nothing.</summary>
    private IReadOnlyList<ITexture>? Pants(int item) => Visible(AvatarTable.Pants, item).Frames;

    /// <summary>
    /// ✅ <c>0x00b1da70</c>: no visibility column; column 7 == 0 draws the bare hands first, and column 9 ≠ 0 leaves the glove itself to
    /// its effect (<see cref="TamerEffects.DrawGloves"/>). A missing sprite draws nothing, the hands included.
    /// </summary>
    private void Gloves(List<TamerPart> parts, int item)
    {
        if (item == 0)
        {
            Add(parts, Default(AvatarTable.Gloves));
            return;
        }
        if (avatars.Find(AvatarTable.Gloves, item) is not { } row)
            return;
        IReadOnlyList<ITexture>? glove = null;
        if (row.Mode == 0 && (glove = Equipped(row)) is null)
            return;
        if (row.KeepsBareHands)
            Add(parts, Default(AvatarTable.Gloves));
        Add(parts, glove);
    }

    /// <summary>
    /// ✅ <c>0x00b1cf10</c> draws the shirt (<c>0x00b1e2c0</c>) and then the jacket. The default jacket covers only the default shirt (or no
    /// shirt): a shirt of its own, or one the table or the pack lacks, hides it.
    /// </summary>
    private void Jacket(List<TamerPart> parts, int item, int shirtItem)
    {
        var shirt = Visible(AvatarTable.Shirt, shirtItem);
        Add(parts, shirt.Frames);
        if (item == 0)
        {
            if (shirtItem == 0 || shirt.IsDefault)
                Add(parts, Default(AvatarTable.Jacket));
            return;
        }
        if (avatars.Find(AvatarTable.Jacket, item) is not { } row)
            return;
        if (!row.Visible)
        {
            if (shirt.IsDefault)
                Add(parts, Default(AvatarTable.Jacket));
            return;
        }
        Add(parts, Equipped(row));
    }

    /// <summary>✅ <c>0x00b1df90</c>: no visibility column; a missing sprite falls back to the default hat (the other pieces draw nothing).</summary>
    private IReadOnlyList<ITexture>? Hat(int item) =>
        item == 0 ? Default(AvatarTable.Hat)
        : avatars.Find(AvatarTable.Hat, item) is { } row ? Equipped(row) ?? Default(AvatarTable.Hat)
        : null;

    /// <summary>The pieces that honour column 5: the default when 0; <see cref="Piece.IsDefault"/> is the shirt's return to the jacket.</summary>
    private Piece Visible(int type, int item)
    {
        if (item == 0)
            return new Piece(Default(type), true);
        if (avatars.Find(type, item) is not { } row)
            return default;
        return row.Visible ? new Piece(Equipped(row), false) : new Piece(Default(type), true);
    }

    private readonly record struct Piece(IReadOnlyList<ITexture>? Frames, bool IsDefault);

    private IReadOnlyList<ITexture>? Default(int part) => Load($"Sprite\\a_{part}_{tamerId:00}_00.spr");

    private IReadOnlyList<ITexture>? Equipped(AvatarRow row) => Load(SpritePath(row.Sprite, row.PerTamer));

    /// <summary>✅ <c>0x00b229e0</c>: <c>Sprite\%s.spr</c>, then that text as a format of the tamer id (<c>a_22_%0.2d_19</c> → <c>a_22_01_19</c>).</summary>
    private string SpritePath(string name, bool formatted)
    {
        var path = $"Sprite\\{name}.spr";
        return formatted ? PrintfFormat.Format(path, tamerId) : path;
    }

    private IReadOnlyList<ITexture>? Load(string path)
    {
        if (!_loaded.TryGetValue(path, out var frames))
            _loaded[path] = frames = open(path);
        return frames;
    }

    /// <summary>Adds a piece that is there.</summary>
    private static void Add(List<TamerPart> parts, IReadOnlyList<ITexture>? frames)
    {
        if (frames is not null)
            parts.Add(TamerPart.Of(frames));
    }
}
