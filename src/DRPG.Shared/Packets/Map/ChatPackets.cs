using DRPG.Shared.Protocol;

namespace DRPG.Shared.Packets.Map;

/// <summary>
/// ✅ 0x21 C2S (291 B, v322; <c>0x00ad7990</c> lines 580-604, captures.db conn=108/158): normal map chat.
/// Sender[21], Message[256] and 14 zero bytes.
/// </summary>
public sealed record SendChatNormalRequest(string Sender, string Message) : ITwoWayPacket<SendChatNormalRequest>
{
    public const int SenderLength = 21;
    public const int MessageLength = 256;
    private const int TrailerLength = 14;

    public static ushort Opcode => (ushort)MapOpcode.ChatNormal;
    public static PacketLength Length => PacketLength.Exact(SenderLength + MessageLength + TrailerLength);

    public static SendChatNormalRequest Read(PacketReader r)
    {
        var sender = r.ReadFixedString(SenderLength);
        var message = r.ReadFixedString(MessageLength);
        r.Skip(TrailerLength);
        return new(sender, message);
    }

    public void Write(PacketWriter w)
    {
        w.WriteFixedString(Sender, SenderLength);
        w.WriteFixedString(Message, MessageLength);
        w.WriteZeros(TrailerLength);
    }
}

/// <summary>
/// ✅ 0x21 S2C (277 B, v322; <c>0x00abe221</c> → <c>0x00aedff0</c>): normal map chat broadcast.
/// Sender[21] + Message[256].
/// </summary>
public sealed record ChatNormalMessage(string Sender, string Message) : ITwoWayPacket<ChatNormalMessage>
{
    public static ushort Opcode => (ushort)MapOpcode.ChatNormal;
    public static PacketLength Length => PacketLength.Exact(SendChatNormalRequest.SenderLength + SendChatNormalRequest.MessageLength);

    public static ChatNormalMessage Read(PacketReader r) =>
        new(r.ReadFixedString(SendChatNormalRequest.SenderLength), r.ReadFixedString(SendChatNormalRequest.MessageLength));

    public void Write(PacketWriter w)
    {
        w.WriteFixedString(Sender, SendChatNormalRequest.SenderLength);
        w.WriteFixedString(Message, SendChatNormalRequest.MessageLength);
    }
}

/// <summary>
/// ✅ 0x22 S2C (277 B, v322; <c>0x00abe247</c> → <c>0x00af18c0</c>): highlighted cyan chat notice.
/// Sender[21] + Message[256].
/// </summary>
public sealed record ChatNoticeMessage(string Sender, string Message) : ITwoWayPacket<ChatNoticeMessage>
{
    public static ushort Opcode => (ushort)MapOpcode.ChatNotice;
    public static PacketLength Length => PacketLength.Exact(SendChatNormalRequest.SenderLength + SendChatNormalRequest.MessageLength);

    public static ChatNoticeMessage Read(PacketReader r) =>
        new(r.ReadFixedString(SendChatNormalRequest.SenderLength), r.ReadFixedString(SendChatNormalRequest.MessageLength));

    public void Write(PacketWriter w)
    {
        w.WriteFixedString(Sender, SendChatNormalRequest.SenderLength);
        w.WriteFixedString(Message, SendChatNormalRequest.MessageLength);
    }
}

/// <summary>
/// ✅ 0x4F S2C (257 B, v322; captures.db conn=92/100/137): system chat message (<c>u8 Type</c> + <c>char[256]</c>).
/// </summary>
public sealed record SystemNoticeMessage(byte Type, string Message) : ITwoWayPacket<SystemNoticeMessage>
{
    public static ushort Opcode => (ushort)MapOpcode.SystemMessage;
    public static PacketLength Length => PacketLength.Exact(1 + SendChatNormalRequest.MessageLength);

    public static SystemNoticeMessage Read(PacketReader r) =>
        new(r.ReadU8(), r.ReadFixedString(SendChatNormalRequest.MessageLength));

    public void Write(PacketWriter w)
    {
        w.WriteU8(Type);
        w.WriteFixedString(Message, SendChatNormalRequest.MessageLength);
    }
}
