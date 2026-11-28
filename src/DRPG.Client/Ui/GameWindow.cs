using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;

namespace DRPG.Client.Ui;

/// <summary>
/// A window of the field (✅ base class ctor <c>0x00b613f0</c>, docs/cliente/janelas.md): an id (<c>+0x64</c>), visible (<c>+8</c>), the
/// corner (<c>+0x20</c>, <c>+0x24</c>) and the size (<c>+0x28</c>, <c>+0x2c</c>) in the original 800×600 screen. The vtable methods the
/// manager calls: open (<c>+0x18</c>), close (<c>+0x1c</c>), the frame that draws and reads the mouse (<c>+0x28</c>) and the key of the
/// second vtable (<c>+4</c>).
/// </summary>
public abstract class GameWindow(int id)
{
    /// <summary>✅ <c>+0x64</c>: the number the manager finds the window by (<c>0x00b99f70</c>).</summary>
    public int Id { get; } = id;

    /// <summary>✅ <c>+8</c>.</summary>
    public bool Visible { get; private set; }

    public int X { get; protected set; }
    public int Y { get; protected set; }
    public int Width { get; protected set; }
    public int Height { get; protected set; }

    /// <summary>✅ <c>+9</c> (<c>0x00b6273b</c>): true when dragging the window's background moves it across the screen.</summary>
    public virtual bool Movable => false;

    /// <summary>Anchor group translating this window's 800×600 coordinates into the logical UI area.</summary>
    public virtual UiGroup Group => UiGroup.Center;

    private bool _dragging;
    private int _dragLastX, _dragLastY;

    internal bool Dragging => _dragging;

    /// <summary>✅ <c>0x00b62700</c> (vtable <c>+8</c>): starts a drag on left-button press over the window background.</summary>
    internal void BeginDrag(int mouseX, int mouseY)
    {
        if (!Movable)
            return;
        _dragging = true;
        (_dragLastX, _dragLastY) = (mouseX, mouseY);
    }

    /// <summary>✅ <c>0x00b641b0</c> lines 10–11: clears <c>+0xc</c> when the mouse button is not down.</summary>
    internal void EndDrag() => _dragging = false;

    /// <summary>
    /// ✅ <c>0x00b62710</c> (vtable <c>+0</c>): moves the window by the mouse delta, clamped to <c>0..800 − Width</c> and
    /// <c>0..600 − Height</c>, and calls <see cref="OnMoved"/> (vtable <c>+0x24</c>) to reposition its controls.
    /// </summary>
    internal void DragTo(int mouseX, int mouseY) => DragTo(mouseX, mouseY, PresentationLayout.Original);

    internal void DragTo(int mouseX, int mouseY, PresentationLayout layout)
    {
        if (!_dragging || !Movable)
            return;
        int dx = mouseX - _dragLastX, dy = mouseY - _dragLastY;
        (_dragLastX, _dragLastY) = (mouseX, mouseY);
        if (dx == 0 && dy == 0)
            return;
        var (groupX, groupY) = Group.Offset(layout);
        int minX = -groupX, maxX = Math.Max(minX, layout.LogicalUiWidth - groupX - Width);
        int minY = -groupY, maxY = Math.Max(minY, layout.LogicalUiHeight - groupY - Height);
        X = Math.Clamp(X + dx, minX, maxX);
        Y = Math.Clamp(Y + dy, minY, maxY);
        OnMoved();
    }

    /// <summary>✅ vtable <c>+0x18</c>: the base (<c>0x00b63b10</c>) sets <c>+8</c>; each window then places and loads what it draws.</summary>
    public void Open()
    {
        Visible = true;
        OnOpen();
    }

    /// <summary>✅ vtable <c>+0x1c</c>: the base (<c>0x00b62190</c>) clears <c>+8</c>; a window may reset its own state too.</summary>
    public void Close()
    {
        Visible = false;
        _dragging = false;
        OnClose();
    }

    protected virtual void OnOpen()
    {
    }

    protected virtual void OnClose()
    {
    }

    /// <summary>✅ vtable <c>+0x24</c> (e.g. <c>0x00b18a30</c> on Options): repositions child controls after a drag.</summary>
    protected virtual void OnMoved()
    {
    }

    /// <summary>✅ vtable <c>+0x28</c>, through <c>0x00b641b0</c> only while visible: draws the window and reads its buttons.</summary>
    public abstract void Frame(IRenderer renderer, MouseState mouse, ulong nowMs);

    /// <summary>✅ the second vtable's <c>+4</c>: a key sent to the window (<c>0x00b93030</c> sends Escape).</summary>
    public virtual void Key(GameKey key)
    {
    }

    /// <summary>✅ <c>0x00b626b0</c>: the mouse is inside the window's rectangle.</summary>
    public virtual bool Contains(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}
