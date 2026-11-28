namespace DRPG.Engine.Rendering;

/// <summary>
/// Where the fixed 800×600 frame goes inside an output of any size: centered, at the largest whole-number scale that
/// fits and never below 1×. A smaller output crops the frame (negative offset) instead of shrinking it, so sprites
/// are never scaled by a fraction.
/// </summary>
public readonly record struct FrameLayout(int Scale, int OffsetX, int OffsetY)
{
    public static FrameLayout For(int outputWidth, int outputHeight)
    {
        int fit = Math.Min(outputWidth / IRenderer.FrameWidth, outputHeight / IRenderer.FrameHeight);
        int scale = Math.Max(1, fit);
        return new FrameLayout(
            scale,
            (outputWidth - IRenderer.FrameWidth * scale) / 2,
            (outputHeight - IRenderer.FrameHeight * scale) / 2);
    }

    /// <summary>
    /// Physical rectangle of the 800×600 frame clamped to the output size, so drawing is clipped to the viewport
    /// and never leaks into the black bars.
    /// </summary>
    public (int X, int Y, int Width, int Height) ClipRect(int outputWidth, int outputHeight)
    {
        int clampedWidth = Math.Max(0, outputWidth);
        int clampedHeight = Math.Max(0, outputHeight);
        int left = Math.Clamp(OffsetX, 0, clampedWidth);
        int top = Math.Clamp(OffsetY, 0, clampedHeight);
        int right = Math.Clamp(OffsetX + IRenderer.FrameWidth * Scale, left, clampedWidth);
        int bottom = Math.Clamp(OffsetY + IRenderer.FrameHeight * Scale, top, clampedHeight);
        return (left, top, right - left, bottom - top);
    }

    /// <summary>Output pixel to frame coordinate.</summary>
    public (int X, int Y) ToFrame(float outputX, float outputY) =>
        ((int)MathF.Floor((outputX - OffsetX) / Scale), (int)MathF.Floor((outputY - OffsetY) / Scale));
}
