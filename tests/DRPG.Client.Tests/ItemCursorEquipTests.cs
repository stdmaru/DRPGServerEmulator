using DRPG.Client.Features.Inventory;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>✅ The right button on a bag item (<c>0x00b128c0</c> → <c>0x00b2a130</c>): equipped in the slot of its type.</summary>
public sealed class ItemCursorEquipTests : IDisposable
{
    private readonly SceneFixture _fixture = new();
    private readonly List<MoveItemRequest> _sent = [];
    private readonly List<(string Text, byte Red, byte Green, byte Blue)> _said = [];
    private readonly InventoryBags _bags;
    private CharacterDataPacket _tamer;
    private bool _inBattle;
    private int _recounts;
    private readonly ItemCursor _cursor;

    public ItemCursorEquipTests()
    {
        _bags = new InventoryBags(Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray(),
            Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray());
        var tamer = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]) with { TamerId = 1, TamerClass = 1, Level = 10 };
        var party = tamer.Party.ToArray();
        party[0] = DigimonStatus.Empty with { Uid = 9, Level = 5 };
        _tamer = tamer with { Party = party };
        _cursor = new ItemCursor(() => _bags, () => _tamer, _fixture.Windows, Texts(), () => _inBattle, () => 1_000, _ => { },
            (text, r, g, b) => _said.Add((text, r, g, b)), _sent.Add, () => _recounts++, Items(),
            CardInfoTable.Empty, _ => { });
    }

    public void Dispose() => _fixture.Dispose();

    private static TextAttach Texts()
    {
        int[] ids =
        [
            ItemCursor.ExchangeEquipText, ItemCursor.DepositEquipText, ItemCursor.TradeEquipText, ItemCursor.BattleRightText,
            ItemCursor.StallEquipText, ItemCursor.Window1d4EquipText, ItemCursor.TamerLevelText, ItemCursor.TamerClassText,
            ItemCursor.LeaderLevelText, ItemCursor.ExpiredWearText, ItemCursor.MaleText, ItemCursor.NowText,
        ];
        var texts = new TextAttach();
        texts.AddTableRows(ids.Select(id => new[] { $"{id}", $"T{id:x}" }));
        return texts;
    }

    private static ItemTable Items()
    {
        string[] Row(int id, int type, int leader = 0, int level = 0, int @class = 0)
        {
            var row = TamerInfoWindowTests.Row(id, $"Item{id}", type, 1, 0);
            (row[19], row[20], row[21]) = ($"{leader}", $"{level}", $"{@class}");
            return row;
        }
        return ItemTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["Item_Info"] =
            [
                Row(107, 1), Row(108, 1), Row(215, 2), Row(500, 0x10), Row(501, 0x1c), Row(502, 0x29), Row(0x193, 8), Row(442, 9),
                Row(24507, 0x26), Row(0x15f93, 0x25), Row(0x36ba, 1), Row(77, 0x2c),
                Row(600, 1, level: 30), Row(601, 1, @class: 13), Row(602, 1, leader: 20), Row(603, 0x1a, level: 99), Row(604, 5),
            ],
        });
    }

    private ItemData Put(int index, uint id, uint amount = 1, params ItemEffect[] effects)
    {
        var item = ItemCursorTests.Item((uint)(100 + index), id, amount: amount, effects: effects);
        _bags.Items[index] = item;
        return item;
    }

    private byte SentPlace() => Assert.Single(_sent).Route.To;

    [Theory]
    [InlineData(107u, 4)]          // crest: the first empty of 4..6
    [InlineData(215u, 7)]          // digimental: 7..9
    [InlineData(500u, 0xf)]        // clothes: type − 1
    [InlineData(501u, 0x15)]       // the set
    [InlineData(502u, 0x52)]       // 0x28..0x2a → 0x51..0x53
    [InlineData(0x193u, 0xb)]      // aura
    [InlineData(442u, 0xc)]        // digivice
    [InlineData(24507u, 0x1a)]     // spirit
    [InlineData(77u, 0x55)]
    public void The_item_goes_to_the_slot_of_its_table_type_without_being_drawn(uint id, int place)
    {
        var item = Put(7, id);
        _cursor.EquipFromBag(1, 1);

        Assert.Equal(new ItemMoveRoute(ItemPlaces.Bag, (byte)place, 1, 1, 0, 0), Assert.Single(_sent).Route);
        Assert.Same(item, _sent[0].Item);
        Assert.Equal(ItemData.Empty, _sent[0].Target);
        Assert.True(_cursor.Holding);
        Assert.False(_cursor.Shown);                                       // ✅ +0x2cd = 0
        Assert.True(_cursor.Waiting);
        Assert.Same(ItemData.Empty, _bags.Items[7]);
        Assert.Equal(1, _recounts);                                        // ✅ 0x00b10fb0
    }

    [Fact]
    public void Crests_take_the_next_empty_slot_and_the_first_when_all_are_taken()
    {
        _tamer.PrimaryEquipment[0] = ItemCursorTests.Item(1, 108);
        Put(0, 107);
        _cursor.EquipFromBag(0, 0);
        Assert.Equal(5, SentPlace());

        _sent.Clear();
        _cursor.Settle(new ItemMovedPacket(new ItemMoveRoute(3, 5, 0, 0, 0, 0), ItemCursorTests.Item(100, 107), ItemData.Empty));
        _tamer.PrimaryEquipment[2] = ItemCursorTests.Item(3, 108);
        Put(1, 107);
        _cursor.EquipFromBag(0, 1);
        Assert.Equal(4, SentPlace());
    }

    [Theory]
    [InlineData(600u, ItemCursor.TamerLevelText)]
    [InlineData(601u, ItemCursor.TamerClassText)]
    [InlineData(602u, ItemCursor.LeaderLevelText)]
    public void A_requirement_the_tamer_does_not_meet_refuses_in_pink(uint id, int text)
    {
        Put(0, id);
        _cursor.EquipFromBag(0, 0);
        Assert.Empty(_sent);
        Assert.Equal([($"T{text:x}", (byte)0xff, (byte)0x9f, (byte)0xec)], _said);
        Assert.False(_cursor.Holding);
    }

    [Theory]
    [InlineData(ItemCursor.ExchangeWindow, ItemCursor.ExchangeEquipText)]
    [InlineData(ItemCursor.DepositWindow, ItemCursor.DepositEquipText)]
    [InlineData(0xc8, ItemCursor.TradeEquipText)]
    [InlineData(ItemCursor.StallWindow, ItemCursor.StallEquipText)]
    [InlineData(0x1d4, ItemCursor.Window1d4EquipText)]
    public void A_window_refuses_in_yellow(int window, int text)
    {
        _fixture.Windows.Register(new StubWindow(window));
        _fixture.Windows.Open(window);
        Put(0, 107);
        _cursor.EquipFromBag(0, 0);
        Assert.Empty(_sent);
        Assert.Equal([($"T{text:x}", (byte)0xff, (byte)0xff, (byte)0)], _said);
    }

    [Fact]
    public void In_battle_it_refuses_in_yellow()
    {
        _inBattle = true;
        Put(0, 107);
        _cursor.EquipFromBag(0, 0);
        Assert.Empty(_sent);
        Assert.Equal([($"T{ItemCursor.BattleRightText:x}", (byte)0xff, (byte)0xff, (byte)0)], _said);
    }

    [Theory]
    [InlineData(0xa1)]
    [InlineData(0x3a)]
    [InlineData(0x5d)]
    public void Some_windows_make_it_do_nothing(int window)
    {
        _fixture.Windows.Register(new StubWindow(window));
        _fixture.Windows.Open(window);
        Put(0, 107);
        _cursor.EquipFromBag(0, 0);
        Assert.Empty(_sent);
        Assert.Empty(_said);
    }

    [Fact]
    public void Clothes_of_the_other_sex_are_refused_and_the_rest_does_nothing()
    {
        _tamer = _tamer with { TamerId = 3 };
        Put(0, 500, effects: new ItemEffect(0, ItemCursor.MaleOnly, 0));
        _cursor.EquipFromBag(0, 0);
        Assert.Equal([($"T{ItemCursor.MaleText:x}", (byte)0xff, (byte)0x9f, (byte)0xec)], _said);

        _said.Clear();
        Put(1, 0x15f93);                                                    // the D-ark card the slot refuses
        Put(2, 604);                                                        // a type that is not equipment
        Put(3, 603);                                                        // type 0x1a: no requirement, no slot
        Put(4, 999);                                                        // no table row
        Put(5, 0x36ba);                                                     // a crest refused "now"
        for (int column = 1; column <= 5; column++)
            _cursor.EquipFromBag(0, column);
        Assert.Empty(_sent);
        Assert.Equal([($"T{ItemCursor.NowText:x}", (byte)0xff, (byte)0xff, (byte)0)], _said);
    }

    [Fact]
    public void Nothing_happens_with_an_item_held_an_empty_slot_or_out_of_the_bag()
    {
        _cursor.EquipFromBag(0, 0);
        _cursor.EquipFromBag(-1, 0);
        _cursor.EquipFromBag(4, 0);
        Put(0, 107);
        Put(1, 215);
        _cursor.PickFromBag(0, 1);
        _cursor.EquipFromBag(0, 0);
        Assert.Empty(_sent);
        Assert.Equal(215u, _cursor.Item.ItemId);
    }

    private sealed class StubWindow(int id) : DRPG.Client.Ui.GameWindow(id)
    {
        public override void Frame(DRPG.Engine.Rendering.IRenderer renderer, DRPG.Client.Ui.MouseState mouse, ulong nowMs) { }
    }
}
