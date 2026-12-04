using DRPG.Client.Text;
using DRPG.Shared.Formats.Pack;
using DRPG.Shared.Formats.Sprite;

namespace DRPG.Client.Startup;

/// <summary>
/// What the loading screen loads (✅ v322 <c>0x00719af0</c> tables and <c>0x00ad3d30</c> resources): the table pack, every
/// table's rows, the language files, the interface texts and the sprites that were decoded ahead. Read-only: nothing
/// here is ever written back.
/// </summary>
public sealed class GameData(
    PackArchive resource,
    PackArchive table,
    IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables,
    IReadOnlyDictionary<string, byte[]> language,
    TextAttach texts,
    ProhibitedWords prohibitedWords,
    IReadOnlyDictionary<string, SpriteFile> sprites)
{
    public PackArchive Resource { get; } = resource;
    public PackArchive Table { get; } = table;

    /// <summary>Rows of each table by lower case name (<c>textattach</c>, <c>map</c>, …); a table the pack lacks is absent.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string[]>> Tables { get; } = tables;

    /// <summary>The NPCs of <c>npc_info_us</c>, checked when the tables load.</summary>
    public NpcTable Npcs { get; } = NpcTable.From(tables);

    /// <summary>✅ The wild digimon's full names of <c>monsterregen_us</c> with <c>Language\MonsterRegen_US.bin</c> applied (<c>0x007cbdb0</c>).</summary>
    public MonsterRegenTable MonsterRegen { get; } = language.TryGetValue(TableList.LanguageFile("MonsterRegen"), out var regenLang)
        ? MonsterRegenTable.From(tables).WithLanguage(regenLang)
        : MonsterRegenTable.From(tables);

    /// <summary>✅ How each wearable item dresses the tamer, from <c>avatar_us</c> (<c>0x0078ad20</c>).</summary>
    public AvatarTable Avatars { get; } = AvatarTable.From(tables);

    /// <summary>✅ The items of <c>item_info_us</c> with the points of <c>item_equipment_point_us</c> (<c>0x00739320</c>) and <c>Language\Item_Info_US.bin</c> laid over (<c>0x007c6b60</c>).</summary>
    public ItemTable Items { get; } = language.TryGetValue(TableList.LanguageFile("Item_Info"), out var itemLang)
        ? ItemTable.From(tables).WithLanguage(itemLang)
        : ItemTable.From(tables);

    /// <summary>✅ Enabled quest notice panels of <c>pop-upwindow_us</c> (<c>0x007b49f0</c>).</summary>
    public PopUpWindowTable PopUpWindows { get; } = PopUpWindowTable.From(tables);

    /// <summary>✅ Digimon title sprites of <c>digimon_title_us</c> (<c>0x00739c60</c> / <c>0x00a097e0</c>).</summary>
    public DigimonTitleTable DigimonTitles { get; } = DigimonTitleTable.From(tables);

    /// <summary>✅ Skill names of <c>digimon_skill_us</c> with <c>Language\Digimon_Skill_US.bin</c> applied (<c>0x00b58ce0</c>).</summary>
    public DigimonSkillTable Skills { get; } = language.TryGetValue(TableList.LanguageFile("Digimon_Skill"), out var skillLang)
        ? DigimonSkillTable.From(tables).WithLanguage(skillLang)
        : DigimonSkillTable.From(tables);

    /// <summary>✅ Characteristic, added characteristic and exclusive characteristic names and banners (<c>0x00a05b70</c>, <c>0x00a26860</c>).</summary>
    public CharacteristicTable Characteristics { get; } = CharacteristicTable.From(tables, language);

    /// <summary>✅ The battle lines of the monster cards (<c>m_pattern_message</c>, <c>0x00782470</c>).</summary>
    public PatternMessageTable PatternMessages { get; } = PatternMessageTable.From(tables, language);

    /// <summary>✅ Card icons and names of <c>card_info</c> with <c>Language\Card_Info_US.bin</c> applied (<c>0x007506b0</c>, <c>0x009b8ac0</c>).</summary>
    public CardInfoTable Cards { get; } = language.TryGetValue(TableList.LanguageFile("Card_Info"), out var cardLang)
        ? CardInfoTable.From(tables).WithLanguage(cardLang)
        : CardInfoTable.From(tables);

    /// <summary>Raw <c>Language\*_US.bin</c> files by file name. ❓ Only <c>TextAttach</c>, <c>ProhibitedWords</c> and <c>MonsterRegen</c> are applied so far.</summary>
    public IReadOnlyDictionary<string, byte[]> Language { get; } = language;

    public TextAttach Texts { get; } = texts;

    public ProhibitedWords ProhibitedWords { get; } = prohibitedWords;

    /// <summary>The sprites decoded while loading, by pack path; <c>SpriteStore.Adopt</c> takes them.</summary>
    public IReadOnlyDictionary<string, SpriteFile> Sprites { get; } = sprites;

    /// <summary>
    /// Name of a map for the character slots (✅ <c>0x00b395a0</c>): the second column of the <c>Map</c> row whose first
    /// column is the id. ❓ The language file of <c>Map</c> is not applied: its columns carry no ids.
    /// </summary>
    public string MapName(int mapId) => MapRow(mapId) is { Length: >= 2 } row ? row[1] : "";

    /// <summary>
    /// The pack path of a map's file (✅ docs/cliente/mapas.md): column 4 of the <c>Map</c> row is the code (<c>R079</c>) and the
    /// file is <c>map\r079.map</c>. Null when the map has no row or no code.
    /// </summary>
    public string? MapFile(int mapId) => MapRow(mapId) is { Length: >= 5 } row && row[4].Length > 0 ? $"map\\{row[4]}.map" : null;

    /// <summary>
    /// The pack path of a battle map for <paramref name="mapId"/> (✅ v322 <c>0x0078e480</c> / <c>0x00b39340</c>):
    /// column 6 is the battle map count and columns <c>7..7+count-1</c> hold the battle map codes (<c>map\{code}.map</c>).
    /// Falls back to <see cref="MapFile"/> when a map has no dedicated battle maps.
    /// </summary>
    public string? BattleMapFile(int mapId, Random random)
    {
        if (MapRow(mapId) is not { Length: >= 8 } row || !int.TryParse(row[6], out int count) || count <= 0)
            return MapFile(mapId);
        int available = Math.Min(count, row.Length - 7);
        if (available <= 0)
            return MapFile(mapId);
        int index = random.Next(available);
        var code = row[7 + index];
        return code.Length > 0 ? $"map\\{code}.map" : MapFile(mapId);
    }

    /// <summary>
    /// ✅ The four portals of the map's <c>Map</c> row (<c>+0x84</c>, step 0x24; columns 16 + 4·n: destination name, on, x, y), which
    /// the minimap marks (<c>0x00b9b930</c>). A row without those columns has none.
    /// </summary>
    public IReadOnlyList<MapPortalInfo> MapPortals(int mapId)
    {
        if (MapRow(mapId) is not { Length: >= FirstPortalColumn + PortalCount * PortalColumns } row)
            return [];
        var portals = new List<MapPortalInfo>(PortalCount);
        for (int i = 0; i < PortalCount; i++)
        {
            int column = FirstPortalColumn + i * PortalColumns;
            portals.Add(new MapPortalInfo(row[column], Int(row[column + 1]) != 0, Int(row[column + 2]), Int(row[column + 3])));
        }
        return portals;

        // ✅ atoi, as the row parser (0x0078e480) reads the numbers: anything else is 0
        static int Int(string text) => int.TryParse(text, out int value) ? value : 0;
    }

    /// <summary>✅ The portal columns of <c>map_us</c>: 4 portals of 4 columns from column 16.</summary>
    public const int FirstPortalColumn = 16, PortalCount = 4, PortalColumns = 4;

    private string[]? MapRow(int mapId)
    {
        if (!Tables.TryGetValue("map", out var rows))
            return null;
        foreach (var row in rows)
            if (row.Length >= 1 && int.TryParse(row[0], out int id) && id == mapId)
                return row;
        return null;
    }
}

/// <summary>✅ A portal of a <c>Map</c> row: the destination's name (the minimap's tooltip), on, and its cell.</summary>
public sealed record MapPortalInfo(string Name, bool Enabled, int X, int Y);
