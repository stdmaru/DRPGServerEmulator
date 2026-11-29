using DRPG.Client.Data;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Rendering;
using DRPG.Engine.Scenes;
using DRPG.Shared.Formats.Map;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Field;

/// <summary>✅ Optional tamer title and guild lines drawn above the tamer's name plate (<c>0x00a11180</c> lines 135–242).</summary>
public sealed record TamerPlateExtras(string TitlePrefix = "", string TitleSuffix = "", string GuildName = "", ushort GuildEmblem = 0);

/// <summary>What the hover pass shows for the entity under the mouse: the plate's text, where and how it is drawn.</summary>
/// <param name="X">The plate's left (<c>0x00a11180</c> x).</param>
/// <param name="Y">The plate's middle row (<c>0x00a11180</c> y): the entity's feet minus its height.</param>
/// <param name="Icon">✅ <c>0x00a11180</c>'s 5th argument: the tamer's class or the wild's grade (the icon), 0 for none; not 0 widens
/// the box by 14 px.</param>
public sealed record EntityPlate(string Text, int X, int Y, int Icon, PlateStyle Style, TamerPlateExtras? Extras = null);

/// <summary>✅ The modes of <c>0x00a11180</c> the field uses.</summary>
public enum PlateStyle
{
    /// <summary>✅ Mode 0: a tamer with a class: the class icon and the name in green.</summary>
    Tamer = 0,

    /// <summary>✅ Mode 1: the name in the pass's colour (white), no icon (NPCs, the tamer's digimon, a tamer of class 0).</summary>
    Plain = 1,

    /// <summary>✅ Mode 2: a wild digimon: the grade icon and the name in yellow (<c>+0x2830</c>).</summary>
    Wild = 2,

    /// <summary>✅ Mode 3: a dead digimon in battle (<c>0x00a0d340</c> line 1427): red (<c>+0x2834</c> = <c>0xFF</c>).</summary>
    Dead = 3,
}

/// <summary>✅ The HP bar of the player's leader digimon under the mouse (<c>0x00a13e60</c>, one row in the field).</summary>
public sealed record LeaderBar(int X, int Y, long Hp, long MaxHp);

/// <summary>
/// The labels of the entity under the mouse (✅ the hover part of the draw pass <c>0x00a0d340</c>, docs/cliente/janelas.md#entidade-sob-o-mouse):
/// each queued entity whose serial is <see cref="FieldState.Hovered"/> sets the plate's text and place, and after the whole queue the
/// pass draws the plate (<c>0x00a11180</c>) and then, for the player's own leader digimon, its HP bar (<c>0x00a13e60</c>).
/// </summary>
public sealed class EntityPlates(UiSprites sprites, UiText text, MonsterRegenTable regen, DigimonTitleTable digimonTitles)
{
    /// <summary>✅ <c>0x00a159a0</c>: the plate's 7×7 pieces (<c>+0x74</c>), the HP bar (<c>+0x3c</c>), the grade, class and guild emblems.</summary>
    public const string PlateSprite = "interface\\draw_balloon.spr", BarSprite = "gui\\dr2_sub_007_014.spr",
        GradeSprite = "interface\\draw_Monster_class.spr", ClassSprite = "interface\\draw_tamer_class.spr",
        GuildEmblemSprite = "interface\\draw_guild_emblem_S.spr", GuildEmblem2Sprite = "interface\\draw_guild_emblem2_S.spr";

    /// <summary>✅ <c>0x00a159a0</c> lines 193-195: the pass's text colours (COLORREF): <c>+0x282c</c> white, <c>+0x2830</c> yellow for a wild, <c>+0x2834</c> red for dead.</summary>
    public const uint PlainColor = 0xFFFFFF, WildColor = 0xFFFF, DeadColor = 0xFF;

    /// <summary>✅ <c>0x00a11b8a</c> / <c>0x00a11be3</c> / <c>0x00a10e10</c>: tamer green, guild cyan, speech bubble light yellow.</summary>
    public const uint TamerColor = 0xFF00, GuildColor = 0x99FFFF, BubbleColor = 0xCCFFFF;

    private const int BubbleWrapWidth = 0x78, BubbleMinWrappedPieces = 0x11, BubbleLift = 0x1e, BubbleTextOffsetY = 0x18;

    /// <summary>✅ <c>0x00a11180</c> line 227: guild emblems ≥ 1001 use <see cref="GuildEmblem2Sprite"/> at frame <c>emblem − 1001</c>.</summary>
    private const int SecondEmblemSheetStart = 0x3e9;

    /// <summary>✅ <c>0x00a09200</c> line 19: title <c>0x276a</c> sits 0x52 px lower and fades in/out over frames 0..5 and 55..60.</summary>
    private const int LowFadeTitleId = 0x276a;
    private const ulong DigimonTitleFrameMs = 96;

    /// <summary>✅ <c>0x00a0db86</c>: NPCs whose name is never shown (vtable <c>+0x20</c> = 0x2b, 0x49).</summary>
    public static bool HidesName(int npcId) => npcId is 0x2b or 0x49;

    /// <summary>✅ <c>0x00a0dc2a</c>: the NPC whose plate sits 50 px higher.</summary>
    public const int RaisedNpc = 0x93, RaisedNpcLift = 0x32;

    /// <summary>✅ <c>0x0085f0de</c>: every NPC's height. ✅ <c>0x00b5bb50</c> / <c>0x00864650</c>: a tamer's, 140 for tamer 8.</summary>
    public const int NpcHeight = 100, TamerHeight = 100, TallTamerHeight = 0x8c, TallTamer = 8;

    /// <summary>✅ <c>0x00a0da94</c>: a tamer's plate is anchored 13 px left of its feet.</summary>
    public const int TamerShift = 0xd;

    /// <summary>✅ <c>0x00a10be4</c>: plates without the tamer's icon start 7 px further left.</summary>
    public const int PlateShift = 7;

    /// <summary>✅ <c>0x00a102f4</c>: the HP bar sits 10 px below the leader's feet in the field, and 13 px (<c>0xd</c>) in battle (<c>0x00a0fe2d</c>).</summary>
    public const int BarDrop = 10, BattleBarDrop = 0xd, BattleBarRowStep = 5;

    /// <summary>✅ <c>0x00a0f65f</c>: with the <c>[LANGUAGE]</c> option above 1 a digimon's text stays empty.</summary>
    public const int LastNamedLanguage = 1;

    private const int Piece = 7, WideCorner = 14, IconRoom = 14, TextLeft = 8, IconTextLeft = 0x16, IconShift = 5;
    private const int PlateAlpha = 0x10;

    /// <summary>
    /// ✅ <c>0x00a0d340</c>: the plate of <paramref name="state"/>'s hovered entity at screen coordinates, or null when nothing is
    /// hovered or the entity shows none. <paramref name="character"/> is the player (its name, tamer, class and leader).
    /// </summary>
    public EntityPlate? PlateOf(IRenderer renderer, FieldState state, CharacterDataPacket character, int cameraX, int cameraY,
        int language)
    {
        var hovered = state.Hovered;
        if (hovered == default)
            return null;
        var party = state.Party;
        if (hovered == party.TamerSerial)
            return TamerPlate(renderer, character, party.Tamer.WorldX - cameraX, party.Tamer.WorldY - cameraY);
        if (party.Partner is { } partner && hovered == party.PartnerSerial && !character.Party[0].IsEmpty)
        {
            var leader = character.Party[0];
            return DigimonPlate(renderer, leader.SpeciesId, leader.Name, leader.Level, leader.Stage, wild: false, grade: 0,
                partner.WorldX - cameraX, partner.WorldY - cameraY, language);
        }
        if (state.Area.Wilds.Find(hovered) is { } wild)
            return DigimonPlate(renderer, wild.SpeciesId, wild.Name, wild.Level, wild.Stage, wild: true, wild.Grade,
                wild.Entity.WorldX - cameraX, wild.Entity.WorldY - cameraY, language);
        foreach (var npc in state.Area.Npcs.All)
            if (npc.Serial == hovered)
                return NpcPlate(renderer, npc, npc.WorldX - cameraX, npc.WorldY - cameraY);
        return null;
    }

    /// <summary>
    /// ✅ <c>0x00a10249</c>: the HP bar when the hovered entity is the player's leader digimon on the map, at (x − w/2, y + 10) with
    /// w the bar's width; null otherwise.
    /// </summary>
    public LeaderBar? BarOf(FieldState state, CharacterDataPacket character, int cameraX, int cameraY)
    {
        var party = state.Party;
        var leader = character.Party[0];
        if (party.Partner is not { } partner || leader.IsEmpty || state.Hovered == default || state.Hovered != party.PartnerSerial)
            return null;
        var bar = sprites.Load(BarSprite);
        int width = bar.Length > 0 ? bar[0].Width : 0;
        return new LeaderBar(partner.WorldX - cameraX - width / 2, partner.WorldY - cameraY + BarDrop, leader.Hp, leader.MaxHp);
    }

    /// <summary>✅ <c>0x00a10aae</c>: speech bubbles (<c>0x00a10e10</c>), then hover plate, digimon title effect and leader bar.</summary>
    public void Draw(IRenderer renderer, FieldState state, CharacterDataPacket character, int cameraX, int cameraY, SpriteOptions options,
        int language, ulong nowMs = 0)
    {
        if (state.TamerBubble.Active)
        {
            var tamer = state.Party.Tamer;
            int height = character.TamerId == TallTamer ? TallTamerHeight : TamerHeight;
            DrawSpeechBubble(renderer, options, state.TamerBubble.Text, character.Name, (byte)character.TamerClass,
                tamer.WorldX - cameraX, tamer.WorldY - cameraY - height - BubbleLift);
        }
        if (PlateOf(renderer, state, character, cameraX, cameraY, language) is { } plate)
            DrawPlate(renderer, options, plate);
        DrawLeaderTitle(renderer, state, character, cameraX, cameraY, options, nowMs);
        if (BarOf(state, character, cameraX, cameraY) is { } bar)
            DrawBar(renderer, bar);
    }

    /// <summary>
    /// ✅ <c>0x00a10e10</c>: chat speech bubble above a tamer: 7×7 <see cref="PlateSprite"/> pieces mixed at 16/32,
    /// class icon + green <c>[name]</c> header, and light-yellow (<c>0xCCFFFF</c>) word-wrapped message (120 px wide).
    /// </summary>
    public void DrawSpeechBubble(IRenderer renderer, SpriteOptions options, string message, string tamerName, byte tamerClass,
        int anchorX, int anchorY)
    {
        if (string.IsNullOrEmpty(message))
            return;
        var header = $"[{tamerName}]";
        int msgWidth = text.Measure(renderer, message).Width;
        int nameWidth = text.Measure(renderer, header).Width + (tamerClass == 0 ? Piece : IconRoom);
        int maxWidth = Math.Max(nameWidth, msgWidth);
        int extraRows = maxWidth / BubbleWrapWidth;
        int pieces = extraRows == 0
            ? (maxWidth + 4) / Piece
            : (nameWidth > BubbleWrapWidth - 1 ? nameWidth / Piece : BubbleMinWrappedPieces);
        int middleRows = extraRows * 2 + 4;
        int top = anchorY - extraRows * Piece - Piece;
        var box = sprites.Load(PlateSprite);

        DrawPiece(renderer, options, box, 1, anchorX, top, Piece);
        for (int i = 1; i <= pieces; i++)
            DrawPiece(renderer, options, box, 0, anchorX + i * Piece, top, Piece);
        DrawPiece(renderer, options, box, 2, anchorX + (pieces + 1) * Piece, top, Piece);

        for (int row = 0; row < middleRows; row++)
            for (int i = 0; i < pieces + 2; i++)
                DrawPiece(renderer, options, box, 0, anchorX + i * Piece, top + (row + 1) * Piece, Piece);

        int bottom = top + (middleRows + 1) * Piece;
        DrawPiece(renderer, options, box, 3, anchorX, bottom, Piece);
        for (int i = 1; i <= pieces; i++)
            DrawPiece(renderer, options, box, 0, anchorX + i * Piece, bottom, Piece);
        DrawPiece(renderer, options, box, 4, anchorX + (pieces + 1) * Piece, bottom, WideCorner);

        int headerX = anchorX + TextLeft;
        if (tamerClass != 0)
        {
            Frame(renderer, sprites.Load(ClassSprite), tamerClass - 1, headerX, top + 6);
            text.Draw(renderer, header, headerX + IconRoom, top + 8, TamerColor, shadow: false);
        }
        else
        {
            text.Draw(renderer, header, headerX, top + 8, TamerColor, shadow: false);
        }

        int lineY = top + BubbleTextOffsetY;
        int lineStep = Math.Max(14, text.Measure(renderer, "A").Height);
        foreach (var line in WrapLines(renderer, message, BubbleWrapWidth))
        {
            text.Draw(renderer, line, headerX, lineY, BubbleColor, shadow: false);
            lineY += lineStep;
        }
    }

    private List<string> WrapLines(IRenderer renderer, string message, int maxWidth)
    {
        var result = new List<string>();
        int start = 0;
        while (start < message.Length)
        {
            int end = start;
            int lastSpace = -1;
            while (end < message.Length)
            {
                if (message[end] == ' ')
                    lastSpace = end;
                int nextWidth = text.Measure(renderer, message[start..(end + 1)]).Width;
                if (nextWidth > maxWidth && end > start)
                    break;
                end++;
            }
            if (end < message.Length && lastSpace > start)
            {
                result.Add(message[start..lastSpace]);
                start = lastSpace + 1;
            }
            else
            {
                result.Add(message[start..end]);
                start = end;
            }
        }
        return result;
    }

    /// <summary>
    /// ✅ <c>0x00a09580</c> / <c>0x00a09200</c>: when the player's leader digimon is hovered and has an equipped
    /// <see cref="DigimonStatus.TitleId"/>, draws its title sprite from <c>gui\</c> centered above the digimon's name height.
    /// </summary>
    public void DrawLeaderTitle(IRenderer renderer, FieldState state, CharacterDataPacket character, int cameraX, int cameraY,
        SpriteOptions options, ulong nowMs)
    {
        var party = state.Party;
        var leader = character.Party[0];
        if (digimonTitles is null || party.Partner is not { } partner || leader.IsEmpty || leader.TitleId == 0
            || state.Hovered != party.PartnerSerial)
            return;
        if (digimonTitles.Find((int)leader.TitleId) is not { SpriteFile.Length: > 0 } info)
            return;
        var frames = sprites.Load($"gui\\{info.SpriteFile}");
        if (frames.Length == 0)
            return;
        int frameIndex = info.FixedFrame >= 0 && info.FixedFrame < frames.Length
            ? info.FixedFrame
            : (int)(nowMs / DigimonTitleFrameMs % (ulong)frames.Length);
        var frame = frames[frameIndex];
        int drawX = partner.WorldX - cameraX - frame.Width / 2;
        int drawY = partner.WorldY - cameraY - SpeciesTables.NameHeight(leader.SpeciesId, leader.Stage) - frame.Height
            + (info.Id == LowFadeTitleId ? 0x52 : -7);
        if (info.Id == LowFadeTitleId && (frameIndex <= 5 || frameIndex >= 55))
        {
            int alpha = (frameIndex <= 5 ? frameIndex : Math.Max(0, 60 - frameIndex)) * 6;
            options.DrawBlended(renderer, frame, drawX, drawY, Math.Clamp(alpha, 0, IRenderer.OpaqueAlpha));
        }
        else
        {
            renderer.Draw(frame, drawX, drawY);
        }
    }

    /// <summary>✅ <c>0x00b38da0</c>: maps where personal-store NPCs (<c>NpcInfo+0x70 != 0</c>) always show their name plate.</summary>
    public static bool ShowsAlwaysNames(int mapId) => mapId is 0x58 or (>= 0x78 and <= 0x7b);

    /// <summary>
    /// ✅ <c>0x00b37b00</c> (called by <c>0x00b4b550</c> line 111 after <c>0x00a0d340</c>): on maps where
    /// <see cref="ShowsAlwaysNames"/> holds, every visible NPC whose table row has <see cref="NpcDefinition.AlwaysShowsName"/> draws
    /// its <c>[name]</c> plate in mode 3 (same plain style as mode 1).
    /// </summary>
    public void DrawAlwaysNames(IRenderer renderer, FieldState state, NpcTable npcs, int cameraX, int cameraY, SpriteOptions options)
    {
        if (!ShowsAlwaysNames(state.Area.MapId))
            return;
        foreach (var npc in state.Area.Npcs.All)
        {
            if (npcs.Find(npc.NpcId) is not { AlwaysShowsName: true })
                continue;
            int cellX = npc.Cell.X * MapFile.CellWidth - cameraX;
            int cellY = npc.Cell.Y * MapFile.CellHeight - cameraY;
            if (cellX - 2 <= 0 || cellY - 2 <= 0 || cellX >= IRenderer.FrameWidth || cellY >= IRenderer.FrameHeight)
                continue;
            var label = $"[{npc.Name}]";
            int width = text.Measure(renderer, label).Width;
            DrawPlate(renderer, options, new EntityPlate(label, npc.WorldX - cameraX - width / 2 - PlateShift,
                npc.WorldY - cameraY - NpcHeight, 0, PlateStyle.Plain));
        }
    }

    /// <summary>
    /// ✅ <c>0x00a11180</c>: the box of 7×7 pieces of <see cref="PlateSprite"/> mixed at 16/32 (mode −1 of <c>0x00b569f0</c>), n =
    /// (w + 4) / 7 middle pieces for a text w wide (+14 with an icon): the top row at y − 7 (frames 1, 0 × n, 2), two rows of frame 0 at
    /// y and y + 7 (n + 2 pieces), the bottom row at y + 14 (frames 3, 0 × n, then 4 cut to 14 × 7). Then the icon at (x + 8 − 5, y − 1)
    /// for a wild (grade, <c>0x00a145d0</c>) or (x + 8, y − 1) for a tamer (class − 1, <c>0x00a14910</c>) and the text without shadow
    /// (<c>0x00b55760</c>) at (x + 22, y + 1) next to an icon, (x + 8, y + 1) without. ❓ A tamer's guild and title lines above the
    /// box (<c>+0x268</c>, <c>+0x250</c>) are not drawn: the client does not read them yet.
    /// </summary>
    public void DrawPlate(IRenderer renderer, SpriteOptions options, EntityPlate plate)
    {
        int width = text.Measure(renderer, plate.Text).Width;
        if (plate.Icon != 0)
            width += IconRoom;
        int pieces = (width + 4) / Piece;
        var box = sprites.Load(PlateSprite);
        int x = plate.X, y = plate.Y;

        int top = y - Piece;
        DrawPiece(renderer, options, box, 1, x, top, Piece);
        for (int i = 1; i <= pieces; i++)
            DrawPiece(renderer, options, box, 0, x + i * Piece, top, Piece);
        DrawPiece(renderer, options, box, 2, x + (pieces + 1) * Piece, top, Piece);
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < pieces + 2; i++)
                DrawPiece(renderer, options, box, 0, x + i * Piece, y + row * Piece, Piece);
        int bottom = y + 2 * Piece;
        DrawPiece(renderer, options, box, 3, x, bottom, Piece);
        for (int i = 1; i <= pieces; i++)
            DrawPiece(renderer, options, box, 0, x + i * Piece, bottom, Piece);
        DrawPiece(renderer, options, box, 4, x + (pieces + 1) * Piece, bottom, WideCorner);

        int textX = x + TextLeft;
        uint color = PlainColor;
        switch (plate.Style)
        {
            case PlateStyle.Tamer:
                if (plate.Extras is { } extras)
                    DrawTamerExtras(renderer, options, x, y, width - (plate.Icon != 0 ? IconRoom : 0), extras);
                if (plate.Icon != 0)
                    Frame(renderer, sprites.Load(ClassSprite), plate.Icon - 1, x + TextLeft, y - 1);
                textX = x + IconTextLeft;
                color = TamerColor;
                break;
            case PlateStyle.Wild:
                if (plate.Icon != 0)
                {
                    Frame(renderer, sprites.Load(GradeSprite), plate.Icon, x + TextLeft - IconShift, y - 1);
                    textX = x + IconTextLeft;
                }
                color = WildColor;
                break;
            case PlateStyle.Dead:
                if (plate.Icon != 0)
                {
                    Frame(renderer, sprites.Load(GradeSprite), plate.Icon, x + TextLeft - IconShift, y - 1);
                    textX = x + IconTextLeft;
                }
                color = DeadColor;
                break;
        }
        text.Draw(renderer, plate.Text, textX, y + 1, color, shadow: false);
    }

    /// <summary>
    /// ✅ <c>0x00a11180</c> lines 135–242: draws the tamer's title line (prefix + suffix, green on <c>w_panel</c> 18 px high at
    /// <c>y − 25</c>) and guild line (emblem + cyan name on <c>w_panel</c> 20/24 px high above the title).
    /// </summary>
    private void DrawTamerExtras(IRenderer renderer, SpriteOptions options, int plateX, int plateY, int nameWidth, TamerPlateExtras extras)
    {
        var panel = sprites.Load(Tooltips.PanelSprite);
        int center = plateX + 12 + nameWidth / 2;
        int titleLift = 0;
        if (extras.TitlePrefix.Length > 0 && extras.TitleSuffix.Length > 0)
        {
            var title = $"{extras.TitlePrefix} {extras.TitleSuffix}";
            int titleW = text.Measure(renderer, title).Width;
            int boxX = Math.Max(0, center - (titleW + 4) / 2);
            if (panel.Length > 0)
                options.DrawRegionBlended(renderer, panel[0], boxX, plateY - 0x19, Math.Min(titleW + 4, panel[0].Width), 0x12, PlateAlpha);
            text.Draw(renderer, title, boxX + 2, plateY - 0x14, TamerColor, shadow: false);
            titleLift = 0x12;
        }
        if (extras.GuildName.Length > 0)
        {
            int extra = extras.GuildEmblem != 0 ? 4 : 0;
            int boxH = 0x14 + extra;
            int boxW = extra + 0x1a + text.Measure(renderer, extras.GuildName).Width;
            int boxX = Math.Max(0, center - boxW / 2);
            int boxY = (plateY - Piece) - titleLift - boxH;
            if (panel.Length > 0)
                options.DrawRegionBlended(renderer, panel[0], boxX, boxY, Math.Min(boxW, panel[0].Width), boxH, PlateAlpha);
            var emblemFrames = sprites.Load(extras.GuildEmblem < SecondEmblemSheetStart ? GuildEmblemSprite : GuildEmblem2Sprite);
            int emblemFrame = extras.GuildEmblem < SecondEmblemSheetStart ? extras.GuildEmblem : extras.GuildEmblem - SecondEmblemSheetStart;
            Frame(renderer, emblemFrames, emblemFrame, boxX + 5, boxY + 3);
            text.Draw(renderer, extras.GuildName, boxX + 5 + 0x10 + extra, boxY + (extras.GuildEmblem != 0 ? 7 : 5), GuildColor, shadow: false);
        }
    }

    /// <summary>
    /// ✅ <c>0x00a13e60</c> with one row: frame 0 of <see cref="BarSprite"/> at (x, y), then frame 1 at (x, y + 1) cut to
    /// <c>(int)((w − 1) · pct / 100 + 1)</c> with <c>pct</c> = <c>0x00b31c00</c>(HP, max).
    /// </summary>
    public void DrawBar(IRenderer renderer, LeaderBar bar)
    {
        var frames = sprites.Load(BarSprite);
        if (frames.Length < 2)
            return;
        renderer.Draw(frames[0], bar.X, bar.Y);
        renderer.DrawPart(frames[1], bar.X, bar.Y + 1, 0, Math.Clamp(FillWidth(frames[0].Width, bar.Hp, bar.MaxHp), 0, frames[1].Width));
    }

    /// <summary>
    /// ✅ <c>0x00a13e60</c>, <c>0x00a0fe2d</c> (player: <c>y + 13</c>, 3 bars) &amp; <c>0x00a0ff34</c> (enemy hover: <c>y + 10</c>, 2 bars):
    /// draws 1, 2 (enemy hover: HP + Server Action Gauge), or 3 (player: HP + VP + Local Action Gauge)
    /// stacked 5 px bars of <c>gui\dr2_sub_007_014.spr</c>.
    /// </summary>
    public void DrawBattleBars(IRenderer renderer, int centerX, int footY,
        long hp, long maxHp, long vp, long maxVp, long gauge, long maxGauge, int barCount, int yDrop = BattleBarDrop)
    {
        if (barCount <= 0)
            return;
        var frames = sprites.Load(BarSprite);
        if (frames.Length < 4)
            return;
        int w = frames[0].Width;
        int x = centerX - w / 2;
        int y = footY + yDrop;

        // Row 1: HP (frame 0 bg, frame 1 fill at y + 1)
        renderer.Draw(frames[0], x, y);
        renderer.DrawPart(frames[1], x, y + 1, 0, Math.Clamp(FillWidth(w, hp, maxHp), 0, frames[1].Width));

        if (barCount == 2)
        {
            // Row 2: Action Gauge (frame 0 bg at y + 5, frame 3 fill at y + 6)
            renderer.Draw(frames[0], x, y + BattleBarRowStep);
            renderer.DrawPart(frames[3], x, y + BattleBarRowStep + 1, 0, Math.Clamp(FillWidth(w, gauge, maxGauge), 0, frames[3].Width));
            return;
        }
        if (barCount >= 3)
        {
            // Row 2: VP (frame 0 bg at y + 5, frame 2 fill at y + 6)
            renderer.Draw(frames[0], x, y + BattleBarRowStep);
            renderer.DrawPart(frames[2], x, y + BattleBarRowStep + 1, 0, Math.Clamp(FillWidth(w, vp, maxVp), 0, frames[2].Width));
            // Row 3: Action Gauge (frame 0 bg at y + 10, frame 3 fill at y + 11)
            renderer.Draw(frames[0], x, y + BattleBarRowStep * 2);
            renderer.DrawPart(frames[3], x, y + BattleBarRowStep * 2 + 1, 0, Math.Clamp(FillWidth(w, gauge, maxGauge), 0, frames[3].Width));
        }
    }

    /// <summary>✅ <c>0x00a0d340</c>: draws a digimon's hover name plate (<c>LV%d %s</c>) at screen coordinates.</summary>
    public void DrawDigimonPlate(IRenderer renderer, SpriteOptions options, int species, string name, int level, int stage,
        bool wild, byte grade, int screenX, int screenY, int language, bool dead = false)
    {
        if (DigimonPlate(renderer, species, name, level, stage, wild, grade, screenX, screenY, language, dead) is { } plate)
            DrawPlate(renderer, options, plate);
    }

    /// <summary>
    /// ✅ <c>0x00a0fd4b</c>…<c>0x00a0fddb</c>: <c>[DAT_011584ec]+0x25c</c> (1..7) from the hovered digimon's level minus the leader's.
    /// </summary>
    public static CursorKind AttackCursor(int targetLevel, int leaderLevel) => (targetLevel - leaderLevel) switch
    {
        >= 10 => CursorKind.Attack1,
        >= 7 => CursorKind.Attack2,
        >= 4 => CursorKind.Attack3,
        >= -3 => CursorKind.Attack4,
        >= -6 => CursorKind.Attack5,
        >= -9 => CursorKind.Attack6,
        _ => CursorKind.Attack7,
    };

    /// <summary>
    /// ✅ <c>0x00a0d340</c> (<c>0x00a0fd21</c>): the cursor set when the mouse hovers a digimon (wild or partner) in the field;
    /// <see cref="CursorKind.Normal"/> for tamers, NPCs or empty ground.
    /// </summary>
    public static CursorKind HoverCursor(FieldState state, CharacterDataPacket character)
    {
        var hovered = state.Hovered;
        if (hovered == default)
            return CursorKind.Normal;
        var leader = character.Party[0];
        if (state.Party.Partner is not null && hovered == state.Party.PartnerSerial && !leader.IsEmpty)
            return AttackCursor(leader.Level, leader.Level);
        if (state.Area.Wilds.Find(hovered) is { } wild)
            return leader.IsEmpty ? CursorKind.Attack4 : AttackCursor(wild.Level, leader.Level);
        return CursorKind.Normal;
    }

    /// <summary>✅ <c>0x00a13ebe</c>: <c>(int)((float)(w − 1) · pct / 100 + 1)</c>.</summary>
    public static int FillWidth(int width, long current, long maximum) =>
        (int)((width - 1) * Ui.FieldHud.ExpPercent(current, maximum) / 100f + 1f);

    /// <summary>
    /// ✅ <c>0x00a0d9ef</c> (queue type 3): <c>"[%s]"</c> of the name at (x − 13 − w/2, y − height), with the class icon and green
    /// when the class (<c>+0x1c9</c>, the low byte of the <c>0x02</c>'s) is not 0 (<c>0x00a10b45</c>), plain otherwise.
    /// </summary>
    private EntityPlate TamerPlate(IRenderer renderer, CharacterDataPacket character, int x, int y)
    {
        var label = $"[{character.Name}]";
        int width = text.Measure(renderer, label).Width;
        int height = character.TamerId == TallTamer ? TallTamerHeight : TamerHeight;
        int tamerClass = (byte)character.TamerClass;
        int anchor = x - TamerShift;
        return tamerClass != 0
            ? new EntityPlate(label, anchor - width / 2, y - height, tamerClass, PlateStyle.Tamer)
            : new EntityPlate(label, anchor - width / 2 - PlateShift, y - height, 0, PlateStyle.Plain);
    }

    /// <summary>
    /// ✅ <c>0x00a0f365</c> (queue types 2 and 5): <c>"LV%d %s"</c> of the level and the name, the full one of <c>MonsterRegen</c>
    /// (<c>0x00a0f669</c>), empty with the language above 1; at (x − w/2 − 7, y − height). A wild (type 5) shows its grade and is
    /// yellow; the tamer's digimon (type 2) is plain. ❓ The owner text <c>'%s'의 %s</c> is built and overwritten at once, and the
    /// title effects (<c>+0x940</c>, <c>0x00a09580</c>) wait for the titles.
    /// </summary>
    private EntityPlate? DigimonPlate(IRenderer renderer, int species, string name, int level, int stage, bool wild, byte grade,
        int x, int y, int language, bool dead = false)
    {
        if (language > LastNamedLanguage)
            return null;
        var label = $"LV{level} {regen.FullName(species, name)}";
        int width = text.Measure(renderer, label).Width;
        int top = y - SpeciesTables.NameHeight(species, stage);
        var style = dead ? PlateStyle.Dead : wild ? PlateStyle.Wild : PlateStyle.Plain;
        int icon = wild ? grade : 0;
        return new EntityPlate(label, x - width / 2 - PlateShift, top, icon, style);
    }

    /// <summary>✅ <c>0x00a0db55</c> (queue type 6): <c>"[%s]"</c> of the NPC's name at (x − w/2 − 7, y − 100), 50 px higher for 0x93.</summary>
    private EntityPlate? NpcPlate(IRenderer renderer, NpcEntity npc, int x, int y)
    {
        if (HidesName(npc.NpcId))
            return null;
        var label = $"[{npc.Name}]";
        int width = text.Measure(renderer, label).Width;
        int top = y - NpcHeight - (npc.NpcId == RaisedNpc ? RaisedNpcLift : 0);
        return new EntityPlate(label, x - width / 2 - PlateShift, top, 0, PlateStyle.Plain);
    }

    private static void DrawPiece(IRenderer renderer, SpriteOptions options, ITexture[] frames, int frame, int x, int y, int width)
    {
        if (frame >= frames.Length)
            return;
        var texture = frames[frame];
        options.DrawRegionBlended(renderer, texture, x, y, Math.Min(width, texture.Width), Math.Min(Piece, texture.Height), PlateAlpha);
    }

    private static void Frame(IRenderer renderer, ITexture[] frames, int index, int x, int y)
    {
        if (index >= 0 && index < frames.Length)
            renderer.Draw(frames[index], x, y);
    }
}
