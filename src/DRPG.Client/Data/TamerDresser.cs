using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Engine.Assets;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Data;

/// <summary>The parts of a dressed tamer in draw order (a null part is the body's own frame) and the shadow to draw under them.</summary>
/// <param name="Shadow">The costume's shadow frames; null draws the body's.</param>
/// <param name="HasShadow">False when nothing is drawn at all (a costume the table does not know).</param>
public sealed record DressedTamer(IReadOnlyList<IReadOnlyList<ITexture>?> Parts, IReadOnlyList<ITexture>? Shadow, bool HasShadow);

/// <summary>
/// ✅ <c>0x0099fb90</c> with the map drawn plainly (mode 0): which sprites dress a tamer, in order. Each piece is the tamer's default
/// <c>Sprite\a_NN_%02d_00.spr</c> when its id is 0, the <c>Avatar</c> row's <c>Sprite\&lt;name&gt;.spr</c> otherwise
/// (<c>0x00b229e0</c>, formatted with the tamer id when the row is per tamer). ❓ The map draw modes 1 and 2 (blended passes), the
/// glove effects (<c>0x009a6b00</c> / <c>0x009a6d00</c>, gloves with column 9 ≠ 0) and the wings, floating effect and emblem
/// (<c>0x009a25e0</c>, <c>0x009a3fd0</c> …) are not drawn.
/// </summary>
public sealed class TamerDresser(int tamerId, AvatarTable avatars, Func<string, IReadOnlyList<ITexture>?> open)
{
    private readonly Dictionary<string, IReadOnlyList<ITexture>?> _loaded = new(StringComparer.OrdinalIgnoreCase);

    public DressedTamer Dress(TamerOutfit outfit)
    {
        var parts = new List<IReadOnlyList<ITexture>?>();
        if (outfit.Costume != 0)
        {
            // ✅ 0x00b1d0f0: a costume the table does not know draws nothing, not even the body or its shadow
            if (avatars.Find(AvatarTable.Costume, outfit.Costume) is not { } costume)
                return new DressedTamer(parts, null, HasShadow: false);
            // ✅ column 5 == 0: the body and the clothes, as without a costume
            if (costume.Visible)
                return InCostume(costume, outfit, parts);
        }
        parts.Add(null);
        Shoes(parts, outfit.Shoes, outfit.Socks, front: false);
        Add(parts, Pants(outfit.Pants));
        Shoes(parts, outfit.Shoes, outfit.Socks, front: true);
        Gloves(parts, outfit.Gloves);
        Jacket(parts, outfit.Jacket, outfit.Shirt);
        Add(parts, Hat(outfit.Hat));
        return new DressedTamer(parts, null, HasShadow: true);
    }

    /// <summary>
    /// ✅ <c>0x00b1d0f0</c>: a costume replaces the body and the clothes (a missing sprite leaves the body alone). Modes 5, 6 and 10 draw
    /// the bare hands, then the body unless the costume is per tamer, then the costume, then a sprite of the hat cache (<c>DAT_010e8444</c>,
    /// <c>0x00b1d6f0</c>): mode 5 its overlay (column 11, put there by <c>0x00b22b90</c> under tamer + item·10, so found only when the
    /// costume is not per tamer), mode 6 the default hat (key = tamer id) and mode 10 the equipped hat (<c>0x00b1df90</c>).
    /// </summary>
    private DressedTamer InCostume(AvatarRow costume, TamerOutfit outfit, List<IReadOnlyList<ITexture>?> parts)
    {
        var frames = Equipped(costume);
        if (costume.Mode is 5 or 6 or 10)
        {
            Add(parts, Default(AvatarTable.Gloves));
            if (!costume.PerTamer)
                parts.Add(null);
        }
        parts.Add(frames);
        if (costume.Mode == 5 && !costume.PerTamer)
            Add(parts, Load(SpritePath(costume.AltSprite, formatted: true)));
        else if (costume.Mode == 6)
            Add(parts, Default(AvatarTable.Hat));
        else if (costume.Mode == 10)
            Add(parts, Hat(outfit.Hat));
        return new DressedTamer(parts, (frames as SpriteFrames)?.Shadow, HasShadow: true);
    }

    /// <summary>✅ <c>0x00b1e630</c>: no visibility column; a missing sprite draws nothing.</summary>
    private IReadOnlyList<ITexture>? Socks(int item) =>
        item == 0 ? Default(AvatarTable.Socks) : avatars.Find(AvatarTable.Socks, item) is { } row ? Equipped(row) : null;

    /// <summary>
    /// ✅ <c>0x00b1e460</c>, called behind the pants and again in front: the default shoes are drawn in both passes, an equipped pair in
    /// front with mode 1 and behind otherwise. The socks come just before the shoes behind, unless the shoes are mode 1 or 2.
    /// </summary>
    private void Shoes(List<IReadOnlyList<ITexture>?> parts, int item, int socks, bool front)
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
    /// its effect (❓ not drawn). A missing sprite draws nothing, the hands included.
    /// </summary>
    private void Gloves(List<IReadOnlyList<ITexture>?> parts, int item)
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
    private void Jacket(List<IReadOnlyList<ITexture>?> parts, int item, int shirtItem)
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

    /// <summary>Adds a piece that is there; a null here would be read as the body.</summary>
    private static void Add(List<IReadOnlyList<ITexture>?> parts, IReadOnlyList<ITexture>? frames)
    {
        if (frames is not null)
            parts.Add(frames);
    }
}
