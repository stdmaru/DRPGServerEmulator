using DRPG.Engine.Assets;
using DRPG.Engine.Rendering;

namespace DRPG.Client;

/// <summary>Display options from <c>[Display]</c> in <c>drpg-client.ini</c> (default: original 800×600 windowed, auto UI scale).</summary>
public sealed record DisplaySettings(int Width, int Height, bool Fullscreen, UiScaleMode UiScale)
{
    public const int MaxDimension = 16_384;

    public static readonly DisplaySettings Default = new(OriginalScreen.Width, OriginalScreen.Height, Fullscreen: false, UiScaleMode.Auto);

    public DisplaySettings(int width, int height, bool fullscreen) : this(width, height, fullscreen, UiScaleMode.Auto)
    {
    }
}

/// <summary>A server address from <c>drpg-client.ini</c>.</summary>
public readonly record struct ServerAddress(string Host, int Port)
{
    public static ServerAddress? Parse(string? text)
    {
        if (text is null)
            return null;
        int colon = text.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(text.AsSpan(colon + 1), out int port) || port is < 1 or > ushort.MaxValue)
            return null;
        var host = text[..colon].Trim();
        return host.Length == 0 || Uri.CheckHostName(host) == UriHostNameType.Unknown ? null : new ServerAddress(host, port);
    }

    public override string ToString() => $"{Host}:{Port}";
}

/// <summary>
/// <c>drpg-client.ini</c> next to the executable. ❓ The original keeps its server table inside the binary
/// (docs/protocolo/servidores.md); the new client takes the login and channel addresses from this file. Missing file or
/// key: the local emulator. A value that is not <c>host:port</c> is an error, not a silent default.
/// </summary>
public sealed record ClientSettings(ServerAddress Login, ServerAddress Channel, ServerAddress Map, ServerAddress Global, DisplaySettings Display)
{
    public const string FileName = "drpg-client.ini";

    public static readonly ClientSettings Local = new(
        new ServerAddress("127.0.0.1", 7001), new ServerAddress("127.0.0.1", 7000), new ServerAddress("127.0.0.1", 7002), new ServerAddress("127.0.0.1", 7003),
        DisplaySettings.Default);

    public ClientSettings(ServerAddress login, ServerAddress channel, ServerAddress map, ServerAddress global)
        : this(login, channel, map, global, DisplaySettings.Default)
    {
    }

    public static ClientSettings Load(string path)
    {
        if (!File.Exists(path))
            return Local;
        var values = IniFile.Parse(File.ReadAllLines(path));
        return new ClientSettings(
            Address(values, "servers.login", Local.Login),
            Address(values, "servers.channel", Local.Channel),
            Address(values, "servers.map", Local.Map),
            Address(values, "servers.global", Local.Global),
            new DisplaySettings(
                Dimension(values, "display.width", OriginalScreen.Width, DisplaySettings.Default.Width),
                Dimension(values, "display.height", OriginalScreen.Height, DisplaySettings.Default.Height),
                Flag(values, "display.fullscreen", DisplaySettings.Default.Fullscreen),
                ScaleMode(values, "display.uiscale", DisplaySettings.Default.UiScale)));
    }

    private static UiScaleMode ScaleMode(Dictionary<string, string> values, string key, UiScaleMode fallback)
    {
        if (!values.TryGetValue(key, out var text))
            return fallback;
        return UiScaleMode.Parse(text) ?? throw new ClientSettingsException($"{FileName}: {key} must be auto or a number between 1 and 4");
    }

    private static ServerAddress Address(Dictionary<string, string> values, string key, ServerAddress fallback)
    {
        if (!values.TryGetValue(key, out var text))
            return fallback;
        return ServerAddress.Parse(text) ?? throw new ClientSettingsException($"{FileName}: {key} must be host:port");
    }

    private static int Dimension(Dictionary<string, string> values, string key, int minimum, int fallback)
    {
        if (!values.TryGetValue(key, out var text))
            return fallback;
        if (!int.TryParse(text, out int value) || value < minimum || value > DisplaySettings.MaxDimension)
            throw new ClientSettingsException($"{FileName}: {key} must be between {minimum} and {DisplaySettings.MaxDimension}");
        return value;
    }

    private static bool Flag(Dictionary<string, string> values, string key, bool fallback)
    {
        if (!values.TryGetValue(key, out var text))
            return fallback;
        return text.Trim().ToLowerInvariant() switch
        {
            "1" or "true" => true,
            "0" or "false" => false,
            _ => throw new ClientSettingsException($"{FileName}: {key} must be 0, 1, true or false"),
        };
    }
}

public sealed class ClientSettingsException(string message) : Exception(message);
