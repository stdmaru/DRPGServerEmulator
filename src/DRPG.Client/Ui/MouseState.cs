using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Ui;

/// <summary>
/// The mouse as the scenes read it (✅ v322 <c>DAT_0135a1e4</c>): where it is, whether the button is down, and what
/// happened since the last frame. The events arrive between frames; the scene calls <see cref="EndFrame"/> when it is done.
/// ❓ The original gets the double click from Windows (500 ms, a few pixels); the same numbers are used here.
/// </summary>
public sealed class MouseState
{
    /// <summary>Windows default double click time.</summary>
    public const ulong DoubleClickMs = 500;

    /// <summary>Windows default: both clicks inside a box of this many pixels around the first.</summary>
    public const int DoubleClickRadius = 2;

    private readonly MouseState? _root;
    private object? _hot;
    private bool _rightDown;
    private ulong? _lastPressMs;
    private int _lastPressX, _lastPressY;

    public MouseState()
    {
    }

    private MouseState(MouseState root, int x, int y)
    {
        _root = root;
        X = x;
        Y = y;
        WorldX = root.WorldX;
        WorldY = root.WorldY;
        Down = root.Down;
        Pressed = root.Pressed;
        Released = root.Released;
        DoubleClicked = root.DoubleClicked;
        RightPressed = root.RightPressed;
    }

    public int X { get; private set; } = -1;
    public int Y { get; private set; } = -1;

    /// <summary>Mouse position in the world <see cref="Viewport"/> (equal to <see cref="X"/>/<see cref="Y"/> in 800×600).</summary>
    public int WorldX { get; private set; } = -1;
    public int WorldY { get; private set; } = -1;

    public bool Down { get; private set; }

    /// <summary>
    /// ✅ <c>cursor+0x251</c>: the right button is held (set by <c>WM_RBUTTONDOWN</c>, <c>0x00aa3c70</c> case 0x204; cleared by its release,
    /// <c>LAB_00aa418b</c>). A held item goes back to its slot while it is down (<c>0x00b128c0</c>).
    /// </summary>
    public bool RightDown => _root?.RightDown ?? _rightDown;

    /// <summary>✅ <c>cursor+0x251 = 0</c>: the press is used (<c>0x00b128c0</c>); the next one needs a new right press.</summary>
    public void UseRight()
    {
        if (_root is not null)
            _root.UseRight();
        else
            _rightDown = false;
    }

    /// <summary>✅ The right button went down since the last frame (<c>WM_RBUTTONDOWN</c> → the hot control's <c>0x009b7460(1)</c>).</summary>
    public bool RightPressed { get; private set; }

    /// <summary>The button went down since the last frame.</summary>
    public bool Pressed { get; private set; }

    /// <summary>The button went up since the last frame.</summary>
    public bool Released { get; private set; }

    /// <summary>The press of this frame was the second of a double click.</summary>
    public bool DoubleClicked { get; private set; }

    /// <summary>
    /// ✅ <c>DAT_0135a1e4+4</c>: the control the mouse is over, the last one a <see cref="Button.Update"/> saw under it this frame
    /// (<c>0x00a17880</c>). The field frame clears it first (<c>0x00b4e550</c>); here <see cref="EndFrame"/> does.
    /// Shared across group projections from <see cref="For"/>.
    /// </summary>
    public object? Hot
    {
        get => _root is not null ? _root.Hot : _hot;
        set
        {
            if (_root is not null)
                _root.Hot = value;
            else
                _hot = value;
        }
    }

    /// <summary>
    /// Projects this mouse into the original 800×600 space of <paramref name="group"/>, sharing <see cref="Hot"/>.
    /// Returns <c>this</c> without allocating when the group has no offset (e.g. 800×600 or <see cref="Anchor.TopLeft"/>).
    /// </summary>
    public MouseState For(UiGroup group, PresentationLayout layout)
    {
        var (dx, dy) = group.Offset(layout);
        if (dx == 0 && dy == 0)
            return this;
        return new MouseState(_root ?? this, X - dx, Y - dy);
    }

    /// <summary>
    /// Temporarily shifts <see cref="X"/> and <see cref="Y"/> into <paramref name="group"/>'s original 800×600 space,
    /// restoring the logical UI coordinates when disposed.
    /// </summary>
    public GroupScope Enter(UiGroup group, PresentationLayout layout)
    {
        var (dx, dy) = group.Offset(layout);
        if (dx == 0 && dy == 0)
            return default;
        X -= dx;
        Y -= dy;
        return new GroupScope(this, dx, dy);
    }

    public readonly struct GroupScope(MouseState mouse, int dx, int dy) : IDisposable
    {
        public void Dispose()
        {
            if (mouse is null)
                return;
            mouse.X += dx;
            mouse.Y += dy;
        }
    }

    public void Handle(InputEvent input, ulong nowMs)
    {
        switch (input)
        {
            case MouseMoveEvent move:
                (X, Y) = (move.X, move.Y);
                (WorldX, WorldY) = (move.WorldX ?? move.X, move.WorldY ?? move.Y);
                break;
            case MouseLeaveEvent:
                (X, Y) = (-1, -1);
                (WorldX, WorldY) = (-1, -1);
                Down = false;
                _rightDown = false;
                break;
            case MouseButtonEvent { Down: true } press:
                (X, Y) = (press.X, press.Y);
                (WorldX, WorldY) = (press.WorldX ?? press.X, press.WorldY ?? press.Y);
                Down = true;
                Pressed = true;
                DoubleClicked = _lastPressMs is { } last && nowMs - last <= DoubleClickMs
                    && Math.Abs(press.X - _lastPressX) <= DoubleClickRadius && Math.Abs(press.Y - _lastPressY) <= DoubleClickRadius;
                // a third press starts again instead of chaining double clicks
                _lastPressMs = DoubleClicked ? null : nowMs;
                (_lastPressX, _lastPressY) = (press.X, press.Y);
                break;
            case MouseButtonEvent release:
                (X, Y) = (release.X, release.Y);
                (WorldX, WorldY) = (release.WorldX ?? release.X, release.WorldY ?? release.Y);
                Down = false;
                Released = true;
                break;
            case RightButtonEvent right:
                _rightDown = right.Down;
                RightPressed |= right.Down;
                break;
        }
    }

    public void EndFrame()
    {
        Pressed = false;
        Released = false;
        RightPressed = false;
        DoubleClicked = false;
        Hot = null;
    }
}
