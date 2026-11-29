using DRPG.Client.Features.Chat;
using DRPG.Client.Features.Exit;
using DRPG.Client.Features.Field;
using DRPG.Client.Features.Options;
using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Assets;
using DRPG.Engine.Audio;
using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;
using DRPG.Shared.Formats.Pack;

namespace DRPG.Client.Tests;

/// <summary>
/// GPU-free layout tests for Stage 2 UI anchoring in 800×600 (identity), 1920×1080 and 1280×1024
/// (docs/arquitetura/resolucao.md#testes).
/// </summary>
public sealed class UiAnchoringTests : IDisposable
{
    private readonly FakeInstall _install = new();

    public void Dispose() => _install.Dispose();

    [Theory]
    [InlineData(800, 600, 0, 0, 0, 0)]
    [InlineData(1920, 1080, 0, 0, 368, 264)] // 1536×864 logical UI (1.25×) → extraW = 736, extraH = 264
    [InlineData(1280, 1024, 0, 0, 139, 208)] // 5:4 → 1280×960 → 1.1875× → 1078×808 logical UI → extraW = 278, extraH = 208
    public void FieldHud_anchors_tamer_top_left_and_bottom_bar_bottom_center(
        int outW, int outH, int tamerDx, int tamerDy, int barDx, int barDy)
    {
        var layout = PresentationLayout.For(outW, outH);
        var (hud, renderer, game) = CreateHud(layout);
        using (hud)
        {
            hud.Frame(renderer, SampleValues(), game.Mouse, nowMs: 100);

            // Bar background (0, 495) moves by BottomCenter
            Assert.Contains(renderer.Draws, d => d.X == 0 + barDx && d.Y == 495 + barDy);
            // Tamer portrait (2, 2) and notification bell (1, 123) stay at TopLeft
            Assert.Contains(renderer.Draws, d => d.X == 2 + tamerDx && d.Y == 2 + tamerDy);
            Assert.Contains(renderer.Draws, d => d.X == 1 + tamerDx && d.Y == 123 + tamerDy);

            // Hit-test Covers matches the anchored bottom bar and does NOT block outside it
            Assert.True(hud.Covers(400 + barDx, 520 + barDy, layout));
            if (barDx > 0)
                Assert.False(hud.Covers(10, 520 + barDy, layout));
        }
    }

    [Theory]
    [InlineData(800, 600, 0x281, 0)]
    [InlineData(1920, 1080, 0x281 + 736, 0)] // 1536×864 logical UI → TopRight shifts by +736
    [InlineData(1280, 1024, 0x281 + 278, 0)] // 1078×808 logical UI → TopRight shifts by +278
    public void MiniMapWindow_anchors_to_top_right_and_hit_tests_in_place(int outW, int outH, int expectedX, int expectedY)
    {
        var layout = PresentationLayout.For(outW, outH);
        var (_, renderer, game) = CreateHud(layout);
        var ui = new UiSprites(game);
        var tooltips = new Tooltips(ui.Load(Tooltips.PanelSprite), new MessageBox(ui.Load("gui\\dr2_in_000_003.spr"), game.Text), game.Text);
        using var fixture = new FieldFixture(FieldFixture.Open(20, 20), new Cell(5, 5), mapId: 1);
        var windows = new WindowManager(game.Sounds);
        var miniMap = new MiniMapWindow(game, ui, tooltips, fixture.State, NpcTable.Empty, _ => []);
        windows.Register(miniMap);
        windows.Open(MiniMapWindow.WindowId);

        windows.Frame(renderer, game.Mouse, nowMs: 100);

        Assert.Contains(renderer.Draws, d => d.X == expectedX && d.Y == expectedY);
        Assert.True(windows.Covers(expectedX + 10, expectedY + 10, layout));
        if (expectedX > 0x281)
            Assert.False(windows.Covers(0x281 + 10, 10, layout));
    }

    [Theory]
    [InlineData(800, 600, 0, 0)]
    [InlineData(1920, 1080, 368, 132)]       // 1536×864 logical UI → centred (+368, +132)
    [InlineData(1280, 1024, 139, 104)]       // 1078×808 logical UI → centred (+139, +104)
    public void TitleScene_is_centered_by_FixedScreen(int outW, int outH, int expectedX, int expectedY)
    {
        var layout = PresentationLayout.For(outW, outH);
        var (_, renderer, game) = CreateHud(layout);
        using var scene = new TitleScene(game);
        scene.Init();
        scene.Frame(renderer, nowMs: 0);

        // Background 800×600 drawn at (0, 0) in Center → centred at (expectedX, expectedY)
        Assert.Contains(renderer.Draws, d => d.Texture.Width == 800 && d.Texture.Height == 600 && d.X == expectedX && d.Y == expectedY);
    }

    [Theory]
    [InlineData(800, 600, 0, 0, 0, 0, 0, 0)]
    [InlineData(1920, 1080, 368, 132, 368, 264, 736, 264)] // 1536×864 logical UI
    [InlineData(1280, 1024, 139, 104, 139, 208, 278, 208)] // 1078×808 logical UI
    public void LoadingScreen_anchors_background_center_underline_bottom_center_and_gauge_bottom_right(
        int outW, int outH, int bgX, int bgY, int barDx, int barDy, int gaugeDx, int gaugeDy)
    {
        var layout = PresentationLayout.For(outW, outH);
        var (_, renderer, game) = CreateHud(layout);
        var screen = new LoadingScreen(game);
        screen.Draw(renderer, background: 0, gaugeFrame: 0, tip: "Tip");

        Assert.Contains(renderer.Draws, d => d.X == bgX && d.Y == bgY);
        Assert.Contains(renderer.Draws, d => d.X == barDx && d.Y == LoadingScreen.UnderLineY + barDy);
        Assert.Contains(renderer.Draws, d => d.X == LoadingScreen.GaugeX + gaugeDx && d.Y == LoadingScreen.GaugeY + gaugeDy);
    }

    [Fact]
    public void Movable_window_can_be_dragged_across_full_1920x1080_logical_area()
    {
        var layout = PresentationLayout.For(1920, 1080);
        var (_, renderer, game) = CreateHud(layout);
        var ui = new UiSprites(game);
        var windows = new WindowManager(game.Sounds);
        var options = new OptionsWindow(game, ui, windows, new ChatLog());
        windows.Register(options);
        windows.Open(OptionsWindow.WindowId);

        // Window starts centred (group offset = 560, 240); drag far left past original x = 0
        var (startX, startY) = options.Group.ToLogical(options.X + 5, options.Y + 5, layout);
        game.Mouse.Handle(new MouseButtonEvent(startX, startY, Down: true), 0);
        windows.Frame(renderer, game.Mouse, 0);
        game.Mouse.EndFrame();

        game.Mouse.Handle(new MouseMoveEvent(startX - 1000, startY), 16);
        windows.Frame(renderer, game.Mouse, 16);
        game.Mouse.EndFrame();

        var (logicalX, _) = options.Group.ToLogical(options.X, options.Y, layout);
        Assert.Equal(0, logicalX); // clamped to the left edge of the 1920px screen, not stuck at 560
    }

    private (FieldHud Hud, FakeRenderer Renderer, GameContext Game) CreateHud(PresentationLayout layout)
    {
        var renderer = new FakeRenderer { Presentation = layout };
        var install = GameInstall.Find(_install.Directory)!;
        var resource = PackArchive.Open(install.ResourcePath);
        var sprites = new SpriteStore(resource, renderer);
        var sounds = new SoundBank(new SilentAudio(), install.SoundDirectory, 0f, 0f, _ => { });
        var game = new GameContext(install, resource, sprites, new UiText(null), sounds,
            new GameCommandLine("tamer", new string('0', 40)), ClientSettings.Local,
            SpriteOptions.Default, GameOptions.From(new Dictionary<string, string>()), new FakeDisplay(), _ => { })
        {
            Presentation = layout,
        };
        var ui = new UiSprites(game);
        var windows = new WindowManager(sounds);
        var tooltips = new Tooltips(ui.Load(Tooltips.PanelSprite), new MessageBox(ui.Load("gui\\dr2_in_000_003.spr"), game.Text), game.Text);
        return (new FieldHud(game, ui, windows, tooltips, new ChatLog()), renderer, game);
    }

    private static HudValues SampleValues() =>
        new("Tamer", 1, 0, 10, "Channel 1", 1, "Map", 5, 5, null, new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc));
}
