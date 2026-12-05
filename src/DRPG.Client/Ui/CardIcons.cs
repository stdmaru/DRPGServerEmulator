using DRPG.Client.Startup;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Ui;

/// <summary>✅ <c>0x009b8ac0</c>: a card's icon, frame <c>+0x3c</c> of its table row in <c>Sprite\nc_001.spr</c>; nothing without a row.</summary>
public sealed class CardIcons(CardInfoTable cards, ITexture[] icons)
{
    public const string Sprite = "Sprite\\nc_001.spr";

    /// <summary>The icon's corner at (<paramref name="x"/>, <paramref name="y"/>). ❓ The gray variant of <c>+0x4a</c> (<c>0x00b569f0</c>) is not drawn.</summary>
    public void Draw(IRenderer renderer, CardData card, int x, int y)
    {
        if (card.CardId == 0)
            return;
        int frame = cards.IconIndex(card.CardId);
        if (frame >= 0 && frame < icons.Length)
            renderer.Draw(icons[frame], x, y);
    }
}
