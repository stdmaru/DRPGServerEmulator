namespace DRPG.Server.Game.Battle;

/// <summary>O que uma Characteristic faz quando ativa (texto da <c>attribute_us</c>).</summary>
public enum CharacteristicKind : byte
{
    Damage,
    Critical,
    Combo,
    Recovery,
    Amplification,
    IgnoreDefense,
    Defense,
    Evasion,
    Tenderness,
}

/// <summary>Alcance do golpe a que a Characteristic responde (coluna 3 da <c>attribute_us</c>: 1 corpo a corpo, 2 distância, 0 todos).</summary>
public enum CharacteristicRange : byte { All = 0, Melee = 1, Ranged = 2 }

/// <summary>Alvos do golpe (coluna 4: 1 alvo único, 5 vários, 0 todos).</summary>
public enum CharacteristicTargets : byte { All = 0, Single = 1, Multi = 5 }

/// <param name="Defensive">✅ Coluna 2 da <c>attribute_us</c>: 1 ataque, 2 defesa.</param>
/// <param name="Percent">Dano ou defesa a mais (Damage/Defense), ou cura de HP/VP (Recovery).</param>
public sealed record Characteristic(ushort Id, CharacteristicKind Kind, bool Defensive, CharacteristicRange Range,
    CharacteristicTargets Targets, int Percent = 0)
{
    /// <summary>A Characteristic responde a este golpe (alcance e número de alvos).</summary>
    public bool Applies(bool ranged, bool multi) =>
        (Range == CharacteristicRange.All || (Range == CharacteristicRange.Ranged) == ranged)
        && (Targets == CharacteristicTargets.All || (Targets == CharacteristicTargets.Multi) == multi);
}

/// <summary>
/// ✅ As 41 Characteristics da <c>attribute_us</c> (tipo, alcance e alvos das colunas 2..4; efeito e porcentagem do texto).
/// ❓ A chance de ativação e os multiplicadores de crítico/combo não estão nos dados (ver <c>GameOptions</c>).
/// </summary>
public static class Characteristics
{
    private const CharacteristicRange M = CharacteristicRange.Melee, R = CharacteristicRange.Ranged, A = CharacteristicRange.All;
    private const CharacteristicTargets S = CharacteristicTargets.Single, X = CharacteristicTargets.Multi, T = CharacteristicTargets.All;

    private static readonly Dictionary<ushort, Characteristic> ById = new Characteristic[]
    {
        new(1, CharacteristicKind.Damage, false, M, S, 10),      // Fight
        new(2, CharacteristicKind.Damage, false, M, S, 15),      // Rush
        new(3, CharacteristicKind.Damage, false, M, S, 20),      // Devotion
        new(4, CharacteristicKind.Critical, false, M, S),        // Stroke
        new(5, CharacteristicKind.Defense, true, M, S, 10),      // Mid-Air
        new(6, CharacteristicKind.Defense, true, M, S, 15),      // Steel
        new(7, CharacteristicKind.Defense, true, M, S, 20),      // Elasticity
        new(8, CharacteristicKind.Evasion, true, M, S),          // Avoid
        new(9, CharacteristicKind.Damage, false, R, S, 10),      // Rage
        new(10, CharacteristicKind.Damage, false, R, S, 15),     // Immeasurable
        new(11, CharacteristicKind.Damage, false, R, S, 20),     // Gale
        new(12, CharacteristicKind.Critical, false, R, S),       // Sniping
        new(13, CharacteristicKind.Defense, true, R, S, 10),     // In the Pit
        new(14, CharacteristicKind.Defense, true, R, S, 15),     // Closed Off
        new(15, CharacteristicKind.Defense, true, R, S, 20),     // Wall of Wind
        new(16, CharacteristicKind.Evasion, true, R, S),         // Presentiment
        new(17, CharacteristicKind.Damage, false, R, X, 10),     // All at Once
        new(18, CharacteristicKind.Damage, false, R, X, 15),     // Flame
        new(19, CharacteristicKind.Damage, false, R, X, 20),     // Madness
        new(20, CharacteristicKind.Critical, false, R, X),       // Sharpshooter
        new(21, CharacteristicKind.Defense, true, R, X, 10),     // Protection
        new(22, CharacteristicKind.Defense, true, R, X, 15),     // Blessing
        new(23, CharacteristicKind.Defense, true, R, X, 20),     // Guard
        new(24, CharacteristicKind.Evasion, true, R, X),         // Wind Protection
        new(25, CharacteristicKind.Defense, true, R, T, 15),     // Wall of Steel
        new(26, CharacteristicKind.Defense, true, M, T, 20),     // Meteor Wall
        new(27, CharacteristicKind.IgnoreDefense, false, R, T),  // Aiming
        new(28, CharacteristicKind.IgnoreDefense, false, M, T),  // Detailed
        new(29, CharacteristicKind.Combo, false, A, T),          // Double Attack
        new(30, CharacteristicKind.Recovery, false, A, T, 15),   // Recovery
        new(31, CharacteristicKind.Amplification, false, A, T),  // Amplification
        new(32, CharacteristicKind.Tenderness, true, A, T),      // Tenderness
        new(33, CharacteristicKind.Critical, false, A, T),       // Boom
        new(34, CharacteristicKind.Defense, true, M, X, 15),     // Care
        new(35, CharacteristicKind.Damage, false, M, S, 25),     // Whole Body
        new(36, CharacteristicKind.Damage, false, R, S, 25),     // Typhoon
        new(37, CharacteristicKind.Damage, false, R, X, 25),     // Reckless
        new(38, CharacteristicKind.Damage, false, M, X, 10),     // -
        new(39, CharacteristicKind.Damage, false, M, X, 15),     // Break into Pieces
        new(40, CharacteristicKind.Damage, false, M, X, 20),     // Melee
        new(41, CharacteristicKind.Critical, false, M, X),       // Characterity_US41
    }.ToDictionary(c => c.Id);

    public static Characteristic? Find(ushort id) => ById.GetValueOrDefault(id);

    /// <summary>
    /// As Characteristics de <paramref name="ids"/> do lado pedido que respondem ao golpe e ativam no sorteio; o <c>0x67</c>
    /// leva no máximo 2 por lado (offsets 64/68 ataque, 72/76 defesa).
    /// </summary>
    public static List<Characteristic> Roll(IEnumerable<ushort> ids, bool defensive, bool ranged, bool multi, double chance,
        Random random)
    {
        var fired = new List<Characteristic>(2);
        foreach (var id in ids)
        {
            if (fired.Count == 2) break;
            if (Find(id) is not { } c || c.Defensive != defensive || !c.Applies(ranged, multi)) continue;
            if (random.NextDouble() < chance) fired.Add(c);
        }
        return fired;
    }
}
