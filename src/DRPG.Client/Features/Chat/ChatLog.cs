namespace DRPG.Client.Features.Chat;

/// <summary>A line of the chat: its text and colour (✅ the r, g, b bytes of <c>0x00b32cd0</c>).</summary>
public readonly record struct ChatLine(string Text, byte Red, byte Green, byte Blue)
{
    /// <summary>The colour as a Windows COLORREF (0x00bbggrr), what the text drawing takes.</summary>
    public uint ColorRef => (uint)(Red | Green << 8 | Blue << 16);
}

/// <summary>
/// The lines of the chat (✅ <c>DAT_01158508</c>'s chat list, fed by <c>0x00b869a0</c> → <c>0x00b32cd0</c>, drawn by <c>0x00b33c30</c>):
/// keeps up to <see cref="Capacity"/> lines and tracks the scroll position (<c>+0x2468c</c>) for the current visible row count.
/// </summary>
public sealed class ChatLog
{
    /// <summary>✅ <c>0x00b86a60</c>: the list keeps 0x60 lines; past that the oldest goes (<c>0x00b86c20</c>).</summary>
    public const int Capacity = 0x60;

    /// <summary>✅ <c>0x00b33850</c> line 18 / <c>0x00b32cd0</c> line 83: lines longer than 0x3e (62) characters wrap onto the next row.</summary>
    public const int MaxLineChars = 0x3e;

    /// <summary>✅ <c>0x00aedff0</c> lines 28-30: normal chat white (<c>rgb(245, 245, 245)</c>).</summary>
    public const byte NormalChannel = 0xf5;

    private readonly List<ChatLine> _lines = [];
    private int _visibleCount = 5;
    private int _scrollOffset;

    public IReadOnlyList<ChatLine> Lines => _lines;
    public int VisibleCount => _visibleCount;
    public int ScrollOffset => _scrollOffset;
    public int MaxScrollOffset => Math.Max(0, _lines.Count - _visibleCount);

    /// <summary>✅ <c>0x00b33a40</c>: updates the visible line count (3, 5 or 13) and keeps the scroll offset in range.</summary>
    public void SetVisibleCount(int count)
    {
        bool atBottom = _scrollOffset >= MaxScrollOffset;
        _visibleCount = Math.Max(1, count);
        _scrollOffset = atBottom ? MaxScrollOffset : Math.Clamp(_scrollOffset, 0, MaxScrollOffset);
    }

    /// <summary>✅ <c>0x00b339e0</c>: scrolls one line up (toward older messages).</summary>
    public void ScrollUp() => _scrollOffset = Math.Max(0, _scrollOffset - 1);

    /// <summary>✅ <c>0x00b339b0</c>: scrolls one line down (toward newer messages).</summary>
    public void ScrollDown() => _scrollOffset = Math.Min(MaxScrollOffset, _scrollOffset + 1);

    /// <summary>Scrolls by <paramref name="delta"/> lines (negative = up, positive = down).</summary>
    public void ScrollBy(int delta) => _scrollOffset = Math.Clamp(_scrollOffset + delta, 0, MaxScrollOffset);

    /// <summary>✅ <c>0x00b869a0(text, r, g, b, 0)</c>: a line printed by the client itself; wraps past <see cref="MaxLineChars"/>.</summary>
    public void AddSystem(string text, byte red, byte green, byte blue)
    {
        if (text.Length == 0)
            return;
        bool atBottom = _scrollOffset >= MaxScrollOffset;
        int start = 0;
        while (start < text.Length)
        {
            int len = Math.Min(MaxLineChars, text.Length - start);
            if (start + len < text.Length)
            {
                int space = text.LastIndexOf(' ', start + len - 1, len);
                if (space > start)
                    len = space - start;
            }
            AppendLine(text.Substring(start, len), red, green, blue);
            start += len;
            while (start < text.Length && text[start] == ' ')
                start++;
        }
        if (atBottom)
            _scrollOffset = MaxScrollOffset;
    }

    private void AppendLine(string line, byte red, byte green, byte blue)
    {
        if (_lines.Count >= Capacity)
        {
            _lines.RemoveAt(0);
            if (_scrollOffset > 0)
                _scrollOffset--;
        }
        _lines.Add(new ChatLine(line, red, green, blue));
    }

    /// <summary>✅ <c>0x00aedff0</c> lines 26-30: formats <c>[sender] message</c> in normal chat white (245, 245, 245).</summary>
    public void AddNormal(string sender, string message)
    {
        if (string.IsNullOrEmpty(message))
            return;
        var formatted = string.IsNullOrEmpty(sender) ? message : $"[{sender}] {message}";
        AddSystem(formatted, NormalChannel, NormalChannel, NormalChannel);
    }

    /// <summary>✅ <c>0x00af18c0</c> lines 21-22: formats <c>[sender] message</c> in notice cyan (0, 255, 255).</summary>
    public void AddNotice(string sender, string message)
    {
        if (string.IsNullOrEmpty(message))
            return;
        var formatted = string.IsNullOrEmpty(sender) ? message : $"[{sender}] {message}";
        AddSystem(formatted, 0x00, 0xff, 0xff);
    }
}
