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
    int EquipmentPoints, IReadOnlyList<string> Columns)
{
    /// <summary>✅ Column 3 (<c>+0x20</c>): the piece of text <c>0x10d6</c> ("†Normal†Rare†Unique…") the tooltip prints.</summary>
    public int Rarity => Number(3);

    /// <summary>✅ Column 17 (<c>+0x4c</c>): the shop price.</summary>
    public int Price => Number(17);

    /// <summary>✅ Column 19 (<c>+0x54</c>): the leader digimon's level <c>0x00b2a130</c> asks for (<c>0xac0</c>).</summary>
    public int RequiredLeaderLevel => Number(19);

    /// <summary>✅ Column 20 (<c>+0x58</c>): "Tamer Level %d or higher".</summary>
    public int RequiredLevel => Number(20);

    /// <summary>✅ Column 21 (<c>+0x5c</c>): the tamer class + 10 the tooltip names from text <c>0x10d1</c>.</summary>
    public int RequiredClass => Number(21);

    /// <summary>✅ Column 23 (<c>+0x64</c>): ≠ 0 can be exchanged (the tooltip's "O", otherwise "X").</summary>
    public bool Exchangeable => Number(23) != 0;

    /// <summary>✅ Column 24 (<c>+0x65</c>): ≠ 0 can go to the depository.</summary>
    public bool Depositable => Number(24) != 0;

    /// <summary>✅ Column 26 (<c>+0x68</c>): the stack the tooltip prints as "n/max" (1 from 1000 up, the timed items' seconds).</summary>
    public int MaxStack => Number(26);

    /// <summary>✅ Column 31 (<c>+0x8d</c>): ≠ 0 always prints "1/max".</summary>
    public bool CountsAsOne => Number(31) != 0;

    private int Number(int column) => column < Columns.Count ? ItemTable.Atoi(Columns[column]) : 0;
}

/// <summary>✅ <c>Item_Info</c> and <c>Item_Equipment_Point</c> (table group 6, loaded by <c>0x00739320</c>).</summary>
public sealed class ItemTable
{
    /// <summary>✅ 33 columns in v322; the parser reads them all.</summary>
    public const int Columns = 33;

    private const int DescriptionFirst = 4, DescriptionLines = 9;

    private readonly Dictionary<int, ItemInfo> _items;

    private ItemTable(Dictionary<int, ItemInfo> items) => _items = items;

    /// <summary>
    /// ✅ <c>Language\Item_Info_US.bin</c> (<c>0x007c6b60</c> → <c>0x007ca560</c>): <c>id|name|type|9 description lines|effect</c>, lines
    /// split at CR, laid over the row of that id and type: the English name, description (non-empty lines, each followed by
    /// <c>\n</c>) and effect text. ❓ An empty field replaces too.
    /// </summary>
    public ItemTable WithLanguage(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(System.Text.Encoding.UTF8.Preamble))
            data = data[System.Text.Encoding.UTF8.Preamble.Length..];
        var items = new Dictionary<int, ItemInfo>(_items);
        foreach (var line in System.Text.Encoding.UTF8.GetString(data).Split('\r'))
        {
            var parts = line.TrimStart('\n').Split('|');
            if (parts.Length < 3 + DescriptionLines + 1)
                continue;
            int id = Atoi(parts[0]);
            if (!items.TryGetValue(id, out var info) || info.Type != Atoi(parts[2]))
                continue;
            var description = string.Concat(parts.Skip(3).Take(DescriptionLines).Where(l => l.Length > 0).Select(l => l + "\n"));
            items[id] = info with { Name = parts[1], Description = description, EffectText = parts[3 + DescriptionLines] };
        }
        return new ItemTable(items);
    }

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
