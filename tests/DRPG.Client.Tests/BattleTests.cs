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

    [Fact]
    public void Full_pve_victory_flow_runs_through_all_phases_and_6_6s_finish_timer()
    {
        var session = DummySession();
        var state = new BattleState();
        var chat = new ChatLog();
        var actions = new BattleActions(session, state);
        var handlers = new BattleHandlers(session, state, actions, chat);

        // 1. S2C 0x62 -> Confirming
        Assert.True(handlers.Handle(new BattleStartResPacket(BattleSer, 1, 2)));
        Assert.Equal(BattlePhase.Confirming, state.Phase);
        Assert.Equal(BattleSer, state.BattleSerial);

        // 2. S2C 0x63 -> Active, PendingBattleMapLoad & NeedsReadyPacket
        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300,
            skill1: new DigimonSkill(144, 1, 3));
        Assert.True(handlers.Handle(new BattleCreateS2CPacket([enemy], [player])));
        Assert.Equal(BattlePhase.Active, state.Phase);
        Assert.True(state.PendingBattleMapLoad);
        Assert.True(state.NeedsReadyPacket);
        Assert.Single(state.TeamA);
        Assert.Single(state.TeamB);
        Assert.Equal(PlayerSer, state.ActiveDigimon?.Serial);

        state.AcknowledgeBattleMapLoaded();
        state.AcknowledgeReadySent();

        // 3. S2C 0x69 unlocks bars; S2C 0x6B syncs ServerGauge (+0x8bc) without jumping visual Gauge (+0xac0)
        Assert.True(handlers.Handle(new BattleBeginS2CPacket()));
        Assert.True(state.BarsUnlocked);
        Assert.True(handlers.Handle(new BattleActionCooldownS2CPacket(PlayerSer, 420)));
        Assert.Equal(420, state.TeamA[0].ServerGauge);

        // 4. S2C 0x35 Selected -> Executed
        Assert.True(handlers.Handle(new BattleActionResponseS2CPacket(BattleActionKind.Selected, BattleActionIcon.Attack, PlayerSer, EnemySer)));
        Assert.Equal(BattleActionIcon.Attack, state.TeamA[0].ReservedIcon);
        Assert.Equal(EnemySer, state.TeamA[0].ReservedTarget);

        // 5. S2C 0x68 locks bars, 0x35 Executed clears reserve, 0x67 deals lethal damage, 0x6E + 0x70 + 0xB1 + 0x84 + 0x6D
        Assert.True(handlers.Handle(new BattleLockActionBarS2CPacket()));
        Assert.False(state.BarsUnlocked);
        Assert.True(handlers.Handle(new BattleActionResponseS2CPacket(BattleActionKind.Executed, BattleActionIcon.None, PlayerSer, Serial.Empty)));
        Assert.Equal(BattleActionIcon.None, state.TeamA[0].ReservedIcon);

        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 0, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        Assert.True(handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0)));
        Assert.Equal(CombatantAnimState.DashToTarget, state.TeamA[0].AnimState);

        // Step through melee run -> attack impact (Hurt -> Dead) -> post-attack pause -> return run -> C2S 0x69
        for (int i = 0; i < 160 && !state.NeedsReadyPacket; i++)
            state.Step((ulong)(i * 33));
        // Finish Hurt -> Dead transition on target if still in Hurt
        for (int i = 0; i < 20 && state.TeamB[0].AnimState == CombatantAnimState.Hurt; i++)
            state.Step((ulong)((160 + i) * 33));
        Assert.False(state.TeamB[0].IsAlive);
        Assert.Equal(CombatantAnimState.Dead, state.TeamB[0].AnimState);
        Assert.True(state.NeedsReadyPacket);
        state.AcknowledgeReadySent();

        Assert.True(handlers.Handle(new BattleRewardBitExpS2CPacket(PlayerSer, 180, 50.0)));
        Assert.True(handlers.Handle(new BattleLevelUpS2CPacket(player with { Level = 13 })));
        Assert.True(handlers.Handle(new BattleTamerExpS2CPacket(5, 10, 30)));
        Assert.True(handlers.Handle(new BattleDigimonStatusS2CPacket(player with { Level = 13 })));
        Assert.True(handlers.Handle(new BattleEndS2CPacket(BattleEndResult.Victory)));

        Assert.Equal(BattlePhase.Finishing, state.Phase);
        Assert.Equal(BattleEndResult.Victory, state.Result);
        Assert.Equal(180, state.TotalExpGained);
        Assert.Equal(50.0, state.TotalBitsGained);
        Assert.Equal(1, state.LevelUpsCount);

        // 6. Step 200 -> 280 shows result banner, -> 398 triggers return to field
        for (int i = 0; i < 80; i++)
            state.Step((ulong)(i * 33));
        Assert.True(state.ResultBannerShown);
        Assert.False(state.ReadyToReturnToField);

        for (int i = 0; i < 120; i++)
            state.Step((ulong)((80 + i) * 33));
        Assert.True(state.ReadyToReturnToField);

        var snapshots = state.CompleteReturnToField();
        Assert.Single(snapshots);
        Assert.Equal(BattlePhase.Inactive, state.Phase);
        Assert.Equal(BattleState.ReturnFadeStart, state.ReturnFadeStep);
        Assert.True(state.ReturnFadeDarkness > 0);
    }

    [Fact]
    public void Capture_summon_flee_and_card_slash_update_state_1_to_1()
    {
        var session = DummySession();
        var state = new BattleState();
        var actions = new BattleActions(session, state);
        var handlers = new BattleHandlers(session, state, actions);

        var enemy = MakeDigimon(EnemySer, "Yuramon", 1, 2, 1, 100, 100);
        var player = MakeDigimon(PlayerSer, "Agumon", 10, 12, 2, 300, 300);
        handlers.Handle(new BattleCreateS2CPacket([enemy], [player]));

        // Summon standby digimon
        var standby = MakeDigimon(StandbySer, "Gabumon", 11, 10, 2, 250, 250);
        handlers.Handle(new BattleSummonS2CPacket(2, 1, standby));
        Assert.Equal(2, state.TeamA.Count);

        // Card Slash equip & activation decrements RemainingCardSlashes from 20 to 19
        var card = new CardData(55, 74, 1, 0, 0, 1, 0, 3, 99, 100, 50, 1, 1, 10, 9999, 0, 0, 0, 0, 0);
        state.EquipBattleCard(0, 0, card);
        var actorEntry = new BattleActionEntry(PlayerSer, 300, 100, 0, 0, BattleActionEntry.AttackMelee, 0, 74, 0, 0, 2, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, 0));
        Assert.Equal(19, state.RemainingCardSlashes);
        Assert.Equal((ushort)2, state.EquippedCards[0]?.Amount);

        // Capture fail increments CapturesUsed, capture success removes enemy at frame 0x15 (step 42, ✅ 0x00a4b1b6)
        handlers.Handle(new BattleCaptureS2CPacket(false, TamerSer, enemy, PlayerSer));
        Assert.Equal(1, state.CapturesUsed);
        Assert.Single(state.TeamB);
        handlers.Handle(new BattleCaptureS2CPacket(true, TamerSer, enemy, PlayerSer));
        Assert.Equal(2, state.CapturesUsed);
        for (int i = 0; i < 42; i++)
            state.Step((ulong)(i * 33));
        Assert.Empty(state.TeamB);

        // Flee marks digimon as fled and cycles active digimon
        handlers.Handle(new BattleFleeDigimonS2CPacket(PlayerSer));
        Assert.True(state.TeamA[0].HasFled);
        Assert.Equal(StandbySer, state.ActiveDigimon?.Serial);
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
    public void Combatant_animation_ids_match_v322_0x007f4080()
    {
        Assert.Equal(0x11, BattleCombatant.AnimationIdFor(CombatantAnimState.Idle, hasBattleIdle: true));
        Assert.Equal(1, BattleCombatant.AnimationIdFor(CombatantAnimState.Idle, hasBattleIdle: false));
        Assert.Equal(0x11, BattleCombatant.AnimationIdFor(CombatantAnimState.PostAttackPause, hasBattleIdle: true));
        Assert.Equal(5, BattleCombatant.AnimationIdFor(CombatantAnimState.WalkIn, hasBattleIdle: true));
        Assert.Equal(4, BattleCombatant.AnimationIdFor(CombatantAnimState.MissDodgeOut, hasBattleIdle: true));
        Assert.Equal(4, BattleCombatant.AnimationIdFor(CombatantAnimState.MissDodgeBack, hasBattleIdle: true));
        Assert.Equal(5, BattleCombatant.AnimationIdFor(CombatantAnimState.DashToTarget, hasBattleIdle: true));
        Assert.Equal(5, BattleCombatant.AnimationIdFor(CombatantAnimState.ReturnToSlot, hasBattleIdle: true));
        Assert.Equal(5, BattleCombatant.AnimationIdFor(CombatantAnimState.Fleeing, hasBattleIdle: true));
        Assert.Equal(6, BattleCombatant.AnimationIdFor(CombatantAnimState.Attacking, hasBattleIdle: true));
        Assert.Equal(7, BattleCombatant.AnimationIdFor(CombatantAnimState.Hurt, hasBattleIdle: true));
        Assert.Equal(8, BattleCombatant.AnimationIdFor(CombatantAnimState.Dead, hasBattleIdle: true));
        Assert.Equal(9, BattleCombatant.AnimationIdFor(CombatantAnimState.Skill1, hasBattleIdle: true));
        Assert.Equal(10, BattleCombatant.AnimationIdFor(CombatantAnimState.Skill2, hasBattleIdle: true));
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
    public void Action_gauge_fills_uniformly_and_is_not_jumped_by_server_0x6B()
    {
        var status = MakeDigimon(PlayerSer, "Agumon", species: 1, level: 10, stage: 2, hp: 100, maxHp: 100, agi: 25);
        var combatant = new BattleCombatant(status, BattleTeamSide.Player, slot: 0, walkIn: false);

        // Prime timer at 1000 ms, then tick at 1016 ms (no tick yet), 1032 ms (1 tick, remainder 2 ms preserved), 1060 ms (2nd tick)
        combatant.UpdateLocalGauge(1000, barsUnlocked: true);
        int expectedStep = BattleCombatant.LocalGaugeStepPer30Ms(10, 25);
        combatant.UpdateLocalGauge(1016, barsUnlocked: true);
        Assert.Equal(0, combatant.Gauge);
        combatant.UpdateLocalGauge(1032, barsUnlocked: true);
        Assert.Equal(expectedStep, combatant.Gauge);

        // S2C 0x6B updates ServerGauge (+0x8bc) without jumping visual Gauge (+0xac0)
        combatant.SyncGauge(500);
        Assert.Equal(500, combatant.ServerGauge);
        Assert.Equal(expectedStep, combatant.Gauge);

        combatant.UpdateLocalGauge(1060, barsUnlocked: true);
        Assert.Equal(expectedStep * 2, combatant.Gauge);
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
        var state = new BattleState();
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

        Assert.Equal(3, chat.Lines.Count);
        Assert.Equal("Start Battle", chat.Lines[0].Text);
        Assert.Equal("45 BITs gained.", chat.Lines[1].Text);
        Assert.Equal("Agumon Level Up", chat.Lines[2].Text);
    }

    [Fact]
    public void Enemy_gauge_is_server_driven_only_and_battle_effects_spawn_for_evo_levelup_and_skills()
    {
        var state = new BattleState();
        var session = DummySession();
        var actions = new BattleActions(session, state);
        var handlers = new BattleHandlers(session, state, actions);

        var skill1 = new DigimonSkill(Id: 144, RequiredLevel: 1, Level: 1);
        var player = MakeDigimon(PlayerSer, "Agumon", species: 1, level: 5, stage: 2, hp: 100, maxHp: 100, vp: 100, skill1: skill1);
        var enemy = MakeDigimon(EnemySer, "Koromon", species: 2, level: 3, stage: 1, hp: 100, maxHp: 100);
        handlers.Handle(new BattleCreateS2CPacket([enemy], [player]));
        handlers.Handle(new BattleBeginS2CPacket());

        // Enemy gauge must NEVER advance client-side; only ServerGauge (+0x8bc) from S2C 0x6B updates it
        var enemyCombatant = state.TeamB[0];
        enemyCombatant.UpdateLocalGauge(1000, barsUnlocked: true);
        enemyCombatant.UpdateLocalGauge(1300, barsUnlocked: true);
        Assert.Equal(0, enemyCombatant.Gauge);
        handlers.Handle(new BattleActionCooldownS2CPacket(EnemySer, 250));
        Assert.Equal(250, enemyCombatant.ServerGauge);

        // Melee skill (AttackType = 1, SkillId = 144) must dash AND queue Skill1 (.ani 9), not basic Attack (.ani 6)
        var actorEntry = new BattleActionEntry(PlayerSer, 100, 79, 0, 0, BattleActionEntry.AttackMelee, 0, 0, 0, 0, 0, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 70, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, SkillId: 144));
        Assert.Equal(CombatantAnimState.DashToTarget, state.TeamA[0].AnimState);

        // Evolution & Level-Up spawn exact v322 effect sprites with exact anchoring/offsets
        handlers.Handle(new BattleEvolveS2CPacket(player with { SpeciesId = 10, Stage = 3 }));
        handlers.Handle(new BattleLevelUpS2CPacket(player with { Level = 6 }));
        var evoEff = Assert.Single(state.Effects, e => e.SpritePath == "Effect\\effect_evolution01.spr");
        Assert.Equal(BattleEffectSpace.WorldOffset, evoEff.Space);
        Assert.Equal(-150, evoEff.OffsetX);
        Assert.Equal(-400, evoEff.OffsetY);
        var lvlEff = Assert.Single(state.Effects, e => e.SpritePath == "Effect\\effect_levelup.spr");
        Assert.Equal(BattleEffectSpace.WorldCentered, lvlEff.Space);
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
        var state = new BattleState();
        var session = DummySession();
        var actions = new BattleActions(session, state, chat, texts);
        var handlers = new BattleHandlers(session, state, actions, chat, texts, skills, cards);

        var skill2 = new DigimonSkill(Id: 90, RequiredLevel: 1, Level: 1);
        var player = MakeDigimon(PlayerSer, "Patamon", species: 54, level: 5, stage: 2, hp: 100, maxHp: 100, vp: 100, skill2: skill2);
        var enemy = MakeDigimon(EnemySer, "Koromon", species: 2, level: 3, stage: 1, hp: 100, maxHp: 100);
        handlers.Handle(new BattleCreateS2CPacket([enemy], [player]));

        var actorEntry = new BattleActionEntry(PlayerSer, 100, 79, 0, 0, 2, 0, CardId0: 1001, 0, 0, 1, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, SkillId: 90));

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
        var airShot = state.TeamA[0].PendingSkillEffect;
        Assert.NotNull(airShot);
        Assert.Equal("Effect\\effect_054_sa2.spr", airShot.SpritePath);
        Assert.Equal(BattleEffectSpace.DirectionalSkillNW, airShot.Space);
        Assert.Equal(8, airShot.SpawnFrame);
        Assert.True(airShot.UseActorPosition);
        // ✅ 0x00af4f60 lines 1974-1983 (base = target + 1 = (8,13)) + 0x00859340 lines 2264-2284 (+3 = (11,16))
        Assert.Equal(CombatantAnimState.DashToTarget, state.TeamA[0].AnimState);
        Assert.Equal(new DRPG.Client.World.Cell(11, 16), state.TeamA[0].Destination);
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
        var state = new BattleState();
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

        // S2C 0xB3 queues throw sound immediately (0x12) and at frame 0x15 (step 42) spawns effect_capture_sucess.spr,
        // queues "Taming success" in yellow, plays win sound (0x11), and removes the captured enemy
        state.SetHovered(StandbySer);
        handlers.Handle(new BattleCaptureS2CPacket(Success: true, Tamer: Serial.Empty, Target: inTrainingEnemy, Actor: PlayerSer));
        Assert.True(state.TryDequeueSound(out int firstSfx));
        Assert.Equal(0x12, firstSfx);
        Assert.False(state.TryDequeueSound(out _));
        Assert.Equal(2, state.TeamB.Count);

        for (int i = 0; i < 42; i++)
            state.Step((ulong)(i * 33));
        Assert.True(state.TryDequeueSound(out int secondSfx));
        Assert.Equal(0x11, secondSfx);
        Assert.True(state.TryDequeueChat(out var captureMsg));
        Assert.Equal("Taming success", captureMsg.Text);
        Assert.Contains(state.Effects, e => e.SpritePath == "Effect\\effect_capture_sucess.spr");
        Assert.Single(state.TeamB);
        Assert.Equal(Serial.Empty, state.HoveredCombatant);

        // S2C 0x4F SystemNoticeMessage (type 1 = gray 0xa0,0xa0,0xa0; type 2 = pink 0xff,0x9f,0xec, ✅ 0x00ac393f)
        var chatHandlers = new ChatHandlers(chat, "Tamer", new DRPG.Client.Features.Field.SpeechBubble());
        chatHandlers.Handle(new SystemNoticeMessage(1, "You gained the Title of [First Win]."));
        var titleLine = Assert.Single(chat.Lines, l => l.Text == "You gained the Title of [First Win].");
        Assert.Equal((byte)0xa0, titleLine.Red);
        Assert.Equal((byte)0xa0, titleLine.Green);
        Assert.Equal((byte)0xa0, titleLine.Blue);
    }

    [Fact]
    public void Card_slash_pauses_combatant_attack_until_screen_effect_finishes()
    {
        var state = new BattleState();
        var session = DummySession();
        var actions = new BattleActions(session, state);
        var handlers = new BattleHandlers(session, state, actions);

        var player = MakeDigimon(PlayerSer, "Agumon", species: 1, level: 5, stage: 2, hp: 100, maxHp: 100);
        var enemy = MakeDigimon(EnemySer, "Koromon", species: 2, level: 3, stage: 1, hp: 100, maxHp: 100);
        handlers.Handle(new BattleCreateS2CPacket([enemy], [player]));
        // Walk combatants to home slots first
        for (int i = 0; i < 40; i++)
            state.Step((ulong)(i * 33));

        int startX = state.TeamA[0].WorldX;
        var actorEntry = new BattleActionEntry(PlayerSer, 100, 100, 0, 0, BattleActionEntry.AttackMelee, 0, CardId0: 74, 0, 0, 1, 0, 0, 1);
        var targetEntry = new BattleActionEntry(EnemySer, 60, 0, 0, 0, 0, BattleActionEntry.HitLanded, 0, 0, 0, 0, 0, 0, 0);
        handlers.Handle(new BattleActionResultsS2CPacket([actorEntry], [targetEntry], BattleActionResultsS2CPacket.SidePlayer, SkillId: 0));

        Assert.True(state.IsCardSlashPlaying);
        // Stepping while Card Slash is playing must keep the attacker paused at its slot
        for (int i = 0; i < 10; i++)
            state.Step((ulong)(2000 + i * 33));
        Assert.Equal(startX, state.TeamA[0].WorldX);

        // Once Card Slash finishes (32 steps headless cap), the attacker resumes dashing toward the enemy
        for (int i = 0; i < 30; i++)
            state.Step((ulong)(3000 + i * 33));
        Assert.False(state.IsCardSlashPlaying);
        Assert.NotEqual(startX, state.TeamA[0].WorldX);
    }

    [Fact]
    public void EntityCamera_centers_focal_point_at_800x600_and_widescreen()
    {
        Assert.Equal((250, 206), BattleView.EntityCamera(DRPG.Engine.Rendering.Viewport.Original));
        Assert.Equal((650 - 1536 / 2, 506 - 864 / 2), BattleView.EntityCamera(new DRPG.Engine.Rendering.Viewport(1536, 864)));
    }
}
