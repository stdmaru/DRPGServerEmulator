using DRPG.Client.Features.Battle;
using DRPG.Client.Net;
using DRPG.Client.Text;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Tamer;

/// <summary>
/// The tamer's map packets: ✅ <c>S2C 0xB1</c> (<c>0xabf5ed</c>). In battle (<c>+0x80 == 2</c>) it is kept in <c>scene+0x7b8</c> and
/// applied on the way back to the field (<c>0x00afdd70</c>, when its level is not 0); otherwise it is applied at once
/// (<c>0x00b5c170</c>).
/// </summary>
/// <param name="tamerChanged">The field dresses the tamer again and the Tamer Info window counts its points again.</param>
public sealed class TamerHandlers(WorldSession session, BattleState battle, TextAttach texts, Action<string, byte, byte, byte> say,
    Action tamerChanged)
{
    /// <summary>✅ <c>0x00b5c170</c>: the texts it prints (fame up and down, EXP and level in (0xa4, 0xe5, 0xc5), the class in (0x7d, 0xbc, 0xf0)).</summary>
    public const int FameUpText = 0x8a9, FameDownText = 0x8aa, ExpText = 0x8ab, LevelText = 0x8ac, ClassText = 0x8ad, ClassNamesText = 0x10d1;

    /// <summary>Applies <paramref name="packet"/>; false when it is not a tamer packet.</summary>
    public bool Handle(object packet)
    {
        if (packet is not TamerRefreshPacket refresh)
            return false;
        if (battle.IsInBattle)
            battle.RecordTamerExp(refresh);
        else
            Apply(refresh);
        return true;
    }

    /// <summary>
    /// ✅ <c>0x00b5c170</c>: the messages for what went up (the fame also when it went down), then the copy over the tamer
    /// (<see cref="WorldSession.UpdateTamer"/>) and the outfit ids copied again into the doll.
    /// </summary>
    public void Apply(TamerRefreshPacket refresh)
    {
        if (session.Character is not { } tamer)
            return;
        foreach (var (text, red, green, blue) in Messages(tamer, refresh, texts))
            say(text, red, green, blue);
        session.UpdateTamer(refresh);
        tamerChanged();
    }

    /// <summary>✅ <c>0x00b5c170</c>, before the copy: what it prints for <paramref name="refresh"/> over <paramref name="tamer"/>, in order.</summary>
    public static List<(string Text, byte Red, byte Green, byte Blue)> Messages(CharacterDataPacket tamer, TamerRefreshPacket refresh,
        TextAttach texts)
    {
        var lines = new List<(string, byte, byte, byte)>();
        void Say(string text) => lines.Add((text, 0xa4, 0xe5, 0xc5));
        if (tamer.Fame < refresh.Fame)
            Say(PrintfFormat.Format(texts[FameUpText], refresh.Fame - tamer.Fame));
        else if (tamer.Fame > refresh.Fame)
            Say(PrintfFormat.Format(texts[FameDownText], tamer.Fame - refresh.Fame));
        if (tamer.Exp < refresh.Exp)
            Say(PrintfFormat.Format(texts[ExpText], refresh.Exp - tamer.Exp));
        if (tamer.Level < refresh.Level)
            Say(texts[LevelText]);
        if ((byte)tamer.TamerClass < refresh.TamerClass)
        {
            string name = TamerInfoWindow.Piece(texts[ClassNamesText], refresh.TamerClass);
            lines.Add((PrintfFormat.Format(texts[ClassText], name), 0x7d, 0xbc, 0xf0));
        }
        return lines;
    }
}
