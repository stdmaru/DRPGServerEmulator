using DRPG.Client.Features.Chat;
using DRPG.Client.Net;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// Handles all battle S2C packets and updates <see cref="BattleState"/> and the mirrored party snapshot
/// (✅ v322 <c>0x00afaea0</c>, <c>0x00afb2a0</c>, <c>0x00af4f60</c>, <c>0x00aed390</c>, <c>0x00afc930</c>,
/// <c>0x00af9a30</c>, <c>0x00afaae0</c>, <c>0x00ab9df0</c>, <c>0x00afb110</c>, <c>0x00afb1b0</c>, <c>0x00b5c8d0</c>).
/// </summary>
public sealed class BattleHandlers(
    WorldSession session,
    BattleState state,
    BattleActions actions,
    ChatLog? chat = null,
    TextAttach? texts = null,
    DigimonSkillTable? skills = null,
    CardInfoTable? cards = null,
    CharacteristicTable? characteristics = null,
    PatternMessageTable? patternMessages = null)
{
    // ✅ GameSceneSounds IDs (0x00b4bab0)
    private const int SoundCardSlash = 5;       // effect_slash
    private const int SoundBitRinging = 0x0d;   // BIT_Ringing
    private const int SoundLevelUp = 0x15;      // be_levelup

    // ✅ Official text.bin IDs (0x00afc404, 0x00af6091, 0x00af7043, 0x00aed390, 0x00afde90, 0x0085d3c0)
    private const int TextBattleStart = 0xdb6;
    private const int TextCardUsed = 0xdc5;
    private const int TextSkillUsed = 0xdc9;
    private const int TextActionFailed = 0xf66;
    private const int TextBitsGained = 0xafa;
    private const int TextLevelUp = 0x624;
    private const int TextBattleFled = 0xbb1;
    // ✅ 0x00abecd1: S2C 0x6D above 3 ("Battle was finished abnormally.", "Please inquire…", "We need to judge…")
    private const int TextAbnormalEnd = 0xbae, TextAbnormalInquire = 0xb2a, TextAbnormalJudge = 0xbb0;

    // ✅ 0x00af4f60 lines 1070-1090: cards that change the actor's gauge
    private const uint CardJumperRom = 0x34;
    private static bool IsHasteCard(uint card) => card is 0x51 or 0x77 or 0x2711 or 0x2712;

    // ✅ 0x00af4f60 lines 879-891: boss cards whose next 0x67 is kept in B (Marionete 0x254, Piemon 0x298, Apocalymon 0x2a0)
    private static bool IsBossComboCard(uint card) => card is 0x254 or 0x298 or 0x2a0;

    // ✅ 0x00af4f60 lines 1373-1430: EC attributes (ec_battle_attribute / ec_attribute ids) that fill gauges
    private const uint EcQuick = 0x11, EcUlforce = 0x27, EcFastestSpeed = 0xa8;

    // ✅ 0x00af4f60 lines 2598-2614: attack attributes (attribute_us) that turn a landed hit into CRIT or special
    private const uint AttributeDoubleAttack = 0x1d;
    private static bool IsCriticalAttribute(uint attribute) => attribute is 0x04 or 0x0c or 0x14;   // Stroke, Sniping, Sharpshooter
    private const uint AttributeNone = 100;

    // ✅ 0x00af4f60: "%s's characteristic %s is activated." — actor (0x7c, 0xff, 0), target (0x7c, 0xfc, 0)
    private const int TextCharacteristic = 0xdb8;
    private const byte CharacteristicRed = 0x7c, ActorGreen = 0xff, TargetGreen = 0xfc;

    // ✅ 0x00af4f60 lines 1333-1430 / 2856-2900: exclusive characteristics with their own handling
    private const uint EcAlphaInForceTest = 100, EcAlphaInForce = 0x14, EcTargetNone = 0x65;
    private static bool IsGreed(uint ec) => ec is 0x34 or 0x3b or 0x70;
    private static bool IsSloth(uint ec) => ec is 0x02 or 0x3a;

    public bool Handle(object packet)
    {
        switch (packet)
        {
            case BattleStartResPacket start:
                OnBattleStart(start);
                return true;
            case BattleCreateS2CPacket create:
                OnBattleCreate(create);
                return true;
            case BattleSummonS2CPacket summon:
                OnSummon(summon);
                return true;
            case BattleFleeDigimonS2CPacket fleeDigimon:
                OnFleeDigimon(fleeDigimon);
                return true;
            case BattleFleeTamerS2CPacket:
                return true;
            case BattleActionResponseS2CPacket action:
                OnActionResponse(action);
                return true;
            case BattleLockActionBarS2CPacket:
                state.LockBars();
                return true;
            case BattleBeginS2CPacket:
                state.UnlockBars();
                return true;
            case BattleActionCooldownS2CPacket cooldown:
                state.Find(cooldown.Digimon)?.SyncGauge(cooldown.Gauge);
                return true;
            case BattleActionResultsS2CPacket results:
                OnActionResults(results);
                return true;
            case BattleRewardBitExpS2CPacket reward:
                OnReward(reward);
                return true;
            case BattleLevelUpS2CPacket levelUp:
                OnLevelUp(levelUp);
                return true;
            case DigimonEvolvedS2CPacket evolved:
                state.RecordLevelEvolution(evolved.Digimon);
                session.UpdatePartyDigimon(evolved.Digimon);
                return true;
            case BattleEvolveS2CPacket battleEvolve:
                state.RecordEvolution(battleEvolve.Digimon);
                session.UpdatePartyDigimon(battleEvolve.Digimon);
                return true;
            case BattleEvolutionListS2CPacket evoList:
                state.SetEvolutionOptions(evoList.Form1, evoList.Form2, evoList.Form3);
                return true;
            case BattleCaptureS2CPacket capture:
                OnCapture(capture);
                return true;
            case BattleDigimonStatusS2CPacket endStatus:
                state.RecordEndStatus(endStatus.Digimon);
                session.UpdatePartyDigimon(endStatus.Digimon);
                return true;
            case BattleEndS2CPacket end:
                OnBattleEnd(end);
                return true;
            case DigimonRecoveryS2CPacket recovery:
                session.UpdatePartyDigimon(recovery.Digimon);
                return true;
            case BattleSingleDigimonPacket singleInfo:
                session.UpdatePartyDigimon(singleInfo.Digimon);
                return true;
            default:
                return false;
        }
    }

    private void OnBattleStart(BattleStartResPacket packet)
    {
        state.BeginConfirm(packet.Battle, packet.BattleType, packet.TeamSide);
        actions.ConfirmBattle(packet.Battle);
    }

    /// <summary>✅ <c>0x00afb2a0</c>: prints <c>text[0xdb6]</c> ("Start Battle") in yellow; the tamer's leader is the active digimon.</summary>
    private void OnBattleCreate(BattleCreateS2CPacket packet)
    {
        var leader = session.Character is { Party.Length: > 0 } character ? character.Party[0].Serial : default;
        state.CardSlashLimit = CardSlashCount.Of(session.Character);
        state.CardSlashStartAdjustment = CardSlashCount.StartAdjustment(session.Character);
        state.Buffs = session.Character?.Buffs ?? [];
        state.StartBattle(packet, leader);
        state.ActionResultsHandler = OnActionResults;
        AddOfficialText(TextBattleStart, 0xff, 0xff, 0x00);
    }

    /// <summary>✅ <c>0x00afa2c0</c>.</summary>
    private void OnSummon(BattleSummonS2CPacket packet) => state.SummonDigimon(packet.Position, packet.Digimon);

    private void OnFleeDigimon(BattleFleeDigimonS2CPacket packet) => state.FleeDigimon(packet.Digimon);

    private void OnActionResponse(BattleActionResponseS2CPacket packet)
    {
        var requester = state.Find(packet.Requester);
        if (requester is null)
            return;
        switch (packet.Action)
        {
            case BattleActionKind.Selected:
                requester.SetReservedAction(packet.Icon, packet.Target);
                break;
            case BattleActionKind.Executed:
                requester.ClearReservedAction();
                requester.ResetGauge();
                break;
            case BattleActionKind.Cleared:
                requester.ClearReservedAction();
                break;
            case BattleActionKind.Failed:
                requester.ClearReservedAction();
                // ✅ 0x00aed390 lines 164-165: text 0xf66 in yellow (255, 255, 0)
                AddOfficialText(TextActionFailed, 0xff, 0xff, 0x00);
                break;
        }
    }

    /// <summary>
    /// ✅ <c>0x00af4f60</c>: the actor queues its attack or skill towards the first target's slot ± 1 (side 2 acting: +1,
    /// line 1974) and keeps the list of targets it hits at its impact (<c>+0x1b8</c>): damage = HP now − HP in the packet
    /// (<c>+0x23c</c>), MISS when 0; a negative damage heals at once (effects 0x77/0x78, sound 0x17); a target the packet
    /// leaves at 0 HP is marked to die (<c>+0x210 = 8</c>); the actor's attack attributes may turn the hit kind (<see cref="OverrideKind"/>).
    /// </summary>
    private void OnActionResults(BattleActionResultsS2CPacket packet)
    {
        BattleCombatant? actor = null;
        // ✅ line 322: +0xd20 = 3; line 372: +0xd24 off; line 357: local_b01 (half gauge) off
        state.EndReason = BattleState.EndReasonAction;
        // ✅ lines 337-352: with a buffer armed (EC 100, boss cards) the packet is kept for the combo chain and not played now
        if (state.Combo.TryKeep(packet))
            return;
        state.BarsRunThrough = false;
        bool halfGauge = false;
        bool ourSideActs = packet.ActingSide == BattleActionResultsS2CPacket.SidePlayer;
        uint lastAttribute = 0;   // ✅ +0x2d08: the last attack attribute of the actor (cleared at the end, line 3115)
        bool sloth = false;       // ✅ bVar60 (line 1371)
        var attackerCards = new MonsterCardEffects();
        // ✅ line 356: the damage font of the popups (+0x3735); lines 380-470: the Card Slash animation and its sound
        state.DamageFont = packet.DamageFont;
        if (packet.CardSlashKind != 0)
        {
            state.StartCardSlash(packet.CardSlashKind);
            state.PlaySound(SoundCardSlash);
        }

        for (int i = 0; i < packet.ActingTeam.Length; i++)
        {
            var entry = packet.ActingTeam[i];
            if (entry.IsEmpty || state.Find(entry.Serial) is not { } combatant)
                continue;
            if (entry.AttackType != 0)
            {
                actor = combatant;
                // ✅ lines 609-639: the added characteristic (offset 96, type 1 names)
                if (entry.AddedAttribute != 0)
                    AnnounceCharacteristic(combatant, characteristics?.AddedName(entry.AddedAttribute), ActorGreen);
            }
            if (entry.AttackType != 0)
                ActorOwnChanges(combatant, entry);
            int fired = 0;
            if (entry.AttackType != 0 && IsXuanwumonHere(combatant))
            {
                // ✅ 0x00af597d: Xuanwumon on map 'u' prints its phase lines instead of its cards
                if (combatant.Side == BattleTeamSide.Enemy)
                    XuanwumonLines(entry, attacking: true, actorIsOurs: false);
            }
            else if (entry.CardId0 != 0 || entry.CardId1 != 0 || entry.CardId2 != 0)
            {
                var normal = MonsterCards(combatant, entry, entry.AttackType != 0 ? attackerCards : null);
                if (normal.CardId0 != 0 || normal.CardId1 != 0 || normal.CardId2 != 0)
                {
                    fired = state.ConsumeCardSlashTurn(normal, session.UpdateCardSlotAmount);
                    if (state.MapId == MapLeviamon && combatant.Side == BattleTeamSide.Player)
                        state.SlashesSinceAid += fired;
                    EchoActivatedCards(combatant.Status.Name, normal);
                }
            }
            combatant.ApplyActionEntry(entry);
            ApplyGaugeCards(entry, ref halfGauge);
            if (entry.AttackType != 0)
            {
                // ✅ lines 1166-1331: the two attack characteristics (0 and 100 are none): effect, text, +0x2d08.
                //    ❓ The names of table 0x13 (0x0071c5d0, the speech balloon of monsters) are not ported: the digimon's name is used.
                foreach (uint attribute in (ReadOnlySpan<uint>)[entry.AttackAttribute0, entry.AttackAttribute1])
                {
                    if (attribute is 0 or AttributeNone)
                        continue;
                    ShowCharacteristic(combatant, attribute, ActorGreen);
                    lastAttribute = attribute;
                }
                // ✅ lines 1333-1430: the exclusive characteristics of the actor
                foreach (uint listed in entry.EcAttributes)
                {
                    if (listed == 0)
                        continue;
                    // ✅ 100 (the Alpha inForce test row) shows as 0x14 and stores the next 0x67 (+0x33b8). ❓ The replay belongs
                    //    to the combo chains of the special species (0x007f4080 step 9), not ported.
                    uint ec = listed == EcAlphaInForceTest ? EcAlphaInForce : listed;
                    if (listed == EcAlphaInForceTest)
                        state.Combo.StoreNextA = true;
                    ShowExclusiveCharacteristic(combatant, ec, ActorGreen);
                    if (IsSloth(ec))
                        sloth = true;
                    if (IsGreed(ec))
                        state.RefundCardSlashes(fired);
                }
                ApplyGaugeEcAttributes(packet, entry, ourSideActs, ref halfGauge);
            }
        }

        var hits = new List<BattleHitTarget>();
        BattleCombatant? firstTarget = null;
        for (int i = 0; i < packet.OtherTeam.Length; i++)
        {
            var entry = packet.OtherTeam[i];
            if (entry.IsEmpty || state.Find(entry.Serial) is not { } target)
                continue;
            ApplyAttackerMonsterCards(attackerCards, target, entry);
            TargetCards(target, entry, actor);
            target.ApplyActionEntry(entry);
            if (entry.HitResult != 0)
            {
                // ✅ lines 2829-2863: the defense characteristics of a target that was hit (offsets 72, 76)
                foreach (uint attribute in (ReadOnlySpan<uint>)[entry.DefenseAttribute0, entry.DefenseAttribute1])
                    if (attribute is not 0 and not AttributeNone)
                        ShowCharacteristic(target, attribute, TargetGreen);
                // ✅ lines 2864-2900: its exclusive characteristics (0x65 is none). ❓ Greed on a target adds a count not identified.
                foreach (uint ec in entry.EcAttributes)
                    if (ec is not 0 and not EcTargetNone)
                        ShowExclusiveCharacteristic(target, ec, TargetGreen);
                // ✅ line 1851: Sloth empties the target's local gauge when the server says 0
                if (sloth && entry.Gauge == 0)
                    target.SetLocalGauge(0);
            }
            if (target.Status.Hp <= 0 || entry.HitResult == 0)
                continue;
            firstTarget ??= target;
            int damage = target.Status.Hp - entry.Hp;
            if (damage < 0)
            {
                target.Heal(entry.Hp);
                state.SpawnEffect(BattleEffectSprites.RecoveryA, target.WorldX, target.WorldY, target.Direction);
                state.SpawnEffect(BattleEffectSprites.RecoveryB, target.WorldX, target.WorldY, target.Direction);
                state.PlaySound(0x17);
            }
            var kind = damage == 0 ? DamageKind.Miss : OverrideKind((DamageKind)entry.HitResult, lastAttribute);
            hits.Add(new BattleHitTarget(target.Serial, damage, kind, 0));
            if (entry.Hp < 1)
                target.MarkLethal();
        }

        if (actor is null || firstTarget is null)
            return;

        state.SetLastActor(actor);
        // ✅ line 3137: Jumper ROM leaves half the gauge; otherwise it empties (Haste too, which keeps the bars running).
        //    A replayed combo packet (+0x3e7f) keeps it.
        actor.SetLocalGauge(halfGauge ? actor.MaxGauge / 2 : state.BarsRunThrough || !state.Combo.Replaying ? 0 : actor.Gauge);
        actor.SetTargets(hits);
        byte command = BattleCommand.Attack;
        if (packet.SkillId != 0)
        {
            bool second = actor.Status.Skill2.Id != 0 && packet.SkillId == actor.Status.Skill2.Id;
            command = second ? BattleCommand.Skill2 : BattleCommand.Skill1;
            // ✅ 0x00af7043: text[0xdc9] ("%s used %s skill.") in orange
            string skillName = skills?.Name((uint)packet.SkillId) ?? "";
            if (!string.IsNullOrEmpty(skillName))
                AddOfficialFormattedTwo(TextSkillUsed, actor.Status.Name, skillName, 0xff, 0xa5, 0x00);
        }
        int delta = packet.ActingSide == BattleActionResultsS2CPacket.SidePlayer ? 1 : -1;
        actor.Enqueue(new BattleCommand(command, firstTarget.HomeCell.X + delta, firstTarget.HomeCell.Y + delta));
    }

    /// <summary>✅ <c>0x00ad05b0</c> on the digimon (facing 7 for the enemies, 3 for ours) and text 0xdb8 with the characteristic's name.</summary>
    private void ShowCharacteristic(BattleCombatant digimon, uint attribute, byte green)
    {
        int effect = BattleEffectSprites.CharacteristicEffect(attribute);
        if (effect != 0)
            state.SpawnEffect(effect, digimon.WorldX, digimon.WorldY, FacingOf(digimon), digimon);
        AnnounceCharacteristic(digimon, characteristics?.AttributeName(attribute), green);
    }

    /// <summary>✅ <c>0x00ad0aa0</c>: the banner of the exclusive characteristic and text 0xdb8 with its name (type 2).</summary>
    private void ShowExclusiveCharacteristic(BattleCombatant digimon, uint ec, byte green)
    {
        if (characteristics?.ExclusiveSprite(ec) is { } sprite)
            state.StartExclusiveBanner((int)ec, sprite);
        AnnounceCharacteristic(digimon, characteristics?.ExclusiveName(ec), green);
    }

    private void AnnounceCharacteristic(BattleCombatant digimon, string? name, byte green) =>
        AddOfficialFormattedTwo(TextCharacteristic, digimon.Status.Name, name ?? "", CharacteristicRed, green, 0x00);

    private static DRPG.Shared.Protocol.Direction FacingOf(BattleCombatant digimon) =>
        digimon.Side == BattleTeamSide.Enemy ? DRPG.Shared.Protocol.Direction.SouthEast : DRPG.Shared.Protocol.Direction.NorthWest;

    /// <summary>
    /// ✅ <c>0x00af4f60</c> lines 2598-2614: a landed hit (not MISS) becomes special with Double Attack (0x1d) or CRIT with
    /// Stroke/Sniping/Sharpshooter (4, 0x0c, 0x14). ❓ The combo counter <c>[DAT_011584f0]+0xe374</c> of skills
    /// 10 100 000.. / 0x99f610.. (+0x2d0c) is not ported.
    /// </summary>
    private static DamageKind OverrideKind(DamageKind kind, uint attribute)
    {
        if (kind == DamageKind.Miss)
            return kind;
        if (attribute == AttributeDoubleAttack)
            return DamageKind.Special;
        return IsCriticalAttribute(attribute) ? DamageKind.Critical : kind;
    }

    /// <summary>✅ <c>0x00af4f60</c> lines 1070-1090: Jumper ROM asks for half a gauge (unless Haste already ran), Haste sets <c>+0xd24</c>.</summary>
    private void ApplyGaugeCards(BattleActionEntry entry, ref bool halfGauge)
    {
        foreach (uint card in (ReadOnlySpan<uint>)[entry.CardId0, entry.CardId1, entry.CardId2])
        {
            if (card == CardJumperRom)
            {
                if (!state.BarsRunThrough)
                    halfGauge = true;
            }
            else if (IsHasteCard(card))
            {
                halfGauge = false;
                state.BarsRunThrough = true;
            }
            else if (IsBossComboCard(card))
            {
                state.Combo.StoreNextB = true;      // ✅ lines 879-891: the next 0x67 is the boss's extra attack
            }
        }
    }

    /// <summary>
    /// ✅ <c>0x00af4f60</c> lines 1333-1430 (the actor's EC list, <c>+0x50</c>): Quick (0x11) and Ulforce (0x27) fill the gauges
    /// of the other digimons of the acting team when it is ours; Ulforce and Fastest Speed (0xa8, the actor's own gauge) also set
    /// <c>+0xd24</c>. ❓ The other ids (texts, effects, Sloth 0x02/0x3a, Greed 0x34/0x3b/0x70, 100 → 0x14, 0xc5) are not ported.
    /// </summary>
    private void ApplyGaugeEcAttributes(BattleActionResultsS2CPacket packet, BattleActionEntry entry, bool ourSideActs,
        ref bool halfGauge)
    {
        foreach (uint ec in entry.EcAttributes)
        {
            if (ec is EcQuick or EcUlforce)
            {
                foreach (var other in packet.ActingTeam)
                {
                    if (ourSideActs && !other.IsEmpty && other.Serial != entry.Serial)
                        state.Find(other.Serial)?.FillGauge();
                    if (ec == EcUlforce)
                    {
                        halfGauge = false;
                        state.BarsRunThrough = true;
                    }
                }
            }
            else if (ec == EcFastestSpeed)
            {
                state.Find(entry.Serial)?.FillGauge();
                halfGauge = false;
                state.BarsRunThrough = true;
            }
        }
    }

    private void OnReward(BattleRewardBitExpS2CPacket packet) => state.RecordReward(packet.Digimon, packet.Exp, packet.Bits);

    /// <summary>
    /// ✅ <c>0x00afde90</c> lines 57-60: the BITs a digimon shows once it stands with no action step: text 0xafa
    /// (<c>"%.f BITs gained."</c>) in gray (0xa0, 0xa0, 0xa0) and BIT_Ringing (0x0d). ❓ The original prints only with
    /// <c>[DAT_01158508]+0x1a8 == 1</c> (an option not identified yet); here always. The BITs are added to the tamer's
    /// (<c>tamer+0x12f0</c>) with or without the message.
    /// </summary>
    public void ShowRewards()
    {
        while (state.TryDequeueBitsShown(out double bits))
        {
            AddOfficialFormatted(TextBitsGained, Math.Round(bits).ToString(System.Globalization.CultureInfo.InvariantCulture),
                0xa0, 0xa0, 0xa0);
            state.PlaySound(SoundBitRinging);
            session.AddBits(bits);
        }
    }

    private void OnLevelUp(BattleLevelUpS2CPacket packet)
    {
        state.RecordLevelUp(packet.Digimon);
        session.UpdatePartyDigimon(packet.Digimon);
        state.PlaySound(SoundLevelUp);
        // ✅ 0x0085d3c0 lines 82-84: text 0x624 formatted with digimon name in orange (0xff, 0xa5, 0)
        AddOfficialFormatted(TextLevelUp, packet.Digimon.Name, 0xff, 0xa5, 0x00);
    }

    /// <summary>
    /// ✅ <c>0x00abecd1</c>: 1 → victory, 2 → defeat, 3 → fled (text 0xbb1); 0 is decided by <c>+0xd20</c>
    /// (❓ not ported: decided here by which team is left).
    /// </summary>
    /// <summary>
    /// ✅ S2C <c>0x6D</c> (dispatcher, <c>0x00abecd1</c>, → <c>0x00ab9df0</c>): 1 victory, 2 defeat; above 3 the three
    /// "abnormal end" lines first; 0 by <c>+0xd20</c> (<see cref="BattleState.EndReason"/>): after a <c>0x67</c> victory when every
    /// enemy is out, defeat when every digimon of ours is, otherwise a flight; our flight (2) a defeat; an enemy flight (1) a
    /// flight. A flight prints <c>text[0xbb1]</c> in white.
    /// </summary>
    private void OnBattleEnd(BattleEndS2CPacket packet)
    {
        byte result = (byte)packet.Result;
        if (result > 3)
        {
            AddOfficialText(TextAbnormalEnd, 0xff, 0xff, 0xff);
            AddOfficialText(TextAbnormalInquire, 0xff, 0xff, 0xff);
            AddOfficialText(TextAbnormalJudge, 0xff, 0xff, 0xff);
        }
        var outcome = result switch
        {
            1 => BattleOutcome.Victory,
            2 => BattleOutcome.Defeat,
            0 => OutcomeByEndReason(),
            _ => BattleOutcome.Fled,
        };
        if (outcome == BattleOutcome.Fled)
            AddOfficialText(TextBattleFled, 0xff, 0xff, 0xff);
        state.BeginFinish(outcome);
    }

    private BattleOutcome OutcomeByEndReason() => state.EndReason switch
    {
        BattleState.EndReasonAction when state.TeamB.Count > 0 && state.TeamB.All(c => !c.IsAlive) => BattleOutcome.Victory,
        BattleState.EndReasonAction when state.TeamB.Count > 0 && state.TeamA.All(c => !c.IsAlive) => BattleOutcome.Defeat,
        BattleState.EndReasonPlayerFled => BattleOutcome.Defeat,
        _ => BattleOutcome.Fled,
    };

    private void OnCapture(BattleCaptureS2CPacket packet)
    {
        // ✅ 0x00af9a30
        bool isLocalTamer = session.Character is null || packet.Tamer == session.Character.Serial;
        if (packet.Success && isLocalTamer && !packet.Target.IsEmpty)
            session.UpdatePartyDigimon(packet.Target);
        state.RecordCaptureResult(packet.Success, packet.Target.Serial, packet.Actor, isLocalTamer);
    }

    private const int TextHpRecovered = 0xdb9, TextVpRecovered = 0xdba, TextEvpRecovered = 0xdbb;
    private const uint AddedRecovery = 3002;   // ✅ add_attribute % 10 000 == 0xbba

    /// <summary>
    /// ✅ <c>0x00af5713..0x00af592a</c>, the actor's own HP, VP and EVP in the packet (while alive):
    /// <list type="bullet">
    /// <item>lower HP: set at once with its popup (<c>0x0085e380</c>, HIT; and MISS when byte 37 is 3);</item>
    /// <item>higher HP: <c>text[0xdb9]</c> with the gain, or, with added characteristic 3002 and HP not full, with bytes 104..107;
    /// effects 0x77/0x78 and sound 0x17;</item>
    /// <item>higher VP / EVP: <c>text[0xdba]</c> / <c>text[0xdbb]</c>.</item>
    /// </list>
    /// All lines in yellow (0xff, 0xff, 0). ❓ <c>+0x268 != 0</c> skips it (flag not identified, taken as 0).
    /// </summary>
    private void ActorOwnChanges(BattleCombatant actor, BattleActionEntry entry)
    {
        var status = actor.Status;
        if (status.Hp <= 0)
            return;
        int lost = status.Hp - entry.Hp;
        if (lost > 0)
        {
            actor.Heal(entry.Hp);
            actor.ShowPopup(lost, DamageKind.Hit);
            if (entry.HitResult == BattleActionEntry.HitMissed)
                actor.ShowPopup(lost, DamageKind.Miss);
        }
        if (lost < 0)
            ActorRecovered(actor, entry.Hp, -lost);
        else if (entry.AddedAttribute % 10000 == AddedRecovery && actor.Status.Hp != status.MaxHp)
            ActorRecovered(actor, entry.Hp, entry.AddedValue);
        if (status.Vp - entry.Vp < 0)
            AddOfficialFormattedTwo(TextVpRecovered, status.Name, (entry.Vp - status.Vp).ToString(), 0xff, 0xff, 0x00);
        if (status.Evp - entry.Evp < 0)
            AddOfficialFormattedTwo(TextEvpRecovered, status.Name, (entry.Evp - status.Evp).ToString(), 0xff, 0xff, 0x00);
    }

    private void ActorRecovered(BattleCombatant actor, int hp, int shown)
    {
        actor.Heal(hp);
        AddOfficialFormattedTwo(TextHpRecovered, actor.Status.Name, shown.ToString(), 0xff, 0xff, 0x00);
        state.SpawnEffect(BattleEffectSprites.RecoveryA, actor.WorldX, actor.WorldY, actor.Direction, actor);
        state.SpawnEffect(BattleEffectSprites.RecoveryB, actor.WorldX, actor.WorldY, actor.Direction, actor);
        state.PlaySound(0x17);
    }

    // ✅ Maps of the boss texts: 'u' (0x75) Xuanwumon (0xcc), 'w' (0x77) the aid card 0x281
    private const int MapXuanwumon = 0x75, MapLeviamon = 0x77;
    private const ushort SpeciesXuanwumon = 0xcc;
    private const byte BossRed = 0xff, BossGreen = 0x00, BossBlue = 0xff;
    private const int TextXuanwumonFog = 0x10d7;

    /// <summary>What the actor's monster cards do to every target (<c>0x00af5d12..0x00af5e43</c> → <c>0x00af76c0..0x00af7d10</c>).</summary>
    private sealed class MonsterCardEffects
    {
        public bool CapGauge, HoldOnHit;
        public int HoldCount, SlashCost;
    }

    private bool IsXuanwumonHere(BattleCombatant digimon) =>
        state.MapId == MapXuanwumon && digimon.Status.SpeciesId == SpeciesXuanwumon;

    /// <summary>
    /// ✅ <c>0x00af5b44</c> (actor) / <c>0x00af8047</c> (target): a monster card (<see cref="CardInfoTable.IsMonster"/>) prints its
    /// <c>M_Pattern_Message</c> line (species, map, card) in magenta and is taken out of the "used card" echo and the Card Slash
    /// count. On the actor it also sets what it does to the targets. Returns the entry with only the normal cards.
    /// </summary>
    private BattleActionEntry MonsterCards(BattleCombatant digimon, BattleActionEntry entry, MonsterCardEffects? effects)
    {
        uint[] ids = [entry.CardId0, entry.CardId1, entry.CardId2];
        for (int i = 0; i < ids.Length; i++)
        {
            uint card = ids[i];
            if (card == 0 || cards?.IsMonster(card) != true)
                continue;
            ids[i] = 0;
            string line = patternMessages?.Find(digimon.Status.SpeciesId, (uint)state.MapId, card) ?? "";
            if (line.Length > 0)
                chat?.AddSystem(line, BossRed, BossGreen, BossBlue);
            if (effects is not null)
                AddActorEffect(effects, card);
        }
        return entry with { CardId0 = ids[0], CardId1 = ids[1], CardId2 = ids[2] };
    }

    /// <summary>✅ <c>0x00af5d12..0x00af5e43</c>: the actor's monster cards (0x254/0x298/0x2a0 keep the next <c>0x67</c>, see <see cref="IsBossComboCard"/>).</summary>
    private static void AddActorEffect(MonsterCardEffects effects, uint card)
    {
        switch (card)
        {
            case 0x1fe or 0x212 or 0x283:
                effects.CapGauge = true;
                break;
            case 0x209 or 0x221:
                effects.HoldOnHit = true;
                break;
            case 0x247:
                effects.HoldOnHit = true;
                effects.CapGauge = true;
                break;
            case 0x234:
                effects.SlashCost += 3;
                break;
            case 0x255:
                effects.SlashCost += 1;
                break;
            case 0x25e:
                effects.SlashCost += 8;
                break;
            case 0x2b1:
                effects.HoldCount = 100;
                break;
            case 0x2f3:
                effects.SlashCost += 1;
                break;
        }
    }

    /// <summary>
    /// ✅ <c>0x00af76c0..0x00af7d10</c>, for every digimon of the other team: the gauge hold and cap, then the Card Slashes
    /// lost when it is one of ours (0x234 −3, 0x255 −1, 0x25e −8, 0x2f3 −1).
    /// </summary>
    private void ApplyAttackerMonsterCards(MonsterCardEffects effects, BattleCombatant target, BattleActionEntry entry)
    {
        target.ApplyMonsterCardHold(entry.Gauge, target.Status.Hp, entry.Hp, effects.CapGauge, effects.HoldOnHit, effects.HoldCount);
        if (effects.SlashCost > 0 && target.Side == BattleTeamSide.Player)
            state.SpendCardSlashes(effects.SlashCost);
    }

    /// <summary>
    /// ✅ <c>0x00af7d16..0x00af8398</c>: the target's cards. Xuanwumon on map 'u' prints its phase lines; on map 'w' a target
    /// without card 0x281 ends the aid count; monster cards print their line and 0x259/0x260 hold the actor's gauge, 0x279
    /// costs 2 Card Slashes and 0x281 gives back the ones spent (both when the actor is ours); normal cards are echoed and counted.
    /// </summary>
    private void TargetCards(BattleCombatant target, BattleActionEntry entry, BattleCombatant? actor)
    {
        bool actorIsOurs = actor?.Side == BattleTeamSide.Player;
        if (IsXuanwumonHere(target))
        {
            if (target.Side == BattleTeamSide.Enemy)
                XuanwumonLines(entry, attacking: false, actorIsOurs);
            return;
        }
        if (state.MapId == MapLeviamon && entry.CardId0 != 0x281 && entry.CardId1 != 0x281 && entry.CardId2 != 0x281)
            state.SlashesSinceAid = 0;
        if (entry.CardId0 == 0 && entry.CardId1 == 0 && entry.CardId2 == 0)
            return;
        foreach (uint card in (ReadOnlySpan<uint>)[entry.CardId0, entry.CardId1, entry.CardId2])
        {
            if (card == 0 || cards?.IsMonster(card) != true)
                continue;
            switch (card)
            {
                case 0x259 or 0x260:
                    actor?.HoldGauge();
                    break;
                case 0x279 when actorIsOurs:
                    state.SpendCardSlashes(2);
                    break;
                case 0x281 when actorIsOurs:
                    state.RefundCardSlashes(state.SlashesSinceAid);
                    state.SlashesSinceAid = 0;
                    break;
            }
        }
        var normal = MonsterCards(target, entry, null);
        if (normal.CardId0 != 0 || normal.CardId1 != 0 || normal.CardId2 != 0)
        {
            state.ConsumeCardSlashTurn(normal, session.UpdateCardSlotAmount);
            EchoActivatedCards(target.Status.Name, normal);
        }
    }

    /// <summary>
    /// ✅ <c>0x00af59ad</c> (attacking: phase 1/2/3 × card 589/590 → <c>text[0xdbc..0xdc1]</c>) and <c>0x00af7d6b</c> (defending:
    /// phase 3 589/590 → <c>0xdc0</c>/<c>0xdc1</c>; phase 2 0x24b → <c>0xdcd</c>, 0x24c → <c>0xdce</c>, 0x24f → <c>0x10d7</c> and, when the
    /// actor is ours, 2 Card Slashes): the pairs of bytes 110..133, in magenta.
    /// </summary>
    private void XuanwumonLines(BattleActionEntry entry, bool attacking, bool actorIsOurs)
    {
        if (entry.BossPhases is not { } phases)
            return;
        foreach (var (card, phase) in phases)
        {
            int text = (attacking, phase, card) switch
            {
                (true, 1, 0x24d) => 0xdbc,
                (true, 1, 0x24e) => 0xdbd,
                (true, 2, 0x24d) => 0xdbe,
                (true, 2, 0x24e) => 0xdbf,
                (_, 3, 0x24d) => 0xdc0,
                (_, 3, 0x24e) => 0xdc1,
                (false, 2, 0x24b) => 0xdcd,
                (false, 2, 0x24c) => 0xdce,
                (false, 2, 0x24f) => TextXuanwumonFog,
                _ => 0,
            };
            if (text == 0)
                continue;
            AddOfficialText(text, BossRed, BossGreen, BossBlue);
            if (text == TextXuanwumonFog && actorIsOurs)
                state.SpendCardSlashes(2);
        }
    }

    /// <summary>✅ <c>0x00af6066..0x00af6218</c>: echoes <c>text[0xdc5]</c> (<c>"'%s' used card %s ."</c>) in mint green <c>(0xa4, 0xe5, 0xc5)</c>.</summary>
    private void EchoActivatedCards(string digimonName, BattleActionEntry entry)
    {
        EchoCard(digimonName, entry.CardId0);
        EchoCard(digimonName, entry.CardId1);
        EchoCard(digimonName, entry.CardId2);
    }

    private void EchoCard(string digimonName, uint cardId)
    {
        if (cardId == 0)
            return;
        string cardName = cards?.Find(cardId)?.Name ?? "";
        if (!string.IsNullOrEmpty(cardName))
            AddOfficialFormattedTwo(TextCardUsed, digimonName, cardName, 0xa4, 0xe5, 0xc5);
    }

    private void AddOfficialText(int textId, byte r, byte g, byte b)
    {
        if (chat is null || texts is null)
            return;
        string msg = texts[textId];
        if (!string.IsNullOrEmpty(msg))
            chat.AddSystem(msg, r, g, b);
    }

    private void AddOfficialFormatted(int textId, string arg, byte r, byte g, byte b)
    {
        if (chat is null || texts is null)
            return;
        string fmt = texts[textId];
        if (string.IsNullOrEmpty(fmt))
            return;
        string formatted = fmt
            .Replace("%.f", arg)
            .Replace("%.0f", arg)
            .Replace("%.0lf", arg)
            .Replace("%lf", arg)
            .Replace("%f", arg)
            .Replace("%s", arg)
            .Replace("%d", arg)
            .Replace("%I64d", arg);
        chat.AddSystem(formatted, r, g, b);
    }

    private void AddOfficialFormattedTwo(int textId, string arg1, string arg2, byte r, byte g, byte b)
    {
        if (chat is null || texts is null)
            return;
        string fmt = texts[textId];
        if (string.IsNullOrEmpty(fmt))
            return;
        int first = fmt.IndexOf("%s", StringComparison.Ordinal);
        if (first < 0)
        {
            chat.AddSystem(fmt, r, g, b);
            return;
        }
        string withFirst = string.Concat(fmt.AsSpan(0, first), arg1, fmt.AsSpan(first + 2));
        int afterFirst = first + arg1.Length;
        int second = withFirst.IndexOf("%s", afterFirst, StringComparison.Ordinal);
        int number = withFirst.IndexOf("%d", afterFirst, StringComparison.Ordinal);
        if (number >= 0 && (second < 0 || number < second))
            second = number;
        string formatted = second >= 0
            ? string.Concat(withFirst.AsSpan(0, second), arg2, withFirst.AsSpan(second + 2))
            : withFirst;
        chat.AddSystem(formatted, r, g, b);
    }
}
