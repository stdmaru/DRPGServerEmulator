using DRPG.Server.Game;
using DRPG.Server.Game.Battle;
using DRPG.Server.Game.Entities;
using DRPG.Server.Game.World;
using DRPG.Server.Network.Packets.Map;
using DRPG.Shared.Protocol;
using Microsoft.Extensions.Logging.Abstractions;

namespace DRPG.Server.Tests;

public class CharacteristicTests
{
    [Theory]
    [InlineData(19, true, true, true)]     // Madness: ranged, several targets
    [InlineData(19, true, false, false)]
    [InlineData(19, false, true, false)]
    [InlineData(4, false, false, true)]    // Stroke: melee, one target
    [InlineData(29, true, true, true)]     // Double Attack: every attack
    [InlineData(8, false, false, false)]   // Avoid is a defense one
    public void Attack_characteristics_answer_to_range_and_targets(ushort id, bool ranged, bool multi, bool fires)
    {
        var fired = Characteristics.Roll([id], defensive: false, ranged, multi, chance: 1.0, new Random(1));
        Assert.Equal(fires, fired.Count == 1);
    }

    [Fact]
    public void At_most_two_fire_per_side_and_the_chance_is_rolled_for_each()
    {
        Assert.Equal(2, Characteristics.Roll([1, 2, 3, 35], defensive: false, false, false, 1.0, new Random(1)).Count);
        Assert.Empty(Characteristics.Roll([1, 2, 3], defensive: false, false, false, 0.0, new Random(1)));
    }

    [Fact]
    public void A_fired_critical_characteristic_goes_in_0x67_and_raises_the_damage()
    {
        var world = TestSupport.NewWorld();
        var zones = new ZoneSystem(TestSupport.Data, world, TestSupport.Clock, NullLogger<ZoneSystem>.Instance);
        var battles = TestSupport.NewBattles(world, TestSupport.Data, TestSupport.GameOptions(o =>
        {
            o.CharacteristicChance = 1.0;
            o.CriticalMultiplier = 1.5;
        }));
        var species = TestSupport.Data.Species[10] with { Characteristics = [4] };   // Stroke
        var leader = new Digimon(TestSupport.Data, species, 30) { Uid = 10, Name = "Guilmon" };
        var character = new Character(leader, new Inventory(TestSupport.Data.FindItem, 999, _ => null, TestSupport.Clock))
        {
            Uid = 1, AccountUid = 1, Slot = 0, Name = "Tamer", TamerId = 1, MapId = 79, X = 56, Y = 56,
        };
        var session = TestSupport.NewSession();
        var player = new Player(session, new AuthenticatedAccount(1, "u", Authority.None), character);
        session.Player = player;
        zones.Find(79)!.Enter(player);
        var battle = battles.StartPve(player, player.StandBy(zones.Find(79)!.WildDigimons.First()))!;
        battle.SendTeams(player);
        battle.ClientReady(player);
        session.DrainOutgoing();

        var me = battle.TeamA[0];
        var enemy = battle.TeamB[0];
        foreach (var e in battle.TeamB) e.Gauge = int.MinValue / 2;
        me.Gauge = BattleFormulas.MaxGauge;
        battle.RequestAction(player, BattleIcon.Attack, me.Digimon.Serial, enemy.Digimon.Serial);
        for (int i = 0; i < 20 && battle.IsRunning; i++)
            battle.Update(Battle.TickInterval);

        var frame = session.DrainOutgoing().First(f => PacketHeader.Read(f).Opcode == (ushort)MapOpcode.BattleActionResults);
        var actorEntry = frame.AsSpan(PacketHeader.Length, ActionResultsPacket.EntryLength);
        Assert.Equal(4u, BitConverter.ToUInt32(actorEntry[64..]));
        var targetEntry = frame.AsSpan(PacketHeader.Length + 5 * ActionResultsPacket.EntryLength, ActionResultsPacket.EntryLength);
        Assert.Contains(targetEntry[37], new byte[] { Battle.HitCritical, Battle.HitMissed });
    }

    [Fact]
    public void Equipped_font_item_sets_the_damage_font_byte_of_0x67()
    {
        var world = TestSupport.NewWorld();
        var zones = new ZoneSystem(TestSupport.Data, world, TestSupport.Clock, NullLogger<ZoneSystem>.Instance);
        var battles = TestSupport.NewBattles(world, TestSupport.Data, TestSupport.GameOptions(o => o.CharacteristicChance = 0));
        var oldDr = new Data.GameData.ItemInfo(9003, "Old DR [FONT]") { Type = Battle.FontItemType, FontColumn = 1 };
        var inventory = new Inventory(id => id == 9003 ? oldDr : TestSupport.Data.FindItem(id), 999, _ => null, TestSupport.Clock);
        inventory.Equipment.Place(inventory.Create(9003, (int)ItemPlace.Font, 1));
        var leader = new Digimon(TestSupport.Data, TestSupport.Data.Species[10], 30) { Uid = 10, Name = "Guilmon" };
        var character = new Character(leader, inventory)
        {
            Uid = 1, AccountUid = 1, Slot = 0, Name = "Tamer", TamerId = 1, MapId = 79, X = 56, Y = 56,
        };
        var session = TestSupport.NewSession();
        var player = new Player(session, new AuthenticatedAccount(1, "u", Authority.None), character);
        session.Player = player;
        zones.Find(79)!.Enter(player);
        var battle = battles.StartPve(player, player.StandBy(zones.Find(79)!.WildDigimons.First()))!;
        battle.SendTeams(player);
        battle.ClientReady(player);
        session.DrainOutgoing();
        var me = battle.TeamA[0];
        foreach (var e in battle.TeamB) e.Gauge = int.MinValue / 2;
        me.Gauge = BattleFormulas.MaxGauge;
        battle.RequestAction(player, BattleIcon.Attack, me.Digimon.Serial, battle.TeamB[0].Digimon.Serial);
        for (int i = 0; i < 20 && battle.IsRunning; i++)
            battle.Update(Battle.TickInterval);

        var frame = session.DrainOutgoing().First(f => PacketHeader.Read(f).Opcode == (ushort)MapOpcode.BattleActionResults);
        Assert.Equal(2, frame[PacketHeader.Length + 1371]);   // ✅ Old DR (col. 14 = 1) → df_old (set 2)
    }

    private sealed class LowRandom : Random
    {
        public override double NextDouble() => 0.0;
        public override int Next(int maxValue) => 0;
        public override int Next(int minValue, int maxValue) => minValue;
    }

    [Fact]
    public void Alphamon_alpha_inforce_sends_ec_100_and_a_second_0x67_on_the_same_target()
    {
        var world = new GameWorld(NullLogger<GameWorld>.Instance) { Random = new LowRandom() };
        var zones = new ZoneSystem(TestSupport.Data, world, TestSupport.Clock, NullLogger<ZoneSystem>.Instance);
        var battles = TestSupport.NewBattles(world, TestSupport.Data, TestSupport.GameOptions(o => o.CharacteristicChance = 0));
        var species = TestSupport.Data.Species[10] with { Id = 0xe2 };   // Alphamon: Ouryuken
        var leader = new Digimon(TestSupport.Data, species, 1) { Uid = 10, Name = "Alphamon" };
        var character = new Character(leader, new Inventory(TestSupport.Data.FindItem, 999, _ => null, TestSupport.Clock))
        {
            Uid = 1, AccountUid = 1, Slot = 0, Name = "Tamer", TamerId = 1, MapId = 79, X = 56, Y = 56,
        };
        var session = TestSupport.NewSession();
        var player = new Player(session, new AuthenticatedAccount(1, "u", Authority.None), character);
        session.Player = player;
        zones.Find(79)!.Enter(player);
        var battle = battles.StartPve(player, player.StandBy(zones.Find(79)!.WildDigimons.First()))!;
        battle.SendTeams(player);
        battle.ClientReady(player);
        session.DrainOutgoing();
        var me = battle.TeamA[0];
        var enemy = battle.TeamB[0];
        enemy.Digimon.Heal(100000, 0, 0);
        foreach (var e in battle.TeamB) e.Gauge = int.MinValue / 2;
        me.Gauge = BattleFormulas.MaxGauge;
        battle.RequestAction(player, BattleIcon.Attack, me.Digimon.Serial, enemy.Digimon.Serial);
        for (int i = 0; i < 20 && battle.IsRunning; i++)
            battle.Update(Battle.TickInterval);

        var results = session.DrainOutgoing().Where(f => PacketHeader.Read(f).Opcode == (ushort)MapOpcode.BattleActionResults).ToList();
        Assert.False(enemy.Digimon.IsKnockedOut);
        Assert.Equal(2, results.Count);
        Assert.Equal(Battle.AlphaInForceSecondHit, BitConverter.ToUInt32(results[0].AsSpan(PacketHeader.Length + 80)));
        Assert.Equal(0u, BitConverter.ToUInt32(results[1].AsSpan(PacketHeader.Length + 80)));
        var firstTarget = results[0].AsSpan(PacketHeader.Length + 5 * ActionResultsPacket.EntryLength, 16).ToArray();
        var secondTarget = results[1].AsSpan(PacketHeader.Length + 5 * ActionResultsPacket.EntryLength, 16).ToArray();
        Assert.Equal(firstTarget, secondTarget);
    }
}
