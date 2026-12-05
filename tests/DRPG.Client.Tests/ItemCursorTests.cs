using DRPG.Client.Features.Inventory;
using DRPG.Client.Features.Tamer;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>
/// The item held in the cursor (✅ <c>0x00b3ee30</c> pick-up, <c>0x00add290</c> put-down, <c>0x00b3f430</c> send-back, <c>0x00aefe40</c> the
/// server's <c>0x91</c>, <c>0x00b10c90</c> the slot check; docs/cliente/janelas.md#cursor-de-itens).
/// </summary>
public sealed class ItemCursorTests : IDisposable
{
    private readonly SceneFixture _fixture = new();
    private readonly List<MoveItemRequest> _sent = [];
    private readonly List<int> _played = [];
    private readonly List<string> _said = [];
    private readonly InventoryBags _bags;
    private CharacterDataPacket _tamer;
    private bool _inBattle;
    private int _recounts;
    private readonly ItemCursor _cursor;

    public ItemCursorTests()
    {
        var items = Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray();
        _bags = new InventoryBags(Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray(), items);
        _tamer = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]) with { TamerId = 1, Level = 10 };
        _cursor = new ItemCursor(() => _bags, () => _tamer, _fixture.Windows, Texts(), () => _inBattle, () => 1_000, _played.Add,
            (text, _, _, _) => _said.Add(text), _sent.Add, () => _recounts++, DRPG.Client.Startup.ItemTable.Empty,
            DRPG.Client.Startup.CardInfoTable.Empty, _ => { });
    }

    /// <summary>Every text the cursor prints reads "T" and its id in hex; the level text keeps its "%d".</summary>
    private static TextAttach Texts()
    {
        int[] ids =
        [
            ItemCursor.BattleText, ItemCursor.ExpiredWearText, ItemCursor.WrongPlaceText, ItemCursor.MaleText, ItemCursor.FemaleText,
            ItemCursor.BattleEquipText, ItemCursor.NowText, ItemCursor.OtherTypeText, ItemCursor.RegisterText, ItemCursor.RefusedText,
            ItemCursor.RefusedLowLevelText, ItemCursor.RefusedExpiredText, ItemCursor.RefusedExpiredWearText,
        ];
        var texts = new TextAttach();
        var lines = ids.Select(id => $"{id}|T{id:x}").Append($"{ItemCursor.LevelText}|Level %d");
        texts.AddLanguageFile(System.Text.Encoding.UTF8.GetBytes(string.Join("\r", lines) + "\r"));
        return texts;
    }

    private static string T(int id) => $"T{id:x}";

    internal static ItemData Item(uint uid, uint id, byte type = 0, uint level = 0, uint amount = 1, params ItemEffect[] effects) =>
        new(uid, id, type, 0, amount, 1, 0, 0, 0, level, effects, 0, 0, 0, 0, 0, 0);

    private ItemData[] Bag => _bags.Items;

    private static ItemMovedPacket Answer(byte from, byte to, int fromRow, int fromColumn, int toRow, int toColumn, ItemData item, ItemData? displaced = null) =>
        new(new ItemMoveRoute(from, to, fromRow, fromColumn, toRow, toColumn), item, displaced ?? ItemData.Empty);

    [Fact]
    public void Picking_from_the_bag_empties_the_slot_plays_0x10_and_sends_nothing()
    {
        var cap = Item(5, 100);
        Bag[7] = cap;
        _cursor.PickFromBag(1, 1);
        Assert.True(_cursor.Holding);
        Assert.Same(cap, _cursor.Item);
        Assert.Equal((ItemPlaces.Bag, 1, 1), (_cursor.Source, _cursor.SourceRow, _cursor.SourceColumn));
        Assert.Same(ItemData.Empty, Bag[7]);
        Assert.Equal([ItemCursor.PickSound], _played);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(0, 3)]                                                      // empty slot
    [InlineData(-1, 0)]
    [InlineData(4, 0)]
    [InlineData(0, -1)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void An_empty_slot_or_one_outside_the_bag_picks_nothing(int row, int column)
    {
        Bag[0] = Item(5, 100);
        _cursor.PickFromBag(row, column);
        Assert.False(_cursor.Holding);
        Assert.Empty(_played);
    }

    [Fact]
    public void In_battle_the_bag_says_0xab5_and_keeps_the_item()
    {
        Bag[0] = Item(5, 100);
        _inBattle = true;
        _cursor.PickFromBag(0, 0);
        Assert.False(_cursor.Holding);
        Assert.Equal([T(ItemCursor.BattleText)], _said);
        Assert.Equal(5u, Bag[0].Uid);
    }

    [Fact]
    public void Putting_down_on_another_slot_sends_the_route_the_held_record_and_the_target_then_waits()
    {
        var cap = Item(5, 100);
        var stone = Item(6, 300);
        (Bag[0], Bag[9]) = (cap, stone);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnBag(1, 3);
        var request = Assert.Single(_sent);
        Assert.Equal(new ItemMoveRoute(ItemPlaces.Bag, ItemPlaces.Bag, 0, 0, 1, 3), request.Route);
        Assert.Same(cap, request.Item);
        Assert.Same(stone, request.Target);
        Assert.True(_cursor.Waiting);
        Assert.True(_cursor.Holding);                                        // ✅ held until the answer comes

        _cursor.DropOnBag(2, 2);                                             // ✅ +0xcd4: nothing while waiting
        _cursor.Cancel();
        Assert.Single(_sent);
        Assert.True(_cursor.Holding);
        Assert.Same(ItemData.Empty, Bag[0]);
    }

    [Fact]
    public void Putting_down_on_its_own_slot_sends_it_back_with_sound_7()
    {
        var cap = Item(5, 100);
        Bag[3] = cap;
        _cursor.PickFromBag(0, 3);
        _cursor.DropOnBag(0, 3);
        Assert.Empty(_sent);
        Assert.False(_cursor.Holding);
        Assert.Same(cap, Bag[3]);
        Assert.Equal([ItemCursor.PickSound, ItemCursor.PutSound], _played);
    }

    [Fact]
    public void A_blocking_window_refuses_with_0xeb00_and_sends_the_item_back()
    {
        var window = new StubWindow(0x1b);
        _fixture.Windows.Register(window);
        _fixture.Windows.Open(0x1b);
        Bag[0] = Item(5, 100);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnBag(0, 1);
        Assert.Empty(_sent);
        Assert.Equal([T(ItemCursor.RegisterText)], _said);
        Assert.Equal(5u, Bag[0].Uid);
    }

    [Fact]
    public void The_answer_puts_the_item_in_the_target_and_hands_the_displaced_one_to_the_cursor()
    {
        var cap = Item(5, 100);
        var stone = Item(6, 300);
        (Bag[0], Bag[1]) = (cap, stone);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnBag(0, 1);
        _cursor.Settle(Answer(3, 3, 0, 0, 0, 1, cap, stone));
        Assert.False(_cursor.Waiting);
        Assert.Same(cap, Bag[1]);
        Assert.True(_cursor.Holding);
        Assert.Same(stone, _cursor.Item);
        Assert.Equal((ItemPlaces.Bag, 0, 0), (_cursor.Source, _cursor.SourceRow, _cursor.SourceColumn));   // ✅ 0x00b3f2a0 keeps the place
        Assert.Equal(ItemCursor.PutSound, _played[^1]);

        _cursor.Cancel();                                                    // the displaced item goes where the first one was
        Assert.Same(stone, Bag[0]);
    }

    [Fact]
    public void An_answer_without_a_displaced_record_empties_the_cursor()
    {
        var cap = Item(5, 100);
        Bag[0] = cap;
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnBag(3, 5);
        _cursor.Settle(Answer(3, 3, 0, 0, 3, 5, cap));
        Assert.False(_cursor.Holding);
        Assert.Same(cap, Bag[23]);
        Assert.Same(ItemData.Empty, Bag[0]);
    }

    [Theory]
    [InlineData(30_000_050u, 0, ItemCursor.RefusedExpiredWearText)]           // ✅ 0xb91: a coded item
    [InlineData(100u, 5, ItemCursor.RefusedText)]                             // not equipment: 0xb90
    [InlineData(100u, 1, ItemCursor.RefusedLowLevelText)]                     // equipment, level ≥ the tamer's: 0xabf
    public void A_refusal_prints_why_and_sends_the_item_back(uint id, byte type, int text)
    {
        var cap = Item(5, 100);
        Bag[2] = cap;
        _cursor.PickFromBag(0, 2);
        _cursor.DropOnBag(0, 4);
        var refusal = new ItemData(0, id, type, 0, 0, 0, 0, 0, 0, 20, [], 0, 0, 0, 0, 0, 0);
        _cursor.Settle(Answer(3, 3, 0, 2, 0, 4, refusal));
        Assert.Equal([T(text)], _said);
        Assert.False(_cursor.Holding);
        Assert.False(_cursor.Waiting);
        Assert.Same(cap, Bag[2]);
    }

    [Fact]
    public void An_equipment_refusal_below_the_tamers_level_blames_the_time()
    {
        Bag[2] = Item(5, 100);
        _cursor.PickFromBag(0, 2);
        _cursor.DropOnBag(0, 4);
        _cursor.Settle(Answer(3, 3, 0, 2, 0, 4, new ItemData(0, 100, 1, 0, 0, 0, 0, 0, 0, 3, [], 0, 0, 0, 0, 0, 0)));
        Assert.Equal([T(ItemCursor.RefusedExpiredText)], _said);
    }

    [Theory]
    [InlineData(3, 9, 0)]
    [InlineData(3, -1, 2)]
    [InlineData(0xff, 0, 0)]
    [InlineData(0x3d, 0, 0)]
    [InlineData(0, 0, 0)]
    public void An_answer_for_a_place_outside_the_bags_changes_nothing(byte to, int row, int column)
    {
        Bag[0] = Item(5, 100);
        var before = Bag.ToArray();
        var tail = _tamer.TailEquipment.ToArray();
        _cursor.Settle(Answer(0x77, to, 0, 0, row, column, Item(9, 300)));
        Assert.Equal(before, Bag);
        Assert.Equal(tail, _tamer.TailEquipment);
    }

    [Fact]
    public void An_unasked_answer_still_settles_like_the_original()
    {
        _cursor.Settle(Answer(3, 3, 0, 0, 0, 1, Item(9, 300)));               // ✅ 0x00aefe40 does not check that it asked
        Assert.Equal(9u, Bag[1].Uid);
        Assert.False(_cursor.Holding);
    }

    [Fact]
    public void An_equipped_item_is_picked_put_in_the_bag_and_its_slot_emptied_by_the_answer()
    {
        var crest = Item(5, 100, type: 1);
        _tamer.PrimaryEquipment[0] = crest;
        _cursor.PickFromSlot(EquipmentSlot.Primary(0));
        Assert.Same(ItemData.Empty, _tamer.PrimaryEquipment[0]);
        _cursor.DropOnBag(2, 1);
        Assert.Equal(new ItemMoveRoute(4, ItemPlaces.Bag, 0, 0, 2, 1), Assert.Single(_sent).Route);
        _cursor.Settle(Answer(4, 3, 0, 0, 2, 1, crest));
        Assert.Same(crest, Bag[13]);
        Assert.Same(ItemData.Empty, _tamer.PrimaryEquipment[0]);
        Assert.Equal(1, _recounts);
    }

    [Fact]
    public void An_item_put_on_a_slot_is_equipped_by_the_answer_and_the_old_one_held()
    {
        var crest = Item(5, 100, type: 1);
        var old = Item(6, 101, type: 1);
        Bag[0] = crest;
        _tamer.PrimaryEquipment[2] = old;
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Primary(2));
        Assert.Equal(new ItemMoveRoute(3, 6, 0, 0, 0, 0), Assert.Single(_sent).Route);
        Assert.Same(ItemData.Empty, _sent[0].Target);
        _cursor.Settle(Answer(3, 6, 0, 0, 0, 0, crest, old));
        Assert.Same(crest, _tamer.PrimaryEquipment[2]);
        Assert.Same(old, _cursor.Item);
        Assert.Equal(1, _recounts);
    }

    [Fact]
    public void A_tail_slot_answer_writes_the_tail_record()
    {
        var socks = Item(5, 100, type: 0xf);
        Bag[0] = socks;
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Tail(2));
        Assert.Equal(0xe, Assert.Single(_sent).Route.To);
        _cursor.Settle(Answer(3, 0xe, 0, 0, 0, 0, socks));
        Assert.Same(socks, _tamer.TailEquipment[2]);
    }

    [Fact]
    public void A_slot_refuses_another_type_with_0x59f()
    {
        Bag[0] = Item(5, 100, type: 2);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Primary(0));                         // crests take type 1
        Assert.Empty(_sent);
        Assert.Equal([T(ItemCursor.WrongPlaceText)], _said);
        Assert.True(_cursor.Holding);
    }

    [Fact]
    public void A_slot_refuses_a_level_above_the_tamers()
    {
        Bag[0] = Item(5, 100, type: 1, level: 11);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Primary(0));
        Assert.Equal(["Level 11"], _said);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(1, ItemCursor.FemaleOnly, ItemCursor.FemaleText)]
    [InlineData(2, ItemCursor.FemaleOnly, ItemCursor.FemaleText)]
    [InlineData(3, ItemCursor.MaleOnly, ItemCursor.MaleText)]
    [InlineData(4, ItemCursor.MaleOnly, ItemCursor.MaleText)]
    public void A_slot_refuses_an_item_of_the_other_sex(byte tamerId, uint code, int text)
    {
        _tamer = _tamer with { TamerId = tamerId };
        Bag[0] = Item(5, 100, 0xf, 1, 1, new ItemEffect(0, 0, 0), new ItemEffect(1, code, 0));
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Tail(2));
        Assert.Equal([T(text)], _said);
        Assert.Empty(_sent);
    }

    [Fact]
    public void A_coded_item_whose_time_is_over_cannot_be_worn()
    {
        Bag[0] = Item(5, 30_010_203, type: 0xf, amount: 1_000);              // expires at the server's "now"
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Tail(2));
        Assert.Equal([T(ItemCursor.ExpiredWearText)], _said);
    }

    [Fact]
    public void In_battle_a_slot_says_0x10c3_and_sends_the_item_back()
    {
        var crest = Item(5, 100, type: 1);
        Bag[0] = crest;
        _cursor.PickFromBag(0, 0);
        _inBattle = true;
        _cursor.DropOnSlot(EquipmentSlot.Primary(0));
        Assert.Equal([T(ItemCursor.BattleEquipText)], _said);
        Assert.False(_cursor.Holding);
        Assert.Same(crest, Bag[0]);
    }

    [Fact]
    public void Some_ids_cannot_be_equipped_now()
    {
        Bag[0] = Item(5, 0x36bb, type: 1);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Primary(0));
        Assert.Equal([T(ItemCursor.NowText)], _said);
        Assert.Empty(_sent);
    }

    [Theory]
    [InlineData(ItemPlaces.AuraType, true)]
    [InlineData(ItemPlaces.AuraEffectType, true)]
    [InlineData((byte)1, false)]
    public void The_aura_takes_two_types_and_ignores_the_rest_silently(byte type, bool sent)
    {
        Bag[0] = Item(5, 100, type);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Tail(0));
        Assert.Equal(sent, _sent.Count == 1);
        Assert.Empty(_said);
    }

    [Fact]
    public void The_dark_card_slot_sends_its_refused_item_back()
    {
        Bag[0] = Item(5, ItemCursor.DarkCardRefused, type: 0x25);
        _cursor.PickFromBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Tail(13));                          // place 0x19
        Assert.Empty(_sent);
        Assert.False(_cursor.Holding);
        Assert.Equal(5u, Bag[0].Uid);
    }

    [Fact]
    public void An_equipped_item_put_on_a_bag_item_of_another_type_stays_held()
    {
        _tamer.PrimaryEquipment[0] = Item(5, 100, type: 1);
        Bag[4] = Item(6, 300, type: 5);
        _cursor.PickFromSlot(EquipmentSlot.Primary(0));
        _cursor.DropOnBag(0, 4);
        Assert.Equal([T(ItemCursor.OtherTypeText)], _said);
        Assert.Empty(_sent);
        Assert.True(_cursor.Holding);
    }

    [Fact]
    public void In_battle_the_bag_refuses_a_target_that_holds_equipment()
    {
        Bag[0] = Item(5, 300, type: 5);
        Bag[1] = Item(6, 100, type: 1);
        _cursor.PickFromBag(0, 0);
        _inBattle = true;
        _cursor.DropOnBag(0, 1);
        Assert.Equal([T(ItemCursor.BattleText)], _said);
        Assert.Empty(_sent);
        Assert.Equal(5u, Bag[0].Uid);
    }

    [Fact]
    public void Nothing_held_puts_nothing_down_and_sends_nothing_back()
    {
        _cursor.DropOnBag(0, 0);
        _cursor.DropOnSlot(EquipmentSlot.Primary(0));
        _cursor.Cancel();
        _cursor.PickFromSlot(EquipmentSlot.Primary(0));                      // an empty slot
        Assert.Empty(_sent);
        Assert.Empty(_played);
        Assert.False(_cursor.Holding);
    }

    [Fact]
    public void The_held_item_is_drawn_centred_on_the_mouse()
    {
        var ui = new UiSprites(_fixture.Game);
        var icons = new ItemIcons(TamerInfoWindowTests.Items(), ui.Load);
        var mouse = _fixture.Game.Mouse;
        mouse.Move(100, 80);
        Bag[0] = Item(5, 200);                                               // "Ring +3": the count is not drawn when held
        _cursor.PickFromBag(0, 0);
        _cursor.Draw(_fixture.Renderer, icons, new CardIcons(DRPG.Client.Startup.CardInfoTable.Empty, []), mouse, _fixture.Game.SpriteOptions);
        var draw = Assert.Single(_fixture.Renderer.Draws);
        Assert.Equal((100 - draw.Texture.Width / 2, 80 - draw.Texture.Height / 2), (draw.X, draw.Y));
    }

    public void Dispose() => _fixture.Dispose();

    private sealed class StubWindow(int id) : GameWindow(id)
    {
        public override void Frame(IRenderer renderer, MouseState mouse, ulong nowMs)
        {
        }
    }
}

/// <summary>✅ The place codes (<c>0x00b3ee30</c>) and the types each slot asks for (<c>0x00b0e960</c>, <c>0x00b0e110</c>).</summary>
public sealed class ItemPlacesTests
{
    [Fact]
    public void Every_tamer_slot_has_its_own_place_and_comes_back_from_it()
    {
        var places = TamerInfoWindow.Slots.Select(s => ItemPlaces.Of(s.Slot)).ToArray();
        Assert.Equal(places.Length, places.Distinct().Count());
        foreach (var (_, _, slot) in TamerInfoWindow.Slots)
            Assert.Equal(slot, ItemPlaces.SlotOf(ItemPlaces.Of(slot)));
    }

    [Theory]
    [InlineData(false, 0, 4)]
    [InlineData(false, 5, 9)]
    [InlineData(true, 0, 0xb)]
    [InlineData(true, 1, 0xc)]
    [InlineData(true, 2, 0xe)]
    [InlineData(true, 16, 0x1c)]
    [InlineData(true, 17, 0x51)]
    [InlineData(true, 22, 0x56)]
    public void Equipment_records_map_to_the_original_places(bool tail, int index, byte place) =>
        Assert.Equal(place, ItemPlaces.Of(new EquipmentSlot(tail, index)));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(0xa)]
    [InlineData(0xd)]
    [InlineData(0x1d)]
    [InlineData(0x50)]
    [InlineData(0x57)]
    [InlineData(0xff)]
    public void Other_places_have_no_equipment_record(byte place) => Assert.Null(ItemPlaces.SlotOf(place));

    [Theory]
    [InlineData(4, 1)]
    [InlineData(9, 2)]
    [InlineData(0xc, 9)]
    [InlineData(0xe, 0xf)]
    [InlineData(0x14, 0x15)]
    [InlineData(0x15, 0x1c)]
    [InlineData(0x18, 0x19)]
    [InlineData(0x19, 0x25)]
    [InlineData(0x1c, 0x26)]
    [InlineData(0x51, 0x28)]
    [InlineData(0x56, 0x2d)]
    public void Each_slot_asks_for_its_type(byte place, byte type) => Assert.Equal(type, ItemPlaces.RequiredType(place));

    [Theory]
    [InlineData(ItemPlaces.Aura)]
    [InlineData(ItemPlaces.Bag)]
    [InlineData(0xd)]
    [InlineData(0xff)]
    public void The_aura_and_the_other_places_ask_for_no_single_type(byte place) => Assert.Null(ItemPlaces.RequiredType(place));
}
