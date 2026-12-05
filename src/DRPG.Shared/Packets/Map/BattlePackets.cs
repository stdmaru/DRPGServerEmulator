using DRPG.Shared.Protocol;

namespace DRPG.Shared.Packets.Map;

/// <summary>✅ Action code of <c>0x35</c> (v322; C2S sends <see cref="Choose"/>, S2C replies with the others).</summary>
public enum BattleActionKind : byte
{
    Selected = 1,
    Choose = 2,
    Executed = 3,
    Cleared = 4,
    Failed = 5,
}

/// <summary>✅ Action icon of <c>0x35</c> (v322; <c>0x00b66f60</c>).</summary>
public enum BattleActionIcon : ushort
{
    None = 0,
    Capture = 0x01,
    Summon = 0x02,
    Flee = 0x04,
    Attack = 0x0A,
    Skill1 = 0x0B,
    Skill2 = 0x0C,
    Evolve1 = 0x14,
    Evolve2 = 0x15,
    Evolve3 = 0x16,
}

/// <summary>✅ Battle end result of S2C <c>0x6D</c> (v322; 1 = victory, 2 = defeat or flee).</summary>
public enum BattleEndResult : byte
{
    Victory = 1,
    Defeat = 2,
}

/// <summary>✅ <c>0x62</c> S2C (20 B, v322; <c>0x00afaea0</c>): battle created. Battle serial, battle type (1 = PvE, 2 = PvP), team side (2 = player), u16 0.</summary>
public sealed record BattleStartResPacket(Serial Battle, byte BattleType, byte TeamSide) : ITwoWayPacket<BattleStartResPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleStartRes;
    public static PacketLength Length => PacketLength.Exact(Serial.Length + 4);

    public static BattleStartResPacket Read(PacketReader r)
    {
        var battle = Serial.Read(r);
        var type = r.ReadU8();
        var side = r.ReadU8();
        r.ReadU16();
        return new(battle, type, side);
    }

    public void Write(PacketWriter w)
    {
        Battle.Write(w);
        w.WriteU8(BattleType);
        w.WriteU8(TeamSide);
        w.WriteU16(0);
    }
}

/// <summary>✅ <c>0x62</c> C2S (34 B, v322; <c>0x00afaea0</c>): client echoes the battle serial back. Battle serial + 18 zeros.</summary>
public sealed record BattleConfirmC2SPacket(Serial Battle) : ITwoWayPacket<BattleConfirmC2SPacket>
{
    private const int TrailerLength = 18;
    public static ushort Opcode => (ushort)MapOpcode.BattleStartRes;
    public static PacketLength Length => PacketLength.Exact(Serial.Length + TrailerLength);

    public static BattleConfirmC2SPacket Read(PacketReader r)
    {
        var battle = Serial.Read(r);
        r.Skip(TrailerLength);
        return new(battle);
    }

    public void Write(PacketWriter w)
    {
        Battle.Write(w);
        w.WriteZeros(TrailerLength);
    }
}

/// <summary>✅ <c>0x63</c> S2C (6960 B, v322; <c>0x00afb2a0</c>): initial combatants — 5 Team B (enemies) followed by 5 Team A (player party).</summary>
public sealed record BattleCreateS2CPacket(DigimonStatus[] TeamB, DigimonStatus[] TeamA) : ITwoWayPacket<BattleCreateS2CPacket>
{
    public const int MaxPerSide = 5;
    public static ushort Opcode => (ushort)MapOpcode.BattleCreate;
    public static PacketLength Length => PacketLength.Exact(MaxPerSide * 2 * DigimonStatus.Length);

    public static BattleCreateS2CPacket Read(PacketReader r)
    {
        var teamB = new DigimonStatus[MaxPerSide];
        var teamA = new DigimonStatus[MaxPerSide];
        for (int i = 0; i < MaxPerSide; i++)
            teamB[i] = DigimonStatus.Read(r);
        for (int i = 0; i < MaxPerSide; i++)
            teamA[i] = DigimonStatus.Read(r);
        return new(teamB, teamA);
    }

    public void Write(PacketWriter w)
    {
        WriteTeam(w, TeamB);
        WriteTeam(w, TeamA);
    }

    private static void WriteTeam(PacketWriter w, DigimonStatus[] team)
    {
        for (int i = 0; i < MaxPerSide; i++)
            (i < team.Length ? team[i] : DigimonStatus.Empty).Write(w);
    }
}

/// <summary>✅ <c>0x64</c> S2C (720 B, v322; <c>0x00abf04a</c>): party digimon summoned into battle: u8 side, u8 position, u16 0, u32 0, status block, 16 zeros.</summary>
public sealed record BattleSummonS2CPacket(byte Side, byte Position, DigimonStatus Digimon) : ITwoWayPacket<BattleSummonS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleSummon;
    public static PacketLength Length => PacketLength.Exact(8 + DigimonStatus.Length + 16);

    public static BattleSummonS2CPacket Read(PacketReader r)
    {
        var side = r.ReadU8();
        var position = r.ReadU8();
        r.Skip(6);
        var digimon = DigimonStatus.Read(r);
        r.Skip(16);
        return new(side, position, digimon);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8(Side);
        w.WriteU8(Position);
        w.WriteU16(0);
        w.WriteU32(0);
        Digimon.Write(w);
        w.WriteZeros(16);
    }
}

/// <summary>✅ <c>0x65</c> S2C (16 B, v322; <c>0x00afaae0</c>): digimon that fled the battle.</summary>
public sealed record BattleFleeDigimonS2CPacket(Serial Digimon) : ITwoWayPacket<BattleFleeDigimonS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleFleeDigimon;
    public static PacketLength Length => PacketLength.Exact(Serial.Length);

    public static BattleFleeDigimonS2CPacket Read(PacketReader r) => new(Serial.Read(r));
    public void Write(PacketWriter w) => Digimon.Write(w);
}

/// <summary>✅ <c>0x6A</c> S2C (16 B, v322; <c>0x00abefba</c>): tamer that fled the battle.</summary>
public sealed record BattleFleeTamerS2CPacket(Serial Tamer) : ITwoWayPacket<BattleFleeTamerS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleFleeTamer;
    public static PacketLength Length => PacketLength.Exact(Serial.Length);

    public static BattleFleeTamerS2CPacket Read(PacketReader r) => new(Serial.Read(r));
    public void Write(PacketWriter w) => Tamer.Write(w);
}

/// <summary>✅ One 136-byte combatant entry in S2C <c>0x67</c> (<c>0x00af4f60</c>).</summary>
public sealed record BattleActionEntry(
    Serial Serial, int Hp, int Vp, int Evp, int Gauge, byte AttackType, byte HitResult,
    uint CardId0, uint CardId1, uint CardId2, uint CardRemaining0, uint CardRemaining1, uint CardRemaining2,
    ushort Actions, uint Ec0 = 0, uint Ec1 = 0, uint Ec2 = 0, uint Ec3 = 0,
    uint AttackAttribute0 = 0, uint AttackAttribute1 = 0, uint DefenseAttribute0 = 0, uint DefenseAttribute1 = 0,
    uint AddedAttribute = 0, BossCardPhase[]? BossPhases = null, int AddedValue = 0)
{
    public const int Length = 136;
    public const int BossPhaseCount = 6;
    public const byte AttackMelee = 1, AttackRanged = 2;
    public const byte HitLanded = 1, HitMissed = 3;

    public static readonly BattleActionEntry Empty = new(Serial.Empty, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public bool IsEmpty => Serial == Serial.Empty;

    /// <summary>✅ <c>+0x50..+0x5c</c>: EC attributes (<c>ec_attribute</c>/<c>ec_battle_attribute</c> ids) that fired this action (<c>0x00af4f60</c>).</summary>
    public uint[] EcAttributes => [Ec0, Ec1, Ec2, Ec3];

    public static BattleActionEntry Read(PacketReader r)
    {
        var serial = Serial.Read(r);            // 0..15
        int hp = r.ReadI32();                   // 16
        int vp = r.ReadI32();                   // 20
        int evp = r.ReadI32();                  // 24
        int gauge = r.ReadI32();                // 28
        r.ReadI32();                            // 32
        byte attackType = r.ReadU8();           // 36
        byte hitResult = r.ReadU8();            // 37
        r.Skip(2);                              // 38..39
        uint c0 = r.ReadU32(), c1 = r.ReadU32(), c2 = r.ReadU32();  // 40..51
        uint r0 = r.ReadU32(), r1 = r.ReadU32(), r2 = r.ReadU32();  // 52..63
        uint a0 = r.ReadU32(), a1 = r.ReadU32();  // 64..71: digimon attributes (attribute_us) that fired attacking
        uint d0 = r.ReadU32(), d1 = r.ReadU32();  // 72..79: ... and defending
        uint e0 = r.ReadU32(), e1 = r.ReadU32(), e2 = r.ReadU32(), e3 = r.ReadU32();  // 80..95: EC attributes
        uint added = r.ReadU32();               // 96: added characteristic (add_attribute_us; below 10 000 ×10 000)
        r.Skip(4);                              // 100..103
        int addedValue = r.ReadI32();           // 104: ✅ the HP the added characteristic 3002 recovers (0x00af57b8)
        r.Skip(2);                              // 108..109
        BossCardPhase[]? phases = null;         // 110..133: ✅ (card, phase) × 6 of the Xuanwumon texts (0x00af59ad, 0x00af7d6b)
        for (int i = 0; i < BossPhaseCount; i++)
        {
            var phase = new BossCardPhase(r.ReadU16(), r.ReadI16());
            if (phase.Card == 0 && phase.Phase == 0)
                continue;
            phases ??= new BossCardPhase[BossPhaseCount];
            phases[i] = phase;
        }
        ushort actions = r.ReadU16();           // 134
        return new(serial, hp, vp, evp, gauge, attackType, hitResult, c0, c1, c2, r0, r1, r2, actions, e0, e1, e2, e3, a0, a1, d0, d1, added,
            phases, addedValue);
    }

    public void Write(PacketWriter w)
    {
        Serial.Write(w);
        w.WriteI32(Hp);
        w.WriteI32(Vp);
        w.WriteI32(Evp);
        w.WriteI32(Gauge);
        w.WriteI32(0);
        w.WriteU8(AttackType);
        w.WriteU8(HitResult);
        w.WriteZeros(2);
        w.WriteU32(CardId0);
        w.WriteU32(CardId1);
        w.WriteU32(CardId2);
        w.WriteU32(CardRemaining0);
        w.WriteU32(CardRemaining1);
        w.WriteU32(CardRemaining2);
        w.WriteU32(AttackAttribute0);
        w.WriteU32(AttackAttribute1);
        w.WriteU32(DefenseAttribute0);
        w.WriteU32(DefenseAttribute1);
        w.WriteU32(Ec0);
        w.WriteU32(Ec1);
        w.WriteU32(Ec2);
        w.WriteU32(Ec3);
        w.WriteU32(AddedAttribute);
        w.WriteZeros(4);
        w.WriteI32(AddedValue);
        w.WriteZeros(2);
        for (int i = 0; i < BossPhaseCount; i++)
        {
            var phase = BossPhases is { } phases && i < phases.Length ? phases[i] : default;
            w.WriteU16(phase.Card);
            w.WriteI16(phase.Phase);
        }
        w.WriteU16(Actions);
    }
}

/// <summary>✅ One pair of bytes 110..133 of a <c>0x67</c> entry: a boss card and its phase (1..3).</summary>
public readonly record struct BossCardPhase(ushort Card, short Phase);

/// <summary>
/// ✅ <c>0x67</c> S2C (1372 B, v322; <c>0x00af4f60</c>): result of one battle action.
/// Entries 0..4 are the acting team, 5..9 the other team; followed by acting side (1 = enemy, 2 = player), skill id (0 = basic attack) and 0.
/// </summary>
public sealed record BattleActionResultsS2CPacket(
    BattleActionEntry[] ActingTeam, BattleActionEntry[] OtherTeam, int ActingSide, int SkillId,
    byte CardSlash0 = 0, byte CardSlash1 = 0, byte CardSlash2 = 0, byte DamageFont = 0)
    : ITwoWayPacket<BattleActionResultsS2CPacket>
{
    /// <summary>
    /// ✅ <c>0x00af4f60</c> lines 380-389: the largest of the three Card Slash bytes picks the animation (0 none; 1/2 the
    /// standard slash; 0x0b..0x14 the slash skins).
    /// </summary>
    public byte CardSlashKind => Math.Max(CardSlash0, Math.Max(CardSlash1, CardSlash2));

    public const int SideEnemy = 1, SidePlayer = 2;
    public static ushort Opcode => (ushort)MapOpcode.BattleActionResults;
    public static PacketLength Length => PacketLength.Exact(BattleCreateS2CPacket.MaxPerSide * 2 * BattleActionEntry.Length + 12);

    public static BattleActionResultsS2CPacket Read(PacketReader r)
    {
        var acting = new BattleActionEntry[BattleCreateS2CPacket.MaxPerSide];
        var other = new BattleActionEntry[BattleCreateS2CPacket.MaxPerSide];
        for (int i = 0; i < acting.Length; i++)
            acting[i] = BattleActionEntry.Read(r);
        for (int i = 0; i < other.Length; i++)
            other[i] = BattleActionEntry.Read(r);
        int side = r.ReadI32();
        int skillId = r.ReadI32();
        byte s0 = r.ReadU8(), s1 = r.ReadU8(), s2 = r.ReadU8();   // 1368..1370: Card Slash per slot
        byte font = r.ReadU8();                                    // 1371: damage font (+0x3735)
        return new(acting, other, side, skillId, s0, s1, s2, font);
    }

    public void Write(PacketWriter w)
    {
        WriteTeam(w, ActingTeam);
        WriteTeam(w, OtherTeam);
        w.WriteI32(ActingSide);
        w.WriteI32(SkillId);
        w.WriteU8(CardSlash0);
        w.WriteU8(CardSlash1);
        w.WriteU8(CardSlash2);
        w.WriteU8(DamageFont);
    }

    private static void WriteTeam(PacketWriter w, BattleActionEntry[] team)
    {
        for (int i = 0; i < BattleCreateS2CPacket.MaxPerSide; i++)
            (i < team.Length ? team[i] : BattleActionEntry.Empty).Write(w);
    }
}

/// <summary>✅ <c>0x68</c> S2C (0 B, v322; <c>0x00abe7e0</c>): lock action gauges while an action animation plays.</summary>
public sealed record BattleLockActionBarS2CPacket : ITwoWayPacket<BattleLockActionBarS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleLockActionBar;
    public static PacketLength Length => PacketLength.Exact(0);

    public static BattleLockActionBarS2CPacket Read(PacketReader r) => new();
    public void Write(PacketWriter w) { }
}

/// <summary>✅ <c>0x69</c> S2C (0 B, v322; <c>0x00abe763</c>): action gauges unlocked and filling resumes.</summary>
public sealed record BattleBeginS2CPacket : ITwoWayPacket<BattleBeginS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleBegin;
    public static PacketLength Length => PacketLength.Exact(0);

    public static BattleBeginS2CPacket Read(PacketReader r) => new();
    public void Write(PacketWriter w) { }
}

/// <summary>✅ <c>0x69</c> C2S (46 B, v322; <c>0x00ae9140</c>): client ready (at battle start and after each action animation).</summary>
public sealed record BattleReadyC2SPacket(Serial Battle) : ITwoWayPacket<BattleReadyC2SPacket>
{
    private const int TrailerLength = 30;
    public static ushort Opcode => (ushort)MapOpcode.BattleBegin;
    public static PacketLength Length => PacketLength.Exact(Serial.Length + TrailerLength);

    public static BattleReadyC2SPacket Read(PacketReader r)
    {
        var battle = Serial.Read(r);
        r.Skip(TrailerLength);
        return new(battle);
    }

    public void Write(PacketWriter w)
    {
        Battle.Write(w);
        w.WriteZeros(TrailerLength);
    }
}

/// <summary>✅ <c>0x6B</c> S2C (24 B, v322; <c>0x00afc930</c>): authoritative action gauge sync for one combatant.</summary>
public sealed record BattleActionCooldownS2CPacket(Serial Digimon, int Gauge, int Extra = 0) : ITwoWayPacket<BattleActionCooldownS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleActionCooldown;
    public static PacketLength Length => PacketLength.Exact(Serial.Length + 8);

    public static BattleActionCooldownS2CPacket Read(PacketReader r) => new(Serial.Read(r), r.ReadI32(), r.ReadI32());

    public void Write(PacketWriter w)
    {
        Digimon.Write(w);
        w.WriteI32(Gauge);
        w.WriteI32(Extra);
    }
}

/// <summary>✅ <c>0x6D</c> S2C (1 B, v322; <c>0x00abecd1</c> → <c>0x00ab9df0</c>): battle finished (1 = victory, 2 = defeat/flee).</summary>
public sealed record BattleEndS2CPacket(BattleEndResult Result) : ITwoWayPacket<BattleEndS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleEnd;
    public static PacketLength Length => PacketLength.Exact(1);

    public static BattleEndS2CPacket Read(PacketReader r) => new((BattleEndResult)r.ReadU8());
    public void Write(PacketWriter w) => w.WriteU8((byte)Result);
}

/// <summary>✅ <c>0x6E</c> S2C (32 B, v322; <c>0x00abe88e</c>): EXP and Bits gained (or lost on KO) by one digimon.</summary>
public sealed record BattleRewardBitExpS2CPacket(Serial Digimon, long Exp, double Bits) : ITwoWayPacket<BattleRewardBitExpS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleRewardBitExp;
    public static PacketLength Length => PacketLength.Exact(Serial.Length + 16);

    public static BattleRewardBitExpS2CPacket Read(PacketReader r) => new(Serial.Read(r), r.ReadI64(), r.ReadF64());

    public void Write(PacketWriter w)
    {
        Digimon.Write(w);
        w.WriteI64(Exp);
        w.WriteF64(Bits);
    }
}

/// <summary>✅ <c>0x70</c> S2C (696 B, v322; <c>0x00afb110</c>): digimon levelled up during battle.</summary>
public sealed record BattleLevelUpS2CPacket(DigimonStatus Digimon) : ITwoWayPacket<BattleLevelUpS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleLevelUp;
    public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length);

    public static BattleLevelUpS2CPacket Read(PacketReader r) => new(DigimonStatus.Read(r));
    public void Write(PacketWriter w) => Digimon.Write(w);
}

/// <summary>✅ <c>0x80</c> S2C (696 B, v322): digimon evolved on level up.</summary>
public sealed record DigimonEvolvedS2CPacket(DigimonStatus Digimon) : ITwoWayPacket<DigimonEvolvedS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.DigimonEvolved;
    public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length);

    public static DigimonEvolvedS2CPacket Read(PacketReader r) => new(DigimonStatus.Read(r));
    public void Write(PacketWriter w) => Digimon.Write(w);
}

/// <summary>✅ <c>0x81</c> S2C (720 B, v322): battle evolution triggered when action bar filled.</summary>
public sealed record BattleEvolveS2CPacket(DigimonStatus Digimon) : ITwoWayPacket<BattleEvolveS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleEvolve;
    public static PacketLength Length => PacketLength.Exact(8 + DigimonStatus.Length + 16);

    public static BattleEvolveS2CPacket Read(PacketReader r)
    {
        r.Skip(8);
        var digimon = DigimonStatus.Read(r);
        r.Skip(16);
        return new(digimon);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU64(0);
        Digimon.Write(w);
        w.WriteZeros(16);
    }
}

/// <summary>✅ <c>0x84</c> S2C (696 B, v322; <c>0x00afb1b0</c>): end-of-battle status snapshot for one digimon.</summary>
public sealed record BattleDigimonStatusS2CPacket(DigimonStatus Digimon) : ITwoWayPacket<BattleDigimonStatusS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleDigimonStatus;
    public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length);

    public static BattleDigimonStatusS2CPacket Read(PacketReader r) => new(DigimonStatus.Read(r));
    public void Write(PacketWriter w) => Digimon.Write(w);
}

/// <summary>✅ <c>0x35</c> C2S (50 B, v322; <c>0x00ae89b0</c>/<c>0x00ae8e40</c>/<c>0x00ae9a00</c>): select a battle action.</summary>
public sealed record BattleActionSelectC2SPacket(
    BattleActionKind Action, BattleActionIcon Icon, Serial Requester, Serial Target)
    : ITwoWayPacket<BattleActionSelectC2SPacket>
{
    private const int TrailerLength = 14;
    public static ushort Opcode => (ushort)MapOpcode.BattleActionReq;
    public static PacketLength Length => PacketLength.Exact(4 + 2 * Serial.Length + TrailerLength);

    public static BattleActionSelectC2SPacket Read(PacketReader r)
    {
        var action = (BattleActionKind)r.ReadU8();
        var icon = (BattleActionIcon)r.ReadU16();
        r.ReadU8();
        var requester = Serial.Read(r);
        var target = Serial.Read(r);
        r.Skip(TrailerLength);
        return new(action, icon, requester, target);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8((byte)Action);
        w.WriteU16((ushort)Icon);
        w.WriteU8(0);
        Requester.Write(w);
        Target.Write(w);
        w.WriteZeros(TrailerLength);
    }
}

/// <summary>✅ <c>0x35</c> S2C (36 B, v322; <c>0x00aed390</c>): server confirms, executes, clears or rejects a reserved battle action.</summary>
public sealed record BattleActionResponseS2CPacket(
    BattleActionKind Action, BattleActionIcon Icon, Serial Requester, Serial Target)
    : ITwoWayPacket<BattleActionResponseS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleActionReq;
    public static PacketLength Length => PacketLength.Exact(4 + 2 * Serial.Length);

    public static BattleActionResponseS2CPacket Read(PacketReader r)
    {
        var action = (BattleActionKind)r.ReadU8();
        var icon = (BattleActionIcon)r.ReadU16();
        r.ReadU8();
        return new(action, icon, Serial.Read(r), Serial.Read(r));
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8((byte)Action);
        w.WriteU16((ushort)Icon);
        w.WriteU8(0);
        Requester.Write(w);
        Target.Write(w);
    }
}

/// <summary>✅ <c>0x9E</c> C2S (18 B, v322): request unlocked battle evolution forms for a digimon.</summary>
public sealed record BattleEvolutionListC2SPacket(uint DigimonUid) : ITwoWayPacket<BattleEvolutionListC2SPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.EvolutionList;
    public static PacketLength Length => PacketLength.Exact(18);

    public static BattleEvolutionListC2SPacket Read(PacketReader r)
    {
        var uid = r.ReadU32();
        r.Skip(14);
        return new(uid);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU32(DigimonUid);
        w.WriteZeros(14);
    }
}

/// <summary>✅ <c>0x9E</c> S2C (8 B, v322): unlocked evolution species ids (champion, ultimate, mega; 0 = unavailable).</summary>
public sealed record BattleEvolutionListS2CPacket(ushort Form1, ushort Form2, ushort Form3) : ITwoWayPacket<BattleEvolutionListS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.EvolutionList;
    public static PacketLength Length => PacketLength.Exact(8);

    public static BattleEvolutionListS2CPacket Read(PacketReader r)
    {
        r.Skip(2);
        return new(r.ReadU16(), r.ReadU16(), r.ReadU16());
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8(1);
        w.WriteU8(0);
        w.WriteU16(Form1);
        w.WriteU16(Form2);
        w.WriteU16(Form3);
    }
}

/// <summary>✅ <c>0xA0</c> C2S (98 B, v322; <c>0x00b598c0</c>): equip a card into battle Card Slash slot 0..2.</summary>
public sealed record BattleCardEquipC2SPacket(uint Slot, CardData Card) : ITwoWayPacket<BattleCardEquipC2SPacket>
{
    private const int TrailerLength = 18;
    public static ushort Opcode => (ushort)MapOpcode.BattleCardEquip;
    public static PacketLength Length => PacketLength.Exact(4 + CardData.Length + TrailerLength);

    public static BattleCardEquipC2SPacket Read(PacketReader r)
    {
        var slot = r.ReadU32();
        var card = CardData.Read(r);
        r.Skip(TrailerLength);
        return new(slot, card);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU32(Slot);
        Card.Write(w);
        w.WriteZeros(TrailerLength);
    }
}

/// <summary>✅ <c>0xA1</c> C2S (98 B, v322; <c>0x00b59ef0</c>): unequip a card from battle Card Slash slot 0..2.</summary>
public sealed record BattleCardUnequipC2SPacket(uint Slot) : ITwoWayPacket<BattleCardUnequipC2SPacket>
{
    private const int TrailerLength = 94;
    public static ushort Opcode => (ushort)MapOpcode.BattleCardUnequip;
    public static PacketLength Length => PacketLength.Exact(4 + TrailerLength);

    public static BattleCardUnequipC2SPacket Read(PacketReader r)
    {
        var slot = r.ReadU32();
        r.Skip(TrailerLength);
        return new(slot);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU32(Slot);
        w.WriteZeros(TrailerLength);
    }
}

/// <summary>
/// ✅ <c>0xB1</c> S2C (1252 B, v322; <c>0x00b5c170</c>): the tamer's record and eleven equipment records, at the end of a battle and after
/// an equipment change. u8 class (<c>+0x12df</c>/<c>+0x1c9</c>), u8 0, u16 level (<c>+0x12e0</c>), i32 fame (<c>+0x12e4</c>), i32 EXP
/// (<c>+0x12e8</c>), i32 next (<c>+0x12ec</c>), i32 wins (<c>+0x12f8</c>), i32 battles (<c>+0x12fc</c>), then 108-byte records: the six
/// primary (0x18, 0x84, 0xf0, 0x15c, 0x1c8, 0x234), the digivice (0x2a0), the three spirits (0x30c, 0x378, 0x3e4), 40 bytes
/// (<see cref="Extra"/>: nine i32 to <c>+0x15cc..+0x15ec</c> and three bytes to <c>+0x1300..+0x1302</c>; ❓ their meaning) and the
/// D-ark card (0x478).
/// </summary>
public sealed record TamerRefreshPacket(byte TamerClass, ushort Level, int Fame, int Exp, int ExpToNext, int Wins, int Battles,
    ItemData[] Primary, ItemData Digivice, ItemData[] Spirits, byte[] Extra, ItemData DarkCard) : ITwoWayPacket<TamerRefreshPacket>
{
    public const int TotalLength = 1252, ExtraLength = 40;

    public static ushort Opcode => (ushort)MapOpcode.TamerExp;
    public static PacketLength Length => PacketLength.Exact(TotalLength);

    /// <summary>A refresh with the header only and empty records.</summary>
    public static TamerRefreshPacket Of(ushort level, int exp, int expToNext, byte tamerClass = 1, int fame = 0, int wins = 0, int battles = 0) =>
        new(tamerClass, level, fame, exp, expToNext, wins, battles, Empties(CharacterDataPacket.PrimaryCount), ItemData.Empty,
            Empties(3), new byte[ExtraLength], ItemData.Empty);

    private static ItemData[] Empties(int count) => [.. Enumerable.Repeat(ItemData.Empty, count)];

    public static TamerRefreshPacket Read(PacketReader r)
    {
        var tamerClass = r.ReadU8();
        r.ReadU8();
        var level = r.ReadU16();
        int fame = r.ReadI32(), exp = r.ReadI32(), next = r.ReadI32(), wins = r.ReadI32(), battles = r.ReadI32();
        var primary = new ItemData[CharacterDataPacket.PrimaryCount];
        for (int i = 0; i < primary.Length; i++)
            primary[i] = ItemData.Read(r);
        var digivice = ItemData.Read(r);
        var spirits = new ItemData[3];
        for (int i = 0; i < spirits.Length; i++)
            spirits[i] = ItemData.Read(r);
        var extra = r.ReadBytes(ExtraLength);
        return new(tamerClass, level, fame, exp, next, wins, battles, primary, digivice, spirits, extra, ItemData.Read(r));
    }

    public void Write(PacketWriter w)
    {
        if (Primary.Length != CharacterDataPacket.PrimaryCount || Spirits.Length != 3 || Extra.Length != ExtraLength)
            throw new InvalidOperationException("0xB1 needs 6 primary records, 3 spirits and 40 extra bytes");
        w.WriteU8(TamerClass);
        w.WriteU8(0);
        w.WriteU16(Level);
        w.WriteI32(Fame);
        w.WriteI32(Exp);
        w.WriteI32(ExpToNext);
        w.WriteI32(Wins);
        w.WriteI32(Battles);
        foreach (var item in Primary)
            item.Write(w);
        Digivice.Write(w);
        foreach (var item in Spirits)
            item.Write(w);
        w.WriteBytes(Extra);
        DarkCard.Write(w);
    }
}

/// <summary>✅ <c>0xB2</c> S2C (696 B, v322): periodic HP/VP recovery status block on the field.</summary>
public sealed record DigimonRecoveryS2CPacket(DigimonStatus Digimon) : ITwoWayPacket<DigimonRecoveryS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.RefreshDigimonStatus;
    public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length);

    public static DigimonRecoveryS2CPacket Read(PacketReader r) => new(DigimonStatus.Read(r));
    public void Write(PacketWriter w) => Digimon.Write(w);
}

/// <summary>✅ <c>0xB3</c> S2C (744 B, v322; <c>0x00af9a30</c>): battle capture result (1 = success, 2 = failed).</summary>
public sealed record BattleCaptureS2CPacket(bool Success, Serial Tamer, DigimonStatus Target, Serial Actor)
    : ITwoWayPacket<BattleCaptureS2CPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.BattleCapture;
    public static PacketLength Length => PacketLength.Exact(4 + Serial.Length + 4 + DigimonStatus.Length + 4 + Serial.Length + 4);

    public static BattleCaptureS2CPacket Read(PacketReader r)
    {
        uint result = r.ReadU32();
        var tamer = Serial.Read(r);
        r.ReadU32();
        var target = DigimonStatus.Read(r);
        r.ReadU32();
        var actor = Serial.Read(r);
        r.ReadU32();
        return new(result == 1, tamer, target, actor);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU32(Success ? 1u : 2u);
        Tamer.Write(w);
        w.WriteU32(0);
        Target.Write(w);
        w.WriteU32(0);
        Actor.Write(w);
        w.WriteU32(0);
    }
}

/// <summary>
/// ✅ <c>0xB4</c> C2S (710 B = 696 B <see cref="DigimonStatus"/> + 14 trailing bytes, <c>0x00ada540</c>):
/// sent by the client for each digimon when returning from battle to the field (matches server <c>DigimonInfoRequest</c>).
/// </summary>
public sealed record BattleSingleDigimonC2SPacket(DigimonStatus Digimon) : ITwoWayPacket<BattleSingleDigimonC2SPacket>
{
    public const int TrailingBytes = 14;
    public static ushort Opcode => (ushort)MapOpcode.SingleDigimonInfo;
    public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length + TrailingBytes);

    public static BattleSingleDigimonC2SPacket Read(PacketReader r)
    {
        var status = DigimonStatus.Read(r);
        r.Skip(TrailingBytes);
        return new(status);
    }

    public void Write(PacketWriter w)
    {
        Digimon.Write(w);
        w.WriteZeros(TrailingBytes);
    }
}

/// <summary>✅ <c>0xB4</c> S2C (696 B, v322; <c>0x00b5c8d0</c>): single digimon status block echoed by the server.</summary>
public sealed record BattleSingleDigimonPacket(DigimonStatus Digimon) : ITwoWayPacket<BattleSingleDigimonPacket>
{
    public static ushort Opcode => (ushort)MapOpcode.SingleDigimonInfo;
    public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length);

    public static BattleSingleDigimonPacket Read(PacketReader r) => new(DigimonStatus.Read(r));
    public void Write(PacketWriter w) => Digimon.Write(w);
}
