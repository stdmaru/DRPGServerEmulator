using DRPG.Client.Scenes;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Field;

/// <summary>
/// <c>CWindow_QuestNotice</c>, window <c>0x17B</c> (✅ v322 load <c>0x0098bed0</c>, draw <c>0x0098b0e0</c>,
/// docs/cliente/cena-jogo.md#painéis-de-missão-cwindow_questnotice-janela-0x17b): stacks one panel per enabled row of
/// <c>Pop-UpWindow</c> whose item is in the player's inventory (<c>0x03</c>), growing upward from (2, 398) by 61 px per panel.
/// </summary>
public sealed class QuestNoticeWindow(GameContext game, UiSprites sprites, Tooltips tooltips, PopUpWindowTable table) : GameWindow(WindowId)
{
    public const int WindowId = 0x17B;

    public override UiGroup Group => UiGroup.BottomLeft;

    /// <summary>✅ <c>0x0098bed0</c> lines 35–36: base corner (2, 398) and 61 px upward step.</summary>
    public const int BaseX = 2, BaseY = 0x18e, StepY = 0x3d;

    /// <summary>✅ <c>0x0098b0e0</c>: sprites for the panel background, the portrait and the Progress button.</summary>
    public const string PanelSprite = "gui\\QuestNoticeUI.spr", IconSprite = "sprite\\QuestNoticeIcon.spr",
        GoButtonSprite = "gui\\win052_1_go.spr";

    /// <summary>✅ <c>0x0098b158</c>: frame 1 is alpha-blended at 16/32 before frame 0 is drawn opaque.</summary>
    public const int BackgroundAlpha = 0x10;

    /// <summary>✅ <c>0x0098b0e0</c> (<c>+0x180</c> / <c>+0x184</c>): maximum length before truncating with <c>"..."</c>.</summary>
    public const int MaxTitleLength = 25, MaxLocationLength = 20;

    private const int IconOffsetX = 8, IconOffsetY = 0x13;
    private const int TextOffsetX = 0x2f, TitleOffsetY = 0x15, LocationOffsetY = 0x26;
    private const int ButtonOffsetX = 0xa9, ButtonOffsetY = 99 - StepY;         // ✅ 398 − 61(n+1) + 99 = (398 − 61n) + 38
    private const int TitleHitLeft = 0x2d, TitleHitTop = 0x13, TitleHitRight = 0xd8, TitleHitBottom = 0x21;
    private const int LocationHitLeft = 0x2d, LocationHitTop = 0x24, LocationHitRight = 0xa7, LocationHitBottom = 0x32;

    private readonly List<PopUpWindowRow> _panels = [];
    private readonly List<Button> _buttons = [];
    private int _panelWidth, _panelHeight;

    public IReadOnlyList<PopUpWindowRow> Panels => _panels;

    /// <summary>
    /// ✅ <c>0x0098bed0</c>: rebuilds the visible panels from <paramref name="inventory"/> (keeping each enabled row of
    /// <c>Pop-UpWindow</c> whose item has quantity ≥ 1 in the item bag). Returns true when at least one panel is active.
    /// </summary>
    public bool Refresh(InventoryDataPacket? inventory)
    {
        _panels.Clear();
        _buttons.Clear();
        if (inventory is null || game.IsBattleZone)
            return false;
        var goFrames = sprites.Gui("win052_1_go");
        foreach (var row in table.Rows)
        {
            if (!HasItem(inventory, row.ItemId))
                continue;
            int n = _panels.Count;
            _panels.Add(row);
            _buttons.Add(new Button(goFrames, BaseX + ButtonOffsetX, BaseY - n * StepY + ButtonOffsetY));
        }
        var panel = sprites.Gui("QuestNoticeUI");
        _panelWidth = panel.Length > 0 ? panel[0].Width : 0;
        _panelHeight = panel.Length > 0 ? panel[0].Height : 0;
        return _panels.Count > 0;
    }

    public override bool Contains(int x, int y)
    {
        if (_panels.Count == 0 || _panelWidth <= 0 || _panelHeight <= 0)
            return false;
        int top = BaseY - (_panels.Count - 1) * StepY;
        return x >= BaseX && x < BaseX + _panelWidth && y >= top && y < BaseY + _panelHeight;
    }

    public override void Frame(IRenderer renderer, MouseState mouse, ulong nowMs)
    {
        if (_panels.Count == 0)
        {
            Close();
            return;
        }
        var panel = sprites.Gui("QuestNoticeUI");
        var icons = sprites.Load(IconSprite);
        for (int i = 0; i < _panels.Count; i++)
        {
            var row = _panels[i];
            int y = BaseY - i * StepY;
            if (panel.Length > 1)
                game.SpriteOptions.DrawBlended(renderer, panel[1], BaseX, y, BackgroundAlpha);
            if (panel.Length > 0)
                renderer.Draw(panel[0], BaseX, y);
            if (row.IconFrame >= 0 && row.IconFrame < icons.Length)
                renderer.Draw(icons[row.IconFrame], BaseX + IconOffsetX, y + IconOffsetY);
            _buttons[i].Update(mouse);
            _buttons[i].Draw(renderer);
            DrawTextWithTooltip(renderer, mouse, row.Title, MaxTitleLength, BaseX + TextOffsetX, y + TitleOffsetY,
                BaseX + TitleHitLeft, y + TitleHitTop, BaseX + TitleHitRight, y + TitleHitBottom);
            DrawTextWithTooltip(renderer, mouse, row.Location, MaxLocationLength, BaseX + TextOffsetX, y + LocationOffsetY,
                BaseX + LocationHitLeft, y + LocationHitTop, BaseX + LocationHitRight, y + LocationHitBottom);
        }
    }

    /// <summary>✅ <c>0x0098b0e0</c>: strings longer than <paramref name="maxLength"/> keep <c>maxLength − 4</c> chars + <c>"..."</c>.</summary>
    public static string Truncate(string text, int maxLength) =>
        text.Length > maxLength ? string.Concat(text.AsSpan(0, maxLength - 4), "...") : text;

    private void DrawTextWithTooltip(IRenderer renderer, MouseState mouse, string full, int maxLength, int x, int y,
        int hitLeft, int hitTop, int hitRight, int hitBottom)
    {
        bool truncated = full.Length > maxLength;
        game.Text.Draw(renderer, truncated ? Truncate(full, maxLength) : full, x, y);
        if (truncated && mouse.X >= hitLeft && mouse.X < hitRight && mouse.Y >= hitTop && mouse.Y < hitBottom)
            tooltips.DrawPanel(renderer, game.SpriteOptions, full, mouse.X, mouse.Y);
    }

    private static bool HasItem(InventoryDataPacket inventory, int itemId)
    {
        foreach (var item in inventory.Bags.Items)
            if (item.ItemId == itemId && item.Amount > 0)
                return true;
        return false;
    }
}
