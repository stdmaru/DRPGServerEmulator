using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Tests;

/// <summary>Item_Info, Item_Equipment_Point and the icon of a record (✅ <c>0x00739f90</c>, <c>0x0073b370</c>, <c>0x00b258c0</c>).</summary>
public sealed class ItemTableTests
{
    private static Dictionary<string, IReadOnlyList<string[]>> Tables(params string[][] rows) => new() { ["Item_Info"] = rows };

    [Fact]
    public void A_row_keeps_its_name_type_description_icon_and_effect()
    {
        var row = TamerInfoWindowTests.Row(41, "Cap", 20, 2, 3);
        (row[4], row[5], row[6], row[28]) = ("first", "", "second", "DEF +3");
        var item = ItemTable.From(Tables(row)).Find(41)!;
        Assert.Equal(("Cap", 20, "first\nsecond\n", 2, 3, "DEF +3", 0), (item.Name, item.Type, item.Description, item.IconGroup, item.IconFrame, item.EffectText, item.EquipmentPoints));
    }

    [Fact]
    public void Points_count_only_for_the_type_of_the_item()
    {
        var table = TamerInfoWindowTests.Items();
        Assert.Equal(12, table.Find(100)!.EquipmentPoints);
        Assert.Equal(7, table.Find(200)!.EquipmentPoints);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(999L)]
    [InlineData(1L + int.MaxValue)]
    public void Id_0_and_unknown_ids_have_no_row(long id) => Assert.Null(TamerInfoWindowTests.Items().Find(id));

    [Fact]
    public void A_short_row_fails_and_a_missing_table_is_empty()
    {
        Assert.Throws<InvalidDataException>(() => ItemTable.From(Tables(["1", "x"])));
        Assert.Equal(0, ItemTable.From(new Dictionary<string, IReadOnlyList<string[]>>()).Count);
    }

    [Fact]
    public void A_repeated_id_keeps_the_first_row_and_short_point_rows_are_skipped()
    {
        var tables = Tables(TamerInfoWindowTests.Row(5, "first", 1, 2, 0), TamerInfoWindowTests.Row(5, "second", 1, 2, 0));
        tables["Item_Equipment_Point"] = [["5"], ["5", "1", "4"]];
        var item = ItemTable.From(tables).Find(5)!;
        Assert.Equal(("first", 4), (item.Name, item.EquipmentPoints));
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("  -7x", -7)]
    [InlineData("+3", 3)]
    [InlineData("", 0)]
    [InlineData("abc", 0)]
    [InlineData("99999999999", int.MaxValue)]
    [InlineData("-99999999999", int.MinValue)]
    public void Numbers_read_like_atoi(string text, int value) => Assert.Equal(value, ItemTable.Atoi(text));

    [Theory]
    [InlineData("Ring +3", 2)]
    [InlineData("Ring +3+", 2)]
    [InlineData("Ring", null)]
    [InlineData("Ring +", null)]
    [InlineData("Ring +0", null)]
    public void The_plus_of_a_name_is_its_count_frame(string name, int? frame) => Assert.Equal(frame, ItemIcons.PlusFrame(name));

    [Theory]
    [InlineData(0x62aU, 3600L, 1)]
    [InlineData(0x62aU, 7200L, 0)]
    [InlineData(0x62aU, 7201L, null)]
    [InlineData(0x62bU, 10800L, 2)]
    [InlineData(0x62cU, 14400L, 5)]
    [InlineData(0x62cU, 0L, null)]
    [InlineData(0x629U, 100L, null)]
    public void Timed_items_change_frame_by_the_time_left(uint id, long left, int? frame) => Assert.Equal(frame, ItemIcons.TimedFrame(id, left));

    private static (FakeRenderer Renderer, Dictionary<string, FakeTexture[]> Sprites, ItemIcons Icons) Icons(params string[][] rows)
    {
        var sprites = new Dictionary<string, FakeTexture[]>();
        IReadOnlyList<ITexture> Load(string path) =>
            sprites.TryGetValue(path, out var frames) ? frames : sprites[path] = [.. Enumerable.Range(0, 10).Select(_ => new FakeTexture(32, 32))];
        return (new FakeRenderer(), sprites, new ItemIcons(ItemTable.From(Tables(rows)), Load));
    }

    [Fact]
    public void A_plain_item_draws_its_frame_and_a_marked_one_blended_at_7()
    {
        var (renderer, sprites, icons) = Icons(TamerInfoWindowTests.Row(41, "Cap", 20, 2, 3));
        icons.Draw(renderer, ItemData.Empty with { ItemId = 41 }, 5, 6, 0, SpriteOptions.Default);
        icons.Draw(renderer, ItemData.Empty with { ItemId = 41, Byte105 = 1 }, 5, 6, 0, SpriteOptions.Default);
        var frame = sprites["Sprite\\ni_001.spr"][3];
        Assert.Equal(2, renderer.Draws.Count);
        Assert.All(renderer.Draws, d => Assert.Same(frame, d.Texture));
        Assert.Equal(ItemIcons.MarkedAlpha, renderer.Draws[1].Alpha);
    }

    [Fact]
    public void A_coded_item_draws_its_colour_icon_and_count_and_the_expired_colour_after_its_time()
    {
        uint id = 30_010_203;                                                    // colour 2, count 3
        var (renderer, sprites, icons) = Icons(TamerInfoWindowTests.Row((int)id, "Shirt", 18, 2, 1));
        icons.Draw(renderer, ItemData.Empty with { ItemId = id, Amount = 2_000 }, 0, 0, 1_000, SpriteOptions.Default);
        icons.Draw(renderer, ItemData.Empty with { ItemId = id, Amount = 500 }, 0, 0, 1_000, SpriteOptions.Default);
        var color = sprites["Sprite\\BuildupColor.spr"];
        var count = sprites["Sprite\\BuildupCount.spr"];
        Assert.Equal([color[1], sprites["Sprite\\ni_001.spr"][1], count[2], color[6], sprites["Sprite\\ni_001.spr"][1], count[2]],
            renderer.Draws.Select(d => d.Texture));
    }

    [Fact]
    public void An_item_of_an_unknown_group_or_frame_draws_nothing()
    {
        var (renderer, _, icons) = Icons(TamerInfoWindowTests.Row(41, "Cap", 20, 50, 3), TamerInfoWindowTests.Row(42, "Hat", 20, 2, 40),
            TamerInfoWindowTests.Row(43, "Hat", 20, 2, -1));
        foreach (uint id in new uint[] { 0, 41, 42, 43, 44 })
        {
            icons.Draw(renderer, ItemData.Empty with { ItemId = id }, 0, 0, 0, SpriteOptions.Default);
            Assert.True(renderer.Draws.Count == 0, $"item {id}");
        }
    }

    [Fact]
    public void A_timed_item_keeps_its_last_frame_once_out_of_the_ranges()
    {
        var (renderer, sprites, icons) = Icons(TamerInfoWindowTests.Row(0x62a, "Timer", 1, 2, 9));
        icons.Draw(renderer, ItemData.Empty with { ItemId = 0x62a, Amount = 1_000 + 3_000 }, 0, 0, 1_000, SpriteOptions.Default);
        icons.Draw(renderer, ItemData.Empty with { ItemId = 0x62a, Amount = 0 }, 0, 0, 1_000, SpriteOptions.Default);
        var frames = sprites["Sprite\\ni_001.spr"];
        Assert.Equal([frames[1], frames[1]], renderer.Draws.Select(d => d.Texture));
    }
}
