using DRPG.Engine.Rendering;

namespace DRPG.Engine.Tests;

public sealed class PresentationLayoutTests
{
    [Theory]
    [InlineData(800, 600, 0, 0, 800, 600, 1.0, 800, 600)]             // 4:3 original identity
    [InlineData(1280, 720, 0, 0, 1280, 720, 1.0625, 1205, 678)]       // 16:9 720p
    [InlineData(1280, 1024, 0, 32, 1280, 960, 1.1875, 1078, 808)]     // 5:4 letterboxed to 4:3
    [InlineData(1920, 1080, 0, 0, 1920, 1080, 1.25, 1536, 864)]       // 16:9 1080p
    [InlineData(2560, 1080, 0, 0, 2560, 1080, 1.25, 2048, 864)]       // 21:9 (2.37 <= 2.39)
    [InlineData(3440, 1440, 0, 0, 3440, 1440, 1.4375, 2393, 1002)]    // 21:9 (2.388 <= 2.39)
    [InlineData(2560, 1440, 0, 0, 2560, 1440, 1.4375, 1781, 1002)]    // 16:9 1440p
    [InlineData(3840, 2160, 0, 0, 3840, 2160, 1.8125, 2119, 1192)]    // 16:9 4K
    [InlineData(3840, 1080, 629, 0, 2581, 1080, 1.25, 2065, 864)]     // 32:9 pillarboxed to 2.39
    public void Matches_resolution_table_for_area_world_viewport_and_ui_scale(
        int outW, int outH, int areaX, int areaY, int areaW, int areaH, double uiScale, int logicalW, int logicalH)
    {
        var layout = PresentationLayout.For(outW, outH);

        Assert.Equal((areaX, areaY, areaW, areaH), (layout.AreaX, layout.AreaY, layout.AreaWidth, layout.AreaHeight));
        Assert.Equal(uiScale, layout.WorldScale, precision: 5);
        Assert.Equal(new Viewport(logicalW, logicalH), layout.WorldViewport);
        Assert.Equal(uiScale, layout.UiScale, precision: 5);
        Assert.Equal((logicalW, logicalH), (layout.LogicalUiWidth, layout.LogicalUiHeight));
        Assert.Equal((areaX, areaY, areaW, areaH), layout.AreaClipRect());
    }

    [Fact]
    public void Fixed_ui_scale_options_apply_to_both_ui_and_world_and_clamp_to_at_least_800x600()
    {
        // 1920×1080 at 1× gives 1920×1080 for both UI and world
        var scale1 = PresentationLayout.For(1920, 1080, UiScaleMode.One);
        Assert.Equal(1.0, scale1.UiScale);
        Assert.Equal(1.0, scale1.WorldScale);
        Assert.Equal(new Viewport(1920, 1080), scale1.WorldViewport);

        // 1920×1080 at 1.25× gives 1536×864 for both UI and world
        var scale125 = PresentationLayout.For(1920, 1080, new UiScaleMode(1.25));
        Assert.Equal(1.25, scale125.UiScale, precision: 5);
        Assert.Equal(1.25, scale125.WorldScale, precision: 5);
        Assert.Equal((1536, 864), (scale125.LogicalUiWidth, scale125.LogicalUiHeight));
        Assert.Equal(new Viewport(1536, 864), scale125.WorldViewport);

        // 1920×1080 at 2× would be 960×540 (< 600), so it clamps to maxFit = 1.8× (1067×600)
        var scale2In1080p = PresentationLayout.For(1920, 1080, UiScaleMode.Two);
        Assert.Equal(1.8, scale2In1080p.UiScale, precision: 5);
        Assert.Equal(1.8, scale2In1080p.WorldScale, precision: 5);
        Assert.Equal((1067, 600), (scale2In1080p.LogicalUiWidth, scale2In1080p.LogicalUiHeight));

        // 3840×2160 at 2× gives 1920×1080 (>= 800×600)
        var scale2In4k = PresentationLayout.For(3840, 2160, UiScaleMode.Two);
        Assert.Equal(2.0, scale2In4k.UiScale);
        Assert.Equal(2.0, scale2In4k.WorldScale);
        Assert.Equal((1920, 1080), (scale2In4k.LogicalUiWidth, scale2In4k.LogicalUiHeight));
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    [InlineData(1280, 1024)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1080)]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    public void Every_physical_pixel_drawn_in_a_ui_rect_hits_that_rect_via_ToUi(int outW, int outH)
    {
        var layout = PresentationLayout.For(outW, outH);
        const int lx = 450, ly = 515, lw = 32, lh = 32;
        var (px, py, pw, ph) = layout.ToPhysicalUiRect(lx, ly, lw, lh);

        Assert.True(pw > 0 && ph > 0);
        for (int y = py; y < py + ph; y++)
            for (int x = px; x < px + pw; x++)
            {
                var (hitX, hitY) = layout.ToUi(x, y);
                Assert.InRange(hitX, lx, lx + lw - 1);
                Assert.InRange(hitY, ly, ly + lh - 1);
            }
    }

    [Fact]
    public void Edge_rounding_leaves_zero_seams_between_adjacent_pieces_at_1_8x()
    {
        var layout = PresentationLayout.For(1920, 1080);
        var a = layout.ToPhysicalUiRect(100, 200, 13, 13);
        var b = layout.ToPhysicalUiRect(113, 200, 13, 13);

        Assert.Equal(a.X + a.Width, b.X);
    }

    [Theory]
    [InlineData(Anchor.TopLeft, 0, 0)]
    [InlineData(Anchor.TopCenter, 368, 0)]
    [InlineData(Anchor.TopRight, 736, 0)]
    [InlineData(Anchor.MiddleLeft, 0, 132)]
    [InlineData(Anchor.Center, 368, 132)]
    [InlineData(Anchor.MiddleRight, 736, 132)]
    [InlineData(Anchor.BottomLeft, 0, 264)]
    [InlineData(Anchor.BottomCenter, 368, 264)]
    [InlineData(Anchor.BottomRight, 736, 264)]
    public void UiGroup_anchors_all_nine_positions_and_round_trips_in_1920x1080_auto_scale(Anchor anchor, int expectedDx, int expectedDy)
    {
        var layout = PresentationLayout.For(1920, 1080); // 1536×864 logical UI → extraW = 736, extraH = 264
        var group = new UiGroup(anchor);

        Assert.Equal((expectedDx, expectedDy), group.Offset(layout));
        var (lx, ly) = group.ToLogical(450, 515, layout);
        Assert.Equal((450 + expectedDx, 515 + expectedDy), (lx, ly));
        Assert.Equal((450, 515), group.ToOriginal(lx, ly, layout));
    }

    [Fact]
    public void UiGroup_is_identity_in_800x600_for_every_anchor()
    {
        foreach (var anchor in Enum.GetValues<Anchor>())
        {
            var group = new UiGroup(anchor);
            Assert.Equal((0, 0), group.Offset(PresentationLayout.Original));
            Assert.Equal((450, 515), group.ToLogical(450, 515, PresentationLayout.Original));
            Assert.Equal((450, 515), group.ToOriginal(450, 515, PresentationLayout.Original));
        }
    }
}
