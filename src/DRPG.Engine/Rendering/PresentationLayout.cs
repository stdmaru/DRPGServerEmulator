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
    int WorldScale,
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
    /// When <paramref name="fixedOriginalUi"/> is true (Stage 1, before UI anchoring/scaling), UI stays centered at 1×
    /// inside the presentation area while the world already fills the full presentation area.
    /// </summary>
    public static PresentationLayout For(int outputWidth, int outputHeight, int worldScale = 1, bool fixedOriginalUi = true)
    {
        if (outputWidth <= 0 || outputHeight <= 0)
        {
            return new PresentationLayout(0, 0, 0, 0, 0, 0, Math.Max(1, worldScale),
                Viewport.Original, 1.0, OriginalScreen.Width, OriginalScreen.Height, 0, 0);
        }

        int scale = Math.Max(1, worldScale);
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
        var viewport = new Viewport(Math.Max(1, areaW / scale), Math.Max(1, areaH / scale));

        double uiScale = fixedOriginalUi ? 1.0 : (double)areaH / OriginalScreen.Height;
        int logicalUiW = fixedOriginalUi ? OriginalScreen.Width : (int)Math.Round(areaW / uiScale);
        int logicalUiH = fixedOriginalUi ? OriginalScreen.Height : OriginalScreen.Height;
        int uiOffsetX = fixedOriginalUi ? areaX + (areaW - OriginalScreen.Width) / 2 : areaX;
        int uiOffsetY = fixedOriginalUi ? areaY + (areaH - OriginalScreen.Height) / 2 : areaY;

        return new PresentationLayout(
            outputWidth, outputHeight,
            areaX, areaY, areaW, areaH,
            scale, viewport,
            uiScale, logicalUiW, logicalUiH,
            uiOffsetX, uiOffsetY);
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
        ((int)MathF.Floor((outputX - AreaX) / WorldScale), (int)MathF.Floor((outputY - AreaY) / WorldScale));

    /// <summary>Converts an output pixel to a coordinate inside the logical UI area.</summary>
    public (int X, int Y) ToUi(float outputX, float outputY) =>
        ((int)Math.Floor((outputX - UiOffsetX) / UiScale), (int)Math.Floor((outputY - UiOffsetY) / UiScale));

    /// <summary>True when a world coordinate lies inside <see cref="WorldViewport"/>.</summary>
    public bool ContainsWorld(int worldX, int worldY) =>
        worldX >= 0 && worldY >= 0 && worldX < WorldViewport.Width && worldY < WorldViewport.Height;
}
