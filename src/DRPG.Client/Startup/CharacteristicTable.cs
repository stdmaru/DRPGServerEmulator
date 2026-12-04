using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace DRPG.Client.Startup;

/// <summary>
/// ✅ The names the battle prints when a characteristic fires (<c>0x00a05b70</c>): type 0 <c>attribute_us</c> (characteristics),
/// type 1 <c>add_attribute_us</c> (added characteristics, ids ×10 000), type 2 <c>ec_attribute_us</c> (exclusive characteristics,
/// whose column 6 is the banner sprite under <c>Effect\</c>, <c>0x00a26860</c>). The <c>Language\*_US.bin</c> files replace the
/// names (column 1).
/// </summary>
public sealed class CharacteristicTable
{
    private readonly FrozenDictionary<uint, string> _attributes, _added, _exclusive, _exclusiveSprites;

    private CharacteristicTable(FrozenDictionary<uint, string> attributes, FrozenDictionary<uint, string> added,
        FrozenDictionary<uint, string> exclusive, FrozenDictionary<uint, string> exclusiveSprites)
    {
        _attributes = attributes;
        _added = added;
        _exclusive = exclusive;
        _exclusiveSprites = exclusiveSprites;
    }

    public static CharacteristicTable Empty { get; } = new(FrozenDictionary<uint, string>.Empty, FrozenDictionary<uint, string>.Empty,
        FrozenDictionary<uint, string>.Empty, FrozenDictionary<uint, string>.Empty);

    /// <summary>Type 0: <c>attribute_us</c>.</summary>
    public string AttributeName(uint id) => _attributes.GetValueOrDefault(id, "");

    /// <summary>✅ Type 1 (<c>0x00af4f60</c> line 611): ids below 10 000 are multiplied by 10 000.</summary>
    public string AddedName(uint id) => _added.GetValueOrDefault(id < 10000 ? id * 10000 : id, "");

    /// <summary>Type 2: <c>ec_attribute_us</c> (<c>ec_battle_attribute_us</c> has the same names).</summary>
    public string ExclusiveName(uint id) => _exclusive.GetValueOrDefault(id, "");

    /// <summary>✅ <c>0x00a26860</c>: <c>Effect\</c> + column 6 of <c>ec_attribute_us</c>; null when the row has none.</summary>
    public string? ExclusiveSprite(uint id) => _exclusiveSprites.TryGetValue(id, out var name) ? $"Effect\\{name}" : null;

    public static CharacteristicTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables,
        IReadOnlyDictionary<string, byte[]>? language = null)
    {
        var attributes = Names(tables, "attribute", language, "Attribute");
        var added = Names(tables, "add_attribute", language, "Add_Attribute", nameColumn: 2);
        var exclusive = Names(tables, "ec_attribute", language, "Ec_Attribute");
        var sprites = new Dictionary<uint, string>();
        if (tables.TryGetValue("ec_attribute", out var rows))
            foreach (var row in rows)
                if (row.Length > 6 && uint.TryParse(row[0], CultureInfo.InvariantCulture, out uint id) && row[6].Length > 0)
                    sprites[id] = row[6];
        return new(attributes, added, exclusive, sprites.ToFrozenDictionary());
    }

    private static FrozenDictionary<uint, string> Names(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables, string table,
        IReadOnlyDictionary<string, byte[]>? language, string languageName, int nameColumn = 1)
    {
        var map = new Dictionary<uint, string>();
        if (tables.TryGetValue(table, out var rows))
            foreach (var row in rows)
                if (row.Length > nameColumn && uint.TryParse(row[0], CultureInfo.InvariantCulture, out uint id))
                    map[id] = row[nameColumn];
        if (language is not null && language.TryGetValue(TableList.LanguageFile(languageName), out var data))
        {
            var text = data.AsSpan();
            if (text.StartsWith(Encoding.UTF8.Preamble))
                text = text[Encoding.UTF8.Preamble.Length..];
            foreach (var line in Encoding.UTF8.GetString(text).Split('\r'))
            {
                var parts = line.TrimStart('\n').Split('|');
                if (parts.Length >= 2 && uint.TryParse(parts[0], CultureInfo.InvariantCulture, out uint id) && parts[1].Length > 0)
                    map[id] = parts[1];
            }
        }
        return map.ToFrozenDictionary();
    }
}
