using DRPG.Server.Data.GameData;
using DRPG.Server.Game.Battle.Cards;
using DRPG.Server.Game.Digimons;
using DRPG.Server.Game.Entities;
using DRPG.Server.Game.Stats;
using DRPG.Server.Network.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Server.Game.Battle;

public enum BattleSide : byte { A, B }

/// <summary>Resultado no 0x6D. <see cref="Cancel"/> é interno (desconexão): não vai para o cliente.</summary>
public enum BattleResult : byte
{
    Win = 1,
    Lose = 2,
    Cancel = 3,
}

/// <summary>Um digimon dentro da batalha, com o estado que só existe nela.</summary>
public sealed class Combatant(Digimon digimon, BattleSide side, Player? owner, WildMember? wild)
{
    public Digimon Digimon { get; } = digimon;
    public BattleSide Side { get; } = side;
    public Player? Owner { get; } = owner;
    public WildMember? Wild { get; } = wild;
    public bool IsWild => Owner is null;
    /// <summary>Barra de ação inteira (o que vai no <c>0x6B</c>/<c>0x67</c>); por dentro enche em contínuo (<see cref="Fill"/>).</summary>
    public int Gauge
    {
        get => (int)Math.Min(BattleFormulas.MaxGauge, Fill);
        set => Fill = value;
    }
    /// <summary>✅ O oficial enche a barra em função do tempo e amostra a cada 200 ms (o 1º <c>0x6B</c> vem com valor parcial).</summary>
    internal double Fill { get; set; }
    /// <summary>Instante (relógio da batalha) a partir do qual a barra volta a encher.</summary>
    internal TimeSpan FillFrom { get; set; } = TimeSpan.MaxValue;
    /// <summary>Último valor mandado no <c>0x6B</c> (o 500 vai uma vez só).</summary>
    internal int LastSentGauge { get; set; } = -1;
    /// <summary>✅ Ações feitas na batalha (u16 no offset 134 da entrada do 0x67).</summary>
    public int Actions { get; set; }
    /// <summary>Ação marcada pelo jogador (0x35); acontece quando a barra enche.</summary>
    public BattleIcon Choice { get; set; }
    public Combatant? ChoiceTarget { get; set; }
    /// <summary>Digimon do time escolhido para invocar (<see cref="BattleIcon.Summon"/>).</summary>
    public Digimon? ChoiceSummon { get; set; }
    public bool GaugeFull => Gauge >= BattleFormulas.MaxGauge;

    public void ClearChoice()
    {
        Choice = BattleIcon.None;
        ChoiceTarget = null;
        ChoiceSummon = null;
    }
}

/// <summary>
/// Batalha PvE, refeita sobre as capturas v322 (docs/mecanicas/batalha.md). Roda só na thread do mundo.
///
/// Abertura: 0x61 (C2S) → 0x62 (S2C serial) → 0x62 (C2S eco) → 0x63 (times) → 0x69 (C2S pronto) →
/// 0x10 (tamer em batalha) → 0x69. Depois as barras enchem (0x6B de todos a cada passo). O jogador marca a
/// ação com 0x35 (2 → 1 marcada, de novo → 4 desmarcada); com a barra cheia ela acontece:
/// ataque/skill 0x35 (3) → 0x68 → [0x6E/0x70/0x80 se derrubou] → 0x67; invocação 0x68 → 0x64 → 0x35 (3);
/// evolução 0x68 → 0x81 → 0x35 (3). O inimigo age sozinho: 0x68 → 0x67. As barras param até o cliente mandar
/// 0x69 no fim da animação. Vitória: … 0x67 → 0xB1 → 0x10 → 0x84 → 0x6D 1 (0xB1, 0x84 e 0x6D um por digimon).
/// Fuga: 0x35 (3) → 0x65 → 0x6A → 0x6D 2.
/// </summary>
public sealed class Battle
{
    /// <summary>✅ Amostragem das barras: um <c>0x6B</c> a cada 200 ms (6 passos de ~33,3 ms do cliente).</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(200);
    /// <summary>
    /// ✅ Abertura, contada do <c>C2S 0x69</c>: o oficial responde o <c>0x69</c> em ~330 ms (mediana 327 ms, 167 batalhas) e a
    /// barra do jogador começa ~520 ms depois disso (mediana 522 ms, 146 amostras extrapoladas do 1º <c>0x6B</c>). O cliente
    /// só conta depois da caminhada de entrada (~16 passos de 33 ms + 1 de relógio), então fica sempre à frente do servidor.
    /// </summary>
    public static readonly TimeSpan OpeningDelay = TimeSpan.FromMilliseconds(850);
    /// <summary>✅ O oficial responde o <c>C2S 0x69</c> da abertura com o <c>S2C 0x69</c> ~330 ms depois (mediana 327 ms, 167 batalhas).</summary>
    public static readonly TimeSpan OpeningReply = TimeSpan.FromMilliseconds(330);
    /// <summary>✅ Abertura dos selvagens: ~80 ms depois do <c>S2C 0x69</c> oficial (mediana 80 ms, 331 amostras) = 410 ms do <c>C2S 0x69</c>.</summary>
    public static readonly TimeSpan WildOpeningDelay = TimeSpan.FromMilliseconds(410);
    /// <summary>✅ Retomada pós-animação: as barras voltam ~190 ms depois do <c>S2C 0x69</c> (mediana 190 ms, 1160 amostras).</summary>
    public static readonly TimeSpan ResumeDelay = TimeSpan.FromMilliseconds(190);
    /// <summary>
    /// ✅ Capturas v322 (153 ações de selvagens): o grau do grupo decide. Veteran com skill aprendida (nível ≥ 1 no <c>0x63</c>)
    /// usou skill em 79 de 79 ações; Beginner em 2 de 26 (❓ ~8 %, amostra pequena). Sem skill aprendida, sempre o básico.
    /// </summary>
    public const double WildBeginnerSkillChance = 0.08;
    /// <summary>❓ Com as duas skills disponíveis, a 1ª saiu em 50 de 78 (~64 %); valor de projeto 2/3.</summary>
    public const double WildFirstSkillShare = 2.0 / 3;
    public const int MaxPerSide = 5;
    /// <summary>❓ Chance do Digimon Graveyard levar o HP do alvo à metade (sem amostra; valor de projeto).</summary>
    public const double HalveEnemyHpProbability = 0.20;

    private enum Phase { Opening, Running, Animating, Over }

    private readonly BattleSystem _system;
    private readonly List<Player> _participants = [];
    private readonly List<Combatant> _teamA = [];
    private readonly List<Combatant> _teamB = [];
    private readonly Dictionary<Player, int> _captureAttempts = [];
    private readonly Dictionary<Player, CardBattleState> _cardStates = [];
    private Phase _phase = Phase.Opening;
    /// <summary>Relógio da batalha (só anda enquanto alguma barra pode encher).</summary>
    private TimeSpan _now;
    /// <summary>Tempo desde a última amostra de 200 ms.</summary>
    private TimeSpan _timer;
    /// <summary>✅ <c>+0xd24</c> do cliente (Haste): as barras do jogador não param até a próxima ação.</summary>
    private bool _barsRunThrough;
    /// <summary>Quem espera o <c>S2C 0x69</c> da abertura, e quando ele sai (<see cref="OpeningReply"/>).</summary>
    private readonly List<(Player Player, TimeSpan At)> _pendingBegin = [];

    internal Battle(BattleSystem system, Player player, WildDigimon wild, Func<WildMember, Digimon> enemyOf, Random random)
    {
        _system = system;
        Wild = wild;
        Zone = player.Zone;
        _participants.Add(player);
        _teamA.Add(new Combatant(player.Leader, BattleSide.A, player, null));

        // ✅ Aura of High-Velocity / "Summon N more Digimon": invoca parceiros vivos extras já na abertura (0x63)
        int autoSummon = player.Character.EquipmentModifiers.Flat(StatModifierKind.AutoSummonPartners);
        if (autoSummon > 0)
        {
            for (int slot = 1; slot < Character.PartySize && _teamA.Count < MaxPerSide && autoSummon > 0; slot++)
            {
                if (player.Character.Party[slot] is { IsKnockedOut: false } partner)
                {
                    _teamA.Add(new Combatant(partner, BattleSide.A, player, null));
                    autoSummon--;
                }
            }
        }
        for (int i = 0; i < wild.Members.Count && _teamB.Count < MaxPerSide; i++)
        {
            var member = wild.Members[i];
            if (i == 0 || random.Next(100) < member.Option.AppearanceRate)
                _teamB.Add(new Combatant(enemyOf(member), BattleSide.B, null, member));
        }
    }

    public Serial Serial { get; } = Serial.New();
    public WildDigimon Wild { get; }
    public World.Zone? Zone { get; }
    public IReadOnlyList<Combatant> TeamA => _teamA;
    public IReadOnlyList<Combatant> TeamB => _teamB;
    public IReadOnlyList<Player> Participants => _participants;
    public bool IsOver => _phase == Phase.Over;
    /// <summary>Barras enchendo (fora da abertura e das animações).</summary>
    public bool IsRunning => _phase == Phase.Running;

    private IEnumerable<Combatant> All => _teamA.Concat(_teamB);
    private Combatant? Find(Serial serial) => All.FirstOrDefault(c => c.Digimon.Serial == serial);
    public bool Contains(Digimon digimon) => All.Any(c => c.Digimon == digimon);

    internal void Start()
    {
        foreach (var player in _participants)
            player.Battle = this;
        Broadcast(new StartBattlePacket(Serial));
    }

    /// <summary>0x62 confirmado pelo cliente: manda os dois times.</summary>
    public void SendTeams(Player player)
    {
        if (_phase == Phase.Opening) player.Send(new BattleCreatePacket(this));
    }

    /// <summary>0x69: o cliente terminou de carregar (abertura) ou de animar (depois de cada ação).</summary>
    public void ClientReady(Player player)
    {
        switch (_phase)
        {
            case Phase.Opening:
                player.Zone?.Broadcast(new RefreshCharacterInfoPacket(player.Character, TamerState.InBattle));
                foreach (var c in All)
                    c.FillFrom = _now + (c.IsWild ? WildOpeningDelay : OpeningDelay);
                _pendingBegin.Add((player, _now + OpeningReply));
                _phase = Phase.Running;
                _timer = TimeSpan.Zero;
                return;
            case Phase.Animating:
                ClearDeadChoices();
                foreach (var c in All)
                    if (!RunsThrough(c))
                        c.FillFrom = _now + ResumeDelay;
                break;
            default:
                return;
        }
        player.Send(new BattleBeginPacket());
        _phase = Phase.Running;
        _timer = TimeSpan.Zero;
    }

    private void SendPendingBegin()
    {
        for (int i = _pendingBegin.Count - 1; i >= 0; i--)
        {
            if (_pendingBegin[i].At > _now) continue;
            _pendingBegin[i].Player.Send(new BattleBeginPacket());
            _pendingBegin.RemoveAt(i);
        }
    }

    /// <summary>Com Haste, as barras do jogador seguem durante a animação (o cliente ignora o <c>0x68</c>).</summary>
    private bool RunsThrough(Combatant c) => _barsRunThrough && !c.IsWild;

    /// <summary>
    /// ✅ As barras enchem em contínuo (<see cref="BattleFormulas.GaugeGain"/> por 200 ms) a partir de <see cref="Combatant.FillFrom"/>
    /// e são amostradas a cada <see cref="TickInterval"/>: <c>0x6B</c> de quem mudou e, com a barra cheia, a ação.
    /// </summary>
    internal void Update(TimeSpan dt)
    {
        while (dt > TimeSpan.Zero && (_phase == Phase.Running || (_phase == Phase.Animating && _barsRunThrough)))
        {
            var chunk = TickInterval - _timer;
            if (chunk > dt) chunk = dt;
            foreach (var (_, at) in _pendingBegin)
                if (at > _now && at - _now < chunk) chunk = at - _now;
            FillGauges(chunk);
            dt -= chunk;
            _timer += chunk;
            SendPendingBegin();
            if (_timer < TickInterval) continue;
            _timer = TimeSpan.Zero;
            Sample();
        }
    }

    private void FillGauges(TimeSpan dt)
    {
        var from = _now;
        _now += dt;
        foreach (var c in All)
        {
            if (c.Digimon.IsKnockedOut || c.GaugeFull) continue;
            if (_phase != Phase.Running && !RunsThrough(c)) continue;
            var start = c.FillFrom > from ? c.FillFrom : from;
            if (start >= _now) continue;
            double perMs = BattleFormulas.GaugeGain(c.Digimon, c.IsWild) / TickInterval.TotalMilliseconds;
            c.Fill = Math.Min(BattleFormulas.MaxGauge, c.Fill + perMs * (_now - start).TotalMilliseconds);
        }
    }

    private void Sample()
    {
        var alive = All.Where(c => !c.Digimon.IsKnockedOut).ToList();
        foreach (var c in alive)
        {
            if (c.FillFrom >= _now || c.Gauge == c.LastSentGauge) continue;
            if (_phase != Phase.Running && !RunsThrough(c)) continue;
            c.LastSentGauge = c.Gauge;
            Broadcast(new ActionCooldownPacket(c.Digimon.Serial, c.Gauge));
        }

        // ✅ quem tem a barra cheia e uma ação age; o selvagem age sozinho, o jogador espera a escolha
        if (_phase == Phase.Running
            && alive.FirstOrDefault(c => c.GaugeFull && (c.IsWild || c.Choice != BattleIcon.None)) is { } actor)
            Act(actor);
    }

    private void Act(Combatant actor)
    {
        _barsRunThrough = false;                // ✅ todo 0x67 começa limpando o +0xd24 do cliente
        if (actor.IsWild)
        {
            var targets = _teamA.Where(c => !c.Digimon.IsKnockedOut).ToList();
            if (targets.Count == 0) return;
            var primary = targets[_system.Random.Next(targets.Count)];
            Attack(actor, primary, ChooseWildSkillSlot(actor.Digimon));
            return;
        }

        var choice = actor.Choice;
        var target = actor.ChoiceTarget;
        var summon = actor.ChoiceSummon;
        actor.ClearChoice();
        var executed = new ActionRequestPacket(BattleAction.Executed, BattleIcon.None, actor.Digimon.Serial, Serial.Empty);

        switch (choice)
        {
            case BattleIcon.Flee:
                Broadcast(executed);
                Flee(actor);
                return;
            case BattleIcon.Summon:
                if (summon is null || !CanSummon(actor, summon)) break;
                Broadcast(new LockActionBarPacket());
                Summon(actor, summon);
                Broadcast(executed);
                return;
            case >= BattleIcon.Evolve1 and <= BattleIcon.Evolve3:
                var options = actor.Digimon.EvolutionOptions();
                int index = choice - BattleIcon.Evolve1;
                if (index >= options.Count) break;
                Broadcast(new LockActionBarPacket());
                actor.Digimon.EvolveTo(options[index]);
                actor.Gauge = 0;
                actor.Actions++;
                Broadcast(new BattleEvolvePacket(actor.Digimon));
                Broadcast(executed);
                _phase = Phase.Animating;
                return;
            case BattleIcon.Capture:
                if (target is null || !CanCapture(actor, target)) break;
                Capture(actor, target);
                return;
            case BattleIcon.Attack or BattleIcon.Skill1 or BattleIcon.Skill2:
                if (target is null || target.Digimon.IsKnockedOut) break;
                Broadcast(executed);
                Attack(actor, target, choice == BattleIcon.Attack ? null : choice - BattleIcon.Skill1);
                return;
        }
        Broadcast(executed);                    // ação que deixou de valer (alvo caiu, VP acabou): perde a vez
        actor.Gauge = 0;
    }

    /// <summary>Tudo o que um golpe precisa depois de resolvidos skill, cards e equipamento.</summary>
    private sealed record AttackPlan(
        Data.GameData.SkillInfo? Skill,
        int SkillLevel,
        List<Combatant> Targets,
        CardAttackContext? Attack,
        CardDefenseContext? Defense,
        Dictionary<Combatant, ActivatedCards> ActivatedCards,
        StatModifiers AttackerEquipment,
        double DamageMultiplier,
        double DefenseMultiplier,
        double AttackerBrMultiplier,
        double TargetBrMultiplier,
        List<Characteristic> AttackCharacteristics);

    /// <summary>✅ Resultado de um alvo no <c>0x67</c> (offset 37): 1 acertou, 3 errou, 4 crítico, 5 combo.</summary>
    public const byte HitLanded = 1, HitMissed = 3, HitCritical = 4, HitCombo = 5;

    /// <summary>
    /// Golpe: resolve skill e modificadores, aplica em cada alvo, ajusta a barra, dá recompensas de nocaute e avisa
    /// (<c>0x67</c>). Termina a batalha se um lado caiu.
    /// </summary>
    /// <param name="skillSlot">null = ataque básico.</param>
    private void Attack(Combatant actor, Combatant target, int? skillSlot)
    {
        Broadcast(new LockActionBarPacket());
        var (skill, skillLevel) = ChooseSkill(actor.Digimon, skillSlot);
        bool alphaInForce = RollAlphaInForce(actor, skill);
        if (HitOnce(actor, target, skill, skillLevel, cards: true, alphaInForce ? [AlphaInForceSecondHit] : null)) return;
        // ✅ o cliente guarda este 0x67 e o toca no passo 9 do Alphamon, sem voltar ao slot (0x007f4080)
        if (alphaInForce && !target.Digimon.IsKnockedOut && HitOnce(actor, target, skill, skillLevel, cards: false, null)) return;
        _phase = Phase.Animating;
    }

    /// <summary>
    /// ✅ EC 100 no <c>0x67</c>: o cliente mostra "Alpha inForce" (0x14) e guarda o <c>0x67</c> seguinte (<c>+0x33b8</c>), que o
    /// Alphamon Ouryuken (0xe2, 0x3f3) toca no fim do golpe.
    /// </summary>
    public const uint AlphaInForceSecondHit = 100;

    /// <summary>
    /// Alpha inForce (EC 20: "15 % de chance de atacar de novo o mesmo alvo com a mesma skill", 30 % em skill). ❓ O EC por
    /// digimon não está nos dados: aqui é do Alphamon Ouryuken, que o cliente sabe repetir.
    /// </summary>
    private bool RollAlphaInForce(Combatant actor, Data.GameData.SkillInfo? skill) =>
        actor.Digimon.Species.Id is 0xe2 or 0x3f3 && _system.Random.NextDouble() < (skill is null ? 0.15 : 0.30);

    /// <summary>Um golpe com o seu <c>0x67</c>. True se a batalha acabou.</summary>
    private bool HitOnce(Combatant actor, Combatant target, Data.GameData.SkillInfo? skill, int skillLevel, bool cards,
        IReadOnlyList<uint>? exclusive)
    {
        var (acting, other) = actor.Side == BattleSide.A ? (_teamA, _teamB) : (_teamB, _teamA);
        var plan = ResolveModifiers(actor, target, skill, skillLevel, acting, other, cards);

        var hits = new Dictionary<Combatant, byte>(plan.Targets.Count);
        var defenses = new Dictionary<Combatant, IReadOnlyList<ushort>>();
        foreach (var victim in plan.Targets)
        {
            var (result, defense) = Strike(actor, victim, plan);
            hits[victim] = result;
            if (defense.Count > 0) defenses[victim] = defense;
        }
        if (plan.AttackCharacteristics.Any(c => c.Kind == CharacteristicKind.Recovery))
            Recover(actor.Digimon, plan.AttackCharacteristics.First(c => c.Kind == CharacteristicKind.Recovery).Percent);

        actor.Actions++;
        actor.Gauge = GaugeAfterAttack(plan.Attack);
        _barsRunThrough = plan.Attack?.BarsRunThrough == true;
        foreach (var c in All)
            if (RunsThrough(c))
                c.FillFrom = _now;
        GrantKnockoutRewards(actor, target, plan);

        byte attackType = skill?.Type ?? Data.GameData.SkillInfo.TypeMelee;
        Broadcast(new ActionResultsPacket(acting, other, actor, hits, attackType, skill?.Id ?? 0,
            plan.ActivatedCards.Count > 0 ? plan.ActivatedCards : null,
            plan.AttackCharacteristics.Select(c => c.Id).ToList(), defenses, exclusive, DamageFont()));

        if (_teamB.All(c => c.Digimon.IsKnockedOut)) End(BattleResult.Win);
        else if (_teamA.All(c => c.Digimon.IsKnockedOut)) End(BattleResult.Lose);
        else return false;
        return true;
    }

    /// <summary>A skill do slot, se está aprendida e o VP paga; senão ataque básico (null).</summary>
    private static (Data.GameData.SkillInfo? Skill, int Level) ChooseSkill(Digimon digimon, int? skillSlot)
    {
        if (skillSlot is { } slot
            && digimon.Current.SkillLevels[slot] >= 1
            && digimon.SkillInfoOf(slot) is { } candidate
            && digimon.SpendVp(candidate.VpCost))
            return (candidate, digimon.Current.SkillLevels[slot]);
        return (null, 0);
    }

    /// <summary>
    /// Cards de ataque (e os efeitos que valem antes do golpe), alvos, cards de defesa e bônus de equipamento,
    /// nessa ordem.
    /// </summary>
    private AttackPlan ResolveModifiers(Combatant actor, Combatant target, Data.GameData.SkillInfo? skill, int skillLevel,
        IReadOnlyList<Combatant> acting, IReadOnlyList<Combatant> other, bool cards = true)
    {
        var activatedCards = new Dictionary<Combatant, ActivatedCards>();
        CardAttackContext? atkCtx = null;
        CardDefenseContext? defCtx = null;

        // ✅ Card Slash de Ataque (col 23 == 1): ativa quando o jogador ataca
        if (cards && actor.Owner is { } attackerOwner
            && CardStateOf(attackerOwner).TryActivate(attackerOwner, CardTrigger.Attack, out var atkActivated))
        {
            activatedCards[actor] = atkActivated;
            atkCtx = CardEffectEvaluator.EvaluateAttack(atkActivated);
            ApplyPreAttackCardEffects(actor, acting, atkCtx);
        }

        int maxTargets = atkCtx?.ForceAllTargets == true ? MaxPerSide : (skill?.TargetCount ?? 1);
        var targets = SelectTargets(target, other, maxTargets);

        // ✅ Card Slash de Defesa (col 23 == 2, conn=446): ativa quando o selvagem ataca o jogador
        if (cards && actor.IsWild && target.Owner is { } defenderOwner
            && CardStateOf(defenderOwner).TryActivate(defenderOwner, CardTrigger.Defense, out var defActivated))
        {
            activatedCards[target] = defActivated;
            defCtx = CardEffectEvaluator.EvaluateDefense(defActivated);
        }

        var equipment = actor.Owner?.Character.EquipmentModifiers ?? StatModifiers.None;
        double equipDamageMult = 1.0 + EquipmentDamageBonusPercent(equipment, skill) / 100.0;
        // Characteristics de ataque (por ação, offsets 64/68 do ator): alcance pela skill, vários alvos pela lista
        bool ranged = skill?.Type == Data.GameData.SkillInfo.TypeRanged;
        var attackCharacteristics = Characteristics.Roll(actor.Digimon.Species.CharacteristicIds, defensive: false, ranged,
            multi: targets.Count > 1, _system.Options.CharacteristicChance, _system.Random);
        return new AttackPlan(
            skill, skillLevel, targets, atkCtx, defCtx, activatedCards, equipment,
            DamageMultiplier: (atkCtx?.DamageMultiplier ?? 1.0) * (defCtx?.IncomingDamageMultiplier ?? 1.0) * equipDamageMult,
            DefenseMultiplier: defCtx?.DefenseMultiplier ?? 1.0,
            AttackerBrMultiplier: atkCtx?.BrMultiplier ?? 1.0,
            TargetBrMultiplier: defCtx?.BrMultiplier ?? 1.0,
            attackCharacteristics);
    }

    /// <summary>
    /// Characteristics num alvo: as de defesa dele (a não ser que Aiming/Detailed do atacante ativou), o dano e a defesa a
    /// mais, crítico/combo com Amplification/Tenderness. ❓ Multiplicadores de <see cref="Configuration.GameOptions"/>.
    /// </summary>
    private (double Damage, double Defense, bool Evaded, byte Kind, List<Characteristic> Defenses) ApplyCharacteristics(
        Combatant victim, AttackPlan plan)
    {
        var attack = plan.AttackCharacteristics;
        var options = _system.Options;
        var defenses = attack.Any(c => c.Kind == CharacteristicKind.IgnoreDefense)
            ? []
            : Characteristics.Roll(victim.Digimon.Species.CharacteristicIds, defensive: true,
                ranged: plan.Skill?.Type == Data.GameData.SkillInfo.TypeRanged, multi: plan.Targets.Count > 1,
                options.CharacteristicChance, _system.Random);
        if (defenses.Any(c => c.Kind == CharacteristicKind.Evasion))
            return (1.0, 1.0, true, HitMissed, defenses);

        double damage = 1.0 + attack.Where(c => c.Kind == CharacteristicKind.Damage).Sum(c => c.Percent) / 100.0;
        double defense = 1.0 + defenses.Where(c => c.Kind == CharacteristicKind.Defense).Sum(c => c.Percent) / 100.0;
        byte kind = HitLanded;
        double strong = 1.0;
        if (attack.Any(c => c.Kind == CharacteristicKind.Combo))
        {
            kind = HitCombo;
            strong = options.ComboMultiplier;
        }
        else if (attack.Any(c => c.Kind == CharacteristicKind.Critical))
        {
            kind = HitCritical;
            strong = options.CriticalMultiplier;
        }
        if (kind != HitLanded)
        {
            double bonus = strong - 1.0;
            if (attack.Any(c => c.Kind == CharacteristicKind.Amplification)) bonus *= 1.0 + options.AmplificationBonus;
            if (defenses.Any(c => c.Kind == CharacteristicKind.Tenderness)) bonus *= 1.0 - options.TendernessReduction;
            damage *= 1.0 + bonus;
        }
        return (damage, defense, false, kind, defenses);
    }

    /// <summary>Recovery: o atacante recupera a porcentagem do HP e do VP máximos.</summary>
    private static void Recover(Digimon digimon, int percent) =>
        digimon.Heal(digimon.Stats.MaxHp * percent / 100, digimon.Stats.MaxVp * percent / 100, 0);

    /// <summary>
    /// Um alvo: Characteristics, fórmula, dano extra dos cards, reflexão, dano e efeitos depois do acerto. Devolve o resultado
    /// do offset 37 e as Characteristics de defesa que ativaram (offsets 72/76).
    /// </summary>
    private (byte Result, IReadOnlyList<ushort> Defenses) Strike(Combatant actor, Combatant victim, AttackPlan plan)
    {
        var attacker = actor.Digimon;
        var atkCtx = plan.Attack;
        var characteristics = ApplyCharacteristics(victim, plan);
        var defenseIds = characteristics.Defenses.Select(c => c.Id).ToList();
        if (characteristics.Evaded) return (HitMissed, defenseIds);
        double damageMultiplier = plan.DamageMultiplier * characteristics.Damage;
        double defenseMultiplier = plan.DefenseMultiplier * characteristics.Defense;
        Hit hit = plan.Skill is { } skill
            ? BattleFormulas.Skill(attacker, victim.Digimon, skill, plan.SkillLevel, _system.Random,
                damageMultiplier, defenseMultiplier, atkCtx?.OverrideAttackerAttribute, atkCtx?.OverrideTargetAttribute,
                plan.AttackerBrMultiplier, plan.TargetBrMultiplier, atkCtx?.GuaranteedHit == true)
            : BattleFormulas.Attack(attacker, victim.Digimon, _system.Random,
                damageMultiplier, defenseMultiplier, atkCtx?.OverrideAttackerAttribute, atkCtx?.OverrideTargetAttribute,
                plan.AttackerBrMultiplier, plan.TargetBrMultiplier, atkCtx?.GuaranteedHit == true);
        if (!hit.Landed) return (HitMissed, defenseIds);

        int damage = CardBonusDamage(hit.Damage, victim.Digimon, atkCtx);

        if (plan.Defense?.ReflectAttack == true)
        {
            attacker.TakeDamage(damage);
            return (characteristics.Kind, defenseIds);
        }

        if (atkCtx?.InstantKill == true)
            damage = Math.Max(damage, victim.Digimon.Hp);
        if (atkCtx?.LeaveOneHp == true && damage >= victim.Digimon.Hp)
            damage = Math.Max(0, victim.Digimon.Hp - 1);

        victim.Digimon.TakeDamage(damage);
        if (atkCtx?.TargetEvpLoss > 0)
            victim.Digimon.Heal(0, 0, -atkCtx.TargetEvpLoss);
        AfterHit(attacker, damage, atkCtx, plan.AttackerEquipment);
        return (characteristics.Kind, defenseIds);
    }

    /// <summary>Dano por HP atual do alvo e a chance de levar o HP do alvo à metade.</summary>
    private int CardBonusDamage(int damage, Digimon victim, CardAttackContext? atkCtx)
    {
        if (atkCtx is null) return damage;
        if (atkCtx.BonusCurrentHpDamageFraction > 0)
            damage += (int)Math.Floor(victim.Hp * atkCtx.BonusCurrentHpDamageFraction);
        if (atkCtx.HalveEnemyHpChance && _system.Random.NextDouble() < HalveEnemyHpProbability)
            damage = Math.Max(damage, victim.Hp / 2);
        return damage;
    }

    /// <summary>Roubo de vida do card e cura por acerto do equipamento.</summary>
    private static void AfterHit(Digimon attacker, int damage, CardAttackContext? atkCtx, StatModifiers equipment)
    {
        if (atkCtx?.LifestealFraction > 0 && damage > 0)
            attacker.Heal((int)Math.Floor(damage * atkCtx.LifestealFraction), 0, 0);
        int onHitHp = equipment.Flat(StatModifierKind.OnHitHealHp), onHitVp = equipment.Flat(StatModifierKind.OnHitHealVp);
        if (onHitHp > 0 || onHitVp > 0)
            attacker.Heal(onHitHp, onHitVp, 0);
    }

    /// <summary>Barra zera depois do golpe, a não ser que um card mantenha parte dela.</summary>
    private static int GaugeAfterAttack(CardAttackContext? atkCtx) =>
        atkCtx?.KeepGaugeFraction > 0
            ? Math.Clamp((int)Math.Round(BattleFormulas.MaxGauge * atkCtx.KeepGaugeFraction), 0, BattleFormulas.MaxGauge)
            : 0;

    /// <summary>
    /// ✅ AoE pode derrubar vários no mesmo golpe: um <c>0x6E</c> por derrotado, antes do <c>0x67</c>. Jogador que derruba
    /// selvagem ganha recompensa; selvagem refletido por Reverse Sevens dá a recompensa ao defensor; digimon do jogador
    /// nocauteado perde 1 % da EXP do nível (✅ conn=408, <c>0x6E</c> negativo).
    /// </summary>
    private void GrantKnockoutRewards(Combatant actor, Combatant target, AttackPlan plan)
    {
        if (actor.Owner is { } owner)
        {
            var standing = _teamA.Where(c => c.Owner == owner && !c.Digimon.IsKnockedOut).ToList();
            foreach (var victim in plan.Targets)
                if (victim.Digimon.IsKnockedOut && victim.Wild is { } member)
                    _system.GrantRewards(owner, actor, standing, member, _teamB.Count);
            return;
        }

        if (plan.Defense?.ReflectAttack == true && actor.Digimon.IsKnockedOut && actor.Wild is { } reflectedWild
            && target.Owner is { } defOwner)
        {
            var standing = _teamA.Where(c => c.Owner == defOwner && !c.Digimon.IsKnockedOut).ToList();
            _system.GrantRewards(defOwner, target, standing, reflectedWild, _teamB.Count);
        }
        foreach (var victim in plan.Targets)
            if (victim.Digimon.IsKnockedOut && victim.Owner is { } victimOwner)
            {
                long lost = victim.Digimon.LoseExp(victim.Digimon.ExpToNextLevel / 100);
                if (lost > 0)
                    victimOwner.Send(new RewardBitExpPacket(victim.Digimon.Serial, -lost, 0));
            }
    }

    private static void ApplyPreAttackCardEffects(Combatant actor, IReadOnlyList<Combatant> allies, CardAttackContext ctx)
    {
        var d = actor.Digimon;

        if (ctx.SelfHpCostPercent > 0 && d.Hp > 1)
        {
            int cost = Math.Min(d.Hp - 1, (int)Math.Floor(d.Hp * ctx.SelfHpCostPercent / 100.0));
            if (cost > 0) d.TakeDamage(cost);
        }

        int healHp = ctx.HealHpFlat + (int)Math.Floor(d.Stats.MaxHp * ctx.HealHpPercent / 100.0);
        int healVp = ctx.HealVpFlat + (int)Math.Floor(d.Stats.MaxVp * ctx.HealVpPercent / 100.0);
        int healEvp = (int)Math.Floor(d.Stats.MaxEvp * ctx.HealEvpPercent / 100.0);
        if (healHp > 0 || healVp > 0 || healEvp > 0)
            d.Heal(healHp, healVp, healEvp);

        if (ctx.PartyHealHpFlat > 0 || ctx.PartyHealHpPercent > 0 || ctx.PartyHealVpPercent > 0 || ctx.PartyHealEvpPercent > 0)
        {
            foreach (var ally in allies)
            {
                if (ally.Owner != actor.Owner || ally.Digimon.IsKnockedOut) continue;
                int pHp = ctx.PartyHealHpFlat + (int)Math.Floor(ally.Digimon.Stats.MaxHp * ctx.PartyHealHpPercent / 100.0);
                int pVp = (int)Math.Floor(ally.Digimon.Stats.MaxVp * ctx.PartyHealVpPercent / 100.0);
                int pEvp = (int)Math.Floor(ally.Digimon.Stats.MaxEvp * ctx.PartyHealEvpPercent / 100.0);
                if (pHp > 0 || pVp > 0 || pEvp > 0)
                    ally.Digimon.Heal(pHp, pVp, pEvp);
            }
        }

        if (ctx.EvolveMax || ctx.EvolveNext)
        {
            var options = d.EvolutionOptions();
            if (options.Count > 0)
                d.EvolveTo(ctx.EvolveMax ? options[^1] : options[0]);
        }
    }

    private static int EquipmentDamageBonusPercent(StatModifiers equip, Data.GameData.SkillInfo? skill)
    {
        int pct = equip.Percent(StatModifierKind.Damage);
        if (skill is null) return pct;
        pct += equip.Percent(skill.TargetCount == 1 ? StatModifierKind.SingleSkillDamage : StatModifierKind.MultiSkillDamage);
        pct += equip.Percent(skill.Type == Data.GameData.SkillInfo.TypeRanged
            ? StatModifierKind.RangedSkillDamage : StatModifierKind.MeleeSkillDamage);
        return pct;
    }

    private CardBattleState CardStateOf(Player player)
    {
        if (_cardStates.TryGetValue(player, out var state)) return state;
        var equip = player.Character.EquipmentModifiers;
        int limit = Math.Max(CardBattleState.MaxCardSlashesPerBattle, equip.Flat(StatModifierKind.CardSlashLimit))
            + equip.Flat(StatModifierKind.ExtraCardSlashes);
        return _cardStates[player] = new CardBattleState(limit);
    }

    /// <summary>✅ C2S 0xA0: equipa um card dos 6 CardSlots do inventário no slot de batalha 0..2.</summary>
    public bool EquipCard(Player player, int slot, uint uid, uint cardId) =>
        _phase is not Phase.Over && _participants.Contains(player) && CardStateOf(player).Equip(player, slot, uid, cardId);

    /// <summary>✅ C2S 0xA1: desequipa o card do slot de batalha 0..2.</summary>
    public bool UnequipCard(Player player, int slot) =>
        _phase is not Phase.Over && _participants.Contains(player) && CardStateOf(player).Unequip(slot);

    public int CardSlashesRemaining(Player player) =>
        _cardStates.TryGetValue(player, out var state) ? state.SlashesRemaining : CardBattleState.MaxCardSlashesPerBattle;

    /// <summary>
    /// Seleciona os alvos vivos de um golpe até <paramref name="maxTargets"/>: o alvo principal sempre entra primeiro
    /// e, em skills multi-alvo (2 ou 5), completa com os demais vivos do time adversário.
    /// </summary>
    private static List<Combatant> SelectTargets(Combatant primary, IReadOnlyList<Combatant> enemyTeam, int maxTargets)
    {
        var list = new List<Combatant>(Math.Min(maxTargets, enemyTeam.Count));
        if (!primary.Digimon.IsKnockedOut)
            list.Add(primary);
        if (list.Count >= maxTargets)
            return list;

        foreach (var candidate in enemyTeam)
        {
            if (candidate == primary || candidate.Digimon.IsKnockedOut) continue;
            list.Add(candidate);
            if (list.Count >= maxTargets) break;
        }
        return list;
    }

    private int? ChooseWildSkillSlot(Digimon digimon) => ChooseWildSkillSlot(digimon, _system.Random);

    internal static int? ChooseWildSkillSlot(Digimon digimon, Random random)
    {
        if (digimon.WildGrade != WildFormulas.GradeVeteran && random.NextDouble() >= WildBeginnerSkillChance) return null;
        int? first = null;
        int? second = null;
        for (int slot = 0; slot < DigimonForm.SkillSlots; slot++)
        {
            if (digimon.Current.SkillLevels[slot] < 1) continue;
            if (digimon.SkillInfoOf(slot) is not { } skill || digimon.Vp < skill.VpCost) continue;
            if (first is null) first = slot;
            else second = slot;
        }
        if (first is null) return null;
        if (second is null) return first;
        return random.NextDouble() < WildFirstSkillShare ? first : second;
    }

    /// <summary>
    /// ✅ Byte 1371 do <c>0x67</c> (<c>+0x3735</c>, <c>0x00a151b0</c>): o item <c>[FONT]</c> equipado, coluna 14 + 1; 0 sem item.
    /// ❓ Com vários jogadores, de quem é a fonte não é conhecido (nenhuma captura tem fonte); usa-se a do 1º participante.
    /// </summary>
    private byte DamageFont() =>
        _participants.FirstOrDefault()?.Character.Inventory.EquippedAt(ItemPlace.Font)?.Info is { Type: FontItemType } font
            ? (byte)(font.FontColumn + 1) : (byte)0;

    /// <summary>Tipo (coluna 2) dos itens <c>[FONT]</c>.</summary>
    public const byte FontItemType = 43;

    public int CaptureAttempts(Player player) => _captureAttempts.GetValueOrDefault(player);

    private bool CanCapture(Combatant actor, Combatant target) =>
        actor.Owner is { } owner && target.IsWild && !target.Digimon.IsKnockedOut
        && CaptureAttempts(owner) < Taming.AttemptsPerBattle && Taming.CanBattleCapture(owner.Character, target.Digimon);

    /// <summary>
    /// ✅ Captura comum (DigimonRPG.bin @ 0x00AF9A30 / 0x00AF9B37): 0x68 → 0xB3 → 0x35 3, depois a animação (0x69).
    /// No sucesso (result = 1), o bloco de 696 bytes em 0xB3+24 DEVE manter o serial do alvo (target.Digimon.Serial):
    /// o cliente procura o inimigo na batalha pelo serial em +28 (0x00AF9B7F), toca a animação de sucesso, faz o
    /// inimigo sumir ([esi+0x210] = 8) e adiciona o digimon ao time via 0xB5A7D0 — sem precisar de 0xEF.
    /// </summary>
    private void Capture(Combatant actor, Combatant target)
    {
        var owner = actor.Owner!;
        _captureAttempts[owner] = CaptureAttempts(owner) + 1;
        actor.Gauge = 0;
        actor.Actions++;
        Broadcast(new LockActionBarPacket());
        Digimon? captured = _system.Random.NextDouble() < _system.Taming.BattleChance
            ? _system.Taming.Tame(owner.Character, target.Digimon.Species, target.Digimon.Serial) : null;
        Broadcast(new BattleCapturePacket(captured is not null, owner.Character.Serial, actor, target, captured));
        Broadcast(new ActionRequestPacket(BattleAction.Executed, BattleIcon.None, actor.Digimon.Serial, Serial.Empty));
        if (captured is not null)
        {
            owner.RequestImmediateSave();
            target.Digimon.TakeDamage(target.Digimon.Hp);
            if (_teamB.All(c => c.Digimon.IsKnockedOut))
            {
                End(BattleResult.Win);
                return;
            }
        }
        _phase = Phase.Animating;
    }

    private bool CanSummon(Combatant actor, Digimon digimon) =>
        _teamA.Count < MaxPerSide && actor.Owner is { } owner && owner.Character.SlotOf(digimon) >= 0
        && !Contains(digimon) && !digimon.IsKnockedOut;

    /// <summary>✅ Invocação (sessão 56): o digimon entra no time A na próxima posição, com a barra zerada.</summary>
    private void Summon(Combatant actor, Digimon digimon)
    {
        var c = new Combatant(digimon, BattleSide.A, actor.Owner, null);
        _teamA.Add(c);
        actor.Gauge = 0;
        actor.Actions++;
        Broadcast(new BattleSummonPacket(_teamA.Count - 1, digimon));
        _phase = Phase.Animating;
    }

    private void Flee(Combatant actor)
    {
        Broadcast(new FleeDigimonPacket(actor.Digimon.Serial));
        if (actor.Owner is { } owner)
            Broadcast(new FleeTamerPacket(owner.Character.Serial));
        End(BattleResult.Lose, fled: true);
    }

    /// <summary>✅ Escolha apontando para um inimigo derrubado: o oficial desmarca (0x35 4, ícone e alvo zerados).</summary>
    private void ClearDeadChoices()
    {
        foreach (var c in _teamA.Where(c => c.ChoiceTarget is { Digimon.IsKnockedOut: true }))
        {
            c.ClearChoice();
            Broadcast(new ActionRequestPacket(BattleAction.Cleared, BattleIcon.None, c.Digimon.Serial, Serial.Empty));
        }
    }

    /// <summary>
    /// 0x35: o jogador clicou numa ação. ✅ Alterna: marca (1) ou, se é a mesma, desmarca (4); o servidor
    /// devolve o ícone e o alvo. Vale também durante a animação (o cliente manda antes do 0x69).
    /// </summary>
    public void RequestAction(Player player, BattleIcon icon, Serial requester, Serial target)
    {
        if (_phase is Phase.Opening or Phase.Over) return;
        if (Find(requester) is not { } actor || actor.Owner != player || actor.Digimon.IsKnockedOut) return;

        Combatant? victim = null;
        Digimon? summon = null;
        switch (icon)
        {
            case BattleIcon.Attack:
                victim = Find(target);
                if (victim is null || victim.Side == actor.Side || victim.Digimon.IsKnockedOut) return;
                break;
            case BattleIcon.Skill1 or BattleIcon.Skill2:
                victim = Find(target);
                if (victim is null || victim.Side == actor.Side || victim.Digimon.IsKnockedOut) return;
                int slot = icon - BattleIcon.Skill1;
                // ✅ skill só depois de aprendida (nível 0 no bloco antes do nível exigido) e com VP para o custo
                if (actor.Digimon.Current.SkillLevels[slot] < 1 || actor.Digimon.SkillInfoOf(slot) is not { } skill
                    || actor.Digimon.Vp < skill.VpCost) return;
                break;
            case BattleIcon.Capture:
                victim = Find(target);
                if (victim is null || victim.Side == actor.Side || !CanCapture(actor, victim)) return;
                break;
            case BattleIcon.Summon:
                summon = player.Character.FindDigimon(target);
                if (summon is null || !CanSummon(actor, summon)) return;
                break;
            case BattleIcon.Flee:
                break;
            case >= BattleIcon.Evolve1 and <= BattleIcon.Evolve3:
                if (icon - BattleIcon.Evolve1 >= actor.Digimon.EvolutionOptions().Count) return;
                break;
            default:
                player.SendDebug($"Unhandled BattleIcon 0x{(ushort)icon:X}");
                return;                             // ❓ itens ainda não
        }

        bool same = actor.Choice == icon && actor.ChoiceTarget == victim && actor.ChoiceSummon == summon;
        actor.ClearChoice();
        if (!same)
        {
            actor.Choice = icon;
            actor.ChoiceTarget = victim;
            actor.ChoiceSummon = summon;
        }
        var targetSerial = victim?.Digimon.Serial ?? summon?.Serial ?? Serial.Empty;
        Broadcast(new ActionRequestPacket(same ? BattleAction.Cleared : BattleAction.Selected, icon, requester, targetSerial));
    }

    /// <summary>0x9E: formas para as quais o digimon pode evoluir agora (✅ só em batalha nas capturas).</summary>
    public IReadOnlyList<Data.GameData.DigimonSpecies> EvolutionOptions(Player player, uint digimonUid)
    {
        var c = _teamA.FirstOrDefault(c => c.Owner == player && c.Digimon.Uid == digimonUid);
        return c is null || c.Digimon.IsKnockedOut || _phase is Phase.Opening or Phase.Over ? [] : c.Digimon.EvolutionOptions();
    }

    /// <summary>Comando de GM: derruba um lado inteiro e encerra.</summary>
    public void KnockOut(BattleSide side)
    {
        if (IsOver) return;
        var owner = _participants.FirstOrDefault();
        foreach (var c in side == BattleSide.A ? _teamA : _teamB)
        {
            if (c.Digimon.IsKnockedOut) continue;
            c.Digimon.TakeDamage(c.Digimon.Hp);
            if (owner is not null && c.Wild is { } member && _teamA.FirstOrDefault(a => !a.Digimon.IsKnockedOut) is { } killer)
                _system.GrantRewards(owner, killer, _teamA.Where(a => a.Owner == owner && !a.Digimon.IsKnockedOut).ToList(), member, _teamB.Count);
        }
        End(side == BattleSide.B ? BattleResult.Win : BattleResult.Lose);
    }

    /// <summary>Jogador saiu (desconectou). Sem ninguém, a batalha acaba sem resultado.</summary>
    internal void Remove(Player player)
    {
        _participants.Remove(player);
        player.Battle = null;
        bool keepEvolution = player.Character.EquipmentModifiers.Has(StatModifierKind.MaintainEvolution);
        foreach (var c in _teamA.Where(c => c.Owner == player))
            if (!keepEvolution || c.Digimon.IsKnockedOut)
                c.Digimon.Devolve();
        if (_participants.Count == 0)
            End(BattleResult.Cancel);
    }

    private void End(BattleResult result, bool fled = false)
    {
        if (IsOver) return;
        _phase = Phase.Over;

        if (result != BattleResult.Cancel)
        {
            bool sendSummary = !fled;
            foreach (var player in _participants)
            {
                var mine = _teamA.Where(c => c.Owner == player).ToList();
                // ✅ conn=92 pid=5614..5618: atualiza vitórias/derrotas e envia 0x4F (título ganho) ANTES de 0xB1/0x10/0x84/0x6D
                foreach (var c in mine)
                {
                    c.Digimon.TotalBattles++;
                    if (result == BattleResult.Win) c.Digimon.TotalWins++;
                    DigimonTitles.CheckAndNotify(player, c.Digimon);
                }
                // ✅ Vitória e derrota por nocaute (conn=408) mandam 0xB1 e 0x84 por digimon; fuga manda só 0x65/0x6A/0x6D
                if (sendSummary)
                    foreach (var _ in mine)
                        player.Send(new TamerExpPacket(player.Character));
                bool keepEvolution = player.Character.EquipmentModifiers.Has(StatModifierKind.MaintainEvolution);
                foreach (var c in mine)
                {
                    // ✅ evoluído volta para a forma-base no fim, exceto com Aura de manutenção de evolução (e vivo)
                    if (!keepEvolution || c.Digimon.IsKnockedOut)
                        c.Digimon.Devolve();
                }
                player.Zone?.Broadcast(new RefreshCharacterInfoPacket(player.Character, TamerState.Idle));
                foreach (var c in mine)
                {
                    if (sendSummary) player.Send(new BattleDigimonStatusPacket(c.Digimon));
                    // ✅ conn=408 (S2C 0xB4 pid=313462): apenas o líder revive no mapa (HP = 10) para voltar a regenerar;
                    // os demais digimons nocauteados permanecem com HP = 0 (sem regeneração automática)
                    if (c.Digimon == player.Leader && c.Digimon.IsKnockedOut)
                        c.Digimon.Heal(10, 0, 0);
                }
                foreach (var _ in mine)
                    player.Send(new BattleEndPacket(result));
                if (_cardStates.TryGetValue(player, out var cardState) && cardState.AnyConsumed)
                    player.RequestImmediateSave();
            }
        }

        _system.Finish(this, result);
        foreach (var player in _participants)
        {
            player.Battle = null;
            player.NextRecoveryAt = _system.Now + World.Zone.RecoveryAfterBattle;
        }
        _participants.Clear();
    }

    private void Broadcast(ServerPacket packet)
    {
        if (_participants.Count == 0) return;
        var frame = packet.Encode();
        foreach (var player in _participants)
            player.Session.SendFrame(frame);
    }

    public override string ToString() => $"batalha {Serial} ({_phase})";
}
