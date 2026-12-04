using System.Net;
using System.Text.RegularExpressions;
using DRPG.Server.Network;
using DRPG.Server.Game.Entities;
using Microsoft.Extensions.Options;

namespace DRPG.Server.Configuration;

/// <summary>
/// Validação das seções do appsettings na partida (<c>ValidateOnStart</c>). Valor fora do intervalo derruba a partida
/// com a lista de erros, em vez de virar comportamento estranho em jogo. Os limites aqui são de sanidade; o que depende
/// das tabelas (mapa inicial existe) é conferido por quem carrega as tabelas.
/// </summary>
internal sealed class OptionsErrors
{
    private readonly List<string> _errors = [];

    public void Check(bool ok, string message)
    {
        if (!ok) _errors.Add(message);
    }

    public void Range(double value, double min, double max, string name) =>
        Check(double.IsFinite(value) && value >= min && value <= max, $"{name} = {value}: precisa estar entre {min} e {max}");

    public ValidateOptionsResult Result() =>
        _errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(_errors);
}

public sealed class ServersOptionsValidator : IValidateOptions<ServersOptions>
{
    public ValidateOptionsResult Validate(string? name, ServersOptions o)
    {
        var e = new OptionsErrors();
        var endpoints = new[] { ("Login", o.Login), ("Channel", o.Channel), ("Map", o.Map), ("Global", o.Global) };
        foreach (var (server, endpoint) in endpoints)
        {
            e.Range(endpoint.Port, 1, 65535, $"{ServersOptions.Section}:{server}:Port");
            e.Check(IPAddress.TryParse(endpoint.BindIP, out _), $"{ServersOptions.Section}:{server}:BindIP = '{endpoint.BindIP}': não é um IP");
        }
        e.Check(endpoints.Select(x => x.Item2.Port).Distinct().Count() == endpoints.Length,
            $"{ServersOptions.Section}: os quatro servidores precisam de portas diferentes");
        return e.Result();
    }
}

public sealed partial class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    /// <summary>O nome entra em <c>CREATE DATABASE `nome`</c>: só letras, números e sublinhado.</summary>
    [GeneratedRegex("^[A-Za-z0-9_]{1,64}$")]
    private static partial Regex SafeName();

    public ValidateOptionsResult Validate(string? name, DatabaseOptions o)
    {
        var e = new OptionsErrors();
        const string s = DatabaseOptions.Section;
        e.Check(!string.IsNullOrWhiteSpace(o.Host), $"{s}:Host vazio");
        e.Range(o.Port, 1, 65535, $"{s}:Port");
        e.Check(!string.IsNullOrWhiteSpace(o.User), $"{s}:User vazio");
        e.Check(SafeName().IsMatch(o.Name), $"{s}:Name = '{o.Name}': use só letras, números e '_' (até 64)");
        e.Check(!string.IsNullOrWhiteSpace(o.MigrationsPath), $"{s}:MigrationsPath vazio");
        e.Range(o.ConnectTimeoutSeconds, 1, 600, $"{s}:ConnectTimeoutSeconds");
        return e.Result();
    }
}

public sealed class PersistenceOptionsValidator : IValidateOptions<PersistenceOptions>
{
    public ValidateOptionsResult Validate(string? name, PersistenceOptions o)
    {
        var e = new OptionsErrors();
        const string s = PersistenceOptions.Section;
        e.Range(o.MaxAttempts, 1, 20, $"{s}:MaxAttempts");
        e.Range(o.RetryBaseMilliseconds, 1, 60_000, $"{s}:RetryBaseMilliseconds");
        e.Range(o.RetryMaxMilliseconds, 1, 600_000, $"{s}:RetryMaxMilliseconds");
        e.Check(o.RetryMaxMilliseconds >= o.RetryBaseMilliseconds, $"{s}:RetryMaxMilliseconds menor que {s}:RetryBaseMilliseconds");
        e.Check(!string.IsNullOrWhiteSpace(o.DeadLetterPath), $"{s}:DeadLetterPath vazio");
        e.Range(o.ReplaySeconds, 5, 3600, $"{s}:ReplaySeconds");
        return e.Result();
    }
}

public sealed class NetworkOptionsValidator : IValidateOptions<NetworkOptions>
{
    public ValidateOptionsResult Validate(string? name, NetworkOptions o)
    {
        var e = new OptionsErrors();
        const string s = NetworkOptions.Section;
        e.Range(o.AccountTicketSeconds, 5, 600, $"{s}:AccountTicketSeconds");
        e.Range(o.MaxConnections, 1, 100_000, $"{s}:MaxConnections");
        e.Range(o.MaxConnectionsPerIp, 1, 1000, $"{s}:MaxConnectionsPerIp");
        e.Check(o.MaxConnectionsPerIp <= o.MaxConnections, $"{s}:MaxConnectionsPerIp maior que {s}:MaxConnections");
        e.Range(o.AuthTimeoutSeconds, 1, 600, $"{s}:AuthTimeoutSeconds");
        e.Range(o.IdleTimeoutSeconds, 200, 3600, $"{s}:IdleTimeoutSeconds");       // keepalive de ~167 s
        e.Range(o.MapIdleTimeoutSeconds, 15, 3600, $"{s}:MapIdleTimeoutSeconds");   // keepalive de ~5 s
        RateLimit(e, o.Packets, $"{s}:Packets", minPerSecond: 10);
        foreach (var (role, limits) in o.OpcodeLimits)
        {
            e.Check(Enum.IsDefined(role), $"{s}:OpcodeLimits:{role}: servidor desconhecido");
            foreach (var (opcode, limit) in limits)
            {
                e.Check(OpcodeNames.TryParse(role, opcode, out _), $"{s}:OpcodeLimits:{role}:{opcode}: opcode desconhecido em {role}");
                RateLimit(e, limit, $"{s}:OpcodeLimits:{role}:{opcode}", minPerSecond: 0.01);
            }
        }
        e.Range(o.MaxPendingWorldWork, 8, 10_000, $"{s}:MaxPendingWorldWork");
        return e.Result();
    }

    private static void RateLimit(OptionsErrors e, RateLimitOptions limit, string name, double minPerSecond)
    {
        e.Range(limit.PerSecond, minPerSecond, 10_000, $"{name}:PerSecond");
        e.Range(limit.Burst, 1, 10_000, $"{name}:Burst");
    }
}

public sealed class GameOptionsValidator : IValidateOptions<GameOptions>
{
    public ValidateOptionsResult Validate(string? name, GameOptions o)
    {
        var e = new OptionsErrors();
        const string s = GameOptions.Section;
        e.Check(!string.IsNullOrWhiteSpace(o.ResourcesPath), $"{s}:ResourcesPath vazio");
        e.Check(!string.IsNullOrWhiteSpace(o.ClientTablePath), $"{s}:ClientTablePath vazio");
        e.Range(o.DigimonMaxLevel, 1, ushort.MaxValue, $"{s}:DigimonMaxLevel");
        e.Range(o.MaxStackPerItem, 1, ushort.MaxValue, $"{s}:MaxStackPerItem");
        e.Range(o.ExpRate, 0, 1000, $"{s}:ExpRate");
        e.Range(o.BitRate, 0, 1000, $"{s}:BitRate");
        e.Range(o.CaptureChance, 0, 1, $"{s}:CaptureChance");
        e.Range(o.CharacteristicChance, 0, 1, $"{s}:CharacteristicChance");
        e.Range(o.CriticalMultiplier, 1, 10, $"{s}:CriticalMultiplier");
        e.Range(o.ComboMultiplier, 1, 10, $"{s}:ComboMultiplier");
        e.Range(o.AmplificationBonus, 0, 1, $"{s}:AmplificationBonus");
        e.Range(o.TendernessReduction, 0, 1, $"{s}:TendernessReduction");
        e.Check(Enum.IsDefined(o.SecondaryPasswordMode), $"{s}:SecondaryPasswordMode inválido");
        e.Range(o.FourthStarterDigimon, 0, 3, $"{s}:FourthStarterDigimon");
        e.Range(o.StartPosX, 0, short.MaxValue, $"{s}:StartPosX");
        e.Range(o.StartPosY, 0, short.MaxValue, $"{s}:StartPosY");
        e.Range(o.AutosaveSeconds, 5, 3600, $"{s}:AutosaveSeconds");
        e.Range(o.EventPollSeconds, 5, 86_400, $"{s}:EventPollSeconds");
        e.Range(o.NpcInteractionRange, 1, 50, $"{s}:NpcInteractionRange");
        e.Range(o.WildInteractionRange, 1, 50, $"{s}:WildInteractionRange");
        e.Range(o.DropPickupRange, 1, 50, $"{s}:DropPickupRange");
        e.Range(o.DefaultDepositorySlots, 0, Character.MaxDepositorySlots, $"{s}:DefaultDepositorySlots");
        e.Range(o.DigimonDepositoryFee, -1, 1_000_000_000, $"{s}:DigimonDepositoryFee");
        return e.Result();
    }
}

public sealed class LauncherLoginOptionsValidator : IValidateOptions<LauncherLoginOptions>
{
    public ValidateOptionsResult Validate(string? name, LauncherLoginOptions o)
    {
        var e = new OptionsErrors();
        const string s = LauncherLoginOptions.Section;
        e.Check(!string.IsNullOrWhiteSpace(o.KeyPath), $"{s}:KeyPath is empty");
        e.Range(o.GameKeyValidHours, 0.1, 24 * 7, $"{s}:GameKeyValidHours");
        foreach (var (field, limit) in new[] { ("AttemptsPerAddress", o.AttemptsPerAddress), ("AttemptsPerLogin", o.AttemptsPerLogin) })
        {
            e.Range(limit.PerSecond, 0.001, 100, $"{s}:{field}:PerSecond");
            e.Range(limit.Burst, 1, 1000, $"{s}:{field}:Burst");
        }
        return e.Result();
    }
}
