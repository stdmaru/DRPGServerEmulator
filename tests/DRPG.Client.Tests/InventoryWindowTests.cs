using DRPG.Client.Features.Inventory;
using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>Inventory, window 4 (✅ <c>0x00b11ee0</c>, frame <c>0x00b12db0</c>; docs/cliente/janelas.md#inventário-janela-4).</summary>
public sealed class InventoryWindowTests : IDisposable
{
    private readonly RecordingFont _font = new();
    private readonly SceneFixture _fixture;
    private readonly UiSprites _ui;
    private CharacterDataPacket? _character;
    private InventoryBags? _bags;
    private readonly InventoryWindow _window;
    private readonly ItemCursor _cursor;
    private readonly List<MoveItemRequest> _sent = [];
    private readonly List<SortBagRequest> _sorts = [];
    private readonly List<MoveCardRequest> _cardsSent = [];
    private readonly List<int> _played = [];
    private readonly List<string> _said = [];

    internal static TextAttach Texts()
    {
        var texts = new TextAttach();
        texts.AddLanguageFile(System.Text.Encoding.UTF8.GetBytes(
            "1432|Bag Auto-Sort\r1440|BITs : %s\r1441|LADDER POINT : %s\r1442|Medal : %s\r1443|Coin : %s\r" +
            "4407|EQPT. Points : %d\r4310|†Normal†Rare†Unique\r2710|Remaining Time (%s)\r2711|%d day. %d hr. %d min. %d sec.\r" +
            "2712|Material Item\r4305|†Rookie Tamer†Bronze Tamer\r2713|Tamer Level %d or higher\r"));
        return texts;
    }

    /// <summary>Item 100 "Cap" (group 2 frame 1, rare, stack 99, level 3, Rookie Tamer); 300 a type 5 material; 400 timed.</summary>
    internal static ItemTable Items()
    {
        var cap = TamerInfoWindowTests.Row(100, "Cap", 20, 2, 1);
        (cap[3], cap[4], cap[20], cap[21], cap[23], cap[26], cap[28]) = ("2", "A warm cap.", "3", "11", "1", "99", "DEF +3 / HP +10");
        var stone = TamerInfoWindowTests.Row(300, "Stone", 5, 2, 0);
        stone[26] = "99";
        var ticket = TamerInfoWindowTests.Row(400, "Ticket", 1, 2, 0);
        ticket[26] = "87400";
        return ItemTable.From(new Dictionary<string, IReadOnlyList<string[]>> { ["Item_Info"] = [cap, stone, ticket] });
    }

    internal static CardInfoTable Cards()
    {
        var row = Enumerable.Repeat("", 30).ToArray();
        (row[0], row[1], row[11]) = ("74", "Agumon", "2");
        return CardInfoTable.From(new Dictionary<string, IReadOnlyList<string[]>> { ["card_info"] = [row] });
    }

    public InventoryWindowTests()
    {
        _fixture = new SceneFixture(font: _font);
        GameSceneSounds.Register(_fixture.Sounds);
        _ui = new UiSprites(_fixture.Game);
        var tooltips = new Tooltips(_ui.Load(Tooltips.PanelSprite), new MessageBox(_ui.Load("gui\\dr2_in_000_003.spr"), _fixture.Game.Text), _fixture.Game.Text);
        var items = Items();
        var icons = new ItemIcons(items, _ui.Load);
        var texts = Texts();
        _cursor = new ItemCursor(() => _bags, () => _character, _fixture.Windows, texts, () => false, () => 1_000, _played.Add,
            (text, _, _, _) => _said.Add(text), _sent.Add, () => { }, items, Cards(), _cardsSent.Add);
        _window = new InventoryWindow(_fixture.Game, _ui, _fixture.Windows, tooltips, new ItemTooltip(_fixture.Game, _ui, items, icons, texts),
            icons, Cards(), texts, () => _character, () => _bags, () => 1_000, _cursor,
            new BagSorter(_fixture.Windows, texts, (text, _, _, _) => _said.Add(text), _sorts.Add));
        _fixture.Windows.Register(_window);
    }

    private static CharacterDataPacket Tamer() =>
        ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]) with
        {
            Bits = 1_234_567, LadderPoints = 1000, Medals = 3, Coins = 12345,
        };

    private static InventoryBags Bags(Action<ItemData[]>? items = null, Action<CardData[]>? cards = null)
    {
        var itemBag = Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray();
        var cardBag = Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray();
        items?.Invoke(itemBag);
        cards?.Invoke(cardBag);
        return new InventoryBags(cardBag, itemBag);
    }

    private void Open()
    {
        _character ??= Tamer();
        _bags ??= Bags();
        _fixture.Windows.Open(InventoryWindow.WindowId);
    }

    private void Frame(int x = 0, int y = 0, ulong ms = 0)
    {
        var mouse = _fixture.Game.Mouse;
        mouse.Move(x, y);
        _fixture.Renderer.Draws.Clear();
        _fixture.Windows.Frame(_fixture.Renderer, mouse, ms);
        mouse.EndFrame();
    }

    private void Click(int x, int y, ulong ms = 0)
    {
        var mouse = _fixture.Game.Mouse;
        mouse.Move(x, y);
        _fixture.Windows.Frame(_fixture.Renderer, mouse, ms);
        mouse.EndFrame();
        mouse.Press(x, y);
        _fixture.Windows.Frame(_fixture.Renderer, mouse, ms);
        mouse.EndFrame();
        mouse.Release(x, y);
        _fixture.Renderer.Draws.Clear();
        _fixture.Windows.Frame(_fixture.Renderer, mouse, ms);
        mouse.EndFrame();
    }

    private List<(string Text, int X, int Y)> Lines() =>
        [.. _fixture.Renderer.Draws.Where(d => d.Texture.Label is not null).Select(d => (d.Texture.Label!, d.X, d.Y))];

    private int WX => _window.X;

    private int WY => _window.Y;

    [Fact]
    public void It_sits_with_its_bottom_right_corner_at_670_480_and_is_dragged_by_its_background()
    {
        Assert.Equal((670 - 260, 480 - 340, 260, 340), (_window.X, _window.Y, _window.Width, _window.Height));
        Assert.True(_window.Movable);
    }

    [Fact]
    public void It_opens_on_the_item_bag_and_the_tabs_switch_the_page_and_their_frames()
    {
        Open();
        Frame();
        Assert.Equal(InventoryWindow.ItemPage, _window.Page);
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_005_002")[3]) && (d.X, d.Y) == (WX + 0x8a, WY + 0x1d));
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_005_001")[0]) && (d.X, d.Y) == (WX + 0xe, WY + 0x1d));
        Click(WX + 0xe + 2, WY + 0x1d + 2);
        Assert.Equal(InventoryWindow.CardPage, _window.Page);
        Frame();
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_005_001")[3]));
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_005_002")[0]));
        _window.Close();
        Open();
        Assert.Equal(InventoryWindow.CardPage, _window.Page);                 // the page stays across opening
    }

    [Fact]
    public void Bits_and_ladder_points_are_right_aligned_and_medals_and_coins_sit_by_their_icons()
    {
        Open();
        Frame();
        var lines = Lines();
        string bits = "BITs : 1,234,567", ladder = "LADDER POINT : 1,000";
        Assert.Contains((bits, WX + 0xfe - bits.Length * 6, WY + 0xcf), lines);
        Assert.Contains((ladder, WX + 0xfe - ladder.Length * 6, WY + 0xed), lines);
        Assert.Contains(("Medal : 3", WX + 0xb8, WY + 0xfe), lines);
        Assert.Contains(("Coin : 12,345", WX + 0x54, WY + 0xfe), lines);
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Load("Sprite\\ni_010.spr")[0]) && (d.X, d.Y) == (WX + 0xa0, WY + 0xf9));
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Load("Sprite\\ni_011.spr")[0]) && (d.X, d.Y) == (WX + 0x3c, WY + 0xf9));
    }

    [Theory]
    [InlineData("1234567", "1,234,567")]
    [InlineData("123", "123")]
    [InlineData("1234", "1,234")]
    [InlineData("-1234", "-1,234")]
    [InlineData("-123", "-,123")]
    [InlineData("", "")]
    public void Numbers_are_grouped_by_thousands_the_way_the_original_does(string digits, string grouped) =>
        Assert.Equal(grouped, InventoryWindow.Grouped(digits));

    [Fact]
    public void Items_draw_their_icons_and_counts_in_the_six_by_four_grid()
    {
        _bags = Bags(items =>
        {
            items[7] = ItemData.Empty with { Uid = 1, ItemId = 100, Amount = 5, Stack = 10 };
            items[23] = ItemData.Empty with { Uid = 2, ItemId = 400, Amount = 90_000, Stack = 87_400 };
            items[0] = ItemData.Empty with { Uid = 3, ItemId = 100, Amount = 1, Stack = 1 };
        });
        Open();
        Frame();
        var icon = _ui.Load("Sprite\\ni_001.spr")[1];
        int x7 = WX + 63, y7 = WY + 0x3c + 0x22;
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, icon) && (d.X, d.Y) == (x7, y7));
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, icon) && (d.X, d.Y) == (WX + 24, WY + 0x3c));
        var lines = Lines();
        Assert.Contains(("5", x7 + 0x1f - 6, y7), lines);
        Assert.Contains(("T", WX + 0xdb + 0x1f - 6, WY + 0x3c + 3 * 0x22), lines);
    }

    [Fact]
    public void A_stack_of_one_shows_no_count()
    {
        _bags = Bags(items => items[0] = ItemData.Empty with { Uid = 3, ItemId = 100, Amount = 1, Stack = 1 });
        Open();
        Frame();
        Assert.DoesNotContain(Lines(), l => l.Y == WY + 0x3c);
    }

    [Fact]
    public void The_item_under_the_mouse_shows_its_tooltip_above_the_slot()
    {
        _bags = Bags(items => items[7] = ItemData.Empty with { Uid = 1, ItemId = 100, Amount = 5, Stack = 10 });
        Open();
        int x7 = WX + 63, y7 = WY + 0x3c + 0x22;
        Frame(x7 + 5, y7 + 5);
        Frame(x7 + 5, y7 + 5);
        // ✅ the slot's corner + (0x20, −4), 0x13 left, raised by 0x104 when it fits, 9 lower
        int px = x7 + 0x20 - 0x13, py = (y7 - 4 - 0x104 >= 0 ? y7 - 4 - 0x104 : y7 - 4) + 9;
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_007_015")[0]) && (d.X, d.Y) == (px, py));
        var lines = Lines();
        Assert.Contains(("Cap", px + (0xfa - 18) / 2, py + 0xb), lines);
        Assert.Contains(("5/99 (Rare)", px + 0x3d, py + 0x2f), lines);
        Assert.Contains(("Rookie Tamer", px + 0x2b, py + 0x93), lines);
        Assert.Contains(("Tamer Level 3 or higher", px + 0x2b, py + 0xa4), lines);
        Assert.Contains(("DEF +3", px - 7, py + 0x64 + 0x71), lines);
        Assert.Contains(("HP +10", px - 7, py + 0x64 + 0xe + 0x71), lines);
        Assert.Contains(("A warm cap.", px + 9, py + 0x64 + 2 * 0xe + 0x76), lines);
        Assert.Contains(("O", px + 0x5b, py + 0x65), lines);
        Assert.Contains(("X", px + 0x5b + 0x72, py + 0x65), lines);
    }

    [Fact]
    public void A_window_above_hides_the_tooltip()
    {
        _bags = Bags(items => items[7] = ItemData.Empty with { Uid = 1, ItemId = 100, Amount = 5, Stack = 10 });
        Open();
        var cover = new CoverWindow(WX + 63 + 30, WY + 0x3c + 0x22 + 30);
        _fixture.Windows.Register(cover);
        _fixture.Windows.Open(cover.Id);
        int x7 = WX + 63, y7 = WY + 0x3c + 0x22;
        Frame(x7 + 5, y7 + 5);
        Frame(x7 + 5, y7 + 5);
        Assert.DoesNotContain(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_007_015")[0]));
        cover.Close();
        Frame(x7 + 5, y7 + 5);
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_007_015")[0]));
    }

    [Fact]
    public void The_card_bag_and_the_card_slots_draw_card_icons_by_card_info()
    {
        _character = Tamer() with { CardSlots = [.. Enumerable.Range(0, CharacterDataPacket.CardSlotCount).Select(i => i == 1 ? CardOf(74, 3, 2) : CardData.Empty)] };
        _bags = Bags(cards: cards => { cards[2] = CardOf(74, 1, 1); cards[3] = CardOf(999, 1, 1); });
        Open();
        Click(WX + 0xe + 2, WY + 0x1d + 2);
        Frame();
        var icon = _ui.Load("Sprite\\nc_001.spr")[2];
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, icon) && (d.X, d.Y) == (WX + 102, WY + 0x3c));
        Assert.Contains(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, icon) && (d.X, d.Y) == (WX + 0x10 + 0x27, WY + 0x128));
        Assert.Equal(2, _fixture.Renderer.Draws.Count(d => _ui.Load("Sprite\\nc_001.spr").Contains(d.Texture)));
        Assert.Contains(("3", WX + 0x10 + 0x27 + 0x1e - 6, WY + 0x128 + 2), Lines());
    }

    private static CardData CardOf(uint id, ushort amount, uint stack) => CardData.Empty with { Uid = 1, CardId = id, Amount = amount, Stack = stack };

    [Fact]
    public void The_sort_button_sorts_the_page_and_then_draws_frame_3_for_a_second()
    {
        Open();
        int x = WX + 0xe1 + 3, y = WY + 5 + 3;
        Frame(x, y);
        Frame(x, y);
        Assert.Contains(("Bag Auto-Sort", x, y - 10), Lines());
        Click(x, y, ms: 5_000);
        Assert.Equal([new SortBagRequest(SortBagRequest.ItemBag)], _sorts);   // ✅ 0x00ae3820: the item tab is shown

        // ✅ 0x00b12db0: within the second the button draws frame 3 (0x009b71e0(3)) and reads no mouse
        Frame(x, y, ms: 5_500);
        var button = _ui.Gui("Inven_Arrangement_Btn");
        var drawn = Assert.Single(_fixture.Renderer.Draws, d => button.Contains(d.Texture));
        Assert.Same(button[InventoryWindow.SortWaitFrame], drawn.Texture);
        Assert.Equal((WX + 0xe1, WY + 5), (drawn.X, drawn.Y));
        Assert.DoesNotContain(("Bag Auto-Sort", x, y - 10), Lines());

        Frame(x, y, ms: 6_001);
        Assert.Contains(("Bag Auto-Sort", x, y - 10), Lines());
    }

    [Fact]
    public void On_the_card_tab_the_sort_asks_for_the_card_bag()
    {
        Open();
        Click(WX + 0xe + 2, WY + 0x1d + 2);                               // the card tab
        int x = WX + 0xe1 + 3, y = WY + 5 + 3;
        Frame(x, y);
        Click(x, y, ms: 5_000);
        Assert.Equal([new SortBagRequest(SortBagRequest.CardBag)], _sorts);
    }

    [Fact]
    public void The_close_button_closes_it_without_a_sound()
    {
        Open();
        int sounds = _fixture.EffectsPlayed;
        Click(WX + 0xf9 + 2, WY + 6 + 2);
        Assert.False(_window.Visible);
        Assert.Equal(sounds, _fixture.EffectsPlayed);
    }

    [Fact]
    public void Without_a_character_or_bags_it_draws_zeros_and_empty_slots()
    {
        _fixture.Windows.Open(InventoryWindow.WindowId);
        Frame();
        Assert.Contains(Lines(), l => l.Text == "BITs : 0");
        Assert.Contains(Lines(), l => l.Text == "Coin : 0");
        Click(WX + 0xe + 2, WY + 0x1d + 2);
        Frame();
    }

    [Fact]
    public void A_click_picks_an_item_up_and_a_press_on_another_slot_puts_it_down()
    {
        _bags = Bags(items => items[0] = ItemCursorTests.Item(5, 100));
        Open();
        int y = _window.Y + 0x3c + 5;
        Click(_window.X + 24 + 5, y);
        Assert.True(_cursor.Holding);
        Assert.Same(ItemData.Empty, _bags.Items[0]);
        Assert.Empty(_sent);

        var mouse = _fixture.Game.Mouse;
        int x = _window.X + 63 + 5;
        Frame(x, y);
        mouse.Press(x, y);
        _fixture.Windows.Frame(_fixture.Renderer, mouse, 0);
        mouse.EndFrame();
        Assert.Equal(new ItemMoveRoute(3, 3, 0, 0, 0, 1), Assert.Single(_sent).Route);
    }

    [Fact]
    public void The_right_button_sends_the_held_item_back()
    {
        _bags = Bags(items => items[2] = ItemCursorTests.Item(5, 100));
        Open();
        int x = _window.X + 102 + 5, y = _window.Y + 0x3c + 5;
        Click(x, y);
        Assert.True(_cursor.Holding);
        var mouse = _fixture.Game.Mouse;
        mouse.Handle(new DRPG.Engine.Platform.RightButtonEvent(true), 0);
        Frame(x, y);
        Assert.False(_cursor.Holding);
        Assert.Equal(5u, _bags.Items[2].Uid);
        Assert.False(mouse.RightDown);                                       // ✅ +0x251 used
    }

    [Fact]
    public void The_right_button_on_an_item_equips_it()
    {
        _character = Tamer() with { Level = 10, TamerClass = 1 };
        _bags = Bags(items => items[2] = ItemCursorTests.Item(5, 100));
        Open();
        int x = _window.X + 102 + 5, y = _window.Y + 0x3c + 5;
        Frame(x, y);
        var mouse = _fixture.Game.Mouse;
        mouse.Handle(new DRPG.Engine.Platform.RightButtonEvent(true), 0);
        Frame(x, y);

        // ✅ 0x00b2a130: the cap (type 20) goes to place 0x13 and the cursor does not draw it
        Assert.Equal(new ItemMoveRoute(3, 0x13, 0, 2, 0, 0), Assert.Single(_sent).Route);
        Assert.False(_cursor.Shown);
        Assert.True(_cursor.Waiting);
    }

    public void Dispose() => _fixture.Dispose();

    private sealed class CoverWindow : GameWindow
    {
        public CoverWindow(int x, int y) : base(0x777) => (X, Y, Width, Height) = (x, y, 50, 50);

        public override void Frame(IRenderer renderer, MouseState mouse, ulong nowMs)
        {
        }
    }
}

/// <summary>The item tooltip on its own (✅ <c>0x00b266b0</c>) and <c>Language\Item_Info_US.bin</c>.</summary>
public sealed class ItemTooltipTests : IDisposable
{
    private readonly RecordingFont _font = new();
    private readonly SceneFixture _fixture;
    private readonly UiSprites _ui;
    private readonly ItemTooltip _tooltip;

    public ItemTooltipTests()
    {
        _fixture = new SceneFixture(font: _font);
        _ui = new UiSprites(_fixture.Game);
        var items = InventoryWindowTests.Items();
        _tooltip = new ItemTooltip(_fixture.Game, _ui, items, new ItemIcons(items, _ui.Load), InventoryWindowTests.Texts());
    }

    private List<(string Text, int X, int Y)> Lines() =>
        [.. _fixture.Renderer.Draws.Where(d => d.Texture.Label is not null).Select(d => (d.Texture.Label!, d.X, d.Y))];

    [Theory]
    [InlineData(0L, "0 day. 0 hr. 0 min. 0 sec.")]
    [InlineData(90_061L, "1 day. 1 hr. 1 min. 1 sec.")]
    [InlineData(86_399L, "0 day. 23 hr. 59 min. 59 sec.")]
    public void The_time_left_reads_in_days_hours_minutes_and_seconds(long seconds, string text) =>
        Assert.Equal(text, ItemTooltip.TimeLeft("%d day. %d hr. %d min. %d sec.", seconds));

    [Fact]
    public void A_timed_item_prints_its_rarity_and_the_time_left_never_below_zero()
    {
        _tooltip.Draw(_fixture.Renderer, ItemData.Empty with { Uid = 1, ItemId = 400, Amount = 1_000 + 3_661, Stack = 87_400 }, 400, 400, 1_000);
        Assert.Contains(Lines(), l => l.Text == "Remaining Time ()");
        Assert.Contains(Lines(), l => l.Text == "0 day. 1 hr. 1 min. 1 sec.");
        _fixture.Renderer.Draws.Clear();
        _tooltip.Draw(_fixture.Renderer, ItemData.Empty with { Uid = 1, ItemId = 400, Amount = 5, Stack = 87_400 }, 400, 400, 1_000);
        Assert.Contains(Lines(), l => l.Text == "0 day. 0 hr. 0 min. 0 sec.");
    }

    [Fact]
    public void A_material_prints_material_item_and_no_conditions()
    {
        _tooltip.Draw(_fixture.Renderer, ItemData.Empty with { Uid = 1, ItemId = 300, Amount = 7, Stack = 7 }, 400, 400, 0);
        Assert.Contains(Lines(), l => l.Text == "Material Item");
        Assert.Contains(Lines(), l => l.Text == "7/99 ()");
        Assert.DoesNotContain(Lines(), l => l.Text.StartsWith("Tamer Level"));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(12345u)]
    public void An_empty_record_or_an_unknown_id_draws_nothing(uint id)
    {
        _tooltip.Draw(_fixture.Renderer, ItemData.Empty with { Uid = 1, ItemId = id }, 400, 400, 0);
        Assert.Empty(_fixture.Renderer.Draws);
    }

    [Fact]
    public void Near_the_right_edge_and_the_top_it_moves_inside()
    {
        _tooltip.Draw(_fixture.Renderer, ItemData.Empty with { Uid = 1, ItemId = 100, Amount = 1, Stack = 1 }, 700, 100, 0);
        var panel = Assert.Single(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_007_015")[0]));
        Assert.Equal((700 + 5 - 250 - 0x13, 100 + 9), (panel.X, panel.Y));
    }

    [Fact]
    public void Listed_ids_and_flagged_rows_count_as_one()
    {
        Assert.Contains(2000147, ItemTooltip.CountedAsOne);
        Assert.Contains(479, ItemTooltip.CountedAsOne);
        Assert.DoesNotContain(491, ItemTooltip.CountedAsOne);
        Assert.DoesNotContain(467, ItemTooltip.CountedAsOne);
    }

    [Theory]
    [InlineData("a / b", " / ", 2)]
    [InlineData("a\nb\n", "\n", 2)]
    [InlineData("", "\n", 0)]
    [InlineData("a", " / ", 1)]
    public void Texts_split_into_their_lines(string text, string separator, int count) =>
        Assert.Equal(count, ItemTooltip.Split(text, separator).Count);

    [Fact]
    public void The_language_file_lays_the_english_texts_over_rows_of_the_same_type()
    {
        var table = InventoryWindowTests.Items().WithLanguage(System.Text.Encoding.UTF8.GetBytes(
            "﻿100|Warm Cap|20|line one||line two|||||||ATK +1\r300|Rock|9||||||||||\r1|x\r999|None|1||||||||||\r"));
        var cap = table.Find(100)!;
        Assert.Equal(("Warm Cap", "line one\nline two\n", "ATK +1"), (cap.Name, cap.Description, cap.EffectText));
        Assert.Equal("Stone", table.Find(300)!.Name);                    // another type: kept
        Assert.Null(table.Find(999));
    }

    public void Dispose() => _fixture.Dispose();
}
