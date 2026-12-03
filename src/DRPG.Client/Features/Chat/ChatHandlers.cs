using DRPG.Client.Features.Field;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Chat;

/// <summary>
/// Map chat packets applied to <see cref="ChatLog"/> and the local tamer's <see cref="SpeechBubble"/>
/// (✅ <c>0x00abe221</c> → <c>0x00aedff0</c>, <c>0x00abe247</c> → <c>0x00af18c0</c>).
/// </summary>
public sealed class ChatHandlers(ChatLog log, string tamerName, SpeechBubble tamerBubble)
{
    /// <summary>Applies <paramref name="packet"/>; false when it is not a chat packet.</summary>
    public bool Handle(object packet)
    {
        switch (packet)
        {
            case ChatNormalMessage normal:
                log.AddNormal(normal.Sender, normal.Message);
                if (string.Equals(normal.Sender, tamerName, StringComparison.Ordinal))
                    tamerBubble.Say(normal.Message, append: true);
                return true;
            case ChatNoticeMessage notice:
                log.AddNotice(notice.Sender, notice.Message);
                if (string.Equals(notice.Sender, tamerName, StringComparison.Ordinal))
                    tamerBubble.Say(notice.Message, append: true);
                return true;
            case SystemNoticeMessage system:
                // ✅ 0x00ac393f..0x00ac3a45 (S2C 0x4F): type 2 = pink (0xff, 0x9f, 0xec); type 1 = gray (0xa0, 0xa0, 0xa0)
                if (system.Type == 2)
                    log.AddSystem(system.Message, 0xff, 0x9f, 0xec);
                else
                    log.AddSystem(system.Message, 0xa0, 0xa0, 0xa0);
                return true;
            default:
                return false;
        }
    }
}
