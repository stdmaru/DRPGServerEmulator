using DRPG.Client.Features.Inventory;
using DRPG.Client.Features.Tamer;
using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>Tamer Info, window 1 (✅ <c>0x00b0d380</c>, frame <c>0x00b0ff20</c>; docs/cliente/janelas.md#tamer-info-janela-1).</summary>
public sealed class TamerInfoWindowTests : IDisposable
{
    private readonly RecordingFont _font = new();
    private readonly SceneFixture _fixture;
    private readonly UiSprites _ui;
    private readonly List<int> _animations = [];
    private CharacterDataPacket? _character;
    private readonly TamerInfoWindow _window;
    private readonly ItemCursor _cursor;
    private readonly List<MoveItemRequest> _sent = [];
    private readonly List<int> _played = [];
    private readonly List<string> _said = [];

    /// <summary>Item 100: icon group 2 (ni_001) frame 1, 12 equipment points as a type 5 item; item 200 is "Ring +3", 7 points.</summary>
    internal static ItemTable Items() => ItemTable.From(new Dictionary<string, IReadOnlyList<string[]>>
    {
        ["Item_Info"] = [Row(0, "ignored", 0, 0, 0), Row(100, "Cap", 5, 2, 1), Row(200, "Ring +3", 23, 2, 2)],
        ["Item_Equipment_Point"] = [["100", "5", "12"], ["200", "23", "7"], ["200", "24", "99"]],
    });

    /// <summary>The window's texts as v322 has them, the rank list with its empty first piece.</summary>
    private static TextAttach Texts()
    {
        var texts = new TextAttach();
        texts.AddLanguageFile(System.Text.Encoding.UTF8.GetBytes("3773|†Gold †Black \r3838|Digizoid\r4280|(%d Points)\r4281|(Win %d Lose %d)\r" +
            "4282|%d%% (Win %d Lose %d)\r4283|%d/%d %0.f %%\r4284|Ryo†Cat†Dog\r4305|None†Warrior†Mage\r"));
        return texts;
    }

    internal static string[] Row(int id, string name, int type, int group, int frame)
    {
        var row = Enumerable.Repeat("", ItemTable.Columns).ToArray();
        (row[0], row[1], row[2], row[13], row[14]) = (id.ToString(), name, type.ToString(), group.ToString(), frame.ToString());
        return row;
    }

    public TamerInfoWindowTests()
    {
        _fixture = new SceneFixture(font: _font);
        GameSceneSounds.Register(_fixture.Sounds);
        _ui = new UiSprites(_fixture.Game);
        var tooltips = new Tooltips(_ui.Load(Tooltips.PanelSprite), new MessageBox(_ui.Load("gui\\dr2_in_000_003.spr"), _fixture.Game.Text), _fixture.Game.Text);
        var items = Items();
        var icons = new ItemIcons(items, _ui.Load);
        _cursor = new ItemCursor(() => null, () => _character, _fixture.Windows, Texts(), () => false, () => 1_000, _played.Add,
            (text, _, _, _) => _said.Add(text), _sent.Add, () => _window!.RecountPoints(), items,
            DRPG.Client.Startup.CardInfoTable.Empty, _ => { });
        _window = new TamerInfoWindow(_fixture.Game, _ui, _fixture.Windows, tooltips, icons, new ItemTooltip(_fixture.Game, _ui, items, icons, Texts()), items, Texts(),
            () => _character, () => 1_000, _animations.Add, _cursor);
        _fixture.Windows.Register(_window);
    }

    private static CharacterDataPacket Tamer(Func<CharacterDataPacket, CharacterDataPacket>? edit = null)
    {
        var data = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]) with
        {
            TamerId = 1, Name = "Marcus", TamerClass = 1, Level = 7, Fame = 120, Exp = 50, ExpToNextLevel = 100,
            TotalWins = 5, TotalBattles = 10, RankedWins = 3, RankedBattles = 5, RankedPoints = 30, Rank = 2,
        };
        return edit is null ? data : edit(data);
    }

    private void Open(CharacterDataPacket? character)
    {
        _character = character;
        _fixture.Windows.Open(TamerInfoWindow.WindowId);
    }

    private void Frame(int mouseX = 0, int mouseY = 0)
    {
        var mouse = _fixture.Game.Mouse;
        mouse.Move(mouseX, mouseY);
        _fixture.Renderer.Draws.Clear();
        _fixture.Windows.Frame(_fixture.Renderer, mouse, 0);
        mouse.EndFrame();
    }

    private void Click(int x, int y)
    {
        var mouse = _fixture.Game.Mouse;
        mouse.Move(x, y);
        _fixture.Windows.Frame(_fixture.Renderer, mouse, 0);
        mouse.EndFrame();
        mouse.Press(x, y);
        _fixture.Windows.Frame(_fixture.Renderer, mouse, 0);
        mouse.EndFrame();
        mouse.Release(x, y);
        _fixture.Windows.Frame(_fixture.Renderer, mouse, 0);
        mouse.EndFrame();
    }

    /// <summary>The text lines drawn this frame with their corners.</summary>
    private List<(string Text, int X, int Y)> Lines() =>
        [.. _fixture.Renderer.Draws.Where(d => d.Texture.Label is not null).Select(d => (d.Texture.Label!, d.X, d.Y))];

    private int WX => _window.X;

    private int WY => _window.Y;

    [Fact]
    public void It_sits_centred_twenty_pixels_above_the_middle_and_is_dragged_by_its_background()
    {
        Assert.Equal((272, 70, 256, 420), (_window.X, _window.Y, _window.Width, _window.Height));
        Assert.True(_window.Movable);
    }

    [Fact]
    public void It_draws_the_tamer_texts_at_their_places_without_shadow()
    {
        Open(Tamer());
        Frame();
        var texts = Lines();
        Assert.Contains(("Marcus", WX + 0xf, WY + 0x24), texts);
        Assert.Contains(("Warrior", WX + 0x1f, WY + 0x36), texts);
        Assert.Contains(("7", WX + 5 + 0x76, WY + 0x63), texts);
        Assert.Contains(("120", WX + 5 + 0x76, WY + 0x73), texts);
        Assert.Contains(("(30 Points)", WX + 0x97, WY + 0x93), texts);
        Assert.Contains(("(Win 3 Lose 2)", WX + 0x84, WY + 0xa2), texts);
        Assert.Contains(("50% (Win 5 Lose 5)", WX + 0x19 + 0x76, WY + 0x83), texts);
        Assert.Contains(("0", WX + 0x38, WY + 0xc2), texts);
        Assert.Equal(texts.Count, texts.Distinct().Count());                  // ✅ TextOutA: no shadow copy
        Assert.DoesNotContain(texts, t => t.Text.StartsWith("HP"));            // no pet
    }

    [Fact]
    public void The_background_glows_and_the_portrait_and_class_icon_sit_by_the_name()
    {
        Open(Tamer());
        Frame();
        var draws = _fixture.Renderer.Draws;
        var background = _ui.Gui("dr2_sub_000_000");
        Assert.Same(background[0], draws[0].Texture);
        Assert.Equal((background[1], TamerInfoWindow.GlowAlpha), (draws[1].Texture, draws[1].Alpha));
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, _ui.Load("sprite\\icon_001.spr")[0]) && (d.X, d.Y) == (WX + 0x10, WY + 0x47));
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, _ui.Load("interface\\draw_tamer_class.spr")[0]) && (d.X, d.Y) == (WX + 0xf, WY + 0x33));
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, _ui.Load("interface\\draw_Tamer_class_Digi.spr")[1]) && (d.X, d.Y) == (WX + 0x75 + 0xf, WY + 0x90));
    }

    [Theory]
    [InlineData(50, 100, 51)]
    [InlineData(0, 100, 1)]
    [InlineData(100, 100, 101)]
    [InlineData(5, 0, 1)]
    public void The_exp_bar_is_cut_to_the_rate(int exp, int next, int width)
    {
        Open(Tamer(t => t with { Exp = exp, ExpToNextLevel = next }));
        Frame();
        var bar = Assert.Single(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_000_001")[0]));
        Assert.Equal((WX + 0x55, WY + 0x53, (int?)width), (bar.X, bar.Y, bar.PartWidth));
    }

    [Fact]
    public void A_rate_past_100_draws_the_whole_bar_and_a_negative_one_none()
    {
        Assert.Equal(201, TamerInfoWindow.BarWidth(101, 200f));
        Open(Tamer(t => t with { Exp = 300, ExpToNextLevel = 100 }));
        Frame();
        Assert.Equal(101, Assert.Single(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_000_001")[0])).PartWidth);
        Open(Tamer(t => t with { Exp = -300, ExpToNextLevel = 100 }));
        Frame();
        Assert.DoesNotContain(_fixture.Renderer.Draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_000_001")[0]));
    }

    [Fact]
    public void The_exp_tooltip_shows_on_an_opaque_cell_by_the_mouse()
    {
        Open(Tamer());
        int x = WX + 0x55 + 10, y = WY + 0x53 + 2;
        Frame(x, y);
        Frame(x, y);
        var texts = Lines();
        Assert.Contains(("50/100 50 %", x - 4, y - 12), texts);
        var line = _fixture.Renderer.Draws.FindIndex(d => d.Texture.Label == "50/100 50 %");
        var fill = _fixture.Renderer.Draws[line - 1];
        Assert.Equal((x - 4, y - 12, "50/100 50 %".Length * 6, UiText.CellHeight), (fill.X, fill.Y, fill.Texture.Width, fill.Texture.Height));
    }

    [Theory]
    [InlineData(2, "Black Digizoid")]
    [InlineData(0, "Digizoid")]
    [InlineData(7, "Digizoid")]
    [InlineData(5, "Digizoid")]                                                // a rank whose name the list lacks
    public void The_rank_tooltip_names_ranks_1_to_6_only(int rank, string tip)
    {
        Open(Tamer(t => t with { Rank = (ushort)rank }));
        int x = WX + 0x75 + 0xf + 3, y = WY + 0x90 + 3;
        Frame(x, y);
        Assert.Contains(Lines(), t => t.Text == tip);
        Frame(WX + 0x83 + 0xf, y);                                            // ✅ PtInRect: the right edge is outside
        Assert.DoesNotContain(Lines(), t => t.Text == tip);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(0xffff)]
    public void A_rank_without_an_icon_draws_none(int rank)
    {
        Open(Tamer(t => t with { Rank = (ushort)rank }));
        Frame();
        Assert.DoesNotContain(_fixture.Renderer.Draws, d => _ui.Load("interface\\draw_Tamer_class_Digi.spr").Contains(d.Texture));
    }

    [Theory]
    [InlineData(0, "None")]
    [InlineData(2, "Mage")]
    [InlineData(9, null)]
    [InlineData(0x0102, "Mage")]                                                // ✅ only the low byte
    public void The_class_title_is_the_piece_of_the_class(int tamerClass, string? title)
    {
        Open(Tamer(t => t with { TamerClass = (ushort)tamerClass }));
        Frame();
        var at = Lines().Where(t => (t.X, t.Y) == (WX + 0x1f, WY + 0x36)).Select(t => t.Text).ToList();
        Assert.Equal(title is null ? [] : [title], at);
    }

    [Fact]
    public void A_pet_shows_its_icon_name_hp_and_bar()
    {
        Open(Tamer(t => t with { PetType = 1, PetHp = 2500 }));
        Frame();
        var draws = _fixture.Renderer.Draws;
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, _ui.Load("sprite\\peticon_001.spr")[0]) && (d.X, d.Y) == (WX + 0x97, WY + 0x17));
        var bar = Assert.Single(draws, d => ReferenceEquals(d.Texture, _ui.Gui("dr2_sub_000_002")[0]));
        Assert.Equal((WX + 0x97, WY + 0x3c, (int?)26), (bar.X, bar.Y, bar.PartWidth));
        Assert.Contains(("Cat", WX + 0xc2, WY + 0x1b), Lines());
        Assert.Contains(("HP : 2500", WX + 0xc2, WY + 0x2d), Lines());
    }

    [Theory]
    [InlineData(0u, 2)]
    [InlineData(999u, 1)]
    [InlineData(1000u, 0)]
    [InlineData(uint.MaxValue, 0)]
    public void The_pet_icon_frame_follows_its_hp(uint hp, int frame) => Assert.Equal(frame, TamerInfoWindow.PetFrame(hp));

    [Theory]
    [InlineData(4u, 0)]
    [InlineData(1u, 1)]
    [InlineData(5u, 4)]
    [InlineData(6u, -1)]
    [InlineData(0x10001u, -1)]
    public void Each_pet_type_has_its_name(uint type, int index) => Assert.Equal(index, TamerInfoWindow.PetNameIndex(type));

    [Fact]
    public void An_unknown_pet_type_draws_no_icon_and_no_name_but_its_hp()
    {
        Open(Tamer(t => t with { PetType = 9, PetHp = 10 }));
        Frame();
        Assert.Contains(("HP : 10", WX + 0xc2, WY + 0x2d), Lines());
        Assert.DoesNotContain(Lines(), t => (t.X, t.Y) == (WX + 0xc2, WY + 0x1b));
        Open(Tamer(t => t with { PetType = 5 }));                                // a name the list lacks, an icon the pack lacks
        Frame();
        Assert.DoesNotContain(Lines(), t => (t.X, t.Y) == (WX + 0xc2, WY + 0x1b));
    }

    [Fact]
    public void The_fifth_and_tenth_clicks_on_the_pet_play_the_tamer_animations_and_past_twelve_it_counts_again()
    {
        Open(Tamer(t => t with { PetType = 1, PetHp = 2500 }));
        for (int i = 0; i < 13 + 5; i++)
            Click(WX + 0x97 + 5, WY + 0x17 + 5);
        Assert.Equal([2, 3, 2], _animations);
    }

    [Fact]
    public void The_close_button_closes_it_without_a_sound()
    {
        Open(Tamer());
        int sounds = _fixture.EffectsPlayed;
        Click(WX + 0xf9 + 2, WY + 3 + 2);
        Assert.False(_window.Visible);
        Assert.Equal(sounds, _fixture.EffectsPlayed);
    }

    [Fact]
    public void The_title_button_opens_and_closes_window_0x105_and_does_nothing_without_it()
    {
        Open(Tamer());
        Click(WX + 0xa + 2, WY + 0x8d + 2);                                    // no window 0x105: nothing
        Assert.True(_window.Visible);
        var titles = new EmptyWindow(TamerInfoWindow.TitleWindow);
        _fixture.Windows.Register(titles);
        Click(WX + 0xa + 2, WY + 0x8d + 2);
        Assert.True(titles.Visible);
        Click(WX + 0xa + 2, WY + 0x8d + 2);
        Assert.False(titles.Visible);
    }

    [Fact]
    public void Equipped_items_draw_their_icons_and_sum_their_points_on_open()
    {
        var primary = Tamer().PrimaryEquipment.ToArray();
        primary[0] = ItemData.Empty with { Uid = 1, ItemId = 100 };
        primary[5] = ItemData.Empty with { Uid = 2, ItemId = 999 };             // not in the table: no icon, no points
        var tail = Tamer().TailEquipment.ToArray();
        tail[12] = ItemData.Empty with { Uid = 3, ItemId = 200 };
        Open(Tamer(t => t with { PrimaryEquipment = primary, TailEquipment = tail }));
        Frame();
        var icons = _ui.Load("Sprite\\ni_001.spr");
        var draws = _fixture.Renderer.Draws;
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, icons[1]) && (d.X, d.Y) == (WX + 0x97, WY + 0xb5));
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, icons[2]) && (d.X, d.Y) == (WX + 0xde, WY + 0xfd));
        // "Ring +3": the count overlay frame 2 on top
        Assert.Contains(draws, d => ReferenceEquals(d.Texture, _ui.Load("Sprite\\BuildupCount.spr")[2]) && (d.X, d.Y) == (WX + 0xde, WY + 0xfd));
        Assert.Contains(("19", WX + 0x38, WY + 0xc2), Lines());
    }

    [Fact]
    public void An_equipped_item_under_the_mouse_shows_its_tooltip_at_the_mouse()
    {
        var primary = Tamer().PrimaryEquipment.ToArray();
        primary[0] = ItemData.Empty with { Uid = 1, ItemId = 100, Amount = 1, Stack = 1 };
        Open(Tamer(t => t with { PrimaryEquipment = primary }));
        int x = WX + 0x97 + 4, y = WY + 0xb5 + 4;
        Frame(x, y);
        Frame(x, y);
        Assert.Contains(Lines(), l => l.Text == "Cap");
        Frame(WX + 0xbb + 4, WY + 0xb5 + 4);                                   // an empty slot: none
        Assert.DoesNotContain(Lines(), l => l.Text == "Cap");
    }

    [Fact]
    public void Moving_it_moves_every_control_with_it()
    {
        Open(Tamer(t => t with { PetType = 1, PetHp = 2500 }));
        _window.BeginDrag(WX + 100, WY + 300);
        _window.DragTo(10 + 100, 20 + 300);
        _window.EndDrag();
        Assert.Equal((10, 20), (_window.X, _window.Y));
        int sounds = _fixture.EffectsPlayed;
        Click(10 + 0xf9 + 2, 20 + 3 + 2);
        Assert.False(_window.Visible);
        Assert.Equal(sounds, _fixture.EffectsPlayed);
    }

    [Fact]
    public void Without_a_character_only_the_background_and_close_button_are_drawn()
    {
        Open(null);
        Frame();
        Assert.Empty(Lines());
        Assert.Equal(3, _fixture.Renderer.Draws.Count);
        Assert.Equal(0, TamerInfoWindow.EquipmentPoints(null, Items()));
    }

    [Theory]
    [InlineData("a†b†c", 1, "b")]
    [InlineData("a†b†c", 3, "")]
    [InlineData("a†b†c", -1, "")]
    [InlineData("", 0, "")]
    public void A_piece_past_the_list_is_empty(string list, int index, string piece) =>
        Assert.Equal(piece, TamerInfoWindow.Piece(list, index));

    [Fact]
    public void A_click_on_an_equipped_slot_picks_it_up_and_a_click_on_it_again_puts_it_back()
    {
        var cap = ItemCursorTests.Item(5, 100, type: 1);
        var tamer = Tamer();
        tamer.PrimaryEquipment[0] = cap;
        Open(tamer);
        Click(WX + 0x97 + 5, WY + 0xb5 + 5);
        Assert.True(_cursor.Holding);
        Assert.Same(ItemData.Empty, tamer.PrimaryEquipment[0]);
        Click(WX + 0x97 + 5, WY + 0xb5 + 5);
        Assert.False(_cursor.Holding);
        Assert.Same(cap, tamer.PrimaryEquipment[0]);
        Assert.Empty(_sent);
    }

    [Fact]
    public void A_click_on_another_slot_with_an_item_held_equips_it()
    {
        var crest = ItemCursorTests.Item(5, 100, type: 1);
        var tamer = Tamer();
        tamer.PrimaryEquipment[0] = crest;
        Open(tamer);
        Click(WX + 0x97 + 5, WY + 0xb5 + 5);
        Click(WX + 0xbb + 5, WY + 0xb5 + 5);
        Assert.Equal(new ItemMoveRoute(4, 5, 0, 0, 0, 0), Assert.Single(_sent).Route);
    }

    public void Dispose() => _fixture.Dispose();

    private sealed class EmptyWindow(int id) : GameWindow(id)
    {
        public override void Frame(IRenderer renderer, MouseState mouse, ulong nowMs)
        {
        }
    }
}
