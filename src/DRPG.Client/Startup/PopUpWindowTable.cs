namespace DRPG.Client.Startup;

/// <summary>
/// One enabled row of <c>pop-upwindow_us</c> (✅ <c>CTableClass_QuestDialog</c>, <c>0x007b49f0</c>,
/// docs/cliente/cena-jogo.md#tabelas-usadas-pelo-minimapa-e-pelos-painéis).
/// </summary>
public sealed record PopUpWindowRow(int ItemId, int NpcId, int DialogId, int IconFrame, int TargetX, int TargetY, string Title, string Location);

/// <summary>
/// ✅ <c>Pop-UpWindow</c> (table group 21, <c>0x007b49f0</c>): quest notice panels shown on the lower-left of the field
/// (<c>CWindow_QuestNotice</c>, window <c>0x17B</c>) for each enabled row whose <see cref="PopUpWindowRow.ItemId"/> is in the
/// player's inventory.
/// </summary>
public sealed class PopUpWindowTable
{
    /// <summary>✅ <c>0x007b49f0</c>: 9 columns (item, npc, dialog, icon, x, y, title, location, enabled).</summary>
    public const int Columns = 9;

    private readonly PopUpWindowRow[] _rows;

    private PopUpWindowTable(PopUpWindowRow[] rows) => _rows = rows;

    public static PopUpWindowTable Empty { get; } = new([]);

    public IReadOnlyList<PopUpWindowRow> Rows => _rows;

    /// <summary>Reads the enabled rows (col 8 == 1) of <c>Pop-UpWindow</c> in file order; a missing table is empty.</summary>
    /// <exception cref="InvalidDataException">A row is too short or a number column is not a number.</exception>
    public static PopUpWindowTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables)
    {
        if (!tables.TryGetValue("Pop-UpWindow", out var rows))
            return Empty;
        var parsed = new List<PopUpWindowRow>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int line = i + 1;
            if (row.Length < Columns)
                throw new InvalidDataException($"Pop-UpWindow line {line}: {row.Length} columns, {Columns} needed");
            if (Number(row, 8, line) != 1)
                continue;
            parsed.Add(new PopUpWindowRow(
                Number(row, 0, line),
                Number(row, 1, line),
                Number(row, 2, line),
                Number(row, 3, line),
                Number(row, 4, line),
                Number(row, 5, line),
                row[6],
                row[7]));
        }
        return new PopUpWindowTable(parsed.ToArray());
    }

    private static int Number(string[] row, int column, int line)
    {
        if (!int.TryParse(row[column], out int value))
            throw new InvalidDataException($"Pop-UpWindow line {line}: column {column} is not a number");
        return value;
    }
}
