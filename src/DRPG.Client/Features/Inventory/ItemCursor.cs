using DRPG.Client.Features.Tamer;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// The item held in the mouse cursor (✅ the cursor object <c>DAT_011584ec</c>; docs/cliente/janelas.md#cursor-de-itens): picked up from a
/// bag or an equipment slot (<c>0x00b3ee30</c>, the slot is emptied at once and no packet goes out), drawn at the mouse
/// (<c>0x00b3e3d0</c>), put down with <c>C2S 0x91</c> (<c>0x00add290</c>) and settled by the server's <c>0x91</c> (<c>0x00aefe40</c>), or sent
/// back to its slot (<c>0x00b3f430</c>).
/// </summary>
public sealed partial class ItemCursor
{
    /// <summary>✅ Sounds: picked up (<c>0x00a18890(0x10, 0)</c> in <c>0x00b3ee30</c>), put down or sent back (7).</summary>
    public const int PickSound = 0x10, PutSound = 7;

    /// <summary>✅ Texts of the cursor's messages (docs/cliente/janelas.md#cursor-de-itens).</summary>
    public const int BattleText = 0xab5, ExpiredWearText = 0x59e, WrongPlaceText = 0x59f, LevelText = 0x10c0, MaleText = 0xac7,
        FemaleText = 0xac8, BattleEquipText = 0x10c3, NowText = 0xbb3, OtherTypeText = 0xe33, RegisterText = 0xeb00,
        RefusedText = 0xb90, RefusedLowLevelText = 0xabf, RefusedExpiredText = 0xb9b, RefusedExpiredWearText = 0xb91;

    /// <summary>✅ The effect codes of a record that keep an item to one sex (<c>0x00b10c90</c>: 200 male, 201 female).</summary>
    public const uint MaleOnly = 200, FemaleOnly = 201;

    /// <summary>✅ <c>0x00b0e960</c>: the D-ark card slot (0x19) sends this item back instead of equipping it.</summary>
    public const uint DarkCardRefused = 0x15f93;

    /// <summary>✅ <c>0x00b10c90</c>: ids the equipment slots refuse with <see cref="NowText"/>.</summary>
    private static bool RefusedNow(uint id) => id is >= 0x36ba and <= 0x36bd or >= 0x3a3e and <= 0x3a41 or 0x3a4e;

    /// <summary>
    /// ✅ <c>0x00add290</c> lines 18-40: while one of these windows is open nothing is put down (<see cref="RegisterText"/>, then the item
    /// goes back). None of them is drawn by this client yet.
    /// </summary>
    public static readonly int[] BlockingWindows =
    [
        0x1b, 0x5d, 0x24, 0x3a, 0x35, 0xea, 0xbc, 0xbd, 0xbe, 0xbf, 0x152, 0xa1, 0xcb, 0xdc, 0x7b, 0x107, 0x110, 0x10a, 0x112, 0x117,
        0x119, 0x133, 0x13b, 0x82, 0x118, 0x11a, 0x140, 0x176, 0x190, 0x1b4, 0xc6, 0xc9, 0xc8, 0x17e,
    ];

    /// <summary>✅ Windows that change what picking up does (<c>0x00b29b60</c>, <c>0x00b0e110</c>); none is drawn by this client yet.</summary>
    public const int ExchangeWindow = 0x16, DepositWindow = 0x12, TradeWindow = 0xd, TradeWindow2 = 0xc5, ShopWindow = 0xb5, StallWindow = 0x48,
        TamerSlotsLockWindow = 0x1b;

    private readonly Func<InventoryBags?> _bags;
    private readonly Func<CharacterDataPacket?> _character;
    private readonly WindowManager _windows;
    private readonly TextAttach _texts;
    private readonly Func<bool> _inBattle;
    private readonly Func<long> _serverNow;
    private readonly Action<int> _play;
    private readonly Action<string, byte, byte, byte> _say;
    private readonly Action<MoveItemRequest> _send;
    private readonly Action _equipmentChanged;
    private readonly ItemTable _items;
    private readonly CardInfoTable _cards;
    private readonly Action<MoveCardRequest> _sendCard;

    /// <param name="equipmentChanged">✅ <c>0x00b10fb0</c>: the Tamer Info window counts its equipment points again.</param>
    public ItemCursor(Func<InventoryBags?> bags, Func<CharacterDataPacket?> character, WindowManager windows, TextAttach texts,
        Func<bool> inBattle, Func<long> serverNow, Action<int> play, Action<string, byte, byte, byte> say, Action<MoveItemRequest> send,
        Action equipmentChanged, ItemTable items, CardInfoTable cards, Action<MoveCardRequest> sendCard)
    {
        _items = items;
        _cards = cards;
        _sendCard = sendCard;
        _equipmentChanged = equipmentChanged;
        _bags = bags;
        _character = character;
        _windows = windows;
        _texts = texts;
        _inBattle = inBattle;
        _serverNow = serverNow;
        _play = play;
        _say = say;
        _send = send;
    }

    /// <summary>✅ <c>+0x25d</c>: an item is held.</summary>
    public bool Holding { get; private set; }

    /// <summary>✅ <c>+0x2cd</c>: the held item is drawn at the mouse (an item equipped with the right button is not).</summary>
    public bool Shown { get; private set; }

    /// <summary>✅ <c>+0x260</c>: the held record.</summary>
    public ItemData Item { get; private set; } = ItemData.Empty;

    /// <summary>✅ <c>+0x2ce</c>, <c>+0x2d0</c>, <c>+0x2d2</c>: where it was picked up.</summary>
    public byte Source { get; private set; }

    public int SourceRow { get; private set; }
    public int SourceColumn { get; private set; }

    /// <summary>✅ <c>scene+0xcd4</c>: a <c>0x91</c> is out and its answer has not come; nothing is put down or sent back meanwhile.</summary>
    public bool Waiting { get; private set; }

    /// <summary>
    /// ✅ <c>0x00b29b60(row, column, 3, record)</c>, a click on a bag slot: an empty slot does nothing; in battle <see cref="BattleText"/>;
    /// otherwise the item is picked up. ❓ The checks of the trade, shop, stall and deposit windows and of the map byte
    /// <c>DAT_011584f8+0x511c98</c> are not read (those windows do not exist here yet).
    /// </summary>
    public void PickFromBag(int row, int column)
    {
        var bags = _bags();
        int index = row * ItemPlaces.BagColumns + column;
        if (HoldingCard || bags is null || index < 0 || index >= bags.Items.Length || bags.Items[index].ItemId == 0)
            return;
        if (_inBattle())
        {
            Say(BattleText, 0xff, 0xff, 0);
            return;
        }
        PickUp(bags.Items[index], ItemPlaces.Bag, row, column);
    }

    /// <summary>
    /// ✅ A click on a tamer slot with nothing held (<c>0x00b0e960</c>, <c>0x00b0e110</c>): with an item, in battle <see cref="BattleText"/>
    /// in white, otherwise the item is picked up.
    /// </summary>
    public void PickFromSlot(EquipmentSlot slot)
    {
        if (HoldingCard || _character() is not { } tamer || slot.Of(tamer) is not { ItemId: not 0 } item)
            return;
        if (_inBattle())
        {
            Say(BattleText, 0xff, 0xff, 0xff);
            return;
        }
        PickUp(item, ItemPlaces.Of(slot), 0, 0);
    }

    /// <summary>
    /// ✅ <c>0x00b3ee30</c>: the record goes to the cursor with its place, its slot is emptied (the original clears it at once) and the
    /// pick-up sound plays. No packet goes out.
    /// </summary>
    private void PickUp(ItemData item, byte place, int row, int column)
    {
        (Holding, Item, Source, SourceRow, SourceColumn, Shown) = (true, item, place, row, column, true);
        Store(place, row, column, ItemData.Empty);
        _play(PickSound);
    }

    /// <summary>
    /// ✅ A click on a tamer slot with an item held (<c>0x00b0e960</c>, <c>0x00b0e110</c>): the aura takes types 8 and 0x1b and ignores the
    /// others; the D-ark card slot sends <see cref="DarkCardRefused"/> back; every slot checks the item with <see cref="Fits"/> first.
    /// </summary>
    public void DropOnSlot(EquipmentSlot slot)
    {
        if (!Holding)
            return;
        byte place = ItemPlaces.Of(slot);
        byte? type = place == ItemPlaces.Aura
            ? Item.Type is ItemPlaces.AuraType or ItemPlaces.AuraEffectType ? Item.Type : null
            : ItemPlaces.RequiredType(place);
        if (type is not { } required || !Fits(required))
            return;
        if (place == 0x19 && Item.ItemId == DarkCardRefused)
        {
            Cancel();
            return;
        }
        Drop(place, 0, 0, ItemData.Empty);
    }

    /// <summary>
    /// ✅ <c>0x00b10c90(slot, held, type)</c>: a timed item whose time is over (<see cref="ExpiredWearText"/>), another type
    /// (<see cref="WrongPlaceText"/>), a level above the tamer's (<see cref="LevelText"/>), an item of the other sex
    /// (<see cref="MaleText"/>, <see cref="FemaleText"/>), any change in battle (<see cref="BattleEquipText"/>, and the item goes back) and
    /// a few ids (<see cref="NowText"/>) are refused. ❓ <c>0x00b2ee10</c> (846 lines of further conditions) and the ids that need
    /// <c>tamer+0x1c9</c> ≥ 6 are not read.
    /// </summary>
    internal bool Fits(byte type)
    {
        var item = Item;
        if (item.ItemId - 30_000_000u < 0x3938701u && (long)item.Amount - _serverNow() <= 0)
            return Refuse(ExpiredWearText);
        if (item.Type != type)
            return Refuse(WrongPlaceText);
        var tamer = _character();
        if (tamer is null)
            return false;
        if ((ushort)item.Level > tamer.Level)
        {
            _say(PrintfFormat.Format(_texts[LevelText], (int)(ushort)item.Level), 0xff, 0x9f, 0xec);
            return false;
        }
        foreach (var effect in item.Effects)
        {
            if ((ushort)effect.Code == MaleOnly && tamer.TamerId is 3 or 4)
                return Refuse(MaleText);
            if ((ushort)effect.Code == FemaleOnly && tamer.TamerId is 1 or 2)
                return Refuse(FemaleText);
        }
        if (_inBattle())
        {
            Refuse(BattleEquipText);
            Cancel();
            return false;
        }
        if (RefusedNow(item.ItemId))
        {
            Say(NowText, 0xff, 0xff, 0);
            return false;
        }
        return true;
    }

    private bool Refuse(int text)
    {
        Say(text, 0xff, 0x9f, 0xec);
        return false;
    }

    /// <summary>
    /// ✅ The bag's put-down (<c>0x00b128c0</c>): with the right button down the item goes back; pressed on a slot it is put down there.
    /// ❓ The deposit window's and the two special items' (<c>0x6297</c>, <c>0x6298</c>) paths are not read.
    /// </summary>
    public void DropOnBag(int row, int column)
    {
        var bags = _bags();
        int index = row * ItemPlaces.BagColumns + column;
        if (!Holding || bags is null || index < 0 || index >= bags.Items.Length)
            return;
        Drop(ItemPlaces.Bag, row, column, bags.Items[index]);
    }

    /// <summary>
    /// ✅ <c>0x00add290(place, tab, row, column, target)</c>, without the ground, deposit and exchange paths: nothing while a
    /// <c>0x91</c> is out; a blocking window refuses (<see cref="RegisterText"/>, item back); the same slot sends it back; in battle the bag
    /// refuses a target slot that holds equipment (<see cref="BattleText"/>, item back); an equipment item put on a bag slot that holds an
    /// item of another type is refused (<see cref="OtherTypeText"/>, the item stays held), as is a target of the other sex; otherwise the
    /// <c>0x91</c> goes out with the held record and the target's, and the cursor waits for the answer.
    /// </summary>
    internal void Drop(byte place, int row, int column, ItemData target)
    {
        if (Waiting || !Holding)
            return;
        if (Array.Exists(BlockingWindows, _windows.IsOpen))
        {
            Say(RegisterText, 0xff, 0xff, 0);
            Cancel();
            return;
        }
        if (place == Source && row == SourceRow && column == SourceColumn)
        {
            Cancel();
            if (place is >= 4 and <= 9 or >= 0x1a and <= 0x1c)          // ✅ 0x00add6b2
                _equipmentChanged();
            return;
        }
        if (place == ItemPlaces.Bag && _inBattle() && HoldsEquipment(target.Type))
        {
            Say(BattleText, 0xff, 0xff, 0);
            Cancel();
            return;
        }
        if (place == ItemPlaces.Bag && ItemPlaces.SlotOf(Source) is not null && target.ItemId != 0)
        {
            if (Item.Type != target.Type)
            {
                Say(OtherTypeText, 0xff, 0, 0);
                return;
            }
            if (target.Type is 0x1c or >= 0xf and <= 0x15 && OtherSex(target) is { } text)
            {
                Say(text, 0xff, 0x9f, 0xec);
                return;
            }
        }
        _send(new MoveItemRequest(new ItemMoveRoute(Source, place, SourceRow, SourceColumn, row, column), Item, target));
        Waiting = true;
    }

    /// <summary>✅ <c>0x00add6f0..0x00add7a0</c>: the bag slot types that cannot be swapped in battle.</summary>
    private static bool HoldsEquipment(byte type) => type is 1 or 2 or 9 or 0x26 or >= 0xf and <= 0x19 or 0x1c or >= 0x28 and <= 0x2d;

    private int? OtherSex(ItemData item)
    {
        if (_character() is not { } tamer)
            return null;
        foreach (var effect in item.Effects)
        {
            if ((ushort)effect.Code == MaleOnly && tamer.TamerId is 3 or 4)
                return MaleText;
            if ((ushort)effect.Code == FemaleOnly && tamer.TamerId is 1 or 2)
                return FemaleText;
        }
        return null;
    }

    /// <summary>
    /// ✅ <c>0x00b3f430</c>: unless a <c>0x91</c> is out, the held item goes back to its slot with the put-down sound and the cursor
    /// empties.
    /// </summary>
    public void Cancel()
    {
        if (Waiting || Item.Uid == 0)
            return;
        _play(PutSound);
        Store(Source, SourceRow, SourceColumn, Item);
        Clear();
    }

    /// <summary>✅ <c>0x00b3eb60</c>: the cursor empties.</summary>
    private void Clear() => (Holding, Item, Source, SourceRow, SourceColumn, Shown) = (false, ItemData.Empty, 0, 0, 0, false);

    /// <summary>
    /// ✅ The server's <c>0x91</c> (<c>0x00abe34a</c>, <c>0x00aefe40</c>), for the bag and the equipment: a refusal (item uid 0) prints its
    /// reason and sends the item back; otherwise the item goes into the target, the put-down sound plays, the cursor takes the displaced
    /// record (or empties) and an equipment source is emptied. ❓ The ground, deposit and companion places are not read.
    /// </summary>
    public void Settle(ItemMovedPacket moved)
    {
        Waiting = false;
        var route = moved.Route;
        if (moved.Item.Uid == 0)
        {
            Say(RefusalText(moved.Item), 0xff, 0x9f, 0xec);
            Cancel();
            return;
        }
        if (route.To == ItemPlaces.Bag || ItemPlaces.SlotOf(route.To) is not null)
        {
            Store(route.To, route.ToRow, route.ToColumn, moved.Item);
            if (route.To != ItemPlaces.Bag)
                _equipmentChanged();
            _play(PutSound);
            bool none = route.To == ItemPlaces.Bag ? moved.Displaced.Uid == 0 : moved.Displaced.ItemId == 0;
            if (none)
                Clear();
            else
            {
                Holding = true;                                           // ✅ 0x00b3f2a0: the place stays the first one
                Item = moved.Displaced;                                   // ✅ +0x2cd is left as it was
            }
        }
        if (ItemPlaces.SlotOf(route.From) is not null)
        {
            Store(route.From, 0, 0, ItemData.Empty);
            _equipmentChanged();
        }
    }

    /// <summary>✅ <c>0x00abe375..0x00abe476</c>: why the server refused.</summary>
    private int RefusalText(ItemData item)
    {
        if (item.ItemId - 30_000_001u <= 0x39386feu)
            return RefusedExpiredWearText;
        if (!ItemPlaces.IsEquipmentType(item.Type))
            return RefusedText;
        return _character() is { } tamer && (ushort)item.Level < tamer.Level ? RefusedExpiredText : RefusedLowLevelText;
    }

    /// <summary>✅ <c>0x00b3e3d0</c>: the held card (first) or the held item at the mouse, in place of the arrow.</summary>
    public void Draw(IRenderer renderer, ItemIcons icons, CardIcons cards, MouseState mouse, SpriteOptions options)
    {
        if (DrawCard(renderer, cards, mouse))
            return;
        if (Holding && Shown && Item.Uid != 0)
            icons.DrawHeld(renderer, Item, mouse.X, mouse.Y, _serverNow(), options);
    }

    private void Store(byte place, int row, int column, ItemData item)
    {
        if (place == ItemPlaces.Bag)
        {
            int index = row * ItemPlaces.BagColumns + column;
            if (_bags() is { } bags && index >= 0 && index < bags.Items.Length)
                bags.Items[index] = item;
            return;
        }
        if (ItemPlaces.SlotOf(place) is not { } slot || _character() is not { } tamer)
            return;
        var records = slot.IsTail ? tamer.TailEquipment : tamer.PrimaryEquipment;
        if (slot.Index < records.Length)
            records[slot.Index] = item;
    }

    private void Say(int text, byte red, byte green, byte blue) => _say(_texts[text], red, green, blue);
}
