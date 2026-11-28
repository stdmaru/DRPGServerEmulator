namespace DRPG.Engine.Rendering;

/// <summary>
/// The fixed 800×600 coordinate space of the original client (docs/arquitetura/resolucao.md).
/// All UI coordinates ported from the decompiled binary live in this space.
/// </summary>
public static class OriginalScreen
{
    public const int Width = 800;
    public const int Height = 600;
}

/// <summary>
/// Size of the visible world area in map pixels (docs/arquitetura/resolucao.md).
/// Equal to the presentation area divided by the integer world scale.
/// </summary>
public readonly record struct Viewport(int Width, int Height)
{
    public static readonly Viewport Original = new(OriginalScreen.Width, OriginalScreen.Height);
}
