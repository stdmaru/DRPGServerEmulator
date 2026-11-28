using DRPG.Client.Features.Chat;
using DRPG.Client.Features.Field;
using DRPG.Client.Net;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Platform;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

public sealed class WildTargetingTests
{
    private static readonly Serial Wild = new(9, 9);

    private static FieldDigimonPacket WildAt(short x, short y, byte state = 1) =>
        new(Wild, "Yuramon", 14, 2, 3, 2, state, 0, x, y, x, y);

    [Fact]
    public void Clicking_a_wild_within_range_targets_it_without_walking_and_clicking_ground_clears_target()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(5, 5));
        field.Handlers.Handle(WildAt(7, 5));                                  // Chebyshev distance 2

        field.Actions.PressGround(new Cell(7, 5), freshPress: true);

        Assert.Equal(Wild, field.State.TargetWild);
        Assert.False(field.Actions.HasPendingMove);

        field.Actions.PressGround(new Cell(3, 3), freshPress: true);
        Assert.Equal(default, field.State.TargetWild);
    }

    [Fact]
    public void Clicking_a_far_wild_walks_toward_it_instead_of_targeting()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2));
        field.Handlers.Handle(WildAt(8, 2));                                  // Chebyshev distance 6 > 2

        field.Actions.PressGround(new Cell(8, 2), freshPress: true);

        Assert.Equal(default, field.State.TargetWild);
        Assert.True(field.Actions.HasPendingMove);
    }

    [Fact]
    public void Wild_despawn_clears_target()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(5, 5));
        field.Handlers.Handle(WildAt(6, 5));
        field.Actions.PressGround(new Cell(6, 5), freshPress: true);
        Assert.Equal(Wild, field.State.TargetWild);

        field.Handlers.Handle(WildAt(6, 5, state: FieldHandlers.WildLeavingState));
        Assert.Equal(default, field.State.TargetWild);
    }

    private static byte[] WritePayload<T>(T packet) where T : ITwoWayPacket<T>
    {
        var w = new PacketWriter();
        packet.Write(w);
        return w.Payload.ToArray();
    }

    [Fact]
    public void Start_battle_request_serializes_34_bytes_and_round_trips()
    {
        var req = new StartBattleRequest(Wild);
        var bytes = WritePayload(req);
        Assert.Equal(34, bytes.Length);
        var parsed = ClientPacket.Parse<StartBattleRequest>(bytes);
        Assert.Equal(Wild, parsed.Wild);
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<StartBattleRequest>(new byte[10]));
    }
}

public sealed class ChatFeatureTests
{
    private static byte[] WritePayload<T>(T packet) where T : ITwoWayPacket<T>
    {
        var w = new PacketWriter();
        packet.Write(w);
        return w.Payload.ToArray();
    }

    private static IncomingFrame Frame(MapOpcode opcode, byte[] payload) =>
        new(new PacketHeader((ushort)opcode, (uint)(PacketHeader.Length + payload.Length), 0, 0), payload);

    [Fact]
    public void Chat_packets_decode_and_reject_wrong_lengths()
    {
        var normalBytes = WritePayload(new ChatNormalMessage("Marcus", "hello"));
        Assert.Equal(277, normalBytes.Length);
        var normal = Assert.IsType<ChatNormalMessage>(MapDecoder.Map(Frame(MapOpcode.ChatNormal, normalBytes)));
        Assert.Equal(("Marcus", "hello"), (normal.Sender, normal.Message));

        var noticeBytes = WritePayload(new ChatNoticeMessage("GM", "welcome"));
        Assert.Equal(277, noticeBytes.Length);
        var notice = Assert.IsType<ChatNoticeMessage>(MapDecoder.Map(Frame(MapOpcode.ChatNotice, noticeBytes)));
        Assert.Equal(("GM", "welcome"), (notice.Sender, notice.Message));

        var sysBytes = WritePayload(new SystemNoticeMessage(1, "Title gained"));
        Assert.Equal(257, sysBytes.Length);
        var sys = Assert.IsType<SystemNoticeMessage>(MapDecoder.Map(Frame(MapOpcode.SystemMessage, sysBytes)));
        Assert.Equal((1, "Title gained"), (sys.Type, sys.Message));

        var sendBytes = WritePayload(new SendChatNormalRequest("Marcus", "hi"));
        Assert.Equal(291, sendBytes.Length);
        var parsedSend = ClientPacket.Parse<SendChatNormalRequest>(sendBytes);
        Assert.Equal(("Marcus", "hi"), (parsedSend.Sender, parsedSend.Message));

        Assert.Throws<PacketFormatException>(() => MapDecoder.Map(Frame(MapOpcode.ChatNormal, new byte[10])));
        Assert.Throws<PacketFormatException>(() => MapDecoder.Map(Frame(MapOpcode.ChatNotice, new byte[10])));
        Assert.Throws<PacketFormatException>(() => MapDecoder.Map(Frame(MapOpcode.SystemMessage, new byte[10])));
    }

    [Fact]
    public void Chat_handlers_append_formatted_lines_auto_scroll_and_update_tamer_bubble()
    {
        var log = new ChatLog();
        var bubble = new SpeechBubble();
        var handlers = new ChatHandlers(log, "Tamer", bubble);
        for (int i = 0; i < 7; i++)
            Assert.True(handlers.Handle(new ChatNormalMessage("Tamer", $"msg {i}")));
        Assert.True(handlers.Handle(new ChatNoticeMessage("GM", "notice")));
        Assert.True(handlers.Handle(new SystemNoticeMessage(1, "sys")));

        Assert.Equal(9, log.Lines.Count);
        Assert.Equal("[Tamer] msg 0", log.Lines[0].Text);
        Assert.Equal("[GM] notice", log.Lines[7].Text);
        Assert.Equal("sys", log.Lines[8].Text);
        Assert.Equal(4, log.ScrollOffset);                                    // 9 lines, 5 visible → offset 4
        Assert.True(bubble.Active);
        Assert.Equal(SpeechBubble.DurationSteps, bubble.Timer);
        Assert.Contains("msg 6", bubble.Text);
        Assert.DoesNotContain("notice", bubble.Text);                         // GM is not the local tamer

        log.ScrollUp();
        Assert.Equal(3, log.ScrollOffset);
        log.ScrollDown();
        Assert.Equal(4, log.ScrollOffset);
    }

    [Fact]
    public void Long_chat_lines_wrap_at_62_chars_instead_of_truncating_the_start()
    {
        var log = new ChatLog();
        var longText = "[[DEBUG]] Unhandled Map opcode TeleportCharacter(0xB0) (28B) extra words beyond sixty two";
        log.AddSystem(longText, 0, 255, 255);

        Assert.Equal(2, log.Lines.Count);
        Assert.StartsWith("[[DEBUG]]", log.Lines[0].Text);
        Assert.True(log.Lines[0].Text.Length <= ChatLog.MaxLineChars);
        Assert.EndsWith("sixty two", log.Lines[1].Text);
    }

    [Fact]
    public void Speech_bubble_appends_up_to_119_chars_and_expires_after_250_steps()
    {
        var bubble = new SpeechBubble();
        bubble.Say("hello");
        bubble.Say("world");
        Assert.Equal("hello world", bubble.Text);
        Assert.Equal(SpeechBubble.DurationSteps, bubble.Timer);

        var longMsg = new string('x', 115);
        bubble.Say(longMsg);                                                  // 11 + 1 + 115 = 127 > 119 → replaces
        Assert.Equal(longMsg, bubble.Text);

        for (int i = 0; i < SpeechBubble.DurationSteps; i++)
            bubble.Step();
        Assert.False(bubble.Active);
    }

    [Fact]
    public void Speech_bubble_draws_balloon_pieces_above_tamer()
    {
        using var fixture = new SceneFixture();
        var plates = new EntityPlates(new UiSprites(fixture.Game), fixture.Game.Text,
            DRPG.Client.Startup.MonsterRegenTable.Empty, DRPG.Client.Startup.DigimonTitleTable.Empty);
        fixture.Renderer.Draws.Clear();

        plates.DrawSpeechBubble(fixture.Renderer, fixture.Game.SpriteOptions, "Hello Digimon world!", "Marcus", 1, 300, 200);

        Assert.Contains(fixture.Renderer.Draws, d => (d.Texture.Width, d.Texture.Height) == (8, 7) && d.Alpha == 0x10);
    }

    [Fact]
    public void Enter_focuses_types_and_sends_while_escape_blurs()
    {
        using var fixture = new SceneFixture();
        var log = new ChatLog();
        using var hud = fixture.Hud(log);
        var sent = new List<string>();
        var mouse = fixture.Game.Mouse;

        Assert.False(hud.ChatFocused);
        Assert.True(hud.HandleChatInput(new KeyEvent(GameKey.Enter), mouse, sent.Add));
        Assert.True(hud.ChatFocused);

        Assert.True(hud.HandleChatInput(new TextEvent("hello!"), mouse, sent.Add));
        Assert.True(hud.HandleChatInput(new KeyEvent(GameKey.Backspace), mouse, sent.Add));
        Assert.Equal("hello", hud.ChatInputText);

        Assert.True(hud.HandleChatInput(new KeyEvent(GameKey.Enter), mouse, sent.Add));
        Assert.False(hud.ChatFocused);
        Assert.Equal(["hello"], sent);

        // Escape blurs without sending
        hud.HandleChatInput(new KeyEvent(GameKey.Enter), mouse, sent.Add);
        hud.HandleChatInput(new TextEvent("draft"), mouse, sent.Add);
        Assert.True(hud.HandleChatInput(new KeyEvent(GameKey.Escape), mouse, sent.Add));
        Assert.False(hud.ChatFocused);
        Assert.Single(sent);
    }
}
