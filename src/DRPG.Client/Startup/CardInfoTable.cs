using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace DRPG.Client.Startup;

/// <summary>One entry of <c>Card_Info_US.dat</c> (✅ v322 <c>0x007509d0</c>, <c>0x009b8ac0</c>, <c>0x009b8d30</c>).</summary>
/// <param name="IsMonster">
/// ✅ Column 29 (<c>+0x90</c>) is 0: a monster card (bosses). In battle it prints its <c>M_Pattern_Message</c> line instead of
/// "'%s' used card" and never costs the player a Card Slash (<c>0x00af5b44</c>, <c>0x00af8047</c>).
/// </param>
public sealed record CardEntry(uint Id, string Name, int IconIndex, string Description, bool IsMonster = false);

/// <summary>
/// Card metadata by id from <c>card_info</c> (<c>Card_Info_US.dat</c>) with optional <c>Language\Card_Info_US.bin</c>
/// overlay (✅ v322 <c>0x007506b0</c>, <c>0x007509d0</c>). Column 11 (+0x3c) is the frame index inside
/// <c>Sprite\nc_001.spr</c> drawn by <c>0x009b8ac0</c>.
/// </summary>
public sealed class CardInfoTable
{
    private readonly FrozenDictionary<uint, CardEntry> _entries;

    private CardInfoTable(FrozenDictionary<uint, CardEntry> entries) => _entries = entries;

    public static CardInfoTable Empty { get; } = new(FrozenDictionary<uint, CardEntry>.Empty);

    public CardEntry? Find(uint cardId) => _entries.GetValueOrDefault(cardId);

    /// <summary>Frame index in <c>Sprite\nc_001.spr</c> for <paramref name="cardId"/>, or -1 if unknown.</summary>
    public int IconIndex(uint cardId) => _entries.TryGetValue(cardId, out var entry) ? entry.IconIndex : -1;

    /// <summary>✅ Column 29 is 0 (see <see cref="CardEntry.IsMonster"/>).</summary>
    public bool IsMonster(uint cardId) => _entries.TryGetValue(cardId, out var entry) && entry.IsMonster;

    public static CardInfoTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables)
    {
        if (!tables.TryGetValue("card_info", out var rows) || rows.Count == 0)
            return Empty;
        var map = new Dictionary<uint, CardEntry>(rows.Count);
        foreach (var row in rows)
        {
            if (row.Length < 12 || !uint.TryParse(row[0], CultureInfo.InvariantCulture, out uint id) || id == 0)
                continue;
            int iconIndex = int.TryParse(row[11], CultureInfo.InvariantCulture, out int idx) ? idx : -1;
            string description = row.Length > 25 && row[25].Length > 0 ? row[25] : row[4];
            bool monster = row.Length > 29 && row[29] == "0";
            map[id] = new CardEntry(id, row[1], iconIndex, description, monster);
        }
        return new CardInfoTable(map.ToFrozenDictionary());
    }

    /// <summary>Applies <c>Language\Card_Info_US.bin</c> (<c>id|kr|en</c> separated by CR) on top of base card names.</summary>
    public CardInfoTable WithLanguage(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Encoding.UTF8.Preamble))
            data = data[Encoding.UTF8.Preamble.Length..];
        var map = new Dictionary<uint, CardEntry>(_entries);
        foreach (var line in Encoding.UTF8.GetString(data).Split('\r'))
        {
            var trimmed = line.TrimStart('\n');
            if (trimmed.Length == 0)
                continue;
            var parts = trimmed.Split('|');
            if (parts.Length >= 3 && uint.TryParse(parts[0], CultureInfo.InvariantCulture, out uint id)
                && id > 0 && parts[2].Length > 0 && map.TryGetValue(id, out var existing))
            {
                map[id] = existing with { Name = parts[2] };
            }
        }
        return new CardInfoTable(map.ToFrozenDictionary());
    }
}
