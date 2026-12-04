namespace DRPG.Client.Startup;

/// <summary>
/// One row of <c>avatar_us</c> (✅ parser <c>0x0078ad20</c>, looked up by type and item id with <c>0x0078ac80</c>).
/// </summary>
/// <param name="ItemId">✅ Column 1: the item the row dresses.</param>
/// <param name="Type">✅ Column 2 (<c>+0x08</c>): 15 socks, 16 shoes, 17 pants, 18 gloves, 19 shirt, 20 jacket, 21 hat, 28 costume.</param>
/// <param name="Visible">✅ Column 5 (<c>+0x28</c>): 0 draws the tamer's default piece instead (a costume: the body and its clothes).</param>
/// <param name="PerTamer">✅ Column 6 (<c>+0x29</c>): <see cref="Sprite"/> is a <c>printf</c> format of the tamer id (<c>a_22_%0.2d_19</c>).</param>
/// <param name="KeepsBareHands">✅ Column 7 (<c>+0x2a</c>) of gloves: 0 also draws the tamer's bare hands under the glove.</param>
/// <param name="Sprite">✅ Column 8 (<c>+0x2c</c>): the file <c>Sprite\&lt;name&gt;.spr</c> (<c>0x00b229e0</c>).</param>
/// <param name="Mode">✅ Column 9 (<c>+0x44</c>): how the piece is drawn (shoes 1 in front, 2 without socks; gloves ≠ 0 by an effect; costumes 5, 6, 9, 10).</param>
/// <param name="AltSprite">✅ Column 11 (<c>+0x4c</c>): the overlay a mode-5 costume draws over itself (<c>0x00b22b90</c>), a format of the tamer id;
/// the hand sprite of gloves with an effect (<c>0x00b22e90</c>, <c>&lt;name&gt;.spr</c> with its folder).</param>
/// <param name="Effect1">✅ Column 12 (<c>+0x64</c>): the first glow of gloves with an effect.</param>
/// <param name="Effect2">✅ Column 13 (<c>+0x7c</c>): the second glow of gloves with an effect.</param>
public sealed record AvatarRow(int ItemId, int Type, bool Visible, bool PerTamer, bool KeepsBareHands, string Sprite, int Mode, string AltSprite,
    string Effect1 = "0", string Effect2 = "0");

/// <summary>✅ <c>Avatar</c> (table group 16, <c>avatar_us.dat</c>): how each wearable item dresses the tamer (<c>0x0099fb90</c>).</summary>
public sealed class AvatarTable
{
    /// <summary>✅ 14 columns in v322; the draw reads up to column 11.</summary>
    public const int Columns = 12;

    public const int Socks = 15, Shoes = 16, Pants = 17, Gloves = 18, Shirt = 19, Jacket = 20, Hat = 21, Costume = 28;

    private readonly Dictionary<(int Type, int ItemId), AvatarRow> _rows;

    private AvatarTable(Dictionary<(int, int), AvatarRow> rows) => _rows = rows;

    public static AvatarTable Empty { get; } = new([]);

    public int Count => _rows.Count;

    /// <summary>✅ <c>0x0078ac80</c>: the row of an item of a type, null when the table has none (the original then draws nothing).</summary>
    public AvatarRow? Find(int type, int itemId) => _rows.GetValueOrDefault((type, itemId));

    /// <summary>Reads <c>Avatar</c>; a missing table is empty. ❓ The first row of a repeated (type, item) is kept (v322 has none).</summary>
    /// <exception cref="InvalidDataException">A row is too short or a number column is not a number.</exception>
    public static AvatarTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables)
    {
        if (!tables.TryGetValue("Avatar", out var rows))
            return Empty;
        var parsed = new Dictionary<(int, int), AvatarRow>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int line = i + 1;
            if (row.Length < Columns)
                throw new InvalidDataException($"Avatar line {line}: {row.Length} columns, {Columns} needed");
            var avatar = new AvatarRow(
                Number(row, 1, line),
                Number(row, 2, line),
                (byte)Number(row, 5, line) != 0,
                (byte)Number(row, 6, line) != 0,
                (byte)Number(row, 7, line) == 0,
                row[8],
                Number(row, 9, line),
                row[11],
                row.Length > 12 ? row[12] : "0",
                row.Length > 13 ? row[13] : "0");
            parsed.TryAdd((avatar.Type, avatar.ItemId), avatar);
        }
        return new AvatarTable(parsed);
    }

    private static int Number(string[] row, int column, int line)
    {
        if (!int.TryParse(row[column], out int value))
            throw new InvalidDataException($"Avatar line {line}: column {column} is not a number");
        return value;
    }
}
