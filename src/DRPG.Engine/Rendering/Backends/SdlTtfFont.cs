using SDL;
using static SDL.SDL3;
using static SDL.SDL3_ttf;

namespace DRPG.Engine.Rendering.Backends;

/// <summary><see cref="IFont"/> on SDL3_ttf (FreeType). The only file that touches SDL_ttf.</summary>
public sealed unsafe class SdlTtfFont : IFont
{
    private static bool _initialized;
    private readonly string _path;
    private readonly int _basePixelSize;
    private readonly Dictionary<int, IntPtr> _scaledFonts = [];
    private TTF_Font* _font;

    /// <summary>Opens <paramref name="path"/> with an em of <paramref name="pixelSize"/> pixels. Not GDI's cell
    /// height: fallback faces such as Noto CJK have tall line gaps and came out too small that way.</summary>
    public SdlTtfFont(string path, int pixelSize)
    {
        _path = path;
        _basePixelSize = pixelSize;
        if (!_initialized)
        {
            if (!TTF_Init())
                throw new InvalidOperationException($"TTF_Init: {SDL_GetError()}");
            _initialized = true;
        }
        _font = TTF_OpenFont(path, pixelSize); // points at 72 dpi = pixels
        if (_font == null)
            throw new InvalidOperationException($"TTF_OpenFont({path}): {SDL_GetError()}");
    }

    public int LineHeight => TTF_GetFontHeight(_font);

    public int Ascent => TTF_GetFontAscent(_font);

    public ITexture Render(IRenderer renderer, string text, uint rgba) => RenderWithFont(renderer, _font, text, rgba, 1.0);

    public ITexture RenderScaled(IRenderer renderer, string text, uint rgba, double scale)
    {
        if (scale <= 1.01)
            return RenderWithFont(renderer, _font, text, rgba, 1.0);
        int targetPx = Math.Max(_basePixelSize, (int)Math.Round(_basePixelSize * scale, MidpointRounding.AwayFromZero));
        if (targetPx == _basePixelSize)
            return RenderWithFont(renderer, _font, text, rgba, 1.0);
        var scaledFont = FontAtSize(targetPx);
        return RenderWithFont(renderer, scaledFont != null ? scaledFont : _font, text, rgba, scaledFont != null ? scale : 1.0);
    }

    private TTF_Font* FontAtSize(int pixelSize)
    {
        if (_scaledFonts.TryGetValue(pixelSize, out var cached))
            return (TTF_Font*)cached;
        var opened = TTF_OpenFont(_path, pixelSize);
        if (opened != null)
            _scaledFonts[pixelSize] = (IntPtr)opened;
        return opened;
    }

    private static ITexture RenderWithFont(IRenderer renderer, TTF_Font* font, string text, uint rgba, double scale)
    {
        if (text.Length == 0)
            return renderer.CreateTexture(0, 0, []);
        var color = new SDL_Color { r = (byte)rgba, g = (byte)(rgba >> 8), b = (byte)(rgba >> 16), a = (byte)(rgba >> 24) };
        var surface = TTF_RenderText_Blended(font, text, 0, color);
        if (surface == null)
            throw new InvalidOperationException($"TTF_RenderText_Blended: {SDL_GetError()}");
        var converted = SDL_ConvertSurface(surface, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);
        SDL_DestroySurface(surface);
        if (converted == null)
            throw new InvalidOperationException($"SDL_ConvertSurface: {SDL_GetError()}");
        try
        {
            int w = converted->w, h = converted->h;
            var pixels = new uint[w * h];
            for (int y = 0; y < h; y++)
                new ReadOnlySpan<uint>((byte*)converted->pixels + y * converted->pitch, w).CopyTo(pixels.AsSpan(y * w, w));
            if (scale <= 1.01)
                return renderer.CreateTexture(w, h, pixels);
            int logicalW = Math.Max(1, (int)Math.Round(w / scale, MidpointRounding.AwayFromZero));
            int logicalH = Math.Max(1, (int)Math.Round(h / scale, MidpointRounding.AwayFromZero));
            return renderer.CreateScaledTexture(logicalW, logicalH, w, h, pixels, linearFilter: false, exactPixels: true);
        }
        finally
        {
            SDL_DestroySurface(converted);
        }
    }

    public void Dispose()
    {
        foreach (var handle in _scaledFonts.Values)
            TTF_CloseFont((TTF_Font*)handle);
        _scaledFonts.Clear();
        if (_font != null)
            TTF_CloseFont(_font);
        _font = null;
    }
}
