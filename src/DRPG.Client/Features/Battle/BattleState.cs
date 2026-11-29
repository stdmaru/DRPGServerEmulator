using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>Lifecycle phase of <see cref="BattleState"/>.</summary>
public enum BattlePhase : byte
{
    /// <summary>On the field (mode 1).</summary>
    Inactive = 0,

    /// <summary><c>S2C 0x62</c> received and <c>C2S 0x62</c> echoed; waiting for <c>S2C 0x63</c>.</summary>
    Confirming = 1,

    /// <summary>Active battle on the battle map (mode 2).</summary>
    Active = 2,

    /// <summary><c>S2C 0x6D</c> received; counting down 200 → 398 (6.6 s at 30 Hz) before returning to the field.</summary>
    Finishing = 3,
}

/// <summary>Target hit deferred until the attacker's attack/skill animation reaches its impact frame (✅ <c>0x007f55d0</c>).</summary>
public sealed record PendingBattleHit(
    Serial TargetSerial,
    BattleActionEntry Entry,
    int Damage,
    DamageKind Kind,
    bool TriggerHurt,
    bool TriggerMissDodge,
    int SoundId);

/// <summary>Anchoring mode of a <see cref="BattleEffect"/> matching <c>CEffectMgr</c> (<c>0x00a49b46</c>).</summary>
public enum BattleEffectSpace : byte
{
    /// <summary>World-space effect centered on (<see cref="BattleEffect.WorldX"/>, <see cref="BattleEffect.WorldY"/>) by frame size (<c>0x00a4b5bc</c>, <c>0x00a4f63e</c>).</summary>
    WorldCentered = 0,

    /// <summary>World-space effect drawn at (<see cref="BattleEffect.WorldX"/> + <see cref="BattleEffect.OffsetX"/>, <see cref="BattleEffect.WorldY"/> + <see cref="BattleEffect.OffsetY"/>) (<c>0x00a4a865</c>, <c>0x00a4b069</c>).</summary>
    WorldOffset = 1,

    /// <summary>Screen-space effect centered in 800×600 (<c>UiGroup.Center</c>: <c>400 − w/2, 300 − h/2</c>, ✅ <c>0x00a1bdaa</c> Card Slash).</summary>
    ScreenCenter = 2,

    /// <summary>Directional skill sprite for SE (<c>dir == 7</c>, Team B): frames <c>0..N/2-1</c> at <c>(x − 200, y − 200)</c> (✅ <c>0x00a4d7df</c>).</summary>
    DirectionalSkillSE = 3,

    /// <summary>Directional skill sprite for NW (<c>dir == 3</c>, Team A): frames <c>N/2..N-1</c> at <c>(x − (w − 200), y − (h − 200))</c> (✅ <c>0x00a4d82d</c>).</summary>
    DirectionalSkillNW = 4,
}

/// <summary>Blend mode of a <see cref="BattleEffect"/> matching <c>CEffectMgr::Draw</c> jump table <c>0x00a47e80</c>.</summary>
public enum BattleEffectBlend : byte
{
    /// <summary>✅ <c>0x00a46e0a</c> (<c>push 5</c>): additive blend (black background becomes transparent — evolution, level-up, damage, skills, Card Slash light).</summary>
    Additive = 0,

    /// <summary>✅ <c>0x00a452b6</c> (<c>call 0x00b56ff0</c>): color-key opaque draw (Card Slash blue/red, capture A).</summary>
    Opaque = 1,

    /// <summary>✅ <c>0x00a452a0</c> (<c>push -1</c>): alpha-blended draw using <see cref="BattleEffect.Alpha"/>.</summary>
    Alpha = 2,
}

/// <summary>One-shot battle sprite effect spawned by <c>FUN_00a1b670</c> (✅ evolution, level-up, hit spark, capture, card slash, skills).</summary>
public sealed class BattleEffect(
    string spritePath,
    BattleEffectSpace space,
    int worldX,
    int worldY,
    int offsetX = 0,
    int offsetY = 0,
    int stepsPerFrame = 2,
    BattleEffectBlend blend = BattleEffectBlend.Additive,
    int alpha = 0x20)
{
    public string SpritePath { get; } = spritePath;
    public BattleEffectSpace Space { get; } = space;
    public int WorldX { get; } = worldX;
    public int WorldY { get; } = worldY;
    public int OffsetX { get; } = offsetX;
    public int OffsetY { get; } = offsetY;
    public int StepsPerFrame { get; } = Math.Max(1, stepsPerFrame);
    public BattleEffectBlend Blend { get; } = blend;
    public int Alpha { get; } = Math.Clamp(alpha, 0, 0x20);
    public int ElapsedSteps { get; private set; }
    public bool Finished { get; private set; }

    public int FrameIndex => ElapsedSteps / StepsPerFrame;

    public void Step() => ElapsedSteps++;
    public void MarkFinished() => Finished = true;
}

/// <summary>
/// Full client-side mirror of a battle (✅ v322 <c>CGameMgr</c> battle fields, <c>0x00afaea0</c>, <c>0x00afb2a0</c>,
/// <c>0x00af4f60</c>, <c>0x00ab9df0</c>, <c>0x00b4e550</c>). Only <see cref="BattleHandlers"/> and <see cref="BattleActions"/>
/// mutate it; <see cref="BattleView"/> and <see cref="BattleHudWindow"/> read it.
/// </summary>
public sealed class BattleState
{
    /// <summary>✅ <c>0x00afb2a0</c> line 1029 / <c>0x00ae8e40</c> line 29: capture counter starts at 1, max 3 attempts (&lt; 4).</summary>
    public const int MaxCaptureAttempts = 3;

    /// <summary>✅ <c>0x00afb2a0</c> line 178: default Card Slash limit per battle is 20 (0x14).</summary>
    public const int DefaultCardSlashLimit = 20;

    /// <summary>✅ <c>0x00ab9df0</c> line 54 / <c>0x00b4e550</c> lines 292, 380: finish counter 200 → 280 (win/defeat mark) → 398 (return, 6.6 s at 30 Hz).</summary>
    public const int FinishCounterStart = 200;
    public const int FinishBannerStep = 280;    // 0x118
    public const int FinishExitStep = 398;      // > 0x18d (198 steps = 6.6 s at 30 Hz)

    /// <summary>✅ <c>0x00b4e550</c> lines 395-409: 14-frame return fade 100..113 (0x71).</summary>
    public const int ReturnFadeStart = 100;
    public const int ReturnFadeEnd = 113;       // 0x71

    private readonly List<BattleCombatant> _teamA = [];
    private readonly List<BattleCombatant> _teamB = [];
    private readonly List<DamagePopup> _popups = [];
    private readonly List<BattleEffect> _effects = [];
    private readonly List<PendingBattleHit> _pendingHits = [];
    private readonly List<DigimonStatus> _endStatuses = [];
    private readonly CardData?[] _equippedCards = new CardData?[3];
    private readonly int[] _equippedCardSourceSlots = [-1, -1, -1];
    private readonly ushort[] _evolutionOptions = new ushort[3];

    public BattlePhase Phase { get; private set; } = BattlePhase.Inactive;
    public bool IsInBattle => Phase is BattlePhase.Active or BattlePhase.Finishing;

    public Serial BattleSerial { get; private set; }
    public byte BattleType { get; private set; }
    public byte PlayerTeamSide { get; private set; }

    /// <summary>True when <c>0x63</c> just opened the battle and <c>GameScene</c> must load the battle map &amp; BGM.</summary>
    public bool PendingBattleMapLoad { get; private set; }

    /// <summary>True when <c>GameScene</c> must send <c>C2S 0x69</c> (on battle start or after an action animation finishes).</summary>
    public bool NeedsReadyPacket { get; private set; }

    /// <summary>True when the 6.6 s finish timer elapsed and <c>GameScene</c> must send <c>0xB4</c> and return to the field.</summary>
    public bool ReadyToReturnToField { get; private set; }

    /// <summary>True when action gauges are unlocked (<c>S2C 0x69</c> received, not locked by <c>S2C 0x68</c>).</summary>
    public bool BarsUnlocked { get; private set; }

    /// <summary>True while player input is accepted (<c>[DAT_01158504]+0x7ad</c>).</summary>
    public bool InputEnabled => Phase == BattlePhase.Active;

    public IReadOnlyList<BattleCombatant> TeamA => _teamA;
    public IReadOnlyList<BattleCombatant> TeamB => _teamB;
    public IReadOnlyList<DamagePopup> Popups => _popups;
    public IReadOnlyList<BattleEffect> Effects => _effects;
    public IReadOnlyList<DigimonStatus> EndStatuses => _endStatuses;

    /// <summary>Currently selected player digimon (<c>[DAT_01158504]+0x79c</c>).</summary>
    public BattleCombatant? ActiveDigimon { get; private set; }

    /// <summary>Combatant currently under the mouse cursor.</summary>
    public Serial HoveredCombatant { get; private set; }

    /// <summary>Capture targeting mode (<c>[DAT_01158504]+0x2c28</c>).</summary>
    public bool CaptureMode { get; set; }

    /// <summary>Captures attempted so far in this battle (0..3; original counter <c>+0x754</c> is 1..4).</summary>
    public int CapturesUsed { get; private set; }
    public bool CanCaptureMore => BattleType == 1 && CapturesUsed < MaxCaptureAttempts;

    /// <summary>Card Slash slots 0..2 equipped for this battle and remaining activations (default 20).</summary>
    public IReadOnlyList<CardData?> EquippedCards => _equippedCards;
    public IReadOnlyList<int> EquippedCardSourceSlots => _equippedCardSourceSlots;
    public int RemainingCardSlashes { get; private set; } = DefaultCardSlashLimit;

    /// <summary>Unlocked evolution species IDs from <c>S2C 0x9E</c> (champion, ultimate, mega; 0 = unavailable).</summary>
    public IReadOnlyList<ushort> EvolutionOptions => _evolutionOptions;

    /// <summary>Fallback countdown (in 30 Hz logic steps) for non-attack actions (Summon, Capture, etc.) before sending <c>C2S 0x69</c>.</summary>
    public int ActionAnimationSteps { get; private set; }
    public bool WaitingForActionAnimation => ActionAnimationSteps > 0 || HasAnimatingActor();

    /// <summary>Battle result &amp; finish sequence state (<c>0x6D</c>, <c>0x6E</c>, <c>0x70</c>, <c>0xB1</c>).</summary>
    public BattleEndResult? Result { get; private set; }
    public int FinishCounter { get; private set; }

    /// <summary>True once <c>FinishCounter >= 280</c> and <c>effect_winmark.spr</c> / <c>effect_defeatmark.spr</c> is playing (✅ <c>0x00b4e550</c>).</summary>
    public bool ResultBannerShown { get; private set; }
    public int ResultEffectStep { get; private set; }

    public long TotalExpGained { get; private set; }
    public double TotalBitsGained { get; private set; }
    public int LevelUpsCount { get; private set; }
    public BattleTamerExpS2CPacket? PendingTamerExp { get; private set; }

    /// <summary>Return-to-field brighten fade counter (0 = inactive, 100..113 = active).</summary>
    public int ReturnFadeStep { get; private set; }

    /// <summary>Sound effect IDs queued by handlers/stepping for <c>GameScene</c> to play.</summary>
    private readonly Queue<int> _pendingSounds = new();
    public bool TryDequeueSound(out int soundId) => _pendingSounds.TryDequeue(out soundId);
    internal void QueueSound(int soundId) => _pendingSounds.Enqueue(soundId);

    /// <summary>True at <c>FinishCounter == 280</c> so <c>GameScene</c> stops battle BGM before <c>bt_win</c>/<c>bt_lose</c> (✅ <c>0x00b4e550</c> lines 327, 355).</summary>
    public bool StopBattleMusicPending { get; private set; }
    public bool ConsumeStopBattleMusic()
    {
        if (!StopBattleMusicPending)
            return false;
        StopBattleMusicPending = false;
        return true;
    }

    /// <summary>✅ <c>0x00afaea0</c>: records <c>0x62</c> battle serial and waits for <c>0x63</c>.</summary>
    public void BeginConfirm(Serial battleSerial, byte battleType, byte teamSide)
    {
        BattleSerial = battleSerial;
        BattleType = battleType;
        PlayerTeamSide = teamSide;
        Phase = BattlePhase.Confirming;
    }

    /// <summary>✅ <c>0x00afb2a0</c>: populates Team B (enemies) and Team A (player party) from <c>0x63</c>.</summary>
    public void StartBattle(BattleCreateS2CPacket packet)
    {
        _teamA.Clear();
        _teamB.Clear();
        _popups.Clear();
        _effects.Clear();
        _pendingHits.Clear();
        _endStatuses.Clear();
        Array.Clear(_equippedCards);
        Array.Fill(_equippedCardSourceSlots, -1);
        Array.Clear(_evolutionOptions);

        for (int i = 0; i < packet.TeamB.Length; i++)
        {
            if (!packet.TeamB[i].IsEmpty)
                _teamB.Add(new BattleCombatant(packet.TeamB[i], BattleTeamSide.Enemy, i, walkIn: true));
        }
        for (int i = 0; i < packet.TeamA.Length; i++)
        {
            if (!packet.TeamA[i].IsEmpty)
                _teamA.Add(new BattleCombatant(packet.TeamA[i], BattleTeamSide.Player, i, walkIn: true));
        }

        ActiveDigimon = _teamA.FirstOrDefault(c => c.IsAlive) ?? _teamA.FirstOrDefault();
        Phase = BattlePhase.Active;
        BarsUnlocked = false;
        CaptureMode = false;
        CapturesUsed = 0;
        RemainingCardSlashes = DefaultCardSlashLimit;
        ActionAnimationSteps = 0;
        Result = null;
        FinishCounter = 0;
        ResultBannerShown = false;
        ResultEffectStep = 0;
        TotalExpGained = 0;
        TotalBitsGained = 0;
        LevelUpsCount = 0;
        PendingTamerExp = null;
        ReadyToReturnToField = false;
        PendingBattleMapLoad = true;
        NeedsReadyPacket = true;
    }

    public void AcknowledgeBattleMapLoaded() => PendingBattleMapLoad = false;
    public void AcknowledgeReadySent() => NeedsReadyPacket = false;

    public BattleCombatant? Find(Serial serial)
    {
        if (serial == Serial.Empty)
            return null;
        for (int i = 0; i < _teamA.Count; i++)
            if (_teamA[i].Serial == serial)
                return _teamA[i];
        for (int i = 0; i < _teamB.Count; i++)
            if (_teamB[i].Serial == serial)
                return _teamB[i];
        return null;
    }

    public BattleCombatant? FindPlayer(Serial serial)
    {
        for (int i = 0; i < _teamA.Count; i++)
            if (_teamA[i].Serial == serial)
                return _teamA[i];
        return null;
    }

    public BattleCombatant? FindEnemy(Serial serial)
    {
        for (int i = 0; i < _teamB.Count; i++)
            if (_teamB[i].Serial == serial)
                return _teamB[i];
        return null;
    }

    /// <summary>✅ <c>0x00aba080</c>: selects one of the player's own alive digimon as active.</summary>
    public void SelectActiveDigimon(Serial serial)
    {
        var found = FindPlayer(serial);
        if (found is { IsAlive: true })
            ActiveDigimon = found;
    }

    /// <summary>✅ <c>0x00b498d0</c> line 48 (<c>0x00afd230</c>): Tab key cycles to the next alive player digimon.</summary>
    public void CycleActiveDigimon()
    {
        if (_teamA.Count <= 1)
            return;
        int start = ActiveDigimon is null ? -1 : _teamA.IndexOf(ActiveDigimon);
        for (int offset = 1; offset <= _teamA.Count; offset++)
        {
            var candidate = _teamA[(start + offset) % _teamA.Count];
            if (candidate.IsAlive)
            {
                ActiveDigimon = candidate;
                return;
            }
        }
    }

    public void SetHovered(Serial serial) => HoveredCombatant = serial;

    public void LockBars() => BarsUnlocked = false;
    public void UnlockBars() => BarsUnlocked = true;

    /// <summary>✅ <c>0x00abf04a</c>: adds a summoned party digimon into Team A.</summary>
    public void SummonDigimon(byte position, DigimonStatus status)
    {
        if (status.IsEmpty || FindPlayer(status.Serial) is not null)
            return;
        int slot = Math.Clamp((int)position, 0, BattleSlotLayout.MaxSlotsPerSide - 1);
        var combatant = new BattleCombatant(status, BattleTeamSide.Player, slot, walkIn: true);
        _teamA.Add(combatant);
        ActiveDigimon ??= combatant;
    }

    /// <summary>✅ <c>0x00afaae0</c>: marks a combatant as fleeing.</summary>
    public void FleeDigimon(Serial serial)
    {
        var combatant = Find(serial);
        if (combatant is null)
            return;
        combatant.StartFlee();
        if (ActiveDigimon == combatant)
            CycleActiveDigimon();
    }

    public void SetEvolutionOptions(ushort form1, ushort form2, ushort form3)
    {
        _evolutionOptions[0] = form1;
        _evolutionOptions[1] = form2;
        _evolutionOptions[2] = form3;
    }

    public void EquipBattleCard(int battleSlot, int sourceCardSlot, CardData card)
    {
        if (battleSlot is < 0 or >= 3)
            return;
        _equippedCards[battleSlot] = card;
        _equippedCardSourceSlots[battleSlot] = sourceCardSlot;
    }

    public void UnequipBattleCard(int battleSlot)
    {
        if (battleSlot is < 0 or >= 3)
            return;
        _equippedCards[battleSlot] = null;
        _equippedCardSourceSlots[battleSlot] = -1;
    }

    public void UnequipAllBattleCards()
    {
        for (int i = 0; i < 3; i++)
            UnequipBattleCard(i);
    }

    public void RecordCaptureResult(bool success, Serial targetSerial, Serial actorSerial)
    {
        CapturesUsed++;
        CaptureMode = false;
        if (FindPlayer(actorSerial) is { } actor)
            actor.ResetGauge();

        if (FindEnemy(targetSerial) is { } target)
        {
            // ✅ 0x00af9a30 + 0x00a4b069 + 0x00a47e80: 0x7a (capture_b, additive 0x00a46e0a) + 0x79 (capture_a, opaque 0x00a452a0) at (x - 100, y - 300)
            SpawnEffect("Effect\\effect_capture_b.spr", BattleEffectSpace.WorldOffset, target.WorldX, target.WorldY, offsetX: -0x64, offsetY: -0x12c, stepsPerFrame: 2, blend: BattleEffectBlend.Additive);
            SpawnEffect("Effect\\effect_capture_a.spr", BattleEffectSpace.WorldOffset, target.WorldX, target.WorldY, offsetX: -0x64, offsetY: -0x12c, stepsPerFrame: 2, blend: BattleEffectBlend.Opaque);
            if (success)
                _teamB.Remove(target);
        }
        StartActionAnimation(36);
    }

    public void RecordReward(long exp, double bits)
    {
        TotalExpGained += exp;
        TotalBitsGained += bits;
    }

    public void RecordLevelUp(DigimonStatus status)
    {
        LevelUpsCount++;
        if (Find(status.Serial) is { } combatant)
        {
            combatant.UpdateStatus(status);
            // ✅ 0x0085d3c0 line 79 + 0x00a4b5bc + 0x00a46e0a: effect 0x22 (Effect\effect_levelup.spr, speed = 1, centered, additive)
            SpawnEffect("Effect\\effect_levelup.spr", BattleEffectSpace.WorldCentered, combatant.WorldX, combatant.WorldY, stepsPerFrame: 2, blend: BattleEffectBlend.Additive);
        }
    }

    public void RecordEvolution(DigimonStatus status)
    {
        if (Find(status.Serial) is { } combatant)
        {
            combatant.UpdateStatus(status);
            combatant.ResetGauge();
            // ✅ 0x00af9e30 line 87 + 0x00a4a865 + 0x00a46e0a: effect 0x01 (Effect\effect_evolution01.spr, speed = 1, (-150, -400), additive)
            SpawnEffect("Effect\\effect_evolution01.spr", BattleEffectSpace.WorldOffset, combatant.WorldX, combatant.WorldY, offsetX: -0x96, offsetY: -0x190, stepsPerFrame: 2, blend: BattleEffectBlend.Additive);
        }
        // ✅ 0x00af9e30 line 90: evolution immediately emits C2S 0x69
        NeedsReadyPacket = true;
    }

    public void RecordEndStatus(DigimonStatus status)
    {
        _endStatuses.Add(status);
        if (Find(status.Serial) is { } combatant)
            combatant.UpdateStatus(status);
    }

    public void RecordTamerExp(BattleTamerExpS2CPacket packet) => PendingTamerExp = packet;

    public void QueuePendingHit(PendingBattleHit hit) => _pendingHits.Add(hit);

    /// <summary>Applies all deferred hits (HP update, Hurt/MissDodge, damage sprite popup, impact/miss SFX).</summary>
    public void FlushPendingHits()
    {
        if (_pendingHits.Count == 0)
            return;
        bool soundQueued = false;
        for (int i = 0; i < _pendingHits.Count; i++)
        {
            var hit = _pendingHits[i];
            var target = Find(hit.TargetSerial);
            if (target is null)
                continue;
            // ✅ 0x007f4080 lines 212-220: lethal hit plays Hurt (.ani 7) first, then Dead (.ani 8) on Hurt completion
            target.ApplyActionEntry(hit.Entry, allowDeathTransition: !hit.TriggerHurt);
            if (hit.TriggerHurt)
            {
                target.StartHurt();
                // ✅ 0x00859340 line 619 / 0x00a4f63e: effect 0x24 (Effect\effect_damage_1.spr, speed = 0 → 1 step/frame, centered at (x, y - height + 0x23))
                SpawnEffect("Effect\\effect_damage_1.spr", BattleEffectSpace.WorldCentered, target.WorldX, target.WorldY - target.NameHeight + 0x23, stepsPerFrame: 1);
            }
            else if (hit.TriggerMissDodge)
            {
                target.StartMissDodge();
            }
            AddDamagePopup(hit.Damage, hit.Kind, (int)target.WorldX, (int)target.WorldY, target.NameHeight);
            if (!soundQueued && hit.SoundId >= 0)
            {
                QueueSound(hit.SoundId);
                soundQueued = true;
            }
        }
        _pendingHits.Clear();
    }

    public void AddDamagePopup(int damage, DamageKind kind, int worldX, int worldY, int height)
        => _popups.Add(new DamagePopup(damage, kind, worldX, worldY, height));

    public void SpawnEffect(string spritePath, BattleEffectSpace space, int worldX, int worldY,
        int offsetX = 0, int offsetY = 0, int stepsPerFrame = 2,
        BattleEffectBlend blend = BattleEffectBlend.Additive, int alpha = 0x20)
        => _effects.Add(new BattleEffect(spritePath, space, worldX, worldY, offsetX, offsetY, stepsPerFrame, blend, alpha));

    public void ConsumeCardSlashTurn(BattleActionEntry entry)
    {
        if (entry.CardId0 == 0 && entry.CardId1 == 0 && entry.CardId2 == 0)
            return;
        if (RemainingCardSlashes > 0)
            RemainingCardSlashes--;
        UpdateCardSlotCount(0, entry.CardId0, entry.CardRemaining0);
        UpdateCardSlotCount(1, entry.CardId1, entry.CardRemaining1);
        UpdateCardSlotCount(2, entry.CardId2, entry.CardRemaining2);
    }

    private void UpdateCardSlotCount(int slot, uint cardId, uint remaining)
    {
        if (cardId == 0 || _equippedCards[slot] is not { } card)
            return;
        if (remaining == 0)
            UnequipBattleCard(slot);
        else
            _equippedCards[slot] = card with { Amount = (ushort)Math.Min(ushort.MaxValue, remaining) };
    }

    /// <summary>Starts a fallback animation countdown for non-attack actions (Summon, Capture, etc.) before sending <c>C2S 0x69</c>.</summary>
    public void StartActionAnimation(int steps)
    {
        if (steps > ActionAnimationSteps)
            ActionAnimationSteps = steps;
    }

    /// <summary>✅ <c>0x00ab9df0</c>: enters the 200 → 398 finish countdown on <c>S2C 0x6D</c>. Does NOT flush pending hits early so the final attack finishes naturally.</summary>
    public void BeginFinish(BattleEndResult result)
    {
        Result = result;
        Phase = BattlePhase.Finishing;
        BarsUnlocked = false;
        CaptureMode = false;
        FinishCounter = FinishCounterStart;
        ResultBannerShown = false;
        ResultEffectStep = 0;
        StopBattleMusicPending = false;
    }

    /// <summary>✅ <c>0x00b4e550</c> lines 385-410: clears battle state, returns end-status snapshots for <c>C2S 0xB4</c>, and begins the 14-frame return brighten fade.</summary>
    public IReadOnlyList<DigimonStatus> CompleteReturnToField()
    {
        var snapshots = _endStatuses.Count > 0
            ? _endStatuses.ToArray()
            : _teamA.Select(c => c.Status).ToArray();
        Phase = BattlePhase.Inactive;
        BarsUnlocked = false;
        CaptureMode = false;
        ReadyToReturnToField = false;
        PendingBattleMapLoad = false;
        NeedsReadyPacket = false;
        ActionAnimationSteps = 0;
        ActiveDigimon = null;
        HoveredCombatant = Serial.Empty;
        _teamA.Clear();
        _teamB.Clear();
        _popups.Clear();
        _effects.Clear();
        _pendingHits.Clear();
        _endStatuses.Clear();
        ReturnFadeStep = ReturnFadeStart;
        return snapshots;
    }

    /// <summary>Advances the battle simulation by one 30 Hz logic step.</summary>
    /// <param name="nowMs">Monotonic timestamp in ms.</param>
    /// <param name="drivenByAnimator">True when <see cref="BattleView"/> is driving one-shot <c>.ani</c> completion.</param>
    public void Step(ulong nowMs, bool drivenByAnimator = false)
    {
        if (ReturnFadeStep > 0)
        {
            ReturnFadeStep++;
            if (ReturnFadeStep > ReturnFadeEnd)
                ReturnFadeStep = 0;
        }

        if (!IsInBattle)
            return;

        StepTeam(_teamA, nowMs, drivenByAnimator);
        StepTeam(_teamB, nowMs, drivenByAnimator);

        for (int i = _popups.Count - 1; i >= 0; i--)
        {
            _popups[i].Step();
            if (_popups[i].Finished)
                _popups.RemoveAt(i);
        }

        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            _effects[i].Step();
            if (_effects[i].Finished || _effects[i].ElapsedSteps > 600)
                _effects.RemoveAt(i);
        }

        if (ActiveDigimon is { IsAlive: false })
            CycleActiveDigimon();

        if (ActionAnimationSteps > 0)
        {
            ActionAnimationSteps--;
            if (ActionAnimationSteps == 0 && Phase == BattlePhase.Active)
            {
                FlushPendingHits();
                NeedsReadyPacket = true;
            }
        }

        if (Phase == BattlePhase.Finishing)
        {
            // ✅ 0x00b4e550 lines 270-275: finish counter waits while the final attack/hurt animation is still playing
            if (!HasAnimatingActor())
                FinishCounter++;
            if (!ResultBannerShown && FinishCounter >= FinishBannerStep)
            {
                ResultBannerShown = true;
                ResultEffectStep = 0;
                // ✅ 0x00b4e550 lines 327/341/355/358: stop battle BGM, then play bt_win (0x0b) or bt_lose (0x0c) + effect_winmark / effect_defeatmark
                if (Result == BattleEndResult.Victory)
                {
                    StopBattleMusicPending = true;
                    QueueSound(0x0b);
                }
                else if (Result == BattleEndResult.Defeat)
                {
                    StopBattleMusicPending = true;
                    QueueSound(0x0c);
                }
            }
            else if (ResultBannerShown)
            {
                ResultEffectStep++;
            }

            if (FinishCounter >= FinishExitStep)
                ReadyToReturnToField = true;
        }
    }

    /// <summary>Darkness alpha for the 14-frame return-to-field fade (<c>100..113</c>, ✅ <c>0x00b4e550</c> lines 395-409).</summary>
    public int ReturnFadeDarkness => ReturnFadeStep is >= ReturnFadeStart and <= ReturnFadeEnd
        ? Math.Max(0, 8 - (ReturnFadeStep - ReturnFadeStart) / 2)
        : 0;

    private void StepTeam(List<BattleCombatant> team, ulong nowMs, bool drivenByAnimator)
    {
        for (int i = 0; i < team.Count; i++)
        {
            var c = team[i];
            c.Step(drivenByAnimator);
            if (c.ConsumePendingImpact())
                FlushPendingHits();
            if (c.ConsumeActionCompleted() && Phase == BattlePhase.Active)
            {
                FlushPendingHits();
                NeedsReadyPacket = true;
            }
            c.UpdateLocalGauge(nowMs, BarsUnlocked);
        }
    }

    private bool HasAnimatingActor()
    {
        for (int i = 0; i < _teamA.Count; i++)
            if (_teamA[i].IsActingOrReacting)
                return true;
        for (int i = 0; i < _teamB.Count; i++)
            if (_teamB[i].IsActingOrReacting)
                return true;
        return false;
    }
}
