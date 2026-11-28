using DRPG.Client.Data;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Features.Field;

/// <summary>
/// Draws <see cref="FieldState"/> (✅ <c>0x00b4b550</c>): the camera on the tamer, the ground and the ground portals, then the
/// y-sorted queue with the map objects, the wilds, the partner, the tamer and the NPCs, then the overlay portals and the warp
/// effect. It changes nothing in the state; the portal swirls are its own animation.
/// </summary>
public sealed class FieldView(IFieldSprites sprites, SpriteOptions options)
{
    /// <summary>✅ <c>0x00a159a0</c> (<c>+0x1ff4</c>) + <c>0x00a121f0</c> case 4: ring under a clicked wild digimon, alpha 16/32.</summary>
    public const string TargetRingSprite = "Effect\\effect_turn.spr";
    private const int TargetRingAlpha = 0x10;

    private readonly FieldPortals _portals = new(sprites);
    private readonly EffectFrames _targetRing = new(sprites, TargetRingSprite);
    private readonly EntityDrawer _drawer = new(options, mapId: 0);
    private readonly List<DrawItem> _queue = [];

    /// <summary>✅ <c>0x00a121f0</c>: one logic step of the portal swirls.</summary>
    public void Step() => _portals.Step();

    /// <summary>The cell under the viewport point (<paramref name="screenX"/>, <paramref name="screenY"/>), or null outside the map.</summary>
    public static Cell? CellAt(FieldMap map, FieldState state, int screenX, int screenY) =>
        CellAt(map, state, screenX, screenY, Viewport.Original);

    public static Cell? CellAt(FieldMap map, FieldState state, int screenX, int screenY, Viewport viewport)
    {
        var tamer = state.Party.Tamer;
        var (cameraX, cameraY) = map.Camera(tamer.WorldX, tamer.WorldY, viewport);
        int worldX = screenX + cameraX, worldY = screenY + cameraY;
        if (worldX < 0 || worldY < 0)
            return null;
        var cell = Cell.AtPixel(worldX, worldY);
        return state.Area.Contains(cell) ? cell : null;
    }

    /// <summary>✅ <c>0x00b4e550</c> lines 604-606: true when <paramref name="cell"/> shows the door cursor.</summary>
    public static bool IsPortal(FieldState state, Cell cell) => FieldPortals.IsPortalCursorType(state.Area.Map[cell.X, cell.Y].Type);

    public void Draw(IRenderer renderer, FieldMap map, FieldState state, SpriteOptions options)
    {
        int mapId = state.Area.MapId;
        var viewport = renderer.WorldViewport;
        var tamer = state.Party.Tamer;
        var (cameraX, cameraY) = map.Camera(tamer.WorldX, tamer.WorldY, viewport);
        map.DrawGround(renderer, cameraX, cameraY);
        _portals.DrawGround(renderer, map, cameraX, cameraY, options);
        DrawTargetRing(renderer, state, cameraX, cameraY, options);

        _drawer.Begin(options, mapId);
        _queue.Clear();
        map.QueueObjects(_queue, cameraX, cameraY, SpriteEffects.ObjectLookOf(mapId, options), viewport);
        state.Area.Wilds.QueueDraw(_queue, cameraX, cameraY, _drawer);
        state.Party.QueueDraw(_queue, cameraX, cameraY, _drawer);
        state.Area.Npcs.QueueDraw(_queue, cameraX, cameraY, _drawer);
        FieldMap.Sort(_queue);
        FieldMap.DrawQueue(renderer, _queue);

        _portals.DrawOverlay(renderer, map, cameraX, cameraY, options);
        state.Warp.Draw(renderer, tamer.WorldX - cameraX, tamer.WorldY - cameraY, options);
    }

    /// <summary>✅ <c>0x00ad4a50</c> line 41 → <c>0x00a121f0</c> case 4: <c>effect_turn.spr</c> frame 0 centred on the targeted wild.</summary>
    private void DrawTargetRing(IRenderer renderer, FieldState state, int cameraX, int cameraY, SpriteOptions options)
    {
        if (state.TargetWild == default || state.Area.Wilds.Find(state.TargetWild) is not { } target)
            return;
        if (_targetRing.Frame(0) is not { } ring)
            return;
        options.DrawBlended(renderer, ring,
            target.Entity.WorldX - cameraX - ring.Width / 2,
            target.Entity.WorldY - cameraY - ring.Height / 2,
            TargetRingAlpha);
    }
}
