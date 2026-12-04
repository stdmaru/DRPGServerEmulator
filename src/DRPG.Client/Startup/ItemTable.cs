namespace DRPG.Client.Startup;

/// <summary>
/// One row of <c>Item_Info</c> (✅ row parser <c>0x00739f90</c>, looked up by id with <c>0x00739b40</c>; docs/cliente/janelas.md#itens).
/// </summary>
/// <param name="Id">✅ Column 0 (<c>+0</c>); 0 rows are skipped.</param>
/// <param name="Name">✅ Column 1 (<c>+4</c>).</param>
/// <param name="Type">✅ Column 2 (<c>+0x1c</c>): the slot kind (23 earring, 37 D-ark card, 40 wings…).</param>
/// <param name="Description">✅ Columns 4..12 (<c>+0x24</c>): the non-empty lines, each followed by <c>\n</c>.</param>
/// <param name="IconGroup">✅ Column 13 (<c>+0x3c</c>): the icon sprite (<see cref="Ui.ItemIcons"/>).</param>
/// <param name="IconFrame">✅ Column 14 (<c>+0x40</c>): the icon's frame.</param>
/// <param name="EffectText">✅ Column 28 (<c>+0x70</c>), e.g. "ATK +24".</param>
/// <param name="EquipmentPoints">✅ <c>+0x90</c>, from <c>Item_Equipment_Point</c> (<c>0x0073b370</c>); 0 without a row.</param>
/// <param name="Columns">Every column as read, for the fields still ❓.</param>
public sealed record ItemInfo(int Id, string Name, int Type, string Description, int IconGroup, int IconFrame, string EffectText,
    int EquipmentPoints, IReadOnlyList<string> Columns);

/// <summary>✅ <c>Item_Info</c> and <c>Item_Equipment_Point</c> (table group 6, loaded by <c>0x00739320</c>).</summary>
public sealed class ItemTable
{
    /// <summary>✅ 33 columns in v322; the parser reads them all.</summary>
    public const int Columns = 33;

    private const int DescriptionFirst = 4, DescriptionLines = 9;

    private readonly Dictionary<int, ItemInfo> _items;

    private ItemTable(Dictionary<int, ItemInfo> items) => _items = items;

    public static ItemTable Empty { get; } = new([]);

    public int Count => _items.Count;

    /// <summary>✅ <c>0x00739b40</c>: the row of an item, null when the table has none (the icon and the tooltip then draw nothing).</summary>
    public ItemInfo? Find(long id) => id is > 0 and <= int.MaxValue ? _items.GetValueOrDefault((int)id) : null;

    /// <summary>
    /// Reads <c>Item_Info</c> and adds the points of <c>Item_Equipment_Point</c> (item id, type, points), kept when the item has that type
    /// (✅ the original looks the id up in the map of that type). A missing table is empty; ❓ a repeated id keeps the first row.
    /// </summary>
    /// <exception cref="InvalidDataException">A row has fewer than <see cref="Columns"/> columns.</exception>
    public static ItemTable From(IReadOnlyDictionary<string, IReadOnlyList<string[]>> tables)
    {
        if (!tables.TryGetValue("Item_Info", out var rows))
            return Empty;
        var points = new Dictionary<(int Id, int Type), int>();
        if (tables.TryGetValue("Item_Equipment_Point", out var pointRows))
        {
            foreach (var row in pointRows)
            {
                if (row.Length >= 3)
                    points.TryAdd((Atoi(row[0]), Atoi(row[1])), Atoi(row[2]));
            }
        }
        var items = new Dictionary<int, ItemInfo>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row.Length < Columns)
                throw new InvalidDataException($"Item_Info line {i + 1}: {row.Length} columns, {Columns} needed");
            int id = Atoi(row[0]);
            if (id == 0)
                continue;
            int type = Atoi(row[2]);
            var description = string.Concat(row.Skip(DescriptionFirst).Take(DescriptionLines).Where(line => line.Length > 0).Select(line => line + "\n"));
            items.TryAdd(id, new ItemInfo(id, row[1], type, description, Atoi(row[13]), Atoi(row[14]), row[28],
                points.GetValueOrDefault((id, type)), row));
        }
        return new ItemTable(items);
    }

    /// <summary>❓ The number columns read like <c>atoi</c>: leading spaces, a sign, the leading digits; anything else is 0.</summary>
    internal static int Atoi(string text)
    {
        int i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
            i++;
        bool negative = false;
        if (i < text.Length && text[i] is '+' or '-')
            negative = text[i++] == '-';
        long value = 0;
        while (i < text.Length && text[i] is >= '0' and <= '9')
        {
            value = value * 10 + (text[i++] - '0');
            if (value > int.MaxValue)
                return negative ? int.MinValue : int.MaxValue;
        }
        return (int)(negative ? -value : value);
    }
}
