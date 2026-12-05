using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// The card held in the cursor (✅ the same cursor object: <c>+0x324</c> a card is held, <c>+0x2d8</c> its record, <c>+0x326</c> its
/// place, <c>+0x328/+0x32a</c> row and column; docs/cliente/janelas.md#cursor-de-cards): picked up from the card bag (place 3) or a card
/// slot (place 2) by <c>0x00b3ecc0</c>, put down with <c>C2S 0x90</c> (<c>0x00ad6730</c>), settled by the server's <c>0x90</c>
/// (<c>0x00abe290</c>, <c>0x00aed560</c>) or sent back (<c>0x00b3f2d0</c>).
/// </summary>
public sealed partial class ItemCursor
{
    /// <summary>✅ The card places of <c>0x00b3ecc0</c>: the six card slots and the card bag.</summary>
    public const byte CardSlots = 2, CardBag = 3;

    /// <summary>✅ Texts of the card cursor (<c>0x009b7820</c>, <c>0x00b137e0</c>, <c>0x00ad6730</c>, <c>0x00abe290</c>).</summary>
    public const int ShopCardText = 0xe97, ExchangeCardText = 0xe98, DepositCardText = 0x5aa, ItemHeldText = 0x597,
        CardWindowText = 0xe1f, CardWindow2Text = 0xe20, CardTradeText = 0xe21, CardRefusedText = 0xb90, CardGroundRefusedText = 0xb8f;

    /// <summary>✅ <c>0x00ad6730</c>: the windows that refuse a put-down, by the text they say (yellow, the card goes back).</summary>
    public static readonly int[] CardWindows = [0x1b, 0x5d, 0x24, 0x3a, 0x35, 0xea, 0xbc, 0xbd, 0xbe, 0xbf];

    public static readonly int[] CardWindows2 =
    [
        0xa1, 0xcb, 0xdc, 0x7b, 0x107, 0x110, 0x10a, 0x112, 0x117, 0x119, 0x133, 0x13b, 0x82, 0x118, 0x11a, 0x140, 0x176, 0x190, 0x1b4,
    ];

    public static readonly int[] CardTradeWindows = [0xc6, 0xc9, 0xc8];

    /// <summary>✅ <c>0x00b137e0</c>: while this window is open the card slots read no click.</summary>
    public const int CardSlotsLockWindow = 0x42;

    /// <summary>✅ <c>0x00b137e0</c>: with the deposit window open these cards stay in their slot (<see cref="DepositCardText"/>).</summary>
    public static bool KeptOutOfDeposit(uint id) => id is 0x4a or 0x40 or 0x77 or 0x78 or 0x79 or 10000 or 0x2711 or 0x62 or 0x7a;

    /// <summary>✅ <c>+0x324</c>: a card is held.</summary>
    public bool HoldingCard { get; private set; }

    /// <summary>✅ <c>+0x2d8</c>: the held card.</summary>
    public CardData Card { get; private set; } = CardData.Empty;

    /// <summary>✅ <c>+0x326</c>, <c>+0x328</c>, <c>+0x32a</c>: where it was picked up.</summary>
    public byte CardSource { get; private set; }

    public int CardSourceRow { get; private set; }
    public int CardSourceColumn { get; private set; }

    /// <summary>✅ <c>scene+0xcd3</c>: a <c>0x90</c> is out and its answer has not come; nothing is put down meanwhile.</summary>
    public bool CardWaiting { get; private set; }

    /// <summary>✅ <c>cursor+0x25d</c>: an item or a card is held.</summary>
    public bool HoldsAnything => Holding || HoldingCard;

    /// <summary>
    /// ✅ <c>0x009b7820(row, column, 3, card)</c>, a click on a card of the bag with nothing held: a card without a table row does nothing;
    /// in battle <see cref="BattleText"/> in white; the shop (0xb5), exchange (0x16), deposit (0x12) and 0x1d4 windows refuse in yellow;
    /// otherwise it is picked up. ❓ The trade windows' path (0xc, 0xc5), the map bytes (−6 <c>0xe94</c>, −0x37 <c>0x595</c>) and the card
    /// flags (<c>+0x58</c>, <c>+0x59</c>) that let a card through the exchange and the deposit are not read.
    /// </summary>
    public void PickCardFromBag(int row, int column)
    {
        var bags = _bags();
        int index = row * ItemPlaces.BagColumns + column;
        if (HoldsAnything || bags is null || index < 0 || index >= bags.Cards.Length)
            return;
        var card = bags.Cards[index];
        if (card.CardId == 0 || _cards.Find(card.CardId) is null)
            return;
        if (_inBattle())
        {
            Say(BattleText, 0xff, 0xff, 0xff);
            return;
        }
        int? text = null;
        if (_windows.IsOpen(ShopWindow))
            text = ShopCardText;
        else if (_windows.IsOpen(ExchangeWindow))
            text = ExchangeCardText;
        else if (_windows.IsOpen(DepositWindow))
            text = DepositCardText;
        else if (_windows.IsOpen(0x1d4))
            text = Window1d4EquipText;
        if (text is { } refused)
        {
            Say(refused, 0xff, 0xff, 0);
            return;
        }
        PickUpCard(card, CardBag, row, column);
    }

    /// <summary>
    /// ✅ <c>0x00b137e0</c>, a click on a card slot with nothing held (not with window <see cref="CardSlotsLockWindow"/> or the exchange
    /// window open): in battle <see cref="BattleText"/> in white; with the deposit window
    /// open the cards of <see cref="KeptOutOfDeposit"/> say <see cref="DepositCardText"/> in yellow; otherwise it is picked up.
    /// ❓ The map byte −0x37 (<c>0x595</c>) is not read.
    /// </summary>
    public void PickCardFromSlot(int slot)
    {
        if (HoldsAnything || _windows.IsOpen(CardSlotsLockWindow) || _windows.IsOpen(ExchangeWindow) || _character() is not { } tamer
            || slot < 0 || slot >= tamer.CardSlots.Length)
            return;
        var card = tamer.CardSlots[slot];
        if (card.Uid == 0)
            return;
        if (_inBattle())
        {
            Say(BattleText, 0xff, 0xff, 0xff);
            return;
        }
        if (_windows.IsOpen(DepositWindow) && KeptOutOfDeposit(card.CardId))
        {
            Say(DepositCardText, 0xff, 0xff, 0);
            Cancel();
            return;
        }
        PickUpCard(card, CardSlots, 0, slot);
    }

    /// <summary>✅ <c>0x00b3ecc0</c>: the card goes to the cursor with its place, its slot is emptied and the pick-up sound plays.</summary>
    private void PickUpCard(CardData card, byte place, int row, int column)
    {
        (HoldingCard, Card, CardSource, CardSourceRow, CardSourceColumn) = (true, card, place, row, column);
        StoreCard(place, row, column, CardData.Empty);
        _play(PickSound);
    }

    /// <summary>
    /// ✅ A click on a card slot with something held (<c>0x00b137e0</c>): an item says <see cref="ItemHeldText"/> in pink, a battle
    /// <see cref="BattleText"/> in white; otherwise the card is put down there (the target is sent as zeros).
    /// </summary>
    public void DropCardOnSlot(int slot)
    {
        if (_windows.IsOpen(CardSlotsLockWindow))
            return;
        if (Holding)
        {
            Say(ItemHeldText, 0xff, 0x9f, 0xec);
            return;
        }
        if (!HoldingCard)
            return;
        if (_inBattle())
        {
            Say(BattleText, 0xff, 0xff, 0xff);
            return;
        }
        DropCard(CardSlots, 0, slot, CardData.Empty);
    }

    /// <summary>✅ A press on a card bag slot with a card held (<c>0x00b12580</c>; not with the exchange window 0x16): put down there.</summary>
    public void DropCardOnBag(int row, int column)
    {
        var bags = _bags();
        int index = row * ItemPlaces.BagColumns + column;
        if (!HoldingCard || Holding || bags is null || index < 0 || index >= bags.Cards.Length)
            return;
        DropCard(CardBag, row, column, bags.Cards[index]);
    }

    /// <summary>
    /// ✅ <c>0x00ad6730(place, tab, row, column, target)</c> for the card slots and the card bag: nothing while a <c>0x90</c> is out; the
    /// windows of <see cref="CardWindows"/>, <see cref="CardWindows2"/>, <see cref="CardTradeWindows"/> and 0x17e refuse in yellow and the
    /// card goes back; the same slot sends it back; otherwise <c>C2S 0x90</c> goes out with the held card and the target's, and the cursor
    /// waits. ❓ The ground, warehouse (10), companion (0x29..0x2f) and deposit (0x12) paths and the tab byte (<c>tamer+0xc074</c>) are not read.
    /// </summary>
    internal void DropCard(byte place, int row, int column, CardData target)
    {
        if (CardWaiting || !HoldingCard)
            return;
        int? text = null;
        if (Array.Exists(CardWindows, _windows.IsOpen))
            text = CardWindowText;
        else if (Array.Exists(CardWindows2, _windows.IsOpen))
            text = CardWindow2Text;
        else if (Array.Exists(CardTradeWindows, _windows.IsOpen))
            text = CardTradeText;
        else if (_windows.IsOpen(0x17e))
            text = RegisterText;
        if (text is { } refused)
        {
            Say(refused, 0xff, 0xff, 0);
            CancelCard();
            return;
        }
        if (place == CardSource && row == CardSourceRow && column == CardSourceColumn)
        {
            CancelCard();
            return;
        }
        _sendCard(new MoveCardRequest(new ItemMoveRoute(CardSource, place, CardSourceRow, CardSourceColumn, row, column), Card, target));
        CardWaiting = true;
    }

    /// <summary>
    /// ✅ <c>0x00b3f2d0</c>: the held card goes back to its slot (the put-down sound when there is one) and the cursor empties. Unlike the
    /// item's it does not wait for an answer that is out.
    /// </summary>
    public void CancelCard()
    {
        if (!HoldingCard)
            return;
        if (Card.Uid != 0)
            _play(PutSound);
        StoreCard(CardSource, CardSourceRow, CardSourceColumn, Card);
        ClearCard();
    }

    /// <summary>✅ <c>0x00b3eb20</c>: the card cursor empties.</summary>
    private void ClearCard() => (HoldingCard, Card, CardSource, CardSourceRow, CardSourceColumn) = (false, CardData.Empty, 0, 0, 0);

    /// <summary>
    /// ✅ The server's <c>0x90</c> (<c>0x00abe290</c>): a card uid of 0 is a refusal (<see cref="CardRefusedText"/> in pink,
    /// <see cref="CardGroundRefusedText"/> from the ground) and the card goes back. Otherwise <c>0x00aed560</c>: the card is written into
    /// the target, the put-down sound plays, the cursor takes the card the target held (the place stays the first one, <c>0x00b3f240</c>)
    /// or empties, and the source is emptied.
    /// </summary>
    public void SettleCard(CardMovedPacket moved)
    {
        CardWaiting = false;
        var route = moved.Route;
        if (moved.Card.Uid == 0)
        {
            Say(route.From == ItemPlaces.Ground ? CardGroundRefusedText : CardRefusedText, 0xff, 0x9f, 0xec);
            CancelCard();
            return;
        }
        if (route.To is CardSlots or CardBag)
        {
            StoreCard(route.To, route.ToRow, route.ToColumn, moved.Card);
            _play(PutSound);
            if (moved.Displaced.Uid == 0)
                ClearCard();
            else
            {
                HoldingCard = true;
                Card = moved.Displaced;
            }
        }
        StoreCard(route.From, route.FromRow, route.FromColumn, CardData.Empty);
    }

    /// <summary>✅ <c>0x00b3e3d0</c>: the held card at the mouse − 16 (<c>0x009b8ac0</c>), before any held item.</summary>
    private bool DrawCard(IRenderer renderer, CardIcons cards, MouseState mouse)
    {
        if (!HoldingCard || Card.Uid == 0)
            return false;
        cards.Draw(renderer, Card, mouse.X - 16, mouse.Y - 16);
        return true;
    }

    private void StoreCard(byte place, int row, int column, CardData card)
    {
        switch (place)
        {
            case CardSlots:
                if (_character() is { } tamer && column >= 0 && column < tamer.CardSlots.Length)
                    tamer.CardSlots[column] = card;
                break;
            case CardBag:
                int index = row * ItemPlaces.BagColumns + column;
                if (_bags() is { } bags && index >= 0 && index < bags.Cards.Length)
                    bags.Cards[index] = card;
                break;
        }
    }
}
