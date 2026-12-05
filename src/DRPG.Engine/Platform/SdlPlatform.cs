using System.Runtime.InteropServices;
using DRPG.Engine.Rendering;
using DRPG.Engine.Rendering.Backends;
using SDL;
using static SDL.SDL3;

namespace DRPG.Engine.Platform;

/// <summary>Input in logical UI coordinates (with optional world coordinates when widescreen is active).</summary>
public abstract record InputEvent;
public sealed record QuitEvent : InputEvent;
public sealed record MouseMoveEvent(int X, int Y, int? WorldX = null, int? WorldY = null, int? NativeX = null, int? NativeY = null) : InputEvent;
public sealed record MouseLeaveEvent : InputEvent;
public sealed record MouseButtonEvent(int X, int Y, bool Down, int? WorldX = null, int? WorldY = null, int? NativeX = null, int? NativeY = null) : InputEvent;
/// <summary>The right button went down or up (only its state is read: <c>WM_RBUTTONDOWN</c>/<c>WM_RBUTTONUP</c>).</summary>
public sealed record RightButtonEvent(bool Down) : InputEvent;
public sealed record MouseWheelEvent(int Delta) : InputEvent;
public sealed record KeyEvent(GameKey Key, bool Ctrl = false, bool Shift = false) : InputEvent;
public sealed record TextEvent(string Text) : InputEvent;

public enum GameKey
{
    Other, Enter, Escape, Tab, Backspace,
    F1, F2, F3,
    A, C, E, Q, R, X, Z, Grave,
    D1, D2, D3, D4, D5, D6,
}

/// <summary>SDL window, renderer and event pump. Nothing else in a game executable calls SDL directly.</summary>
public sealed unsafe class SdlPlatform : IDisplayMode, IDisposable
{
    private readonly SDL_Window* _window;
    private readonly SdlRenderer _renderer;

    public SdlPlatform(string title, bool fullscreen, bool hidden,
        int width = OriginalScreen.Width, int height = OriginalScreen.Height, bool resizable = false,
        UiScaleMode? uiScaleMode = null)
    {
        // Linux: prefer X11 (XWayland under Wayland). Hyprland honours X11 fixed-size hints, like it does for the
        // original game under Wine, but ignores them for native Wayland windows. An SDL_VIDEO_DRIVER environment
        // variable still wins over this hint (offscreen screenshots, users who want Wayland).
        if (OperatingSystem.IsLinux())
            SDL_SetHint("SDL_VIDEO_DRIVER", "x11,wayland");
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
            throw new InvalidOperationException($"SDL_Init: {SDL_GetError()}");
        var flags = SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY;
        if (resizable)
            flags |= SDL_WindowFlags.SDL_WINDOW_RESIZABLE;
        if (hidden)
            flags |= SDL_WindowFlags.SDL_WINDOW_HIDDEN;
        int windowW = resizable ? Math.Max(OriginalScreen.Width, width) : OriginalScreen.Width;
        int windowH = resizable ? Math.Max(OriginalScreen.Height, height) : OriginalScreen.Height;
        _window = SDL_CreateWindow(title, windowW, windowH, flags);
        if (_window == null)
            throw new InvalidOperationException($"SDL_CreateWindow: {SDL_GetError()}");
        SDL_SetWindowMinimumSize(_window, OriginalScreen.Width, OriginalScreen.Height);
        if (!resizable)
            SDL_SetWindowMaximumSize(_window, OriginalScreen.Width, OriginalScreen.Height);
        if (fullscreen)
            SDL_SetWindowFullscreen(_window, true);
        _renderer = new SdlRenderer(_window, widescreen: resizable, uiScaleMode: uiScaleMode);
        SDL_StartTextInput(_window);
        // The game's cursor is a sprite drawn by the engine (CursorView); the system one would sit on top of it.
        if (!hidden)
            SDL_HideCursor();
    }

    public IRenderer Renderer => _renderer;

    /// <summary>The window keeps its fixed 800×600 size; the renderer letterboxes it on a full screen.</summary>
    public void SetFullscreen(bool fullscreen) => SDL_SetWindowFullscreen(_window, fullscreen);

    public static ulong TicksMs => SDL_GetTicks();

    /// <summary>
    /// A modal error box (<c>SDL_ShowSimpleMessageBox</c>), usable before any window exists: the original shows its
    /// start-up errors with <c>MessageBoxA</c>.
    /// </summary>
    public static void ShowError(string title, string text) =>
        SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, title, text, null);

    /// <summary>Waits without spinning; used to hold a scene to its own frame rate.</summary>
    public static void Delay(uint milliseconds) => SDL_Delay(milliseconds);

    public void Poll(List<InputEvent> events)
    {
        events.Clear();
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            switch (e.Type)
            {
                case SDL_EventType.SDL_EVENT_QUIT:
                    events.Add(new QuitEvent());
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                {
                    var (ui, world, native) = _renderer.MapMouse(e.motion.x, e.motion.y);
                    events.Add(new MouseMoveEvent(ui.X, ui.Y, world.X, world.Y, native.X, native.Y));
                }
                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                    events.Add(new MouseLeaveEvent());
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == 1:
                {
                    var (ui, world, native) = _renderer.MapMouse(e.button.x, e.button.y);
                    events.Add(new MouseButtonEvent(ui.X, ui.Y, e.button.down, world.X, world.Y, native.X, native.Y));
                }
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when e.button.button == 3:
                    events.Add(new RightButtonEvent(e.button.down));
                    break;
                case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                    if (e.wheel.y > 0)
                        events.Add(new MouseWheelEvent(1));
                    else if (e.wheel.y < 0)
                        events.Add(new MouseWheelEvent(-1));
                    break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN:
                    bool ctrl = (e.key.mod & SDL_Keymod.SDL_KMOD_CTRL) != 0;
                    bool shift = (e.key.mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0;
                    events.Add(new KeyEvent(e.key.key switch
                    {
                        SDL_Keycode.SDLK_RETURN or SDL_Keycode.SDLK_KP_ENTER => GameKey.Enter,
                        SDL_Keycode.SDLK_ESCAPE => GameKey.Escape,
                        SDL_Keycode.SDLK_TAB => GameKey.Tab,
                        SDL_Keycode.SDLK_BACKSPACE => GameKey.Backspace,
                        SDL_Keycode.SDLK_F1 => GameKey.F1,
                        SDL_Keycode.SDLK_F2 => GameKey.F2,
                        SDL_Keycode.SDLK_F3 => GameKey.F3,
                        SDL_Keycode.SDLK_A => GameKey.A,
                        SDL_Keycode.SDLK_C => GameKey.C,
                        SDL_Keycode.SDLK_E => GameKey.E,
                        SDL_Keycode.SDLK_Q => GameKey.Q,
                        SDL_Keycode.SDLK_R => GameKey.R,
                        SDL_Keycode.SDLK_X => GameKey.X,
                        SDL_Keycode.SDLK_Z => GameKey.Z,
                        SDL_Keycode.SDLK_GRAVE => GameKey.Grave,
                        SDL_Keycode.SDLK_1 => GameKey.D1,
                        SDL_Keycode.SDLK_2 => GameKey.D2,
                        SDL_Keycode.SDLK_3 => GameKey.D3,
                        SDL_Keycode.SDLK_4 => GameKey.D4,
                        SDL_Keycode.SDLK_5 => GameKey.D5,
                        SDL_Keycode.SDLK_6 => GameKey.D6,
                        _ => GameKey.Other,
                    }, ctrl, shift));
                    break;
                case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                    events.Add(new TextEvent(Marshal.PtrToStringUTF8((IntPtr)e.text.text) ?? ""));
                    break;
            }
        }
    }

    public void Dispose()
    {
        _renderer.Dispose();
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }
}
