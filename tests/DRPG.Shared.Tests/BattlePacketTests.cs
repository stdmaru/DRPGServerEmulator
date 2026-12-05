using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Shared.Tests;

public sealed class BattlePacketTests
{
    private static readonly Serial S1 = new(0x0102030405060708UL, 0x090A0B0C0D0E0F10UL);
    private static readonly Serial S2 = new(0x1112131415161718UL, 0x191A1B1C1D1E1F20UL);
    private static readonly Serial S3 = new(0x2122232425262728UL, 0x292A2B2C2D2E2F30UL);

    private static DigimonStatus SampleDigimon(Serial serial, string name = "Agumon", ushort level = 12) => new(
        Uid: 42, Serial: serial, SpeciesId: 10, UnlockedStage: 2, Name: name, Level: level,
        Str: 30, Agi: 25, Con: 20, Int: 15, Stage: 2, Attribute: 1, ElementMask: 1,
        Hp: 350, Vp: 120, Evp: 50, Atk: 180, Def: 90, Br: 200, Unknown216: 0x80000000,
        Exp: 1200, MaxActionGauge: 500, MaxHp: 400, MaxVp: 150, MaxEvp: 100, Unknown252: 100000,
        ExpToNextLevel: 5000, TotalWins: 5, TotalBattles: 6, AbilityPoints: 2, SkillPoints: 1,
        Skill1: new DigimonSkill(144, 1, 3), Skill2: new DigimonSkill(145, 11, 1),
        GaugePerStep: 116, Owner: 0, Unknown312: 0, TitleId: 0, TitleActive: 0,
        TitleStr: 0, TitleAgi: 0, TitleCon: 0, TitleInt: 0);

    private static CardData SampleCard() => new(
        Uid: 777, CardId: 74, Type: 1, SubType: 0, Flag19: 0, Trigger: 1, Restriction: 0, Amount: 10,
        Stack: 99, BuyPrice: 1000, SellPrice: 500, EffectDuration: 1, EffectCode: 10, EffectValue: 25,
        Unknown64: 9999, CoinPrice: 0, LadderPrice: 0, Flag72: 0, Flag73: 0, Flag75: 0);

    private static T RoundTrip<T>(T packet, int expectedBytes) where T : ITwoWayPacket<T>
    {
        var payload = TwoWayPacket.EncodePayload(packet);
        Assert.Equal(expectedBytes, payload.Length);
        return ClientPacket.Parse<T>(payload);
    }

    [Fact]
    public void BattleStartRes_and_confirm_round_trip()
    {
        var res = RoundTrip(new BattleStartResPacket(S1, 1, 2), 20);
        Assert.Equal(S1, res.Battle);
        Assert.Equal(1, res.BattleType);
        Assert.Equal(2, res.TeamSide);

        var confirm = RoundTrip(new BattleConfirmC2SPacket(S1), 34);
        Assert.Equal(S1, confirm.Battle);
    }

    [Fact]
    public void BattleCreate_round_trips_both_teams()
    {
        var enemy = SampleDigimon(S1, "Yuramon", 2);
        var player = SampleDigimon(S2, "Agumon", 12);
        var packet = new BattleCreateS2CPacket(
            [enemy, DigimonStatus.Empty, DigimonStatus.Empty, DigimonStatus.Empty, DigimonStatus.Empty],
            [player, DigimonStatus.Empty, DigimonStatus.Empty, DigimonStatus.Empty, DigimonStatus.Empty]);

        var parsed = RoundTrip(packet, 6960);
        Assert.Equal("Yuramon", parsed.TeamB[0].Name);
        Assert.Equal("Agumon", parsed.TeamA[0].Name);
        Assert.True(parsed.TeamB[1].IsEmpty);
        Assert.True(parsed.TeamA[1].IsEmpty);
    }

    [Fact]
    public void BattleActionResults_round_trips_entries_cards_and_skill()
    {
        var actor = new BattleActionEntry(S1, 350, 90, 50, 0, BattleActionEntry.AttackRanged, 0,
            74, 0, 0, 9, 0, 0, 3);
        var target = new BattleActionEntry(S2, 120, 40, 0, 210, 0, BattleActionEntry.HitLanded,
            0, 0, 0, 0, 0, 0, 1);

        var packet = new BattleActionResultsS2CPacket([actor with { Ec1 = 0xa8, BossPhases = [default, new BossCardPhase(0x24e, 2)] }], [target], BattleActionResultsS2CPacket.SidePlayer, 144,
            CardSlash0: 1, CardSlash2: 0x0c, DamageFont: 7);
        var parsed = RoundTrip(packet, 1372);

        Assert.Equal((byte)0x0c, parsed.CardSlashKind);
        Assert.Equal((byte)7, parsed.DamageFont);
        Assert.Equal([0u, 0xa8u, 0u, 0u], parsed.ActingTeam[0].EcAttributes);
        Assert.Equal(new BossCardPhase(0x24e, 2), parsed.ActingTeam[0].BossPhases![1]);   // ✅ bytes 114..117
        Assert.Null(parsed.OtherTeam[0].BossPhases);

        Assert.Equal(BattleActionResultsS2CPacket.SidePlayer, parsed.ActingSide);
        Assert.Equal(144, parsed.SkillId);
        Assert.Equal(S1, parsed.ActingTeam[0].Serial);
        Assert.Equal(BattleActionEntry.AttackRanged, parsed.ActingTeam[0].AttackType);
        Assert.Equal(74u, parsed.ActingTeam[0].CardId0);
        Assert.Equal(9u, parsed.ActingTeam[0].CardRemaining0);
        Assert.Equal(S2, parsed.OtherTeam[0].Serial);
        Assert.Equal(BattleActionEntry.HitLanded, parsed.OtherTeam[0].HitResult);
        Assert.Equal(120, parsed.OtherTeam[0].Hp);
    }

    [Fact]
    public void BattleActionSelect_and_Response_round_trip()
    {
        var req = RoundTrip(new BattleActionSelectC2SPacket(BattleActionKind.Choose, BattleActionIcon.Skill1, S1, S2), 50);
        Assert.Equal(BattleActionKind.Choose, req.Action);
        Assert.Equal(BattleActionIcon.Skill1, req.Icon);
        Assert.Equal(S1, req.Requester);
        Assert.Equal(S2, req.Target);

        var res = RoundTrip(new BattleActionResponseS2CPacket(BattleActionKind.Selected, BattleActionIcon.Skill1, S1, S2), 36);
        Assert.Equal(BattleActionKind.Selected, res.Action);
        Assert.Equal(BattleActionIcon.Skill1, res.Icon);
    }

    [Fact]
    public void Sync_flee_summon_end_reward_and_status_packets_round_trip()
    {
        RoundTrip(new BattleLockActionBarS2CPacket(), 0);
        RoundTrip(new BattleBeginS2CPacket(), 0);
        Assert.Equal(S1, RoundTrip(new BattleReadyC2SPacket(S1), 46).Battle);

        var cd = RoundTrip(new BattleActionCooldownS2CPacket(S1, 320, 0), 24);
        Assert.Equal(320, cd.Gauge);

        var summon = RoundTrip(new BattleSummonS2CPacket(2, 1, SampleDigimon(S2, "Gabumon", 10)), 720);
        Assert.Equal(1, summon.Position);
        Assert.Equal("Gabumon", summon.Digimon.Name);

        Assert.Equal(S1, RoundTrip(new BattleFleeDigimonS2CPacket(S1), 16).Digimon);
        Assert.Equal(S2, RoundTrip(new BattleFleeTamerS2CPacket(S2), 16).Tamer);
        Assert.Equal(BattleEndResult.Victory, RoundTrip(new BattleEndS2CPacket(BattleEndResult.Victory), 1).Result);

        var reward = RoundTrip(new BattleRewardBitExpS2CPacket(S1, 250, 120.0), 32);
        Assert.Equal(250, reward.Exp);
        Assert.Equal(120.0, reward.Bits);

        Assert.Equal("Agumon", RoundTrip(new BattleLevelUpS2CPacket(SampleDigimon(S1)), 696).Digimon.Name);
        Assert.Equal("Greymon", RoundTrip(new DigimonEvolvedS2CPacket(SampleDigimon(S1, "Greymon", 21)), 696).Digimon.Name);
        Assert.Equal("Greymon", RoundTrip(new BattleEvolveS2CPacket(SampleDigimon(S1, "Greymon", 21)), 720).Digimon.Name);
        Assert.Equal("Agumon", RoundTrip(new BattleDigimonStatusS2CPacket(SampleDigimon(S1)), 696).Digimon.Name);
        Assert.Equal("Agumon", RoundTrip(new DigimonRecoveryS2CPacket(SampleDigimon(S1)), 696).Digimon.Name);
        Assert.Equal("Agumon", RoundTrip(new BattleSingleDigimonPacket(SampleDigimon(S1)), 696).Digimon.Name);
    }

    [Fact]
    public void Capture_cards_evolution_list_and_tamer_exp_round_trip()
    {
        var capture = RoundTrip(new BattleCaptureS2CPacket(true, S1, SampleDigimon(S2, "Koromon", 1), S3), 744);
        Assert.True(capture.Success);
        Assert.Equal(S1, capture.Tamer);
        Assert.Equal("Koromon", capture.Target.Name);
        Assert.Equal(S3, capture.Actor);

        var equip = RoundTrip(new BattleCardEquipC2SPacket(1, SampleCard()), 98);
        Assert.Equal(1u, equip.Slot);
        Assert.Equal(74u, equip.Card.CardId);

        var unequip = RoundTrip(new BattleCardUnequipC2SPacket(2), 98);
        Assert.Equal(2u, unequip.Slot);

        Assert.Equal(42u, RoundTrip(new BattleEvolutionListC2SPacket(42), 18).DigimonUid);
        var evoList = RoundTrip(new BattleEvolutionListS2CPacket(11, 22, 33), 8);
        Assert.Equal((11, 22, 33), (evoList.Form1, evoList.Form2, evoList.Form3));

        var tamerExp = RoundTrip(TamerRefreshPacket.Of(15, 40, 80), 1252);
        Assert.Equal(15, tamerExp.Level);
        Assert.Equal(40, tamerExp.Exp);
        Assert.Equal(80, tamerExp.ExpToNext);

        // ✅ 0x00b5c170: u8 class, u8 0, u16 level, fame, EXP, next, wins, battles, then the records at 0x18 … 0x478
        var full = TamerRefreshPacket.Of(15, 40, 80, tamerClass: 2, fame: 7, wins: 3, battles: 5);
        full.Primary[1] = ItemData.Empty with { Uid = 21, ItemId = 107 };
        full = full with { Digivice = ItemData.Empty with { Uid = 22, ItemId = 442 }, DarkCard = ItemData.Empty with { Uid = 23, ItemId = 9 } };
        full.Spirits[2] = ItemData.Empty with { Uid = 24, ItemId = 24507 };
        var payload = TwoWayPacket.EncodePayload(full);
        Assert.Equal(2, payload[0]);
        Assert.Equal(15, BitConverter.ToUInt16(payload, 2));
        Assert.Equal((7, 40, 80, 3, 5), (BitConverter.ToInt32(payload, 4), BitConverter.ToInt32(payload, 8), BitConverter.ToInt32(payload, 12),
            BitConverter.ToInt32(payload, 16), BitConverter.ToInt32(payload, 20)));
        Assert.Equal(21u, BitConverter.ToUInt32(payload, 0x84));
        Assert.Equal(22u, BitConverter.ToUInt32(payload, 0x2a0));
        Assert.Equal(24u, BitConverter.ToUInt32(payload, 0x3e4));
        Assert.Equal(23u, BitConverter.ToUInt32(payload, 0x478));
        var back = RoundTrip(full, 1252);
        Assert.Equal((2, 7, 3, 5, 107u, 442u, 24507u, 9u), (back.TamerClass, back.Fame, back.Wins, back.Battles, back.Primary[1].ItemId,
            back.Digivice.ItemId, back.Spirits[2].ItemId, back.DarkCard.ItemId));
    }

    [Fact]
    public void Truncated_battle_packets_throw_PacketFormatException()
    {
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<BattleStartResPacket>(new byte[5]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<BattleCreateS2CPacket>(new byte[100]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<BattleActionResultsS2CPacket>(new byte[50]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<BattleCaptureS2CPacket>(new byte[20]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<BattleEndS2CPacket>(Array.Empty<byte>()));
    }
}
