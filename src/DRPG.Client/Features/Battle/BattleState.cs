using DRPG.Client.Startup;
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

    /// <summary><c>S2C 0x6D</c> received; the end counter runs from 200 (<c>0x00b4e550</c>).</summary>
    Finishing = 3,
}

/// <summary>✅ How the battle ended (<c>+0x350</c>, argument of <c>0x00ab9df0</c>).</summary>
public enum BattleOutcome : byte
{
    Victory = 0,
    Defeat = 1,

    /// <summary>✅ No mark; the exit flags are set at once (<c>0x00b4e550</c> case 2).</summary>
    Fled = 2,
}

/// <summary>Anchoring of a <see cref="BattleEffect"/>.</summary>
public enum BattleEffectSpace : byte
{
    /// <summary>In the world: x = (owner or spawn X) + K + halves·W/2, likewise y (<see cref="EffectMotion"/>).</summary>
    World = 0,

    /// <summary>Centred in 800×600 (<c>UiGroup.Center</c>: <c>400 − w/2, 300 − h/2</c>, ✅ <c>0x00a1bdaa</c> Card Slash).</summary>
    ScreenCenter = 2,

    /// <summary>At a fixed point of the 800×600 screen (<see cref="BattleEffect.WorldX"/>, <see cref="BattleEffect.WorldY"/>), ✅ the EC banners.</summary>
    Screen = 3,
}

/// <summary>Blend of a <see cref="BattleEffect"/> (draw jump table <c>0x00a47e80</c>).</summary>
public enum BattleEffectBlend : byte
{
    /// <summary>✅ <c>0x00a46e0a</c>: <c>0x00b569f0</c> mode 5, additive.</summary>
    Additive = 0,

    /// <summary>✅ <c>0x00b56ff0</c>: colour-key opaque.</summary>
    Opaque = 1,

    /// <summary>✅ <c>0x00b569f0</c> other modes: alpha blend with <see cref="BattleEffect.Alpha"/>.</summary>
    Alpha = 2,
}

/// <summary>
/// One effect started by <c>0x00a1b670</c> and updated every logic step (<c>0x00a49b10</c>): it starts on its first frame,
/// advances one frame every speed + 1 steps (the speed of its owner's current <c>.ani</c> frame for some ids) and ends on its end
/// frame. The update runs before the draw, so the first frame drawn is the one after the first step.
/// </summary>
public sealed class BattleEffect
{
    private readonly int _fixedSpeed;
    private readonly EffectTimeline? _timeline;
    private int _row;
    private bool _stepped;

    public BattleEffect(int id, string spritePath, BattleEffectSpace space, int worldX, int worldY, Direction direction,
        BattleCombatant? owner, EffectMotion motion, int frameCount, IBattleAnimations animations, EffectTimeline? timeline = null)
    {
        Id = id;
        SpritePath = spritePath;
        Space = space;
        WorldX = worldX;
        WorldY = worldY;
        Direction = direction;
        Owner = owner;
        Motion = motion;
        Animations = animations;
        FrameIndex = motion.StartHalves * frameCount / 2 + motion.StartK;
        EndFrame = motion.EndHalves * frameCount / 2 + motion.EndK;
        _fixedSpeed = motion.Speed;
        if (timeline is { Rows.Length: > 0 })
        {
            _timeline = timeline;
            FrameIndex = -1;    // ✅ nothing is drawn before the first update
            _row = timeline.Pacing == EffectTimelinePacing.Advances ? 0 : -1;
            Tick = -timeline.FirstExtra;
        }
    }

    public int Id { get; }
    public string SpritePath { get; }
    public BattleEffectSpace Space { get; }
    public int WorldX { get; }
    public int WorldY { get; }
    public Direction Direction { get; }
    public BattleCombatant? Owner { get; }
    public EffectMotion Motion { get; }
    private IBattleAnimations Animations { get; }

    /// <summary>✅ The step-by-step drawing recorded from the binary, when the extractor has it.</summary>
    public bool HasTimeline => _timeline is not null;

    /// <summary>✅ <c>+0x20</c> (with a timeline: the frame drawn this step, −1 = none).</summary>
    public int FrameIndex { get; private set; }

    /// <summary>✅ <c>+0x24</c>.</summary>
    public int EndFrame { get; }

    /// <summary>✅ <c>+0x26</c>.</summary>
    public int Tick { get; private set; }

    public bool Finished => _timeline is { } t ? _row >= t.Rows.Length : FrameIndex >= EndFrame;

    private EffectTimelineRow? Row => _timeline is { } t && _stepped && _row >= 0 && _row < t.Rows.Length ? t.Rows[_row] : null;

    public BattleEffectBlend Blend => Row is { } r ? r.Blend : (BattleEffectBlend)Motion.Blend;
    public int Alpha => Row is { } r ? r.Alpha : Motion.Alpha;

    /// <summary>The world anchor before the frame-size part: the owner's live position when the effect follows it.</summary>
    public int AnchorX => Row is { } r
        ? (r.XFollowsOwner && Owner is not null ? Owner.WorldX : WorldX) + r.XK
        : (Motion.FollowsOwner != 0 && Owner is not null ? Owner.WorldX : WorldX) + Motion.XK;

    public int AnchorY => Row is { } r
        ? (r.YFollowsOwner && Owner is not null ? Owner.WorldY : WorldY) + r.YK
        : (Motion.FollowsOwner != 0 && Owner is not null ? Owner.WorldY : WorldY) + Motion.YK;

    /// <summary>Halves of the frame width / height added to the anchor (draw <c>0x00a47e80</c>).</summary>
    public int XHalves => Row is { } r ? r.XHalves : Motion.XHalves;
    public int YHalves => Row is { } r ? r.YHalves : Motion.YHalves;

    /// <summary>
    /// ✅ One update. With a timeline: the next row each step, or (paced by the owner's current frame delay d) the next row when
    /// the step counter, started at −<see cref="EffectTimeline.FirstExtra"/>, reaches d — each row lasts d + 1 steps, the first
    /// d + FirstExtra (skipped when that is 0). Without one: the frame advances when the step counter reaches the speed.
    /// </summary>
    public void Step()
    {
        if (_timeline is { } timeline)
        {
            StepTimeline(timeline);
            return;
        }
        if (Tick >= Speed())
        {
            FrameIndex++;
            Tick = 0;
        }
        else
        {
            Tick++;
        }
    }

    private void StepTimeline(EffectTimeline timeline)
    {
        _stepped = true;
        if (timeline.Pacing != EffectTimelinePacing.Advances)
        {
            _row++;
        }
        else if (Tick < OwnerDelay())
        {
            Tick++;
        }
        else
        {
            _row++;
            Tick = 0;
        }
        FrameIndex = Row is { } r ? r.Frame : -1;
    }

    private int Speed() => _fixedSpeed >= 0 ? _fixedSpeed : OwnerDelay();

    private int OwnerDelay() => Owner is null
        ? 2
        : Animations.FrameDelay(Owner.Status.SpeciesId, Owner.Animation, Owner.Direction, Owner.FrameOffset);
}

/// <summary>
/// ✅ The victory / defeat mark (<c>0x00a4ff38</c> win, <c>0x00a5002b</c> defeat): one frame per 2 steps, the win mark holds
/// frame 8 and the defeat mark frame 3 for 0x28 more advances; the win mark fades after frame 12 (<c>0x1c − (frame − 12)·2</c>).
/// Past the last frame it sets the exit flag (<c>+0x18395</c>). ❓ The speed (2 steps per advance) is the one the PR measured.
/// </summary>
public sealed class BattleResultMark(BattleOutcome outcome, int frameCount)
{
    private const int StepsPerAdvance = 2, HoldAdvances = 0x28;

    private int _tick, _hold;

    public BattleOutcome Outcome { get; } = outcome;
    public int Frame { get; private set; }
    public bool Finished => Frame > frameCount - 1;

    public int Alpha => Outcome == BattleOutcome.Victory && Frame > 0xc ? Math.Max(0, 0x1c - (Frame - 0xc) * 2) : 0x20;

    public void Step()
    {
        if (_tick + 1 >= StepsPerAdvance)
        {
            int holdFrame = Outcome == BattleOutcome.Victory ? 8 : 3;
            if (Frame == holdFrame && _hold < HoldAdvances)
                _hold++;
            else
                Frame++;
            _tick = 0;
        }
        else
        {
            _tick++;
        }
    }
}

/// <summary>
/// Client-side mirror of a battle (✅ v322 <c>CGameMgr</c> battle fields, <c>0x00afaea0</c>, <c>0x00afb2a0</c>,
/// <c>0x00af4f60</c>, <c>0x00ab9df0</c>, <c>0x00b4e550</c>). The digimons run their own logic (<see cref="BattleCombatant"/>);
/// this class steps them in the original order and owns the effects and the end sequence.
/// </summary>
public sealed class BattleState(IBattleAnimations animations, DigimonSkillTable skills, Func<int>? rollSource = null) : IBattleWorld
{
    /// <summary>✅ <c>0x00afb2a0</c> / <c>0x00ae8e40</c>: three capture attempts per battle (counter <c>+0x754</c> 1..4).</summary>
    public const int MaxCaptureAttempts = 3;

    /// <summary>
    /// ✅ <c>0x00afb2a0</c>: 20 Card Slashes by default. ❓ The original also gives 40 (flag <c>[0x0135a2fc+4]</c>), 33 (item
    /// 0x26c), the value at <c>+0x3740</c>, equipment bonuses of effect 0x31 and buffs 0x82 (10), 0x90 (−7), 0x8c/0x0f (−7),
    /// 0x8c/0x11 (−5): not ported.
    /// </summary>
    public const int DefaultCardSlashLimit = 20;

    /// <summary>✅ <c>0x00ab9df0</c>: the end counter starts at 200 in battle.</summary>
    public const int FinishCounterStart = 200;

    /// <summary>✅ <c>0x00b4e550</c>: the default step of the mark (no last actor).</summary>
    public const int DefaultMarkStep = 0x118;

    /// <summary>✅ <c>0x00b4e550</c>: past this step (and once the mark ended) the battle closes.</summary>
    public const int FinishExitAfter = 0x18d;

    /// <summary>✅ <c>0x00b4e550</c>: at this end counter value the reward step (0x0d) of every digimon goes back to 0.</summary>
    public const int RewardStepClearAt = 0xf0;

    /// <summary>✅ <c>0x00b4e550</c>: the return fade runs the counter 100 → 0x71.</summary>
    public const int ReturnFadeStart = 100, ReturnFadeEnd = 0x71;

    /// <summary>Chat line queued for <c>GameScene</c>.</summary>
    public readonly record struct BattleChatMessage(string Text, byte R, byte G, byte B);

    private sealed record PendingCaptureOutcome(bool Success, Serial TargetSerial, int WorldX, int WorldY);

    private readonly List<BattleCombatant> _teamA = [];
    private readonly List<BattleCombatant> _teamB = [];
    private readonly List<BattleEffect> _effects = [];
    private readonly List<DigimonStatus> _endStatuses = [];
    private readonly Queue<BattleChatMessage> _pendingChat = new();
    private readonly Queue<int> _pendingSounds = new();
    private readonly CardData?[] _equippedCards = new CardData?[3];
    private readonly int[] _equippedCardSourceSlots = [-1, -1, -1];
    private readonly ushort[] _evolutionOptions = new ushort[3];
    private PendingCaptureOutcome? _pendingCapture;
    private BattleEffect? _captureBeam;
    private BattleEffect? _captureOutcome;
    private readonly Func<int> roll = rollSource ?? (() => Random.Shared.Next(2));

    public IBattleAnimations Animations => animations;

    public BattlePhase Phase { get; private set; } = BattlePhase.Inactive;
    public bool IsInBattle => Phase is BattlePhase.Active or BattlePhase.Finishing;

    public Serial BattleSerial { get; private set; }
    public byte BattleType { get; private set; }
    public byte PlayerTeamSide { get; private set; }

    public bool PendingBattleMapLoad { get; private set; }
    public bool NeedsReadyPacket { get; private set; }
    public bool ReadyToReturnToField { get; private set; }

    /// <summary>✅ <c>+0x7a8 == 'i'</c>: S2C 0x69 unlocked the bars, S2C 0x68 locks them.</summary>
    public bool BarsUnlocked { get; private set; }

    /// <summary>
    /// ✅ <c>+0xd24</c> (<c>0x00af4f60</c>): Haste (cards 0x51/0x77/0x2711/0x2712) and EC Ulforce (0x27) / Fastest Speed (0xa8) set
    /// it; every S2C <c>0x67</c> clears it first. While on, the player's gauges fill through actions and the <c>0x68</c> lock.
    /// </summary>
    public bool BarsRunThrough { get; set; }

    /// <summary>✅ <c>+0x7ad</c>.</summary>
    public bool InputEnabled => Phase == BattlePhase.Active;

    public IReadOnlyList<BattleCombatant> TeamA => _teamA;
    public IReadOnlyList<BattleCombatant> TeamB => _teamB;
    public IReadOnlyList<BattleEffect> Effects => _effects;
    public IReadOnlyList<DigimonStatus> EndStatuses => _endStatuses;

    /// <summary>✅ <c>+0x79c</c>.</summary>
    public BattleCombatant? ActiveDigimon { get; private set; }

    /// <summary>✅ <c>+0x7a0</c>: the last digimon that acted (its animation decides the mark step).</summary>
    public BattleCombatant? LastActor { get; private set; }

    public Serial HoveredCombatant { get; private set; }

    /// <summary>✅ <c>+0x2c28</c>.</summary>
    public bool CaptureMode { get; set; }

    public int CapturesUsed { get; private set; }
    public bool CanCaptureMore => BattleType == 1 && CapturesUsed < MaxCaptureAttempts;

    public IReadOnlyList<CardData?> EquippedCards => _equippedCards;
    public IReadOnlyList<int> EquippedCardSourceSlots => _equippedCardSourceSlots;
    public int RemainingCardSlashes { get; private set; } = DefaultCardSlashLimit;

    /// <summary>✅ <c>+0x2ce8</c>: the Card Slash cap of the battle (<see cref="CardSlashCount"/>).</summary>
    public int CardSlashLimit { get; set; } = DefaultCardSlashLimit;

    /// <summary>✅ <c>0x00afb2a0</c>: buffs 0x8c applied to the count after the cap was copied (<see cref="CardSlashCount.StartAdjustment"/>).</summary>
    public int CardSlashStartAdjustment { get; set; }

    public IReadOnlyList<ushort> EvolutionOptions => _evolutionOptions;

    /// <summary>
    /// ✅ <c>0x00afdba0</c>/<c>0x00afe1c0</c>: the digimons wait while a Card Slash (<c>+0x2cfd</c>), an attack characteristic
    /// effect (<c>+0x2cff</c>) or an exclusive characteristic banner (<c>+0x2d14</c>/<c>+0x2d15</c>) plays.
    /// </summary>
    public bool DigimonsHeld => IsCardSlashPlaying || _banners.Count > 0 || AnyEffect(e => BattleEffectSprites.HoldsDigimons(e.Id));

    /// <summary>✅ <c>0x00b4e550</c>: the end counter waits for <c>+0x2cfd</c>, <c>+0x2d14</c>, <c>+0x2d15</c> and <c>+0x3e7d</c> (not <c>+0x2cff</c>).</summary>
    public bool FinishCounterHeld => IsCardSlashPlaying || _banners.Count > 0 || Combo.Holding;

    /// <summary>The exclusive characteristic banners on screen (<c>[+0x18304]</c>, <c>0x00a1b480</c>).</summary>
    public IReadOnlyList<BattleEffect> Banners => _banners;
    private readonly List<BattleEffect> _banners = [];

    private bool AnyEffect(Func<BattleEffect, bool> match)
    {
        for (int i = 0; i < _effects.Count; i++)
            if (!_effects[i].Finished && match(_effects[i]))
                return true;
        return false;
    }

    /// <summary>
    /// ✅ <c>0x00ad0aa0</c> → <c>0x00a1b480</c>: the banner of an exclusive characteristic — speed 1, every frame, drawn at
    /// (0, 0x96) of the 800×600 screen (<c>0x00a24680</c> rewrites it each step; (0, 0) for the ids of
    /// <see cref="BattleEffectSprites.BannerAtTop"/>), the screen darkened to 7 while it plays and sound 0x312 on its first frame.
    /// </summary>
    public void StartExclusiveBanner(int id, string spritePath)
    {
        var motion = EffectMotion.Default with { Id = id, Speed = 1, Blend = (int)BattleEffectBlend.Opaque, XHalves = 0, YHalves = 0 };
        _banners.Add(new BattleEffect(id, spritePath, BattleEffectSpace.Screen, 0, BattleEffectSprites.BannerAtTop(id) ? 0 : 0x96,
            Direction.SouthEast, null, motion, animations.EffectFrameCount(spritePath), animations));
        SetScreenDim(true, 7);
        PlaySound(0x312);
    }

    private void StepBanners()
    {
        for (int i = _banners.Count - 1; i >= 0; i--)
        {
            _banners[i].Step();
            if (!_banners[i].Finished)
                continue;
            _banners.RemoveAt(i);
            SetScreenDim(false, 0);     // ✅ 0x00a24680: +0x18394 = +0x18397 = 0, +0x2d14 = +0x2d15 = 0
        }
    }

    /// <summary>✅ <c>+0x2cfd</c>: a Card Slash plays; the digimons and the end counter wait (<c>0x00afdba0</c>, <c>0x00afe1c0</c>).</summary>
    public bool IsCardSlashPlaying
    {
        get
        {
            for (int i = 0; i < _effects.Count; i++)
                if (!_effects[i].Finished && _effects[i].Space == BattleEffectSpace.ScreenCenter)
                    return true;
            return false;
        }
    }

    public BattleOutcome? Outcome { get; private set; }

    /// <summary>✅ <c>+0x34c</c>.</summary>
    public int FinishCounter { get; private set; }

    public BattleResultMark? ResultMark { get; private set; }

    public long TotalExpGained { get; private set; }
    public double TotalBitsGained { get; private set; }
    public TamerRefreshPacket? PendingTamerExp { get; private set; }

    /// <summary>✅ <c>0x00b4e550</c>: darkness 0..8 of the return fade (<c>0x00b55f10</c>).</summary>
    public int ReturnFadeDarkness { get; private set; }
    private int _returnFade;

    public bool StopBattleMusicPending { get; private set; }

    public bool TryDequeueChat(out BattleChatMessage message) => _pendingChat.TryDequeue(out message);
    public bool TryDequeueSound(out int soundId) => _pendingSounds.TryDequeue(out soundId);

    public bool ConsumeStopBattleMusic()
    {
        if (!StopBattleMusicPending)
            return false;
        StopBattleMusicPending = false;
        return true;
    }

    public void PlaySound(int soundId) => _pendingSounds.Enqueue(soundId);

    public void SendReady() => NeedsReadyPacket = true;

    public int SkillType(uint skillId) => skills.Type(skillId);

    /// <summary>✅ The combo chains (<see cref="BattleCombo"/>).</summary>
    public BattleCombo Combo { get; } = new();

    /// <summary>The <c>0x67</c> handler, to replay a kept packet (set by <see cref="BattleHandlers"/>).</summary>
    public Action<BattleActionResultsS2CPacket>? ActionResultsHandler { get; set; }

    public void Replay(BattleActionResultsS2CPacket packet) => ActionResultsHandler?.Invoke(packet);

    public void AddChat(string text, byte r, byte g, byte b) => _pendingChat.Enqueue(new BattleChatMessage(text, r, g, b));

    /// <summary>✅ <c>0x00afaea0</c>.</summary>
    public void BeginConfirm(Serial battleSerial, byte battleType, byte teamSide)
    {
        BattleSerial = battleSerial;
        BattleType = battleType;
        PlayerTeamSide = teamSide;
        Phase = BattlePhase.Confirming;
    }

    /// <summary>
    /// ✅ <c>0x00afb2a0</c>: Team B then Team A enter (<c>0x00ad0160</c>/<c>0x00ad0300</c>); the active digimon is the tamer's
    /// leader (<c>[0x011584f0+0x308]</c>); the capture counter is 1 (<c>+0x754</c>). ❓ Only side 2 (PvE) is laid out.
    /// </summary>
    public void StartBattle(BattleCreateS2CPacket packet, Serial leader)
    {
        _teamA.Clear();
        _teamB.Clear();
        _effects.Clear();
        _banners.Clear();
        _endStatuses.Clear();
        _pendingChat.Clear();
        _bitsShown.Clear();
        _pendingSounds.Clear();
        _pendingCapture = null;
        _captureBeam = null;
        _captureOutcome = null;
        Array.Clear(_equippedCards);
        Array.Fill(_equippedCardSourceSlots, -1);
        Array.Clear(_evolutionOptions);

        for (int i = 0; i < packet.TeamB.Length; i++)
            if (!packet.TeamB[i].IsEmpty)
                _teamB.Add(new BattleCombatant(packet.TeamB[i], BattleTeamSide.Enemy, i, walkIn: true, animations));
        for (int i = 0; i < packet.TeamA.Length; i++)
            if (!packet.TeamA[i].IsEmpty)
                _teamA.Add(new BattleCombatant(packet.TeamA[i], BattleTeamSide.Player, i, walkIn: true, animations));

        ActiveDigimon = FindPlayer(leader) ?? _teamA.FirstOrDefault();
        LastActor = null;
        Phase = BattlePhase.Active;
        BarsUnlocked = false;
        BarsRunThrough = false;
        EndReason = EndReasonAction;
        Combo.Reset();
        CaptureMode = false;
        CapturesUsed = 0;
        RemainingCardSlashes = CardSlashLimit + CardSlashStartAdjustment;
        SlashesSinceAid = 0;
        Outcome = null;
        ResultMark = null;
        FinishCounter = 0;
        TotalExpGained = 0;
        TotalBitsGained = 0;
        PendingTamerExp = null;
        ReadyToReturnToField = false;
        PendingBattleMapLoad = true;
        NeedsReadyPacket = true;
    }

    public void AcknowledgeBattleMapLoaded() => PendingBattleMapLoad = false;
    public void AcknowledgeReadySent() => NeedsReadyPacket = false;

    /// <summary>
    /// The species <paramref name="serial"/> ends the battle with: its current form, or the block still kept on it (<c>+0x528</c>)
    /// when the battle closes before it stood again. Null when it did not fight. ❓ The original keeps that block on the object and
    /// applies it (effect 1, sound 6) once it stands on the map; here the map takes the species at once.
    /// </summary>
    public int? FinalSpeciesOf(Serial serial) =>
        Find(serial) is { } c ? c.PendingForm?.SpeciesId ?? c.Status.SpeciesId : null;

    public BattleCombatant? Find(Serial serial)
    {
        if (serial == Serial.Empty)
            return null;
        return FindPlayer(serial) ?? FindEnemy(serial);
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

    /// <summary>✅ <c>0x00aba080</c>.</summary>
    public void SelectActiveDigimon(Serial serial)
    {
        if (FindPlayer(serial) is { IsAlive: true } found)
            ActiveDigimon = found;
    }

    /// <summary>✅ <c>0x00afd230</c> (Tab, <c>0x00b498d0</c>; also when the active one dies, <c>0x00afde90</c>).</summary>
    public void CycleActiveDigimon()
    {
        if (_teamA.Count == 0)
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

    /// <summary>The digimon that acts in an S2C <c>0x67</c>.</summary>
    public void SetLastActor(BattleCombatant actor) => LastActor = actor;

    /// <summary>✅ <c>0x00afa2c0</c>: the summoned digimon enters running (<c>0x00ad0300</c>) and <c>C2S 0x69</c> goes out at once.</summary>
    public void SummonDigimon(byte position, DigimonStatus status)
    {
        if (status.IsEmpty || FindPlayer(status.Serial) is not null)
            return;
        int slot = Math.Clamp((int)position, 0, BattleSlotLayout.MaxSlotsPerSide - 1);
        var combatant = new BattleCombatant(status, BattleTeamSide.Player, slot, walkIn: true, animations);
        _teamA.Add(combatant);
        ActiveDigimon ??= combatant;
        SendReady();
    }

    /// <summary>✅ <c>0x00afaae0</c>.</summary>
    /// <summary>✅ <c>+0xd20</c>: what a <c>0x6D</c> of 0 means (<c>0x00abecd1</c>).</summary>
    public int EndReason { get; set; } = EndReasonAction;

    /// <summary>✅ <c>0x00af4f60</c> line 322 (3), <c>0x00afaae0</c> (2 at a flight, 1 when the one fleeing is an enemy).</summary>
    public const int EndReasonEnemyFled = 1, EndReasonPlayerFled = 2, EndReasonAction = 3;

    /// <summary>✅ <c>0x00afaae0</c>.</summary>
    public void FleeDigimon(Serial serial)
    {
        EndReason = EndReasonPlayerFled;
        if (Find(serial) is not { } combatant)
            return;
        if (combatant.Side == BattleTeamSide.Enemy)
            EndReason = EndReasonEnemyFled;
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

    /// <summary>
    /// ✅ <c>0x00af9a30</c>: the local tamer's attempt counts; the target shows the capture ring (0x7a) and beam (0x79); the
    /// actor's gauge empties; sound 0x12. The outcome fires on frame 0x15 of the beam (<c>0x00a4b1a3</c>). This function sends no
    /// <c>C2S 0x69</c>: the outcome effect does when it ends (<see cref="FireCaptureOutcome"/>).
    /// </summary>
    public void RecordCaptureResult(bool success, Serial targetSerial, Serial actorSerial, bool isLocalTamer)
    {
        if (isLocalTamer)
        {
            CapturesUsed++;
            CaptureMode = false;
        }
        if (FindPlayer(actorSerial) is { } actor)
            actor.ResetGauge();
        if (FindEnemy(targetSerial) is { } target)
        {
            SpawnEffect(BattleEffectSprites.CaptureB, target.WorldX, target.WorldY, target.Direction, target);
            _captureBeam = StartEffect(BattleEffectSprites.CaptureA, target.WorldX, target.WorldY, target.Direction, target);
            if (success)
                target.MarkLethal();
            _pendingCapture = new PendingCaptureOutcome(success, target.Serial, target.WorldX, target.WorldY);
            if (_captureBeam is null)
                FireCaptureOutcome(_pendingCapture);              // no beam sprite: the outcome (and its 0x69) at once
        }
        PlaySound(0x12);
    }

    /// <summary>✅ S2C <c>0x6E</c>: the reward waits on the digimon until <c>0x00afde90</c> shows it.</summary>
    public void RecordReward(Serial digimon, long exp, double bits)
    {
        TotalExpGained += exp;
        Find(digimon)?.AddReward(exp, bits);
    }

    /// <summary>✅ <c>0x00afde90</c> lines 53-64: BITs a standing digimon shows now (text 0xafa and sound 0x0d), in step order.</summary>
    public bool TryDequeueBitsShown(out double bits) => _bitsShown.TryDequeue(out bits);
    private readonly Queue<double> _bitsShown = new();

    /// <summary>✅ <c>0x0085d3c0</c>: effect 0x22 on the digimon.</summary>
    public void RecordLevelUp(DigimonStatus status)
    {
        if (Find(status.Serial) is not { } combatant)
            return;
        combatant.UpdateStatus(status);
        SpawnEffect(BattleEffectSprites.LevelUp, combatant.WorldX, combatant.WorldY, combatant.Direction);
    }

    /// <summary>✅ <c>0x00af9e30</c>: effect 0x01, sound 6, and <c>C2S 0x69</c> at once.</summary>
    /// <summary>
    /// ✅ S2C <c>0x81</c> (<c>0x00af9e30</c>): the chosen evolution happens at once: the block, effect 1 on the digimon, sound 6 and
    /// <c>C2S 0x69</c>. Nothing happens when the digimon is not in the battle. ❓ The battle balloon it may start (type 6,
    /// <c>0x00782260</c> → <c>0x00a16c10</c>) is not ported.
    /// </summary>
    public void RecordEvolution(DigimonStatus status)
    {
        if (Find(status.Serial) is not { } combatant)
            return;
        combatant.EvolveInPlace(status);
        SpawnEffect(BattleEffectSprites.Evolution, combatant.WorldX, combatant.WorldY, combatant.Direction, combatant);
        PlaySound(BattleCombatant.SoundEvolve);
        SendReady();
    }

    /// <summary>✅ S2C <c>0x80</c> in battle (<c>0x00afa0b0</c>): the form is kept and shown when the digimon stands (<c>0x007f3980</c>).</summary>
    public void RecordLevelEvolution(DigimonStatus status) =>
        Find(status.Serial)?.KeepForm(status, BattleCombatant.FormEvolved);

    /// <summary>✅ S2C <c>0x84</c> (<c>0x00afb1b0</c>): kept on the digimon and applied when it stands (<c>0x007f3a60</c>).</summary>
    public void RecordEndStatus(DigimonStatus status)
    {
        _endStatuses.Add(status);
        Find(status.Serial)?.KeepForm(status, BattleCombatant.FormEndStatus);
    }

    public void RecordTamerExp(TamerRefreshPacket packet) => PendingTamerExp = packet;

    /// <summary>✅ <c>0x00a1b670</c>: starts an effect by id (<see cref="BattleEffectSprites"/>); ids with no known sprite are skipped.</summary>
    public void SpawnEffect(int effectId, int worldX, int worldY, Direction direction, BattleCombatant? owner = null) =>
        _ = StartEffect(effectId, worldX, worldY, direction, owner);

    private BattleEffect? StartEffect(int effectId, int worldX, int worldY, Direction direction = Direction.SouthEast,
        BattleCombatant? owner = null)
    {
        if (BattleEffectSprites.Path(effectId) is not { } path)
            return null;
        var space = BattleEffectSprites.IsCardSlash(effectId) ? BattleEffectSpace.ScreenCenter : BattleEffectSpace.World;
        int ownerDelay = owner is null
            ? 2
            : animations.FrameDelay(owner.Status.SpeciesId, owner.Animation, owner.Direction, owner.FrameOffset);
        var timeline = space == BattleEffectSpace.World
            ? BattleEffectTimelineTable.Instance.Find(effectId, direction, ownerDelay)
            : null;
        var effect = new BattleEffect(effectId, path, space, worldX, worldY, direction, owner,
            BattleEffectSprites.MotionOf(effectId, direction), animations.EffectFrameCount(path), animations, timeline);
        _effects.Add(effect);
        return effect;
    }

    /// <summary>✅ <c>[0x01158534]+0x18394</c> (on) and <c>+0x18397</c> (level).</summary>
    public void SetScreenDim(bool? on, int? level)
    {
        if (on is { } value)
            ScreenDimOn = value;
        if (level is { } l)
            ScreenDimLevel = l;
    }

    /// <summary>✅ <c>0x00b498d0</c>: the world darkens by <c>max(1, level)</c> while on (with the Card Slash option).</summary>
    public bool ScreenDimOn { get; private set; }
    public int ScreenDimLevel { get; private set; }

    public int Roll() => roll();

    /// <summary>✅ <c>+0x3735</c> of <c>[DAT_0135a300]</c>: the damage font set the next popups use (byte 1371 of each <c>0x67</c>).</summary>
    public byte DamageFont { get; set; }

    /// <summary>
    /// ✅ <c>0x00af4f60</c> lines 392-470, by the largest Card Slash byte of the <c>0x67</c>: 1/2 → 0x06 (blue, opaque) then 0x05
    /// (light, additive), and in a Battle Zone channel (<c>0x00b39760</c>) also 0x08..0x0d; 0x0b..0x14 → the skin pair <c>0x0e + 2·(kind − 0x0b)</c> and the
    /// next id; 3..0x0a only the sound. ❓ The Battle Zone ids 0x08..0x0d have their own update/draw (<c>0x00a503e5</c>,
    /// <c>0x00a4583b</c>..<c>0x00a45971</c>, not extracted) and are skipped; case 0x0b also sets <c>[DAT_01158504]+0x3227</c>.
    /// </summary>
    public void StartCardSlash(int kind = 1)
    {
        if (kind is 1 or 2)
        {
            StartEffect(BattleEffectSprites.CardSlashBlue, 0, 0);
            StartEffect(BattleEffectSprites.CardSlashLight, 0, 0);
            return;
        }
        if (kind is >= 0x0b and <= 0x14)
        {
            int first = BattleEffectSprites.CardSlashSkinFirst + 2 * (kind - 0x0b);
            StartEffect(first, 0, 0);
            StartEffect(first + 1, 0, 0);
        }
    }

    /// <summary>
    /// ✅ <c>0x00af4f60</c> lines 1095-1164: each card that fired costs one Card Slash (<c>[DAT_011584f0]+0xe374</c>); at 0 the
    /// three battle slots are emptied (<c>0x00b59ef0</c>). Returns how many fired (Greed gives them back).
    /// </summary>
    public int ConsumeCardSlashTurn(BattleActionEntry entry, Action<uint, uint>? onCardAmountChanged = null)
    {
        int fired = 0;
        foreach (uint card in (ReadOnlySpan<uint>)[entry.CardId0, entry.CardId1, entry.CardId2])
        {
            if (card == 0)
                continue;
            fired++;
            RemainingCardSlashes--;
        }
        if (fired == 0)
            return 0;
        UpdateCardSlotCount(0, entry.CardId0, entry.CardRemaining0, onCardAmountChanged);
        UpdateCardSlotCount(1, entry.CardId1, entry.CardRemaining1, onCardAmountChanged);
        UpdateCardSlotCount(2, entry.CardId2, entry.CardRemaining2, onCardAmountChanged);
        if (RemainingCardSlashes < 1)
        {
            RemainingCardSlashes = 0;
            for (int slot = 0; slot < _equippedCards.Length; slot++)
                UnequipBattleCard(slot);
        }
        return fired;
    }

    /// <summary>✅ The A* of the loaded battle map (<c>0x0085dda0</c> → <c>0x00b43200</c>); null keeps the straight line.</summary>
    public DRPG.Client.World.FieldPathfinder? Route { get; set; }

    /// <summary>✅ <c>[DAT_011584f8]+0x511c98</c>: the map the battle is on (the monster card texts and lines depend on it).</summary>
    public int MapId { get; set; }

    /// <summary>✅ <c>[DAT_011584f0]+0x4078</c>: the tamer's buffs (S2C <c>0x02</c>, <c>0x00b5bb50</c>).</summary>
    public IReadOnlyList<TamerBuff> Buffs { get; set; } = [];

    /// <summary>✅ Map <c>'k'</c> (0x6b).</summary>
    public const int SlowGaugeMap = 'k';

    /// <summary>✅ <c>0x0085dfd0</c>: map <c>'k'</c> and a buff 0x84 of level 0x15..0x18.</summary>
    public bool SlowLocalGauge
    {
        get
        {
            if (MapId != SlowGaugeMap)
                return false;
            foreach (var buff in Buffs)
                if (buff.Code == 0x84 && buff.Level is > 0x14 and < 0x19)
                    return true;
            return false;
        }
    }

    /// <summary>
    /// ✅ <c>+0x3e78</c>: on map <c>'w'</c> (0x77) the Card Slashes the player spent since the last target without card 0x281;
    /// that card gives them back (<c>0x00af627e</c>, <c>0x00af7fd7</c>, <c>0x00af8341</c>).
    /// </summary>
    public int SlashesSinceAid { get; set; }

    /// <summary>✅ <c>[DAT_011584f0]+0xe374 −= n</c>: the monster cards that cost the player Card Slashes (no floor here).</summary>
    public void SpendCardSlashes(int count) => RemainingCardSlashes -= count;

    /// <summary>✅ <c>0x00af4f60</c> line 1374: Greed (EC 0x34, 0x3b, 0x70) gives back the Card Slashes this action spent.</summary>
    public void RefundCardSlashes(int count) => RemainingCardSlashes += count;

    private void UpdateCardSlotCount(int slot, uint cardId, uint remaining, Action<uint, uint>? onCardAmountChanged)
    {
        if (cardId == 0 || _equippedCards[slot] is not { } card)
            return;
        onCardAmountChanged?.Invoke(card.Uid, remaining);
        if (remaining == 0)
            UnequipBattleCard(slot);
        else
            _equippedCards[slot] = card with { Amount = (ushort)Math.Min(ushort.MaxValue, remaining) };
    }

    /// <summary>✅ <c>0x00ab9df0</c>: input stops and the end counter starts at 200.</summary>
    public void BeginFinish(BattleOutcome outcome)
    {
        Outcome = outcome;
        Phase = BattlePhase.Finishing;
        BarsUnlocked = false;
        BarsRunThrough = false;
        CaptureMode = false;
        FinishCounter = FinishCounterStart;
        ResultMark = null;
    }

    /// <summary>✅ <c>0x00afdd70</c>: the statuses for <c>C2S 0xB4</c>; the return fade starts (counter 100).</summary>
    public IReadOnlyList<DigimonStatus> CompleteReturnToField()
    {
        var snapshots = _endStatuses.Count > 0 ? _endStatuses.ToArray() : _teamA.Select(c => c.Status).ToArray();
        Phase = BattlePhase.Inactive;
        BarsUnlocked = false;
        BarsRunThrough = false;
        CaptureMode = false;
        ReadyToReturnToField = false;
        PendingBattleMapLoad = false;
        NeedsReadyPacket = false;
        ActiveDigimon = null;
        LastActor = null;
        HoveredCombatant = Serial.Empty;
        _teamA.Clear();
        _teamB.Clear();
        _effects.Clear();
        _banners.Clear();
        _endStatuses.Clear();
        _pendingCapture = null;
        _captureBeam = null;
        _captureOutcome = null;
        ResultMark = null;
        ScreenDimOn = false;
        ScreenDimLevel = 0;
        _returnFade = ReturnFadeStart;
        return snapshots;
    }

    /// <summary>
    /// One 30 Hz logic step (✅ <c>0x00b4e550</c>): the digimons update (<c>0x00afdba0</c> → <c>0x00afde90</c>, Team B before Team A)
    /// and then advance their frames (<c>0x00afe1c0</c>), both skipped while a Card Slash plays; the effects run
    /// (<c>0x00a49b10</c>); the end counter runs.
    /// </summary>
    public void Step(ulong nowMs)
    {
        StepReturnFade();
        if (!IsInBattle)
            return;

        if (!DigimonsHeld)
        {
            TickTeam(_teamB, nowMs);
            TickTeam(_teamA, nowMs);
            if (ActiveDigimon is { IsDead: true })
                CycleActiveDigimon();
            for (int i = 0; i < _teamB.Count; i++)
                _teamB[i].AdvanceFrame();
            for (int i = 0; i < _teamA.Count; i++)
                _teamA[i].AdvanceFrame();
        }

        StepEffects();
        StepFinish();
    }

    private void TickTeam(List<BattleCombatant> team, ulong nowMs)
    {
        for (int i = 0; i < team.Count; i++)
        {
            var c = team[i];
            c.Tick(this, nowMs, BarsUnlocked, BarsRunThrough);
            if (c.TakeBitsToShow(out double bits))
            {
                TotalBitsGained += bits;     // ✅ [DAT_011584f0]+0x12f0
                _bitsShown.Enqueue(bits);
            }
            if (c.Removed)
            {
                if (HoveredCombatant == c.Serial)
                    HoveredCombatant = Serial.Empty;
                if (LastActor == c)
                    LastActor = null;
                team.RemoveAt(i);
                i--;
            }
        }
    }

    private void StepEffects()
    {
        StepBanners();
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var effect = _effects[i];
            effect.Step();
            if (effect == _captureBeam && _pendingCapture is { } pending && effect.FrameIndex >= 0x15)
                FireCaptureOutcome(pending);
            if (effect == _captureOutcome && effect.Finished)
            {
                _captureOutcome = null;
                SendReady();                                          // ✅ 0xa4b409: the end of 0x7b/0x7c sends C2S 0x69
            }
            if (effect.Finished)
                _effects.RemoveAt(i);
        }
        if (ResultMark is { Finished: false } mark)
            mark.Step();
    }

    /// <summary>
    /// ✅ <c>0x00a4b1a3</c> (frame 0x15 of effect 0x79): failure shows 0x7c, "Taming failure", a 0 popup and sound 0x16; success
    /// shows 0x7b, "Taming success", sound 0x11 and the digimon fades out (<c>+0x208 = 7</c>). ✅ When 0x7b or 0x7c ends (the effect
    /// loop <c>0x00a49b10</c>, jump table <c>0xa9f7ec</c> entries 0x7b/0x7c → <c>0xa4b2f4</c>, frame ≥ the frame count → <c>0xa4b409</c>)
    /// <c>C2S 0x69</c> goes out (captures.db conn 108: 2.36 s after a failed <c>0xB3</c>); the server resumes the bars only then. Without
    /// the effect's sprite it goes out at once.
    /// </summary>
    private void FireCaptureOutcome(PendingCaptureOutcome pending)
    {
        _pendingCapture = null;
        var target = FindEnemy(pending.TargetSerial);
        if (pending.Success)
        {
            _captureOutcome = StartEffect(BattleEffectSprites.CaptureSuccess, pending.WorldX, pending.WorldY);
            target?.StartCapturedFade();
            AddChat("Taming success", 0xff, 0xff, 0x00);
            PlaySound(0x11);
        }
        else
        {
            _captureOutcome = StartEffect(BattleEffectSprites.CaptureFail, pending.WorldX, pending.WorldY);
            AddChat("Taming failure", 0xff, 0xff, 0x00);
            target?.ShowPopup(0, DamageKind.Hit);
            PlaySound(0x16);
        }
        if (_captureOutcome is null)
            SendReady();
    }

    /// <summary>
    /// ✅ <c>0x00b4e550</c>: the counter grows unless a Card Slash plays (❓ the flags <c>+0x2d14</c>, <c>+0x2d15</c> and
    /// <c>+0x3e7d</c> are not ported); from the mark step the mark plays (win 0x59 + sound 0x0b, defeat 0x5a + sound 0x0c,
    /// after stopping the music); after step 0x18d, once the mark ended, the battle closes.
    /// </summary>
    private void StepFinish()
    {
        if (Phase != BattlePhase.Finishing || FinishCounter < FinishCounterStart)
            return;
        if (!FinishCounterHeld)
            FinishCounter++;
        if (FinishCounter == RewardStepClearAt)
        {
            foreach (var c in _teamA)
                c.ClearRewardedStep();
            foreach (var c in _teamB)
                c.ClearRewardedStep();
        }
        if (FinishCounter >= MarkStep() && ResultMark is null && Outcome is { } outcome)
        {
            if (outcome == BattleOutcome.Fled)
            {
                ResultMark = new BattleResultMark(outcome, 0);
            }
            else
            {
                StopBattleMusicPending = true;
                int id = outcome == BattleOutcome.Victory ? BattleEffectSprites.WinMark : BattleEffectSprites.DefeatMark;
                ResultMark = new BattleResultMark(outcome, animations.EffectFrameCount(BattleEffectSprites.Path(id)!));
                PlaySound(outcome == BattleOutcome.Victory ? 0x0b : 0x0c);
            }
        }
        if (FinishCounter > FinishExitAfter && ResultMark is { Finished: true })
            ReadyToReturnToField = true;
    }

    /// <summary>
    /// ✅ <c>0x00b4e550</c>: the mark waits for the last actor's animation — 300 for species 0xb5, 360 for 0xfe/0xff/0x3f2 in
    /// skill 1, 290 for 0xe1 in skill 2, otherwise by its frame count (≥ 45: 320, 40..44: 310, 35..38: 300, 25..34: 290, else 280).
    /// </summary>
    private int MarkStep()
    {
        if (LastActor is not { } actor)
            return DefaultMarkStep;
        int species = actor.Status.SpeciesId;
        int frames = animations.FrameCount(actor.Status.SpeciesId, actor.State, actor.Direction);
        if (species == 0xb5)
            return 300;
        if (species is 0xfe or 0xff or 0x3f2 && actor.State == BattleCombatant.Skill1)
            return 0x168;
        if (species == 0xe1 && actor.State == BattleCombatant.Skill2)
            return 0x122;
        if (frames >= 0x2d)
            return 0x140;
        if (frames >= 0x28)
            return 0x136;
        if (frames - 0x23 is >= 0 and < 4)
            return 300;
        return frames - 0x19 is >= 0 and <= 9 ? 0x122 : 0x118;
    }

    /// <summary>✅ <c>0x00b4e550</c>: counter 100 → 0x71, darkness <c>min(8, (0x74 − (c + 1)) / 2)</c>.</summary>
    private void StepReturnFade()
    {
        if (_returnFade is < ReturnFadeStart or >= 200)
        {
            ReturnFadeDarkness = 0;
            return;
        }
        int next = _returnFade + 1;
        ReturnFadeDarkness = Math.Min(8, (0x74 - next) / 2);
        _returnFade = next > ReturnFadeEnd ? 0 : next;
    }
}
