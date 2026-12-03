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
    private const int SoundImpactHeavy = 2;     // be_impact2
    private const int SoundImpactLight = 3;     // be_impact1
    private const int SoundMiss = 4;            // be_attackmiss1
    private const int SoundCardSlash = 5;       // effect_slash
    private const int SoundEvolve = 6;          // effect_evol
    private const int SoundBitRinging = 0x0d;   // BIT_Ringing
    private const int SoundCaptureWin = 0x11;   // be_captwin
    private const int SoundCaptureThrow = 0x12; // be_dgcapt
    private const int SoundLevelUp = 0x15;      // be_levelup
    private const int SoundCaptureLose = 0x16;  // be_captlose

    // ✅ Official text.bin IDs (0x00afc404, 0x00af6091, 0x00af7043, 0x00aed390, 0x00afde90, 0x0085d3c0)
    private const int TextBattleStart = 0xdb6;
    private const int TextCardUsed = 0xdc5;
    private const int TextSkillUsed = 0xdc9;
    private const int TextActionFailed = 0xf66;
    private const int TextBitsGained = 0xafa;
    private const int TextLevelUp = 0x624;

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
                state.BeginFinish(end.Result);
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

    private void OnBattleCreate(BattleCreateS2CPacket packet)
    {
        state.StartBattle(packet);
        // ✅ 0x00afb2a0 (0x00afc404): prints text 0xdb6 ("Start Battle") in yellow (0xff, 0xff, 0)
        AddOfficialText(TextBattleStart, 0xff, 0xff, 0x00);
    }

    private void OnSummon(BattleSummonS2CPacket packet)
    {
        state.SummonDigimon(packet.Position, packet.Digimon);
        state.StartActionAnimation(30);
    }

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

    private void OnActionResults(BattleActionResultsS2CPacket packet)
    {
        BattleCombatant? actor = null;
        byte attackType = BattleActionEntry.AttackMelee;
        bool anyCardActivated = false;

        // 1. Identify actor and update acting team (entries 0..4)
        for (int i = 0; i < packet.ActingTeam.Length; i++)
        {
            var entry = packet.ActingTeam[i];
            if (entry.IsEmpty)
                continue;
            var combatant = state.Find(entry.Serial);
            if (combatant is null)
                continue;

            if (entry.AttackType != 0)
            {
                actor = combatant;
                attackType = entry.AttackType;
            }
            if (entry.CardId0 != 0 || entry.CardId1 != 0 || entry.CardId2 != 0)
            {
                anyCardActivated = true;
                state.ConsumeCardSlashTurn(entry, session.UpdateCardSlotAmount);
                EchoActivatedCards(combatant.Status.Name, entry);
            }
            combatant.ApplyActionEntry(entry, allowDeathTransition: combatant != actor);
        }

        // 2. Collect target hits (entries 5..9); defer HP drop + Hurt + damage numbers until impact
        BattleCombatant? primaryTarget = null;
        int hitSound = packet.SkillId != 0 ? SoundImpactHeavy : SoundImpactLight;

        for (int i = 0; i < packet.OtherTeam.Length; i++)
        {
            var entry = packet.OtherTeam[i];
            if (entry.IsEmpty)
                continue;
            var target = state.Find(entry.Serial);
            if (target is null)
                continue;

            if (entry.CardId0 != 0 || entry.CardId1 != 0 || entry.CardId2 != 0)
            {
                anyCardActivated = true;
                state.ConsumeCardSlashTurn(entry, session.UpdateCardSlotAmount);
                EchoActivatedCards(target.Status.Name, entry);
            }

            if (entry.HitResult is BattleActionEntry.HitLanded or 4 or 5)
            {
                primaryTarget ??= target;
                int damage = Math.Max(0, target.Status.Hp - Math.Max(0, entry.Hp));
                var kind = entry.HitResult switch
                {
                    4 => DamageKind.Critical,
                    5 => DamageKind.Special,
                    _ => DamageKind.Hit,
                };
                state.QueuePendingHit(new PendingBattleHit(
                    target.Serial, entry, damage, kind, TriggerHurt: true, TriggerMissDodge: false, hitSound));
            }
            else if (entry.HitResult == BattleActionEntry.HitMissed)
            {
                primaryTarget ??= target;
                state.QueuePendingHit(new PendingBattleHit(
                    target.Serial, entry, 0, DamageKind.Miss, TriggerHurt: false, TriggerMissDodge: true, SoundMiss));
            }
            else
            {
                target.ApplyActionEntry(entry);
            }
        }

        if (anyCardActivated)
        {
            state.QueueSound(SoundCardSlash);
            // ✅ 0x00af4f60 lines 397-400 + 0x00a452b6 (0x06 opaque color-key) + 0x00a46e0a (0x05 additive):
            //    Card Slash is screen-centered in 800x600 (0x00a1bdaa)
            state.SpawnEffect("Effect\\effect_cardslash_blue.spr", BattleEffectSpace.ScreenCenter, 0, 0, stepsPerFrame: 2, blend: BattleEffectBlend.Opaque);
            state.SpawnEffect("Effect\\effect_cardslash_light.spr", BattleEffectSpace.ScreenCenter, 0, 0, stepsPerFrame: 2, blend: BattleEffectBlend.Additive);
        }

        // 3. Start actor's exact .ani sequence (✅ 0x00af4f60 lines 1520-1645, 0x00859340 & 0x007f4080):
        //    SkillId == 0 -> Attack (.ani 6); SkillId == Skill1.Id -> Skill1 (.ani 9); SkillId == Skill2.Id -> Skill2 (.ani 10).
        //    AttackType == 1 (melee) dashes to (targetX ± 1, targetY ± 1) before playing the attack/skill anim; otherwise plays in place.
        if (actor is not null)
        {
            actor.ResetGauge();

            CombatantAnimState attackAnim;
            if (packet.SkillId == 0)
            {
                attackAnim = CombatantAnimState.Attacking;
            }
            else
            {
                bool isSkill2 = packet.SkillId == actor.Status.Skill2.Id && actor.Status.Skill2.Id != 0;
                attackAnim = isSkill2 ? CombatantAnimState.Skill2 : CombatantAnimState.Skill1;
                // ✅ 0x00af7043..0x00af70b5: prints text[0xdc9] ("%s used %s skill.") in orange (0xff, 0xa5, 0x00)
                string skillName = packet.SkillId > 0 ? skills?.Name((uint)packet.SkillId) ?? "" : "";
                if (!string.IsNullOrEmpty(skillName))
                    AddOfficialFormattedTwo(TextSkillUsed, actor.Status.Name, skillName, 0xff, 0xa5, 0x00);

                // ✅ 0x00a3da9c + 0x00856433 (frame 8) + 0x00a4d7df/0x00a4d82d + 0x00a46e0a:
                //    species skill sprite Effect\effect_{spriteId:000}_sa{1|2}.spr (additive), spawned on cast frame
                int spriteId = Data.SpeciesTables.SpriteId(actor.Status.SpeciesId);
                string skillSprite = $"Effect\\effect_{spriteId:000}_sa{(isSkill2 ? 2 : 1)}.spr";
                if (attackType != BattleActionEntry.AttackMelee)
                {
                    var dirSpace = actor.Side == BattleTeamSide.Player
                        ? BattleEffectSpace.DirectionalSkillNW
                        : BattleEffectSpace.DirectionalSkillSE;
                    actor.QueueSkillEffect(skillSprite, dirSpace, spawnFrame: 8, actor.WorldX, actor.WorldY, useActorPosition: true);
                }
                else if (primaryTarget is not null)
                {
                    actor.QueueSkillEffect(skillSprite, BattleEffectSpace.WorldCentered, spawnFrame: 6, primaryTarget.WorldX, primaryTarget.WorldY);
                }
            }

            if (primaryTarget is not null)
            {
                // ✅ 0x00af4f60 lines 1974-1983: packet handler stores (target.HomeCell ± 1, ± 1) in actor+0x212/+0x21c
                //    before queuing into 0x00859340 (0x007f3b30 at line 3165).
                int delta = actor.Side == BattleTeamSide.Player ? 1 : -1;
                int baseX = Math.Max(0, primaryTarget.HomeCell.X + delta);
                int baseY = Math.Max(0, primaryTarget.HomeCell.Y + delta);

                World.Cell attackCell;
                if (packet.SkillId != 0 && attackType != BattleActionEntry.AttackMelee)
                {
                    // ✅ 0x00859340 case 9/10 ranged branch (lines 1484-1504, 2264-2284):
                    //    skill->range == 2 offsets the base cell by ±3 (e.g. (7,12) -> base (8,13) -> (11,16))
                    int dx = actor.Cell.X < baseX
                        || (actor.Cell.X == baseX && actor.Side == BattleTeamSide.Enemy)
                        ? -3 : 3;
                    int dy = actor.Cell.Y < baseY
                        || (actor.Cell.Y == baseY && actor.Side == BattleTeamSide.Enemy)
                        ? -3 : 3;
                    attackCell = new World.Cell(Math.Max(0, baseX + dx), Math.Max(0, baseY + dy));
                }
                else
                {
                    // ✅ 0x00859340 case 6 (basic attack) & case 9/10 melee branch: stops at base cell (target ± 1)
                    attackCell = new World.Cell(baseX, baseY);
                }
                actor.StartMeleeAttack(attackCell, attackAnim);
            }
            else
            {
                actor.StartRangedAttack(attackAnim);
            }
        }
        else
        {
            // No moving actor (e.g., passive/counter): apply hits immediately and finish shortly
            state.FlushPendingHits();
            state.StartActionAnimation(18);
        }
    }

    private void OnReward(BattleRewardBitExpS2CPacket packet)
    {
        state.RecordReward(packet.Exp, packet.Bits);
        if (packet.Bits > 0)
        {
            // ✅ 0x00afde90 lines 57-60: text 0xafa formatted with bits in gray (0xa0, 0xa0, 0xa0) + BIT_Ringing (0x0d)
            AddOfficialFormatted(TextBitsGained, ((long)packet.Bits).ToString(), 0xa0, 0xa0, 0xa0);
            state.QueueSound(SoundBitRinging);
        }
    }

    private void OnLevelUp(BattleLevelUpS2CPacket packet)
    {
        state.RecordLevelUp(packet.Digimon);
        session.UpdatePartyDigimon(packet.Digimon);
        state.QueueSound(SoundLevelUp);
        // ✅ 0x0085d3c0 lines 82-84: text 0x624 formatted with digimon name in orange (0xff, 0xa5, 0)
        AddOfficialFormatted(TextLevelUp, packet.Digimon.Name, 0xff, 0xa5, 0x00);
    }

    private void OnEvolved(DigimonStatus digimon)
    {
        state.RecordEvolution(digimon);
        session.UpdatePartyDigimon(digimon);
        state.QueueSound(SoundEvolve);
    }

    private void OnCapture(BattleCaptureS2CPacket packet)
    {
        // ✅ 0x00af9a30: plays capture throw SFX immediately; result sprite (0x7b/0x7c), chat ("Taming success"/"Taming failure")
        //    and win/lose SFX (0x11/0x16) fire at frame 0x15 (step 42) of effect_capture_a.spr (0x00a4b1b6..0x00a4b2c5).
        bool isLocalTamer = session.Character is null || packet.Tamer == session.Character.Serial;
        state.QueueSound(SoundCaptureThrow);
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
