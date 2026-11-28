using DRPG.Engine.Rendering;

namespace DRPG.Client.Tests;

public sealed class ClientSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"drpg-client-{Guid.NewGuid():N}.ini");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void A_missing_file_means_the_local_emulator()
    {
        Assert.Equal(ClientSettings.Local, ClientSettings.Load(_path));
    }

    [Fact]
    public void Addresses_are_read_from_the_servers_section()
    {
        File.WriteAllText(_path, "[Servers]\nLogin=10.0.0.5:7101\nChannel=game.example.org:7100\n");

        var settings = ClientSettings.Load(_path);

        Assert.Equal(new ServerAddress("10.0.0.5", 7101), settings.Login);
        Assert.Equal(new ServerAddress("game.example.org", 7100), settings.Channel);
    }

    [Fact]
    public void The_map_and_global_addresses_are_read_and_default_to_the_local_emulator()
    {
        File.WriteAllText(_path, "[Servers]\nMap=10.0.0.5:7102\nGlobal=game.example.org:7103\n");

        var settings = ClientSettings.Load(_path);

        Assert.Equal(new ServerAddress("10.0.0.5", 7102), settings.Map);
        Assert.Equal(new ServerAddress("game.example.org", 7103), settings.Global);
        Assert.Equal(ClientSettings.Local.Login, settings.Login);
        Assert.Equal(new ServerAddress("127.0.0.1", 7002), ClientSettings.Local.Map);
        Assert.Equal(new ServerAddress("127.0.0.1", 7003), ClientSettings.Local.Global);
    }

    [Theory]
    [InlineData("Map=nonsense")]
    [InlineData("Global=host:0")]
    [InlineData("Login=nonsense")]
    [InlineData("Login=host:0")]
    [InlineData("Login=host:70000")]
    [InlineData("Login=:7001")]
    [InlineData("Login=ho st:7001")]
    [InlineData("Login=host:abc")]
    public void A_malformed_address_is_an_error_not_a_default(string line)
    {
        File.WriteAllText(_path, $"[Servers]\n{line}\n");

        Assert.Throws<ClientSettingsException>(() => ClientSettings.Load(_path));
    }

    [Fact]
    public void Display_options_are_read_and_default_to_800x600_windowed()
    {
        File.WriteAllText(_path, "[Display]\nWidth=1920\nHeight=1080\nFullscreen=true\nUiScale=1.25\n");

        var settings = ClientSettings.Load(_path);

        Assert.Equal(new DisplaySettings(1920, 1080, true, new UiScaleMode(1.25)), settings.Display);
        Assert.Equal(new DisplaySettings(800, 600, false, UiScaleMode.Auto), ClientSettings.Local.Display);
    }

    [Theory]
    [InlineData("Width=799")]
    [InlineData("Height=599")]
    [InlineData("Width=abc")]
    [InlineData("Width=20000")]
    [InlineData("Fullscreen=maybe")]
    [InlineData("UiScale=0.5")]
    [InlineData("UiScale=5")]
    [InlineData("UiScale=abc")]
    public void Invalid_display_options_throw(string line)
    {
        File.WriteAllText(_path, $"[Display]\n{line}\n");

        Assert.Throws<ClientSettingsException>(() => ClientSettings.Load(_path));
    }
}
