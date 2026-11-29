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

/// <summary>
/// Combatant visual/movement state in battle (✅ v322 <c>[digimon+0x149]</c> &amp; <c>[digimon+0x208]</c>,
/// <c>0x007f4080</c>, <c>0x00859340</c>, and <c>0x0085e4c0</c>).
/// </summary>
public enum CombatantAnimState : byte
{
    /// <summary>Standing in battle slot; uses <c>.ani</c> 17 (<c>0x11</c>) if present, else 1 (<c>0x007f4080</c> line 35).</summary>
    Idle = 0,

    /// <summary>Walking from entry spawn cell into home slot (<c>.ani</c> 4, <c>0x00ad0160</c>/<c>0x00ad0300</c>).</summary>
    WalkIn = 1,

    /// <summary>Running to target cell before melee attack (<c>.ani</c> 5, <c>0x00859340</c> line 104).</summary>
    DashToTarget = 2,

    /// <summary>Playing basic attack (<c>.ani</c> 6, <c>0x007f4080</c> line 40).</summary>
    Attacking = 3,

    /// <summary>Playing Skill 1 (<c>.ani</c> 9, <c>0x007f4080</c> line 43).</summary>
    Skill1 = 4,

    /// <summary>Playing Skill 2 (<c>.ani</c> 10, <c>0x007f4080</c> line 49).</summary>
    Skill2 = 5,

    /// <summary>Post-attack battle-idle recovery cycle before returning (<c>0x007f4080</c> lines 170-173, 210, 302).</summary>
    PostAttackPause = 6,

    /// <summary>Running back to home slot after attack (<c>.ani</c> 5, <c>0x007f4080</c> line 140).</summary>
    ReturnToSlot = 7,

    /// <summary>Playing hurt/flinch reaction (<c>.ani</c> 7, <c>0x007f4080</c> line 212; transitions to Dead if HP &lt;= 0).</summary>
    Hurt = 8,

    /// <summary>Sidestepping 1 cell on MISS (<c>.ani</c> 4, <c>0x00859340</c> lines 596-604).</summary>
    MissDodgeOut = 9,

    /// <summary>Stepping back to home slot after MISS dodge (<c>.ani</c> 4, <c>0x007f4080</c> lines 56-65).</summary>
    MissDodgeBack = 10,

    /// <summary>Knocked out (<c>.ani</c> 8, freezes on last frame, <c>0x007f4080</c> lines 241-247).</summary>
    Dead = 11,

    /// <summary>Running off the battlefield on flee (<c>.ani</c> 5, <c>0x00afaae0</c>).</summary>
    Fleeing = 12,
}

/// <summary>Damage popup style passed to <c>0x0085e380</c> / <c>0x00a11d50</c> (<c>[digimon+0x146]</c>).</summary>
public enum DamageKind : byte
{
    Hit = 1,
    Miss = 3,
    Critical = 4,
    Special = 5,
}

/// <summary>
/// Floating damage number or MISS sprite animation over a combatant (✅ v322 <c>0x0085e380</c> / <c>0x0085eb20</c> / <c>0x00a11d50</c>,
/// rendered with <c>Interface\df_normal_num.spr</c> and <c>Interface\df_normal_text.spr</c>).
/// </summary>
public sealed class DamagePopup(int damage, DamageKind kind, int worldX, int worldY, int height)
{
    /// <summary>✅ <c>0x0085eb20</c> line 33: <c>[digimon+0x144]</c> ticks from 0 to 0x30 (48 steps = 1.6 s at 30 Hz).</summary>
    public const int TotalSteps = 0x30;

    public int Damage { get; } = damage;
    public DamageKind Kind { get; } = kind;
    public int WorldX { get; } = worldX;
    public int WorldY { get; } = worldY;
    public int Height { get; } = height;
    public int ElapsedSteps { get; private set; }
    public bool Finished => ElapsedSteps >= TotalSteps;

    public void Step() => ElapsedSteps++;
}

/// <summary>Pending skill VFX scheduled to spawn on the digimon's cast frame (✅ <c>0x00856433</c>).</summary>
public sealed record PendingSkillEffect(
    string SpritePath,
    BattleEffectSpace Space,
    int SpawnFrame,
    int WorldX,
    int WorldY,
    bool UseActorPosition);

/// <summary>
/// One digimon participating in a battle (Team A or Team B). Mirrors its <see cref="DigimonStatus"/>, screen/world
/// coordinates, local action bar fill (✅ v322 <c>0x0085dfd0</c> / <c>0x0085e0b8</c>), reserved action, and
/// 1:1 animation/movement state machine (✅ <c>0x007f4080</c>, <c>0x0085e5b0</c>, <c>0x00859340</c>, <c>0x0085e4c0</c>).
/// </summary>
public sealed class BattleCombatant
{
    // ✅ Exact .ani animation IDs verified from 0x007f4080 and 0x0085e4c0
    public const int AnimStanding = 1;
    public const int AnimWalk = 4;
    public const int AnimRun = 5;
    public const int AnimAttack = 6;
    public const int AnimHurt = 7;
    public const int AnimDead = 8;
    public const int AnimSkill1 = 9;
    public const int AnimSkill2 = 10;
    public const int AnimBattleIdle = 0x11;

    /// <summary>✅ <c>0x0085dfd0</c>: full action gauge value is 500; local step interval is 30 ms; max step per 30 ms is 50.</summary>
    public const int DefaultMaxGauge = 500;
    public const int GaugeStepIntervalMs = 30;
    public const int MaxGaugeStep = 50;

    /// <summary>
    /// ✅ Exact battle movement multipliers from <c>0x0085e5b0</c> (<c>*(char*)(digimon+4) == 0</c> in battle):
    /// base velocity is <see cref="FieldDirection.BaseVelocity"/> (<c>±4, ±2</c>);
    /// Walk (4) multiplies by 2 (<c>±8, ±4</c> = 8 steps/cell); Run (5) multiplies by 4 (<c>±16, ±8</c> = 4 steps/cell).
    /// </summary>
    public const int BattleWalkMultiplier = 2;
    public const int BattleRunMultiplier = 4;

    /// <summary>Fallback step durations when running headless without loaded <c>.ani</c> frame counts.</summary>
    private const int FallbackAttackSteps = 24;
    private const int FallbackPauseSteps = 12;
    private const int FallbackHurtSteps = 14;

    public BattleCombatant(DigimonStatus status, BattleTeamSide side, int slot, bool walkIn)
    {
        Status = status;
        Side = side;
        Slot = slot;
        HomeCell = BattleSlotLayout.SlotCell(side, slot);
        Direction = BattleSlotLayout.SlotDirection(side);

        var startCell = walkIn ? BattleSlotLayout.EntryStartCell(side, slot) : HomeCell;
        Cell = startCell.NotNegative();
        Destination = HomeCell;
        WorldX = Cell.CenterX;
        WorldY = Cell.CenterY;

        if (status.Hp <= 0)
            AnimState = CombatantAnimState.Dead;
        else if (walkIn)
            AnimState = CombatantAnimState.WalkIn;
        else
            AnimState = CombatantAnimState.Idle;
    }

    public DigimonStatus Status { get; private set; }
    public Serial Serial => Status.Serial;
    public BattleTeamSide Side { get; }
    public int Slot { get; }
    public Cell HomeCell { get; }
    public Cell Cell { get; private set; }
    public Cell Destination { get; private set; }
    public Direction Direction { get; set; }

    public int WorldX { get; private set; }
    public int WorldY { get; private set; }
    public int TargetWorldX => Destination.CenterX;
    public int TargetWorldY => Destination.CenterY;

    public CombatantAnimState AnimState { get; private set; }
    public int AnimStep { get; private set; }

    /// <summary>Initial frame offset for <see cref="CombatantAnimState.PostAttackPause"/> (✅ <c>0x007f4080</c>: 6 for basic attack, 3 for skills).</summary>
    public int PostAttackStartOffset { get; private set; }

    private CombatantAnimState _queuedAttackState = CombatantAnimState.Attacking;
    private bool _needsReturnAfterAttack;
    private bool _impactFired;
    private bool _notifyActionDoneOnIdle;

    /// <summary>Current visual action gauge (<c>+0xac0</c>, 0..<see cref="MaxGauge"/>), filled exclusively at 30 ms intervals (✅ <c>0x0085dfd0</c>).</summary>
    public int Gauge { get; private set; }

    /// <summary>Last server-reported action gauge from S2C <c>0x6B</c> (<c>+0x8bc</c>, ✅ <c>0x00afc930</c>); never overwrites visual <see cref="Gauge"/>.</summary>
    public int ServerGauge { get; private set; }
    public int MaxGauge => Status.MaxActionGauge > 0 ? Status.MaxActionGauge : DefaultMaxGauge;

    /// <summary>Selected attack mode (<c>+0x1b1</c>: 1 = Attack, 2 = Skill 1, 3 = Skill 2).</summary>
    public BattleAttackMode AttackMode { get; set; } = BattleAttackMode.Attack;

    /// <summary>Currently reserved action confirmed by S2C <c>0x35</c>.</summary>
    public BattleActionIcon ReservedIcon { get; private set; } = BattleActionIcon.None;
    public Serial ReservedTarget { get; private set; }

    public bool IsAlive => Status.Hp > 0 && AnimState != CombatantAnimState.Dead && !HasFled;
    public bool HasFled { get; private set; }
    public bool IsAttackAnim => AnimState is CombatantAnimState.Attacking or CombatantAnimState.Skill1 or CombatantAnimState.Skill2;
    public bool IsOneShotAnim => IsAttackAnim || AnimState is CombatantAnimState.Hurt or CombatantAnimState.PostAttackPause;
    public bool IsActingOrReacting => AnimState is CombatantAnimState.DashToTarget or CombatantAnimState.Attacking
        or CombatantAnimState.Skill1 or CombatantAnimState.Skill2 or CombatantAnimState.PostAttackPause
        or CombatantAnimState.ReturnToSlot or CombatantAnimState.Hurt
        or CombatantAnimState.MissDodgeOut or CombatantAnimState.MissDodgeBack;

    /// <summary>True on the step when this attacker reached its impact frame (<c>0x007f55d0</c>) and pending hits should fire.</summary>
    public bool PendingImpactReady { get; private set; }

    /// <summary>Pending skill sprite effect waiting for the skill animation's cast frame (✅ <c>0x00856433</c>: frame 8 for Patamon Air Shot).</summary>
    public PendingSkillEffect? PendingSkillEffect { get; private set; }

    public void QueueSkillEffect(string spritePath, BattleEffectSpace space, int spawnFrame, int worldX, int worldY, bool useActorPosition = false)
        => PendingSkillEffect = new PendingSkillEffect(spritePath, space, spawnFrame, worldX, worldY, useActorPosition);

    public void ClearPendingSkillEffect() => PendingSkillEffect = null;

    /// <summary>True on the step when this attacker finished returning to its slot and <c>C2S 0x69</c> should be sent (✅ <c>0x007f4080</c> line 160).</summary>
    public bool ActionCompleted { get; private set; }

    private ulong _lastGaugeTickMs;
    private bool _gaugeTickInitialized;

    /// <summary>
    /// ✅ Exact local action gauge step per 30 ms from <c>DigimonRPG.bin @ 0x0085e0b8</c>:
    /// <c>floor(min(50, (4 - 2.5 / Level) * 4 + Agi / 25))</c>.
    /// </summary>
    public static int LocalGaugeStepPer30Ms(int level, int agi)
    {
        int clampedLevel = Math.Max(1, level);
        double value = (4.0 - 2.5 / clampedLevel) * 4.0 + agi / 25.0;
        int step = (int)Math.Floor(Math.Min(MaxGaugeStep, value));
        return Math.Max(1, step);
    }

    /// <summary>✅ <c>0x007f4080</c>, <c>0x00ad0160</c>, <c>0x00ad0300</c> &amp; <c>0x00859340</c>: returns the exact <c>.ani</c> animation ID for <paramref name="state"/>.</summary>
    public static int AnimationIdFor(CombatantAnimState state, bool hasBattleIdle) => state switch
    {
        CombatantAnimState.Idle or CombatantAnimState.PostAttackPause => hasBattleIdle ? AnimBattleIdle : AnimStanding,
        CombatantAnimState.MissDodgeOut or CombatantAnimState.MissDodgeBack => AnimWalk,
        CombatantAnimState.WalkIn or CombatantAnimState.DashToTarget or CombatantAnimState.ReturnToSlot or CombatantAnimState.Fleeing => AnimRun,
        CombatantAnimState.Attacking => AnimAttack,
        CombatantAnimState.Skill1 => AnimSkill1,
        CombatantAnimState.Skill2 => AnimSkill2,
        CombatantAnimState.Hurt => AnimHurt,
        CombatantAnimState.Dead => AnimDead,
        _ => AnimStanding,
    };

    /// <summary>Advances local action bar fill at 30 ms intervals for player digimons only (✅ <c>0x0085dfd0</c>; enemies render server <c>+0x8bc</c> via <c>0x00a0ff79</c>).</summary>
    public void UpdateLocalGauge(ulong nowMs, bool barsUnlocked)
    {
        if (Side != BattleTeamSide.Player || !IsAlive || !barsUnlocked || AnimState != CombatantAnimState.Idle)
        {
            _gaugeTickInitialized = false;
            return;
        }
        if (!_gaugeTickInitialized)
        {
            _lastGaugeTickMs = nowMs;
            _gaugeTickInitialized = true;
            return;
        }
        if (nowMs < _lastGaugeTickMs)
        {
            _lastGaugeTickMs = nowMs;
            return;
        }
        ulong ticks = (nowMs - _lastGaugeTickMs) / GaugeStepIntervalMs;
        if (ticks == 0)
            return;

        // ✅ 0x0085dfd0 (0x0085e07c..0x0085e0ff): both teams advance visual +0xac0 with the same formula every 30 ms
        int step = LocalGaugeStepPer30Ms(Status.Level, Status.Agi);
        int max = MaxGauge;
        Gauge = (int)Math.Min(max, Gauge + (long)ticks * step);
        _lastGaugeTickMs += ticks * GaugeStepIntervalMs;
    }

    /// <summary>Records authoritative gauge from S2C <c>0x6B</c> into <see cref="ServerGauge"/> without disturbing visual <see cref="Gauge"/> (✅ <c>0x00afc930</c>).</summary>
    public void SyncGauge(int gauge) => ServerGauge = Math.Clamp(gauge, 0, MaxGauge);

    public void ResetGauge()
    {
        Gauge = 0;
        ServerGauge = 0;
        _gaugeTickInitialized = false;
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

    /// <summary>Updates HP/VP/EVP/Gauge from an S2C <c>0x67</c> entry.</summary>
    /// <param name="allowDeathTransition">
    /// False when the target is about to play <see cref="StartHurt"/> first (✅ <c>0x007f4080</c> lines 212-220:
    /// a lethal hit plays Hurt <c>.ani</c> 7 to completion, then transitions to Dead <c>.ani</c> 8).
    /// </param>
    public void ApplyActionEntry(BattleActionEntry entry, bool allowDeathTransition = true)
    {
        Status = Status with
        {
            Hp = Math.Max(0, entry.Hp),
            Vp = Math.Max(0, entry.Vp),
            Evp = Math.Max(0, entry.Evp),
        };
        SyncGauge(entry.Gauge);
        if (Status.Hp <= 0)
        {
            ClearReservedAction();
            ResetGauge();
            if (allowDeathTransition)
            {
                AnimState = CombatantAnimState.Dead;
                AnimStep = 0;
            }
        }
    }

    /// <summary>Replaces full <see cref="DigimonStatus"/> (on level-up <c>0x70</c>, evolution <c>0x80</c>/<c>0x81</c>, or end <c>0x84</c>).</summary>
    public void UpdateStatus(DigimonStatus status)
    {
        Status = status;
        if (status.Hp <= 0)
        {
            AnimState = CombatantAnimState.Dead;
            AnimStep = 0;
            ClearReservedAction();
        }
        else if (AnimState == CombatantAnimState.Dead)
        {
            AnimState = CombatantAnimState.Idle;
            AnimStep = 0;
        }
    }

    /// <summary>Starts a melee run (<c>.ani</c> 5) to the cell in front of the target followed by <paramref name="attackState"/> (✅ <c>0x00859340</c> line 104).</summary>
    public void StartMeleeAttack(Cell targetFrontCell, CombatantAnimState attackState = CombatantAnimState.Attacking)
    {
        Destination = targetFrontCell.NotNegative();
        _queuedAttackState = attackState;
        _needsReturnAfterAttack = true;
        _impactFired = false;
        _notifyActionDoneOnIdle = true;
        PendingImpactReady = false;
        ActionCompleted = false;
        Direction = FieldDirection.FromTo(Cell, Destination) ?? BattleSlotLayout.SlotDirection(Side);
        AnimState = Cell == Destination ? attackState : CombatantAnimState.DashToTarget;
        AnimStep = 0;
    }

    /// <summary>Starts an in-place attack/skill animation (<c>.ani</c> 6, 9, or 10) without dashing.</summary>
    public void StartRangedAttack(CombatantAnimState attackState)
    {
        _queuedAttackState = attackState;
        _needsReturnAfterAttack = false;
        _impactFired = false;
        _notifyActionDoneOnIdle = true;
        PendingImpactReady = false;
        ActionCompleted = false;
        Direction = BattleSlotLayout.SlotDirection(Side);
        AnimState = attackState;
        AnimStep = 0;
    }

    /// <summary>Starts hurt/flinch (<c>.ani</c> 7) unless already dead (✅ <c>0x0085e4c0</c> line 14).</summary>
    public void StartHurt()
    {
        if (AnimState == CombatantAnimState.Dead)
            return;
        AnimState = CombatantAnimState.Hurt;
        AnimStep = 0;
    }

    /// <summary>✅ <c>0x00859340</c> lines 595-615 &amp; <c>0x007f4080</c> lines 56-65: sidesteps 1 cell on MISS then walks back.</summary>
    public void StartMissDodge()
    {
        if (AnimState == CombatantAnimState.Dead)
            return;
        Destination = new Cell(Math.Max(0, HomeCell.X - 1), HomeCell.Y + 1);
        AnimState = CombatantAnimState.MissDodgeOut;
        AnimStep = 0;
    }

    public void StartFlee()
    {
        HasFled = true;
        ClearReservedAction();
        ResetGauge();
        Destination = BattleSlotLayout.FleeTargetCell(Side, HomeCell).NotNegative();
        Direction = Side == BattleTeamSide.Player ? Direction.SouthEast : Direction.NorthWest;
        AnimState = CombatantAnimState.Fleeing;
        AnimStep = 0;
    }

    public bool ConsumePendingImpact()
    {
        if (!PendingImpactReady)
            return false;
        PendingImpactReady = false;
        return true;
    }

    public bool ConsumeActionCompleted()
    {
        if (!ActionCompleted)
            return false;
        ActionCompleted = false;
        return true;
    }

    /// <summary>Called by <see cref="BattleView"/> on the exact impact frame (<c>0x007f55d0</c> line 28: offset 7).</summary>
    public void NotifyAttackImpact()
    {
        if (IsAttackAnim && !_impactFired)
        {
            _impactFired = true;
            PendingImpactReady = true;
        }
    }

    /// <summary>Called by <see cref="BattleView"/> when a one-shot <c>.ani</c> finishes its last frame (✅ <c>0x007f4080</c> line 169).</summary>
    public void NotifyOneShotComplete()
    {
        if (IsAttackAnim)
        {
            if (!_impactFired)
            {
                _impactFired = true;
                PendingImpactReady = true;
            }
            if (Status.Hp <= 0)
            {
                AnimState = CombatantAnimState.Dead;
                AnimStep = 0;
                FinishActionIfPending();
            }
            else
            {
                // ✅ 0x007f4080 lines 170-173, 210, 302: enter BattleIdle recovery (offset 6 for Attack, 3 for Skill) before returning
                PostAttackStartOffset = AnimState == CombatantAnimState.Attacking ? 6 : 3;
                AnimState = CombatantAnimState.PostAttackPause;
                AnimStep = 0;
            }
        }
        else if (AnimState == CombatantAnimState.PostAttackPause)
        {
            if (_needsReturnAfterAttack)
            {
                StartReturnToSlot();
            }
            else
            {
                AnimState = CombatantAnimState.Idle;
                AnimStep = 0;
                Direction = BattleSlotLayout.SlotDirection(Side);
                FinishActionIfPending();
            }
        }
        else if (AnimState == CombatantAnimState.Hurt)
        {
            // ✅ 0x007f4080 lines 212-220: after Hurt finishes, transition to Dead if HP <= 0, else Idle
            AnimState = Status.Hp <= 0 ? CombatantAnimState.Dead : CombatantAnimState.Idle;
            AnimStep = 0;
        }
    }

    /// <summary>Advances one 30 Hz logic step using exact integer cell physics (✅ <c>0x007f4b10</c> + <c>0x0085e5b0</c>).</summary>
    /// <param name="drivenByAnimator">True when <see cref="BattleView"/> is driving one-shot <c>.ani</c> completion.</param>
    public void Step(bool drivenByAnimator = false)
    {
        AnimStep++;
        switch (AnimState)
        {
            case CombatantAnimState.WalkIn:
                // ✅ 0x00ad0160 line 52 & 0x00ad0300 line 110: both teams enter running (.ani 5, ×4)
                if (StepCells(BattleRunMultiplier))
                {
                    Direction = BattleSlotLayout.SlotDirection(Side);
                    AnimState = Status.Hp <= 0 ? CombatantAnimState.Dead : CombatantAnimState.Idle;
                    AnimStep = 0;
                }
                break;

            case CombatantAnimState.DashToTarget:
                if (StepCells(BattleRunMultiplier))
                {
                    Direction = BattleSlotLayout.SlotDirection(Side);
                    AnimState = _queuedAttackState;
                    AnimStep = 0;
                }
                break;

            case CombatantAnimState.Attacking:
            case CombatantAnimState.Skill1:
            case CombatantAnimState.Skill2:
                if (!drivenByAnimator && AnimStep >= FallbackAttackSteps)
                    NotifyOneShotComplete();
                break;

            case CombatantAnimState.PostAttackPause:
                if (!drivenByAnimator && AnimStep >= FallbackPauseSteps)
                    NotifyOneShotComplete();
                break;

            case CombatantAnimState.ReturnToSlot:
                if (StepCells(BattleRunMultiplier))
                {
                    Direction = BattleSlotLayout.SlotDirection(Side);
                    AnimState = Status.Hp <= 0 ? CombatantAnimState.Dead : CombatantAnimState.Idle;
                    AnimStep = 0;
                    FinishActionIfPending();
                }
                break;

            case CombatantAnimState.Hurt:
                if (!drivenByAnimator && AnimStep >= FallbackHurtSteps)
                    NotifyOneShotComplete();
                break;

            case CombatantAnimState.MissDodgeOut:
                if (StepCells(BattleWalkMultiplier))
                {
                    Destination = HomeCell;
                    AnimState = CombatantAnimState.MissDodgeBack;
                    AnimStep = 0;
                }
                break;

            case CombatantAnimState.MissDodgeBack:
                if (StepCells(BattleWalkMultiplier))
                {
                    Direction = BattleSlotLayout.SlotDirection(Side);
                    AnimState = Status.Hp <= 0 ? CombatantAnimState.Dead : CombatantAnimState.Idle;
                    AnimStep = 0;
                }
                break;

            case CombatantAnimState.Fleeing:
                StepCells(BattleRunMultiplier);
                break;
        }
    }

    public int NameHeight => SpeciesTables.NameHeight(Status.SpeciesId, Status.Stage);

    private void StartReturnToSlot()
    {
        Destination = HomeCell;
        Direction = FieldDirection.FromTo(Cell, Destination) ?? BattleSlotLayout.SlotDirection(Side);
        AnimState = CombatantAnimState.ReturnToSlot;
        AnimStep = 0;
    }

    private void FinishActionIfPending()
    {
        if (_notifyActionDoneOnIdle)
        {
            _notifyActionDoneOnIdle = false;
            ActionCompleted = true;
        }
    }

    /// <summary>✅ <c>0x007f4b10</c> + <c>0x0085e5b0</c> + <c>0x0085e940</c>: integer cell-by-cell movement landing on cell centres.</summary>
    private bool StepCells(int multiplier)
    {
        bool atCenter = WorldX % Shared.Formats.Map.MapFile.CellWidth == Shared.Formats.Map.MapFile.CellWidth / 2
            && WorldY % Shared.Formats.Map.MapFile.CellHeight == Shared.Formats.Map.MapFile.CellHeight / 2;

        if (atCenter)
        {
            Cell = Cell.AtPixel(WorldX, WorldY);
            if (Cell == Destination)
                return true;
            var nextDir = FieldDirection.FromTo(Cell, Destination);
            if (nextDir is null)
                return true;
            Direction = nextDir.Value;
        }

        var v = FieldDirection.BaseVelocity(Direction);
        WorldX += v.Dx * multiplier;
        WorldY += v.Dy * multiplier;

        if (WorldX % Shared.Formats.Map.MapFile.CellWidth == Shared.Formats.Map.MapFile.CellWidth / 2
            && WorldY % Shared.Formats.Map.MapFile.CellHeight == Shared.Formats.Map.MapFile.CellHeight / 2)
        {
            Cell = Cell.AtPixel(WorldX, WorldY);
            if (Cell == Destination)
                return true;
        }
        return false;
    }
}
