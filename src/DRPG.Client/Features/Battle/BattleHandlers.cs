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
    CardInfoTable? cards = null)
{
    // ✅ GameSceneSounds IDs (0x00b4bab0)
    private const int SoundCardSlash = 5;       // effect_slash
    private const int SoundEvolve = 6;          // effect_evol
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

    // ✅ 0x00af4f60 lines 1373-1430: EC attributes (ec_battle_attribute / ec_attribute ids) that fill gauges
    private const uint EcQuick = 0x11, EcUlforce = 0x27, EcFastestSpeed = 0xa8;

    // ✅ 0x00af4f60 lines 2598-2614: attack attributes (attribute_us) that turn a landed hit into CRIT or special
    private const uint AttributeDoubleAttack = 0x1d;
    private static bool IsCriticalAttribute(uint attribute) => attribute is 0x04 or 0x0c or 0x14;   // Stroke, Sniping, Sharpshooter
    private const uint AttributeNone = 100;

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
                OnEvolved(evolved.Digimon);
                return true;
            case BattleEvolveS2CPacket battleEvolve:
                OnEvolved(battleEvolve.Digimon);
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
            case BattleTamerExpS2CPacket tamerExp:
                state.RecordTamerExp(tamerExp);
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
        state.StartBattle(packet, leader);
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
        state.BarsRunThrough = false;
        bool halfGauge = false;
        bool ourSideActs = packet.ActingSide == BattleActionResultsS2CPacket.SidePlayer;
        uint lastAttribute = 0;   // ✅ +0x2d08: the last attack attribute of the actor (cleared at the end, line 3115)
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
                actor = combatant;
            if (entry.CardId0 != 0 || entry.CardId1 != 0 || entry.CardId2 != 0)
            {
                state.ConsumeCardSlashTurn(entry, session.UpdateCardSlotAmount);
                EchoActivatedCards(combatant.Status.Name, entry);
            }
            combatant.ApplyActionEntry(entry);
            ApplyGaugeCards(entry, ref halfGauge);
            if (entry.AttackType != 0)
            {
                ApplyGaugeEcAttributes(packet, entry, ourSideActs, ref halfGauge);
                // ✅ lines 1166-1331: the two attack attributes; 0 and 100 are none. ❓ Their effect (0x00ad05b0), text 0xdb8
                //    in (0x7c, 0xff, 0) and the speech balloon are not ported yet.
                foreach (uint attribute in (ReadOnlySpan<uint>)[entry.AttackAttribute0, entry.AttackAttribute1])
                    if (attribute is not 0 and not AttributeNone)
                        lastAttribute = attribute;
            }
        }

        var hits = new List<BattleHitTarget>();
        BattleCombatant? firstTarget = null;
        for (int i = 0; i < packet.OtherTeam.Length; i++)
        {
            var entry = packet.OtherTeam[i];
            if (entry.IsEmpty || state.Find(entry.Serial) is not { } target)
                continue;
            if (entry.CardId0 != 0 || entry.CardId1 != 0 || entry.CardId2 != 0)
            {
                state.ConsumeCardSlashTurn(entry, session.UpdateCardSlotAmount);
                EchoActivatedCards(target.Status.Name, entry);
            }
            target.ApplyActionEntry(entry);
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
        //    ❓ +0x3e7f keeps it untouched: not ported.
        actor.SetLocalGauge(halfGauge ? actor.MaxGauge / 2 : 0);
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
    /// <c>[DAT_01158508]+0x1a8 == 1</c> (an option not identified yet); here always.
    /// </summary>
    public void ShowRewards()
    {
        while (state.TryDequeueBitsShown(out double bits))
        {
            AddOfficialFormatted(TextBitsGained, Math.Round(bits).ToString(System.Globalization.CultureInfo.InvariantCulture),
                0xa0, 0xa0, 0xa0);
            state.PlaySound(SoundBitRinging);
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

    private void OnEvolved(DigimonStatus digimon)
    {
        state.RecordEvolution(digimon);
        session.UpdatePartyDigimon(digimon);
        state.PlaySound(SoundEvolve);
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
        int second = withFirst.IndexOf("%s", first + arg1.Length, StringComparison.Ordinal);
        string formatted = second >= 0
            ? string.Concat(withFirst.AsSpan(0, second), arg2, withFirst.AsSpan(second + 2))
            : withFirst;
        chat.AddSystem(formatted, r, g, b);
    }
}
