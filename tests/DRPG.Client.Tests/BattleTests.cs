using DRPG.Client.Features.Battle;
using DRPG.Client.Features.Chat;
using DRPG.Client.Net;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

public sealed class BattleTests
{
    private static readonly Serial BattleSer = new(1, 2);
    private static readonly Serial PlayerSer = new(10, 20);
    private static readonly Serial StandbySer = new(11, 21);
    private static readonly Serial EnemySer = new(50, 60);
    private static readonly Serial TamerSer = new(90, 91);

    private static DigimonStatus MakeDigimon(
        Serial serial, string name, ushort species, ushort level, byte stage,
        int hp, int maxHp, int vp = 100, int agi = 25,
        DigimonSkill skill1 = default, DigimonSkill skill2 = default) => new(
            Uid: 100, Serial: serial, SpeciesId: species, UnlockedStage: stage, Name: name, Level: level,
            Str: 30, Agi: agi, Con: 20, Int: 15, Stage: stage, Attribute: 1, ElementMask: 1,
            Hp: hp, Vp: vp, Evp: 0, Atk: 150, Def: 80, Br: 200, Unknown216: 0x80000000,
            Exp: 0, MaxActionGauge: 500, MaxHp: maxHp, MaxVp: 150, MaxEvp: 100, Unknown252: 100000,
            ExpToNextLevel: 500, TotalWins: 0, TotalBattles: 0, AbilityPoints: 0, SkillPoints: 0,
            Skill1: skill1, Skill2: skill2, GaugePerStep: 100, Owner: 0, Unknown312: 0,
            TitleId: 0, TitleActive: 0, TitleStr: 0, TitleAgi: 0, TitleCon: 0, TitleInt: 0);

    private static WorldSession DummySession() =>
        new(ClientSettings.Local, new GameCommandLine("test", "0123456789abcdef0123456789abcdef01234567"), _ => { });

    [Fact]
    public void BattleSlotLayout_matches_v322_0x00abc1f0_coordinates_and_directions()
    {
        Assert.Equal(new Cell(7, 12), BattleSlotLayout.SlotCell(BattleTeamSide.Enemy, 0));
        Assert.Equal(new Cell(5, 14), BattleSlotLayout.SlotCell(BattleTeamSide.Enemy, 1));
        Assert.Equal(new Cell(9, 10), BattleSlotLayout.SlotCell(BattleTeamSide.Enemy, 2));
        Assert.Equal(new Cell(7, 10), BattleSlotLayout.SlotCell(BattleTeamSide.Enemy, 3));
        Assert.Equal(new Cell(5, 12), BattleSlotLayout.SlotCell(BattleTeamSide.Enemy, 4));
        Assert.Equal(Direction.SouthEast, BattleSlotLayout.SlotDirection(BattleTeamSide.Enemy));

        Assert.Equal(new Cell(12, 18), BattleSlotLayout.SlotCell(BattleTeamSide.Player, 0));
        Assert.Equal(new Cell(14, 16), BattleSlotLayout.SlotCell(BattleTeamSide.Player, 1));
        Assert.Equal(new Cell(10, 20), BattleSlotLayout.SlotCell(BattleTeamSide.Player, 2));
        Assert.Equal(new Cell(12, 20), BattleSlotLayout.SlotCell(BattleTeamSide.Player, 3));
        Assert.Equal(new Cell(14, 18), BattleSlotLayout.SlotCell(BattleTeamSide.Player, 4));
        Assert.Equal(Direction.NorthWest, BattleSlotLayout.SlotDirection(BattleTeamSide.Player));

        // Walk-in entry offsets (±4, ±4) and flee offsets (+6/-5)
        Assert.Equal(new Cell(3, 8), BattleSlotLayout.EntryStartCell(BattleTeamSide.Enemy, 0));
        Assert.Equal(new Cell(16, 22), BattleSlotLayout.EntryStartCell(BattleTeamSide.Player, 0));
        Assert.Equal(new Cell(18, 24), BattleSlotLayout.FleeTargetCell(BattleTeamSide.Player, new Cell(12, 18)));
        Assert.Equal(new Cell(2, 7), BattleSlotLayout.FleeTargetCell(BattleTeamSide.Enemy, new Cell(7, 12)));
    }

    [Theory]
    [InlineData(1, 10, 6)]      // floor((4 - 2.5)*4 + 0.4) = 6
    [InlineData(2, 12, 11)]     // floor((4 - 1.25)*4 + 0.48) = 11
    [InlineData(10, 32, 16)]    // floor((4 - 0.25)*4 + 1.28) = 16
    [InlineData(20, 76, 18)]    // floor((4 - 0.125)*4 + 3.04) = 18
    [InlineData(160, 95, 19)]   // floor((4 - 0.015625)*4 + 3.8) = 19
    [InlineData(160, 2000, 50)] // clamped at 50
    public void LocalGaugeStepPer30Ms_matches_v322_0x0085e0b8_formula(int level, int agi, int expected) =>
        Assert.Equal(expected, BattleCombatant.LocalGaugeStepPer30Ms(level, agi));

    /// <summary>Every animation has <paramref name="frames"/> frames that last <paramref name="delay"/> + 1 steps; effects have <paramref name="effectFrames"/>.</summary>
    private sealed class FakeAnimations(int frames = 10, int delay = 0, int effectFrames = 8, bool battleIdle = true) : IBattleAnimations
    {
        public int FrameCount(ushort species, int animation, Direction direction) =>
            animation == BattleCombatant.BattleIdle && !battleIdle ? 0 : frames;

        public int FrameDelay(ushort species, int animation, Direction direction, int offset) => delay;

        public int EffectFrameCount(string spritePath) => effectFrames;
    }

    private static BattleState NewState(IBattleAnimations? animations = null, DRPG.Client.Startup.DigimonSkillTable? skills = null) =>
        new(animations ?? new FakeAnimations(), skills ?? DRPG.Client.Startup.DigimonSkillTable.Empty);

    private static int StepUntil(BattleState state, Func<bool> done, int max = 2000)
    {
        for (int i = 0; i < max; i++)
        {
            if (done())
                return i;
            state.Step((ulong)(i * 33));
        }
        throw new Xunit.Sdk.XunitException("condition not reached");
    }

    private static (BattleState State, BattleHandlers Handlers) StartPve(DigimonStatus player, DigimonStatus enemy,
        IBattleAnimations? animations = null, DRPG.Client.Startup.DigimonSkillTable? skills = null)
    {
        var session = DummySession();
        var state = NewState(animations, skills);
        var handlers = new BattleHandlers(session, state, new BattleActions(session, state), null, null, skills);
        handlers.Handle(new BattleStartResPacket(BattleSer, 1, 2));
        handlers.Handle(new BattleCreateS2CPacket([enemy], [player]));
        state.AcknowledgeBattleMapLoaded();
        state.AcknowledgeReadySent();
        // ✅ 0x00ad0160 / 0x00ad0300: both teams run in from ±4 cells and stand in their slots
        StepUntil(state, () => state.TeamA[0].Cell == state.TeamA[0].HomeCell && state.TeamA[0].IsStanding
            && state.TeamB[0].Cell == state.TeamB[0].HomeCell && state.TeamB[0].IsStanding);
        return (state, handlers);
    }

    private static CharacterDataPacket WithTail(Func<ItemData[], ItemData[]> setup)
    {
        var tail = Enumerable.Repeat(ItemData.Empty, CharacterDataPacket.TailOffsets.Length).ToArray();
        return new CharacterDataPacket(1, PlayerSer, "Tamer", 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            Enumerable.Repeat(ItemData.Empty, 6).ToArray(), Enumerable.Repeat(CardData.Empty, 6).ToArray(), [], 0, 0,
            setup(tail), 0, 0, 0);
    }

    private static ItemData Item(uint id, params ItemEffect[] effects) =>
        ItemData.Empty with { Uid = id, ItemId = id, Effects = effects };

    [Fact]
    public void Card_slash_count_follows_the_digivice_spirits_and_dark_card()
    {
        // ✅ 0x00afb2a0: no Digivice → 20; its first effect's value; code 0x26c → 33; code 0x31 of Spirits and Dark Card add
        Assert.Equal(20, CardSlashCount.Of(WithTail(t => t)));
        Assert.Equal(23, CardSlashCount.Of(WithTail(t => { t[1] = Item(442, new ItemEffect(23, 0x31, 23)); return t; })));
        Assert.Equal(33, CardSlashCount.Of(WithTail(t => { t[1] = Item(500, new ItemEffect(1, 0x26c, 5)); return t; })));
        Assert.Equal(23 + 6 + 12 + 3, CardSlashCount.Of(WithTail(t =>
        {
            t[1] = Item(442, new ItemEffect(23, 0x31, 23));
            t[14] = Item(24507, new ItemEffect(1, 1, 5), new ItemEffect(6, 0x31, 6));
            t[16] = Item(24547, new ItemEffect(12, 0x31, 12));
            t[13] = Item(900, new ItemEffect(3, 0x31, 3), new ItemEffect(4, 0x31, 4));   // only the first 0x31 of the Dark Card
            return t;
        })));
    }

    [Fact]
    public void Chosen_evolution_0x81_applies_at_once_and_sends_0x69()
    {
        var (state, handlers) = StartPve(MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300), MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100));
        var me = state.TeamA[0];
        Assert.False(state.NeedsReadyPacket);
        handlers.Handle(new BattleEvolveS2CPacket(MakeDigimon(PlayerSer, "Greymon", 20, 12, 3, 500, 500)));
        // ✅ 0x00af9e30: block, +0x149 = 1, local gauge 0, effect 1, sound 6, C2S 0x69
        Assert.Equal(20, me.Status.SpeciesId);
        Assert.Equal(BattleCombatant.Standing, me.State);
        Assert.Equal(0, me.Gauge);
        Assert.True(state.NeedsReadyPacket);
        Assert.Null(me.PendingForm);
    }

    [Fact]
    public void Level_evolution_0x80_waits_until_the_digimon_stands_and_sends_no_0x69()
    {
        var (state, handlers) = StartPve(MakeDigimon(PlayerSer, "Agumon", 10, 20, 2, 300, 300), MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100));
        var me = state.TeamA[0];
        handlers.Handle(new DigimonEvolvedS2CPacket(MakeDigimon(PlayerSer, "Greymon", 20, 21, 3, 500, 500)));
        // ✅ 0x00afa0b0: kept in +0x530 with +0x528 = 2; nothing shown, no C2S 0x69
        Assert.Equal(10, me.Status.SpeciesId);
        Assert.Equal(BattleCombatant.FormEvolved, me.PendingFormKind);
        Assert.False(state.NeedsReadyPacket);
        while (state.TryDequeueChat(out _)) { }

        // ✅ 0x007f4080 lines 344-354 → 0x007f3980: standing with no step, the form is applied with "%s Evolution Succeeded"
        StepUntil(state, () => me.PendingForm is null);
        Assert.Equal(20, me.Status.SpeciesId);
        var lines = new List<BattleState.BattleChatMessage>();
        while (state.TryDequeueChat(out var line)) lines.Add(line);
        Assert.Contains(new BattleState.BattleChatMessage("Greymon Evolution Succeeded", 0xff, 0x9f, 0xec), lines);
    }

    [Theory]
    [InlineData(10, false)]   // same species: the block is not applied (0x007f3a60)
    [InlineData(20, true)]    // back to the base form: effect 1, sound 6 and the block
    public void End_status_0x84_is_kept_and_only_a_new_species_is_applied(ushort endSpecies, bool applied)
    {
        var (state, handlers) = StartPve(MakeDigimon(PlayerSer, "Agumon", 10, 20, 2, 300, 300), MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100));
        var me = state.TeamA[0];
        handlers.Handle(new BattleDigimonStatusS2CPacket(MakeDigimon(PlayerSer, "Other", endSpecies, 20, 2, 123, 300)));
        Assert.Equal(BattleCombatant.FormEndStatus, me.PendingFormKind);
        StepUntil(state, () => me.PendingForm is null);
        Assert.Equal(applied ? endSpecies : (ushort)10, me.Status.SpeciesId);
        Assert.Equal(applied ? 123 : 300, me.Status.Hp);
    }

    [Fact]
    public void Combatants_enter_running_from_four_cells_away_and_stand_facing_their_side()
    {
        var state = NewState();
        state.StartBattle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]), PlayerSer);
        var player = state.TeamA[0];
        Assert.Equal(new Cell(16, 22), player.Cell);
        Assert.Equal(BattleCombatant.Run, player.State);
        StepUntil(state, () => player.Cell == player.HomeCell && player.IsStanding);
        Assert.Equal(Direction.NorthWest, player.Direction);
        StepUntil(state, () => player.State == BattleCombatant.BattleIdle, 5);
        Assert.Equal(PlayerSer, state.ActiveDigimon?.Serial);
    }

    private static DRPG.Client.World.FieldPathfinder BattleRoute(Func<int, int, bool> blocked)
    {
        var rows = Enumerable.Range(0, 30)
            .Select(y => new string(Enumerable.Range(0, 30).Select(x => blocked(x, y) ? '#' : '.').ToArray())).ToArray();
        return new DRPG.Client.World.FieldPathfinder(new DRPG.Client.World.FieldCollision(FieldFixture.Grid(rows)));
    }

    [Fact]
    public void Running_goes_around_blocked_cells_of_the_battle_map()
    {
        var state = NewState();
        // ✅ 0x0085dda0 → 0x00b43200: a wall on the straight diagonal from (16, 22) to the home cell (12, 18)
        state.Route = BattleRoute((x, y) => x == y - 6 && x is >= 13 and <= 15);
        state.StartBattle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]), PlayerSer);
        var player = state.TeamA[0];
        var visited = new HashSet<Cell>();
        StepUntil(state, () =>
        {
            visited.Add(player.Cell);
            return player.Cell == player.HomeCell && player.IsStanding;
        });
        Assert.DoesNotContain(visited, c => c.X == c.Y - 6 && c.X is >= 13 and <= 15);
    }

    [Fact]
    public void A_destination_with_no_route_stops_the_digimon_where_it_is()
    {
        var state = NewState();
        // the home cell (12, 18) walled in: the A* finds no first step, the destination becomes the current cell
        state.Route = BattleRoute((x, y) => Math.Max(Math.Abs(x - 12), Math.Abs(y - 18)) == 1);
        state.StartBattle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]), PlayerSer);
        var player = state.TeamA[0];
        StepUntil(state, () => player.IsStanding);
        Assert.Equal(new Cell(16, 22), player.Cell);
        Assert.Equal(player.Cell, player.Destination);
    }

    [Fact]
    public void Basic_attack_runs_to_target_slot_plus_one_impacts_on_frame_7_and_sends_0x69_back_home()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        var actor = state.TeamA[0];
        var target = state.TeamB[0];

        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.Equal(actor, state.LastActor);
        Assert.Single(actor.Targets);
        Assert.Equal(40, actor.Targets[0].Damage);

        // ✅ 0x00859340 case 6: the command runs at the next cell centre: run to (7 + 1, 12 + 1)
        state.Step(0);
        Assert.Equal(BattleCombatant.Run, actor.State);
        Assert.Equal(new Cell(8, 13), actor.Destination);

        StepUntil(state, () => actor.State == BattleCombatant.Attacking);
        Assert.Equal(new Cell(8, 13), actor.Cell);
        // ✅ The impact fires in the tick that sees frame 7; the frame then advances in the same step (0x00afe1c0)
        StepUntil(state, () => actor.ActionStep == BattleCombatant.StepImpact);
        Assert.Equal(8, actor.FrameOffset);
        Assert.Equal(100, target.Status.Hp);

        // ✅ The hit command reaches the target: popup, effect_damage_1, HP − 40, Hurt
        StepUntil(state, () => target.State == BattleCombatant.Hurt);
        Assert.Equal(60, target.Status.Hp);
        Assert.Equal(40, target.Popup?.Value);
        Assert.Equal(DamageKind.Hit, target.Popup?.Kind);
        Assert.Contains(state.Effects, e => e.SpritePath == "Effect\\effect_damage_1.spr");

        // ✅ 0x007f4080: after the attack it stands from frame 6, then runs home and sends C2S 0x69 once there
        StepUntil(state, () => actor.State != BattleCombatant.Attacking);
        Assert.Equal(BattleCombatant.BattleIdle, actor.State);
        Assert.Equal(6 + 1, actor.FrameOffset);
        Assert.False(state.NeedsReadyPacket);
        StepUntil(state, () => state.NeedsReadyPacket);
        Assert.Equal(actor.HomeCell, actor.Cell);
        Assert.Equal(BattleCombatant.StepNone, actor.ActionStep);
    }

    [Fact]
    public void Lethal_hit_plays_hurt_then_dead_and_victory_waits_for_the_mark()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: 10, effectFrames: 16));
        var target = state.TeamB[0];

        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 0, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.True(target.LethalHitPending);

        StepUntil(state, () => target.State == BattleCombatant.Hurt);
        StepUntil(state, () => target.State != BattleCombatant.Hurt);
        Assert.True(target.IsDead);
        StepUntil(state, () => state.NeedsReadyPacket);
        state.AcknowledgeReadySent();

        handlers.Handle(new BattleEndS2CPacket(BattleEndResult.Victory));
        Assert.Equal(BattlePhase.Finishing, state.Phase);
        Assert.Equal(BattleOutcome.Victory, state.Outcome);
        Assert.Equal(BattleState.FinishCounterStart, state.FinishCounter);

        // ✅ 0x00b4e550: a 10-frame attack gives the 280 mark step; the mark plays win sound 0x0b after the music stops
        StepUntil(state, () => state.ResultMark is not null);
        Assert.Equal(BattleState.DefaultMarkStep, state.FinishCounter);
        Assert.True(state.ConsumeStopBattleMusic());
        var sounds = new List<int>();
        while (state.TryDequeueSound(out int sfx))
            sounds.Add(sfx);
        Assert.Contains(0x0b, sounds);

        // ✅ The battle closes past step 0x18d and only once the mark ended
        StepUntil(state, () => state.ReadyToReturnToField);
        Assert.True(state.FinishCounter > BattleState.FinishExitAfter);
        Assert.True(state.ResultMark!.Finished);

        state.CompleteReturnToField();
        state.Step(0);
        Assert.Equal(7, state.ReturnFadeDarkness);
        StepUntil(state, () => state.ReturnFadeDarkness == 0, 20);
    }

    [Theory]
    [InlineData(10, 0x118)]
    [InlineData(25, 0x122)]
    [InlineData(36, 300)]
    [InlineData(39, 0x118)]
    [InlineData(42, 0x136)]
    [InlineData(50, 0x140)]
    public void Mark_step_follows_the_last_actor_animation_length(int frames, int expected)
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: frames));
        state.SetLastActor(state.TeamA[0]);
        handlers.Handle(new BattleEndS2CPacket(BattleEndResult.Defeat));
        StepUntil(state, () => state.ResultMark is not null);
        Assert.Equal(expected, state.FinishCounter);
        Assert.Equal(BattleOutcome.Defeat, state.ResultMark!.Outcome);
    }

    [Theory]
    [InlineData(10, Direction.NorthWest, 8, 13)]       // ✅ species < 0x46: default, no shift
    [InlineData(0x46, Direction.NorthWest, 9, 14)]     // case 0: (+1, +1) facing 3
    [InlineData(0x46, Direction.SouthEast, 7, 11)]     // case 0: (−1, −2) otherwise
    [InlineData(0x81, Direction.NorthWest, 11, 16)]    // case 2: (±3, ±3)
    [InlineData(0xfa, Direction.SouthEast, 4, 8)]      // case 0x10: (−4, −5)
    [InlineData(0x85, Direction.NorthWest, 14, 19)]    // case 4: towards the actor twice (+6, +6)
    [InlineData(0x313, Direction.SouthEast, 7, 12)]    // case 0x3e: (7, 12) facing 7
    [InlineData(0x313, Direction.NorthWest, 8, 13)]
    public void Attack_cell_follows_the_species_table_of_0x00859340(int species, Direction direction, int x, int y) =>
        Assert.Equal(new Cell(x, y), BattleAttackCells.Attack((ushort)species, direction, new Cell(12, 18), new Cell(8, 13)));

    [Theory]
    [InlineData(0x64, true, Direction.NorthWest, 8, 13)]     // ✅ skill 2 case 0: fixed (8, 13) facing 3
    [InlineData(0x64, true, Direction.SouthEast, 11, 17)]    //    and (0x0b, 0x11) otherwise (0x0085afe0)
    [InlineData(0x10a, false, Direction.NorthWest, 6, 14)]   // ✅ skill 1 case 0x12: (−2, +1) facing 3 (0x00859e82)
    [InlineData(0x10a, false, Direction.SouthEast, 9, 17)]   //    (+1, +4) otherwise
    public void Melee_skill_cell_follows_the_species_tables(int species, bool skill2, Direction direction, int x, int y) =>
        Assert.Equal(new Cell(x, y),
            BattleAttackCells.Skill((ushort)species, skill2, ranged: false, direction, new Cell(12, 18), new Cell(8, 13)));

    [Fact]
    public void Choreography_table_holds_the_species_cases_of_0x007f55d0_and_0x0082a030()
    {
        // ✅ attack of species 0x12: effect 0x80 on frame 0, impact with effect 0x29 on frame 7 (0x007f55d0 case 0x12)
        var attack = BattleChoreographyTable.Instance.Find(0, 0x12, Direction.NorthWest, 0)!;
        Assert.Contains(attack, e => e is { Frame: 0, Action: ChoreographyAction.Effect, A: 0x80, Anchors: 0, C: 0, D: 0 });
        Assert.Contains(attack, e => e is { Frame: 7, Action: ChoreographyAction.Impact, A: 0x29 });
        // ✅ Patamon (0x36) skill 2: effect 0xb4 (effect_054_sa2) on frame 8, impact on frame 11
        var air = BattleChoreographyTable.Instance.Find(2, 0x36, Direction.NorthWest, 0)!;
        Assert.Contains(air, e => e is { Frame: 8, Action: ChoreographyAction.Effect, A: 0xb4 });
        Assert.Contains(air, e => e is { Frame: 11, Action: ChoreographyAction.Impact, A: 0x24 });
    }

    [Fact]
    public void Effect_motion_of_directional_skill_follows_0x00a1b7a0_and_its_update()
    {
        // ✅ 0xb4: NW plays frames 0..N/2 at (x − (w − 200), y − (h − 200)), SE plays N/2..N at (x − 200, y − 200),
        //    one frame per owner frame delay + 1 steps
        var nw = BattleEffectSprites.MotionOf(0xb4, Direction.NorthWest);
        Assert.Equal((0, 0, 1, 0, -1), (nw.StartHalves, nw.StartK, nw.EndHalves, nw.EndK, nw.Speed));
        Assert.Equal((-2, 200, -2, 200), (nw.XHalves, nw.XK, nw.YHalves, nw.YK));
        var se = BattleEffectSprites.MotionOf(0xb4, Direction.SouthEast);
        Assert.Equal((1, 0, 2, 0), (se.StartHalves, se.StartK, se.EndHalves, se.EndK));
        Assert.Equal((0, -200, 0, -200), (se.XHalves, se.XK, se.YHalves, se.YK));
        // ✅ 0x24 (effect_damage_1): whole sprite, 1 step per frame, centred, additive
        var hit = BattleEffectSprites.MotionOf(0x24, Direction.SouthEast);
        Assert.Equal((0, 2, 0, -1, -1, 0), (hit.StartHalves, hit.EndHalves, hit.Speed, hit.XHalves, hit.YHalves, hit.Blend));
    }

    [Fact]
    public void Effect_timelines_are_paced_by_the_owner_frame_delay()
    {
        // ✅ 0x02 facing 7: frames 6..11, the first lasts d steps and the others d + 1; 0x80: every frame d + 1 (first extra 1)
        var two = BattleEffectTimelineTable.Instance.Find(0x02, Direction.SouthEast);
        Assert.NotNull(two);
        Assert.Equal((EffectTimelinePacing.Advances, 0), (two.Pacing, two.FirstExtra));
        Assert.Equal([6, 7, 8, 9, 10, 11], two.Rows.Select(r => (int)r.Frame));
        var eighty = BattleEffectTimelineTable.Instance.Find(0x80, Direction.NorthWest);
        Assert.NotNull(eighty);
        Assert.Equal((EffectTimelinePacing.Advances, 1, 12), (eighty.Pacing, eighty.FirstExtra, eighty.Rows.Length));
        // ✅ 0x100 goes through 0x00a9f6c2 and rewrites its speed every step: with delay 1 the frames alternate 2 and 1 steps,
        //    with delay 2 every frame lasts 1 step; delays past 5 use 5
        var slow = BattleEffectTimelineTable.Instance.Find(0x100, Direction.SouthEast, 1);
        var fast = BattleEffectTimelineTable.Instance.Find(0x100, Direction.SouthEast, 2);
        Assert.NotNull(slow);
        Assert.NotNull(fast);
        Assert.Equal(EffectTimelinePacing.PerDelay, slow.Pacing);
        Assert.Equal([24, 24, 25, 26, 26, 27], slow.Rows.Take(6).Select(r => (int)r.Frame));
        Assert.Equal([24, 25, 26, 27], fast.Rows.Take(4).Select(r => (int)r.Frame));
        Assert.Same(BattleEffectTimelineTable.Instance.Find(0x100, Direction.SouthEast, 5),
            BattleEffectTimelineTable.Instance.Find(0x100, Direction.SouthEast, 9));

        var owner = new BattleCombatant(MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300), BattleTeamSide.Player, 0, false,
            new FakeAnimations(delay: 1));
        int Steps(int id, Direction direction, List<int> frames)
        {
            var effect = new BattleEffect(id, "x.spr", BattleEffectSpace.World, 0, 0, direction, owner,
                BattleEffectSprites.MotionOf(id, direction), 12, new FakeAnimations(delay: 1),
                BattleEffectTimelineTable.Instance.Find(id, direction));
            Assert.True(effect.HasTimeline);
            Assert.Equal(-1, effect.FrameIndex);
            int steps = 0;
            for (; !effect.Finished; steps++)
            {
                effect.Step();
                if (!effect.Finished)
                    frames.Add(effect.FrameIndex);
            }
            return steps - 1;
        }
        var drawn = new List<int>();
        Assert.Equal(11, Steps(0x02, Direction.SouthEast, drawn));
        Assert.Equal([6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11], drawn);
        drawn.Clear();
        Assert.Equal(24, Steps(0x80, Direction.NorthWest, drawn));
        Assert.Equal([0, 0, 1, 1], drawn.Take(4));
    }

    [Fact]
    public void Miss_steps_aside_and_walks_back_and_damage_zero_shows_miss()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        var target = state.TeamB[0];

        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 100, 0, 0, 0, 0, BattleActionEntry.HitMissed, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.Equal(DamageKind.Miss, state.TeamA[0].Targets[0].Kind);

        StepUntil(state, () => target.State == BattleCombatant.Walk);
        Assert.Equal(DamageKind.Miss, target.Popup?.Kind);
        Assert.Equal(new Cell(6, 13), target.Destination);
        StepUntil(state, () => target.Cell == new Cell(6, 13));
        StepUntil(state, () => target.Destination == target.HomeCell);
        StepUntil(state, () => target.Cell == target.HomeCell && target.IsStanding);
        Assert.Equal(100, target.Status.Hp);
    }

    [Fact]
    public void Summon_sends_0x69_at_once_and_capture_does_not()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);

        handlers.Handle(new BattleSummonS2CPacket(2, 1, MakeDigimon(StandbySer, "Gabumon", 11, 10, 2, 250, 250)));
        Assert.Equal(2, state.TeamA.Count);
        Assert.Equal(BattleCombatant.Run, state.TeamA[1].State);
        Assert.True(state.NeedsReadyPacket);
        state.AcknowledgeReadySent();

        handlers.Handle(new BattleCaptureS2CPacket(false, TamerSer, enemy, PlayerSer));
        Assert.Equal(1, state.CapturesUsed);
        Assert.False(state.NeedsReadyPacket);
        Assert.True(state.TryDequeueSound(out int sfx));
        Assert.Equal(0x12, sfx);
    }

    /// <summary>
    /// ✅ 0xa4b409: the end of the outcome effect (0x7c failure, 0x7b success) sends C2S 0x69, the signal the server waits for to resume
    /// the bars (captures.db conn 108: 2.36 s after a failed 0xB3). Without it the battle stayed frozen.
    /// </summary>
    [Theory]
    [InlineData(false, BattleEffectSprites.CaptureFail)]
    [InlineData(true, BattleEffectSprites.CaptureSuccess)]
    public void The_end_of_the_capture_outcome_effect_sends_0x69(bool success, int outcomeId)
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 2, 1, 50, 50);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(effectFrames: 30));

        handlers.Handle(new BattleCaptureS2CPacket(success, TamerSer, enemy, PlayerSer));
        string outcome = BattleEffectSprites.Path(outcomeId)!;
        StepUntil(state, () => state.Effects.Any(e => e.SpritePath == outcome));
        var effect = state.Effects.Single(e => e.SpritePath == outcome);
        Assert.False(state.NeedsReadyPacket);                               // not at the outcome: at its end

        StepUntil(state, () => effect.Finished || state.NeedsReadyPacket);
        state.Step(0);
        Assert.True(state.NeedsReadyPacket);
        state.AcknowledgeReadySent();
        for (int i = 0; i < 50; i++)
            state.Step(0);
        Assert.False(state.NeedsReadyPacket);                               // once
    }

    [Fact]
    public void Without_the_capture_sprites_0x69_goes_out_at_once()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 2, 1, 50, 50);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(effectFrames: 0));

        handlers.Handle(new BattleCaptureS2CPacket(false, TamerSer, enemy, PlayerSer));
        StepUntil(state, () => state.NeedsReadyPacket, 200);
        Assert.True(state.NeedsReadyPacket);
    }

    [Fact]
    public void Capture_success_fades_the_target_out_after_frame_0x15_of_the_beam()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 2, 1, 50, 50);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(effectFrames: 30));
        state.SetHovered(EnemySer);

        handlers.Handle(new BattleCaptureS2CPacket(Success: true, Tamer: Serial.Empty, Target: enemy, Actor: PlayerSer));
        var beam = Assert.Single(state.Effects, e => e.SpritePath == "Effect\\effect_capture_a.spr");
        // ✅ 0x00a4b069 (extracted motion): (x − 100, y − 300) following the target
        Assert.Equal(-0x64, beam.Motion.XK);
        Assert.Equal(-0x12c, beam.Motion.YK);
        Assert.Equal(1, beam.Motion.FollowsOwner);

        StepUntil(state, () => state.Effects.Any(e => e.SpritePath == "Effect\\effect_capture_sucess.spr"));
        Assert.Equal(0x15, beam.FrameIndex);
        Assert.True(state.TryDequeueChat(out var line));
        Assert.Equal("Taming success", line.Text);
        Assert.Equal(7, state.TeamB[0].ActionStep);

        // ✅ 0x007e79d0: alpha 0x20 − fade, +2 per draw; at 0x20 the digimon leaves (+0x208 = 0x0c)
        while (state.TeamB[0].ActionStep == 7)
            state.TeamB[0].StepCapturedFade();
        state.Step(0);
        Assert.Empty(state.TeamB);
        Assert.Equal(Serial.Empty, state.HoveredCombatant);
    }

    [Fact]
    public void Card_slash_pauses_digimons_until_its_effect_ends_and_counts_down()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(effectFrames: 5));
        var card = new CardData(55, 74, 1, 0, 0, 1, 0, 3, 99, 100, 50, 1, 1, 10, 9999, 0, 0, 0, 0, 0);
        state.EquipBattleCard(0, 0, card);

        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, CardId0: 74, 0, 0, 2, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0, CardSlash0: 1));
        Assert.Equal(BattleState.DefaultCardSlashLimit - 1, state.RemainingCardSlashes);
        Assert.Equal((ushort)2, state.EquippedCards[0]?.Amount);
        Assert.True(state.IsCardSlashPlaying);

        int x = state.TeamA[0].WorldX;
        int steps = StepUntil(state, () => !state.IsCardSlashPlaying);
        Assert.Equal(5 * 2, steps);
        Assert.Equal(x, state.TeamA[0].WorldX);
        StepUntil(state, () => state.TeamA[0].WorldX != x, 10);
    }

    [Fact]
    public void Ranged_skill_stops_three_cells_short_of_the_base_cell()
    {
        var skills = DRPG.Client.Startup.DigimonSkillTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["digimon_skill"] = [["90", "1", "0", "Air Shot", "2"]],
        });
        var player = MakeDigimon(PlayerSer, "Patamon", 54, 5, 2, 100, 100, skill2: new DigimonSkill(90, 1, 1));
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: 20), skills);

        var actorEntry = new BattleActionEntry(PlayerSer, 100, 79, 0, 0, BattleActionEntry.AttackRanged, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, SkillId: 90));
        state.Step(0);
        // ✅ base (7 + 1, 12 + 1) = (8, 13), actor at (12, 18) is past it on both axes → (8 + 3, 13 + 3)
        Assert.Equal(new Cell(11, 16), state.TeamA[0].Destination);
        Assert.Equal(BattleCombatant.StepSkill2, state.TeamA[0].ActionStep);
        StepUntil(state, () => state.TeamA[0].State == BattleCombatant.Skill2);
        // ✅ 0x0082a030 Patamon case: Air Shot (effect 0xb4) on frame 8, the impact on frame 11
        StepUntil(state, () => state.Effects.Any(e => e.Id == 0xb4));
        StepUntil(state, () => state.TeamA[0].ActionStep == BattleCombatant.StepImpact);
        Assert.Equal(12, state.TeamA[0].FrameOffset);
    }

    [Theory]
    [InlineData('k', 0x84, 0x15, true)]
    [InlineData('k', 0x84, 0x18, true)]
    [InlineData('k', 0x84, 0x14, false)]
    [InlineData('k', 0x84, 0x19, false)]
    [InlineData('k', 0xfa, 0x15, false)]
    [InlineData('w', 0x84, 0x15, false)]
    public void Local_gauge_is_four_times_slower_on_map_k_with_buff_0x84(int map, int code, int level, bool slow)
    {
        // ✅ 0x0085dfd0: [DAT_011584f8]+0x511c98 == 'k' and a +0x4078 entry 0x84 with level 0x15..0x18 → step >> 2
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 10, 2, 100, 100, agi: 25) with { MaxActionGauge = 400 };
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        state.MapId = map;
        state.Buffs = [new TamerBuff(0xfa, 0x11, 0), new TamerBuff((byte)code, (byte)level, 0)];
        Assert.Equal(slow, state.SlowLocalGauge);
        var actor = state.TeamA[0];
        int step = BattleCombatant.LocalGaugeStepPer30Ms(10, 25);
        handlers.Handle(new BattleBeginS2CPacket());
        state.Step(1000);
        state.Step(1030);
        Assert.Equal(slow ? step >> 2 : step, actor.Gauge);
    }

    [Fact]
    public void Card_slash_count_follows_the_buffs()
    {
        // ✅ 0x00afb2a0: after the Spirits, 0x82 level 1 sets 10 and each 0x90 takes 7, then the Dark Card adds; the 0x8c
        //    (level 0x0f −7, 0x11 −5) only lower the starting count, after the cap +0x2ce8 was copied
        CharacterDataPacket With(params TamerBuff[] buffs) => WithTail(t =>
        {
            t[1] = Item(442, new ItemEffect(23, 0x31, 23));
            t[13] = Item(900, new ItemEffect(3, 0x31, 3));
            return t;
        }) with { Buffs = buffs };
        Assert.Equal(26, CardSlashCount.Of(With()));
        Assert.Equal(13, CardSlashCount.Of(With(new TamerBuff(0x82, 1, 0))));
        Assert.Equal(26, CardSlashCount.Of(With(new TamerBuff(0x82, 2, 0))));
        Assert.Equal(12, CardSlashCount.Of(With(new TamerBuff(0x90, 0, 0), new TamerBuff(0x90, 5, 0))));
        Assert.Equal(26, CardSlashCount.Of(With(new TamerBuff(0x8c, 0x0f, 0))));
        Assert.Equal(-12, CardSlashCount.StartAdjustment(With(new TamerBuff(0x8c, 0x0f, 0), new TamerBuff(0x8c, 0x11, 0),
            new TamerBuff(0x8c, 0x10, 0))));
        Assert.Equal(0, CardSlashCount.StartAdjustment(null));
    }

    [Fact]
    public void Local_gauge_fills_while_standing_after_0x69_and_overshoots_once_before_holding()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 10, 2, 100, 100, agi: 25) with { MaxActionGauge = 40 };
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        var actor = state.TeamA[0];
        int step = BattleCombatant.LocalGaugeStepPer30Ms(10, 25);

        state.Step(1000);
        Assert.Equal(0, actor.Gauge);
        handlers.Handle(new BattleBeginS2CPacket());
        state.Step(1000);
        state.Step(1030);
        Assert.Equal(step, actor.Gauge);
        handlers.Handle(new BattleActionCooldownS2CPacket(PlayerSer, 30));
        Assert.Equal(30, actor.ServerGauge);
        Assert.Equal(step, actor.Gauge);
        state.Step(1090);
        Assert.Equal(step * 3, actor.Gauge);
        state.Step(1120);
        Assert.Equal(40, actor.Gauge);
        Assert.Equal(0, state.TeamB[0].Gauge);
    }

    [Fact]
    public void Entry_run_lasts_seventeen_steps_so_the_local_gauge_starts_after_the_server_opening_delay()
    {
        var state = NewState();
        state.StartBattle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]), PlayerSer);
        var player = state.TeamA[0];
        int steps = StepUntil(state, () => player.IsStanding);
        // ✅ 4 cells × 32 px at 8 px per step + the arrival step: 17 steps of 33.3 ms (~567 ms) before 0x0085dfd0 counts
        //    (one more to set its clock); the server starts the player's gauge 850 ms after C2S 0x69
        Assert.Equal(17, steps);
    }

    [Fact]
    public void Haste_empties_the_actor_gauge_and_keeps_bars_filling_through_the_action_and_the_lock()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300, agi: 25);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: 10));
        var actor = state.TeamA[0];
        int step = BattleCombatant.LocalGaugeStepPer30Ms(10, 25);
        handlers.Handle(new BattleBeginS2CPacket());
        state.Step(1000);
        state.Step(1033);
        Assert.Equal(step, actor.Gauge);

        handlers.Handle(new BattleLockActionBarS2CPacket());
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, CardId0: 0x51, 0, 0, 4, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.True(state.BarsRunThrough);
        Assert.Equal(0, actor.Gauge);

        // ✅ +0xd24: locked and running to the target, the gauge still fills (0x0085dfd0 skips both holds)
        ulong now = 1033;
        StepUntil(state, () => !state.IsCardSlashPlaying);
        for (int i = 0; i < 5; i++)
            state.Step(now += 33);
        Assert.False(actor.IsStanding);
        Assert.Equal(step * 5, actor.Gauge);

        // ✅ every 0x67 starts clearing +0xd24
        var plain = actorEntry with { CardId0 = 0, CardRemaining0 = 0 };
        handlers.Handle(new BattleActionResultsS2CPacket([plain], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.False(state.BarsRunThrough);
    }

    [Fact]
    public void Jumper_rom_leaves_half_the_gauge_and_fastest_speed_fills_the_server_gauge_and_runs_the_bars()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        var actor = state.TeamA[0];
        var targetEntry = new BattleActionEntry(EnemySer, 90, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);

        var jumper = new BattleActionEntry(PlayerSer, 300, 100, 0, 250, BattleActionEntry.AttackMelee, 0, CardId0: 0x34, 0, 0, 4, 0, 0, 1);
        handlers.Handle(new BattleActionResultsS2CPacket([jumper], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.Equal(actor.MaxGauge / 2, actor.Gauge);
        Assert.False(state.BarsRunThrough);

        // ✅ EC Fastest Speed (0xa8): +0xac0 = +0x8bc = 500, then +0xd24 empties +0xac0 when the command is queued
        var fastest = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 2, Ec0: 0xa8);
        handlers.Handle(new BattleActionResultsS2CPacket([fastest], [targetEntry with { Hp = 80 }], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.True(state.BarsRunThrough);
        Assert.Equal(500, actor.ServerGauge);
        Assert.Equal(0, actor.Gauge);
    }

    [Fact]
    public void Card_slash_animation_follows_the_0x67_slash_bytes_and_the_font_byte_sets_the_popup_font()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        var targetEntry = new BattleActionEntry(EnemySer, 90, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);

        // ✅ 0x00af4f60 lines 380-391: no slash byte, no animation (the card ids alone do not start it)
        var withCard = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, CardId0: 74, 0, 0, 3, 0, 0, 1);
        handlers.Handle(new BattleActionResultsS2CPacket([withCard], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0, DamageFont: 3));
        Assert.False(state.IsCardSlashPlaying);
        Assert.Equal(3, state.DamageFont);

        // ✅ case 0x0b (largest of the three bytes): skin pair 0x0e (colour-key) + 0x0f (additive), centred
        handlers.Handle(new BattleActionResultsS2CPacket([withCard], [targetEntry with { Hp = 80 }], BattleActionResultsS2CPacket.SidePlayer, 0,
            CardSlash0: 1, CardSlash2: 0x0b));
        var first = Assert.Single(state.Effects, e => e.Id == 0x0e);
        var second = Assert.Single(state.Effects, e => e.Id == 0x0f);
        Assert.Equal(BattleEffectSpace.ScreenCenter, first.Space);
        Assert.Equal(BattleEffectBlend.Opaque, first.Blend);
        Assert.Equal(BattleEffectBlend.Additive, second.Blend);
        Assert.DoesNotContain(state.Effects, e => e.Id is BattleEffectSprites.CardSlashBlue or BattleEffectSprites.CardSlashLight);
        Assert.True(state.IsCardSlashPlaying);
    }

    [Theory]
    [InlineData(0x04u, 60, DamageKind.Critical)]   // Stroke
    [InlineData(0x14u, 60, DamageKind.Critical)]   // Sharpshooter
    [InlineData(0x1du, 60, DamageKind.Special)]    // Double Attack
    [InlineData(0x21u, 60, DamageKind.Hit)]        // Boom: not in the list of 0x00af4f60
    [InlineData(0x04u, 100, DamageKind.Miss)]      // no damage: MISS stays
    public void Attack_attributes_override_the_hit_kind_like_0x2d08(uint attribute, int hpAfter, DamageKind expected)
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy);
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1,
            AttackAttribute1: attribute);
        var targetEntry = new BattleActionEntry(EnemySer, hpAfter, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.Equal(expected, Assert.Single(state.TeamA[0].Targets).Kind);
    }

    [Theory]
    [InlineData(0, @"Interface\df_normal_num.spr", @"Interface\df_normal_text.spr", null)]
    [InlineData(2, @"Interface\df_old_num.spr", @"Interface\df_old_text.spr", null)]
    [InlineData(3, @"Interface\df_metal_num.spr", @"Interface\df_metal_text.spr", @"Interface\df_metal_ef.spr")]
    [InlineData(0x2f, @"Interface\df_RedGem_num.spr", @"Interface\df_RedGem_txt.spr", @"Interface\df_RedGem_ef.spr")]
    [InlineData(0x30, @"Interface\df_normal_num.spr", @"Interface\df_normal_text.spr", null)]
    public void Damage_font_sets_match_0x00a151b0(int set, string digits, string text, string? mark)
    {
        var font = DamageFonts.Of(set);
        Assert.Equal(digits, font.Digits);
        Assert.Equal(text, font.Text);
        Assert.Equal(mark, font.Mark);
    }

    [Fact]
    public void Bits_wait_on_the_digimon_until_it_stands_with_no_action_step()
    {
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: 10));
        var actor = state.TeamA[0];

        // ✅ the attacker gets it mid-action: shown when it is back in its slot (step 0)
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        state.Step(0);
        handlers.Handle(new BattleRewardBitExpS2CPacket(PlayerSer, 10, 7.4));
        Assert.NotEqual(BattleCombatant.StepRewarded, actor.ActionStep);
        state.Step(0);
        Assert.False(state.TryDequeueBitsShown(out _));
        StepUntil(state, () => actor.ActionStep == BattleCombatant.StepNone && actor.IsStanding, 2000);
        state.Step(0);
        Assert.True(state.TryDequeueBitsShown(out double shown));
        Assert.Equal(7.4, shown);
        Assert.Equal(7.4, state.TotalBitsGained);

        // ✅ standing with no step: step 0x0d, shown only after the end counter clears it at 0xf0
        handlers.Handle(new BattleRewardBitExpS2CPacket(PlayerSer, 10, 3));
        Assert.Equal(BattleCombatant.StepRewarded, actor.ActionStep);
        handlers.Handle(new BattleEndS2CPacket(BattleEndResult.Victory));
        StepUntil(state, () => state.FinishCounter >= BattleState.RewardStepClearAt);
        state.Step(0);
        Assert.True(state.TryDequeueBitsShown(out shown));
        Assert.Equal(3, shown);
    }

    [Theory]
    [InlineData(1, "none", BattleOutcome.Victory, 0)]
    [InlineData(2, "none", BattleOutcome.Defeat, 0)]
    [InlineData(3, "none", BattleOutcome.Fled, 1)]
    [InlineData(5, "none", BattleOutcome.Fled, 4)]          // ✅ above 3: three "abnormal end" lines, then the flight
    [InlineData(0, "enemy-down", BattleOutcome.Victory, 0)] // ✅ +0xd20 = 3 after a 0x67, every enemy out
    [InlineData(0, "action", BattleOutcome.Fled, 1)]        // ✅ +0xd20 = 3, both sides standing
    [InlineData(0, "player-fled", BattleOutcome.Defeat, 0)] // ✅ +0xd20 = 2
    [InlineData(0, "enemy-fled", BattleOutcome.Fled, 1)]    // ✅ +0xd20 = 1
    public void Battle_end_value_and_end_reason_pick_the_outcome_like_0x00abecd1(byte result, string before, BattleOutcome expected,
        int lines)
    {
        var texts = new DRPG.Client.Text.TextAttach();
        texts.AddTableRows([["2993", "fled"], ["2990", "abnormal"], ["2858", "inquire"], ["2992", "judge"]]);
        var chat = new ChatLog();
        var state = NewState();
        var session = DummySession();
        var handlers = new BattleHandlers(session, state, new BattleActions(session, state), chat, texts);
        handlers.Handle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]));
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        switch (before)
        {
            case "enemy-down":
                handlers.Handle(new BattleActionResultsS2CPacket([actorEntry],
                    [new BattleActionEntry(EnemySer, 0, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0)],
                    BattleActionResultsS2CPacket.SidePlayer, 0));
                StepUntil(state, () => state.TeamB.Count == 0 || !state.TeamB[0].IsAlive, 3000);
                break;
            case "action":
                handlers.Handle(new BattleActionResultsS2CPacket([actorEntry],
                    [new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0)],
                    BattleActionResultsS2CPacket.SidePlayer, 0));
                break;
            case "player-fled":
                handlers.Handle(new BattleFleeDigimonS2CPacket(PlayerSer));
                break;
            case "enemy-fled":
                handlers.Handle(new BattleFleeDigimonS2CPacket(EnemySer));
                break;
        }
        int linesBefore = chat.Lines.Count;
        handlers.Handle(new BattleEndS2CPacket((BattleEndResult)result));
        Assert.Equal(expected, state.Outcome);
        Assert.Equal(lines, chat.Lines.Count - linesBefore);
    }

    private static (BattleState State, BattleHandlers Handlers, ChatLog Chat) StartWithCharacteristics()
    {
        var texts = new DRPG.Client.Text.TextAttach();
        texts.AddTableRows([["3512", "%s's characteristic %s is activated."]]);
        var characteristics = DRPG.Client.Startup.CharacteristicTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["attribute"] = [["4", "Stroke", "1", "1", "1", "Critical"], ["8", "Avoid", "2", "1", "1", "Evasion"]],
            ["ec_attribute"] = [["2", "Sloth", "For all Skill attacks, ", "30%", "dr_addskill_extra.spr", "1", "Effect_Ex_Skill_2.spr"],
                ["52", "Greed", "During battle, ", "35%", "dr_addskill_extra.spr", "51", "Effect_Ex_Skill_46.spr"]],
            ["add_attribute"] = [["10010000", "1", "Power of Giant", "Increases the damage of all attacks by %d%%."]],
        });
        var chat = new ChatLog();
        var state = NewState(new FakeAnimations(frames: 10, effectFrames: 4));
        var session = DummySession();
        var handlers = new BattleHandlers(session, state, new BattleActions(session, state), chat, texts, null, null, characteristics);
        handlers.Handle(new BattleStartResPacket(BattleSer, 1, 2));
        handlers.Handle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]));
        state.AcknowledgeBattleMapLoaded();
        state.AcknowledgeReadySent();
        StepUntil(state, () => state.TeamA[0].IsStanding && state.TeamB[0].IsStanding);
        return (state, handlers, chat);
    }

    private static string[] CardRow(uint id, string name, bool monster)
    {
        var row = Enumerable.Repeat("0", 31).ToArray();
        row[0] = id.ToString();
        row[1] = name;
        row[29] = monster ? "0" : "1";
        return row;
    }

    /// <summary>Koromon (2) against Agumon (10), with monster cards 0x25e/0x2b1/0x259 and normal card 74, on <paramref name="mapId"/>.</summary>
    private static (BattleState State, BattleHandlers Handlers, ChatLog Chat) StartWithMonsterCards(int mapId = 0x10,
        ushort enemySpecies = 2)
    {
        var texts = new DRPG.Client.Text.TextAttach();
        texts.AddTableRows([["3516", "Xuanwumon is furious and his body begins to glow red."], ["3525", "'%s' used card %s ."],
            ["3513", "%s, HP recovered by %d."], ["3514", "%s, VP recovered by %d."]]);
        var tables = new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["card_info"] = [CardRow(74, "Plug-In", false), CardRow(0x25e, "Hunger", true), CardRow(0x2b1, "Freeze", true),
                CardRow(0x259, "Sleeping Pill", true), CardRow(0x24d, "Wrath of Xuanwumon", true)],
            ["m_pattern_message"] = [["606", "0", "2", "1", "Koromon devours the Card Slashes."]],
        };
        var chat = new ChatLog();
        var state = NewState(new FakeAnimations(frames: 10, effectFrames: 4));
        state.MapId = mapId;
        var session = DummySession();
        var handlers = new BattleHandlers(session, state, new BattleActions(session, state), chat, texts, null,
            DRPG.Client.Startup.CardInfoTable.From(tables), null, DRPG.Client.Startup.PatternMessageTable.From(tables));
        handlers.Handle(new BattleStartResPacket(BattleSer, 1, 2));
        handlers.Handle(new BattleCreateS2CPacket([MakeDigimon(EnemySer, "Koromon", enemySpecies, 3, 1, 100, 100)],
            [MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300)]));
        state.AcknowledgeBattleMapLoaded();
        state.AcknowledgeReadySent();
        StepUntil(state, () => state.TeamA[0].IsStanding && state.TeamB[0].IsStanding);
        return (state, handlers, chat);
    }

    [Fact]
    public void Monster_card_prints_its_pattern_line_and_costs_our_card_slashes_instead_of_counting_one()
    {
        var (state, handlers, chat) = StartWithMonsterCards();
        var actorEntry = new BattleActionEntry(EnemySer, 100, 0, 0, 0, BattleActionEntry.AttackMelee, 0, 0x25e, 0, 0, 1, 0, 0, 1);
        var targetEntry = new BattleActionEntry(PlayerSer, 250, 100, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SideEnemy, 0,
            CardSlash0: 1));

        // ✅ 0x00af5b44: M_Pattern_Message (species 2, map 0 fallback, card 606) in magenta, no "used card" echo
        var line = Assert.Single(chat.Lines, l => l.Text == "Koromon devours the Card Slashes.");
        Assert.Equal((0xff, 0x00, 0xff), (line.Red, line.Green, line.Blue));
        Assert.DoesNotContain(chat.Lines, l => l.Text.Contains("used card"));
        // ✅ 0x00af7be0: card 0x25e takes 8 Card Slashes from a target of ours; the monster card itself costs none
        Assert.Equal(BattleState.DefaultCardSlashLimit - 8, state.RemainingCardSlashes);
    }

    [Fact]
    public void Monster_card_0x2b1_holds_our_gauge_for_100_more_packets_after_a_hit()
    {
        var (state, handlers, _) = StartWithMonsterCards();
        var me = state.TeamA[0];
        var actorEntry = new BattleActionEntry(EnemySer, 100, 0, 0, 0, BattleActionEntry.AttackMelee, 0, 0x2b1, 0, 0, 1, 0, 0, 1);
        var hit = new BattleActionEntry(PlayerSer, 250, 100, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [hit], BattleActionResultsS2CPacket.SideEnemy, 0));
        Assert.True(me.GaugeHeld);
        Assert.Equal(100, me.GaugeHoldCount);

        // ✅ 0x00af7713: every later 0x67 where it is a target counts the hold down
        var plain = actorEntry with { CardId0 = 0, CardRemaining0 = 0 };
        handlers.Handle(new BattleActionResultsS2CPacket([plain], [hit with { Hp = 250 }], BattleActionResultsS2CPacket.SideEnemy, 0));
        Assert.True(me.GaugeHeld);
        Assert.Equal(99, me.GaugeHoldCount);
    }

    [Fact]
    public void Sleeping_pill_on_the_target_holds_the_attackers_gauge()
    {
        var (state, handlers, _) = StartWithMonsterCards();
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0x259, 0, 0, 1, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        // ✅ 0x00af81aa: monster cards 0x259/0x260 of the target set the actor's +0xac4
        Assert.True(state.TeamA[0].GaugeHeld);
        Assert.Equal(BattleState.DefaultCardSlashLimit, state.RemainingCardSlashes);
    }

    [Fact]
    public void Actor_recovering_hp_and_vp_prints_the_recovery_lines_and_losing_hp_shows_its_popup()
    {
        var (state, handlers, chat) = StartWithMonsterCards();
        var me = state.TeamA[0];
        var actorEntry = new BattleActionEntry(PlayerSer, 320, 110, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        // ✅ 0x00af5786..0x00af58bd: HP 300 → 320 and VP 100 → 110, in yellow, effects 0x77/0x78
        Assert.Equal(320, me.Status.Hp);
        Assert.Contains(chat.Lines, l => l.Text == "Agumon, HP recovered by 20." && (l.Red, l.Green, l.Blue) == (0xff, 0xff, 0x00));
        Assert.Contains(chat.Lines, l => l.Text == "Agumon, VP recovered by 10.");
        Assert.Contains(state.Effects, e => e.Id == BattleEffectSprites.RecoveryA);

        // ✅ 0x00af5731: losing HP sets it at once with a HIT popup
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry with { Hp = 290 }], [targetEntry],
            BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.Equal(290, me.Status.Hp);
        Assert.Equal(new DamagePopup(30, DamageKind.Hit, 0), me.Popup);
    }

    [Fact]
    public void Xuanwumon_on_map_u_prints_its_phase_line_instead_of_its_cards()
    {
        var (_, handlers, chat) = StartWithMonsterCards(mapId: 0x75, enemySpecies: 0xcc);
        var actorEntry = new BattleActionEntry(EnemySer, 100, 0, 0, 0, BattleActionEntry.AttackMelee, 0, 0x24d, 0, 0, 1, 0, 0, 1,
            BossPhases: [new BossCardPhase(0x24d, 1)]);
        var targetEntry = new BattleActionEntry(PlayerSer, 250, 100, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SideEnemy, 0));
        // ✅ 0x00af59ad: phase 1 × card 589 → text[0xdbc] in magenta
        var line = Assert.Single(chat.Lines, l => l.Text.StartsWith("Xuanwumon is furious"));
        Assert.Equal((0xff, 0x00, 0xff), (line.Red, line.Green, line.Blue));
    }

    private static ChatLine[] Characteristic(ChatLog chat) => chat.Lines.Where(l => l.Text.Contains("characteristic")).ToArray();

    [Fact]
    public void Characteristics_show_their_effect_and_text_and_attack_ones_hold_the_digimons()
    {
        var (state, handlers, chat) = StartWithCharacteristics();
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1,
            AttackAttribute0: 4, AddedAttribute: 1001);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0,
            DefenseAttribute1: 8);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));

        // ✅ 0x00af4f60: added characteristic, then the attack one (actor colour), then the defense one (target colour)
        Assert.Equal(["Agumon's characteristic Power of Giant is activated.", "Agumon's characteristic Stroke is activated.",
            "Koromon's characteristic Avoid is activated."], Characteristic(chat).Select(l => l.Text).ToArray());
        Assert.Equal((byte)0xff, Characteristic(chat)[1].Green);
        Assert.Equal((byte)0xfc, Characteristic(chat)[2].Green);
        // ✅ 0x00ad05b0: Stroke → 0x177 (holds the digimons, +0x2cff), Avoid → 0x17b (does not)
        Assert.Single(state.Effects, e => e.Id == 0x177);
        Assert.Single(state.Effects, e => e.Id == 0x17b);
        Assert.True(state.DigimonsHeld);
        Assert.False(state.FinishCounterHeld);
        var actor = state.TeamA[0];
        int x = actor.WorldX;
        StepUntil(state, () => !state.DigimonsHeld);
        Assert.Equal(x, actor.WorldX);
        Assert.Equal(DamageKind.Critical, Assert.Single(actor.Targets).Kind);
    }

    [Fact]
    public void Exclusive_characteristics_show_a_banner_and_greed_and_sloth_act_on_slashes_and_gauges()
    {
        var (state, handlers, chat) = StartWithCharacteristics();
        var card = new CardData(55, 74, 1, 0, 0, 1, 0, 3, 99, 100, 50, 1, 1, 10, 9999, 0, 0, 0, 0, 0);
        state.EquipBattleCard(0, 0, card);
        state.EquipBattleCard(1, 1, card with { Uid = 56 });
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 74, 74, 0, 2, 2, 0, 1,
            Ec0: 52, Ec1: 2);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        state.TeamB[0].FillGauge();
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0,
            CardSlash0: 1, CardSlash1: 1));

        // ✅ two cards cost two slashes, Greed gives them back; Sloth empties the target's gauge (server gauge 0)
        Assert.Equal(BattleState.DefaultCardSlashLimit, state.RemainingCardSlashes);
        Assert.Equal(0, state.TeamB[0].Gauge);
        // ✅ 0x00a1b480: banners at (0, 0x96) of the screen, darkness 7, sound 0x312; digimons and end counter wait
        Assert.Equal(2, state.Banners.Count);
        Assert.All(state.Banners, b => Assert.Equal((0, 0x96), (b.WorldX, b.WorldY)));
        Assert.Equal("Effect\\Effect_Ex_Skill_46.spr", state.Banners[0].SpritePath);
        Assert.True(state.ScreenDimOn);
        Assert.Equal(7, state.ScreenDimLevel);
        Assert.True(state.FinishCounterHeld);
        Assert.Contains(chat.Lines, l => l.Text == "Agumon's characteristic Greed is activated.");
        StepUntil(state, () => state.Banners.Count == 0 && !state.IsCardSlashPlaying);
        Assert.False(state.ScreenDimOn);
    }

    [Fact]
    public void Card_slashes_run_out_card_by_card_and_empty_the_battle_slots()
    {
        var (state, handlers, _) = StartWithCharacteristics();
        var card = new CardData(55, 74, 1, 0, 0, 1, 0, 3, 99, 100, 50, 1, 1, 10, 9999, 0, 0, 0, 0, 0);
        state.EquipBattleCard(0, 0, card);
        var targetEntry = new BattleActionEntry(EnemySer, 90, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        for (int turn = 0; turn < BattleState.DefaultCardSlashLimit; turn++)
        {
            var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 74, 0, 0, 50, 0, 0, 1);
            handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0, CardSlash0: 1));
        }
        Assert.Equal(0, state.RemainingCardSlashes);
        Assert.All(state.EquippedCards, c => Assert.Null(c));
    }

    [Fact]
    public void Renamon_jumps_back_to_its_slot_after_skill_1()
    {
        var skills = DRPG.Client.Startup.DigimonSkillTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["digimon_skill"] = [["70", "52", "0", "Koyosetsu", "1"]],
        });
        var player = MakeDigimon(PlayerSer, "Renamon", 0x34, 20, 2, 300, 300, skill1: new DigimonSkill(70, 1, 1));
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 100, 100);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: 10), skills);
        var actor = state.TeamA[0];
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 90, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, SkillId: 70));
        StepUntil(state, () => actor.ActionStep == BattleCombatant.StepReturn);
        state.Step(0);
        // ✅ 0x007f4080 step 9: 0x0085e8e0 puts it on its slot at once (no run), step 10
        Assert.Equal(actor.HomeCell, actor.Cell);
        Assert.Equal(BattleCombatant.StepReturned, actor.ActionStep);
        Assert.NotEqual(BattleCombatant.Run, actor.State);
    }

    [Fact]
    public void Alphamon_keeps_the_next_0x67_after_alpha_inforce_and_plays_it_instead_of_going_back()
    {
        var player = MakeDigimon(PlayerSer, "Alphamon", 0xe2, 80, 5, 3000, 3000);
        var enemy = MakeDigimon(EnemySer, "Koromon", 2, 3, 1, 1000, 1000);
        var (state, handlers) = StartPve(player, enemy, new FakeAnimations(frames: 60));
        var actor = state.TeamA[0];
        var first = new BattleActionEntry(PlayerSer, 3000, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1,
            Ec0: 100);
        handlers.Handle(new BattleActionResultsS2CPacket([first],
            [new BattleActionEntry(EnemySer, 900, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0)],
            BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.True(state.Combo.StoreNextA);

        // ✅ the second 0x67 is kept, not played; the end counter would wait for it
        var second = first with { Ec0 = 0, Actions = 2 };
        handlers.Handle(new BattleActionResultsS2CPacket([second],
            [new BattleActionEntry(EnemySer, 800, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0)],
            BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.True(state.Combo.Holding);
        Assert.True(state.FinishCounterHeld);
        Assert.Equal(1000, state.TeamB[0].Status.Hp);    // HP drops only when the first hit lands

        // ✅ step 9: plays the kept packet (attacks again) instead of running back
        StepUntil(state, () => actor.ActionStep == BattleCombatant.StepReturn);
        state.Step(0);
        Assert.False(state.Combo.Holding);
        Assert.True(state.Combo.Replaying);
        Assert.Equal(100, Assert.Single(actor.Targets).Damage);
        Assert.NotEqual(BattleCombatant.Run, actor.State);

        // ✅ after the replayed action it empties the buffer and runs back
        StepUntil(state, () => actor.ActionStep == BattleCombatant.StepReturned, 3000);
        Assert.False(state.Combo.Replaying);
        Assert.Null(state.Combo.StoredA);
    }

    [Fact]
    public void Damage_popup_is_one_per_digimon_and_lasts_0x30_steps()
    {
        var c = new BattleCombatant(MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300), BattleTeamSide.Player, 0, false, new FakeAnimations());
        c.ShowPopup(12, DamageKind.Hit);
        c.ShowPopup(34, DamageKind.Critical);
        Assert.Equal(34, c.Popup?.Value);
        var state = NewState();
        for (int i = 0; i <= DamagePopup.LastStep; i++)
            c.Tick(state, 0, false);
        Assert.Null(c.Popup);
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1920, 1080)]
    [InlineData(1280, 1024)]
    public void BattleHudWindow_anchors_preserve_original_800x600_and_widescreen_positions(int width, int height)
    {
        var layout = PresentationLayout.For(width, height, UiScaleMode.Auto);

        // Top-right battle bar: Attack button at (750, 20) in 800x600
        var attackPos = BattleHudWindow.TopBarGroup.ToLogical(BattleHudWindow.AttackX, BattleHudWindow.AttackY, layout);
        // Top-center Summon panel: background at (249, 0) in 800x600
        var summonPos = BattleHudWindow.SummonPanelGroup.ToLogical(BattleHudWindow.SummonBgX, BattleHudWindow.SummonBgY, layout);
        // Bottom-center Flee button at (744, 477) in 800x600
        var fleePos = BattleHudWindow.BottomBarGroup.ToLogical(BattleHudWindow.FleeX, BattleHudWindow.FleeY, layout);

        if (width == 800 && height == 600)
        {
            Assert.Equal((BattleHudWindow.AttackX, BattleHudWindow.AttackY), attackPos);
            Assert.Equal((BattleHudWindow.SummonBgX, BattleHudWindow.SummonBgY), summonPos);
            Assert.Equal((BattleHudWindow.FleeX, BattleHudWindow.FleeY), fleePos);
        }
        else if (width == 1920 && height == 1080)
        {
            // TopRight shifts right by (LogicalUiWidth - 800), Y stays at 20
            Assert.Equal(BattleHudWindow.AttackX + (layout.LogicalUiWidth - OriginalScreen.Width), attackPos.X);
            Assert.Equal(BattleHudWindow.AttackY, attackPos.Y);
            // BottomCenter shifts X by (LogicalUiWidth - 800)/2, Y by (LogicalUiHeight - 600)
            Assert.Equal(BattleHudWindow.FleeX + (layout.LogicalUiWidth - OriginalScreen.Width) / 2, fleePos.X);
            Assert.Equal(BattleHudWindow.FleeY + (layout.LogicalUiHeight - OriginalScreen.Height), fleePos.Y);
        }
        else if (width == 1280 && height == 1024)
        {
            // 5:4 is letterboxed to 4:3 inside the presentation area; TopRight Y stays 20
            Assert.Equal(BattleHudWindow.AttackY, attackPos.Y);
            Assert.True(fleePos.X >= BattleHudWindow.FleeX);
        }

        // Round-trip inverse: ToOriginal(ToLogical(x, y)) == (x, y)
        Assert.Equal((BattleHudWindow.AttackX, BattleHudWindow.AttackY),
            BattleHudWindow.TopBarGroup.ToOriginal(attackPos.X, attackPos.Y, layout));
        Assert.Equal((BattleHudWindow.FleeX, BattleHudWindow.FleeY),
            BattleHudWindow.BottomBarGroup.ToOriginal(fleePos.X, fleePos.Y, layout));
    }

    [Fact]
    public void BattleBgm_selects_default_and_boss_tracks_1_to_1()
    {
        Assert.Equal(BattleBgm.DefaultTrack, BattleBgm.TrackFor(1, 10, hasBossStage: false));
        Assert.Equal("sound\\WS_BossBt1.ogg", BattleBgm.TrackFor(0x69, 10, hasBossStage: true));
        Assert.Equal("sound\\Boss_Battle_XUANWUMON.ogg", BattleBgm.TrackFor(0x75, 0xCC, hasBossStage: true));
        Assert.Equal("sound\\HellsField_Battle.ogg", BattleBgm.TrackFor(0x9C, 0x3F4, hasBossStage: true));
    }

    [Fact]
    public void Dead_digimon_alpha_fades_from_25_down_to_10_matching_0x007e79d0()
    {
        Assert.Equal(25, BattleView.DeadAlphaFor(speciesId: 1, frameOffset: 0));
        Assert.Equal(22, BattleView.DeadAlphaFor(speciesId: 1, frameOffset: 1));
        Assert.Equal(10, BattleView.DeadAlphaFor(speciesId: 1, frameOffset: 7));
        Assert.Equal(10, BattleView.DeadAlphaFor(speciesId: 1, frameOffset: 20));
        Assert.Equal(0, BattleView.DeadAlphaFor(speciesId: 0xfe, frameOffset: 7));
        Assert.Equal(0, BattleView.DeadAlphaFor(speciesId: 0x141, frameOffset: 0));
    }

    [Fact]
    public void Battle_chat_prints_start_battle_and_formats_bits_gained_without_percent_f()
    {
        var texts = new DRPG.Client.Text.TextAttach();
        texts.AddTableRows([
            ["3510", "Start Battle"],
            ["2810", "%.f BITs gained."],
            ["1572", "%s Level Up"],
        ]);
        var chat = new ChatLog();
        var state = NewState(new FakeAnimations(effectFrames: 30));
        var session = DummySession();
        var actions = new BattleActions(session, state);
        var handlers = new BattleHandlers(session, state, actions, chat, texts);

        var teamA = new DigimonStatus[5];
        var teamB = new DigimonStatus[5];
        for (int i = 0; i < 5; i++) { teamA[i] = DigimonStatus.Empty; teamB[i] = DigimonStatus.Empty; }
        teamA[0] = MakeDigimon(PlayerSer, "Agumon", species: 1, level: 5, stage: 2, hp: 100, maxHp: 100);
        teamB[0] = MakeDigimon(EnemySer, "Koromon", species: 2, level: 3, stage: 1, hp: 50, maxHp: 50);

        handlers.Handle(new BattleCreateS2CPacket(teamB, teamA));
        handlers.Handle(new BattleRewardBitExpS2CPacket(PlayerSer, 120, 45.0));
        handlers.Handle(new BattleLevelUpS2CPacket(teamA[0] with { Level = 6 }));

        // ✅ 0x00afde90: the BITs wait on the digimon (step 0x0d) until the end counter clears it at 0xf0
        handlers.ShowRewards();
        Assert.Equal(2, chat.Lines.Count);
        handlers.Handle(new BattleEndS2CPacket(BattleEndResult.Victory));
        StepUntil(state, () => state.FinishCounter > BattleState.RewardStepClearAt);
        handlers.ShowRewards();
        Assert.Equal(3, chat.Lines.Count);
        Assert.Equal("Start Battle", chat.Lines[0].Text);
        Assert.Equal("Agumon Level Up", chat.Lines[1].Text);
        Assert.Equal("45 BITs gained.", chat.Lines[2].Text);
    }

    [Fact]
    public void Skill_use_prints_official_0xdc9_chat_line_in_orange_and_card_slash_uses_screen_center_alpha_16()
    {
        var texts = new DRPG.Client.Text.TextAttach();
        texts.AddTableRows([
            ["3525", "'%s' used card %s ."],
            ["3529", "%s used %s skill."],
        ]);
        var skills = DRPG.Client.Startup.DigimonSkillTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["digimon_skill"] = [["90", "1", "0", "공기팡"]],
        }).WithLanguage(System.Text.Encoding.UTF8.GetBytes("90|공기팡|Air Shot\r"));
        var cards = DRPG.Client.Startup.CardInfoTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["card_info"] = [["1001", "Golden Drill X", "1", "1", "ATK", "", "", "", "", "", "", "42"]],
        });
        var chat = new ChatLog();
        var state = NewState(new FakeAnimations(effectFrames: 30));
        var session = DummySession();
        var actions = new BattleActions(session, state, chat, texts);
        var handlers = new BattleHandlers(session, state, actions, chat, texts, skills, cards);

        var skill2 = new DigimonSkill(Id: 90, RequiredLevel: 1, Level: 1);
        var player = MakeDigimon(PlayerSer, "Patamon", species: 54, level: 5, stage: 2, hp: 100, maxHp: 100, vp: 100, skill2: skill2);
        var enemy = MakeDigimon(EnemySer, "Koromon", species: 2, level: 3, stage: 1, hp: 100, maxHp: 100);
        handlers.Handle(new BattleCreateS2CPacket([enemy], [player]));

        var actorEntry = new BattleActionEntry(PlayerSer, 100, 79, 0, 0, 2, 0, CardId0: 1001, 0, 0, 1, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, SkillId: 90,
            CardSlash0: 1));

        var cardLine = Assert.Single(chat.Lines, l => l.Text == "'Patamon' used card Golden Drill X .");
        Assert.Equal((byte)0xa4, cardLine.Red);
        Assert.Equal((byte)0xe5, cardLine.Green);
        Assert.Equal((byte)0xc5, cardLine.Blue);
        Assert.Contains(chat.Lines, l => l.Text == "Patamon used Air Shot skill.");
        var csBlue = Assert.Single(state.Effects, e => e.SpritePath == "Effect\\effect_cardslash_blue.spr");
        Assert.Equal(BattleEffectSpace.ScreenCenter, csBlue.Space);
        Assert.Equal(BattleEffectBlend.Opaque, csBlue.Blend);
        var csLight = Assert.Single(state.Effects, e => e.SpritePath == "Effect\\effect_cardslash_light.spr");
        Assert.Equal(BattleEffectBlend.Additive, csLight.Blend);
        // ✅ 0x00af4f60 line 1974: base = target + 1 = (8, 13); the skill command runs at the next cell centre
        state.Step(0);
        Assert.Equal(BattleCombatant.Run, state.TeamA[0].State);
    }

    [Fact]
    public void CardInfoTable_reads_icon_index_from_column_11_and_applies_language_overlay()
    {
        var table = DRPG.Client.Startup.CardInfoTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["card_info"] =
            [
                ["74", "황금드릴X", "1", "1", "ATK +50%", "", "", "", "", "", "", "42"],
            ],
        }).WithLanguage(System.Text.Encoding.UTF8.GetBytes("74|황금드릴X|Golden Drill X\r"));

        var entry = table.Find(74);
        Assert.NotNull(entry);
        Assert.Equal("Golden Drill X", entry.Name);
        Assert.Equal(42, entry.IconIndex);
        Assert.Equal(42, table.IconIndex(74));
        Assert.Equal(-1, table.IconIndex(9999));
    }

    [Fact]
    public void Capture_validates_stage_level_boss_with_official_chat_errors_and_delays_result_sound()
    {
        var texts = new DRPG.Client.Text.TextAttach();
        texts.AddTableRows([
            ["2863", "Must be Rookie or above."],
            ["2864", "Only In-Training can be captured."],
            ["2865", "Your level is too low."],
            ["2866", "Cannot capture this Digimon."],
            ["2867", "Attempted to tame %d times."],
            ["3490", "Insufficient EVP."],
        ]);
        var chat = new ChatLog();
        var state = NewState(new FakeAnimations(effectFrames: 30));
        var session = DummySession();
        var actions = new BattleActions(session, state, chat, texts);
        var handlers = new BattleHandlers(session, state, actions, chat, texts);

        var player = MakeDigimon(PlayerSer, "Agumon", species: 1, level: 5, stage: 2, hp: 100, maxHp: 100);
        var rookieEnemy = MakeDigimon(EnemySer, "Betamon", species: 3, level: 3, stage: 2, hp: 50, maxHp: 50);
        var inTrainingEnemy = MakeDigimon(StandbySer, "Koromon", species: 2, level: 2, stage: 1, hp: 50, maxHp: 50);
        handlers.Handle(new BattleStartResPacket(BattleSer, BattleType: 1, TeamSide: 2));
        handlers.Handle(new BattleCreateS2CPacket([rookieEnemy, inTrainingEnemy], [player]));

        // Capturing a Rookie enemy prints text[0xb30] (2864)
        actions.ToggleCaptureMode();
        Assert.True(state.CaptureMode);
        actions.ClickEnemy(EnemySer);
        Assert.False(state.CaptureMode);
        Assert.Contains(chat.Lines, l => l.Text == "Only In-Training can be captured.");

        // Capturing a valid In-Training enemy prints text[0xb33] ("Attempted to tame 1 times.") in white (0x00ae90d8)
        actions.ToggleCaptureMode();
        actions.ClickEnemy(StandbySer);
        var attemptLine = Assert.Single(chat.Lines, l => l.Text == "Attempted to tame 1 times.");
        Assert.Equal((byte)0xff, attemptLine.Red);
        Assert.Equal((byte)0xff, attemptLine.Green);
        Assert.Equal((byte)0xff, attemptLine.Blue);

        // Evolving without EVP prints text[0xda2] (3490)
        actions.RequestEvolve(0);
        Assert.Contains(chat.Lines, l => l.Text == "Insufficient EVP.");

        // ✅ S2C 0xB3 plays 0x12 at once; frame 0x15 of the beam shows effect_capture_sucess, "Taming success", sound 0x11,
        // and the captured enemy starts fading out
        state.SetHovered(StandbySer);
        handlers.Handle(new BattleCaptureS2CPacket(Success: true, Tamer: Serial.Empty, Target: inTrainingEnemy, Actor: PlayerSer));
        Assert.True(state.TryDequeueSound(out int firstSfx));
        Assert.Equal(0x12, firstSfx);
        Assert.False(state.TryDequeueSound(out _));
        Assert.Equal(2, state.TeamB.Count);

        StepUntil(state, () => state.Effects.Any(e => e.SpritePath == "Effect\\effect_capture_sucess.spr"));
        var sounds = new List<int>();
        while (state.TryDequeueSound(out int sfx))
            sounds.Add(sfx);
        Assert.Contains(0x11, sounds);
        Assert.True(state.TryDequeueChat(out var captureMsg));
        Assert.Equal("Taming success", captureMsg.Text);
        Assert.Equal(7, state.FindEnemy(StandbySer)!.ActionStep);

        // S2C 0x4F SystemNoticeMessage (type 1 = gray 0xa0,0xa0,0xa0; type 2 = pink 0xff,0x9f,0xec, ✅ 0x00ac393f)
        var chatHandlers = new ChatHandlers(chat, "Tamer", new DRPG.Client.Features.Field.SpeechBubble());
        chatHandlers.Handle(new SystemNoticeMessage(1, "You gained the Title of [First Win]."));
        var titleLine = Assert.Single(chat.Lines, l => l.Text == "You gained the Title of [First Win].");
        Assert.Equal((byte)0xa0, titleLine.Red);
        Assert.Equal((byte)0xa0, titleLine.Green);
        Assert.Equal((byte)0xa0, titleLine.Blue);
    }

    [Fact]
    public void EntityCamera_centers_focal_point_at_800x600_and_widescreen()
    {
        Assert.Equal((250, 206), BattleView.EntityCamera(DRPG.Engine.Rendering.Viewport.Original));
        Assert.Equal((650 - 1536 / 2, 506 - 864 / 2), BattleView.EntityCamera(new DRPG.Engine.Rendering.Viewport(1536, 864)));
    }
}
