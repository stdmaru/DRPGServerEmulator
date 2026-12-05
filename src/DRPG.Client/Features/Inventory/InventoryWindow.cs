using System.Globalization;
using System.Text;
using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// Inventory, window 4 (✅ ctor <c>0x00b11ee0</c>, vtable <c>0x0102d1e8</c>: open <c>0x00b13640</c>, close <c>0x00b133e0</c>, load
/// <c>0x00b13a30</c>, moved <c>0x00b13c80</c>, frame <c>0x00b12db0</c>; docs/cliente/janelas.md#inventário-janela-4). Two tabs, the card
/// bag and the item bag (6 × 4 slots), the BITs, ladder points, medals and coins, and the tamer's six card slots. Items are picked up
/// and put down with the <see cref="ItemCursor"/>; the bag is sorted by the <see cref="BagSorter"/>. ❓ Using an item (double click,
/// <c>0x00b9a770</c>/<c>0x00b2a130</c>), the cards' cursor, the card tooltips (<c>0x009b7bd0</c>), the medal and coin tooltips
/// (<c>0x00b28830</c>, <c>0x00b25050</c>) and the companion window <c>0x6a</c> wait for the next step.
/// </summary>
public sealed class InventoryWindow : GameWindow
{
    public const int WindowId = 4;

    /// <summary>✅ Texts: "Bag Auto-Sort", "BITs : %s", "LADDER POINT : %s", "Medal : %s", "Coin : %s".</summary>
    public const int SortText = 0x598, BitsText = 0x5a0, LadderText = 0x5a1, MedalText = 0x5a2, CoinText = 0x5a3;

    /// <summary>✅ <c>+0x900</c>: the card bag (0) or the item bag (1, the one shown first).</summary>
    public const int CardPage = 0, ItemPage = 1;

    /// <summary>✅ The background's frame 1 is mixed at 16/32 over frame 0.</summary>
    public const int GlowAlpha = 0x10;

    /// <summary>✅ <c>0x00b13a30</c>: the window's bottom-right corner sits at (0x29e, 0x1e0).</summary>
    public const int Right = 0x29e, Bottom = 0x1e0;

    /// <summary>✅ <c>0x0102d310</c> + 0xb4, 0xdb: the six bag columns; rows from 0x3c every 0x22; 34 px slots.</summary>
    internal static readonly int[] Columns = [24, 63, 102, 141, 0xb4, 0xdb];

    internal const int BagTop = 0x3c, BagStep = 0x22, BagSlot = 0x22, Rows = 4;

    /// <summary>✅ The tamer's six card slots: from (0x10, 0x128) every 0x27, 39 px.</summary>
    internal const int CardSlotLeft = 0x10, CardSlotTop = 0x128, CardSlotStep = 0x27, CardSlot = 0x27;

    /// <summary>✅ <c>0x00b12db0</c>: while the sort cools down the button draws this frame (<c>0x009b71e0(3)</c>) and reads no mouse.</summary>
    public const int SortWaitFrame = 3;

    /// <summary>✅ Orange (COLORREF) of the BITs and ladder lines.</summary>
    public const uint Orange = 0x4080ff;

    // ✅ 0x00b13a30 / 0x00b13c80: the controls' corners from the window's
    private const int CloseLeft = 0xf9, CloseTop = 6, CardTabLeft = 0xe, ItemTabLeft = 0x8a, TabTop = 0x1d, SortLeft = 0xe1, SortTop = 5;
    private const int MedalLeft = 0xa0, CoinLeft = 0x3c, MoneyButtonTop = 0xf9;
    private const int LinesLeft = 0xe, LinesRight = 0xfe, BitsTop = 0xcf, BitsBottom = 0xdd, LadderTop = 0xed, LadderBottom = 0xfb;
    private const int MedalTextLeft = 0xb8, CoinTextLeft = 0x54, MoneyTextTop = 0xfe;

    private readonly GameContext _game;
    private readonly WindowManager _windows;
    private readonly Tooltips _tooltips;
    private readonly ItemTooltip _itemTooltip;
    private readonly ItemIcons _icons;
    private readonly TextAttach _texts;
    private readonly Func<CharacterDataPacket?> _character;
    private readonly Func<InventoryBags?> _bags;
    private readonly Func<long> _serverNow;
    private readonly ItemCursor _cursor;
    private readonly BagSorter _sorter;
    private readonly ITexture[] _background;
    private readonly CardIcons _cardIcons;
    private readonly Button _close, _cardTab, _itemTab, _sort, _medal, _coin;
    private readonly Button[] _bag, _cardSlots;

    public InventoryWindow(GameContext game, UiSprites ui, WindowManager windows, Tooltips tooltips, ItemTooltip itemTooltip, ItemIcons icons, CardInfoTable cards,
        TextAttach texts, Func<CharacterDataPacket?> character, Func<InventoryBags?> bags, Func<long> serverNow, ItemCursor cursor, BagSorter sorter) : base(WindowId)
    {
        _cursor = cursor;
        _sorter = sorter;
        _game = game;
        _windows = windows;
        _tooltips = tooltips;
        _itemTooltip = itemTooltip;
        _icons = icons;
        _texts = texts;
        _character = character;
        _bags = bags;
        _serverNow = serverNow;
        _background = ui.Gui("dr2_sub_005_000");
        _cardIcons = new CardIcons(cards, ui.Load(CardIcons.Sprite));
        _close = new Button(ui.Gui("dr_friend_002"), 0, 0);
        _cardTab = new Button(ui.Gui("dr2_sub_005_001"), 0, 0);
        _itemTab = new Button(ui.Gui("dr2_sub_005_002"), 0, 0);
        _sort = new Button(ui.Gui("Inven_Arrangement_Btn"), 0, 0);
        _medal = new Button(ui.Load("Sprite\\ni_010.spr"), 0, 0);
        _coin = new Button(ui.Load("Sprite\\ni_011.spr"), 0, 0);
        _bag = [.. Enumerable.Range(0, InventoryBags.Size).Select(_ => new Button(0, 0, BagSlot, BagSlot))];
        _cardSlots = [.. Enumerable.Range(0, CharacterDataPacket.CardSlotCount).Select(_ => new Button(0, 0, CardSlot, CardSlot))];
        Width = _background.Length > 0 ? _background[0].Width : 0;
        Height = _background.Length > 0 ? _background[0].Height : 0;
        X = Right - Width;
        Y = Bottom - Height;
        Select(ItemPage);                                              // ✅ 0x00b13a30: the item tab selected, +0x900 = 1
        Place();
    }

    /// <summary>✅ vtable <c>+8</c> is <c>0x00b62700</c>, the drag of the options window.</summary>
    public override bool Movable => true;

    /// <summary>The tab shown: <see cref="CardPage"/> or <see cref="ItemPage"/>.</summary>
    public int Page { get; private set; }

    /// <summary>✅ <c>0x00b13640</c>: the controls back in place; the page stays the one last chosen.</summary>
    protected override void OnOpen() => Place();

    protected override void OnMoved() => Place();

    private void Place()
    {
        Move(_close, CloseLeft, CloseTop);
        Move(_cardTab, CardTabLeft, TabTop);
        Move(_itemTab, ItemTabLeft, TabTop);
        Move(_sort, SortLeft, SortTop);
        Move(_medal, MedalLeft, MoneyButtonTop);
        Move(_coin, CoinLeft, MoneyButtonTop);
        for (int i = 0; i < _bag.Length; i++)
            Move(_bag[i], Columns[i % Columns.Length], BagTop + i / Columns.Length * BagStep);
        for (int i = 0; i < _cardSlots.Length; i++)
            Move(_cardSlots[i], CardSlotLeft + i * CardSlotStep, CardSlotTop);
    }

    private void Move(Button button, int left, int top) => (button.X, button.Y) = (X + left, Y + top);

    /// <summary>✅ <c>0x00b12db0</c>: the chosen tab draws frame 3 in every state, the other its usual frames.</summary>
    private void Select(int page)
    {
        Page = page;
        var (chosen, other) = page == CardPage ? (_cardTab, _itemTab) : (_itemTab, _cardTab);
        for (int state = 0; state < 4; state++)
        {
            chosen.SetFrame(state, 3);
            other.SetFrame(state, state);
        }
    }

    /// <summary>✅ <c>0x00b12db0</c>, in its order.</summary>
    public override void Frame(IRenderer renderer, MouseState mouse, ulong nowMs)
    {
        if (_background.Length > 0)
        {
            renderer.Draw(_background[0], X, Y);
            if (_background.Length > 1)
                _game.SpriteOptions.DrawBlended(renderer, _background[1], X, Y, GlowAlpha);
        }
        _close.Draw(renderer);
        _close.Update(mouse);
        if (_close.Clicked)
        {
            Close();                                                   // ✅ the vtable's close: no sound
            return;
        }
        _cardTab.Draw(renderer);
        _cardTab.Update(mouse);
        if (_cardTab.Clicked)
            Select(CardPage);
        _itemTab.Draw(renderer);
        _itemTab.Update(mouse);
        if (_itemTab.Clicked)
            Select(ItemPage);
        DrawSort(renderer, mouse, nowMs);

        var tamer = _character();
        DrawMoney(renderer, mouse, tamer);
        var bags = _bags();
        if (tamer is not null)
            DrawCardSlots(renderer, tamer.CardSlots);
        if (Page == CardPage)
            DrawCards(renderer, mouse, bags?.Cards ?? []);
        else
            DrawItems(renderer, mouse, bags?.Items ?? []);
        RunCardSlots(mouse);
    }

    /// <summary>
    /// ✅ The sort button: for a second after a sort it draws <see cref="SortWaitFrame"/> and reads no mouse; otherwise its tooltip
    /// "Bag Auto-Sort" (yellow on a <c>w_panel</c> cut, 3 px left of and 15 px over the mouse) and a click sorts the page's bag
    /// (<see cref="BagSorter"/>).
    /// </summary>
    private void DrawSort(IRenderer renderer, MouseState mouse, ulong nowMs)
    {
        if (_sorter.CoolingDown(nowMs))
        {
            _sort.Disable();
            _sort.DrawFrame(renderer, SortWaitFrame);
            return;
        }
        _sort.Draw(renderer);
        _sort.Update(mouse);
        if (_sort.IsHot(mouse))
        {
            string tip = _texts[SortText];
            int width = _tooltips.Measure(renderer, tip);
            _tooltips.DrawPanelRect(renderer, _game.SpriteOptions, mouse.X - 3, mouse.Y - 0xf, width + 4, 0x14, 0x10);
            _game.Text.Draw(renderer, tip, mouse.X, mouse.Y - 10, UiText.Yellow, shadow: true);
            if (_sort.Clicked)
                _sorter.Sort(Page, nowMs);
        }
    }

    /// <summary>
    /// ✅ BITs (<c>%.f</c>) and ladder points right-aligned in orange (<c>DrawText</c> <c>DT_RIGHT</c>); medals and coins white at their
    /// icons, all grouped by thousands (<c>0x00b31150</c>, <c>0x00b31080</c>).
    /// </summary>
    private void DrawMoney(IRenderer renderer, MouseState mouse, CharacterDataPacket? tamer)
    {
        var text = _game.Text;
        double bits = tamer?.Bits ?? 0;
        DrawRight(renderer, PrintfFormat.Format(_texts[BitsText], Grouped(bits.ToString("F0", CultureInfo.InvariantCulture))), BitsTop);
        DrawRight(renderer, PrintfFormat.Format(_texts[LadderText], Grouped(unchecked((int)(tamer?.LadderPoints ?? 0)).ToString(CultureInfo.InvariantCulture))), LadderTop);
        text.Draw(renderer, PrintfFormat.Format(_texts[MedalText], Grouped((tamer?.Medals ?? 0).ToString(CultureInfo.InvariantCulture))),
            X + MedalTextLeft, Y + MoneyTextTop, UiText.White, shadow: false);
        _medal.Update(mouse);
        _medal.Draw(renderer);
        text.Draw(renderer, PrintfFormat.Format(_texts[CoinText], Grouped((tamer?.Coins ?? 0).ToString(CultureInfo.InvariantCulture))),
            X + CoinTextLeft, Y + MoneyTextTop, UiText.White, shadow: false);
        _coin.Update(mouse);
        _coin.Draw(renderer);
    }

    private void DrawRight(IRenderer renderer, string line, int top)
    {
        int width = _game.Text.Measure(renderer, line).Width;
        _game.Text.Draw(renderer, line, X + LinesRight - width, Y + top, Orange, shadow: false);
    }

    /// <summary>
    /// ✅ <c>0x00b31080</c>: a comma every three characters from the right, the sign counted as one (so "-123" reads "-,123").
    /// </summary>
    internal static string Grouped(string digits)
    {
        var reversed = new StringBuilder();
        int count = 1;
        for (int i = digits.Length - 1; i >= 0; i--)
        {
            reversed.Append(digits[i]);
            if (count == 3 && i != 0)
            {
                reversed.Append(',');
                count = 0;
            }
            count++;
        }
        var chars = reversed.ToString().ToCharArray();
        Array.Reverse(chars);
        return new string(chars);
    }

    /// <summary>✅ <c>0x00b124b0</c>: the six card slots, with the count right-aligned 0x1e in and 2 down when above 1.</summary>
    private void DrawCardSlots(IRenderer renderer, CardData[] slots)
    {
        for (int i = 0; i < _cardSlots.Length && i < slots.Length; i++)
        {
            if (slots[i].CardId == 0)
                continue;
            DrawCard(renderer, slots[i], _cardSlots[i].X, _cardSlots[i].Y);
            if ((short)slots[i].Stack > 1)
                DrawCount(renderer, ((short)slots[i].Amount).ToString(CultureInfo.InvariantCulture), _cardSlots[i].X + 0x1e, _cardSlots[i].Y + 2);
        }
    }

    /// <summary>
    /// ✅ <c>0x00b12580</c>: the card bag, then each slot: with a card and nothing held a click picks it up; with a card held (and no item)
    /// a press puts it down (not while the exchange window 0x16 is open); the right button sends it back.
    /// </summary>
    private void DrawCards(IRenderer renderer, MouseState mouse, CardData[] cards)
    {
        for (int i = 0; i < _bag.Length && i < cards.Length; i++)
        {
            if (cards[i].CardId == 0)
                continue;
            DrawCard(renderer, cards[i], _bag[i].X, _bag[i].Y);
            if ((short)cards[i].Stack > 1)
                DrawCount(renderer, ((short)cards[i].Amount).ToString(CultureInfo.InvariantCulture), _bag[i].X + 0x1f, _bag[i].Y);
        }
        for (int i = 0; i < _bag.Length; i++)
        {
            var slot = _bag[i];
            int row = i / Columns.Length, column = i % Columns.Length;
            slot.Update(mouse);
            if (slot.IsHot(mouse) && i < cards.Length && cards[i].CardId != 0 && !_cursor.HoldsAnything && slot.Clicked)
            {
                slot.ClearClick();
                _cursor.PickCardFromBag(row, column);                  // ✅ 0x009b7820 (❓ the card tooltip 0x009b7bd0)
            }
            if (_cursor.HoldingCard && !_cursor.Holding && slot.PressedOn && !_windows.IsOpen(ItemCursor.ExchangeWindow))
            {
                slot.ClearClick();
                _cursor.DropCardOnBag(row, column);
            }
            if (_cursor.HoldingCard && mouse.RightDown)
            {
                _cursor.CancelCard();                                  // ✅ 0x00b3f2d0
                mouse.UseRight();
            }
        }
    }

    /// <summary>
    /// ✅ <c>0x00b137e0</c>: each card slot reads the mouse; with nothing held a click picks its card up, with something held a click puts
    /// the card down there (<see cref="ItemCursor.PickCardFromSlot"/>, <see cref="ItemCursor.DropCardOnSlot"/>). ❓ The card tooltips and
    /// the scene flag <c>+0x348</c>.
    /// </summary>
    private void RunCardSlots(MouseState mouse)
    {
        for (int i = 0; i < _cardSlots.Length; i++)
        {
            var slot = _cardSlots[i];
            slot.Update(mouse);
            if (!slot.Clicked)
                continue;
            slot.ClearClick();
            if (_cursor.HoldsAnything)
                _cursor.DropCardOnSlot(i);
            else
                _cursor.PickCardFromSlot(i);
        }
    }

    /// <summary>
    /// ✅ <c>0x00b128c0</c>: the item bag with the counts ("T" for a timed item, stack above 1000), then for each slot: under the mouse,
    /// with an item and nothing held, the tooltip at its corner + (0x20, −4) unless a window above covers it (<c>0x00b13430</c>) and a
    /// click picks the item up (<c>0x00b29b60</c>) and the right button equips it (<see cref="ItemCursor.EquipFromBag"/>); with an item held, a press on the slot puts it down (<c>0x00add290</c>; not while the
    /// exchange window 0x16 is open) and the right button sends it back (<c>0x00b3f430</c>).
    /// </summary>
    private void DrawItems(IRenderer renderer, MouseState mouse, ItemData[] items)
    {
        long now = _serverNow();
        for (int i = 0; i < _bag.Length && i < items.Length; i++)
        {
            var item = items[i];
            if (item.ItemId == 0)
                continue;
            _icons.Draw(renderer, item, _bag[i].X, _bag[i].Y, now, _game.SpriteOptions);
            if (item.Stack > 1)
                DrawCount(renderer, item.Stack < 1001 ? unchecked((int)item.Amount).ToString(CultureInfo.InvariantCulture) : "T", _bag[i].X + 0x1f, _bag[i].Y);
        }
        for (int i = 0; i < _bag.Length; i++)
        {
            var slot = _bag[i];
            int row = i / Columns.Length, column = i % Columns.Length;
            slot.Update(mouse);
            if (slot.IsHot(mouse) && i < items.Length && items[i].Uid != 0 && !_cursor.HoldsAnything)
            {
                if (!_windows.CoveredAbove(this, slot.X, slot.Y, slot.Width, slot.Height))
                    _itemTooltip.Draw(renderer, items[i], slot.X + 0x20, slot.Y - 4, now);
                if (slot.Clicked)
                {
                    slot.ClearClick();
                    _cursor.PickFromBag(row, column);
                }
                // ✅ 0x00b128c0: the right button equips (0x00b2a130); ❓ 0x00b9a770 first offers it to the windows that take it
                if (slot.RightClicked)
                {
                    slot.ClearClick();
                    _cursor.EquipFromBag(row, column);
                }
            }
            if (_cursor.HoldsAnything && slot.PressedOn && !_windows.IsOpen(ItemCursor.ExchangeWindow))
            {
                slot.ClearClick();
                if (_cursor.HoldingCard)
                    _cursor.CancelCard();                              // ✅ 0x00b128c0: a card held goes back (0x00b3f2d0)
                else
                    _cursor.DropOnBag(row, column);
            }
            if (_cursor.Holding && mouse.RightDown)
            {
                _cursor.Cancel();
                mouse.UseRight();
            }
        }
    }

    /// <summary>✅ <c>0x009b8ac0</c>: <c>Sprite\nc_001.spr</c> frame <c>Card_Info+0x3c</c>. ❓ Byte 74 of the record blends it at 7/32.</summary>
    private void DrawCard(IRenderer renderer, CardData card, int x, int y) => _cardIcons.Draw(renderer, card, x, y);

    /// <summary>✅ White, no shadow, its right edge at <paramref name="right"/>.</summary>
    private void DrawCount(IRenderer renderer, string count, int right, int top) =>
        _game.Text.Draw(renderer, count, right - _game.Text.Measure(renderer, count).Width, top, UiText.White, shadow: false);
}
