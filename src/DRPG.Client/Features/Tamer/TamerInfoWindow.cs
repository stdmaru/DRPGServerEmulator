using DRPG.Client.Features.Inventory;
using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Tamer;

/// <summary>
/// Tamer Info, window 1 (✅ ctor <c>0x00b0d380</c>, vtable <c>0x0102d0fc</c>: load <c>0x00b11480</c>, open <c>0x00b11360</c>, moved
/// <c>0x00b11a60</c>, frame <c>0x00b0ff20</c>; docs/cliente/janelas.md#tamer-info-janela-1). The first menu button opens it: the
/// tamer's portrait, name, class, level, fame, record, rank, EXP, pet, equipment points and the 29 equipment slots with their icons.
/// ❓ Picking a slot's item up (<c>0x00b3ee30</c>) waits for the inventory's cursor.
/// </summary>
public sealed class TamerInfoWindow : GameWindow
{
    public const int WindowId = 1;

    /// <summary>✅ <c>0x00b10734</c>: the window the title button opens and closes.</summary>
    public const int TitleWindow = 0x105;

    /// <summary>✅ The texts: class titles, "(%d Points)", "(Win %d Lose %d)", "%d%% (Win %d Lose %d)", "%d/%d %0.f %%", pet names, "Digizoid", rank names.</summary>
    public const int ClassTitles = 0x10d1, PointsText = 0x10b8, RankedRecordText = 0x10b9, RecordText = 0x10ba, ExpText = 0x10bb,
        PetNames = 0x10bc, DigizoidText = 0xefe, RankNames = 0xebd;

    /// <summary>✅ The background's frame 1 is mixed at 16/32 over frame 0.</summary>
    public const int GlowAlpha = 0x10;

    /// <summary>✅ The tooltip of the EXP and pet HP bars: white on an opaque dark blue, 4 px left of and 12 px over the mouse.</summary>
    public const uint TooltipBackground = 0x733a00;

    /// <summary>✅ <c>0x00b10966</c>: the pet's HP is out of 5000.</summary>
    public const int PetMaxHp = 5000;

    private const int RaisedBy = 20;

    // ✅ 0x00b11480 / 0x00b0ff20: every control and text from the window's corner
    private const int CloseLeft = 0xf9, CloseTop = 3, TitleLeft = 0xa, TitleTop = 0x8d, ExpLeft = 0x55, ExpTop = 0x53;
    private const int PetLeft = 0x97, PetTop = 0x17, PetHpLeft = 0x97, PetHpTop = 0x3c;
    private const int PortraitLeft = 0x10, PortraitTop = 0x47, NameLeft = 0xf, NameTop = 0x24, ClassLeft = 0xf, ClassTop = 0x33;
    private const int ClassTitleLeft = 0x1f, ClassTitleTop = 0x36, NumbersLeft = 0x76, LevelTop = 0x63, FameTop = 0x73;
    private const int PointsLeft = 0x97, PointsTop = 0x93, RankedLeft = 0x84, RankedTop = 0xa2, RecordTop = 0x83;
    private const int RankLeft = 0x75, RankTop = 0x90, RankRight = 0x83, RankBottom = 0xa0, RankTipLeft = 0x82, RankTipTop = 0x89;
    private const int PetNameLeft = 0xc2, PetNameTop = 0x1b, PetHpTextTop = 0x2d, EquipmentPointsLeft = 0x38, EquipmentPointsTop = 0xc2;
    private const int TipLeft = -4, TipTop = -12, RankTipHeight = 0x12, RankTipPadding = 5, RankTipAlpha = 0x20;

    /// <summary>✅ <c>0x00b11360</c>: the offsets <c>+0x180</c>, <c>+0x184</c>, <c>+0x188</c> added to the level/fame, rank and record columns.</summary>
    private const int LevelShift = 5, RankShift = 0xf, RecordShift = 0x19;

    /// <summary>✅ <c>0x00b10fa0..</c>: the pet's icon frame: 2 without HP, 1 below 1000, 0 otherwise.</summary>
    internal static int PetFrame(uint hp) => hp == 0 ? 2 : hp < 1000 ? 1 : 0;

    /// <summary>✅ The piece of <see cref="PetNames"/> for each pet type (4 → 0, 1 → 1, 2 → 2, 3 → 3, 5 → 4), −1 for none.</summary>
    internal static int PetNameIndex(uint type) => type switch { 4 => 0, 1 => 1, 2 => 2, 3 => 3, 5 => 4, _ => -1 };

    /// <summary>✅ <c>0x00b0ff20</c>: the bars are frame 0 cut to <c>(int)((w − 1) · rate / 100 + 1)</c> (<c>DAT_01006cec</c>, <c>DAT_01006ce8</c>).</summary>
    internal static int BarWidth(int width, float rate) => (int)((width - 1) * rate / 100f + 1f);

    /// <summary>✅ The 29 slots (<c>0x00b11480</c>) in the order <c>0x00b0e960</c> then <c>0x00b0e110</c> draw them: corner and record.</summary>
    internal static readonly (int Left, int Top, EquipmentSlot Slot)[] Slots =
    [
        (0x97, 0xb5, EquipmentSlot.Primary(0)), (0xbb, 0xb5, EquipmentSlot.Primary(1)), (0xde, 0xb5, EquipmentSlot.Primary(2)),
        (0x97, 0xda, EquipmentSlot.Primary(3)), (0xbb, 0xda, EquipmentSlot.Primary(4)), (0xde, 0xda, EquipmentSlot.Primary(5)),
        (0x97, 0x16b, EquipmentSlot.Tail(0)), (0xbb, 0x170, EquipmentSlot.Tail(1)),
        (0x97, 0xfd, EquipmentSlot.Tail(10)), (0xbb, 0xfd, EquipmentSlot.Tail(11)), (0xde, 0xfd, EquipmentSlot.Tail(12)),
        (0xe1, 0x170, EquipmentSlot.Tail(13)), (0x97, 0x121, EquipmentSlot.Tail(14)), (0xbb, 0x121, EquipmentSlot.Tail(15)),
        (0xde, 0x121, EquipmentSlot.Tail(16)), (0x17, 0x16e, EquipmentSlot.Tail(17)), (0x3a, 0x16e, EquipmentSlot.Tail(18)),
        (0x5d, 0x16e, EquipmentSlot.Tail(19)), (0x10, 0xac, EquipmentSlot.Tail(20)), (0x97, 0x146, EquipmentSlot.Tail(21)),
        (0x17, 0x11f, EquipmentSlot.Tail(22)),
        (0x3a, 0xd9, EquipmentSlot.Tail(8)), (0x17, 0xfc, EquipmentSlot.Tail(7)), (0x3a, 0xfc, EquipmentSlot.Tail(6)),
        (0x5d, 0x11f, EquipmentSlot.Tail(5)), (0x3a, 0x11f, EquipmentSlot.Tail(4)), (0x17, 0x142, EquipmentSlot.Tail(3)),
        (0x3a, 0x142, EquipmentSlot.Tail(2)), (0x60, 0xde, EquipmentSlot.Tail(9)),
    ];

    private const int SlotSize = 0x20;

    private readonly GameContext _game;
    private readonly WindowManager _windows;
    private readonly Tooltips _tooltips;
    private readonly ItemIcons _icons;
    private readonly ItemTooltip _itemTooltip;
    private readonly ItemTable _items;
    private readonly TextAttach _texts;
    private readonly Func<CharacterDataPacket?> _character;
    private readonly Func<long> _serverNow;
    private readonly Action<int> _playTamerAnimation;
    private readonly UiSprites _ui;
    private readonly ITexture[] _background, _expBar, _petHpBar, _rankIcons;
    private readonly Button _close, _title, _exp, _pet, _petHp;
    private readonly Button[] _slots;
    private readonly ItemCursor _cursor;
    private int _equipmentPoints, _petClicks;

    public TamerInfoWindow(GameContext game, UiSprites ui, WindowManager windows, Tooltips tooltips, ItemIcons icons, ItemTooltip itemTooltip, ItemTable items, TextAttach texts,
        Func<CharacterDataPacket?> character, Func<long> serverNow, Action<int> playTamerAnimation, ItemCursor cursor) : base(WindowId)
    {
        _cursor = cursor;
        _game = game;
        _ui = ui;
        _windows = windows;
        _tooltips = tooltips;
        _icons = icons;
        _itemTooltip = itemTooltip;
        _items = items;
        _texts = texts;
        _character = character;
        _serverNow = serverNow;
        _playTamerAnimation = playTamerAnimation;
        _background = ui.Gui("dr2_sub_000_000");
        _expBar = ui.Gui("dr2_sub_000_001");
        _petHpBar = ui.Gui("dr2_sub_000_002");
        _rankIcons = ui.Load("interface\\draw_Tamer_class_Digi.spr");
        _close = new Button(ui.Gui("dr_friend_002"), 0, 0);
        _title = new Button(ui.Gui("dr_title_000"), 0, 0);
        _exp = new Button(_expBar, 0, 0);
        _petHp = new Button(_petHpBar, 0, 0);
        _pet = new Button(0, 0, SlotSize, SlotSize);
        _slots = [.. Slots.Select(_ => new Button(0, 0, SlotSize, SlotSize))];
        Width = _background.Length > 0 ? _background[0].Width : 0;
        Height = _background.Length > 0 ? _background[0].Height : 0;
        X = (IRenderer.FrameWidth - Width) / 2;
        Y = (IRenderer.FrameHeight - Height) / 2 - RaisedBy;
        Place();
    }

    /// <summary>✅ Same <c>Window</c> row flags as the options window, which is dragged by its background; vtable <c>+0x24</c> moves the controls.</summary>
    public override bool Movable => true;

    /// <summary>✅ <c>0x00b11360</c>: the controls back in place and the equipment points summed again (<c>0x00b10fb0</c>).</summary>
    protected override void OnOpen()
    {
        Place();
        _equipmentPoints = EquipmentPoints(_character(), _items);
    }

    protected override void OnMoved() => Place();

    /// <summary>✅ <c>0x00b10fb0</c>: the equipment points summed again (after the server's <c>0x91</c> moved an equipped item).</summary>
    public void RecountPoints() => _equipmentPoints = EquipmentPoints(_character(), _items);

    /// <summary>✅ <c>0x00b10fb0</c>: the <c>+0x90</c> points (<see cref="ItemInfo.EquipmentPoints"/>) of every equipped item.</summary>
    internal static int EquipmentPoints(CharacterDataPacket? character, ItemTable items)
    {
        if (character is null)
            return 0;
        int sum = 0;
        foreach (var (_, _, slot) in Slots)
        {
            if (slot.Of(character) is { ItemId: not 0 } item && items.Find(item.ItemId) is { } info)
                sum += info.EquipmentPoints;
        }
        return sum;
    }

    private void Place()
    {
        Move(_close, CloseLeft, CloseTop);
        Move(_title, TitleLeft, TitleTop);
        Move(_exp, ExpLeft, ExpTop);
        Move(_pet, PetLeft, PetTop);
        Move(_petHp, PetHpLeft, PetHpTop);
        for (int i = 0; i < _slots.Length; i++)
            Move(_slots[i], Slots[i].Left, Slots[i].Top);
    }

    private void Move(Button button, int left, int top) => (button.X, button.Y) = (X + left, Y + top);

    /// <summary>✅ <c>0x00b0ff20</c>, in its order.</summary>
    public override void Frame(IRenderer renderer, MouseState mouse, ulong nowMs)
    {
        var options = _game.SpriteOptions;
        if (_background.Length > 0)
        {
            renderer.Draw(_background[0], X, Y);
            if (_background.Length > 1)
                options.DrawBlended(renderer, _background[1], X, Y, GlowAlpha);
        }
        _close.Draw(renderer);
        _close.Update(mouse);
        if (_close.Clicked)
        {
            Close();                                                   // ✅ the vtable's close: no sound
            return;
        }
        if (_character() is not { } tamer)
            return;
        var texts = _texts;
        var text = _game.Text;

        Portrait(renderer, tamer.TamerId);
        text.Draw(renderer, tamer.Name, X + NameLeft, Y + NameTop, FieldHud.Yellow, shadow: false);
        DrawFrame(renderer, _ui.Load("interface\\draw_tamer_class.spr"), (byte)tamer.TamerClass - 1, X + ClassLeft, Y + ClassTop);
        text.Draw(renderer, Piece(texts[ClassTitles], (byte)tamer.TamerClass), X + ClassTitleLeft, Y + ClassTitleTop, UiText.White, shadow: false);
        text.Draw(renderer, tamer.Level.ToString(), X + LevelShift + NumbersLeft, Y + LevelTop, FieldHud.Yellow, shadow: false);
        text.Draw(renderer, tamer.Fame.ToString(), X + LevelShift + NumbersLeft, Y + FameTop, FieldHud.Yellow, shadow: false);
        text.Draw(renderer, PrintfFormat.Format(texts[PointsText], tamer.RankedPoints), X + PointsLeft, Y + PointsTop, FieldHud.Yellow, shadow: false);
        text.Draw(renderer, PrintfFormat.Format(texts[RankedRecordText], (int)tamer.RankedWins, tamer.RankedBattles - tamer.RankedWins),
            X + RankedLeft, Y + RankedTop, FieldHud.Yellow, shadow: false);
        float winRate = FieldHud.ExpPercent(tamer.TotalWins, tamer.TotalBattles);
        text.Draw(renderer, PrintfFormat.Format(texts[RecordText], (int)winRate, tamer.TotalWins, tamer.TotalBattles - tamer.TotalWins),
            X + RecordShift + NumbersLeft, Y + RecordTop, FieldHud.Yellow, shadow: false);
        DrawRank(renderer, mouse, (byte)tamer.Rank, texts);

        float expRate = FieldHud.ExpPercent(tamer.Exp, tamer.ExpToNextLevel);
        DrawBar(renderer, _expBar, X + ExpLeft, Y + ExpTop, expRate);
        _exp.Update(mouse);
        if (_exp.IsHot(mouse))
            text.DrawOpaque(renderer, PrintfFormat.Format(texts[ExpText], tamer.Exp, tamer.ExpToNextLevel, (double)expRate),
                mouse.X + TipLeft, mouse.Y + TipTop, UiText.White, TooltipBackground);

        _title.Draw(renderer);
        _title.Update(mouse);
        if (_title.Clicked && _windows.Find(TitleWindow) is { } titles)
        {
            if (titles.Visible)
                titles.Close();                                        // ✅ the vtable's close, no sound
            else
                _windows.Open(TitleWindow);
        }

        if (tamer.PetType != 0)
            DrawPet(renderer, mouse, tamer, texts);

        text.Draw(renderer, _equipmentPoints.ToString(), X + EquipmentPointsLeft, Y + EquipmentPointsTop, FieldHud.Yellow, shadow: false);
        DrawSlots(renderer, mouse, tamer, options);
    }

    /// <summary>✅ <c>0x00a14990</c>: frame rank − 1 of <c>draw_Tamer_class_Digi</c>, with its name + "Digizoid" while the mouse is on it.</summary>
    private void DrawRank(IRenderer renderer, MouseState mouse, int rank, TextAttach texts)
    {
        int left = X + RankShift + RankLeft, top = Y + RankTop;
        DrawFrame(renderer, _rankIcons, rank - 1, left, top);
        int right = X + RankShift + RankRight, bottom = Y + RankBottom;
        if (mouse.X < left || mouse.X >= right || mouse.Y < top || mouse.Y >= bottom)
            return;                                                    // ✅ PtInRect: right and bottom outside
        // ✅ 0x009ad7c0: ranks 1..6 have a name, any other an empty one (❓ the list is assumed to be 0xebd's)
        string name = rank is >= 1 and <= 6 ? Piece(texts[RankNames], rank) : "";
        string tip = name + texts[DigizoidText];
        _tooltips.DrawPanel(renderer, _game.SpriteOptions, tip, X + RankShift + RankTipLeft, Y + RankTipTop,
            _tooltips.Measure(renderer, tip), RankTipHeight, RankTipPadding, RankTipAlpha);
    }

    private void DrawPet(IRenderer renderer, MouseState mouse, CharacterDataPacket tamer, TextAttach texts)
    {
        var text = _game.Text;
        // ✅ 0x00b43d20 / 0x00b43e50: Sprite\peticon_00N.spr for the types 1..5
        uint type = tamer.PetType & 0xffff;
        if (type is >= 1 and <= 5)
            DrawFrame(renderer, _ui.Load($"sprite\\peticon_{type:000}.spr"), PetFrame(tamer.PetHp), _pet.X, _pet.Y);
        float hpRate = FieldHud.ExpPercent(tamer.PetHp, PetMaxHp);
        DrawBar(renderer, _petHpBar, X + PetHpLeft, Y + PetHpTop, hpRate);
        _pet.Update(mouse);
        if (_pet.Clicked)
        {
            // ✅ 0x00b10889: the 5th click plays the tamer's animation 2, the 10th the 3, past 12 the count starts over
            _petClicks++;
            if (_petClicks == 5)
                _playTamerAnimation(2);
            if (_petClicks == 10)
                _playTamerAnimation(3);
            if (_petClicks > 12)
                _petClicks = 0;
        }
        int nameIndex = PetNameIndex(tamer.PetType);
        string name = nameIndex >= 0 ? Piece(texts[PetNames], nameIndex) : "";
        text.Draw(renderer, name, X + PetNameLeft, Y + PetNameTop, FieldHud.Yellow, shadow: false);
        text.Draw(renderer, $"HP : {tamer.PetHp}", X + PetNameLeft, Y + PetHpTextTop, UiText.White, shadow: false);
        _petHp.Update(mouse);
        if (_petHp.IsHot(mouse))
            text.DrawOpaque(renderer, PrintfFormat.Format("%d/%d (%0.2f%%)", (int)tamer.PetHp, PetMaxHp, (double)hpRate),
                mouse.X + TipLeft, mouse.Y + TipTop, UiText.White, TooltipBackground);
    }

    /// <summary>
    /// ✅ <c>0x00b0e960</c> / <c>0x00b0e110</c>: each slot reads the mouse and draws its item's icon at its corner; a click picks the item up
    /// when nothing is held (not while the exchange window 0x16 or window 0x1b is open) or puts the held item on the slot.
    /// </summary>
    private void DrawSlots(IRenderer renderer, MouseState mouse, CharacterDataPacket tamer, SpriteOptions options)
    {
        long now = _serverNow();
        for (int i = 0; i < _slots.Length; i++)
        {
            _slots[i].Update(mouse);
            if (Slots[i].Slot.Of(tamer) is { } item)
                _icons.Draw(renderer, item, _slots[i].X, _slots[i].Y, now, options);
        }
        bool picking = !_cursor.Holding;
        bool locked = picking && (_windows.IsOpen(ItemCursor.ExchangeWindow) || _windows.IsOpen(ItemCursor.TamerSlotsLockWindow));
        for (int i = 0; i < _slots.Length && !locked; i++)
        {
            if (!_slots[i].Clicked)
                continue;
            _slots[i].ClearClick();
            if (picking)
                _cursor.PickFromSlot(Slots[i].Slot);
            else
                _cursor.DropOnSlot(Slots[i].Slot);
        }
        // ✅ 0x00b0db10: the slot under the mouse shows its item's tooltip at the mouse (0x00b266b0(mouse, record, 0, 0))
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_slots[i].IsHot(mouse) && Slots[i].Slot.Of(tamer) is { } item)
                _itemTooltip.Draw(renderer, item, mouse.X, mouse.Y, now);
        }
    }

    private static void DrawBar(IRenderer renderer, ITexture[] bar, int x, int y, float rate)
    {
        if (bar.Length == 0)
            return;
        int width = Math.Clamp(BarWidth(bar[0].Width, rate), 0, bar[0].Width);
        if (width > 0)
            renderer.DrawPart(bar[0], x, y, 0, width);
    }

    /// <summary>✅ <c>0x00b1ec40(tamer)</c> frame 0: <c>Sprite\icon_%03d.spr</c>, <c>icon_065</c> when the file is missing.</summary>
    private void Portrait(IRenderer renderer, int tamerId)
    {
        if (Data.SpeciesTables.IconId(tamerId) is not { } icon)
            return;
        var path = $"sprite\\icon_{icon:000}.spr";
        DrawFrame(renderer, _game.Resource.Contains(path) ? _ui.Load(path) : _ui.Load("sprite\\icon_065.spr"), 0, X + PortraitLeft, Y + PortraitTop);
    }

    private static void DrawFrame(IRenderer renderer, ITexture[] frames, int frame, int x, int y)
    {
        if (frame >= 0 && frame < frames.Length)
            renderer.Draw(frames[frame], x, y);
    }

    /// <summary>✅ <c>FUN_0091b7d0</c>: piece <paramref name="index"/> of a text split at <c>†</c>, empty past the end.</summary>
    internal static string Piece(string list, int index)
    {
        var pieces = list.Split('†');
        return index >= 0 && index < pieces.Length ? pieces[index] : "";
    }
}

/// <summary>An equipment record of <c>S2C 0x02</c>: one of the six primary ones or one of the 23 of the tail.</summary>
public readonly record struct EquipmentSlot(bool IsTail, int Index)
{
    public static EquipmentSlot Primary(int index) => new(false, index);

    public static EquipmentSlot Tail(int index) => new(true, index);

    public ItemData? Of(CharacterDataPacket character)
    {
        var records = IsTail ? character.TailEquipment : character.PrimaryEquipment;
        return Index >= 0 && Index < records.Length ? records[Index] : null;
    }
}
