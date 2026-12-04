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
    private enum RenderPass { Ui, World, WorldOverlay, Native }

    private readonly SDL_Renderer* _renderer;
    private readonly bool _widescreen;
    private readonly UiScaleMode _scaleMode;

    // Offscreen target for zoomed world rendering (exact 1× tile/entity composition, then scaled cleanly to the presentation area).
    private SDL_Texture* _worldTarget;
    private int _worldTargetW, _worldTargetH;
    private bool _drawingToWorldTarget;

    // Layout of the frame inside the window, recomputed every frame from the real output size.
    private FrameLayout _layout = new(1, 0, 0);
    private PresentationLayout _presentation = PresentationLayout.Original;
    private RenderPass _pass = RenderPass.Ui;
    private UiGroup _uiGroup = UiGroup.TopLeft;
    private int _outputWidth = IRenderer.FrameWidth, _outputHeight = IRenderer.FrameHeight;

    public SdlRenderer(SDL_Window* window, string? preferredDriver = "gpu", bool widescreen = false,
        UiScaleMode? uiScaleMode = null)
    {
        _widescreen = widescreen;
        _scaleMode = uiScaleMode ?? UiScaleMode.Auto;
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

    public double CurrentScale => !_widescreen
        ? _layout.Scale
        : _pass switch
        {
            RenderPass.World or RenderPass.Native => 1.0,
            RenderPass.WorldOverlay => _presentation.WorldScale,
            _ => _presentation.UiScale,
        };

    public void BeginWorld()
    {
        _pass = RenderPass.World;
        if (!_widescreen || _presentation.WorldScale <= 1.001)
            return;
        EnsureWorldTarget(_presentation.WorldViewport.Width, _presentation.WorldViewport.Height);
        if (_worldTarget == null)
            return;
        SDL_SetRenderTarget(_renderer, _worldTarget);
        SDL_SetRenderClipRect(_renderer, null);
        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
        SDL_RenderClear(_renderer);
        _drawingToWorldTarget = true;
    }

    public void BeginWorldOverlay()
    {
        FlushWorldTarget();
        _pass = RenderPass.WorldOverlay;
    }

    public void BeginNative()
    {
        FlushWorldTarget();
        _pass = RenderPass.Native;
    }

    public void BeginUi() => BeginUi(UiGroup.TopLeft);

    public void BeginUi(UiGroup group)
    {
        FlushWorldTarget();
        _pass = RenderPass.Ui;
        _uiGroup = group;
    }

    private void EnsureWorldTarget(int width, int height)
    {
        if (width <= 0 || height <= 0)
            return;
        if (_worldTarget != null && _worldTargetW == width && _worldTargetH == height)
            return;
        if (_worldTarget != null)
            SDL_DestroyTexture(_worldTarget);
        _worldTarget = SDL_CreateTexture(_renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_TARGET, width, height);
        if (_worldTarget != null)
        {
            SDL_SetTextureBlendMode(_worldTarget, SDL_BlendMode.SDL_BLENDMODE_NONE);
            _worldTargetW = width;
            _worldTargetH = height;
        }
    }

    private void FlushWorldTarget()
    {
        if (!_drawingToWorldTarget)
            return;
        _drawingToWorldTarget = false;
        SDL_SetRenderTarget(_renderer, null);
        ApplyOutputClip();
        if (_worldTarget == null)
            return;
        bool fractional = Math.Abs(_presentation.WorldScale - Math.Round(_presentation.WorldScale)) > 0.001;
        SDL_SetTextureScaleMode(_worldTarget, fractional ? SDL_ScaleMode.SDL_SCALEMODE_LINEAR : SDL_ScaleMode.SDL_SCALEMODE_NEAREST);
        var dst = new SDL_FRect
        {
            x = _presentation.AreaX,
            y = _presentation.AreaY,
            w = _presentation.AreaWidth,
            h = _presentation.AreaHeight,
        };
        SDL_RenderTexture(_renderer, _worldTarget, null, &dst);
    }

    private void ApplyOutputClip()
    {
        var (clipX, clipY, clipW, clipH) = _widescreen
            ? _presentation.AreaClipRect()
            : _layout.ClipRect(_outputWidth, _outputHeight);
        var clip = new SDL_Rect { x = clipX, y = clipY, w = clipW, h = clipH };
        SDL_SetRenderClipRect(_renderer, &clip);
    }

    public ITexture CreateTexture(int width, int height, ReadOnlySpan<uint> pixels) =>
        CreateScaledTexture(width, height, width, height, pixels, linearFilter: false, exactPixels: false);

    public ITexture CreateScaledTexture(int logicalWidth, int logicalHeight, int pixelWidth, int pixelHeight,
        ReadOnlySpan<uint> pixels, bool linearFilter = true, bool exactPixels = false)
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
        return new Texture(texture, logicalWidth, logicalHeight, pixelWidth, pixelHeight, linearFilter, exactPixels);
    }

    /// <summary>
    /// Reads the output size and recomputes the frame/presentation layout for this frame.
    /// </summary>
    public void BeginFrame()
    {
        _drawingToWorldTarget = false;
        SDL_SetRenderTarget(_renderer, null);
        int width, height;
        if (SDL_GetCurrentRenderOutputSize(_renderer, &width, &height))
        {
            _outputWidth = width;
            _outputHeight = height;
            _layout = FrameLayout.For(width, height);
            if (_widescreen)
                _presentation = PresentationLayout.For(width, height, _scaleMode);
        }
        _pass = RenderPass.Ui;
        _uiGroup = UiGroup.TopLeft;
        // Clear the entire output (including the black bars) before clipping drawing to the active viewport.
        SDL_SetRenderClipRect(_renderer, null);
        SDL_SetRenderDrawColor(_renderer, 0, 0, 0, 255);
        SDL_RenderClear(_renderer);
        ApplyOutputClip();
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
            // When zoomed, we draw at exact 1× inside the offscreen world target; otherwise directly at AreaX/Y.
            return _drawingToWorldTarget
                ? new SDL_FRect { x = x, y = y, w = width, h = height }
                : new SDL_FRect { x = _presentation.AreaX + x, y = _presentation.AreaY + y, w = width, h = height };
        }
        if (_pass == RenderPass.WorldOverlay)
        {
            double s = _presentation.WorldScale;
            int x0 = _presentation.AreaX + (int)Math.Round(x * s, MidpointRounding.AwayFromZero);
            int y0 = _presentation.AreaY + (int)Math.Round(y * s, MidpointRounding.AwayFromZero);
            int x1 = _presentation.AreaX + (int)Math.Round((x + width) * s, MidpointRounding.AwayFromZero);
            int y1 = _presentation.AreaY + (int)Math.Round((y + height) * s, MidpointRounding.AwayFromZero);
            return new SDL_FRect { x = x0, y = y0, w = Math.Max(0, x1 - x0), h = Math.Max(0, y1 - y0) };
        }
        if (_pass == RenderPass.Native)
        {
            return new SDL_FRect
            {
                x = _presentation.AreaX + x,
                y = _presentation.AreaY + y,
                w = width,
                h = height,
            };
        }
        var (dx, dy) = _uiGroup.Offset(_presentation);
        var (rx, ry, rw, rh) = _presentation.ToPhysicalUiRect(x + dx, y + dy, width, height);
        return new SDL_FRect { x = rx, y = ry, w = rw, h = rh };
    }

    private (int X, int Y) ExactOrigin(int x, int y)
    {
        if (!_widescreen)
            return (_layout.OffsetX + x * _layout.Scale, _layout.OffsetY + y * _layout.Scale);
        if (_pass == RenderPass.World)
            return _drawingToWorldTarget ? (x, y) : (_presentation.AreaX + x, _presentation.AreaY + y);
        if (_pass == RenderPass.WorldOverlay)
            return (_presentation.AreaX + (int)Math.Round(x * _presentation.WorldScale, MidpointRounding.AwayFromZero),
                    _presentation.AreaY + (int)Math.Round(y * _presentation.WorldScale, MidpointRounding.AwayFromZero));
        if (_pass == RenderPass.Native)
            return (_presentation.AreaX + x, _presentation.AreaY + y);
        var (dx, dy) = _uiGroup.Offset(_presentation);
        return (_presentation.UiOffsetX + (int)Math.Round((x + dx) * _presentation.UiScale, MidpointRounding.AwayFromZero),
                _presentation.UiOffsetY + (int)Math.Round((y + dy) * _presentation.UiScale, MidpointRounding.AwayFromZero));
    }

    private void SyncFilter(Texture t)
    {
        // Exact-pixel TTF text is always blitted 1:1 with nearest; world sprites in target are nearest.
        // HD UI textures are linear; 1× UI/overlay sprites switch to linear only under fractional scales.
        bool wantLinear;
        if (t.ExactPixels)
        {
            wantLinear = false;
        }
        else if (t.IsHighDensity)
        {
            wantLinear = true;
        }
        else
        {
            double activeScale = _pass == RenderPass.WorldOverlay ? _presentation.WorldScale : _presentation.UiScale;
            wantLinear = _widescreen && (_pass is RenderPass.Ui or RenderPass.WorldOverlay)
                && Math.Abs(activeScale - Math.Round(activeScale)) > 0.001;
        }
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
        SDL_FRect dst;
        if (t.ExactPixels)
        {
            var (ox, oy) = ExactOrigin(x, y);
            dst = new SDL_FRect { x = ox, y = oy, w = t.PixelWidth, h = t.PixelHeight };
        }
        else
        {
            dst = DestinationRect(x, y, t.Width, t.Height);
        }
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
        if (t.ExactPixels)
        {
            double scaleX = (double)t.PixelWidth / t.Width;
            double scaleY = (double)t.PixelHeight / t.Height;
            int sx = Math.Clamp((int)Math.Round(sourceX * scaleX, MidpointRounding.AwayFromZero), 0, t.PixelWidth);
            int sy = Math.Clamp((int)Math.Round(sourceY * scaleY, MidpointRounding.AwayFromZero), 0, t.PixelHeight);
            int sw = Math.Clamp((int)Math.Round(width * scaleX, MidpointRounding.AwayFromZero), 0, t.PixelWidth - sx);
            int sh = Math.Clamp((int)Math.Round(height * scaleY, MidpointRounding.AwayFromZero), 0, t.PixelHeight - sy);
            if (sw == 0 || sh == 0)
                return;
            var exactSrc = new SDL_FRect { x = sx, y = sy, w = sw, h = sh };
            var (ox, oy) = ExactOrigin(x, y);
            var exactDst = new SDL_FRect { x = ox, y = oy, w = sw, h = sh };
            SDL_RenderTexture(_renderer, t.Handle, &exactSrc, &exactDst);
            return;
        }
        float ratioX = (float)t.PixelWidth / t.Width;
        float ratioY = (float)t.PixelHeight / t.Height;
        var src = new SDL_FRect { x = sourceX * ratioX, y = sourceY * ratioY, w = width * ratioX, h = height * ratioY };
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

    public void DrawInverseMultiply(ITexture texture, int x, int y, byte strength = 255)
    {
        var t = (Texture)texture;
        var mode = SDL_ComposeCustomBlendMode(
            SDL_BlendFactor.SDL_BLENDFACTOR_ZERO, SDL_BlendFactor.SDL_BLENDFACTOR_ONE_MINUS_SRC_COLOR, SDL_BlendOperation.SDL_BLENDOPERATION_ADD,
            SDL_BlendFactor.SDL_BLENDFACTOR_ZERO, SDL_BlendFactor.SDL_BLENDFACTOR_ONE, SDL_BlendOperation.SDL_BLENDOPERATION_ADD);
        SDL_SetTextureBlendMode(t.Handle, mode);
        SDL_SetTextureColorMod(t.Handle, strength, strength, strength);
        Draw(texture, x, y);
        SDL_SetTextureColorMod(t.Handle, 255, 255, 255);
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

    public void EndFrame()
    {
        FlushWorldTarget();
        SDL_RenderPresent(_renderer);
    }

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

    /// <summary>Window coordinates (from mouse events) to UI, world and native 1× coordinates, with the layout of the last frame.</summary>
    internal ((int X, int Y) Ui, (int X, int Y) World, (int X, int Y) Native) MapMouse(float windowX, float windowY)
    {
        float px, py;
        if (!SDL_RenderCoordinatesFromWindow(_renderer, windowX, windowY, &px, &py))
            return ((-1, -1), (-1, -1), (-1, -1));
        if (!_widescreen)
        {
            var frame = _layout.ToFrame(px, py);
            return (frame, frame, frame);
        }
        return (_presentation.ToUi(px, py), _presentation.ToWorld(px, py), _presentation.ToNative(px, py));
    }

    public void Dispose()
    {
        if (_worldTarget != null)
            SDL_DestroyTexture(_worldTarget);
        _worldTarget = null;
        SDL_DestroyRenderer(_renderer);
    }

    private sealed class Texture(SDL_Texture* handle, int width, int height, int pixelWidth, int pixelHeight,
        bool linearFilter, bool exactPixels) : ITexture
    {
        public SDL_Texture* Handle { get; private set; } = handle;
        public int Width { get; } = width;
        public int Height { get; } = height;
        public int PixelWidth { get; } = pixelWidth;
        public int PixelHeight { get; } = pixelHeight;
        public bool IsHighDensity { get; } = pixelWidth != width || pixelHeight != height;
        public bool ExactPixels { get; } = exactPixels;
        public bool LinearFilter { get; set; } = linearFilter;

        public void Dispose()
        {
            if (Handle != null)
                SDL_DestroyTexture(Handle);
            Handle = null;
        }
    }
}
