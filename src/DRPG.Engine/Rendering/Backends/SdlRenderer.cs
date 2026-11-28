using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

namespace DRPG.Engine.Rendering.Backends;

/// <summary>
/// <see cref="IRenderer"/> on the SDL3 2D renderer, asking for its <c>gpu</c> driver (SDL_GPU: Vulkan, D3D12, Metal)
/// and falling back to whatever SDL picks. The launcher only blits a few dozen sprites, so the 2D renderer and its
/// bundled shaders are enough; the game client gets a direct SDL_GPU backend behind the same interface.
/// The only file that touches SDL rendering calls (docs/arquitetura/cliente.md).
/// </summary>
public sealed unsafe class SdlRenderer : IRenderer
{
    private enum RenderPass { Ui, World }

    private readonly SDL_Renderer* _renderer;
    private readonly bool _widescreen;
    private readonly UiScaleMode _uiScaleMode;

    // Layout of the frame inside the window, recomputed every frame from the real output size.
    private FrameLayout _layout = new(1, 0, 0);
    private PresentationLayout _presentation = PresentationLayout.Original;
    private RenderPass _pass = RenderPass.Ui;
    private UiGroup _uiGroup = UiGroup.TopLeft;
    private int _outputWidth = IRenderer.FrameWidth, _outputHeight = IRenderer.FrameHeight;

    public SdlRenderer(SDL_Window* window, string? preferredDriver = "gpu", bool widescreen = false, UiScaleMode? uiScaleMode = null)
    {
        _widescreen = widescreen;
        _uiScaleMode = uiScaleMode ?? UiScaleMode.Auto;
        _renderer = preferredDriver is null ? null : SDL_CreateRenderer(window, preferredDriver);
        if (_renderer == null)
            _renderer = SDL_CreateRenderer(window, (string?)null);
        if (_renderer == null)
            throw new InvalidOperationException($"SDL_CreateRenderer: {SDL_GetError()}");
        BackendName = SDL_GetRendererName(_renderer) ?? "?";
        SDL_SetRenderVSync(_renderer, 1);
        // FixedScreen is done here, not with SDL's logical presentation: tiling compositors (Hyprland) resize the
        // window anyway, so every frame reads the real output size and lays the frame out itself (see BeginFrame).
    }

    public string BackendName { get; }

    public PresentationLayout Presentation => _widescreen ? _presentation : PresentationLayout.Original;

    public double CurrentScale => !_widescreen ? _layout.Scale : (_pass == RenderPass.World ? _presentation.WorldScale : _presentation.UiScale);

    public void BeginWorld() => _pass = RenderPass.World;

    public void BeginUi() => BeginUi(UiGroup.TopLeft);

    public void BeginUi(UiGroup group)
    {
        _pass = RenderPass.Ui;
        _uiGroup = group;
    }

    public ITexture CreateTexture(int width, int height, ReadOnlySpan<uint> pixels) =>
        CreateScaledTexture(width, height, width, height, pixels, linearFilter: false);

    public ITexture CreateScaledTexture(int logicalWidth, int logicalHeight, int pixelWidth, int pixelHeight,
        ReadOnlySpan<uint> pixels, bool linearFilter = true)
    {
        if (pixels.Length < pixelWidth * pixelHeight)
            throw new ArgumentException("not enough pixels", nameof(pixels));
        var texture = SDL_CreateTexture(_renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_STATIC, Math.Max(pixelWidth, 1), Math.Max(pixelHeight, 1));
        if (texture == null)
            throw new InvalidOperationException($"SDL_CreateTexture: {SDL_GetError()}");
        var scaleMode = linearFilter ? SDL_ScaleMode.SDL_SCALEMODE_LINEAR : SDL_ScaleMode.SDL_SCALEMODE_NEAREST;
        SDL_SetTextureBlendMode(texture, SDL_BlendMode.SDL_BLENDMODE_BLEND);
        SDL_SetTextureScaleMode(texture, scaleMode);
        if (pixelWidth > 0 && pixelHeight > 0)
            fixed (uint* p = pixels)
                SDL_UpdateTexture(texture, null, (IntPtr)p, pixelWidth * 4);
        return new Texture(texture, logicalWidth, logicalHeight, pixelWidth, pixelHeight, linearFilter);
    }

    /// <summary>
    /// Reads the output size and recomputes the frame/presentation layout for this frame.
    /// </summary>
    public void BeginFrame()
    {
        int width, height;
        if (SDL_GetCurrentRenderOutputSize(_renderer, &width, &height))
        {
            _outputWidth = width;
            _outputHeight = height;
            _layout = FrameLayout.For(width, height);
            if (_widescreen)
                _presentation = PresentationLayout.For(width, height, worldScale: 1, _uiScaleMode);
        }
        _pass = RenderPass.Ui;
        _uiGroup = UiGroup.TopLeft;
        // Clear the entire output (including the black bars) before clipping drawing to the active viewport.
        SDL_SetRenderClipRect(_renderer, null);
        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
        SDL_RenderClear(_renderer);

        var (clipX, clipY, clipW, clipH) = _widescreen
            ? _presentation.AreaClipRect()
            : _layout.ClipRect(_outputWidth, _outputHeight);
        var clip = new SDL_Rect { x = clipX, y = clipY, w = clipW, h = clipH };
        SDL_SetRenderClipRect(_renderer, &clip);
    }

    private SDL_FRect DestinationRect(int x, int y, int width, int height)
    {
        if (!_widescreen)
        {
            return new SDL_FRect
            {
                x = _layout.OffsetX + x * _layout.Scale,
                y = _layout.OffsetY + y * _layout.Scale,
                w = width * _layout.Scale,
                h = height * _layout.Scale,
            };
        }
        if (_pass == RenderPass.World)
        {
            return new SDL_FRect
            {
                x = _presentation.AreaX + x * _presentation.WorldScale,
                y = _presentation.AreaY + y * _presentation.WorldScale,
                w = width * _presentation.WorldScale,
                h = height * _presentation.WorldScale,
            };
        }
        var (dx, dy) = _uiGroup.Offset(_presentation);
        var (rx, ry, rw, rh) = _presentation.ToPhysicalUiRect(x + dx, y + dy, width, height);
        return new SDL_FRect { x = rx, y = ry, w = rw, h = rh };
    }

    private void SyncFilter(Texture t)
    {
        // World sprites are always nearest (integer scale). HD/scaled UI textures are always linear.
        // 1× UI textures switch to linear only under fractional UI scales, staying nearest at integer scales.
        bool wantLinear = t.IsHighDensity || (_widescreen && _pass == RenderPass.Ui
            && Math.Abs(_presentation.UiScale - Math.Round(_presentation.UiScale)) > 0.001);
        if (t.LinearFilter == wantLinear)
            return;
        t.LinearFilter = wantLinear;
        SDL_SetTextureScaleMode(t.Handle, wantLinear ? SDL_ScaleMode.SDL_SCALEMODE_LINEAR : SDL_ScaleMode.SDL_SCALEMODE_NEAREST);
    }

    public void Draw(ITexture texture, int x, int y)
    {
        var t = (Texture)texture;
        if (t.Width == 0 || t.Height == 0)
            return;
        SyncFilter(t);
        var dst = DestinationRect(x, y, t.Width, t.Height);
        SDL_RenderTexture(_renderer, t.Handle, null, &dst);
    }

    public void DrawPart(ITexture texture, int x, int y, int sourceX, int width) =>
        DrawRegion(texture, x, y, sourceX, 0, width, texture.Height);

    public void DrawRegion(ITexture texture, int x, int y, int sourceX, int sourceY, int width, int height)
    {
        var t = (Texture)texture;
        sourceX = Math.Clamp(sourceX, 0, t.Width);
        sourceY = Math.Clamp(sourceY, 0, t.Height);
        width = Math.Clamp(width, 0, t.Width - sourceX);
        height = Math.Clamp(height, 0, t.Height - sourceY);
        if (width == 0 || height == 0)
            return;
        SyncFilter(t);
        float scaleX = (float)t.PixelWidth / t.Width;
        float scaleY = (float)t.PixelHeight / t.Height;
        var src = new SDL_FRect { x = sourceX * scaleX, y = sourceY * scaleY, w = width * scaleX, h = height * scaleY };
        var dst = DestinationRect(x, y, width, height);
        SDL_RenderTexture(_renderer, t.Handle, &src, &dst);
    }

    /// <summary>The texture's alpha modulation with the normal blend mode is exactly the original's <c>a/32</c> mix (8-bit steps).</summary>
    public void DrawRegionBlended(ITexture texture, int x, int y, int sourceX, int sourceY, int width, int height, int alpha)
    {
        alpha = Math.Clamp(alpha, 0, IRenderer.OpaqueAlpha);
        if (alpha == 0)
            return;
        var t = (Texture)texture;
        SDL_SetTextureAlphaMod(t.Handle, (byte)((alpha * 255 + IRenderer.OpaqueAlpha / 2) / IRenderer.OpaqueAlpha));
        DrawRegion(texture, x, y, sourceX, sourceY, width, height);
        SDL_SetTextureAlphaMod(t.Handle, 255);
    }

    /// <summary>Black at half alpha over the frame: <c>dst · (1 − 128/255)</c>, the original's <c>dst >> 1</c> to one step.</summary>
    public void DrawHalved(ITexture texture, int x, int y)
    {
        var t = (Texture)texture;
        SDL_SetTextureColorMod(t.Handle, 0, 0, 0);
        SDL_SetTextureAlphaMod(t.Handle, 128);
        Draw(texture, x, y);
        SDL_SetTextureAlphaMod(t.Handle, 255);
        SDL_SetTextureColorMod(t.Handle, 255, 255, 255);
    }

    /// <summary>✅ v322 mode 5 (<c>0x00876a30</c>): additive RGB (<c>min(dst + src, 255)</c>) for portals and glow effects.</summary>
    public void DrawAdditive(ITexture texture, int x, int y)
    {
        var t = (Texture)texture;
        SDL_SetTextureBlendMode(t.Handle, SDL_BlendMode.SDL_BLENDMODE_ADD);
        Draw(texture, x, y);
        SDL_SetTextureBlendMode(t.Handle, SDL_BlendMode.SDL_BLENDMODE_BLEND);
    }

    public void Darken(int amount)
    {
        amount = Math.Clamp(amount, 0, 255);
        if (amount == 0)
            return;
        // result = destination − source on the colour channels; the alpha of the frame is left alone
        var subtract = SDL_ComposeCustomBlendMode(
            SDL_BlendFactor.SDL_BLENDFACTOR_ONE, SDL_BlendFactor.SDL_BLENDFACTOR_ONE, SDL_BlendOperation.SDL_BLENDOPERATION_REV_SUBTRACT,
            SDL_BlendFactor.SDL_BLENDFACTOR_ZERO, SDL_BlendFactor.SDL_BLENDFACTOR_ONE, SDL_BlendOperation.SDL_BLENDOPERATION_ADD);
        SDL_SetRenderDrawBlendMode(_renderer, subtract);
        SDL_SetRenderDrawColor(_renderer, (byte)amount, (byte)amount, (byte)amount, 255);
        var area = _widescreen
            ? new SDL_FRect { x = _presentation.AreaX, y = _presentation.AreaY, w = _presentation.AreaWidth, h = _presentation.AreaHeight }
            : new SDL_FRect
            {
                x = _layout.OffsetX,
                y = _layout.OffsetY,
                w = IRenderer.FrameWidth * _layout.Scale,
                h = IRenderer.FrameHeight * _layout.Scale,
            };
        SDL_RenderFillRect(_renderer, &area);
        SDL_SetRenderDrawBlendMode(_renderer, SDL_BlendMode.SDL_BLENDMODE_NONE);
    }

    public void EndFrame() => SDL_RenderPresent(_renderer);

    public uint[] Capture()
    {
        var area = _widescreen
            ? new SDL_Rect { x = _presentation.AreaX, y = _presentation.AreaY, w = _presentation.AreaWidth, h = _presentation.AreaHeight }
            : new SDL_Rect { x = _layout.OffsetX, y = _layout.OffsetY, w = IRenderer.FrameWidth * _layout.Scale, h = IRenderer.FrameHeight * _layout.Scale };
        int outWidth = _widescreen ? _presentation.AreaWidth : IRenderer.FrameWidth;
        int outHeight = _widescreen ? _presentation.AreaHeight : IRenderer.FrameHeight;
        int sampleStep = _widescreen ? 1 : _layout.Scale;
        var surface = SDL_RenderReadPixels(_renderer, &area);
        if (surface == null)
            throw new InvalidOperationException($"SDL_RenderReadPixels: {SDL_GetError()}");
        try
        {
            var rgba = SDL_ConvertSurface(surface, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);
            if (rgba == null)
                throw new InvalidOperationException($"SDL_ConvertSurface: {SDL_GetError()}");
            try
            {
                var pixels = new uint[outWidth * outHeight];
                for (int y = 0; y < outHeight && y * sampleStep < rgba->h; y++)
                {
                    var row = new ReadOnlySpan<uint>((byte*)rgba->pixels + y * sampleStep * rgba->pitch, rgba->w);
                    for (int x = 0; x < outWidth && x * sampleStep < rgba->w; x++)
                        pixels[y * outWidth + x] = row[x * sampleStep];
                }
                return pixels;
            }
            finally
            {
                SDL_DestroySurface(rgba);
            }
        }
        finally
        {
            SDL_DestroySurface(surface);
        }
    }

    /// <summary>Window coordinates (from mouse events) to UI and world coordinates, with the layout of the last frame.</summary>
    internal ((int X, int Y) Ui, (int X, int Y) World) MapMouse(float windowX, float windowY)
    {
        float px, py;
        if (!SDL_RenderCoordinatesFromWindow(_renderer, windowX, windowY, &px, &py))
            return ((-1, -1), (-1, -1));
        if (!_widescreen)
        {
            var frame = _layout.ToFrame(px, py);
            return (frame, frame);
        }
        return (_presentation.ToUi(px, py), _presentation.ToWorld(px, py));
    }

    public void Dispose() => SDL_DestroyRenderer(_renderer);

    private sealed class Texture(SDL_Texture* handle, int width, int height, int pixelWidth, int pixelHeight, bool linearFilter) : ITexture
    {
        public SDL_Texture* Handle { get; private set; } = handle;
        public int Width { get; } = width;
        public int Height { get; } = height;
        public int PixelWidth { get; } = pixelWidth;
        public int PixelHeight { get; } = pixelHeight;
        public bool IsHighDensity { get; } = pixelWidth != width || pixelHeight != height;
        public bool LinearFilter { get; set; } = linearFilter;

        public void Dispose()
        {
            if (Handle != null)
                SDL_DestroyTexture(Handle);
            Handle = null;
        }
    }
}
