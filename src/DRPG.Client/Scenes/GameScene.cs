using DRPG.Client.Data;
using DRPG.Client.Features.Battle;
using DRPG.Client.Features.Chat;
using DRPG.Client.Features.Exit;
using DRPG.Client.Features.Options;
using DRPG.Client.Features.Tamer;
using DRPG.Client.Features.Field;
using DRPG.Client.Features.Inventory;
using DRPG.Client.Net;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;
using DRPG.Engine.Scenes;
using DRPG.Shared.Formats.Map;
using DRPG.Shared.Formats.Pack;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Scenes;

/// <summary>
/// <c>CSceneGame</c>, scene 5 (✅ v322 ctor <c>0x00b494f0</c>, init <c>0x00b4bab0</c>, frame <c>0x00b4e550</c>, field <c>0x00b4b550</c>;
/// docs/cliente/cena-jogo.md, docs/cliente/campo.md). It wires the field feature (<see cref="FieldState"/>, <see cref="FieldHandlers"/>,
/// <see cref="FieldActions"/>, <see cref="FieldView"/>) to the frame. First the loading screen of the original's loading thread
/// (<see cref="WorldLoading"/>): it sends the <c>0x01</c> when its first run ends, the map is loaded when the server's <c>0x02</c> and
/// <c>0x03</c> are in, and the entry packets (<c>0x04</c>, <c>0xF0</c>, <c>0x121</c>, the global connection) go out when it ends. Then,
/// each frame: the map packets go to the handlers, a ground click to the actions, the logic runs in fixed steps, and the field and
/// the HUD are drawn. An <c>0xB0</c> to another map opens the loading screen again. A lost connection shows the text <c>0xed0</c> in
/// the middle of the screen until a click takes the player back to scene 2.
/// </summary>
public sealed class GameScene(GameContext game, Random random) : IScene
{
    /// <summary>
    /// ✅ 30 logic steps a second. The main loop (<c>0x00aa4a90</c>) runs a frame only when the performance counter passes the due time,
    /// which goes forward by <c>frequency / 30</c> each frame (<c>0x00867ed0(0x1e)</c>, <c>0x00867eb0</c>, <c>0x00868020</c>): at most 30
    /// frames a second. The field frame (<c>0x00b4e550</c>) runs exactly one step per frame: its catch-up adds
    /// <c>DAT_0135af08 − 0x00867e40()</c>, and 0x00867e40 returns the measured rate or 30.0 under 30, so it never adds. Steps by the
    /// clock at 30 a second give the same pace.
    /// </summary>
    public const int StepsPerSecond = 30;

    /// <summary>✅ <c>0x00b4e550</c>: at most 10000 steps in one frame.</summary>
    public const int MaxStepsPerFrame = 10_000;

    /// <summary>✅ The text shown when the connection is lost (<c>0xed0</c>), at the middle of the screen.</summary>
    public const int ConnectionLostText = 0xed0;
    private const int MessageCenterX = 400, MessageCenterY = 300;

    /// <summary>✅ The 9-part box of the messages and the side tooltips (<c>0x007dcfb0</c>).</summary>
    private const string BoxSprite = "gui\\dr2_in_000_003.spr";

    private AnimatedSprites _sprites = null!;                  // set in Init
    private FieldHud _hud = null!;                             // set in Init
    private WindowManager _windows = null!;                    // set in Init
    private ItemCursor _itemCursor = null!;                    // set in Init
    private ItemIcons _itemIcons = null!;                      // set in Init
    private CardIcons _cardIcons = null!;                      // set in Init
    private InventoryHandlers _inventoryHandlers = null!;      // set in Init
    private UiSprites _ui = null!;                             // set in Init
    private Tooltips _tooltips = null!;                        // set in Init
    private MiniMapWindow? _miniMap;
    private readonly ChatLog _chat = new();
    private ChatHandlers? _chatHandlers;
    private TamerHandlers _tamerHandlers = null!;              // set in Init
    private TamerInfoWindow? _tamerInfo;
    private ChatActions _chatActions = null!;                  // set in Init
    private ExitWindow _exit = null!;                          // set in Init
    private QuestNoticeWindow? _questNotice;
    private MessageBox _box = null!;                           // set in Init
    private LoadingScreen _screen = null!;                     // set in Init
    private WorldLoading _loading = null!;                     // set in Init
    private FieldView _view = null!;                           // set in Init
    private EntityPlates _plates = null!;                      // set in Init
    private FieldMap? _map;
    private FieldMap? _battleMap;
    private FieldState? _state;
    private FieldActions? _actions;
    private FieldHandlers? _handlers;
    private BattleState _battle = null!;                      // set in Init
    private BattleActions? _battleActions;
    private BattleHandlers? _battleHandlers;
    private BattleView _battleView = null!;                    // set in Init
    private BattleHudWindow? _battleHud;
    private CursorKind _cursor = CursorKind.Normal;
    private bool _aborted, _lost;
    private long _stepsRun;
    private ulong _startMs;
    private ulong _lastNowMs;
    /// <summary>Nominal time of the logic step being run (<see cref="_startMs"/> + n · 1000 / <see cref="StepsPerSecond"/>).</summary>
    private ulong _stepNowMs;
    private bool _started;
    private TimeSpan _clockOffset;
    private readonly FrameStats _stats = new();

    public int FrameIntervalMs => 0;

    internal bool WorldEntered => _map is not null;
    internal bool ConnectionLost => _lost;
    internal FieldMap? Field => _map;
    internal FieldState? State => _state;
    internal BattleState Battle => _battle;
    internal FrameStats Stats => _stats;
    internal WorldLoading Loading => _loading;

    /// <summary>✅ The loading thread does not draw the cursor (no <c>0x00b3e3d0</c>).</summary>
    public bool ShowCursor => _aborted || (!_loading.Showing && !(_itemCursor is { Holding: true, Item.Uid: not 0 }));

    /// <summary>✅ <c>0x00b4e550</c> + <c>0x00b3e3d0</c> case 10: <c>cursor_door.spr</c> over portal cells.</summary>
    public CursorKind Cursor => _cursor;

    private GameData Data => game.Data ?? throw new InvalidOperationException("the game scene runs after the loading screen");

    public void Init()
    {
        // ✅ 0x00b4bab0: without a connection to the map the scene goes back to the world selection (scene 2)
        if (game.World?.Session is not { MapConnected: true })
        {
            _aborted = true;
            game.Scenes.Switch(SceneId.Server);
            return;
        }
        _sprites = new AnimatedSprites(game.Resource, game.Sprites, game.Log, Data.Avatars, OutfitEffectTable.V322);
        _view = new FieldView(_sprites, game.SpriteOptions);
        _windows = new WindowManager(game.Sounds);
        _ui = new UiSprites(game);
        _plates = new EntityPlates(_ui, game.Text, Data.MonsterRegen, Data.DigimonTitles);
        _battle = new BattleState(new BattleAnimations(_sprites), Data.Skills);
        _battleView = new BattleView(_sprites, _ui, _plates, game.SpriteOptions);
        _tooltips = new Tooltips(_ui.Load(Tooltips.PanelSprite), new MessageBox(_ui.Load(BoxSprite), game.Text), game.Text);
        _chatActions = new ChatActions(game.World.Session);
        _hud = new FieldHud(game, _ui, _windows, _tooltips, _chat);
        RegisterWindows(game.World.Session);
        _box = new MessageBox(game.Sprites.Load("gui\\dr2_in_000_003.spr"), game.Text);
        _screen = new LoadingScreen(game);
        _loading = new WorldLoading(random, _screen.BackgroundCount);
        GameSceneSounds.Register(game.Sounds);                         // ✅ 0x00b4bab0
    }

    internal WindowManager Windows => _windows;

    /// <summary>
    /// The field's windows (✅ the original makes them all at start, <c>0x00b9a170</c>). Until the window registry generator exists
    /// (docs/arquitetura/cliente.md), each one is one line here.
    /// </summary>
    private void RegisterWindows(WorldSession session)
    {
        _exit = new ExitWindow(_windows, new ExitActions(session), game.Text, game.Texts,
            _ui.Load("gui\\dr2_sub_007_005.spr"), _ui.Gui("dr2_sub_007_001"));
        _windows.Register(_exit);
        _windows.Register(new OptionsWindow(game, _ui, _windows, _chat));
        var icons = new ItemIcons(Data.Items, _ui.Load);
        long serverNow() => (DateTimeOffset.UtcNow + _clockOffset).ToUnixTimeSeconds();
        var itemTooltip = new ItemTooltip(game, _ui, Data.Items, icons, Data.Texts);
        var actions = new InventoryActions(session);
        _itemCursor = new ItemCursor(() => session.Inventory?.Bags, () => session.Character, _windows, Data.Texts, () => _battle.IsInBattle,
            serverNow, game.Sounds.PlayEffect, _chat.AddSystem, actions.MoveItem, () => TamerChanged(session), Data.Items,
            Data.Cards, actions.MoveCard);
        _itemIcons = icons;
        _cardIcons = new CardIcons(Data.Cards, _ui.Load(CardIcons.Sprite));
        _inventoryHandlers = new InventoryHandlers(_itemCursor, session);
        _tamerHandlers = new TamerHandlers(session, _battle, Data.Texts, _chat.AddSystem, () => TamerChanged(session));
        var tamerInfo = new TamerInfoWindow(game, _ui, _windows, _tooltips, icons, itemTooltip, Data.Items, Data.Texts,
            () => session.Character, serverNow,
            animation => _state?.Party.TamerAnimation?.Switch(animation), _itemCursor);
        _tamerInfo = tamerInfo;
        _windows.Register(tamerInfo);
        _windows.Register(new InventoryWindow(game, _ui, _windows, _tooltips, itemTooltip, icons, Data.Cards, Data.Texts,
            () => session.Character, () => session.Inventory?.Bags, serverNow, _itemCursor,
            new BagSorter(_windows, Data.Texts, _chat.AddSystem, actions.SortBag)));
    }

    /// <summary>
    /// The tamer's records changed (a <c>0x91</c> settled, a <c>0xB1</c> applied): ✅ the field reads the aura from tail slot 0 every
    /// frame and <c>0x00b5c170</c> copies the outfit ids into the doll, so the tamer is dressed again; ✅ <c>0x00b10fb0</c>: the Tamer
    /// Info window counts its equipment points again.
    /// </summary>
    private void TamerChanged(WorldSession session)
    {
        if (session.Character is { } character)
            _state?.Party.Redress(character, _sprites);
        _tamerInfo?.RecountPoints();
    }

    /// <summary>✅ <c>0x00b3e3d0</c>: the item held in the cursor is drawn at the mouse instead of the arrow, over everything.</summary>
    private void DrawHeldItem(IRenderer renderer) => _itemCursor.Draw(renderer, _itemIcons, _cardIcons, game.Mouse, game.SpriteOptions);

    /// <summary>
    /// ✅ <c>0x00b4c080</c>, the scene's key: nothing while the exit window counts down (<c>+0x3eb0</c>). Escape in the field closes the
    /// topmost window (<c>0x00b93030</c>) or, with none, opens the exit window (6) with the text <c>0xecc</c>. ❓ The window hotkeys
    /// (<c>0x00b9a8d0</c>) wait for their windows. ✅ Only in field mode (<c>+0x80 == 1</c>): in a battle (mode 2) Escape neither
    /// closes a window nor opens the exit window, so the game cannot be left from a battle.
    /// </summary>
    public void Handle(InputEvent input)
    {
        if (_aborted || _lost || _windows is null || _windows.Locked)
            return;
        if (_map is null || _loading.Showing)
            return;
        if (_hud.HandleChatInput(input, game.Mouse, _chatActions.Send))
            return;
        if (_battle.IsInBattle && input is KeyEvent battleKey && (_battleHud?.HandleKey(battleKey) ?? false))
            return;
        if (input is not KeyEvent { Key: GameKey.Escape } || _battle.IsInBattle)
            return;
        if (!_windows.CloseTopmost())
            _windows.Open(WindowManager.ExitWindow);
    }

    public void Frame(IRenderer renderer, ulong nowMs)
    {
        if (_aborted)
            return;
        _stats.Tick();
        var world = game.World!;
        var session = world.Session!;
        game.Account?.Update(nowMs);                                   // ✅ the channel connection stays up: its keep-alive goes on
        session.Update();
        if (!_lost && (session.Step == WorldStep.Failed || game.Account is { Step: AccountStep.Failed }))
            Lose(session.FailureMessage ?? game.Account?.FailureMessage ?? "connection lost");

        if (!_lost && _loading.Showing)
        {
            AdvanceLoading(renderer, session, world, nowMs);
            if (!_lost && _loading.Showing)
            {
                DrawLoading(renderer);
                return;
            }
        }

        if (!_lost && _map is not null && _state is not null)
        {
            _lastNowMs = nowMs;
            RunField(renderer, session, renderer.Presentation, nowMs);
            if (!_battle.IsInBattle && _state.Transition.Phase == MapTransitionPhase.ReadyToLoad)
            {
                ChangeMap(renderer, world, _state, nowMs);
                if (!_lost)
                {
                    DrawLoading(renderer);
                    return;
                }
            }
        }
        if (_map is not null && _state is not null)
        {
            if (_battle.IsInBattle)
                DrawBattle(renderer, _battleMap ?? _map, _state, session, nowMs);
            else
            {
                DrawField(renderer, _map, _state, session, nowMs);
                BattleView.DrawReturnFade(renderer, _battle);
            }
        }
        if (_lost)
            DrawLost(renderer);
    }

    /// <summary>
    /// ✅ The loading thread (<c>0x00b34ea0</c>) and the <c>0x03</c> handler (<c>0x00abbb20</c>): the <c>0x01</c> when the first run
    /// ends (then the channel's <c>0x16</c>/<c>0x18</c>, <c>0x00ae8700</c>), the map load when the world data is in, the entry packets
    /// when the second run ends.
    /// </summary>
    private void AdvanceLoading(IRenderer renderer, WorldSession session, WorldEntry world, ulong nowMs)
    {
        if (_loading.Phase == LoadingPhase.WaitingForData && session.Step == WorldStep.DataReady)
        {
            _loading.DataArrived();
            if (!EnterFirstMap(renderer, session, world))
                return;
            _loading.MapLoaded();
        }
        switch (_loading.Update(nowMs))
        {
            case LoadingAction.Join:
                session.Join();
                game.Account?.SendMapConnection(world.Slot.Name, HardwareAddresses.Read(3));   // the addresses are never logged
                break;
            case LoadingAction.EnterWorld:
                session.EnterWorld();
                game.HasEnteredWorld = true;
                StartLogic(nowMs);
                // ✅ no brightening: the 0x03 handler (0x00abbb20) sets +0x34c = 0x5f, and the first field frame (0x00b4e550) sees the
                // marker, runs the entry logic (0x00aba410, quests: a later step) and sets it back to 0 at once. The darkening of
                // 100..0x71 (0x00b55f10) belongs to coming back from a battle or an event (0x18395/0x18396), outside this milestone.
                break;
            case LoadingAction.MapTransitionDone:
                _actions?.CompleteMapTransition();
                StartLogic(nowMs);
                break;
        }
    }

    /// <summary>
    /// ✅ <c>0x00abbb20</c>: the first map of the entry, with the tamer and the digimon on the character's cell (<c>0x0085e7b0</c>);
    /// the server clock (<c>0x00abbd50</c>). The entry packets wait for the end of the loading screen (<see cref="AdvanceLoading"/>).
    /// </summary>
    private bool EnterFirstMap(IRenderer renderer, WorldSession session, WorldEntry world)
    {
        var character = session.Character!;
        if (LoadArea(renderer, world.MapId) is not { } area)
            return false;
        // ✅ the server clock: the offset of the server's time from the local clock (0x00abbd50)
        _clockOffset = DateTimeOffset.FromUnixTimeSeconds(character.ServerUnixTime) - DateTimeOffset.UtcNow;
        var state = new FieldState(area, FieldParty.Of(character, _sprites, random), _sprites);
        var actions = new FieldActions(session, state,
            () => TamerSpeed.StateFor(session.Character!, (DateTimeOffset.UtcNow + _clockOffset).ToUnixTimeSeconds()));
        _state = state;
        _actions = actions;
        _handlers = new FieldHandlers(state, actions, Data.Npcs);
        _chatHandlers = new ChatHandlers(_chat, character.Name, state.TamerBubble);
        _battleActions = new BattleActions(session, _battle, _chat, game.Texts);
        _battleHandlers = new BattleHandlers(session, _battle, _battleActions, _chat, game.Texts, Data.Skills, Data.Cards,
            Data.Characteristics, Data.PatternMessages);
        _battle.MapId = area.MapId;
        _battleHud = new BattleHudWindow(game, _ui, _tooltips, _battle, _battleActions);
        // ✅ the minimap is open when the field first shows (the capture); ❓ who opens it is not read
        _miniMap = new MiniMapWindow(game, _ui, _tooltips, state, Data.Npcs, Data.MapPortals);
        _windows.Register(_miniMap);
        _windows.Open(MiniMapWindow.WindowId);
        // ✅ 0x00abbd04 → 0x0098bed0: quest notice panels (window 0x17B) open when the player holds any Pop-UpWindow item
        var questNotice = new QuestNoticeWindow(game, _ui, _tooltips, Data.PopUpWindows);
        _questNotice = questNotice;
        _windows.Register(questNotice);
        if (questNotice.Refresh(session.Inventory))
            _windows.Open(QuestNoticeWindow.WindowId);
        return true;
    }

    /// <summary>
    /// ✅ <c>0x00af0d70</c> → <c>0x00aba410</c>: the map change of an <c>0xB0</c>, once the warp effect ended. The music stops, the
    /// loading screen opens, the new map loads (<see cref="LoadArea"/>) and the tamer and the digimon stand on the target cell. The
    /// <c>0x04</c> and <c>0xB0</c> go out when the loading screen ends (<see cref="AdvanceLoading"/>).
    /// </summary>
    private void ChangeMap(IRenderer renderer, WorldEntry world, FieldState state, ulong nowMs)
    {
        var target = state.Transition.Target;
        state.Transition.Complete();
        state.Area.Wilds.Clear();
        _started = false;
        game.Sounds.StopMusic();
        world.MapId = target.MapId;
        _loading.BeginMapTransition(_screen.BackgroundCount);
        _loading.Update(nowMs);
        if (LoadArea(renderer, target.MapId) is not { } area)
            return;
        state.EnterArea(area, target.Cell);
        _battle.MapId = area.MapId;
        _loading.MapLoaded();
    }

    /// <summary>
    /// ✅ <c>0x00ad3730</c>: loads <c>map\%s.map</c> of <paramref name="mapId"/> and starts its music (no entry: silence). A map the
    /// pack lacks or a broken file loses the connection with the original's log line.
    /// </summary>
    private FieldArea? LoadArea(IRenderer renderer, int mapId)
    {
        var path = Data.MapFile(mapId);
        MapFile map;
        try
        {
            if (path is null || !game.Resource.Contains(path))
                throw new MapFormatException($"map {mapId} has no file in the pack");
            map = MapFile.Parse(game.Resource.ReadEntry(path));
            var field = new FieldMap(map, game.Resource, renderer, game.Log);
            _map?.Dispose();
            _map = field;
        }
        catch (Exception e) when (e is MapFormatException or PackFormatException or InvalidDataException or IOException)
        {
            game.Log($"LoadMap Error : {path}: {e.Message}");
            Lose($"map {mapId}: {e.Message}");
            return null;
        }
        if (map.InvalidCellReferences > 0)
            game.Log($"{path}: {map.InvalidCellReferences} cell references outside the lists were cleared");

        if (MapBgm.FileOf(mapId) is { } music)
            game.Sounds.PlayMusic(music);
        else
            game.Sounds.StopMusic();
        return new FieldArea(mapId, map, Data.Npcs, _sprites, random);
    }

    /// <summary>
    /// ✅ <c>0x00b4c1a0</c> / <c>0x00b4e550</c>: the map packets to the handlers; while no map change locks the field, a ground click
    /// or hold to the actions and the throttled <c>0x20</c>; then the logic steps and the cursor.
    /// </summary>
    private void RunField(IRenderer renderer, WorldSession session, PresentationLayout layout, ulong nowMs)
    {
        while (session.TryReceive(out var packet))
        {
            if (packet is ExitAllowedPacket)
                _exit.AllowExit();                                                 // ✅ 0xabe26d: window 6, 0x00b816e0(1)
            else if (!_handlers!.Handle(packet)
                && !(_battleHandlers?.Handle(packet) ?? false)
                && !(_chatHandlers?.Handle(packet) ?? false)
                && !_inventoryHandlers.Handle(packet)
                && !_tamerHandlers.Handle(packet))
                game.Log($"map: {packet.GetType().Name} has no handler");
        }

        if (_battle.PendingBattleMapLoad)
            EnterBattleMode(renderer);
        if (_battle.NeedsReadyPacket)
            _battleActions?.SendReady();
        if (_battle.ReadyToReturnToField)
            ExitBattleMode(session);

        if (_battle.IsInBattle)
        {
            RunBattleInput(layout);
            RunLogic(nowMs, layout.WorldViewport);
            _battleHandlers?.ShowRewards();
            if (_battle.ConsumeStopBattleMusic())
                game.Sounds.StopMusic();
            while (_battle.TryDequeueSound(out int sfx))
                game.Sounds.PlayEffect(sfx);
            while (_battle.TryDequeueChat(out var msg))
                _chat.AddSystem(msg.Text, msg.R, msg.G, msg.B);
            if (_battle.NeedsReadyPacket)
                _battleActions?.SendReady();
            return;
        }

        while (_battle.TryDequeueSound(out int sfx))
            game.Sounds.PlayEffect(sfx);
        while (_battle.TryDequeueChat(out var msg))
            _chat.AddSystem(msg.Text, msg.R, msg.G, msg.B);

        if (!_state!.Transition.LocksInput && !_windows.Locked)
        {
            var mouse = game.Mouse;
            if (!mouse.Down)
                _actions!.ReleaseGround();
            if ((mouse.Pressed || mouse.Down) && GroundCellUnderMouse(layout) is { } cell)
                _actions!.PressGround(cell, mouse.Pressed);
            _actions!.Update(nowMs);
        }

        RunLogic(nowMs, layout.WorldViewport);
        _state.Hover(GroundCellUnderMouse(layout));
        UpdateCursor(session.Character!, layout);
    }

    /// <summary>✅ <c>0x00aba0e0</c> mode 2 + <c>0x00afb2a0</c>: loads battle map, closes field windows and starts battle BGM.</summary>
    private void EnterBattleMode(IRenderer renderer)
    {
        _battle.AcknowledgeBattleMapLoaded();
        _state?.ClearTargetWild();
        _actions?.CancelMoves();
        _battleHud?.ResetPopups();
        _windows.Close(MiniMapWindow.WindowId);
        _windows.Close(QuestNoticeWindow.WindowId);

        int mapId = _state!.Area.MapId;
        var battleMapPath = Data.BattleMapFile(mapId, random);
        if (battleMapPath is not null && game.Resource.Contains(battleMapPath))
        {
            try
            {
                var mapFile = MapFile.Parse(game.Resource.ReadEntry(battleMapPath));
                _battleMap?.Dispose();
                _battleMap = new FieldMap(mapFile, game.Resource, renderer, game.Log);
                _battle.Route = new FieldPathfinder(new FieldCollision(mapFile));
            }
            catch (Exception e) when (e is MapFormatException or PackFormatException or InvalidDataException or IOException)
            {
                game.Log($"LoadBattleMap Error : {battleMapPath}: {e.Message}");
            }
        }

        ushort leadEnemySpecies = _battle.TeamB.Count > 0 ? _battle.TeamB[0].Status.SpeciesId : (ushort)0;
        bool hasBoss = _battle.TeamB.Any(e => e.Status.Stage is 6 or 7);
        game.Sounds.PlayMusic(BattleBgm.TrackFor(mapId, leadEnemySpecies, hasBoss));
    }

    /// <summary>
    /// ✅ <c>0x00afdd70</c> + <c>0x00aba0e0</c> mode 1: prints text 0xd9e, sends <c>0xB4</c> blocks, restores field BGM and re-opens
    /// the minimap (5) and the quest panels (0x17b) that mode 2 closed; outside the BATTLE ZONE (<c>[DAT_0135a2fc]+6 == 0</c>).
    /// </summary>
    private void ExitBattleMode(WorldSession session)
    {
        string exitMsg = game.Texts[0xd9e];
        if (!string.IsNullOrEmpty(exitMsg))
            _chat.AddSystem(exitMsg, 0xff, 0xff, 0x00);
        // ✅ 0x00afdd70: the 0xB1 kept during the battle (scene+0x7b8) is applied when its level is not 0
        if (_battle.PendingTamerExp is { Level: not 0 } tamerRefresh)
            _tamerHandlers.Apply(tamerRefresh);
        // ✅ 0x00866c30: the leader that fought is the field partner, so it keeps the form it ended with (F2)
        if (_state is { } field && _battle.FinalSpeciesOf(field.Party.PartnerSerial) is { } species)
            field.Party.ChangePartnerSpecies(species, _sprites);
        var snapshots = _battle.CompleteReturnToField();
        _battleActions?.ReturnDigimonStatuses(snapshots);
        _battleView.Clear();
        _battleHud?.ResetPopups();
        _battleMap?.Dispose();
        _battleMap = null;
        _battle.Route = null;

        if (_state is not null)
        {
            if (MapBgm.FileOf(_state.Area.MapId) is { } music)
                game.Sounds.PlayMusic(music);
            else
                game.Sounds.StopMusic();
        }
        _windows.Open(MiniMapWindow.WindowId);
        if (_questNotice?.Refresh(session.Inventory) ?? false)
            _windows.Open(QuestNoticeWindow.WindowId);
    }

    /// <summary>✅ <c>0x00b4c1a0</c> lines 102-144: hover and left-click handling on the battlefield.</summary>
    private void RunBattleInput(PresentationLayout layout)
    {
        var mouse = game.Mouse;
        var activeMap = _battleMap ?? _map;
        bool uiCovers = _hud.Covers(mouse.X, mouse.Y, layout)
            || (_battleHud?.Covers(mouse.X, mouse.Y, layout) ?? false)
            || _windows.Covers(mouse.X, mouse.Y, layout);

        BattleCombatant? hovered = null;
        if (!uiCovers && activeMap is not null)
            hovered = BattleView.HitTest(activeMap, _battle, mouse.WorldX, mouse.WorldY, layout.WorldViewport);

        _battle.SetHovered(hovered?.Serial ?? default);
        if (hovered is { Side: BattleTeamSide.Enemy, IsAlive: true })
        {
            // ✅ 0x00b4e550 line 755: Capture cursor (0xb) in capture mode; otherwise level-based attack cursor (0x00a0fd60)
            _cursor = _battle.CaptureMode
                ? CursorKind.Capture
                : EntityPlates.AttackCursor(hovered.Status.Level, _battle.ActiveDigimon?.Status.Level ?? hovered.Status.Level);
        }
        else
        {
            _cursor = CursorKind.Normal;
        }

        if (mouse.Pressed && !uiCovers && !_windows.Locked && _battle.InputEnabled)
        {
            if (hovered is { Side: BattleTeamSide.Enemy, IsAlive: true })
                _battleActions?.ClickEnemy(hovered.Serial, _state!.Area.MapId);
            else if (hovered is { Side: BattleTeamSide.Player, IsAlive: true })
                _battle.SelectActiveDigimon(hovered.Serial);
            else
                _battle.CaptureMode = false;
        }
    }

    private void StartLogic(ulong nowMs)
    {
        _startMs = nowMs;
        _stepsRun = 0;
        _started = true;
    }

    /// <summary>✅ <c>0x00b4e550</c>: the logic in fixed steps from the real time, never more than <see cref="MaxStepsPerFrame"/> at once.</summary>
    private void RunLogic(ulong nowMs, Viewport viewport)
    {
        if (!_started)
            return;
        long due = (long)(nowMs - _startMs) * StepsPerSecond / 1000;
        long steps = Math.Min(due - _stepsRun, MaxStepsPerFrame);
        for (long i = 0; i < steps; i++)
        {
            // ✅ 0x0085dfd0 counts (now − last) / 30 ms and drops the rest: each 33.3 ms step must see its own time, or
            //    steps run back to back in one frame would count 0 and the local gauge would fall behind the server's.
            _stepNowMs = _startMs + (ulong)((_stepsRun + i + 1) * 1000 / StepsPerSecond);
            Step(viewport);
        }
        _stepsRun = steps == MaxStepsPerFrame ? due : _stepsRun + Math.Max(0, steps);
    }

    /// <summary>One logic step of the field (<see cref="FieldState.Step()"/>) and of its portal swirls.</summary>
    internal void Step()
    {
        _stepNowMs = _lastNowMs;
        Step(Viewport.Original);
    }

    internal void Step(Viewport viewport)
    {
        if (_battle.IsInBattle)
        {
            _battleView.Step();
            _battle.Step(_stepNowMs);
            return;
        }
        _battle.Step(_stepNowMs);
        _state!.Step(viewport);
        _view.Step();
    }

    /// <summary>
    /// ✅ <c>0x00b4e550</c> lines 254 and 604-606: <see cref="CursorKind.Portal"/> over portal cells (overrides the attack cursor set in
    /// <c>0x00a0d340</c>), otherwise <see cref="EntityPlates.HoverCursor"/> (1..7 over digimon, 0 elsewhere).
    /// </summary>
    private void UpdateCursor(CharacterDataPacket character, PresentationLayout layout) =>
        _cursor = GroundCellUnderMouse(layout) is { } cell && FieldView.IsPortal(_state!, cell)
            ? CursorKind.Portal
            : EntityPlates.HoverCursor(_state!, character);

    /// <summary>✅ <c>0x00b91ec0</c>: the map cell under the mouse, or null when the mouse is off the viewport, over the HUD/windows or off the map.</summary>
    private Cell? GroundCellUnderMouse(PresentationLayout layout)
    {
        var mouse = game.Mouse;
        var viewport = layout.WorldViewport;
        if (mouse.WorldX < 0 || mouse.WorldY < 0 || mouse.WorldX >= viewport.Width || mouse.WorldY >= viewport.Height)
            return null;
        if (_hud.Covers(mouse.X, mouse.Y, layout) || _windows.Covers(mouse.X, mouse.Y, layout))
            return null;
        return FieldView.CellAt(_map!, _state!, mouse.WorldX, mouse.WorldY, viewport);
    }

    /// <summary>✅ <c>0x00b4b550</c>: the field (<see cref="FieldView"/>), then the HUD (the bar) and the windows (<c>0x00b9a7c0</c>).</summary>
    private void DrawField(IRenderer renderer, FieldMap map, FieldState state, WorldSession session, ulong nowMs)
    {
        renderer.BeginWorld();
        _view.Draw(renderer, map, state, game.SpriteOptions);
        var character = session.Character!;
        var (cameraX, cameraY) = map.Camera(state.Party.Tamer.WorldX, state.Party.Tamer.WorldY, renderer.WorldViewport);
        renderer.BeginWorldOverlay();
        _plates.Draw(renderer, state, character, cameraX, cameraY, game.SpriteOptions, game.Options.Language, nowMs);
        _plates.DrawAlwaysNames(renderer, state, Data.Npcs, cameraX, cameraY, game.SpriteOptions);

        renderer.BeginUi();
        var leader = character.Party[0];
        var tamer = state.Party.Tamer.Cell;
        _hud.Frame(renderer, new HudValues(
            character.Name, character.TamerId, character.TamerClass, character.Level, game.ChannelName, state.Area.MapId, Data.MapName(state.Area.MapId),
            tamer.X, tamer.Y, leader.IsEmpty ? null : leader, DateTime.UtcNow + _clockOffset, _miniMap is { ShowsMap: true, Collapsed: false },
            session.ExpEvent), game.Mouse, nowMs);
        _windows.Frame(renderer, game.Mouse, nowMs);
        DrawHeldItem(renderer);
        if (_exit.LeaveRequested)
            LeaveWorld();
    }

    /// <summary>✅ <c>0x00b498d0</c>: draws the battle map, combatants, overlays, main HUD (battle mode) and battle UI.</summary>
    private void DrawBattle(IRenderer renderer, FieldMap battleMap, FieldState state, WorldSession session, ulong nowMs)
    {
        renderer.BeginWorld();
        _battleView.DrawWorld(renderer, battleMap, state.Area.MapId, _battle, game.SpriteOptions);

        renderer.BeginWorldOverlay();
        _battleView.DrawOverlay(renderer, battleMap, _battle, game.Options.Language);

        renderer.BeginUi();
        var character = session.Character!;
        var active = _battle.ActiveDigimon;
        var displayed = active?.Status ?? (character.Party[0].IsEmpty ? null : character.Party[0]);
        int gaugePercent = active is not null ? FieldHud.Percent(active.Gauge, active.MaxGauge) : 0;
        var tamer = state.Party.Tamer.Cell;
        _hud.Frame(renderer, new HudValues(
            character.Name, character.TamerId, character.TamerClass, character.Level, game.ChannelName, state.Area.MapId, Data.MapName(state.Area.MapId),
            tamer.X, tamer.Y, displayed, DateTime.UtcNow + _clockOffset, MiniMapOpen: false, ExpEvent: null,
            InBattle: true, BattleGaugePercent: gaugePercent), game.Mouse, nowMs);

        _battleHud?.Frame(renderer, game.Mouse);
        _battleView.DrawResultEffect(renderer, _battle);
        _windows.Frame(renderer, game.Mouse, nowMs);
        DrawHeldItem(renderer);
        if (_exit.LeaveRequested)
            LeaveWorld();
    }

    private void DrawLoading(IRenderer renderer) =>
        _screen.Draw(renderer, _loading.Background, _loading.GaugeFrame, _screen.TipOf(_loading.Tip));

    private void Lose(string reason)
    {
        _lost = true;
        game.Log($"connection lost: {reason}");
        game.Sounds.StopMusic();
    }

    /// <summary>
    /// ✅ The end of the exit window's count: <c>0x00ad0ae0</c> leaves the world and <c>0x00ad0bd0</c> sets <c>+0x7a4</c>, so the next
    /// frame (<c>0x00b4e550</c>) stops the music, closes the connections and switches to scene 2.
    /// </summary>
    private void LeaveWorld()
    {
        game.Sounds.StopMusic();
        ReturnToServerScene();
    }

    private void ReturnToServerScene()
    {
        game.World?.Dispose();
        game.World = null;
        game.Account?.Reset();
        game.Scenes.Switch(SceneId.Server);
        _aborted = true;
    }

    /// <summary>✅ <c>0x00b4e550</c> step 2: the text of a lost connection in the middle of the screen; ❓ the original's way out is not read, a click goes back to scene 2.</summary>
    private void DrawLost(IRenderer renderer)
    {
        renderer.BeginUi(FixedScreen.Group);
        _box.Draw(renderer, game.Texts[ConnectionLostText], MessageCenterX, MessageCenterY);
        renderer.BeginUi();
        if (game.Mouse.Pressed)
            ReturnToServerScene();
    }

    public void Dispose()
    {
        if (_stats.Count > 0)
            game.Log($"game scene: {_stats}");
        _hud?.Dispose();
        _battleMap?.Dispose();
        _map?.Dispose();
    }
}
