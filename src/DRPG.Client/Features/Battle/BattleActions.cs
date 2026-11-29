using DRPG.Client.Net;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// Everything the player asks of a battle, and the only place in <c>Features/Battle/</c> that sends battle C2S packets
/// (✅ v322 <c>0x00ae89b0</c>, <c>0x00ae8e40</c>, <c>0x00ae9a00</c>, <c>0x00ae9140</c>, <c>0x00b598c0</c>, <c>0x00b59ef0</c>,
/// <c>0x00ada540</c>).
/// </summary>
public sealed class BattleActions(WorldSession session, BattleState state)
{
    /// <summary>✅ <c>0x00afaea0</c>: echoes <c>C2S 0x62</c> with the battle serial.</summary>
    public void ConfirmBattle(Serial battleSerial) => session.SendBattleConfirm(battleSerial);

    /// <summary>✅ <c>0x00ae9140</c>: sends <c>C2S 0x69</c> ready signal (battle start and after each action animation).</summary>
    public void SendReady()
    {
        if (state.BattleSerial == Serial.Empty)
            return;
        session.SendBattleReady(state.BattleSerial);
        state.AcknowledgeReadySent();
    }

    /// <summary>✅ <c>0x00b65470</c>: selects Attack (F1), Skill 1 (F2) or Skill 2 (F3) for the active digimon.</summary>
    public void SetAttackMode(BattleAttackMode mode)
    {
        if (!state.InputEnabled || state.ActiveDigimon is not { IsAlive: true } active)
            return;
        if (mode == BattleAttackMode.Skill1 && !CanUseSkill(active, active.Status.Skill1))
            return;
        if (mode == BattleAttackMode.Skill2 && !CanUseSkill(active, active.Status.Skill2))
            return;
        active.AttackMode = mode;
        state.CaptureMode = false;
    }

    /// <summary>
    /// ✅ <c>0x00b4c1a0</c> lines 118-126 + <c>0x00ae89b0</c> / <c>0x00ae8e40</c>:
    /// clicks an enemy digimon on the battlefield to attack, cast the selected skill, or attempt capture.
    /// </summary>
    public void ClickEnemy(Serial enemySerial)
    {
        if (!state.InputEnabled || state.ActiveDigimon is not { IsAlive: true } active)
            return;
        var enemy = state.FindEnemy(enemySerial);
        if (enemy is null || !enemy.IsAlive)
            return;

        if (state.CaptureMode)
        {
            RequestCapture(active, enemy);
            return;
        }

        BattleActionIcon icon;
        switch (active.AttackMode)
        {
            case BattleAttackMode.Skill1 when CanUseSkill(active, active.Status.Skill1):
                icon = BattleActionIcon.Skill1;
                break;

            case BattleAttackMode.Skill2 when CanUseSkill(active, active.Status.Skill2):
                icon = BattleActionIcon.Skill2;
                break;

            default:
                // ✅ 0x00b65470 lines 55-91: falls back to basic Attack when skill VP/level is no longer met
                active.AttackMode = BattleAttackMode.Attack;
                icon = BattleActionIcon.Attack;
                break;
        }

        session.SendBattleAction(icon, active.Serial, enemy.Serial);
    }

    /// <summary>✅ <c>0x00b65a70</c>: toggles Capture targeting mode (key C).</summary>
    public void ToggleCaptureMode()
    {
        if (!state.InputEnabled)
            return;
        if (!state.CanCaptureMore)
        {
            state.CaptureMode = false;
            return;
        }
        state.CaptureMode = !state.CaptureMode;
    }

    /// <summary>✅ <c>0x00ae8e40</c>: validates client-side capture comfort rules and sends <c>C2S 0x35</c> icon <c>0x01</c>.</summary>
    private void RequestCapture(BattleCombatant active, BattleCombatant enemy)
    {
        state.CaptureMode = false;
        if (!state.CanCaptureMore)
            return;
        // ✅ 0x00ae8e40 lines 68-72: player stage >= 2 (Rookie+), enemy stage < 2 (In-Training), player level > enemy level
        if (active.Status.Stage < 2 || enemy.Status.Stage >= 2 || active.Status.Level <= enemy.Status.Level)
            return;
        session.SendBattleAction(BattleActionIcon.Capture, active.Serial, enemy.Serial);
    }

    /// <summary>✅ <c>0x00ae9a00</c>: sends <c>C2S 0x35</c> Flee (<c>0x04</c>) for the active digimon (Ctrl+X).</summary>
    public void RequestFlee()
    {
        if (!state.InputEnabled || state.ActiveDigimon is not { IsAlive: true } active)
            return;
        state.CaptureMode = false;
        session.SendBattleAction(BattleActionIcon.Flee, active.Serial, Serial.Empty);
    }

    /// <summary>✅ Summon a standby party digimon into battle (<c>C2S 0x35</c> icon <c>0x02</c>).</summary>
    public void RequestSummon(Serial standbyDigimonSerial)
    {
        if (!state.InputEnabled || state.ActiveDigimon is not { IsAlive: true } active)
            return;
        if (standbyDigimonSerial == Serial.Empty || state.FindPlayer(standbyDigimonSerial) is not null)
            return;
        state.CaptureMode = false;
        session.SendBattleAction(BattleActionIcon.Summon, active.Serial, standbyDigimonSerial);
    }

    /// <summary>✅ Request unlocked evolution list (<c>C2S 0x9E</c>) for the active digimon.</summary>
    public void RequestEvolutionList()
    {
        if (!state.InputEnabled || state.ActiveDigimon is not { IsAlive: true } active)
            return;
        session.SendBattleEvolutionList(active.Status.Uid);
    }

    /// <summary>✅ Select battle evolution option 0..2 (<c>C2S 0x35</c> icons <c>0x14..0x16</c>).</summary>
    public void RequestEvolve(int optionIndex)
    {
        if (!state.InputEnabled || state.ActiveDigimon is not { IsAlive: true } active)
            return;
        var icon = optionIndex switch
        {
            0 => BattleActionIcon.Evolve1,
            1 => BattleActionIcon.Evolve2,
            2 => BattleActionIcon.Evolve3,
            _ => BattleActionIcon.None,
        };
        if (icon == BattleActionIcon.None)
            return;
        state.CaptureMode = false;
        session.SendBattleAction(icon, active.Serial, Serial.Empty);
    }

    /// <summary>✅ <c>0x00b598c0</c>: equips a card from Card Slots (0..5) into battle slot (0..2) via <c>C2S 0xA0</c>.</summary>
    public bool EquipCard(int battleSlot, int cardSlotIndex)
    {
        if (!state.InputEnabled || battleSlot is < 0 or >= 3)
            return false;
        if (state.RemainingCardSlashes <= 0)
            return false;
        var cards = session.Character?.CardSlots;
        if (cards is null || cardSlotIndex < 0 || cardSlotIndex >= cards.Length)
            return false;
        var card = cards[cardSlotIndex];
        if (card.IsEmpty || card.Amount == 0)
            return false;

        // Prevent equipping the exact same card stack in two battle slots simultaneously
        for (int i = 0; i < 3; i++)
        {
            if (i != battleSlot && state.EquippedCards[i] is { } existing && existing.Uid == card.Uid)
                return false;
        }

        state.EquipBattleCard(battleSlot, cardSlotIndex, card);
        session.SendBattleCardEquip((uint)battleSlot, card);
        return true;
    }

    /// <summary>✅ <c>0x00b59ef0</c>: unequips battle Card Slash slot 0..2 via <c>C2S 0xA1</c>.</summary>
    public void UnequipCard(int battleSlot)
    {
        if (!state.InputEnabled || battleSlot is < 0 or >= 3 || state.EquippedCards[battleSlot] is null)
            return;
        state.UnequipBattleCard(battleSlot);
        session.SendBattleCardUnequip((uint)battleSlot);
    }

    /// <summary>✅ <c>0x00b59fb0</c>: unequips all 3 battle Card Slash slots (key ~).</summary>
    public void UnequipAllCards()
    {
        for (int i = 0; i < 3; i++)
            UnequipCard(i);
    }

    /// <summary>✅ <c>0x00ada540</c>: sends <c>C2S 0xB4</c> for each digimon on exit from the battle result screen.</summary>
    public void ReturnDigimonStatuses(IReadOnlyList<DigimonStatus> statuses)
    {
        for (int i = 0; i < statuses.Count; i++)
            if (!statuses[i].IsEmpty)
                session.SendSingleDigimonInfo(statuses[i]);
    }

    /// <summary>✅ <c>0x00b67e70</c>: skill is usable when learned (<c>Level &gt; 0</c>), digimon meets <c>RequiredLevel</c>, and <c>Vp &gt;= RequiredLevel + 20</c>.</summary>
    public static bool CanUseSkill(BattleCombatant combatant, DigimonSkill skill)
    {
        if (skill.Id == 0 || skill.Level <= 0 || combatant.Status.Level < skill.RequiredLevel)
            return false;
        return combatant.Status.Vp >= 20 + skill.RequiredLevel;
    }
}
