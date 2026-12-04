using DRPG.Client.Startup;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Ui;

/// <summary>
/// ✅ The icon of an item record (<c>0x00b258c0</c>, the path of a record in a slot; docs/cliente/janelas.md#itens): the frame
/// <see cref="ItemInfo.IconFrame"/> of the icon group's sprite (<c>0x00b29090</c>) by its corner, with the build-up overlays.
/// </summary>
public sealed class ItemIcons(ItemTable items, Func<string, IReadOnlyList<ITexture>> load)
{
    /// <summary>✅ <c>0x00b29090</c>: the sprite of each icon group (<c>Sprite\%s.spr</c>).</summary>
    public static readonly IReadOnlyDictionary<int, string> Sprites = new Dictionary<int, string>
    {
        [2] = "ni_001", [3] = "ni_002", [5] = "ni_005", [6] = "ni_006", [7] = "ni_007", [9] = "ni_009",
        [15] = "ni_15_1", [16] = "ni_16_1", [17] = "ni_17_1", [18] = "ni_18_1", [19] = "ni_19_1", [20] = "ni_20_1",
        [21] = "ni_21_1", [22] = "ni_22_1", [23] = "ni_23_1", [24] = "ni_24_1", [25] = "ni_24_2", [26] = "ni_24_3",
        [27] = "ni_25_1", [31] = "ni_31_1", [32] = "ni_31_2", [BuildupColor] = "BuildupColor", [BuildupCount] = "BuildupCount",
    };

    /// <summary>✅ The two overlay groups (<c>push 0x62</c>, <c>push 0x63</c> at the start of <c>0x00b258c0</c>).</summary>
    public const int BuildupColor = 0x62, BuildupCount = 0x63;

    /// <summary>✅ <c>0x00b25d89</c>: a record with byte 105 set draws its icon blended at 7/32.</summary>
    public const int MarkedAlpha = 7;

    /// <summary>✅ <c>0xfe36150b</c> / <c>0x3935f8b</c>: the coded clothes ids (item · 10000 + colour · 100 + count).</summary>
    public const uint CodedFirst = 30_010_101, CodedCount = 0x3935f8b;

    /// <summary>✅ <c>0x11e32dec</c> / <c>0x1df9b0d9</c>: the ids drawn with the colour effect 0x11 and the overlays 7 and 9.</summary>
    public const uint TintedFirst = 0x11e32dec, TintedCount = 0x1df9b0d9;

    /// <summary>✅ The colour frame of a coded item whose time is over.</summary>
    private const int ExpiredColor = 6;

    /// <summary>✅ The timed ids whose frame follows the time left; the table row keeps the last frame set (the original writes it into the row).</summary>
    private readonly Dictionary<int, int> _timedFrames = [];

    /// <summary>✅ The frame of the timed ids 0x62a..0x62c by the seconds left (<c>0x00b25960..0x00b25a7a</c>), null to keep the last one.</summary>
    internal static int? TimedFrame(uint itemId, long left) => itemId switch
    {
        0x62a when left is >= 1 and <= 3600 => 1,
        0x62a when left is >= 3601 and <= 7200 => 0,
        0x62b when left is >= 1 and <= 3600 => 4,
        0x62b when left is >= 3601 and <= 7200 => 3,
        0x62b when left is >= 7201 and <= 10800 => 2,
        0x62c when left is >= 1 and <= 3600 => 7,
        0x62c when left is >= 3601 and <= 7200 => 6,
        0x62c when left is >= 7201 and <= 14400 => 5,
        _ => null,
    };

    /// <summary>✅ The "+N" of a name (cut at <c>+</c>, <c>DAT_0102d8a0</c>): the count frame N − 1 drawn on top, null without one.</summary>
    internal static int? PlusFrame(string name)
    {
        int plus = name.IndexOf('+');
        if (plus < 0)
            return null;
        int end = name.IndexOf('+', plus + 1);
        int n = ItemTable.Atoi(end < 0 ? name[(plus + 1)..] : name[(plus + 1)..end]);
        return n != 0 ? n - 1 : null;
    }

    /// <summary>
    /// ✅ <c>0x00b258c0(x, y, record, false, …)</c>: draws nothing for item 0 or an id the table lacks. <paramref name="now"/> is the
    /// server clock (Unix seconds); the record's <see cref="ItemData.Amount"/> is the expiry of a timed item.
    /// </summary>
    public void Draw(IRenderer renderer, ItemData item, int x, int y, long now, SpriteOptions options) =>
        Draw(renderer, item, x, y, now, options, held: false);

    /// <summary>
    /// ✅ <c>0x00b258c0(mouse x, mouse y, record, true, …)</c>, the item held in the cursor (<c>0x00b3e3d0</c>): centred on the mouse by the
    /// size of its icon frame (<c>0x00b25ad0..0x00b25af8</c>), without the byte-105 blend and without the "+N" count.
    /// </summary>
    public void DrawHeld(IRenderer renderer, ItemData item, int mouseX, int mouseY, long now, SpriteOptions options) =>
        Draw(renderer, item, mouseX, mouseY, now, options, held: true);

    private void Draw(IRenderer renderer, ItemData item, int x, int y, long now, SpriteOptions options, bool held)
    {
        uint id = item.ItemId;
        if (id == 0 || items.Find(id) is not { } info)
            return;
        long left = Math.Max(0, (long)item.Amount - now);
        int frame = info.IconFrame;
        if (TimedFrame(id, left) is { } timed)
            _timedFrames[(int)id] = timed;
        if (_timedFrames.TryGetValue((int)id, out int kept))
            frame = kept;
        var icon = Sprite(info.IconGroup);

        if (held)
        {
            if (Frame(icon, frame) is { } size)
                (x, y) = (x - size.Width / 2, y - size.Height / 2);
            DrawBody(renderer, icon, frame, id, left, x, y);
            return;
        }
        if (item.Byte105 != 0)
        {
            if (Frame(icon, frame) is { } marked)
                options.DrawBlended(renderer, marked, x, y, MarkedAlpha);
        }
        else
            DrawBody(renderer, icon, frame, id, left, x, y);
        if (PlusFrame(info.Name) is { } plus)
            DrawFrame(renderer, Sprite(BuildupCount), plus, x, y);
    }

    private void DrawBody(IRenderer renderer, IReadOnlyList<ITexture> icon, int frame, uint id, long left, int x, int y)
    {
        if (id - CodedFirst < CodedCount)
        {
            int color = left < 1 ? ExpiredColor : (int)(id / 100 % 100) - 1;
            DrawFrame(renderer, Sprite(BuildupColor), color, x, y);
            DrawFrame(renderer, icon, frame, x, y);
            DrawFrame(renderer, Sprite(BuildupCount), (int)(id % 100) - 1, x, y);
        }
        else if (id - TintedFirst < TintedCount)
        {
            DrawFrame(renderer, icon, frame, x, y);                         // ❓ 0x00b56f00 tints it with the colour 0x11
            DrawFrame(renderer, Sprite(BuildupColor), 7, x, y);
            DrawFrame(renderer, Sprite(BuildupCount), 9, x, y);
        }
        else
        {
            DrawFrame(renderer, icon, frame, x, y);
        }
    }

    private IReadOnlyList<ITexture> Sprite(int group) => Sprites.TryGetValue(group, out var name) ? load($"Sprite\\{name}.spr") : [];

    private static ITexture? Frame(IReadOnlyList<ITexture> frames, int frame) => frame >= 0 && frame < frames.Count ? frames[frame] : null;

    private static void DrawFrame(IRenderer renderer, IReadOnlyList<ITexture> frames, int frame, int x, int y)
    {
        if (Frame(frames, frame) is { } texture)
            renderer.Draw(texture, x, y);
    }
}
