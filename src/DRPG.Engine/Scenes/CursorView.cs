using DRPG.Engine.Assets;
using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;

namespace DRPG.Engine.Scenes;

/// <summary>Cursor appearance on the field (✅ v322 <c>0x00b3e3d0</c>, <c>0x00b3ebf0</c>; <c>[DAT_011584ec]+0x25c</c>).</summary>
public enum CursorKind
{
    /// <summary>Default arrow (<c>Interface\cursor_normal.spr</c> / <c>cursor_click.spr</c>).</summary>
    Normal = 0,

    /// <summary>✅ <c>0x00a0fd60</c> / <c>0x00b3e3d0</c> case 1: target level − leader level ≥ 10 (<c>cursor_select.spr</c> frames 0..1).</summary>
    Attack1 = 1,

    /// <summary>✅ <c>0x00a0fd74</c> / <c>0x00b3e3d0</c> case 2: target level − leader level in 7..9 (<c>cursor_select.spr</c> frames 2..3).</summary>
    Attack2 = 2,

    /// <summary>✅ <c>0x00a0fd88</c> / <c>0x00b3e3d0</c> case 3: target level − leader level in 4..6 (<c>cursor_select.spr</c> frames 4..5).</summary>
    Attack3 = 3,

    /// <summary>✅ <c>0x00a0fddb</c> / <c>0x00b3e3d0</c> case 4: target level − leader level in −3..3 (<c>cursor_select.spr</c> frames 6..7).</summary>
    Attack4 = 4,

    /// <summary>✅ <c>0x00a0fda6</c> / <c>0x00b3e3d0</c> case 5: target level − leader level in −6..−4 (<c>cursor_select.spr</c> frames 8..9).</summary>
    Attack5 = 5,

    /// <summary>✅ <c>0x00a0fdba</c> / <c>0x00b3e3d0</c> case 6: target level − leader level in −9..−7 (<c>cursor_select.spr</c> frames 10..11).</summary>
    Attack6 = 6,

    /// <summary>✅ <c>0x00a0fdcf</c> / <c>0x00b3e3d0</c> case 7: target level − leader level ≤ −10 (<c>cursor_select.spr</c> frames 12..13).</summary>
    Attack7 = 7,

    /// <summary>✅ <c>0x00b4e550</c> + <c>0x00b3e3d0</c> case 10: hovering a portal cell (<c>1 &lt;= type &lt;= 8999</c>), <c>Interface\cursor_door.spr</c>.</summary>
    Portal = 10,

    /// <summary>✅ <c>0x00b4e550</c> line 755 + <c>0x00b3e3d0</c> case 0xb: hovering an enemy in Capture mode, <c>Interface\cursor_capture.spr</c> (centered, additive).</summary>
    Capture = 11,
}

/// <summary>
/// The game's mouse cursor, drawn as a sprite like the original (v322 <c>0x00b3ebf0</c> loads
/// <c>Interface\cursor_*.spr</c>): the purple arrow with the spinning digivice (<c>cursor_normal</c>, 8 frames,
/// 36×36), <c>cursor_click</c> while the button is held, <c>cursor_select</c> over digimon (cases 1..7), and
/// <c>cursor_door</c> over portal cells (case 10). The tip of the arrow, the hot spot, is pixel (0, 0).
/// </summary>
public sealed class CursorView(SpriteStore sprites)
{
    private const ulong NormalFrameMs = 100;

    /// <summary>✅ <c>0x00b3e3d0</c> cases 1..7: <c>cursor_select</c> toggles every 6 frames at 30 FPS (200 ms).</summary>
    private const ulong AttackFrameMs = 200;

    /// <summary>✅ <c>0x00b3e3d0</c> case 10: <c>cursor_door</c> advances every 8 frames at 30 FPS (~267 ms).</summary>
    private const ulong DoorFrameMs = 267;

    /// <summary>✅ <c>0x00b3e3d0</c> case 0xb: <c>cursor_capture</c> advances every 4 frames at 30 FPS (~133 ms).</summary>
    private const ulong CaptureFrameMs = 133;

    private readonly ITexture[] _normal = sprites.Load("interface\\cursor_normal.spr");
    private readonly ITexture _click = sprites.Load("interface\\cursor_click.spr")[0];
    private ITexture[]? _select;                                // loaded on first use: the launcher never shows it
    private ITexture[]? _door;                                  // loaded on first use: the launcher never shows it
    private ITexture[]? _capture;                               // loaded on first use: battle capture mode only
    private int _x = -1, _y = -1;
    private bool _down;

    public void Handle(InputEvent e)
    {
        switch (e)
        {
            case MouseMoveEvent m:
                (_x, _y) = (m.NativeX ?? m.X, m.NativeY ?? m.Y);
                break;
            case MouseButtonEvent b:
                (_x, _y, _down) = (b.NativeX ?? b.X, b.NativeY ?? b.Y, b.Down);
                break;
            case MouseLeaveEvent:
                (_x, _y) = (-1, -1);
                break;
        }
    }

    /// <summary>Last thing drawn in a frame, so it stays on top at native 1× scale. Nothing while outside the presentation area.</summary>
    public void Draw(IRenderer r, ulong nowMs, CursorKind kind = CursorKind.Normal)
    {
        var presentation = r.Presentation;
        if (_x < 0 || _y < 0 || _x >= presentation.AreaWidth || _y >= presentation.AreaHeight)
            return;
        ITexture texture;
        bool additive = false;
        int drawX = _x, drawY = _y;
        if (kind == CursorKind.Capture && (_capture ??= sprites.Load("interface\\cursor_capture.spr")) is { Length: > 0 } capture)
        {
            texture = capture[(int)(nowMs / CaptureFrameMs % (ulong)capture.Length)];
            drawX = _x - texture.Width / 2;
            drawY = _y - texture.Height / 2;
            additive = true;
        }
        else if (kind == CursorKind.Portal && (_door ??= sprites.Load("interface\\cursor_door.spr")) is { Length: > 0 } door)
        {
            texture = door[(int)(nowMs / DoorFrameMs % (ulong)door.Length)];
        }
        else if (kind is >= CursorKind.Attack1 and <= CursorKind.Attack7
            && (_select ??= sprites.Load("interface\\cursor_select.spr")) is { Length: > 0 } select)
        {
            int frame = ((int)kind - 1) * 2 + (int)(nowMs / AttackFrameMs % 2);
            texture = select[frame < select.Length ? frame : 0];
        }
        else
        {
            texture = _down ? _click : _normal[(int)(nowMs / NormalFrameMs % (ulong)_normal.Length)];
        }
        r.BeginNative();
        if (additive)
            r.DrawAdditive(texture, drawX, drawY);
        else
            r.Draw(texture, drawX, drawY);
        r.BeginUi();
    }
}
