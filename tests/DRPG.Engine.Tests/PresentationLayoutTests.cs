using DRPG.Engine.Rendering;

namespace DRPG.Engine.Tests;

public sealed class PresentationLayoutTests
{
    [Theory]
    [InlineData(800, 600, 0, 0, 800, 600, 800, 600)]          // 4:3 original identity
    [InlineData(1280, 720, 0, 0, 1280, 720, 1280, 720)]       // 16:9 720p
    [InlineData(1280, 1024, 0, 32, 1280, 960, 1280, 960)]     // 5:4 letterboxed to 4:3
    [InlineData(1920, 1080, 0, 0, 1920, 1080, 1920, 1080)]    // 16:9 1080p
    [InlineData(2560, 1080, 0, 0, 2560, 1080, 2560, 1080)]    // 21:9 (2.37 <= 2.39)
    [InlineData(3440, 1440, 0, 0, 3440, 1440, 3440, 1440)]    // 21:9 (2.388 <= 2.39)
    [InlineData(2560, 1440, 0, 0, 2560, 1440, 2560, 1440)]    // 16:9 1440p
    [InlineData(3840, 2160, 0, 0, 3840, 2160, 3840, 2160)]    // 16:9 4K
    [InlineData(3840, 1080, 629, 0, 2581, 1080, 2581, 1080)]  // 32:9 pillarboxed to 2.39
    public void Computes_presentation_area_and_world_viewport(
        int outW, int outH, int areaX, int areaY, int areaW, int areaH, int viewW, int viewH)
    {
        var layout = PresentationLayout.For(outW, outH);

        Assert.Equal((areaX, areaY, areaW, areaH), (layout.AreaX, layout.AreaY, layout.AreaWidth, layout.AreaHeight));
        Assert.Equal(new Viewport(viewW, viewH), layout.WorldViewport);
        Assert.Equal((areaX, areaY, areaW, areaH), layout.AreaClipRect());
    }

    [Fact]
    public void Maps_output_pixels_to_world_and_centered_ui_in_stage_one()
    {
        var layout = PresentationLayout.For(1920, 1080);

        Assert.Equal((0, 0), layout.ToWorld(0, 0));
        Assert.Equal((1919, 1079), layout.ToWorld(1919, 1079));
        // Centered 800×600 UI sits at (560, 240)..(1360, 840)
        Assert.Equal((0, 0), layout.ToUi(560, 240));
        Assert.Equal((799, 599), layout.ToUi(1359, 839));
        Assert.Equal((-560, -240), layout.ToUi(0, 0));
    }

    [Fact]
    public void Maps_output_pixels_accounting_for_letterbox_bars()
    {
        var layout = PresentationLayout.For(1280, 1024);

        Assert.Equal((0, 0), layout.ToWorld(0, 32));
        Assert.Equal((0, -1), layout.ToWorld(0, 31));
        Assert.False(layout.ContainsWorld(0, -1));
        Assert.True(layout.ContainsWorld(1279, 959));
        Assert.False(layout.ContainsWorld(1280, 960));
    }
}
