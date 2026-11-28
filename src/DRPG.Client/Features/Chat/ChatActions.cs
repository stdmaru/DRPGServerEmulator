using DRPG.Client.Net;

namespace DRPG.Client.Features.Chat;

/// <summary>
/// Outgoing chat requests from the HUD input box (✅ <c>0x00b8e6a0</c> → <c>0x00ad7990</c>).
/// </summary>
public sealed class ChatActions(WorldSession session)
{
    /// <summary>✅ <c>0x00ad7990</c> case 0: sends a non-empty message over <c>C2S 0x21</c>.</summary>
    public void Send(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;
        session.SendChatNormal(text);
    }
}
