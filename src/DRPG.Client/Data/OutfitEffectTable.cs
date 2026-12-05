using System.Globalization;

namespace DRPG.Client.Data;

/// <summary>When a wing, floating-effect or emblem draw is made in <c>0x0099fb90</c>, in draw order.</summary>
public enum OutfitLayer
{
    /// <summary>✅ <c>0x009a25e0</c> (emblem ≠ 0), first part: a floating effect drawn behind the tamer.</summary>
    FloatBehindEmblem,
    /// <summary>✅ <c>0x009a25e0</c>: the emblem behind the tamer.</summary>
    EmblemBack,
    /// <summary>✅ <c>0x009a1ff0</c> pass 0 (wings ≠ 0, emblem = 0): a floating effect drawn behind the tamer.</summary>
    FloatBehindWings,
    /// <summary>✅ <c>0x009a4ca0</c>.</summary>
    FloatBack,
    /// <summary>✅ <c>0x009a0010</c>.</summary>
    WingsBack,
    /// <summary>✅ <c>0x009a3fd0</c>, after the body and the clothes.</summary>
    EmblemFront,
    /// <summary>✅ <c>0x009a4db0</c>.</summary>
    FloatFront,
    /// <summary>✅ <c>0x009a0f60</c>.</summary>
    WingsFront,
}

/// <summary>Which frame of the effect sprite is drawn.</summary>
public enum EffectFrame
{
    Fixed,
    /// <summary>The tamer's emblem counter (<c>+0x20c</c>).</summary>
    Emblem,
    /// <summary>The floating-effect counter (<c>+0x214</c>).</summary>
    Floating,
    /// <summary>The wings counter (<c>+0x21c</c>).</summary>
    Wings,
    /// <summary>The body's frame (the D-PAD emblems and the old wings).</summary>
    Body,
}

/// <summary>
/// One <c>0x00b569f0</c> / <c>0x00b56ff0</c> call: effect <paramref name="Sprite"/> (<see cref="OutfitEffectTable.SpritePath"/>) at the
/// entity point + (<paramref name="Dx"/>, <paramref name="Dy"/>), blended by <paramref name="Mode"/> (<see cref="PlainMode"/> = opaque).
/// </summary>
/// <param name="Alone">Drawn only when the tamer wears neither an emblem nor wings.</param>
public readonly record struct EffectDraw(EffectFrame Frame, int FixedFrame, int Sprite, int Dx, int Dy, int Mode, int Alpha, bool Alone = false)
{
    public const int PlainMode = int.MinValue;
}

/// <summary>
/// ✅ The wings (item type 40), floating effects (41) and emblems (42) of the v322 paper doll, extracted from the client by
/// <c>tools/re/extract_outfit_effects.py</c> into <c>outfit-effects.txt</c>: per layer and item the list of draws, the draws of the old
/// wings by pass and direction (<c>0x009a1ff0</c>), and the sprites whose frame count sends each item's counter back to 0
/// (<c>0x009a77c0</c>, <c>0x009a8510</c>, <c>0x009a7fe0</c>).
/// </summary>
public sealed class OutfitEffectTable
{
    public const string ResourceName = "outfit-effects.txt";

    private readonly Dictionary<int, string> _sprites = [];
    private readonly Dictionary<(OutfitLayer, int), List<EffectDraw>> _draws = [];
    private readonly Dictionary<(int, int, int), List<EffectDraw>> _oldWings = [];
    private readonly Dictionary<(EffectFrame, int), int[]> _wraps = [];

    private OutfitEffectTable()
    {
    }

    public static OutfitEffectTable Empty { get; } = new();

    private static readonly Lazy<OutfitEffectTable> Embedded = new(() =>
    {
        using var stream = typeof(OutfitEffectTable).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException($"{ResourceName} is not embedded");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    /// <summary>The table built into the client.</summary>
    public static OutfitEffectTable V322 => Embedded.Value;

    public int SpriteCount => _sprites.Count;

    /// <summary>✅ <c>0x00a24a80</c>: the file of an effect sprite, null for an index the client does not know.</summary>
    public string? SpritePath(int index) => _sprites.GetValueOrDefault(index);

    public IReadOnlyList<EffectDraw> Draws(OutfitLayer layer, int item) =>
        _draws.TryGetValue((layer, item), out var list) ? list : [];

    /// <summary>✅ <c>0x009a1ff0</c>: the old wings' draws (by the body frame, at the body's corner) of a pass (0 behind, 1 in front).</summary>
    public IReadOnlyList<EffectDraw> OldWings(int item, int pass, int direction) =>
        _oldWings.TryGetValue((item, pass, direction), out var list) ? list : [];

    /// <summary>The sprites whose frame count wraps the counter of <paramref name="item"/>, in order.</summary>
    public IReadOnlyList<int> Wraps(EffectFrame counter, int item) =>
        _wraps.TryGetValue((counter, item), out var list) ? list : [];

    /// <exception cref="InvalidDataException">A line is malformed.</exception>
    public static OutfitEffectTable Parse(string text)
    {
        var table = new OutfitEffectTable();
        int number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#')
                continue;
            var f = line.Split(' ');
            try
            {
                switch (f[0])
                {
                    case "sprite" when f.Length >= 3:
                        table._sprites[Int(f[1])] = line[(f[0].Length + f[1].Length + 2)..];      // a path may hold a space
                        break;
                    case "draw" when f.Length is 9 or 10:
                        var layer = Enum.Parse<OutfitLayer>(f[1]);
                        var (frame, fixedFrame) = Frame(f[3]);
                        Add(table._draws, (layer, Int(f[2])),
                            new EffectDraw(frame, fixedFrame, Int(f[4]), Int(f[5]), Int(f[6]), Mode(f[7]), Int(f[8]), f.Length == 10 && f[9] == "alone"));
                        break;
                    case "oldwing" when f.Length == 7:
                        Add(table._oldWings, (Int(f[1]), Int(f[2]), Int(f[3])),
                            new EffectDraw(EffectFrame.Body, 0, Int(f[4]), 0, 0, Mode(f[5]), Int(f[6])));
                        break;
                    case "wrap" when f.Length >= 4:
                        table._wraps[(Frame(f[1]).Frame, Int(f[2]))] = f[3..].Select(Int).ToArray();
                        break;
                    default:
                        throw new FormatException("unknown line");
                }
            }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
            {
                throw new InvalidDataException($"{ResourceName} line {number}: {e.Message}");
            }
        }
        return table;
    }

    private static void Add<TKey>(Dictionary<TKey, List<EffectDraw>> map, TKey key, EffectDraw draw) where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];
        list.Add(draw);
    }

    private static int Int(string s) => int.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static int Mode(string s) => s == "plain" ? EffectDraw.PlainMode : Int(s);

    private static (EffectFrame Frame, int Fixed) Frame(string s) => s switch
    {
        "E" => (EffectFrame.Emblem, 0),
        "F" => (EffectFrame.Floating, 0),
        "W" => (EffectFrame.Wings, 0),
        "B" => (EffectFrame.Body, 0),
        _ => (EffectFrame.Fixed, Int(s)),
    };
}
