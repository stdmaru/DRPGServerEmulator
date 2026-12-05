using DRPG.Client.Features.Inventory;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>
/// ✅ The card held in the cursor: picked up (<c>0x009b7820</c>, <c>0x00b137e0</c> → <c>0x00b3ecc0</c>), put down with <c>C2S 0x90</c>
/// (<c>0x00ad6730</c>), settled by the server's <c>0x90</c> (<c>0x00abe290</c>, <c>0x00aed560</c>) or sent back (<c>0x00b3f2d0</c>).
/// </summary>
public sealed class ItemCursorCardTests : IDisposable
{
    private readonly SceneFixture _fixture = new();
    private readonly List<MoveCardRequest> _sent = [];
    private readonly List<int> _played = [];
    private readonly List<(string Text, byte Red, byte Green, byte Blue)> _said = [];
    private readonly InventoryBags _bags;
    private readonly CharacterDataPacket _tamer;
    private bool _inBattle;
    private readonly ItemCursor _cursor;

    public ItemCursorCardTests()
    {
        _bags = new InventoryBags(Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray(),
            Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray());
        _tamer = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]) with { TamerId = 1, Level = 10 };
        var texts = new TextAttach();
        int[] ids =
        [
            ItemCursor.BattleText, ItemCursor.ShopCardText, ItemCursor.ExchangeCardText, ItemCursor.DepositCardText, ItemCursor.ItemHeldText,
            ItemCursor.CardWindowText, ItemCursor.CardWindow2Text, ItemCursor.CardTradeText, ItemCursor.RegisterText,
            ItemCursor.CardRefusedText, ItemCursor.CardGroundRefusedText,
        ];
        texts.AddTableRows(ids.Select(id => new[] { $"{id}", $"T{id:x}" }));
        _cursor = new ItemCursor(() => _bags, () => _tamer, _fixture.Windows, texts, () => _inBattle, () => 1_000, _played.Add,
            (text, r, g, b) => _said.Add((text, r, g, b)), _ => { }, () => { }, DRPG.Client.Startup.ItemTable.Empty,
            InventoryWindowTests.Cards(), _sent.Add);
    }

    public void Dispose() => _fixture.Dispose();

    private static CardData Card(uint uid, uint id = 74, ushort amount = 3) => CardData.Empty with { Uid = uid, CardId = id, Amount = amount };

    private void Open(int window)
    {
        _fixture.Windows.Register(new StubWindow(window));
        _fixture.Windows.Open(window);
    }

    [Fact]
    public void A_bag_card_is_picked_up_put_on_a_slot_and_settled()
    {
        var card = _bags.Cards[7] = Card(5);
        _cursor.PickCardFromBag(1, 1);
        Assert.True(_cursor.HoldingCard);
        Assert.True(_cursor.HoldsAnything);
        Assert.Equal((ItemCursor.CardBag, 1, 1), (_cursor.CardSource, _cursor.CardSourceRow, _cursor.CardSourceColumn));
        Assert.Same(CardData.Empty, _bags.Cards[7]);
        Assert.Equal([ItemCursor.PickSound], _played);

        _cursor.DropCardOnSlot(2);
        var request = Assert.Single(_sent);
        Assert.Equal(new ItemMoveRoute(ItemCursor.CardBag, ItemCursor.CardSlots, 1, 1, 0, 2), request.Route);
        Assert.Same(card, request.Card);
        Assert.Equal(CardData.Empty, request.Target);
        Assert.True(_cursor.CardWaiting);

        _cursor.DropCardOnSlot(3);                                         // ✅ +0xcd3: nothing while the answer is out
        Assert.Single(_sent);

        _cursor.SettleCard(new CardMovedPacket(request.Route, card, CardData.Empty));
        Assert.False(_cursor.CardWaiting);
        Assert.False(_cursor.HoldingCard);
        Assert.Same(card, _tamer.CardSlots[2]);
        Assert.Equal([ItemCursor.PickSound, ItemCursor.PutSound], _played);
    }

    [Fact]
    public void The_card_the_target_held_comes_to_the_cursor_and_keeps_the_first_place()
    {
        var held = _tamer.CardSlots[0] = Card(1);
        var other = _bags.Cards[0] = Card(2, amount: 9);
        _cursor.PickCardFromSlot(0);
        _cursor.DropCardOnBag(0, 0);
        Assert.Same(other, Assert.Single(_sent).Target);

        _cursor.SettleCard(new CardMovedPacket(_sent[0].Route, held, other));

        Assert.Same(held, _bags.Cards[0]);
        Assert.True(_cursor.HoldingCard);
        Assert.Same(other, _cursor.Card);
        Assert.Equal((ItemCursor.CardSlots, 0), (_cursor.CardSource, _cursor.CardSourceColumn));
        Assert.Same(CardData.Empty, _tamer.CardSlots[0]);
    }

    [Theory]
    [InlineData(ItemPlaces.Bag, ItemCursor.CardRefusedText)]
    [InlineData(ItemPlaces.Ground, ItemCursor.CardGroundRefusedText)]
    public void A_refusal_says_why_in_pink_and_the_card_goes_back(byte from, int text)
    {
        var card = _bags.Cards[3] = Card(5);
        _cursor.PickCardFromBag(0, 3);
        _cursor.DropCardOnSlot(0);

        _cursor.SettleCard(new CardMovedPacket(new ItemMoveRoute(from, ItemCursor.CardSlots, 0, 3, 0, 0), CardData.Empty, CardData.Empty));

        Assert.Equal([($"T{text:x}", (byte)0xff, (byte)0x9f, (byte)0xec)], _said);
        Assert.False(_cursor.HoldingCard);
        Assert.False(_cursor.CardWaiting);
        Assert.Same(card, _bags.Cards[3]);
    }

    [Fact]
    public void The_same_slot_or_the_right_button_sends_the_card_back()
    {
        var card = _bags.Cards[0] = Card(5);
        _cursor.PickCardFromBag(0, 0);
        _cursor.DropCardOnBag(0, 0);
        Assert.Empty(_sent);
        Assert.Same(card, _bags.Cards[0]);

        _cursor.PickCardFromBag(0, 0);
        _cursor.CancelCard();
        Assert.Same(card, _bags.Cards[0]);
        Assert.False(_cursor.HoldingCard);
    }

    [Theory]
    [InlineData(0x5d, ItemCursor.CardWindowText)]
    [InlineData(0x110, ItemCursor.CardWindow2Text)]
    [InlineData(0xc9, ItemCursor.CardTradeText)]
    [InlineData(0x17e, ItemCursor.RegisterText)]
    public void A_blocking_window_refuses_the_put_down_in_yellow_and_sends_the_card_back(int window, int text)
    {
        var card = _bags.Cards[0] = Card(5);
        _cursor.PickCardFromBag(0, 0);
        Open(window);
        _cursor.DropCardOnSlot(1);
        Assert.Empty(_sent);
        Assert.Equal([($"T{text:x}", (byte)0xff, (byte)0xff, (byte)0)], _said);
        Assert.Same(card, _bags.Cards[0]);
    }

    [Theory]
    [InlineData(ItemCursor.ShopWindow, ItemCursor.ShopCardText)]
    [InlineData(ItemCursor.ExchangeWindow, ItemCursor.ExchangeCardText)]
    [InlineData(ItemCursor.DepositWindow, ItemCursor.DepositCardText)]
    public void A_window_refuses_the_bag_pick_up_in_yellow(int window, int text)
    {
        _bags.Cards[0] = Card(5);
        Open(window);
        _cursor.PickCardFromBag(0, 0);
        Assert.False(_cursor.HoldingCard);
        Assert.Equal([($"T{text:x}", (byte)0xff, (byte)0xff, (byte)0)], _said);
    }

    [Fact]
    public void In_battle_nothing_is_picked_up_or_put_down_and_it_says_so_in_white()
    {
        _bags.Cards[0] = Card(5);
        _tamer.CardSlots[1] = Card(6);
        _inBattle = true;
        _cursor.PickCardFromBag(0, 0);
        _cursor.PickCardFromSlot(1);
        Assert.False(_cursor.HoldingCard);
        Assert.All(_said, line => Assert.Equal(($"T{ItemCursor.BattleText:x}", (byte)0xff, (byte)0xff, (byte)0xff), line));
        Assert.Equal(2, _said.Count);
    }

    [Fact]
    public void A_held_item_refuses_the_card_slot_in_pink_and_a_card_without_a_row_is_not_picked_up()
    {
        _bags.Items[0] = ItemCursorTests.Item(5, 100);
        _cursor.PickFromBag(0, 0);
        _cursor.DropCardOnSlot(0);
        Assert.Equal([($"T{ItemCursor.ItemHeldText:x}", (byte)0xff, (byte)0x9f, (byte)0xec)], _said);
        _cursor.Cancel();

        _bags.Cards[1] = Card(9, id: 999);                                  // no card_info row
        _cursor.PickCardFromBag(0, 1);
        Assert.False(_cursor.HoldingCard);
    }

    [Fact]
    public void Out_of_range_and_empty_slots_do_nothing()
    {
        _cursor.PickCardFromBag(0, 0);
        _cursor.PickCardFromBag(-1, 0);
        _cursor.PickCardFromBag(4, 0);
        _cursor.PickCardFromSlot(-1);
        _cursor.PickCardFromSlot(6);
        _cursor.PickCardFromSlot(0);
        Assert.False(_cursor.HoldingCard);
        _bags.Cards[0] = Card(5);
        _cursor.PickCardFromBag(0, 0);
        _cursor.DropCardOnBag(9, 9);
        _cursor.DropCardOnSlot(6);                                          // sent: the server refuses it
        Assert.Single(_sent);
    }

    [Fact]
    public void The_held_card_is_drawn_at_the_mouse_less_16()
    {
        var ui = new UiSprites(_fixture.Game);
        var cardIcons = new CardIcons(InventoryWindowTests.Cards(), ui.Load(CardIcons.Sprite));
        var mouse = _fixture.Game.Mouse;
        mouse.Move(100, 80);
        _bags.Cards[0] = Card(5);
        _cursor.PickCardFromBag(0, 0);
        _cursor.Draw(_fixture.Renderer, new ItemIcons(DRPG.Client.Startup.ItemTable.Empty, ui.Load), cardIcons, mouse, _fixture.Game.SpriteOptions);
        var draw = Assert.Single(_fixture.Renderer.Draws);
        Assert.Equal((84, 64), (draw.X, draw.Y));
    }

    private sealed class StubWindow(int id) : GameWindow(id)
    {
        public override void Frame(DRPG.Engine.Rendering.IRenderer renderer, MouseState mouse, ulong nowMs) { }
    }
}
