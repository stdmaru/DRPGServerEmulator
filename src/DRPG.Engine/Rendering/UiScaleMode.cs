using System.Globalization;

namespace DRPG.Engine.Rendering;

/// <summary>
/// Player preference for UI scaling (docs/arquitetura/resolucao.md):
/// <see cref="Auto"/> keeps logical UI height at 600 (<c>areaHeight / 600</c>);
/// a fixed factor in <c>1.0 .. 4.0</c> (e.g. <c>1</c>, <c>1.25</c>, <c>1.5</c>, <c>2</c>) is applied clamped so the
/// resulting logical UI area is always at least 800×600.
/// </summary>
public readonly record struct UiScaleMode(double? FixedScale)
{
    public const double MinScale = 1.0, MaxScale = 4.0;

    public static readonly UiScaleMode Auto = new((double?)null);
    public static readonly UiScaleMode One = new(1.0);
    public static readonly UiScaleMode Two = new(2.0);
    public static readonly UiScaleMode Three = new(3.0);

    public bool IsAuto => FixedScale is null;

    public static UiScaleMode? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        if (trimmed.Equals("auto", StringComparison.OrdinalIgnoreCase))
            return Auto;
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && double.IsFinite(value) && value is >= MinScale and <= MaxScale)
            return new UiScaleMode(value);
        return null;
    }

    public override string ToString() => FixedScale is { } s ? s.ToString("0.##", CultureInfo.InvariantCulture) : "auto";
}
