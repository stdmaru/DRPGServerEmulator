using System.Collections.Frozen;
using System.Text;

namespace DRPG.Client.Startup;

/// <summary>
/// Skill names by id from <c>digimon_skill_us</c> overridden by <c>Language\Digimon_Skill_US.bin</c>
/// (✅ v322 <c>0x00b58ce0</c> / <c>0x00af7034</c> used to format <c>text[0xdc9]</c> "%s used %s skill.").
/// </summary>
public sealed class DigimonSkillTable
{
    private readonly FrozenDictionary<uint, string> _names;
    private readonly FrozenDictionary<uint, byte> _types;

    private DigimonSkillTable(FrozenDictionary<uint, string> names, FrozenDictionary<uint, byte> types)
    {
        _names = names;
        _types = types;
    }

    public static DigimonSkillTable Empty { get; } = new(FrozenDictionary<uint, string>.Empty, FrozenDictionary<uint, byte>.Empty);

    public string Name(uint skillId) => _names.GetValueOrDefault(skillId, "");

    /// <summary>
    /// Column 4 of <c>digimon_skill_us</c>: 1 melee, 2 ranged (0 when unknown). ❓ Read by the battle as <c>+0x34</c> of the skill
    /// record (<c>0x00859340</c>, <c>0x007f4080</c>); the column ↔ field match is not proven.
    /// </summary>
    public int Type(uint skillId) => _types.GetValueOrDefault(skillId);

    public static DigimonSkillTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables)
    {
        if (!tables.TryGetValue("digimon_skill", out var rows) || rows.Count == 0)
            return Empty;
        var map = new Dictionary<uint, string>(rows.Count);
        var types = new Dictionary<uint, byte>(rows.Count);
        foreach (var row in rows)
        {
            // ✅ digimon_skill_us: col 0 = id, col 1 = required level, col 3 = name, col 4 = type (ClientTables.cs)
            if (row.Length >= 4 && uint.TryParse(row[0], out uint id) && id > 0)
            {
                map[id] = row[3];
                if (row.Length >= 5 && byte.TryParse(row[4], out byte type))
                    types[id] = type;
            }
        }
        return new DigimonSkillTable(map.ToFrozenDictionary(), types.ToFrozenDictionary());
    }

    /// <summary>Applies <c>Language\Digimon_Skill_US.bin</c> (<c>id|kr|en</c> separated by CR) on top of base rows.</summary>
    public DigimonSkillTable WithLanguage(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(Encoding.UTF8.Preamble))
            data = data[Encoding.UTF8.Preamble.Length..];
        var map = new Dictionary<uint, string>(_names);
        foreach (var line in Encoding.UTF8.GetString(data).Split('\r'))
        {
            var trimmed = line.TrimStart('\n');
            if (trimmed.Length == 0)
                continue;
            var parts = trimmed.Split('|');
            if (parts.Length >= 3 && uint.TryParse(parts[0], out uint id) && id > 0 && parts[2].Length > 0)
                map[id] = parts[2];
        }
        return new DigimonSkillTable(map.ToFrozenDictionary(), _types);
    }
}
