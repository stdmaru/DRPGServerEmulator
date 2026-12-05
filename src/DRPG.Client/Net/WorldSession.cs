using DRPG.Shared.Packets.Global;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Net;

/// <summary>Where <see cref="WorldSession"/> is.</summary>
public enum WorldStep
{
    NotStarted,
    ConnectingMap,

    /// <summary>
    /// The map server is connected and the <c>0x49</c> are sent; the loading screen is up and the <c>0x01</c> waits for
    /// <see cref="WorldSession.Join"/>.
    /// </summary>
    Connected,

    /// <summary>The <c>0x01</c> is sent: the server answers with the world (<c>0x02</c>, <c>0x03</c>, …).</summary>
    Joining,

    /// <summary>The <c>0x02</c> and the <c>0x03</c> are in: the scene loads the map and calls <see cref="WorldSession.EnterWorld"/>.</summary>
    DataReady,

    /// <summary><c>0x04</c>, <c>0xF0</c> (and <c>0x121</c>) are sent and the global connection is opened.</summary>
    InWorld,
    Failed,
}

/// <summary>
/// The map and global connections of the world entry (✅ docs/cliente/cena-jogo.md#sequência-na-rede, captures.db session 52,
/// connections 88 and 89), driven by the game scene once per frame with <see cref="Update"/> (the connect tasks are polled).
/// <see cref="Start"/> connects to the map server and sends <c>0x49</c> ×3; the server's <c>0x0E</c> is echoed; <see cref="Join"/>
/// sends the <c>0x01</c> when the first loading screen ends (✅ <c>0x00adca00</c>, 2.75–2.9 s after the connection in the pcaps);
/// after the <c>0x02</c> and <c>0x03</c> the scene loads the map and calls <see cref="EnterWorld"/> (✅ <c>0x00abbb20</c>:
/// the <c>0x04</c>, the <c>0xF0</c>, on the first entry the <c>0x121</c>, and the global connection with <c>0x64</c> and <c>0xDE</c> ×2).
/// The server's <c>0xC4</c> ping is answered. Nothing here logs a key, a password or an address of the machine.
/// </summary>
public sealed class WorldSession(ClientSettings settings, GameCommandLine command, Action<string> log) : IDisposable
{
    /// <summary>✅ <c>0x00ae07b0(0x121)</c> goes only on the first entry of a game run (<c>+0x3f15 == 0</c>).</summary>
    public const int GlobalJoinCount = 2;

    private CancellationTokenSource _cancel = new();
    private Task<ClientConnection>? _connectingMap, _connectingGlobal;
    private ClientConnection? _map, _global;
    private string _characterName = "";
    private bool _firstEntry;
    private bool _disposed;
    private readonly List<ushort> _unknownLogged = [];
    private readonly Queue<object> _featurePackets = new();

    public WorldStep Step { get; private set; }

    /// <summary>Why the connection failed; null otherwise.</summary>
    public string? FailureMessage { get; private set; }

    /// <summary>✅ <c>0x02</c>: the character and the party.</summary>
    public CharacterDataPacket? Character { get; private set; }

    /// <summary>✅ <c>0x03</c>: the bags.</summary>
    public InventoryDataPacket? Inventory { get; private set; }

    /// <summary>✅ The seed of the <c>0x0E</c> of the map connection: the key of the <c>0xE6</c> event comes from it.</summary>
    public byte[]? MapSeed { get; private set; }

    /// <summary>✅ S2C <c>0xE6</c> (<c>0x00ac0093</c> → <c>0x00aef8b0</c>): active EXP bonus event, if any.</summary>
    public ExpEventState? ExpEvent { get; private set; }

    /// <summary>Packets received and ignored, by opcode (for tests and the log).</summary>
    public Dictionary<ushort, int> IgnoredCounts { get; } = [];

    /// <summary>Opcodes the client does not know that were received.</summary>
    public IReadOnlyList<ushort> UnknownOpcodes => _unknownLogged;

    public bool GlobalConnected { get; private set; }

    /// <summary>True from the moment the map server is connected: the scene may start; false while connecting and after a failure.</summary>
    public bool MapConnected => Step is WorldStep.Connected or WorldStep.Joining or WorldStep.DataReady or WorldStep.InWorld;

    /// <summary>Opens the map connection for <paramref name="characterName"/>.</summary>
    public void Start(string characterName, bool firstEntry)
    {
        if (Step != WorldStep.NotStarted)
            throw new InvalidOperationException($"world entry started while {Step}");
        _characterName = characterName;
        _firstEntry = firstEntry;
        log($"connecting to {settings.Map}");
        _connectingMap = ClientConnection.ConnectAsync(settings.Map, MapDecoder.Map, _cancel.Token);
        Step = WorldStep.ConnectingMap;
    }

    /// <summary>
    /// ✅ <c>0x00adca00</c>, called by the loading thread when its 1 s timer runs out: sends the <c>0x01</c> (the character and the user).
    /// </summary>
    public void Join()
    {
        if (Step != WorldStep.Connected)
            throw new InvalidOperationException($"joining the world while {Step}");
        _map!.Send(new JoinCharacterRequest(_characterName, command.Username));
        Step = WorldStep.Joining;
        CheckDataReady();                     // a server that sent the world before the 0x01 does not leave the entry hanging
    }

    /// <summary>✅ <c>0x00abbb20</c> after the map is loaded: sends <c>0x04</c>, <c>0xF0</c> and <c>0x121</c> and opens the global connection.</summary>
    public void EnterWorld()
    {
        if (Step != WorldStep.DataReady || Character is null)
            throw new InvalidOperationException($"entering the world while {Step}");
        _map!.Send(new RefreshCharacterInfoRequest(Character.Serial));
        _map.Send(new RenameRequest(RenameKind.Tamer, 0, ""));      // ❓ the rest of the 0xF0 is from the capture: (tamer, uid 0, no name)
        if (_firstEntry)
            _map.Send(new Unknown121Request());
        log($"connecting to {settings.Global}");
        _connectingGlobal = ClientConnection.ConnectAsync(settings.Global, MapDecoder.Global, _cancel.Token);
        Step = WorldStep.InWorld;
    }

    /// <summary>✅ <c>0x00ae1000</c>: sends <c>0x20</c> with the destination cell to the map server.</summary>
    public void SendMove(short x, short y, byte state = MoveCharacterRequest.Run)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new MoveCharacterRequest(x, y, state));
    }

    /// <summary>✅ <c>0x00ae9210</c>: sends <c>0x61</c> to start a PvE battle with a wild digimon group.</summary>
    public void SendBattleStart(Serial wild)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new StartBattleRequest(wild));
    }

    /// <summary>✅ <c>0x00afaea0</c>: echoes <c>C2S 0x62</c> with the battle serial.</summary>
    public void SendBattleConfirm(Serial battle)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleConfirmC2SPacket(battle));
    }

    /// <summary>✅ <c>0x00ae9140</c>: sends <c>C2S 0x69</c> ready signal (battle start and after each action animation).</summary>
    public void SendBattleReady(Serial battle)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleReadyC2SPacket(battle));
    }

    /// <summary>✅ <c>0x00ae89b0</c>/<c>0x00ae8e40</c>/<c>0x00ae9a00</c>: sends <c>C2S 0x35</c> battle action selection.</summary>
    public void SendBattleAction(BattleActionIcon icon, Serial requester, Serial target)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleActionSelectC2SPacket(BattleActionKind.Choose, icon, requester, target));
    }

    /// <summary>✅ <c>0x00b598c0</c>: sends <c>C2S 0xA0</c> to equip a card into battle Card Slash slot 0..2.</summary>
    public void SendBattleCardEquip(uint slot, CardData card)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleCardEquipC2SPacket(slot, card));
    }

    /// <summary>✅ <c>0x00b59ef0</c>: sends <c>C2S 0xA1</c> to unequip battle Card Slash slot 0..2.</summary>
    public void SendBattleCardUnequip(uint slot)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleCardUnequipC2SPacket(slot));
    }

    /// <summary>✅ <c>0x9E</c>: requests unlocked evolution forms for a digimon.</summary>
    public void SendBattleEvolutionList(uint digimonUid)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleEvolutionListC2SPacket(digimonUid));
    }

    /// <summary>✅ <c>0x00ada540</c>: sends <c>C2S 0xB4</c> with a digimon's status block when leaving the battle result screen.</summary>
    public void SendSingleDigimonInfo(DigimonStatus digimon)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(new BattleSingleDigimonC2SPacket(digimon));
    }

    /// <summary>Updates one party digimon in the mirrored <see cref="Character"/> snapshot when a status block arrives.</summary>
    public void UpdatePartyDigimon(DigimonStatus status)
    {
        if (Character is null || status.IsEmpty)
            return;
        for (int i = 0; i < Character.Party.Length; i++)
        {
            if (Character.Party[i].Serial == status.Serial)
            {
                Character.Party[i] = status;
                return;
            }
        }
        // Newly captured digimon: fill the first empty party slot (✅ 0x00af9a30 → 0x00b5a7d0)
        for (int i = 0; i < Character.Party.Length; i++)
        {
            if (Character.Party[i].IsEmpty)
            {
                Character.Party[i] = status;
                return;
            }
        }
    }

    /// <summary>Updates a card stack's remaining count in <see cref="Character"/>'s card slots after Card Slash consumption.</summary>
    public void UpdateCardSlotAmount(uint cardUid, uint remaining)
    {
        if (Character is null || cardUid == 0)
            return;
        for (int i = 0; i < Character.CardSlots.Length; i++)
        {
            var card = Character.CardSlots[i];
            if (!card.IsEmpty && card.Uid == cardUid)
            {
                Character.CardSlots[i] = remaining == 0
                    ? CardData.Empty
                    : card with { Amount = (ushort)Math.Min(ushort.MaxValue, remaining) };
                return;
            }
        }
    }

    /// <summary>
    /// ✅ <c>0x00b5c170</c>: the <c>0xB1</c> copied over the mirrored <see cref="Character"/>: class, level, fame, EXP, next, wins and
    /// battles, the six primary records, the digivice, the D-ark card and the three spirits. ❓ The 40 bytes it copies to
    /// <c>+0x15cc..+0x15ec</c> and <c>+0x1300..+0x1302</c> (<see cref="TamerRefreshPacket.Extra"/>) are not kept: nothing here reads them.
    /// </summary>
    public void UpdateTamer(TamerRefreshPacket refresh)
    {
        if (Character is not { } tamer)
            return;
        refresh.Primary.AsSpan(0, Math.Min(refresh.Primary.Length, tamer.PrimaryEquipment.Length)).CopyTo(tamer.PrimaryEquipment);
        var tail = tamer.TailEquipment;
        void Put(int slot, ItemData item)
        {
            if (slot < tail.Length)
                tail[slot] = item;
        }
        Put(DigiviceTailSlot, refresh.Digivice);
        Put(DarkCardTailSlot, refresh.DarkCard);
        for (int i = 0; i < refresh.Spirits.Length; i++)
            Put(FirstSpiritTailSlot + i, refresh.Spirits[i]);
        Character = tamer with
        {
            TamerClass = refresh.TamerClass, Level = refresh.Level, Fame = refresh.Fame, Exp = refresh.Exp,
            ExpToNextLevel = refresh.ExpToNext, TotalWins = refresh.Wins, TotalBattles = refresh.Battles,
        };
    }

    /// <summary>✅ The tail slots the <c>0xB1</c> carries (<c>0x00b5c170</c>: <c>+0x3714</c>, <c>+0x3c2c</c>, <c>+0x3c98..+0x3d70</c>).</summary>
    public const int DigiviceTailSlot = 1, DarkCardTailSlot = 13, FirstSpiritTailSlot = 14;

    /// <summary>
    /// ✅ <c>0x00af3860</c> (<c>S2C 0xFC</c>): the BITs (<c>tamer+0x12f0</c>) and both bags (<c>+0x17b8</c>) are replaced.
    /// </summary>
    public void UpdateInventory(InventoryRefreshS2CPacket refresh)
    {
        if (Character is not null)
            Character = Character with { Bits = refresh.Bits };
        Inventory = new InventoryDataPacket(refresh.Bags);
    }

    /// <summary>✅ <c>0x00afde90</c>: a digimon's battle BITs are added to the tamer's (<c>tamer+0x12f0</c>) when they are shown.</summary>
    public void AddBits(double bits)
    {
        if (Character is not null)
            Character = Character with { Bits = Character.Bits + bits };
    }

    /// <summary>✅ <c>0x00ad6730</c>: sends <c>C2S 0x90</c>, a card put down from the cursor.</summary>
    public void SendCardMove(MoveCardRequest request)
    {
        if (Step == WorldStep.InWorld)
            _map?.Send(request);
    }

    /// <summary>✅ <c>0x00ae3820</c>: sends <c>C2S 0x148</c>, a bag to sort.</summary>
    public void SendSortBag(SortBagRequest request)
    {
        if (Step == WorldStep.InWorld)
            _map?.Send(request);
    }

    /// <summary>✅ <c>0x00adfbad</c>: sends <c>C2S 0x91</c>, an item put down from the cursor.</summary>
    public void SendItemMove(MoveItemRequest request)
    {
        if (Step == WorldStep.InWorld && _map is not null)
            _map.Send(request);
    }

    /// <summary>✅ <c>0x00ad7990</c> case 0: sends <c>C2S 0x21</c> normal chat message.</summary>
    public void SendChatNormal(string message)
    {
        if (Step == WorldStep.InWorld && _map is not null && Character is not null)
            _map.Send(new SendChatNormalRequest(Character.Name, message));
    }

    /// <summary>
    /// ✅ <c>0x00aba410</c> (<c>0x00aba6ea</c> &amp; <c>0x00aba757</c>): after a cross-map <c>0xB0</c> transition finishes loading,
    /// sends <c>C2S 0x04</c> (character refresh) and <c>C2S 0xB0</c> (14 zero bytes).
    /// </summary>
    /// <summary>✅ <c>0x00ae4bf0</c>: the exit window's "Close" sends the <c>0x2B</c> before its 10 s countdown.</summary>
    public void ExitGame() => _map?.Send(new ExitGameRequest());

    public void CompleteMapTransition()
    {
        if (Step != WorldStep.InWorld || _map is null || Character is null)
            return;
        _map.Send(new RefreshCharacterInfoRequest(Character.Serial));
        _map.Send(new TeleportAckRequest());
    }

    /// <summary>
    /// The next typed map packet that the session itself does not use, in arrival order, for the features' handlers
    /// (<c>Features/&lt;Domain&gt;/&lt;Domain&gt;Handlers</c>; docs/arquitetura/cliente.md#a-fatia-de-feature).
    /// </summary>
    public bool TryReceive(out object packet) => _featurePackets.TryDequeue(out packet!);

    /// <summary>One step; call every frame.</summary>
    public void Update()
    {
        if (Step is WorldStep.NotStarted or WorldStep.Failed)
            return;
        if (Step == WorldStep.ConnectingMap && _connectingMap is { IsCompleted: true } task)
        {
            _connectingMap = null;
            if (!task.IsCompletedSuccessfully)
            {
                Fail($"Could not connect: {task.Exception?.GetBaseException().Message ?? "cancelled"}");
                return;
            }
            _map = task.Result;
            // ✅ the pcaps: 0x49 at the connection (❓ two of the three go out with the server's 0x0E; their callers are not read)
            for (int i = 0; i < JoinHandshakeRequest.Times; i++)
                _map.Send(new JoinHandshakeRequest());
            Step = WorldStep.Connected;
        }
        if (_map?.Failure is { } mapFailure)
        {
            Fail(mapFailure);
            return;
        }
        if (_connectingGlobal is { IsCompleted: true } global)
        {
            _connectingGlobal = null;
            if (!global.IsCompletedSuccessfully)
            {
                Fail($"Could not connect to the global server: {global.Exception?.GetBaseException().Message ?? "cancelled"}");
                return;
            }
            _global = global.Result;
            GlobalConnected = true;
            // ✅ the capture: 0x64, then 0xDE twice (the character's cell)
            var character = Character!;
            _global.Send(new GlobalUserAuthRequest(command.Username, _characterName, character.Uid));
            for (int i = 0; i < GlobalJoinCount; i++)
                _global.Send(new GlobalJoinRequest(_characterName, character.X, character.Y));
        }
        if (_global?.Failure is { } globalFailure)
        {
            Fail($"Global server: {globalFailure}");
            return;
        }
        while (_map is { } map && Step != WorldStep.Failed && map.TryReceive(out var packet))
            HandleMap(map, packet);
        while (_global is { } global2 && Step != WorldStep.Failed && global2.TryReceive(out var packet))
            HandleGlobal(global2, packet);
    }

    private void HandleMap(ClientConnection map, object packet)
    {
        switch (packet)
        {
            case SeedHelloPacket hello:
                MapSeed = hello.Seed;
                map.Send(new SeedHelloEcho(hello.Seed));                       // ✅ the capture: the seed back with 14 zero bytes
                break;
            case CharacterDataPacket character:
                Character = character;
                break;
            case InventoryDataPacket inventory:
                Inventory = inventory;
                break;
            case ExpEventRawPacket expEvent:
                ExpEvent = ExpEventState.Apply(ExpEvent, expEvent.Data, MapSeed ?? ReadOnlySpan<byte>.Empty);
                break;
            case MapPing:
                map.Send(new Shared.Packets.Channel.KeepAliveRequest());        // ✅ answered at once in the capture
                break;
            case IgnoredPacket ignored:
                IgnoredCounts[ignored.Opcode] = IgnoredCounts.GetValueOrDefault(ignored.Opcode) + 1;
                break;
            case UnknownPacket unknown:
                if (!_unknownLogged.Contains(unknown.Opcode))
                {
                    _unknownLogged.Add(unknown.Opcode);
                    log($"map: opcode 0x{unknown.Opcode:X} ({unknown.PayloadLength} B) is not used yet");
                }
                break;
            default:
                // a typed packet of a feature (MapDecoder types only what some feature reads)
                _featurePackets.Enqueue(packet);
                break;
        }
        CheckDataReady();
    }

    private void CheckDataReady()
    {
        if (Step == WorldStep.Joining && Character is not null && Inventory is not null)
        {
            Step = WorldStep.DataReady;
            log("world data received");
        }
    }

    private void HandleGlobal(ClientConnection global, object packet)
    {
        if (packet is SeedHelloPacket hello)
            global.Send(new SeedHelloEcho(hello.Seed));
    }

    private void Fail(string message)
    {
        FailureMessage = message;
        Step = WorldStep.Failed;
        log($"world failed: {message}");
        DisposeConnections();
    }

    private void DisposeConnections()
    {
        _map?.Dispose();
        _map = null;
        _global?.Dispose();
        _global = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _cancel.Cancel();
        DisposeConnections();
        _cancel.Dispose();
    }
}
