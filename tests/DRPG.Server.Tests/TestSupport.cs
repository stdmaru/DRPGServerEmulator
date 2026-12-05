using DRPG.Shared.Formats.Pack;
using System.Net;
using System.Reflection;
using DRPG.Server.Configuration;
using DRPG.Server.Data.GameData;
using DRPG.Server.Data.Persistence;
using DRPG.Server.Data.Repositories;
using DRPG.Server.Game;
using DRPG.Server.Game.Battle;
using DRPG.Server.Game.Digimons;
using DRPG.Server.Game.Economy;
using DRPG.Server.Game.Entities;
using DRPG.Server.Game.Items;
using DRPG.Server.Game.Npcs;
using DRPG.Server.Game.Shop;
using DRPG.Server.Game.World;
using DRPG.Server.Network;
using DRPG.Server.Network.Handlers;
using DRPG.Server.Network.Packets.Map;
using DRPG.Shared.Protocol;
using DRPG.Server.Network.Traffic;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace DRPG.Server.Tests;

internal static class TestSupport
{
    private static readonly Lazy<GameData> LazyData = new(() =>
        GameDataLoader.Load(Path.Combine(AppContext.BaseDirectory, "Resources"), Pack));

    /// <summary>Pacote sintético em Fixtures/client (gerado de Fixtures/client-src).</summary>
    public static PackArchive Pack => PackArchive.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "client", "table.hf"));

    public static GameData Data => LazyData.Value;

    public static IOptions<GameOptions> GameOptions(Action<GameOptions>? configure = null)
    {
        var o = new GameOptions();
        configure?.Invoke(o);
        return Options.Create(o);
    }

    public static IOptions<NetworkOptions> NetworkOptions(Action<NetworkOptions>? configure = null)
    {
        var o = new NetworkOptions();
        configure?.Invoke(o);
        return Options.Create(o);
    }

    /// <summary>Sessão sem socket, vinda de <paramref name="address"/> (padrão 127.0.0.1).</summary>
    public static Session NewSession(ServerRole role = ServerRole.Map, string address = "127.0.0.1") =>
        new(null, role, Traffic().Start(role), NullLogger.Instance, new PacketTrace(NullLogger<PacketTrace>.Instance),
            new IPEndPoint(IPAddress.Parse(address), 50_000));

    /// <summary>Limites de tráfego com as opções padrão (ou ajustadas) sobre <paramref name="time"/>.</summary>
    public static TrafficLimits Traffic(Action<NetworkOptions>? configure = null, TimeProvider? time = null) =>
        new(NetworkOptions(configure), time ?? TimeProvider.System);

    public static GameWorld NewWorld() => new(NullLogger<GameWorld>.Instance);

    /// <summary><see cref="ItemService"/> para entregas na thread do teste (o depósito da conta não é usado).</summary>
    public static ItemService Items() =>
        new(new CharacterTransfers(NewWorld(), new PersistenceQueue(), NullLogger<CharacterTransfers>.Instance), new InMemoryCashStore(), Clock);

    /// <summary>Motivo de auditoria para testes que não olham a auditoria.</summary>
    public static EconomyReason Reason { get; } = new(EconomySource.Gm, "test");

    public static IOptions<PersistenceOptions> PersistenceOptions(Action<PersistenceOptions>? configure = null)
    {
        var o = new PersistenceOptions { RetryBaseMilliseconds = 1, RetryMaxMilliseconds = 1 };
        configure?.Invoke(o);
        return Options.Create(o);
    }

    /// <summary>Dead-letter numa pasta temporária nova (ou em <paramref name="directory"/>, para simular reinício).</summary>
    public static DeadLetterStore DeadLetters(string? directory = null) =>
        new(PersistenceOptions(o => o.DeadLetterPath = directory ?? Path.Combine(Path.GetTempPath(), "drpg-dead-letter-" + Guid.NewGuid().ToString("N"))),
            Clock, NullLogger<DeadLetterStore>.Instance);

    /// <summary>Consumidor da fila com espera de 1 ms entre tentativas.</summary>
    public static PersistenceService NewPersistenceService(PersistenceQueue queue, DeadLetterStore? deadLetters = null,
        Action<PersistenceOptions>? configure = null) =>
        new(queue, deadLetters ?? DeadLetters(), PersistenceOptions(configure), TimeProvider.System, NullLogger<PersistenceService>.Instance);

    /// <summary>Trabalho de teste que grava o personagem <paramref name="characterUid"/>.</summary>
    public static PersistenceJob Job(uint characterUid, Func<CancellationToken, Task> run, string name = "test") =>
        new(name, async ct =>
        {
            await run(ct);
            return true;
        })
        {
            CharacterUid = characterUid,
        };

    /// <summary>Relógio real; testes de expiração usam um <see cref="GameClock"/> sobre <see cref="ManualTime"/>.</summary>
    public static IGameClock Clock { get; } = new GameClock(TimeProvider.System);

    /// <summary>Inventário sem tabelas: toda pilha vai até <paramref name="maxStack"/>.</summary>
    public static Inventory EmptyInventory(uint maxStack) => new(_ => null, maxStack, _ => null, Clock);

    /// <summary>Serviço de eventos de EXP sobre um <see cref="FakeExpEventStore"/> (sem evento até um <c>Apply</c>).</summary>
    public static ExpEventService NewExpEvents(IOptions<GameOptions>? options = null, FakeExpEventStore? store = null) =>
        new(store ?? new FakeExpEventStore(), options ?? GameOptions(), NullLogger<ExpEventService>.Instance);

    /// <summary>Sistema de batalha com as dependências reais de jogo e eventos de EXP falsos.</summary>
    public static BattleSystem NewBattles(GameWorld world, GameData? data = null, IOptions<GameOptions>? options = null,
        Taming? taming = null, ExpEventService? expEvents = null)
    {
        data ??= Data;
        options ??= GameOptions();
        return new BattleSystem(world, data, options, NullLogger<BattleSystem>.Instance,
            taming ?? new Taming(data, new DigimonUids(), options), expEvents ?? NewExpEvents(options),
            Guard(data, options));
    }

    /// <summary>Guarda de interação real sobre <paramref name="data"/> (padrão: o pacote sintético).</summary>
    /// <remarks>Sem <paramref name="world"/>, um mundo parado (relógio em zero, como o das zonas dos testes).</remarks>
    public static InteractionGuard Guard(GameData? data = null, IOptions<GameOptions>? options = null, GameWorld? world = null) =>
        new(data ?? Data, world ?? NewWorld(), options ?? GameOptions(), NullLogger<InteractionGuard>.Instance);

    /// <summary>Taming com a guarda real.</summary>
    public static Taming NewTaming(DigimonUids uids, IOptions<GameOptions>? options = null, GameData? data = null)
    {
        options ??= GameOptions();
        return new Taming(data ?? Data, uids, options);
    }

    /// <summary>Uso de item com Taming e guarda reais.</summary>
    public static ItemUseService NewItemUse(GameWorld world, Taming? taming = null, GameData? data = null) =>
        new(taming ?? NewTaming(new DigimonUids(), data: data), Guard(data), world);

    /// <summary>Roteador de escolhas sobre <paramref name="scripts"/>, com os NPCs do pacote sintético.</summary>
    public static NpcScriptRegistry NewNpcRegistry(params NpcScriptBase[] scripts) => new(scripts, Data, Guard());

    /// <summary>Põe o jogador na casa do selvagem (alcance de batalha e de Taming Net) e devolve o serial dele.</summary>
    public static Serial StandBy(this Player player, WildDigimon wild)
    {
        player.Character.X = wild.X;
        player.Character.Y = wild.Y;
        return wild.Serial;
    }

    /// <summary>Põe o personagem ao lado do NPC <paramref name="npcId"/> do mapa <paramref name="mapId"/>.</summary>
    public static Character AtNpc(this Character character, byte mapId, ushort npcId)
    {
        var npc = Data.Npcs.Find(mapId, npcId) ?? throw new ArgumentException($"NPC {mapId}:{npcId} não está no pacote de teste");
        character.MapId = mapId;
        character.X = npc.X;
        character.Y = (short)(npc.Y + 1);
        return character;
    }

    /// <summary><see cref="PlayerSystem"/> sobre <paramref name="world"/>, com uma fila de gravação que ninguém consome.</summary>
    public static PlayerSystem NewPlayers(GameWorld world) =>
        new(world, new ZoneSystem(Data, world, Clock, NullLogger<ZoneSystem>.Instance), NewBattles(world), new PersistenceQueue(),
            new RecordingSnapshotStore(), GameOptions(), NullLogger<PlayerSystem>.Instance);

    /// <summary>
    /// Entrada no mundo de uma conta sem save pendente, pelos dois passos do <see cref="PlayerSystem"/> (na thread do
    /// mundo, ou sem a thread rodando).
    /// </summary>
    public static Player EnterNow(this PlayerSystem players, Session session, AuthenticatedAccount account, Character character)
    {
        var start = players.BeginEntry(session, account);
        Assert.True(start.Accepted);
        Assert.True(start.Ready.IsCompleted, "a conta tem save pendente: use WorldEntry");
        return players.CompleteEntry(session, account, character) ?? throw new InvalidOperationException("entrada descartada");
    }

    /// <summary>Cash Shop sobre o mundo do <paramref name="world"/>, com o depósito e as transferências em <paramref name="store"/>.</summary>
    public static CashShopService NewCashShop(WorldHarness world, InMemoryCashStore store, GameData? data = null) =>
        new(data ?? Data, store, new ItemService(world.Transfers, store, Clock), world.Io, NullLogger<CashShopService>.Instance);

    /// <summary>Opcodes enviados (na ordem) e esvazia a fila.</summary>
    public static List<ushort> SentOpcodes(this Session session) =>
        session.DrainOutgoing().Select(f => PacketHeader.Read(f).Opcode).ToList();

    /// <summary>The refusals of 0x91 sent (uid 0 in the record): the item id each one carries (0 = all zeros).</summary>
    public static List<uint> SentMoveRefusals(this Session session)
    {
        var frames = session.DrainOutgoing();
        Assert.All(frames, f => Assert.Equal((ushort)MapOpcode.ItemDropGet, PacketHeader.Read(f).Opcode));
        Assert.All(frames, f => Assert.Equal(0u, BitConverter.ToUInt32(f, PacketHeader.Length + 20)));
        return frames.Select(f => BitConverter.ToUInt32(f, PacketHeader.Length + 24)).ToList();
    }

    /// <summary>The refusals of 0x90 sent (uid 0 in the card record, the whole body after the route zeros): how many.</summary>
    public static int SentCardMoveRefusals(this Session session)
    {
        var frames = session.DrainOutgoing();
        Assert.All(frames, f => Assert.Equal((ushort)MapOpcode.CardMove, PacketHeader.Read(f).Opcode));
        Assert.All(frames, f => Assert.All(f[(PacketHeader.Length + ItemMoveHeader.Length)..], b => Assert.Equal(0, b)));
        return frames.Count;
    }
}

internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;

    // o relógio monotônico anda junto com Now
    public override long GetTimestamp() => Now.UtcTicks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
}

internal static class Entities
{
    public static DRPG.Server.Game.Entities.Digimon Digimon(ushort species = 10, ushort level = 1) =>
        new(TestSupport.Data, TestSupport.Data.Species[species], level) { Uid = 7, Name = "Guilmon" };

    public static DRPG.Server.Game.Entities.Character Character(byte map = 79) =>
        new(Digimon(), new DRPG.Server.Game.Entities.Inventory(TestSupport.Data.FindItem, 999, _ => null, TestSupport.Clock))
        {
            Uid = 1, AccountUid = 1, Slot = 0, Name = "Tester", TamerId = 1, MapId = map, X = 56, Y = 56,
        };
}

/// <summary>
/// Entrega um payload ao handler pelo mesmo caminho do <see cref="PacketDispatcher"/> (parse tipado e, no mundo,
/// <c>Prepare</c> seguido da ação). Payloads mais curtos que o mínimo do request são completados com zeros, para os
/// testes montarem só os campos que importam.
/// </summary>
internal static class HandlerDispatch
{
    public static void Dispatch(this IWorldPacketHandler handler, Session session, ReadOnlyMemory<byte> payload) =>
        handler.Prepare(session, Pad(handler, payload))();

    public static void Dispatch(this IWorldPacketHandler handler, Session session, PacketReader packet) =>
        handler.Dispatch(session, packet.ReadBytes(packet.Remaining));

    public static ValueTask DispatchAsync(this ISessionPacketHandler handler, Session session, ReadOnlyMemory<byte> payload,
        CancellationToken ct = default) => handler.HandleAsync(session, Pad(handler, payload), ct);

    public static ValueTask DispatchAsync(this ISessionPacketHandler handler, Session session, PacketReader packet,
        CancellationToken ct = default) => handler.DispatchAsync(session, packet.ReadBytes(packet.Remaining), ct);

    /// <summary>Tamanho mínimo do request do handler (<see cref="IClientPacket{TSelf}.Length"/>).</summary>
    public static PacketLength RequestLength(Type handlerType)
    {
        for (var t = handlerType; t is not null; t = t.BaseType)
        {
            if (!t.IsGenericType) continue;
            var def = t.GetGenericTypeDefinition();
            if (def == typeof(PlayerHandler<>) || def == typeof(SessionHandler<>))
                return (PacketLength)t.GetGenericArguments()[0]
                    .GetProperty(nameof(IClientPacket<IgnoredPayload>.Length), BindingFlags.Public | BindingFlags.Static)!
                    .GetValue(null)!;
        }
        throw new InvalidOperationException($"{handlerType.Name} não deriva de PlayerHandler<T> nem SessionHandler<T>");
    }

    private static ReadOnlyMemory<byte> Pad(object handler, ReadOnlyMemory<byte> payload)
    {
        int min = RequestLength(handler.GetType()).Min;
        if (payload.Length >= min) return payload;
        var padded = new byte[min];
        payload.CopyTo(padded);
        return padded;
    }
}

/// <summary>
/// Mundo com a thread rodando e o <see cref="WorldIo"/> dele, para testes com I/O. <see cref="SettleAsync"/> espera o
/// I/O pendente e as continuações dele terminarem na thread do mundo.
/// </summary>
internal sealed class WorldHarness : IAsyncDisposable
{
    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(10);
    private readonly PersistenceService _persistenceService;

    public GameWorld World { get; } = TestSupport.NewWorld();
    public WorldIo Io { get; }
    public PersistenceQueue Persistence { get; } = new();
    public DeadLetterStore DeadLetters { get; } = TestSupport.DeadLetters();
    public CharacterTransfers Transfers { get; }

    public WorldHarness()
    {
        Io = new WorldIo(World, NullLogger<WorldIo>.Instance);
        Transfers = new CharacterTransfers(World, Persistence, NullLogger<CharacterTransfers>.Instance);
        _persistenceService = TestSupport.NewPersistenceService(Persistence, DeadLetters);
    }

    public async Task StartAsync()
    {
        await World.StartAsync(CancellationToken.None);
        await _persistenceService.StartAsync(CancellationToken.None);
    }

    /// <summary>Mesma ordem do host: I/O do mundo, mundo, gravações.</summary>
    public async Task StopAsync()
    {
        await Io.StopAsync(CancellationToken.None);
        await World.StopAsync(CancellationToken.None);
        await _persistenceService.StopAsync(CancellationToken.None);
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    public Task<T> InvokeAsync<T>(Func<T> work) => World.InvokeAsync(work);

    /// <summary>Roda <paramref name="action"/> na thread do mundo e espera o I/O e as gravações que ela iniciou.</summary>
    public async Task RunAsync(Action action)
    {
        await World.InvokeAsync(() =>
        {
            action();
            return true;
        });
        await SettleAsync();
    }

    /// <summary>
    /// Espera o I/O do mundo, a fila de gravação e o que eles postaram de volta no mundo. Uma continuação pode iniciar
    /// mais trabalho (ler a linha, depois transferir), por isso algumas rodadas.
    /// </summary>
    public async Task SettleAsync()
    {
        using var timeout = new CancellationTokenSource(SettleTimeout);
        for (int round = 0; round < 3 || Io.Pending > 0; round++)
        {
            await Io.DrainAsync(timeout.Token);
            await Persistence.FlushAsync().WaitAsync(timeout.Token);
            await World.InvokeAsync(() => true).WaitAsync(timeout.Token);
        }
    }

    /// <summary>Entrega o payload ao handler na thread do mundo e espera o I/O dele.</summary>
    public Task DispatchAsync(IWorldPacketHandler handler, Session session, PacketReader packet) =>
        RunAsync(() => handler.Dispatch(session, packet));
}

/// <summary>Evento de EXP configurável no lugar da tabela <c>exp_event</c>.</summary>
internal sealed class FakeExpEventStore : IExpEventStore
{
    public ActiveExpEvent? Active { get; set; }
    public int Queries { get; private set; }

    public Task<ActiveExpEvent?> FindActiveAsync(CancellationToken ct)
    {
        Queries++;
        return Task.FromResult(Active);
    }
}

/// <summary>Guarda os snapshots que seriam gravados no banco.</summary>
internal sealed class RecordingSnapshotStore : ICharacterSnapshotStore
{
    public List<CharacterSnapshot> Saved { get; } = [];

    public Task SaveAsync(CharacterSnapshot snapshot, CancellationToken ct)
    {
        Saved.Add(snapshot);
        return Task.CompletedTask;
    }
}

/// <summary>Saldos iniciais nos testes (carga, sem auditoria, como vem do banco).</summary>
internal static class WalletSetup
{
    public static void SetBits(this Character c, double bits) =>
        c.Wallet.Load(bits, c.Wallet.Medals, c.Wallet.Coins, c.Wallet.LadderPoints);

    public static void SetMedals(this Character c, ushort medals) =>
        c.Wallet.Load(c.Wallet.Bits, medals, c.Wallet.Coins, c.Wallet.LadderPoints);

    public static void SetCoins(this Character c, ushort coins) =>
        c.Wallet.Load(c.Wallet.Bits, c.Wallet.Medals, coins, c.Wallet.LadderPoints);

    public static void SetLadderPoints(this Character c, uint points) =>
        c.Wallet.Load(c.Wallet.Bits, c.Wallet.Medals, c.Wallet.Coins, points);
}
