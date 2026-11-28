namespace DRPG.Engine.Rendering;

/// <summary>
/// Nine-point anchor of a <see cref="UiGroup"/> inside the logical UI area (docs/arquitetura/resolucao.md).
/// </summary>
public enum Anchor
{
    TopLeft,
    TopCenter,
    TopRight,
    MiddleLeft,
    Center,
    MiddleRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

/// <summary>
/// Translates coordinates between the original 800×600 UI space (<see cref="OriginalScreen"/>) and the logical UI area
/// of a <see cref="PresentationLayout"/>. In 800×600 the offset is always (0, 0).
/// </summary>
public readonly record struct UiGroup(Anchor Anchor)
{
    public static readonly UiGroup TopLeft = new(Anchor.TopLeft);
    public static readonly UiGroup TopCenter = new(Anchor.TopCenter);
    public static readonly UiGroup TopRight = new(Anchor.TopRight);
    public static readonly UiGroup MiddleLeft = new(Anchor.MiddleLeft);
    public static readonly UiGroup Center = new(Anchor.Center);
    public static readonly UiGroup MiddleRight = new(Anchor.MiddleRight);
    public static readonly UiGroup BottomLeft = new(Anchor.BottomLeft);
    public static readonly UiGroup BottomCenter = new(Anchor.BottomCenter);
    public static readonly UiGroup BottomRight = new(Anchor.BottomRight);

    /// <summary>Offset added to original 800×600 coordinates to place this group inside the logical UI area.</summary>
    public (int X, int Y) Offset(PresentationLayout layout)
    {
        int extraWidth = layout.LogicalUiWidth - OriginalScreen.Width;
        int extraHeight = layout.LogicalUiHeight - OriginalScreen.Height;
        int dx = Anchor switch
        {
            Anchor.TopLeft or Anchor.MiddleLeft or Anchor.BottomLeft => 0,
            Anchor.TopCenter or Anchor.Center or Anchor.BottomCenter => extraWidth / 2,
            Anchor.TopRight or Anchor.MiddleRight or Anchor.BottomRight => extraWidth,
            _ => 0,
        };
        int dy = Anchor switch
        {
            Anchor.TopLeft or Anchor.TopCenter or Anchor.TopRight => 0,
            Anchor.MiddleLeft or Anchor.Center or Anchor.MiddleRight => extraHeight / 2,
            Anchor.BottomLeft or Anchor.BottomCenter or Anchor.BottomRight => extraHeight,
            _ => 0,
        };
        return (dx, dy);
    }

    /// <summary>Original 800×600 coordinate to logical UI area coordinate.</summary>
    public (int X, int Y) ToLogical(int originalX, int originalY, PresentationLayout layout)
    {
        var (dx, dy) = Offset(layout);
        return (originalX + dx, originalY + dy);
    }

    /// <summary>Logical UI area coordinate back to original 800×600 coordinate (inverse of <see cref="ToLogical"/>).</summary>
    public (int X, int Y) ToOriginal(int logicalX, int logicalY, PresentationLayout layout)
    {
        var (dx, dy) = Offset(layout);
        return (logicalX - dx, logicalY - dy);
    }
}

/// <summary>
/// Anchoring for fixed 4:3 screens (title, server select, character select, loading) centred with black bars
/// (docs/arquitetura/resolucao.md).
/// </summary>
public static class FixedScreen
{
    public static readonly UiGroup Group = UiGroup.Center;
}
