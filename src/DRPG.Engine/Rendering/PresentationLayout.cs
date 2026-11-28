namespace DRPG.Engine.Rendering;

/// <summary>
/// Physical layout of the presentation area inside a window or monitor of any size (docs/arquitetura/resolucao.md):
/// <list type="bullet">
///   <item>clamps the aspect ratio between 4:3 and 2.39 (covering 2560×1080 and 3440×1440), letterboxing outside;</item>
///   <item>maps the world at an integer scale (<see cref="WorldScale"/>, default 1×), giving more view on both axes;</item>
///   <item>computes the fractional UI scale (<c>areaHeight / 600</c>) and the logical UI area for UI anchoring/scaling.</item>
/// </list>
/// </summary>
public readonly record struct PresentationLayout(
    int OutputWidth,
    int OutputHeight,
    int AreaX,
    int AreaY,
    int AreaWidth,
    int AreaHeight,
    double WorldScale,
    Viewport WorldViewport,
    double UiScale,
    int LogicalUiWidth,
    int LogicalUiHeight,
    int UiOffsetX,
    int UiOffsetY)
{
    /// <summary>Minimum supported aspect ratio: 4:3 (800×600).</summary>
    public const double MinAspect = 4.0 / 3.0;

    /// <summary>Maximum supported aspect ratio: 2.39 (covers 2560×1080 and 3440×1440).</summary>
    public const double MaxAspect = 2.39;

    public static readonly PresentationLayout Original = For(OriginalScreen.Width, OriginalScreen.Height);

    /// <summary>
    /// Computes the presentation layout for an output of <paramref name="outputWidth"/> × <paramref name="outputHeight"/>.
    /// Applies aspect-ratio clamping (4:3 to 2.39) and a single unified scale factor for both UI and world zoom.
    /// </summary>
    public static PresentationLayout For(int outputWidth, int outputHeight, UiScaleMode? scaleMode = null)
    {
        var mode = scaleMode ?? UiScaleMode.Auto;
        if (outputWidth <= 0 || outputHeight <= 0)
        {
            return new PresentationLayout(0, 0, 0, 0, 0, 0, 1.0,
                Viewport.Original, 1.0, OriginalScreen.Width, OriginalScreen.Height, 0, 0);
        }

        int areaW, areaH;
        if (outputWidth * 3 < outputHeight * 4)
        {
            // Narrower than 4:3 (e.g. 5:4 1280×1024): black bars top and bottom.
            areaW = outputWidth;
            areaH = outputWidth * 3 / 4;
        }
        else if (outputWidth > outputHeight * MaxAspect)
        {
            // Wider than 2.39 (e.g. 32:9): black bars left and right.
            areaH = outputHeight;
            areaW = Math.Min(outputWidth, (int)Math.Round(outputHeight * MaxAspect));
        }
        else
        {
            areaW = outputWidth;
            areaH = outputHeight;
        }

        int areaX = (outputWidth - areaW) / 2;
        int areaY = (outputHeight - areaH) / 2;

        double scale = ResolveScale(areaW, areaH, mode);
        int logicalW = Math.Max(OriginalScreen.Width, (int)Math.Round(areaW / scale, MidpointRounding.AwayFromZero));
        int logicalH = Math.Max(OriginalScreen.Height, (int)Math.Round(areaH / scale, MidpointRounding.AwayFromZero));
        var viewport = new Viewport(logicalW, logicalH);

        return new PresentationLayout(
            outputWidth, outputHeight,
            areaX, areaY, areaW, areaH,
            scale, viewport,
            scale, logicalW, logicalH,
            areaX, areaY);
    }

    private static double ResolveScale(int areaWidth, int areaHeight, UiScaleMode mode)
    {
        double maxFit = Math.Min((double)areaWidth / OriginalScreen.Width, (double)areaHeight / OriginalScreen.Height);
        if (mode.FixedScale is { } requested)
            return Math.Max(1.0, Math.Min(requested, maxFit));
        if (areaHeight <= OriginalScreen.Height)
            return 1.0;
        // +0.25 per 480 px above 600p: 1.0 at 600p, 1.25 at 1080p (1536×864), ~1.44 at 1440p, ~1.81 at 4K.
        return 1.0 + (areaHeight - OriginalScreen.Height) / 1920.0;
    }

    /// <summary>
    /// Converts a logical UI rectangle to physical output pixels by rounding both edges independently,
    /// avoiding 1-pixel seams between adjacent UI pieces under fractional scales (docs/arquitetura/resolucao.md).
    /// </summary>
    public (int X, int Y, int Width, int Height) ToPhysicalUiRect(int logicalX, int logicalY, int logicalWidth, int logicalHeight)
    {
        int x0 = UiOffsetX + (int)Math.Round(logicalX * UiScale, MidpointRounding.AwayFromZero);
        int y0 = UiOffsetY + (int)Math.Round(logicalY * UiScale, MidpointRounding.AwayFromZero);
        int x1 = UiOffsetX + (int)Math.Round((logicalX + logicalWidth) * UiScale, MidpointRounding.AwayFromZero);
        int y1 = UiOffsetY + (int)Math.Round((logicalY + logicalHeight) * UiScale, MidpointRounding.AwayFromZero);
        return (x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
    }

    /// <summary>Physical clip rectangle of the presentation area, clamped to the output bounds.</summary>
    public (int X, int Y, int Width, int Height) AreaClipRect()
    {
        int w = Math.Max(0, OutputWidth);
        int h = Math.Max(0, OutputHeight);
        int left = Math.Clamp(AreaX, 0, w);
        int top = Math.Clamp(AreaY, 0, h);
        int right = Math.Clamp(AreaX + AreaWidth, left, w);
        int bottom = Math.Clamp(AreaY + AreaHeight, top, h);
        return (left, top, right - left, bottom - top);
    }

    /// <summary>Converts an output pixel to a coordinate inside the world <see cref="WorldViewport"/>.</summary>
    public (int X, int Y) ToWorld(float outputX, float outputY) =>
        ((int)Math.Ceiling((outputX - AreaX + 0.5) / WorldScale) - 1,
         (int)Math.Ceiling((outputY - AreaY + 0.5) / WorldScale) - 1);

    /// <summary>Converts an output pixel to a native 1× coordinate inside the presentation area (for the cursor).</summary>
    public (int X, int Y) ToNative(float outputX, float outputY) =>
        ((int)MathF.Floor(outputX - AreaX), (int)MathF.Floor(outputY - AreaY));

    /// <summary>
    /// Converts an output pixel to a coordinate inside the logical UI area: exact inverse of <see cref="ToPhysicalUiRect"/>,
    /// so every physical pixel drawn inside an element hits that element (including exact half-pixel boundaries such as 1.25×).
    /// </summary>
    public (int X, int Y) ToUi(float outputX, float outputY) =>
        ((int)Math.Ceiling((outputX - UiOffsetX + 0.5) / UiScale) - 1,
         (int)Math.Ceiling((outputY - UiOffsetY + 0.5) / UiScale) - 1);

    /// <summary>True when a world coordinate lies inside <see cref="WorldViewport"/>.</summary>
    public bool ContainsWorld(int worldX, int worldY) =>
        worldX >= 0 && worldY >= 0 && worldX < WorldViewport.Width && worldY < WorldViewport.Height;
}
