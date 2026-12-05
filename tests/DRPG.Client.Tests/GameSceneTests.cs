using DRPG.Client.Features.Field;
using DRPG.Client.Net;
using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;
using DRPG.Shared.Formats.Pack;
using DRPG.Shared.Formats.Sprite;
using DRPG.Shared.Packets.Channel;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>
/// Scene 5 against fake map and global servers: it enters only with a connected world, loads the map when the <c>0x02</c> and <c>0x03</c>
/// are in, puts the characters on their cells, sends the entry packets once, runs its logic in fixed steps and treats a lost connection,
/// a missing map and a corrupt map as a lost world.
/// </summary>
public sealed class GameSceneTests : IDisposable
{
    private const string CharacterName = "Marcus";
    private const int MapId = 1;

    private sealed class FixedRandom(int value) : Random
    {
        public override int Next(int maxValue) => value % maxValue;
    }

    private readonly SceneFixture _fixture = new();
    private readonly FakeServer _map = new();
    private readonly FakeServer _global = new();
    private readonly List<SceneId> _switches = [];
    private WorldSession? _session;

    public GameSceneTests()
    {
        _fixture.Game.Scenes = new SceneManager(id =>
        {
            _switches.Add(id);
            return new Stub();
        });
    }

    private sealed class Stub : IScene
    {
        public int FrameIntervalMs => 0;
        public void Init() { }
        public void Handle(InputEvent input) { }
        public void Frame(DRPG.Engine.Rendering.IRenderer renderer, ulong nowMs) { }
        public void Dispose() { }
    }

    public void Dispose()
    {
        _session?.Dispose();
        _fixture.Game.World?.Dispose();
        _map.Dispose();
        _global.Dispose();
        _fixture.Dispose();
    }

    private void UseData(int mapId = MapId, string? code = "R001", IReadOnlyList<string[]>? npcs = null, IReadOnlyList<string[]>? popUps = null)
    {
        var table = PackArchive.Open(_fixture.Game.Install.TablePath);
        var rows = new Dictionary<string, IReadOnlyList<string[]>>(StringComparer.OrdinalIgnoreCase)
        {
            ["map"] = new List<string[]> { new[] { $"{mapId}", "Test Plains", "0", "0", code ?? "" } },
        };
        if (npcs is not null)
        {
            rows["NPC_INFO"] = npcs;
            rows["Custom_AvatarNPC"] = new List<string[]> { new[] { "2" } };
        }
        if (popUps is not null)
            rows["Pop-UpWindow"] = popUps;
        _fixture.Game.Data = new GameData(_fixture.Resource, table, rows, new Dictionary<string, byte[]>(), new TextAttach(), new ProhibitedWords(),
            new Dictionary<string, SpriteFile>());
    }

    private static CharacterDataPacket Character(byte tamerId = 1, ushort species = 3, bool withLeader = true)
    {
        var packet = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min])
            with { Uid = 7, Serial = new Serial(1, 2), Name = CharacterName, TamerId = tamerId, Level = 12, X = 5, Y = 6, ServerUnixTime = 1_800_000_000 };
        if (withLeader)
        {
            var party = packet.Party.ToArray();
            party[0] = DigimonStatus.Empty with { Uid = 9, SpeciesId = species, Name = "Agumon", Level = 5, Hp = 50, MaxHp = 100 };
            packet = packet with { Party = party };
        }
        return packet;
    }

    /// <summary>A world entry whose session is connected to the map (the <c>0x49</c> ×3 are in): the scene may start.</summary>
    private WorldSession ConnectedSession(int mapId = MapId, bool firstEntry = true)
    {
        var settings = new ClientSettings(ClientSettings.Local.Login, ClientSettings.Local.Channel, _map.Address, _global.Address);
        _session = new WorldSession(settings, _fixture.Game.Command, _fixture.Log.Add);
        var slot = new CharacterListSlot(Uid: 7, TamerId: 1, Name: CharacterName, Level: 12, X: 5, Y: 6, LeaderSpeciesId: 3, LeaderLevel: 5,
            LeaderName: "Agumon", TotalBattles: 0, TotalWins: 0, Slot: 0, MapId: (byte)mapId, CheckOffset: 0);
        _fixture.Game.World = new WorldEntry(slot, 0) { Session = _session };
        _session.Start(CharacterName, firstEntry);
        Pump(() => _session.Step == WorldStep.Connected && _map.Received.Count >= 3);
        return _session;
    }

    /// <summary>Frames of the loading screen, one every <see cref="WorldLoading.FrameMs"/>, from <paramref name="t"/> while <paramref name="go"/>.</summary>
    private ulong FramesWhile(GameScene scene, ulong t, Func<bool> go)
    {
        for (int guard = 0; go() && guard < 10_000; guard++, t += WorldLoading.FrameMs)
            scene.Frame(_fixture.Renderer, t);
        return t;
    }

    /// <summary>
    /// The whole loading screen: the first run until the <c>0x01</c>, the fake server's character and bags, the second run until the field
    /// (or a lost world). Returns the time of the frame that ended it.
    /// </summary>
    private ulong RunLoading(GameScene scene, CharacterDataPacket? character = null, InventoryDataPacket? inventory = null)
    {
        ulong t = FramesWhile(scene, 0, () => scene.Loading.Phase == LoadingPhase.PreMap);
        Pump(() => _map.Received.Count >= 4);
        _map.Send(character ?? Character());
        _map.Send(inventory ?? ClientPacket.Parse<InventoryDataPacket>(new byte[InventoryDataPacket.Length.Min]));
        Pump(() => _session!.Step == WorldStep.DataReady);
        t = FramesWhile(scene, t, () => scene.Loading.Showing && !scene.ConnectionLost);
        return t - WorldLoading.FrameMs;
    }

    /// <summary>Connected, scene up, loading screen run: the world is entered at the returned time.</summary>
    private (GameScene Scene, ulong Entered) Enter(CharacterDataPacket? character = null, int mapId = MapId, bool firstEntry = true, int rand = 0,
        InventoryDataPacket? inventory = null)
    {
        ConnectedSession(mapId, firstEntry);
        var scene = NewScene(rand);
        return (scene, RunLoading(scene, character, inventory));
    }

    private void Pump(Func<bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < deadline)
        {
            _session?.Update();
            Thread.Sleep(5);
        }
        Assert.True(done(), "the condition did not come in time");
    }

    private GameScene NewScene(int rand = 0)
    {
        var scene = new GameScene(_fixture.Game, new FixedRandom(rand));
        scene.Init();
        return scene;
    }

    [Fact]
    public void Without_a_connection_to_the_map_the_scene_goes_back_to_the_world_selection()
    {
        UseData();
        using var scene = new GameScene(_fixture.Game, new FixedRandom(0));

        scene.Init();
        _fixture.Game.Scenes.Frame(_fixture.Renderer, 0);

        Assert.Equal([SceneId.Server], _switches);
        scene.Frame(_fixture.Renderer, 10);                            // an aborted scene draws and sends nothing
        Assert.Empty(_fixture.Renderer.Draws);
    }

    [Fact]
    public void A_world_that_is_not_connected_yet_also_goes_back()
    {
        UseData();
        var settings = new ClientSettings(ClientSettings.Local.Login, ClientSettings.Local.Channel, _map.Address, _global.Address);
        _session = new WorldSession(settings, _fixture.Game.Command, _fixture.Log.Add);       // never started
        _fixture.Game.World = new WorldEntry(new CharacterListSlot(7, 1, CharacterName, 1, 0, 0, 3, 1, "A", 0, 0, 0, 1, 0), 0) { Session = _session };
        using var scene = new GameScene(_fixture.Game, new FixedRandom(0));

        scene.Init();
        _fixture.Game.Scenes.Frame(_fixture.Renderer, 0);

        Assert.Equal([SceneId.Server], _switches);
    }


    [Fact]
    public void The_loading_screen_shows_before_the_field_and_hides_the_cursor()
    {
        UseData();
        ConnectedSession();
        using var scene = NewScene();

        scene.Frame(_fixture.Renderer, 0);

        Assert.True(scene.Loading.Showing);
        Assert.False(scene.ShowCursor);
        Assert.Contains(_fixture.Renderer.Draws, d => (d.X, d.Y, d.Texture.Width) == (0, 0, 800));       // loading_image
        Assert.Contains(_fixture.Renderer.Draws, d => (d.X, d.Y, d.Texture.Width) == (0, 550, 800));     // loading_under_line
        Assert.Contains(_fixture.Renderer.Draws, d => (d.X, d.Y) == (740, 540));                         // game_end_gauge
        Assert.False(scene.WorldEntered);
    }

    [Fact]
    public void The_0x01_goes_out_after_16_frames_and_one_more_second()
    {
        UseData();
        var session = ConnectedSession();
        using var scene = NewScene();

        // ✅ frames every 90 ms; the 16th (t = 1350) starts the 1 s timer at its end (1430); the first loop at or past 2430 joins
        FramesWhile(scene, 0, () => scene.Loading.FramesDrawn < 27);
        Assert.Equal(WorldStep.Connected, session.Step);
        Assert.Equal(LoadingPhase.PreMap, scene.Loading.Phase);
        Assert.Equal(0, scene.Loading.Tip);

        scene.Frame(_fixture.Renderer, 2430);
        Assert.Equal(WorldStep.Joining, session.Step);
        Assert.Equal(LoadingPhase.WaitingForData, scene.Loading.Phase);
        Pump(() => _map.Received.Count >= 4);
        Assert.Equal((ushort)MapOpcode.JoinCharacter, _map.Received[3]);
    }

    [Fact]
    public void Frames_that_come_faster_than_the_loading_loop_do_not_speed_it_up()
    {
        UseData();
        ConnectedSession();
        using var scene = NewScene();

        for (ulong t = 0; t < 900; t += 16)                             // a 60 FPS display: 57 frames in 0.9 s
            scene.Frame(_fixture.Renderer, t);

        Assert.Equal(10, scene.Loading.FramesDrawn);                   // one loading frame per 90 ms
        Assert.Contains(_fixture.Renderer.Draws, d => (d.X, d.Y) == (740, 540));   // the screen is drawn on every display frame
    }

    [Fact]
    public void The_map_loading_lasts_at_least_16_frames_and_the_entry_packets_wait_for_its_end()
    {
        UseData();
        var session = ConnectedSession();
        using var scene = NewScene(rand: 7);
        ulong t = FramesWhile(scene, 0, () => scene.Loading.Phase == LoadingPhase.PreMap);
        Pump(() => _map.Received.Count >= 4);
        _map.Send(Character());
        _map.Send(ClientPacket.Parse<InventoryDataPacket>(new byte[InventoryDataPacket.Length.Min]));
        Pump(() => session.Step == WorldStep.DataReady);
        int before = scene.Loading.FramesDrawn;

        scene.Frame(_fixture.Renderer, t);                               // the map loads at once, the screen stays
        Assert.Equal(LoadingPhase.Map, scene.Loading.Phase);
        Assert.Equal(0, scene.Loading.Tip);                               // ✅ +0xf803: the frame after the 0x01 shows tip 0
        t += WorldLoading.FrameMs + WorldLoading.JoinedFrameExtraMs;
        scene.Frame(_fixture.Renderer, t);
        Assert.Equal(7, scene.Loading.Tip);                               // then rand() & 15

        FramesWhile(scene, t + WorldLoading.FrameMs, () => scene.Loading.Showing);
        Assert.Equal(WorldLoading.MinimumFrames, scene.Loading.FramesDrawn - before);
        Assert.True(scene.WorldEntered);
        Assert.True(scene.ShowCursor);
        Assert.Equal(WorldStep.InWorld, session.Step);
        Pump(() => _map.Received.Count >= 7);
        Assert.Equal([(ushort)MapOpcode.RefreshCharacterInfoReq, (ushort)MapOpcode.Rename, (ushort)MapOpcode.Unknown121], _map.Received.Skip(4).Take(3));
    }

    [Fact]
    public void A_world_sent_before_the_0x01_is_kept_and_used_after_the_join()
    {
        UseData();
        var session = ConnectedSession();
        _map.Send(Character());                                           // a server that does not wait for the 0x01
        _map.Send(ClientPacket.Parse<InventoryDataPacket>(new byte[InventoryDataPacket.Length.Min]));
        Pump(() => session.Inventory is not null);
        Assert.Equal(WorldStep.Connected, session.Step);
        using var scene = NewScene();

        ulong t = FramesWhile(scene, 0, () => scene.Loading.Phase == LoadingPhase.PreMap);
        Assert.Equal(WorldStep.DataReady, session.Step);
        FramesWhile(scene, t, () => scene.Loading.Showing);
        Assert.True(scene.WorldEntered);
    }

    [Fact]
    public void The_map_is_loaded_when_the_world_data_is_in_and_the_entry_packets_go_out_in_order()
    {
        UseData();
        var (scene, _) = Enter();
        using var owned = scene;

        Assert.True(scene.WorldEntered);
        Assert.False(scene.ConnectionLost);
        Assert.Equal(WorldStep.InWorld, _session!.Step);
        Assert.True(_fixture.Game.HasEnteredWorld);
        Assert.Equal(20 * 64, scene.Field!.PixelWidth);
        Pump(() => _map.Received.Count >= 7);
        Assert.Equal([(ushort)MapOpcode.RefreshCharacterInfoReq, (ushort)MapOpcode.Rename, (ushort)MapOpcode.Unknown121], _map.Received.Skip(4).Take(3));
        Pump(() => _global.Received.Count >= 1);
    }

    [Fact]
    public void The_entry_packets_are_not_sent_while_the_data_is_missing()
    {
        UseData();
        ConnectedSession();
        using var scene = NewScene();
        ulong t = FramesWhile(scene, 0, () => scene.Loading.Phase == LoadingPhase.PreMap);
        Pump(() => _map.Received.Count >= 4);
        _map.Send(Character());                                        // the bags are missing
        Pump(() => _session!.Character is not null);

        int frames = 0;
        FramesWhile(scene, t, () => frames++ < 40);                    // 3.6 s of frames with no bags
        Thread.Sleep(100);

        Assert.False(scene.WorldEntered);
        Assert.Equal(LoadingPhase.WaitingForData, scene.Loading.Phase);
        Assert.Equal(4, _map.Received.Count);
        Assert.False(_fixture.Game.HasEnteredWorld);
    }

    [Fact]
    public void The_121_goes_only_on_the_first_entry_of_the_run()
    {
        UseData();
        var (scene, _) = Enter(firstEntry: false);
        using var owned = scene;

        Pump(() => _map.Received.Count >= 6);
        Thread.Sleep(100);

        Assert.DoesNotContain((ushort)MapOpcode.Unknown121, _map.Received);
    }


    private static readonly Serial Leader = new(1, 3);

    /// <summary>A PvE battle against the fake server: the leader (<see cref="Leader"/>) and one wild; <paramref name="beforeEnd"/> goes before the 0x6D.</summary>
    private ulong FightAndReturn(GameScene scene, ulong t, ushort species, Action? onBattle = null, params byte[][] beforeEnd)
    {
        var mine = DigimonStatus.Empty with { Uid = 9, Serial = Leader, SpeciesId = species, Name = "Agumon", Level = 5, Hp = 50, MaxHp = 100, Stage = 1 };
        var theirs = DigimonStatus.Empty with { Serial = new Serial(1, 4), SpeciesId = 1, Name = "Yuramon", Level = 1, Hp = 10, MaxHp = 10, Stage = 1 };
        _map.Send(new BattleStartResPacket(new Serial(1, 99), 1, 2));
        _map.Send(new BattleCreateS2CPacket([theirs], [mine]));
        for (int i = 0; i < 400 && !scene.Battle.IsInBattle; i++)
        {
            _session!.Update();
            scene.Frame(_fixture.Renderer, t += 33);
        }
        Assert.True(scene.Battle.IsInBattle);
        onBattle?.Invoke();

        foreach (var packet in beforeEnd)
            _map.SendRaw(packet);
        _map.Send(new BattleEndS2CPacket(BattleEndResult.Victory));
        for (int i = 0; i < 3000 && scene.Battle.IsInBattle; i++)
        {
            _session!.Update();
            scene.Frame(_fixture.Renderer, t += 33);
        }
        Assert.False(scene.Battle.IsInBattle);
        return t;
    }

    private static CharacterDataPacket WithLeader(ushort species)
    {
        var packet = Character(species: species);
        var party = packet.Party.ToArray();
        party[0] = party[0] with { Serial = Leader };
        return packet with { Party = party };
    }

    [Fact]
    public void F1_table_npcs_are_still_on_the_map_after_a_battle()
    {
        UseData(npcs: [[$"{MapId}", "322", "Yamaki", "0", "2", "2", "NPC_yamaki", "icon_npc", "0", "1", "0", "0", "0", "2", "1"]]);
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;
        var area = scene.State!.Area;
        Assert.Single(area.Npcs.All);

        t = FightAndReturn(scene, t, species: 3);
        for (int i = 0; i < 60; i++)
            scene.Frame(_fixture.Renderer, t += 33);

        Assert.Same(area, scene.State!.Area);
        Assert.Single(scene.State.Area.Npcs.All);
    }

    [Fact]
    public void F1_the_quest_panels_hidden_by_the_battle_come_back_on_the_field()
    {
        UseData(popUps: [["22008", "10", "1", "1", "50", "60", "Find Nyang", "Admin Bureau", "1"]]);
        var items = Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray();
        items[0] = ItemData.Empty with { ItemId = 22008, Amount = 1 };
        var cards = Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray();
        var (scene, t) = Enter(WithLeader(3), inventory: new InventoryDataPacket(new InventoryBags(cards, items)));
        using var owned = scene;
        Assert.True(scene.Windows.IsOpen(QuestNoticeWindow.WindowId));

        FightAndReturn(scene, t, species: 3, onBattle: () => Assert.False(scene.Windows.IsOpen(QuestNoticeWindow.WindowId)));

        // ✅ 0x00aba0e0 mode 1: windows 5 and 0x17b open again
        Assert.True(scene.Windows.IsOpen(QuestNoticeWindow.WindowId));
        Assert.True(scene.Windows.IsOpen(MiniMapWindow.WindowId));
    }

    [Fact]
    public void Escape_in_a_battle_does_not_open_the_exit_window()
    {
        UseData();
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;

        FightAndReturn(scene, t, species: 3, onBattle: () =>
        {
            // ✅ 0x00b4c080: Escape works only in field mode (+0x80 == 1)
            scene.Handle(new KeyEvent(GameKey.Escape));
            Assert.False(scene.Windows.IsOpen(WindowManager.ExitWindow));
        });

        scene.Handle(new KeyEvent(GameKey.Escape));
        Assert.True(scene.Windows.IsOpen(WindowManager.ExitWindow));
    }

    [Fact]
    public void F2_the_field_partner_keeps_the_form_the_leader_ended_the_battle_with()
    {
        UseData();
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;
        Assert.Equal(3, scene.State!.Party.PartnerSpecies);

        // ✅ 0x84 with the evolved species (the aura keeps the evolution): the map shows it afterwards
        var evolved = DigimonStatus.Empty with { Uid = 9, Serial = Leader, SpeciesId = 7, Name = "Greymon", Level = 5, Hp = 50, MaxHp = 100, Stage = 2 };
        FightAndReturn(scene, t, species: 3, beforeEnd: [TwoWayPacket.Encode(new BattleDigimonStatusS2CPacket(evolved))]);

        Assert.Equal(7, scene.State!.Party.PartnerSpecies);
        Assert.Equal(7, _session!.Character!.Party[0].SpeciesId);
    }

    [Fact]
    public void F2_a_battle_that_ends_in_the_same_form_keeps_the_partner()
    {
        UseData();
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;
        var animation = scene.State!.Party.PartnerAnimation;

        FightAndReturn(scene, t, species: 3);

        Assert.Equal(3, scene.State!.Party.PartnerSpecies);
        Assert.Same(animation, scene.State.Party.PartnerAnimation);
    }

    [Fact]
    public void The_tamer_and_the_digimon_stand_on_the_centre_of_their_cells()
    {
        UseData();
        var (scene, _) = Enter();
        using var owned = scene;

        Assert.Equal((5 * 64 + 32, 6 * 32 + 16), (scene.State!.Party.Tamer.WorldX, scene.State.Party.Tamer.WorldY));
        Assert.Equal((4 * 64 + 32, 5 * 32 + 16), (scene.State!.Party.Partner!.WorldX, scene.State.Party.Partner.WorldY));          // one cell up and to the left
        Assert.NotNull(scene.State!.Party.TamerAnimation);
        Assert.NotNull(scene.State!.Party.PartnerAnimation);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void These_tamers_have_no_digimon_on_the_map(int tamerId)
    {
        UseData();
        var (scene, _) = Enter(Character((byte)tamerId));
        using var owned = scene;

        Assert.True(scene.WorldEntered);
        Assert.Null(scene.State!.Party.PartnerAnimation);
    }

    [Fact]
    public void A_character_with_no_leader_has_no_digimon_on_the_map()
    {
        UseData();
        var (scene, _) = Enter(Character(withLeader: false));
        using var owned = scene;

        Assert.True(scene.WorldEntered);
        Assert.Null(scene.State!.Party.PartnerAnimation);
        Assert.NotNull(scene.State!.Party.TamerAnimation);
    }

    [Fact]
    public void The_initial_phase_of_the_loop_is_a_random_number_below_8()
    {
        UseData();
        var (scene, _) = Enter(rand: 1234);
        using var owned = scene;

        Assert.Equal(1234 % 8, scene.State!.Party.TamerAnimation!.Offset);
        Assert.Equal(1234 % 8, scene.State!.Party.PartnerAnimation!.Offset);
    }

    [Fact]
    public void The_logic_runs_in_fixed_steps_of_the_real_time()
    {
        UseData();
        var (scene, entered) = Enter();                                 // the clock of the logic starts when the loading screen ends
        using var owned = scene;
        Assert.Equal(0, scene.State!.Party.PartnerAnimation!.IdleCounter);

        scene.Frame(_fixture.Renderer, entered + 500);                  // half a second: 15 steps (✅ 30 a second)
        Assert.Equal(15, scene.State!.Party.PartnerAnimation.IdleCounter);

        scene.Frame(_fixture.Renderer, entered + 500 + 20);             // 20 ms are not a whole step (33.3 ms)
        Assert.Equal(15, scene.State!.Party.PartnerAnimation.IdleCounter);

        scene.Frame(_fixture.Renderer, entered + 1000);                 // a second since the start: 30 steps in all
        Assert.Equal(30, scene.State!.Party.PartnerAnimation.IdleCounter);
    }

    [Fact]
    public void A_stall_of_many_seconds_runs_at_most_the_cap_of_steps_in_one_frame()
    {
        UseData();
        var (scene, entered) = Enter();
        using var owned = scene;

        // 1000 s = 30000 due steps: the frame runs 10000 of them and the next frames go on from the real time, not from a backlog
        scene.Frame(_fixture.Renderer, entered + 1_000_000);
        scene.Frame(_fixture.Renderer, entered + 1_000_000 + 1000);

        Assert.Equal((10_000 + 30) % 320, scene.State!.Party.PartnerAnimation!.IdleCounter);
        Assert.False(scene.ConnectionLost);
    }

    [Fact]
    public void The_field_shows_up_at_once_without_a_brightening()
    {
        UseData();
        var (scene, entered) = Enter();
        using var owned = scene;

        // ✅ 0x00b4e550: the 0x5f marker of the 0x03 handler goes back to 0 on the first field frame, nothing darkens the screen
        Assert.Empty(_fixture.Renderer.Darkens);
        scene.Frame(_fixture.Renderer, entered + 1000);
        scene.Frame(_fixture.Renderer, entered + 2000);
        Assert.Empty(_fixture.Renderer.Darkens);
    }

    /// <summary>The field's draws of the digimon (003_1, 80 wide) and of the tamer's body (a_00, 100 wide), in order.</summary>
    private (List<FakeRenderer.DrawCall> Digimon, List<FakeRenderer.DrawCall> Body) FieldDraws(SpriteOptions options)
    {
        UseData();
        _fixture.Game.SpriteOptions = options;
        var (scene, entered) = Enter();
        using var owned = scene;
        _fixture.Renderer.Draws.Clear();

        scene.Frame(_fixture.Renderer, entered + 16);

        var draws = _fixture.Renderer.Draws;
        return (draws.Where(d => d.Texture.Width == 80).ToList(), draws.Where(d => d.Texture.Width == 100).ToList());
    }

    [Fact]
    public void With_the_options_the_digimon_is_its_shadow_its_edge_and_its_sprite_at_the_same_corner()
    {
        var (digimon, body) = FieldDraws(SpriteOptions.Default);

        Assert.Equal([SpriteEffects.NormalAlpha, SpriteEffects.NormalAlpha, IRenderer.OpaqueAlpha], digimon.Select(d => d.Alpha));
        Assert.Single(digimon.Select(d => (d.X, d.Y)).Distinct());
        Assert.Equal([SpriteEffects.NormalAlpha, IRenderer.OpaqueAlpha], body.Select(d => d.Alpha));     // the tamer's shadow, then its body
        Assert.Single(body.Select(d => (d.X, d.Y)).Distinct());
    }

    [Fact]
    public void Without_the_shadow_and_anti_options_only_the_sprites_are_drawn()
    {
        var (digimon, body) = FieldDraws(SpriteOptions.Default with { Shadow = false, Edge = false });

        Assert.Equal([IRenderer.OpaqueAlpha], digimon.Select(d => d.Alpha));
        Assert.Equal([IRenderer.OpaqueAlpha], body.Select(d => d.Alpha));
    }

    [Fact]
    public void The_anti_option_alone_draws_only_the_digimon_edge()
    {
        var (digimon, body) = FieldDraws(SpriteOptions.Default with { Shadow = false });

        Assert.Equal([SpriteEffects.NormalAlpha, IRenderer.OpaqueAlpha], digimon.Select(d => d.Alpha));
        Assert.Single(body);
    }

    [Fact]
    public void The_field_and_the_hud_are_drawn_every_frame_of_the_scene()
    {
        UseData();
        var (scene, entered) = Enter();
        using var owned = scene;
        _fixture.Renderer.Draws.Clear();

        scene.Frame(_fixture.Renderer, entered + 16);

        Assert.NotEmpty(_fixture.Renderer.Draws);
        Assert.DoesNotContain(_fixture.Renderer.Draws, d => (d.X, d.Y) == (740, 540));   // the loading screen is gone
    }

    [Fact]
    public void A_map_the_table_does_not_know_is_a_lost_world_and_nothing_is_sent_to_the_server()
    {
        UseData(mapId: 99);                                            // the character's map (1) has no row
        var (scene, _) = Enter();
        using var owned = scene;
        Thread.Sleep(100);

        Assert.True(scene.ConnectionLost);
        Assert.False(scene.WorldEntered);
        Assert.False(_fixture.Game.HasEnteredWorld);
        Assert.Equal(4, _map.Received.Count);                          // 0x49 ×3 and 0x01; no 0x04, no 0xF0
        Assert.Contains(_fixture.Log, line => line.Contains("LoadMap Error"));
    }

    [Fact]
    public void A_map_without_a_code_or_missing_from_the_pack_is_a_lost_world()
    {
        UseData(code: "");
        var (scene, _) = Enter();
        using var owned = scene;
        Assert.True(scene.ConnectionLost);
    }

    [Fact]
    public void A_corrupt_map_file_is_a_lost_world_not_a_crash()
    {
        UseData(code: "R002");                                        // map\r002.map is three bytes
        var (scene, _) = Enter();
        using var owned = scene;

        Assert.True(scene.ConnectionLost);
        Assert.False(scene.WorldEntered);
        Assert.Contains(_fixture.Log, line => line.Contains("LoadMap Error"));
    }

    [Fact]
    public void A_connection_lost_during_the_loading_screen_ends_it()
    {
        UseData();
        ConnectedSession();
        using var scene = NewScene();
        scene.Frame(_fixture.Renderer, 0);

        _map.CloseClient();
        Pump(() => _session!.Step == WorldStep.Failed);
        _fixture.Renderer.Draws.Clear();
        scene.Frame(_fixture.Renderer, 90);

        Assert.True(scene.ConnectionLost);
        Assert.DoesNotContain(_fixture.Renderer.Draws, d => (d.X, d.Y) == (740, 540));
        Assert.Equal(3, _map.Received.Count);                          // the 0x01 never went out
    }

    [Fact]
    public void A_lost_connection_shows_the_text_and_a_click_goes_back_to_the_world_selection()
    {
        UseData();
        var (scene, entered) = Enter();
        using var owned = scene;
        Pump(() => _map.Received.Count >= 7);

        _map.CloseClient();
        Pump(() => _session!.Step == WorldStep.Failed);
        scene.Frame(_fixture.Renderer, entered + 100);
        Assert.True(scene.ConnectionLost);
        Assert.Empty(_switches);                                       // not yet: the text waits for the click

        _fixture.Game.Mouse.Handle(new MouseButtonEvent(400, 300, true), entered + 200);
        scene.Frame(_fixture.Renderer, entered + 200);
        _fixture.Game.Scenes.Frame(_fixture.Renderer, entered + 200);

        Assert.Equal([SceneId.Server], _switches);
        Assert.Null(_fixture.Game.World);
    }

    [Fact]
    public void The_scene_logs_its_frame_statistics_when_it_ends()
    {
        UseData();
        var (scene, entered) = Enter();
        scene.Frame(_fixture.Renderer, entered + 16);

        scene.Dispose();

        Assert.Contains(_fixture.Log, line => line.StartsWith("game scene:"));
    }
    /// <summary>Runs frames until <paramref name="done"/>, pumping the session.</summary>
    private ulong FramesUntil(GameScene scene, ulong t, Func<bool> done)
    {
        for (int i = 0; i < 400 && !done(); i++)
        {
            _session!.Update();
            scene.Frame(_fixture.Renderer, t += 33);
        }
        Assert.True(done(), "the condition did not come in time");
        return t;
    }

    private static TamerRefreshPacket Refresh(ushort level, int exp, int wins, int battles, ItemData crest)
    {
        var refresh = TamerRefreshPacket.Of(level, exp, expToNext: 900, wins: wins, battles: battles);
        refresh.Primary[0] = crest;
        return refresh;
    }

    [Fact]
    public void A_0xB1_on_the_field_is_copied_over_the_tamer_at_once()
    {
        UseData();
        var (scene, t) = Enter();
        using var owned = scene;
        var crest = ItemData.Empty with { Uid = 31, ItemId = 107, Type = 1, Amount = 1 };

        _map.Send(Refresh(13, 40, wins: 4, battles: 6, crest));
        FramesUntil(scene, t, () => _session!.Character!.Level == 13);

        // ✅ 0x00b5c170: level, EXP, next, wins, battles and the records
        var tamer = _session!.Character!;
        Assert.Equal((40, 900, 4, 6), (tamer.Exp, tamer.ExpToNextLevel, tamer.TotalWins, tamer.TotalBattles));
        Assert.Equal((31u, 107u), (tamer.PrimaryEquipment[0].Uid, tamer.PrimaryEquipment[0].ItemId));
    }

    [Fact]
    public void A_0xB1_in_a_battle_waits_for_the_return_to_the_field()
    {
        UseData();
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;
        var crest = ItemData.Empty with { Uid = 31, ItemId = 107, Type = 1, Amount = 1 };

        // ✅ 0xabf5ed: in battle it is kept (scene+0x7b8) and 0x00afdd70 applies it on the way back
        FightAndReturn(scene, t, species: 3, onBattle: () => Assert.Equal(12, _session!.Character!.Level),
            beforeEnd: [TwoWayPacket.Encode(Refresh(13, 40, wins: 1, battles: 1, crest))]);

        Assert.Equal(13, _session!.Character!.Level);
        Assert.Equal(1, _session.Character.TotalWins);
        Assert.Equal((31u, 107u), (_session.Character.PrimaryEquipment[0].Uid, _session.Character.PrimaryEquipment[0].ItemId));
    }

    [Fact]
    public void The_battle_bits_are_added_to_the_tamer()
    {
        UseData();
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;

        // ✅ 0x00afde90: the BITs a digimon shows are added to tamer+0x12f0
        FightAndReturn(scene, t, species: 3, beforeEnd: [TwoWayPacket.Encode(new BattleRewardBitExpS2CPacket(Leader, 10, 7.5))]);

        Assert.Equal(7.5, _session!.Character!.Bits);
    }

    [Fact]
    public void A_0xFC_replaces_the_bits_and_both_bags()
    {
        UseData();
        var (scene, t) = Enter();
        using var owned = scene;
        var items = Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray();
        items[3] = ItemData.Empty with { Uid = 5, ItemId = 25, Amount = 2 };
        var cards = Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray();

        // ✅ 0x00af3860
        _map.Send(new InventoryRefreshS2CPacket(1234, new InventoryBags(cards, items)));
        FramesUntil(scene, t, () => _session!.Character!.Bits == 1234);

        Assert.Equal(25u, _session!.Inventory!.Bags.Items[3].ItemId);
    }
    [Fact]
    public void A_failed_capture_sends_0x69_when_its_effect_ends()
    {
        UseData();
        var (scene, t) = Enter(WithLeader(3));
        using var owned = scene;
        var mine = DigimonStatus.Empty with { Uid = 9, Serial = Leader, SpeciesId = 3, Name = "Agumon", Level = 5, Hp = 50, MaxHp = 100, Stage = 1 };
        var theirs = DigimonStatus.Empty with { Serial = new Serial(1, 4), SpeciesId = 1, Name = "Yuramon", Level = 1, Hp = 10, MaxHp = 10, Stage = 1 };
        _map.Send(new BattleStartResPacket(new Serial(1, 99), 1, 2));
        _map.Send(new BattleCreateS2CPacket([theirs], [mine]));
        t = FramesUntil(scene, t, () => scene.Battle.IsInBattle);
        for (int i = 0; i < 200; i++)
        {
            _session!.Update();
            scene.Frame(_fixture.Renderer, t += 33);
        }
        int readies = _map.Received.Count(op => op == (ushort)MapOpcode.BattleBegin);

        // ✅ captures.db conn 108: 0xB3 (failure), then C2S 0x69 when the outcome effect ends; the server waits for it
        _map.Send(new BattleCaptureS2CPacket(false, new Serial(1, 2), theirs, Leader));
        for (int i = 0; i < 600 && _map.Received.Count(op => op == (ushort)MapOpcode.BattleBegin) == readies; i++)
        {
            _session!.Update();
            scene.Frame(_fixture.Renderer, t += 33);
            Thread.Sleep(1);
        }
        Assert.Equal(readies + 1, _map.Received.Count(op => op == (ushort)MapOpcode.BattleBegin));
    }
}
