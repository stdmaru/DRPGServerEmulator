namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ The battle damage fonts (<c>+0x3735</c> of <c>[DAT_0135a300]</c>, byte 1371 of each <c>0x67</c>): digits, text and the
/// CRIT/special mark (<c>_ef</c>) of each set (<c>0x00a151b0</c>, loaded by <c>0x00a159a0</c>); above 0x2f the set 0.
/// </summary>
public static partial class DamageFonts
{
    public readonly record struct Font(string Digits, string Text, string? Mark);

    /// <summary>✅ <c>0x00a11d50</c>: set 2 (<c>df_old</c>) bounces and rises its own way; from set 5 one frame per glyph.</summary>
    public const int OldSet = 2, FirstSingleFrameSet = 5;

    public static int Count => Fonts.Length;

    public static Font Of(int set) => (uint)set < (uint)Fonts.Length ? Fonts[set] : Fonts[0];
}
