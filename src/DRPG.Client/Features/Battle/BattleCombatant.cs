using DRPG.Client.Data;
using DRPG.Client.World;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>Selected attack mode of a player digimon in battle (✅ <c>[digimon+0x1b1]</c>, <c>0x00b65470</c>).</summary>
public enum BattleAttackMode : byte
{
    Attack = 1,
    Skill1 = 2,
    Skill2 = 3,
}

/// <summary>Popup style passed to <c>0x0085e380</c> and drawn by <c>0x00a11d50</c> (<c>[digimon+0x146]</c>).</summary>
public enum DamageKind : byte
{
    Hit = 1,
    Miss = 3,
    Critical = 4,
    Special = 5,
}

/// <summary>
/// ✅ The number popup of one digimon (<c>0x0085e380</c>): one at a time, a new one replaces the old. Its counter
/// (<c>+0x144</c>) goes 0 → 0x30 one step at a time (<c>0x0085eb20</c>) and then stops (−1).
/// </summary>
public sealed record DamagePopup(int Value, DamageKind Kind, int Step)
{
    /// <summary>✅ <c>0x0085eb20</c>: the last step drawn.</summary>
    public const int LastStep = 0x30;
}

/// <summary>A command in a digimon's queue (✅ <c>0x007f3b30</c> stores it, <c>0x00859340</c> runs one per cell centre).</summary>
public readonly record struct BattleCommand(byte Kind, int A, int B, int C = 0, int D = 0, int E = 0)
{
    /// <summary>✅ Command numbers of <c>0x00859340</c> (jump table <c>0x0085c06c</c>/<c>0x0085c090</c>).</summary>
    public const byte Attack = 6, Hit = 7, Skill1 = 9, Skill2 = 10;
}

/// <summary>One target the attacker hits when its impact frame comes (✅ <c>+0x1b8</c>, <c>+0x23c</c>, <c>+0x250</c>, <c>+0x7e8</c>).</summary>
public readonly record struct BattleHitTarget(Serial Serial, int Damage, DamageKind Kind, int Extra);

/// <summary>What a digimon in battle calls back into (the battle manager, <c>CGameMgr</c>).</summary>
public interface IBattleWorld
{
    IBattleAnimations Animations { get; }

    BattleCombatant? Find(Serial serial);

    /// <summary>✅ <c>0x00a18890</c>: plays a sound effect.</summary>
    void PlaySound(int soundId);

    /// <summary>✅ <c>0x00a1b670</c>: starts an effect by id at a world position, owned by <paramref name="owner"/>.</summary>
    void SpawnEffect(int effectId, int worldX, int worldY, Direction direction, BattleCombatant? owner = null);

    /// <summary>✅ <c>[0x01158534]+0x18394</c> / <c>+0x18397</c>: the battle screen darkening (null leaves a value).</summary>
    void SetScreenDim(bool? on, int? level);

    /// <summary>✅ <c>rand() % 2</c> for the choreographies that branch on it.</summary>
    int Roll();

    /// <summary>✅ <c>0x00ae9140</c>: sends <c>C2S 0x69</c>.</summary>
    void SendReady();

    /// <summary>✅ Skill type at <c>+0x34</c> of the skill record (1 melee, 2 ranged); 0 when the skill is unknown (❓ column 4 of <c>digimon_skill_us</c>).</summary>
    int SkillType(uint skillId);

    /// <summary>✅ The kept <c>0x67</c> of the combo chains (<c>+0x33b8</c>, <c>+0x3918</c>, <c>+0x3e7d</c>, <c>+0x3e7f</c>).</summary>
    BattleCombo Combo { get; }

    /// <summary>✅ <c>0x00af4f60</c> called again on a kept packet (<c>0x007f4080</c> step 9).</summary>
    void Replay(BattleActionResultsS2CPacket packet);

    /// <summary>✅ <c>0x00b869a0</c>: a chat line in the given colour.</summary>
    void AddChat(string text, byte r, byte g, byte b);

    /// <summary>✅ The A* of the battle map (<c>0x00b43200</c>), or null while it is not loaded (straight line then).</summary>
    DRPG.Client.World.FieldPathfinder? Route { get; }

    /// <summary>✅ <c>0x0085dfd0</c>: on map <c>'k'</c> with buff 0x84 levels 0x15..0x18 the local gauge grows 4 times slower.</summary>
    bool SlowLocalGauge { get; }
}

/// <summary>
/// ✅ One digimon in battle, a port of its per-step update <c>0x007f3df0</c> (battle mode only):
/// <list type="number">
/// <item>at a cell centre it runs one queued command (<c>0x00859340</c>);</item>
/// <item>the state machine (<c>0x007f4080</c>) starts the next animation and handles the end of the current one;</item>
/// <item>standing away from its destination makes it run (state 5);</item>
/// <item>the species choreography (<c>0x007f55d0</c> attack, <c>0x007ff330</c> skill 1, <c>0x0082a030</c> skill 2) fires the impact;</item>
/// <item>after the impact, one target per frame receives its hit command (<c>+0xad0</c>);</item>
/// <item>walking and running move it (<c>0x0085e5b0</c>), the cell follows the pixel (<c>0x0085e940</c>);</item>
/// <item>the player's digimon fills its local gauge (<c>0x0085dfd0</c>).</item>
/// </list>
/// The frame advances in a second pass after every digimon updated (<see cref="AdvanceFrame"/>, <c>0x007f4cf0</c>).
/// </summary>
public sealed class BattleCombatant
{
    /// <summary>✅ States (<c>+0x149</c>), which are also the <c>.ani</c> animation numbers.</summary>
    public const byte Standing = 1, Walk = 4, Run = 5, Attacking = 6, Hurt = 7, Dead = 8, Skill1 = 9, Skill2 = 10, Fast = 0xf, BattleIdle = 0x11;

    /// <summary>✅ Action steps (<c>+0x208</c>) used by <c>0x007f4080</c>.</summary>
    public const byte StepNone = 0, StepAttack = 1, StepSkill1 = 2, StepSkill2 = 3, StepDodge = 4, StepDodgeBack = 5,
        StepImpact = 8, StepReturn = 9, StepReturned = 10, StepRemove = 12, StepRewarded = 0x0d;

    /// <summary>✅ <c>+0x258</c>: EXP of S2C <c>0x6E</c> not shown yet.</summary>
    public long PendingExp { get; private set; }

    /// <summary>✅ <c>+0x260</c>: BITs of S2C <c>0x6E</c> not shown yet (<c>0x00afde90</c> prints them when it stands with no step).</summary>
    public double PendingBits { get; private set; }

    /// <summary>
    /// ✅ S2C <c>0x6E</c> (dispatcher, <c>0x00abe8f0</c>): a positive EXP goes to <c>+0x258</c>, the BITs to <c>+0x260</c>, and a
    /// digimon with no action step gets step 0x0d (the end counter clears it at 0xf0).
    /// </summary>
    public void AddReward(long exp, double bits)
    {
        if (exp > 0)
            PendingExp += exp;
        PendingBits += bits;
        if (ActionStep == StepNone)
            ActionStep = StepRewarded;
    }

    /// <summary>✅ <c>0x00afde90</c>: standing, with no action step and BITs above 0, they are shown once and cleared.</summary>
    internal bool TakeBitsToShow(out double bits)
    {
        bits = PendingBits;
        if (!IsStanding || ActionStep != StepNone || bits <= 0)
            return false;
        PendingBits = 0;
        return true;
    }

    /// <summary>✅ <c>0x00b4e550</c>: at end counter 0xf0, step 0x0d goes back to 0.</summary>
    internal void ClearRewardedStep()
    {
        if (ActionStep == StepRewarded)
            ActionStep = StepNone;
    }

    /// <summary>✅ <c>+0xad0</c> when no hit is being handed out (<c>0x007e77e0</c>).</summary>
    private const int NoDispatch = 6;

    /// <summary>✅ <c>0x0085dfd0</c>: the gauge steps every 30 ms and at most 50 at a time.</summary>
    public const int DefaultMaxGauge = 500, GaugeStepIntervalMs = 30, MaxGaugeStep = 50;

    private readonly IBattleAnimations _animations;
    private readonly Queue<BattleCommand> _commands = new();
    private readonly List<BattleHitTarget> _targets = [];
    private int _dispatch = NoDispatch;
    private ulong _lastGaugeTickMs;
    private bool _gaugeTicking;

    public BattleCombatant(DigimonStatus status, BattleTeamSide side, int slot, bool walkIn, IBattleAnimations animations)
    {
        _animations = animations;
        Status = status;
        Side = side;
        Slot = slot;
        HomeCell = BattleSlotLayout.SlotCell(side, slot);
        FaceDirection = BattleSlotLayout.SlotDirection(side);
        Direction = FaceDirection;
        Destination = HomeCell;
        // ✅ 0x00ad0160 / 0x00ad0300: entering, it is placed ±4 cells away in state 5 and runs to its slot; otherwise it stands (1) or lies dead (8).
        Place(walkIn ? BattleSlotLayout.EntryStartCell(side, slot) : HomeCell);
        State = walkIn ? Run : status.Hp > 0 ? Standing : Dead;
        Animation = State;
    }

    public DigimonStatus Status { get; private set; }
    public Serial Serial => Status.Serial;
    public BattleTeamSide Side { get; }
    public int Slot { get; }

    /// <summary>✅ <c>+0x20a</c>/<c>+0x20c</c>: the slot cell it returns to.</summary>
    public Cell HomeCell { get; }

    /// <summary>✅ <c>+0x20e</c>: the direction it faces when standing in its slot and when it starts an attack.</summary>
    public Direction FaceDirection { get; }

    /// <summary>✅ <c>+0x178</c>/<c>+0x17a</c>.</summary>
    public Cell Cell { get; private set; }

    /// <summary>✅ <c>+0x17c</c>/<c>+0x17e</c>.</summary>
    public Cell Destination { get; private set; }

    /// <summary>✅ <c>+0x164</c>.</summary>
    public Direction Direction { get; private set; }

    /// <summary>✅ <c>+0x168</c>/<c>+0x16c</c>: world pixel.</summary>
    public int WorldX { get; private set; }
    public int WorldY { get; private set; }

    /// <summary>✅ <c>+0x149</c>.</summary>
    public byte State { get; private set; }

    /// <summary>✅ <c>+0x180</c>: the animation shown (the state, except state 0x0b).</summary>
    public byte Animation { get; private set; }

    /// <summary>✅ <c>+0x182</c>: frame offset in the animation.</summary>
    public int FrameOffset { get; private set; }

    /// <summary>✅ <c>+0x188</c>: steps spent on the current frame.</summary>
    public int FrameTick { get; private set; }

    /// <summary>✅ <c>+0x208</c>.</summary>
    public byte ActionStep { get; private set; }

    /// <summary>✅ <c>+0x210 == 8</c>: the last hit of the action kills it (set by <c>0x00af4f60</c>).</summary>
    public bool LethalHitPending { get; private set; }

    /// <summary>✅ <c>+0xb18</c>: it died attacking; <c>C2S 0x69</c> goes out when the dead animation ends.</summary>
    private bool _readyAfterDeath;

    /// <summary>✅ <c>+0x1a6</c>..<c>+0x1b0</c>: choreography events already fired (index = offset − 0x1a6).</summary>
    internal readonly bool[] ChoreographyFlags = new bool[11];

    /// <summary>✅ <c>+0xacc</c>: the effect the targets show when hit (set with the impact, <c>0x007f3b00</c>).</summary>
    public int ImpactEffect { get; private set; } = BattleEffectSprites.DamageDefault;

    public DamagePopup? Popup { get; private set; }

    /// <summary>Position when the attack/skill animation started (the choreography moves relative to it).</summary>
    public int OriginX { get; private set; }
    public int OriginY { get; private set; }

    /// <summary>✅ <c>rand() % 2</c> drawn when the animation started (which branch of the choreography plays).</summary>
    public int ChoreographyRoll { get; private set; }

    /// <summary>✅ <c>+0x212</c>/<c>+0x21c</c>: the cell the action aims at (the target's slot ± 1).</summary>
    public Cell AttackCell { get; private set; }

    /// <summary>✅ Choreography move (<c>+0x168</c>/<c>+0x16c</c>): the cell and destination follow (<c>+0x178</c>..<c>+0x17e</c>).</summary>
    internal void MoveTo(int worldX, int worldY)
    {
        WorldX = worldX;
        WorldY = worldY;
        Cell = Cell.AtPixel(WorldX, WorldY);
        Destination = Cell;
    }

    /// <summary>✅ <c>0x0085e8e0</c>: jumps to a cell (pixel at its centre).</summary>
    internal void JumpTo(Cell cell) => Place(cell);

    /// <summary>Current visual action gauge (✅ <c>+0xac0</c>), filled locally every 30 ms (<c>0x0085dfd0</c>).</summary>
    public int Gauge { get; private set; }

    /// <summary>Last server gauge from S2C <c>0x6B</c> (✅ <c>+0x8bc</c>, <c>0x00afc930</c>).</summary>
    public int ServerGauge { get; private set; }
    public int MaxGauge => Status.MaxActionGauge > 0 ? Status.MaxActionGauge : DefaultMaxGauge;

    public BattleAttackMode AttackMode { get; set; } = BattleAttackMode.Attack;
    public BattleActionIcon ReservedIcon { get; private set; } = BattleActionIcon.None;
    public Serial ReservedTarget { get; private set; }

    public bool HasFled { get; private set; }
    public bool IsDead => State == Dead;
    public bool IsAlive => Status.Hp > 0 && State != Dead && !HasFled;

    /// <summary>✅ <c>+0x149 &lt; 4 || == 0x11</c>: standing (the states the action steps run in).</summary>
    public bool IsStanding => State < 4 || State == BattleIdle;

    /// <summary>✅ <c>+0x208 == 0x0c</c>: removed from the battle at the end of the step (<c>0x00afde90</c>).</summary>
    public bool Removed => ActionStep == StepRemove;

    public int NameHeight => SpeciesTables.NameHeight(Status.SpeciesId, Status.Stage);

    public IReadOnlyCollection<BattleCommand> Commands => _commands;
    public IReadOnlyList<BattleHitTarget> Targets => _targets;

    /// <summary>✅ <c>0x0085e0b8</c>: <c>floor(min(50, (4 − 2.5 / Level) · 4 + Agi / 25))</c> (constants at <c>0x010073b0/c0/c8</c>).</summary>
    public static int LocalGaugeStepPer30Ms(int level, int agi)
    {
        double value = (4.0 - 2.5 / Math.Max(1, level)) * 4.0 + agi / 25.0;
        return (int)Math.Min(MaxGaugeStep, value);
    }

    /// <summary>✅ <c>0x007f3b30</c>: queues a command.</summary>
    public void Enqueue(BattleCommand command) => _commands.Enqueue(command);

    /// <summary>✅ <c>0x00af4f60</c>: the targets the next impact hits (<c>0x007f37a0</c> clears them).</summary>
    public void SetTargets(IEnumerable<BattleHitTarget> targets)
    {
        _targets.Clear();
        _targets.AddRange(targets.Take(5));
    }

    /// <summary>✅ <c>0x00af4f60</c> line 2766: the hit coming kills it.</summary>
    public void MarkLethal() => LethalHitPending = true;

    /// <summary>✅ <c>0x007f3b00</c>: the impact frame came — hand out the hits from the next frame on.</summary>
    internal void Impact(int effectId)
    {
        ActionStep = StepImpact;
        _dispatch = 0;
        ImpactEffect = effectId;
    }

    /// <summary>One logic step (✅ <c>0x007f3df0</c>, battle mode).</summary>
    public void Tick(IBattleWorld world, ulong nowMs, bool barsUnlocked, bool barsRunThrough = false)
    {
        _world = world;
        if (AtCellCentre())
            RunCommand(world);
        if (!RunStateMachine(world))
            return;
        if (State is Standing or BattleIdle)
        {
            if (Cell == Destination)
                Direction = FaceDirection;
            else
                State = Run;
        }
        BattleChoreography.Step(this, world);
        DispatchHits(world);
        if (State is Walk or Run or Fast)
        {
            if (Cell != Destination && AtCellCentre())
                FaceNextCell(world);
            Move();
        }
        if (AtCellCentre())
            Cell = Cell.AtPixel(WorldX, WorldY);
        if (Popup is { } popup)
            Popup = popup.Step < DamagePopup.LastStep ? popup with { Step = popup.Step + 1 } : null;
        UpdateLocalGauge(world, nowMs, barsUnlocked, barsRunThrough);
    }

    /// <summary>
    /// ✅ <c>0x0085dda0</c> (vtable <c>+0x28</c>, battle digimons have <c>+4 = 0</c>): at a cell centre, the A* of the battle map
    /// (<c>0x00b43200</c>: 8 neighbours, walkable cells, destination always passable, depth ≤ 25) gives the first step and the
    /// digimon faces it (<c>0x007f3880</c>); with no path the destination becomes its cell and it stops.
    /// </summary>
    private void FaceNextCell(IBattleWorld world)
    {
        if (world.Route is not { } route)
        {
            Direction = FieldDirection.FromTo(Cell, Destination) ?? Direction;
            return;
        }
        if (!route.TryFindFirstStep(Cell, Destination, out var next))
        {
            Destination = Cell;
            return;
        }
        Direction = FieldDirection.FromTo(Cell, next) ?? Direction;
    }

    /// <summary>✅ <c>0x007f4cf0</c>: the frame stays its <c>.ani</c> delay + 1 steps (state 0x0f: 2 steps), then the offset grows.</summary>
    public void AdvanceFrame()
    {
        int delay = State == Fast ? 1 : _animations.FrameDelay(Status.SpeciesId, Animation, Direction, FrameOffset);
        if (FrameTick >= delay)
        {
            FrameOffset++;
            FrameTick = 0;
        }
        else
        {
            FrameTick++;
        }
    }

    /// <summary>✅ <c>0x0085e4c0</c>: changes the state and restarts its animation (Hurt restarts itself, but not over Dead).</summary>
    public void SetState(byte state)
    {
        if ((State == state && state != Hurt) || (State == Dead && state == Hurt))
            return;
        PreviousState = State;
        State = state;
        Animation = state;
        FrameOffset = 0;
        FrameTick = 0;
        if (state is Attacking or Skill1 or Skill2)
        {
            OriginX = WorldX;
            OriginY = WorldY;
            ChoreographyRoll = _world?.Roll() ?? 0;
        }
    }

    private IBattleWorld? _world;

    /// <summary>✅ <c>+0x148</c>: the state before the last change (<c>0x0085e4c0</c>).</summary>
    public byte PreviousState { get; private set; }

    /// <summary>✅ S2C <c>0x6B</c> (<c>0x00afc930</c>).</summary>
    public void SyncGauge(int gauge) => ServerGauge = Math.Clamp(gauge, 0, MaxGauge);

    /// <summary>✅ <c>0x00af4f60</c>: the actor's local gauge when its command is queued (0, or half with Jumper ROM).</summary>
    public void SetLocalGauge(int gauge) => Gauge = gauge;

    /// <summary>✅ <c>0x00af4f60</c> (EC Quick/Ulforce/Fastest Speed): <c>+0xac0 = +0x8bc = 500</c>.</summary>
    public void FillGauge()
    {
        Gauge = DefaultMaxGauge;
        ServerGauge = DefaultMaxGauge;
    }

    /// <summary>✅ <c>+0xac4</c>: the local gauge does not fill (<c>0x0085dfd0</c> leaves its loop; the clock still moves).</summary>
    public bool GaugeHeld { get; private set; }

    /// <summary>✅ <c>+0xac6</c>: how many more <c>0x67</c> as a target keep <see cref="GaugeHeld"/> (monster card 0x2b1).</summary>
    public int GaugeHoldCount { get; private set; }

    /// <summary>✅ <c>0x00af81aa</c>: monster cards 0x259/0x260 on the target hold the actor's gauge.</summary>
    public void HoldGauge() => GaugeHeld = true;

    /// <summary>
    /// ✅ <c>0x00af76c0..0x00af7759</c>, for every digimon of the other team in a <c>0x67</c>, from the actor's monster cards:
    /// <list type="bullet">
    /// <item><paramref name="capGauge"/> (0x1fe, 0x212, 0x247, 0x283): a local gauge above 1.5 × the packet's drops to it;</item>
    /// <item><paramref name="holdOnHit"/> (0x209, 0x221, 0x247): losing HP holds the gauge; otherwise the hold counts down
    /// (<c>+0xac6</c>) and ends at 0;</item>
    /// <item><paramref name="holdCount"/> (0x2b1: 100): losing HP holds it for that many more.</item>
    /// </list>
    /// <paramref name="hpBefore"/> is <c>+0x8c0</c>, the HP before this packet's hit.
    /// </summary>
    public void ApplyMonsterCardHold(int packetGauge, int hpBefore, int packetHp, bool capGauge, bool holdOnHit, int holdCount)
    {
        bool lostHp = hpBefore - packetHp > 0;
        if (capGauge && Gauge > packetGauge * 1.5)
            Gauge = packetGauge;
        if (holdOnHit && lostHp)
            GaugeHeld = true;
        else if (GaugeHoldCount == 0)
            GaugeHeld = false;
        else
            GaugeHoldCount--;
        if (holdCount > 0 && lostHp)
        {
            GaugeHeld = true;
            GaugeHoldCount = holdCount;
        }
    }

    public void ResetGauge()
    {
        Gauge = 0;
        ServerGauge = 0;
    }

    public void SetReservedAction(BattleActionIcon icon, Serial target)
    {
        ReservedIcon = icon;
        ReservedTarget = target;
    }

    public void ClearReservedAction()
    {
        ReservedIcon = BattleActionIcon.None;
        ReservedTarget = Serial.Empty;
    }

    /// <summary>Updates VP/EVP/gauge from an S2C <c>0x67</c> entry (HP drops with the hit command).</summary>
    public void ApplyActionEntry(BattleActionEntry entry)
    {
        Status = Status with { Vp = Math.Max(0, entry.Vp), Evp = Math.Max(0, entry.Evp) };
        SyncGauge(entry.Gauge);
    }

    /// <summary>✅ <c>0x00af4f60</c> (negative damage): the HP rises at once.</summary>
    public void Heal(int hp) => Status = Status with { Hp = hp };

    /// <summary>Replaces the full status (level up <c>0x70</c>, evolution <c>0x80</c>/<c>0x81</c>, end <c>0x84</c>).</summary>
    public void UpdateStatus(DigimonStatus status) => Status = status;

    /// <summary>✅ <c>+0x528</c>: S2C <c>0x84</c> kept (<c>0x00afb1b0</c>).</summary>
    public const byte FormEndStatus = 1;
    /// <summary>✅ <c>+0x528</c>: S2C <c>0x80</c> kept (<c>0x00afa0b0</c>, evolution by level in battle).</summary>
    public const byte FormEvolved = 2;

    /// <summary>✅ <c>+0x528</c>: which kept block waits in <see cref="PendingForm"/> (0 = none).</summary>
    public byte PendingFormKind { get; private set; }

    /// <summary>✅ <c>+0x530</c>: the 696-byte block applied when the digimon stands with no action step.</summary>
    public DigimonStatus? PendingForm { get; private set; }

    /// <summary>✅ <c>0x00afa0b0</c> / <c>0x00afb1b0</c>: keeps the block; nothing is shown and no <c>C2S 0x69</c> is sent.</summary>
    public void KeepForm(DigimonStatus status, byte kind)
    {
        PendingForm = status;
        PendingFormKind = kind;
    }

    /// <summary>
    /// ✅ S2C <c>0x81</c> (<c>0x00af9e30</c>): the block is applied at once, <c>+0x149 = 1</c> (no frame reset) and the local gauge
    /// (<c>+0xac0</c>) is zeroed; the caller plays effect 1, sound 6 and sends <c>C2S 0x69</c>.
    /// </summary>
    public void EvolveInPlace(DigimonStatus status)
    {
        Status = status;
        State = Standing;
        ResetGauge();
    }

    /// <summary>✅ <c>0x00afaae0</c>: runs off the battlefield.</summary>
    public void StartFlee()
    {
        HasFled = true;
        ClearReservedAction();
        ResetGauge();
        Destination = BattleSlotLayout.FleeTargetCell(Side, HomeCell).NotNegative();
        SetState(Run);
    }

    /// <summary>✅ <c>0x00a4b252</c>: the captured digimon fades out (<c>+0x208 = 7</c>, <c>+0x192 = 2</c>) and is removed.</summary>
    public void StartCapturedFade()
    {
        ActionStep = 7;
        CapturedFade = 2;
    }

    /// <summary>✅ <c>+0x192</c> while <see cref="ActionStep"/> is 7 (<c>0x007e79d0</c>): alpha is <c>0x20 − value</c>, +2 per draw.</summary>
    public int CapturedFade { get; private set; }

    /// <summary>✅ <c>0x007e79d0</c>: one draw of the captured fade; at 0x20 the digimon is removed (<c>+0x208 = 0x0c</c>).</summary>
    public int StepCapturedFade()
    {
        int alpha = 0x20 - CapturedFade;
        if (CapturedFade < 0x20)
            CapturedFade += 2;
        else
            ActionStep = StepRemove;
        return alpha;
    }

    /// <summary>✅ <c>0x0085e380</c>: shows a number or MISS over the digimon.</summary>
    public void ShowPopup(int value, DamageKind kind) => Popup = new DamagePopup(value, kind, 0);

    private bool AtCellCentre() =>
        WorldX % Shared.Formats.Map.MapFile.CellWidth == Shared.Formats.Map.MapFile.CellWidth / 2
        && WorldY % Shared.Formats.Map.MapFile.CellHeight == Shared.Formats.Map.MapFile.CellHeight / 2;

    private void Place(Cell cell)
    {
        Cell = cell.NotNegative();
        WorldX = Cell.CenterX;
        WorldY = Cell.CenterY;
    }

    private byte StandingState()
        => _animations.FrameCount(Status.SpeciesId, BattleIdle, Direction) > 0 ? BattleIdle : Standing;

    /// <summary>✅ <c>0x00859340</c>: runs one queued command.</summary>
    private void RunCommand(IBattleWorld world)
    {
        if (!_commands.TryDequeue(out var command))
            return;
        switch (command.Kind)
        {
            case BattleCommand.Attack:
                StartAttack(command, world);
                break;
            case BattleCommand.Skill1:
            case BattleCommand.Skill2:
                StartSkill(command, world);
                break;
            case BattleCommand.Hit:
                TakeHit(command, world);
                break;
        }
    }

    /// <summary>✅ <c>0x00859340</c> case 6: runs to the attack cell (species table <c>0x0085c186</c>, <see cref="BattleAttackCells"/>) and attacks.</summary>
    private void StartAttack(BattleCommand command, IBattleWorld world)
    {
        ActionStep = StepAttack;
        AttackCell = new Cell(command.A, command.B);
        Destination = BattleAttackCells.Attack(Status.SpeciesId, Direction, Cell, new Cell(command.A, command.B)).NotNegative();
        SetState(Run);
    }

    /// <summary>✅ <c>0x00859340</c> cases 9 and 10: runs to the skill cell (<see cref="BattleAttackCells"/>) and casts.</summary>
    private void StartSkill(BattleCommand command, IBattleWorld world)
    {
        bool second = command.Kind == BattleCommand.Skill2;
        var skill = second ? Status.Skill2 : Status.Skill1;
        if (skill.Id == 0)
            return;
        var target = new Cell(command.A, command.B);
        AttackCell = target;
        if (BattleAttackCells.CastsInPlace(Status.SpeciesId, second))
        {
            // ✅ 0x0085ab82 (0x34, 200, 0x291) / 0x0085ae20 (0xbd): the skill plays where it stands, without the action step.
            SetState(second ? Skill2 : Skill1);
            return;
        }
        ActionStep = second ? StepSkill2 : StepSkill1;
        bool ranged = world.SkillType(skill.Id) == 2;
        Destination = BattleAttackCells.Skill(Status.SpeciesId, second, ranged, Direction, Cell, target).NotNegative();
        SetState(Run);
    }

    /// <summary>✅ <c>0x00859340</c> case 7: the hit arrives (popup, effect, sound, HP, Hurt or dodge).</summary>
    private void TakeHit(BattleCommand command, IBattleWorld world)
    {
        int damage = command.A;
        int effect = command.B;
        var kind = (DamageKind)command.D;
        if (damage == 0)
        {
            ShowPopup(0, kind);
            if (kind is not (DamageKind.Miss or DamageKind.Hit))
            {
                world.PlaySound(0x14);
                return;
            }
            StartDodge(world);
            return;
        }
        if (kind == DamageKind.Miss)
        {
            ShowPopup(0, DamageKind.Miss);
            if (Status.Hp < 1)
            {
                SetState(Dead);
                return;
            }
            StartDodge(world);
            return;
        }
        ShowPopup(damage, kind);
        world.SpawnEffect(effect, WorldX, WorldY - NameHeight + 0x23, Direction, this);
        world.PlaySound(effect switch
        {
            0x24 or 0x25 or 0x26 => 3,
            0x2a or 0x2b => 0xf0,
            0x34 => 0xf4,
            _ => 2,
        });
        Status = Status with { Hp = Math.Max(0, Status.Hp - Math.Max(0, damage)) };
        Direction = FaceDirection;
        SetState(Hurt);
    }

    /// <summary>✅ <c>0x00859340</c> case 7: MISS steps one cell aside (species 0x313 stays) and walks back.</summary>
    private void StartDodge(IBattleWorld world)
    {
        world.PlaySound(4);
        ActionStep = StepDodge;
        Destination = Status.SpeciesId == 0x313 ? HomeCell : new Cell(HomeCell.X - 1, HomeCell.Y + 1).NotNegative();
    }

    /// <summary>✅ <c>0x007f4080</c>. False when the step stops here (a skill with no record).</summary>
    private bool RunStateMachine(IBattleWorld world)
    {
        Animation = State;
        if (IsStanding)
        {
            switch (ActionStep)
            {
                case StepNone:
                    if (State == Standing && StandingState() == BattleIdle)
                        State = BattleIdle;
                    break;
                case StepAttack:
                    SetState(Attacking);
                    Direction = FaceDirection;
                    break;
                case StepSkill1:
                    SetState(Skill1);
                    Direction = FaceDirection;
                    break;
                case StepSkill2:
                    SetState(Skill2);
                    Direction = FaceDirection;
                    if (Status.SpeciesId is 0x34 or 0x84 or 0x291 or 0x365)
                        world.PlaySound(9);
                    break;
                case StepDodge:
                    SetState(Walk);
                    ActionStep = StepDodgeBack;
                    break;
                case StepDodgeBack:
                    SetState(Walk);
                    Destination = HomeCell;
                    ActionStep = StepNone;
                    break;
                case StepReturn:
                    ReturnFromAction(world);
                    break;
                case StepReturned:
                    world.SendReady();
                    ActionStep = StepNone;
                    _targets.Clear();
                    break;
                case 11:
                    ActionStep = StepRemove;
                    break;
            }
            Animation = State;
        }

        int count = _animations.FrameCount(Status.SpeciesId, Animation, Direction);
        if (FrameOffset <= count - 1)
            return AfterFrameEnd(world);

        if (ActionStep == StepImpact && (State < 3 || State == BattleIdle))
            ActionStep = StepReturn;
        if (State is not (Walk or Run or Fast))
            Place(Cell);

        int restartOffset = 0;
        switch (State)
        {
            case Walk:
            case Run:
            case Fast:
                break;
            case Attacking:
                if (Status.Hp < 1)
                {
                    SetState(Dead);
                    _readyAfterDeath = true;
                }
                else
                {
                    SetState(StandingState());
                }
                if (Status.SpeciesId is 0x83 or 0x84 or 0x365)
                    break;
                restartOffset = 6;
                break;
            case Hurt:
                if (LethalHitPending)
                {
                    SetState(Status.Hp < 1 ? Dead : Standing);
                    LethalHitPending = false;
                }
                else
                {
                    SetState(StandingState());
                }
                return AfterFrameEnd(world);
            case Dead:
                FrameOffset = count - 1;
                if (_readyAfterDeath)
                {
                    _readyAfterDeath = false;
                    world.SendReady();
                    ActionStep = StepNone;
                    _targets.Clear();
                }
                return AfterFrameEnd(world);
            case Skill1:
            case Skill2:
            {
                var skill = State == Skill1 ? Status.Skill1 : Status.Skill2;
                if (skill.Id == 0)
                    return false;
                if (Status.Hp < 1)
                {
                    _readyAfterDeath = true;
                    SetState(Dead);
                    DropKeptPacket(world.Combo);
                }
                else
                {
                    SetState(StandingState());
                }
                restartOffset = world.SkillType(skill.Id) != 2 ? 3 : 0;
                break;
            }
            case 0xb:
                break;
            default:
                if ((byte)(State - 4) < 0xd)
                {
                    SetState(Standing);
                    return AfterFrameEnd(world);
                }
                if (Status.Hp < 1)
                {
                    SetState(Dead);
                    break;
                }
                break;
        }
        FrameOffset = restartOffset;
        return AfterFrameEnd(world);
    }

    /// <summary>✅ <c>0x007f4080</c> lines 249-282: a digimon that dies at the end of its skill drops the kept <c>0x67</c>.</summary>
    private static void DropKeptPacket(BattleCombo combo)
    {
        if (!combo.Holding)
            return;
        if (combo.StoreNextA)
        {
            combo.StoreNextA = false;
            combo.ClearA();
        }
        else if (combo.StoreNextB)
        {
            combo.StoreNextB = false;
            combo.ClearB();
        }
        combo.Holding = false;
    }

    /// <summary>
    /// ✅ <c>0x007f4080</c> step 9 (lines 66-158): Renamon (0x34, 0x291) and Lord Knightmon (200) jump back to their slot after skill 1;
    /// Alphamon Ouryuken (0xe2, 0x3f3) plays the packet kept in A and Pinochimon (0xb2), Piemon (0xb5) and Apocalymon (0x11e)
    /// the one in B, instead of going back; once the replay is over its buffer is emptied. Everyone else runs back (step 10).
    /// The kept packet is dropped unless the species is 0xb2 or 0x321 (❓ 0x321 Sinduramon keeps it with no replay here).
    /// </summary>
    private void ReturnFromAction(IBattleWorld world)
    {
        var combo = world.Combo;
        ushort species = Status.SpeciesId;
        if (species is 0x34 or 0x291 or 200 && PreviousState == Skill1)
        {
            JumpTo(HomeCell);
            Destination = HomeCell;
            ActionStep = StepReturned;
            return;
        }
        if (species == 0xe2)
        {
            if (combo.Holding)
            {
                ReplayKept(world, b: false);
                return;
            }
            if (combo.Replaying && !combo.StoreNextA)
                EndReplayA(combo);
        }
        else if (species == 0x3f3 && combo.Holding)
        {
            ReplayKept(world, b: false);
            return;
        }
        else if (species == 0x3f3 && combo.Replaying && !combo.StoreNextA)
        {
            EndReplayA(combo);
        }

        // ✅ 0x007f4365..0x007f448e
        if (species is 0xb2 or 0xb5 or 0x11e && combo.Holding)
        {
            ReplayKept(world, b: true);
            return;
        }
        if (species is 0xb2 or 0xb5 or 0x11e && combo.Replaying && !combo.StoreNextB)
        {
            combo.Replaying = false;
            combo.Holding = false;
            combo.ClearB();
        }
        if (combo.Holding && species is not (0xb2 or 0x321))
            combo.Holding = false;
        Destination = HomeCell;
        SetState(Run);
        ActionStep = StepReturned;
    }

    private static void EndReplayA(BattleCombo combo)
    {
        combo.Replaying = false;
        combo.Holding = false;
        combo.ClearA();
    }

    /// <summary>✅ Lines 89-93 / 150-154: clear the targets (<c>0x007f37a0</c>), mark the replay, play the kept packet, disarm.</summary>
    private void ReplayKept(IBattleWorld world, bool b)
    {
        var combo = world.Combo;
        var packet = b ? combo.StoredB : combo.StoredA;
        _targets.Clear();
        _dispatch = NoDispatch;
        combo.Replaying = true;
        if (packet is not null)
            world.Replay(packet);
        if (b)
            combo.StoreNextB = false;
        else
            combo.StoreNextA = false;
        combo.Holding = false;
    }

    /// <summary>
    /// ✅ <c>0x007f4935</c> (lines 321-354), at the end of every call: standing, a lethal hit with step 6 kills it at once, and a
    /// kept form (<see cref="PendingForm"/>) is applied with no action step.
    /// </summary>
    private bool AfterFrameEnd(IBattleWorld world)
    {
        if (!IsStanding)
            return true;
        if (LethalHitPending && ActionStep == 6)
        {
            LethalHitPending = false;
            SetState(Dead);
        }
        if (PendingForm is { } form && ActionStep == StepNone)
        {
            if (PendingFormKind == FormEvolved)
                ApplyEvolvedForm(form, world);
            else
                ApplyEndForm(form, world);
            PendingForm = null;
            PendingFormKind = 0;
            SetState(StandingState());
        }
        return true;
    }

    /// <summary>
    /// ✅ <c>0x007f3980</c>: the new form, effect 1 and sound 6, then "%s Evolution Succeeded" with the new name in (0xff, 0x9f, 0xec).
    /// ❓ The C2S <c>0x7b</c>/<c>0x7c</c> (encyclopedia, <c>0x00ae3e10</c>/<c>0x00ae3f50</c>) that follow are not sent: the client has no
    /// global session.
    /// </summary>
    private void ApplyEvolvedForm(DigimonStatus form, IBattleWorld world)
    {
        Status = form;
        world.SpawnEffect(BattleEffectSprites.Evolution, WorldX, WorldY, Direction, this);
        world.PlaySound(SoundEvolve);
        world.AddChat($"{form.Name} Evolution Succeeded", 0xff, 0x9f, 0xec);
    }

    /// <summary>✅ <c>0x007f3a60</c>: only a different species is applied, with effect 1 and sound 6 (back to the base form).</summary>
    private void ApplyEndForm(DigimonStatus form, IBattleWorld world)
    {
        if (form.SpeciesId == Status.SpeciesId)
            return;
        world.SpawnEffect(BattleEffectSprites.Evolution, WorldX, WorldY, Direction, this);
        world.PlaySound(SoundEvolve);
        Status = form;
    }

    /// <summary>✅ Sound 6 (<c>effect_evol</c>) of every evolution.</summary>
    public const int SoundEvolve = 6;

    /// <summary>✅ <c>0x007f3df0</c> (<c>+0xad0</c>, <c>0x00ae11c0</c>): one target per new frame receives hit command 7.</summary>
    private void DispatchHits(IBattleWorld world)
    {
        if (_dispatch >= 5)
            return;
        if (FrameTick != 0)
            return;
        if (_dispatch < _targets.Count && world.Find(_targets[_dispatch].Serial) is { } target)
        {
            var hit = _targets[_dispatch];
            target.Enqueue(new BattleCommand(BattleCommand.Hit, hit.Damage, ImpactEffect, 0, (int)hit.Kind, hit.Extra));
        }
        _dispatch++;
    }

    /// <summary>✅ <c>0x0085e5b0</c>: arrival stands it (state 1); otherwise it moves the base velocity ×4 running, ×2 walking.</summary>
    private void Move()
    {
        if (Cell == Destination)
        {
            SetState(Standing);
            return;
        }
        var v = FieldDirection.BaseVelocity(Direction);
        int multiplier = State switch
        {
            Run => 4,
            Walk => 2,
            _ => 1,
        };
        WorldX += v.Dx * multiplier;
        WorldY += v.Dy * multiplier;
    }

    /// <summary>
    /// ✅ <c>0x0085dfd0</c> (player digimon only, vtable <c>0x0100733c</c>): every 30 ms while standing and the bars run
    /// (after S2C <c>0x69</c>), the gauge grows by <see cref="LocalGaugeStepPer30Ms"/> while below the maximum, then holds it.
    /// Dead, it is 0. With <c>+0xd24</c> (<paramref name="barsRunThrough"/>, Haste) it fills while acting or moving and
    /// ignores the lock. <see cref="GaugeHeld"/> (<c>+0xac4</c>) stops it, the clock still moving. On map <c>'k'</c> with buff
    /// 0x84 levels 0x15..0x18 (<see cref="IBattleWorld.SlowLocalGauge"/>) the step is divided by 4 (<c>&gt;&gt; 2</c>).
    /// </summary>
    private void UpdateLocalGauge(IBattleWorld world, ulong nowMs, bool barsUnlocked, bool barsRunThrough)
    {
        if (Side != BattleTeamSide.Player)
            return;
        if (State == Dead)
        {
            Gauge = 0;
            return;
        }
        // ✅ Moving or acting it holds (the clock is not reset, so the time catches up when it stands again).
        if ((byte)(State - 2) < 0xf && !barsRunThrough)
            return;
        if (!barsUnlocked && !barsRunThrough)
        {
            _gaugeTicking = false;
            return;
        }
        if (!_gaugeTicking)
        {
            _gaugeTicking = true;
            _lastGaugeTickMs = nowMs;
            return;
        }
        ulong ticks = nowMs >= _lastGaugeTickMs ? (nowMs - _lastGaugeTickMs) / GaugeStepIntervalMs : 0;
        int step = LocalGaugeStepPer30Ms(Status.Level, Status.Agi);
        if (world.SlowLocalGauge)
            step >>= 2;
        for (ulong i = 0; i < ticks && !GaugeHeld; i++)
            Gauge = Gauge < MaxGauge ? Gauge + step : MaxGauge;
        _lastGaugeTickMs = nowMs;
    }
}
