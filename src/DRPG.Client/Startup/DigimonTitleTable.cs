using System.Collections.Frozen;

namespace DRPG.Client.Startup;

/// <summary>
/// One row of <c>digimon_title_us</c> (✅ <c>0x00739c60</c> / <c>0x00a097e0</c>): id, name, sprite file in <c>gui\</c>, and fixed
/// frame index (<c>-1</c> for animated).
/// </summary>
public sealed record DigimonTitleInfo(int Id, string Name, string SpriteFile, int FixedFrame);

/// <summary>
/// ✅ <c>Digimon_Title</c> (table group 5, <c>0x00739c60</c> / <c>0x00a097e0</c>): visual title effects drawn above a digimon on hover
/// (<c>0x00a09580</c> / <c>0x00a09200</c>).
/// </summary>
public sealed class DigimonTitleTable
{
    /// <summary>✅ <c>digimon_title_us.dat</c>: 17 columns (0 = id, 1 = name, 14 = sprite file, 15 = fixed frame).</summary>
    public const int Columns = 17;
    public const int SpriteColumn = 14, FixedFrameColumn = 15;

    private readonly FrozenDictionary<int, DigimonTitleInfo> _byId;

    private DigimonTitleTable(FrozenDictionary<int, DigimonTitleInfo> byId) => _byId = byId;

    public static DigimonTitleTable Empty { get; } = new(FrozenDictionary<int, DigimonTitleInfo>.Empty);

    public DigimonTitleInfo? Find(int titleId) => _byId.GetValueOrDefault(titleId);

    /// <summary>Reads <c>Digimon_Title</c>; a missing table is empty.</summary>
    /// <exception cref="InvalidDataException">A row is too short or a number column is not a number.</exception>
    public static DigimonTitleTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables)
    {
        if (!tables.TryGetValue("Digimon_Title", out var rows))
            return Empty;
        var map = new Dictionary<int, DigimonTitleInfo>(rows.Count);
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int line = i + 1;
            if (row.Length < Columns)
                throw new InvalidDataException($"Digimon_Title line {line}: {row.Length} columns, {Columns} needed");
            if (!int.TryParse(row[0], out int id))
                throw new InvalidDataException($"Digimon_Title line {line}: column 0 is not a number");
            if (!int.TryParse(row[FixedFrameColumn], out int fixedFrame))
                throw new InvalidDataException($"Digimon_Title line {line}: column {FixedFrameColumn} is not a number");
            map.TryAdd(id, new DigimonTitleInfo(id, row[1], row[SpriteColumn], fixedFrame));
        }
        return new DigimonTitleTable(map.ToFrozenDictionary());
    }
}
