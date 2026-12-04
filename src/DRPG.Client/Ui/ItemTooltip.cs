using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Ui;

/// <summary>
/// ✅ The item tooltip <c>0x00b266b0(x, y, record, 0, 0)</c> as the inventory draws it (docs/cliente/janelas.md#dica-de-item): the
/// panel <c>dr2_sub_007_015</c> above the slot, the name, the equipment points, the count or the time left, the exchange and depository
/// marks, the conditions of use, the effects, the description and the icon. ❓ The shop prices (<c>param_5</c> 1..4), the item on the
/// cursor (<c>param_6</c>), the scrolling of a name wider than the panel (<c>0x00b30ac0</c>) and the side panels of
/// <c>0x00c73f00</c> are not drawn.
/// </summary>
public sealed class ItemTooltip(GameContext game, UiSprites ui, ItemTable items, ItemIcons icons, TextAttach texts)
{
    /// <summary>✅ The width the name is centred in (<c>0x00b30ac0(0xfa, …)</c>).</summary>
    public const int PanelWidth = 0xfa;

    /// <summary>✅ <c>0x00b266b0</c>: the panel sits 0x104 above the point when it fits, 0x13 left of it, 9 lower.</summary>
    public const int Raise = 0x104, ShiftLeft = 0x13, Lower = 9;

    /// <summary>✅ Texts: equipment points, rarities, time left and its format, material, class titles, level.</summary>
    public const int PointsText = 0x1137, Rarities = 0x10d6, TimeLeftText = 0xa96, TimeFormat = 0xa97, MaterialText = 0xa98,
        ClassTitles = 0x10d1, LevelText = 0xa99;

    /// <summary>✅ Colours (COLORREF): white, yellow, the time left, orange, the exchange marks.</summary>
    public const uint White = 0xffffff, Yellow = 0xffff, TimeColor = 0x16f7ff, Orange = 0x4080ff, Allowed = 0xff00, Refused = 0xff, Black = 0;

    /// <summary>✅ <c>0x00b25fb0</c>/<c>0x00b25e70</c>: 14 px a line; an effect wraps every 240 px of text.</summary>
    public const int LineHeight = 0xe, WrapWidth = 0xf0;

    /// <summary>✅ <c>0x007dcad0(x, y + 0xcf, 0xfe, lines · 14, 0x14)</c>: the box under the panel for the text lines.</summary>
    public const int BoxTop = 0xcf, BoxWidth = 0xfe, BoxAlpha = 0x14;

    /// <summary>✅ <c>0x007dcad0</c>: <c>dr2_in_000_009</c>'s pieces stepped every 4 px.</summary>
    private const int BoxStep = 4;

    /// <summary>
    /// ✅ The ids whose count line always reads "1/max" (<c>0x00b27116..0x00b274e1</c> and <c>0x00b276a9..0x00b279ab</c>, the same set):
    /// ticket and event items that stack beyond 1000.
    /// </summary>
    internal static readonly IReadOnlySet<int> CountedAsOne = new HashSet<int>(
        new[] { 466 }.Concat(Enumerable.Range(471, 20)).Concat([1831, 1965, 1981, 1987, 1993, 15005, 16005, 17005])
            .Concat(Enumerable.Range(19005, 15)).Concat(Enumerable.Range(21004, 7)).Concat([22010, 23154, 23155])
            .Concat(Enumerable.Range(23358, 4)).Concat([23521]).Concat(Enumerable.Range(2000039, 6)).Concat([2000081, 2000082])
            .Concat(Enumerable.Range(2000120, 8)).Concat(Enumerable.Range(2000130, 11)).Concat([2000146, 2000147]));

    private UiText Text => game.Text;

    /// <summary>✅ <c>0x00b266b0</c>, with (<paramref name="x"/>, <paramref name="y"/>) the point the slot gives (its corner + (0x20, −4)).</summary>
    public void Draw(IRenderer renderer, ItemData item, int x, int y, long now)
    {
        if (item.ItemId == 0 || items.Find(item.ItemId) is not { } info)
            return;
        var panel = ui.Gui("dr2_sub_007_015");
        int panelWidth = panel.Length > 0 ? panel[0].Width : 0;
        if (panelWidth + x > IRenderer.FrameWidth)
            x += 5 - panelWidth;
        x -= ShiftLeft;
        if (y - Raise >= 0)
            y -= Raise;
        y += Lower;
        if (panel.Length > 0)
            renderer.Draw(panel[0], x, y);

        DrawName(renderer, info.Name, x, y);
        DrawUseLabels(renderer, info, x, y);

        var effects = Split(info.EffectText, " / ");
        var description = Split(info.Description, "\n");
        bool material = info.Type == 5 && info.Id != 1000;
        int lines = 2 + (material ? 1 : 0) + effects.Count + description.Count;
        DrawBox(renderer, x, y + BoxTop, BoxWidth, lines * LineHeight, BoxAlpha);

        if (info.EquipmentPoints >= 1)
            Text.Draw(renderer, PrintfFormat.Format(texts[PointsText], info.EquipmentPoints), x + 0x3c, y + 0x21, Yellow, shadow: true, Black);
        DrawCount(renderer, item, info, x, y, now);

        int cursor = y + 0x64;
        foreach (var effect in effects)
            cursor += DrawEffect(renderer, effect, x, cursor);

        int descriptionTop = cursor;
        if (info.Type == 5)
        {
            if (info.Id != 1000)
            {
                Text.Draw(renderer, texts[MaterialText], x + 9, cursor + 0x73, White, shadow: true, Black);
                descriptionTop = cursor + 0x11;
            }
        }
        else
        {
            Text.Draw(renderer, Piece(texts[ClassTitles], info.RequiredClass - 10), x + 0x2b, y + 0x93, Orange, shadow: false);
            Text.Draw(renderer, PrintfFormat.Format(texts[LevelText], info.RequiredLevel), x + 0x2b, y + 0xa4, Orange, shadow: false);
        }
        // ✅ 0x00b25e70 with the region byte DAT_01158530+0xc ≤ 1 (the US client): from x − 7, 0x76 lower, 16 px in
        for (int i = 0; i < description.Count; i++)
            Text.Draw(renderer, description[i], x - 7 + 0x10, descriptionTop + 0x76 + i * LineHeight, White, shadow: true, Black);
        icons.Draw(renderer, item, x + 0x15, y + 0x24, now, game.SpriteOptions);
    }

    /// <summary>✅ <c>0x00b30ac0</c>: a name that fits is centred, white with a shadow, 0xb lower. ❓ A wider one scrolls; it is cut here.</summary>
    private void DrawName(IRenderer renderer, string name, int x, int y)
    {
        int width = Text.Measure(renderer, name).Width;
        if (width <= PanelWidth)
            Text.Draw(renderer, name, x + (PanelWidth - width) / 2, y + 0xb, White, shadow: true, Black);
        else
            Text.DrawClippedRect(renderer, name, x + 0x1e, y + 0xb, x, y + 0xb, x + PanelWidth, y + 0x24, White, shadow: false);
    }

    /// <summary>✅ <c>0x00b30640</c> and <c>0x00b307a0</c>: the fixed labels and the "O"/"X" of exchange and depository.</summary>
    private void DrawUseLabels(IRenderer renderer, ItemInfo info, int x, int y)
    {
        DrawCentred(renderer, "Exchange / Depository Info", x, y + 0x50);
        Text.Draw(renderer, "Exchange", x + 0x25, y + 100, White, shadow: true, Black);
        Text.Draw(renderer, "Depository", x + 0x88, y + 100, White, shadow: true, Black);
        DrawCentred(renderer, "Conditions of Use", x, y + 0x77);
        DrawCentred(renderer, "Effect", x, y + 0xc0);
        Text.Draw(renderer, info.Exchangeable ? "O" : "X", x + 0x5b, y + 0x65, info.Exchangeable ? Allowed : Refused, shadow: true, Black);
        Text.Draw(renderer, info.Depositable ? "O" : "X", x + 0x5b + 0x72, y + 0x65, info.Depositable ? Allowed : Refused, shadow: true, Black);
    }

    private void DrawCentred(IRenderer renderer, string text, int x, int y) =>
        Text.Draw(renderer, text, (PanelWidth - Text.Measure(renderer, text).Width) / 2 + x, y, White, shadow: true, Black);

    /// <summary>
    /// ✅ <c>0x00b270f6</c>: a stack up to 1000 (or a row flagged, or an id of <see cref="CountedAsOne"/>) prints "n/max (rarity)";
    /// a longer one is timed and prints the rarity and the days, hours, minutes and seconds left.
    /// </summary>
    private void DrawCount(IRenderer renderer, ItemData item, ItemInfo info, int x, int y, long now)
    {
        string rarity = Piece(texts[Rarities], info.Rarity);
        bool one = info.CountsAsOne || CountedAsOne.Contains(info.Id);
        if (item.Stack <= 1000 || one)
        {
            int max = info.MaxStack > 999 ? 1 : info.MaxStack;
            int count = one ? 1 : unchecked((int)item.Amount);
            Text.Draw(renderer, PrintfFormat.Format("%d/%d (%s)", count, max, rarity), x + 0x3d, y + 0x2f, White, shadow: true, Black);
            return;
        }
        long left = Math.Max(0, (long)item.Amount - now);
        Text.Draw(renderer, PrintfFormat.Format(texts[TimeLeftText], rarity), x + 0x3d, y + 0x2f, White, shadow: true, Black);
        Text.Draw(renderer, TimeLeft(texts[TimeFormat], left), x + 0x3d, y + 0x3c, TimeColor, shadow: true, Black);
    }

    /// <summary>✅ <c>0x00b275fd</c>: days, hours, minutes and seconds of the seconds left.</summary>
    internal static string TimeLeft(string format, long seconds) =>
        PrintfFormat.Format(format, (int)(seconds / 86400), (int)(seconds / 3600 % 24), (int)(seconds / 60 % 60), (int)(seconds % 60));

    /// <summary>
    /// ✅ <c>0x00b25fb0</c>: one effect in yellow over a black copy 1 px lower, wrapped in the rectangle from x − 7 to x + 0xe6, as many
    /// 14 px rows as 240 px of its width; returns the rows' height.
    /// </summary>
    private int DrawEffect(IRenderer renderer, string effect, int x, int top)
    {
        int height = (Text.Measure(renderer, effect).Width / WrapWidth + 1) * LineHeight;
        int left = x - 7, width = 0xe6 + 7;
        var wrapped = Text.Wrap(renderer, effect, width);
        for (int i = 0; i < wrapped.Count && i * UiText.CellHeight < height; i++)
        {
            Text.Draw(renderer, wrapped[i], left, top + 0x72 + i * UiText.CellHeight, Black, shadow: false);
            Text.Draw(renderer, wrapped[i], left, top + 0x71 + i * UiText.CellHeight, Yellow, shadow: false);
        }
        return height;
    }

    /// <summary>
    /// ✅ <c>0x007dcad0(x, y, w, h, alpha)</c>: <c>w_panel</c> mixed at alpha/32 under a frame of <c>dr2_in_000_009</c> (frames 0..8:
    /// corners, edges, middle), its middle pieces repeated every 4 px, (w − 2·corner) / edge across and (h − 2·corner) / edge down.
    /// </summary>
    private void DrawBox(IRenderer renderer, int x, int y, int width, int height, int alpha)
    {
        var parts = ui.Gui("dr2_in_000_009");
        if (parts.Length < 9 || parts[1].Width == 0 || parts[3].Height == 0)
            return;
        int across = (width - parts[0].Width * 2) / parts[1].Width;
        int down = (height - parts[0].Height * 2) / parts[3].Height;
        var background = ui.Load("interface\\w_panel.spr");
        if (background.Length > 0)
        {
            int w = Math.Min((across + 1) * parts[0].Width, background[0].Width), h = Math.Min((down + 2) * parts[0].Height, background[0].Height);
            if (w > 0 && h > 0)
                game.SpriteOptions.DrawRegionBlended(renderer, background[0], x, y, w, h, alpha);
        }
        int right = x + Math.Max(0, across) * BoxStep;
        Row(0, 1, 2, y);
        int row = y;
        for (int r = 0; r < down; r++)
        {
            row += BoxStep;
            Row(3, 4, 5, row);
        }
        Row(6, 7, 8, row + BoxStep);

        void Row(int leftPart, int middle, int rightPart, int top)
        {
            renderer.Draw(parts[leftPart], x, top);
            for (int i = 1; i <= across; i++)
                renderer.Draw(parts[middle], x + i * BoxStep, top);
            renderer.Draw(parts[rightPart], right, top);
        }
    }

    /// <summary>✅ <c>0x00b31220</c>: the pieces of a text cut at <paramref name="separator"/>. ❓ A trailing empty piece is dropped.</summary>
    internal static List<string> Split(string text, string separator)
    {
        if (text.Length == 0)
            return [];
        var pieces = text.Split(separator).ToList();
        if (pieces[^1].Length == 0)
            pieces.RemoveAt(pieces.Count - 1);
        return pieces;
    }

    private static string Piece(string list, int index)
    {
        var pieces = list.Split('†');
        return index >= 0 && index < pieces.Length ? pieces[index] : "";
    }
}
