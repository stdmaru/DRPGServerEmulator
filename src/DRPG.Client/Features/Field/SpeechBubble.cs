namespace DRPG.Client.Features.Field;

/// <summary>
/// A field entity's chat speech bubble (✅ v322 <c>0x0085e3c0</c> / <c>0x0085eb20</c>, fields <c>+6</c> text and <c>+0x128</c> timer):
/// lasts <see cref="DurationSteps"/> (250) logic steps (~8.3 s at 30 FPS). When a second message arrives while still active,
/// appends with a space up to <see cref="MaxCombinedLength"/> (119) characters; beyond that it replaces the text.
/// </summary>
public sealed class SpeechBubble
{
    /// <summary>✅ <c>0x0085e3c0</c> line 17/23: initial duration in 30 FPS logic steps (<c>0xfa</c>).</summary>
    public const int DurationSteps = 0xfa;

    /// <summary>✅ <c>0x0085e3c0</c> line 33: maximum combined length when appending to an active bubble (<c>0x77</c>).</summary>
    public const int MaxCombinedLength = 0x77;

    public string Text { get; private set; } = "";
    public int Timer { get; private set; }
    public bool Active => Timer > 0 && Text.Length > 0;

    /// <summary>✅ <c>0x0085e3c0(message, append)</c>: shows <paramref name="message"/> and resets the timer to 250 steps.</summary>
    public void Say(string message, bool append = true)
    {
        if (string.IsNullOrEmpty(message))
            return;
        if (append && Timer > 0 && Text.Length > 0)
        {
            var combined = $"{Text} {message}";
            Text = combined.Length <= MaxCombinedLength ? combined : message;
        }
        else
        {
            Text = message;
        }
        Timer = DurationSteps;
    }

    /// <summary>✅ <c>0x0085eb20</c>: decrements the timer once per logic step.</summary>
    public void Step()
    {
        if (Timer > 0)
            Timer--;
    }

    /// <summary>✅ <c>0x00866510</c> line 68: clears the bubble on map change.</summary>
    public void Clear()
    {
        Text = "";
        Timer = 0;
    }
}
