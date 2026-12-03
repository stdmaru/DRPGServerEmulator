using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace DRPG.Client.Startup;

/// <summary>
/// ✅ <c>m_pattern_message</c> (card | map | species | ? | text), with <c>Language\M_Pattern_Message_US.bin</c> (card | map |
/// species | text) on top: the line a monster card prints in battle. <c>0x00782470</c> looks up (species, map, card) and, with
/// no row, (species, 0, card); nothing found is an empty text, which prints nothing.
/// </summary>
public sealed class PatternMessageTable
{
    private readonly FrozenDictionary<(uint Species, uint Map, uint Card), string> _lines;

    private PatternMessageTable(FrozenDictionary<(uint, uint, uint), string> lines) => _lines = lines;

    public static PatternMessageTable Empty { get; } = new(FrozenDictionary<(uint, uint, uint), string>.Empty);

    public string Find(uint species, uint map, uint card) =>
        _lines.TryGetValue((species, map, card), out var line) || _lines.TryGetValue((species, 0, card), out line) ? line : "";

    public static PatternMessageTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables,
        IReadOnlyDictionary<string, byte[]>? language = null)
    {
        var map = new Dictionary<(uint, uint, uint), string>();
        if (tables.TryGetValue("m_pattern_message", out var rows))
            foreach (var row in rows)
                if (row.Length > 4 && Key(row) is { } key)
                    map[key] = row[4];
        if (language is not null && language.TryGetValue(TableList.LanguageFile("M_Pattern_Message"), out var data))
        {
            var text = data.AsSpan();
            if (text.StartsWith(Encoding.UTF8.Preamble))
                text = text[Encoding.UTF8.Preamble.Length..];
            foreach (var line in Encoding.UTF8.GetString(text).Split('\r'))
            {
                var parts = line.TrimStart('\n').Split('|', 4);
                if (parts.Length == 4 && Key(parts) is { } key && parts[3].Length > 0)
                    map[key] = parts[3];
            }
        }
        return new(map.ToFrozenDictionary());
    }

    private static (uint, uint, uint)? Key(string[] row) =>
        uint.TryParse(row[0], CultureInfo.InvariantCulture, out uint card)
        && uint.TryParse(row[1], CultureInfo.InvariantCulture, out uint mapId)
        && uint.TryParse(row[2], CultureInfo.InvariantCulture, out uint species)
            ? (species, mapId, card) : null;
}
