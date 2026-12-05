namespace DRPG.Engine.Rendering;

/// <summary>A GPU texture owned by a renderer. Only the renderer that created it can draw it.</summary>
public interface ITexture : IDisposable
{
    /// <summary>Logical width in 800×600 UI units or world pixels (never changes with HD density).</summary>
    int Width { get; }

    /// <summary>Logical height in 800×600 UI units or world pixels (never changes with HD density).</summary>
    int Height { get; }

    /// <summary>Physical pixel width of the backing GPU texture.</summary>
    int PixelWidth => Width;

    /// <summary>Physical pixel height of the backing GPU texture.</summary>
    int PixelHeight => Height;
}

/// <summary>
/// Everything the engine draws goes through this interface (docs/arquitetura/cliente.md). Coordinates are in the
/// fixed 800×600 frame; the backend scales it into the window only by whole numbers, with black bars, and never stretches.
/// </summary>
public interface IRenderer : IDisposable
{
    const int FrameWidth = OriginalScreen.Width;
    const int FrameHeight = OriginalScreen.Height;

    string BackendName { get; }

    /// <summary>Current presentation layout of the output (800×600 identity by default).</summary>
    PresentationLayout Presentation => PresentationLayout.Original;

    /// <summary>Visible world size in map pixels for the current frame.</summary>
    Viewport WorldViewport => Presentation.WorldViewport;

    /// <summary>Active scale factor for the current pass (world integer scale or UI scale).</summary>
    double CurrentScale => 1.0;

    /// <summary>Uploads RGBA8888 pixels (R in the lowest byte, see <c>SpriteFile.Decode</c>); alpha 0 is transparent.</summary>
    ITexture CreateTexture(int width, int height, ReadOnlySpan<uint> pixels);

    /// <summary>
    /// Uploads an HD or physically rasterized texture whose GPU dimensions (<paramref name="pixelWidth"/> × <paramref name="pixelHeight"/>)
    /// differ from its logical size (<paramref name="logicalWidth"/> × <paramref name="logicalHeight"/>).
    /// When <paramref name="exactPixels"/> is true (used for physically rasterized TTF text), the renderer blits the texture
    /// 1:1 at its exact pixel size instead of resampling to a rounded destination box, preventing glyph blur.
    /// </summary>
    ITexture CreateScaledTexture(int logicalWidth, int logicalHeight, int pixelWidth, int pixelHeight, ReadOnlySpan<uint> pixels,
        bool linearFilter = true, bool exactPixels = false) =>
        CreateTexture(logicalWidth, logicalHeight, pixels);

    void BeginFrame();

    /// <summary>Switches drawing to the world pass (coordinates in <see cref="WorldViewport"/>, zoomed by <c>WorldScale</c>).</summary>
    void BeginWorld() { }

    /// <summary>
    /// Flushes the world render target and switches to direct backbuffer drawing in <see cref="WorldViewport"/> coordinates
    /// (zoomed by <c>WorldScale</c>), so world overlays such as name plates and speech bubbles get crisp physical TTF text.
    /// </summary>
    void BeginWorldOverlay() { }

    /// <summary>Switches drawing to native 1× coordinates inside the presentation area (used by the cursor).</summary>
    void BeginNative() { }

    /// <summary>Switches drawing to the UI pass (coordinates in the logical UI space, unshifted).</summary>
    void BeginUi() => BeginUi(UiGroup.TopLeft);

    /// <summary>Switches drawing to the UI pass anchored by <paramref name="group"/> (coordinates in 800×600 original space).</summary>
    void BeginUi(UiGroup group) { }

    void Draw(ITexture texture, int x, int y);

    /// <summary>Draws the columns <paramref name="sourceX"/> .. <paramref name="sourceX"/> + <paramref name="width"/>
    /// of the texture at (x, y): progress bars (left part) and text fields (the tail of a long text).</summary>
    void DrawPart(ITexture texture, int x, int y, int sourceX, int width);

    /// <summary>Draws a rectangular sub-region of <paramref name="texture"/> at (x, y), for clipped text boxes.</summary>
    void DrawRegion(ITexture texture, int x, int y, int sourceX, int sourceY, int width, int height);

    /// <summary>The scale of <see cref="DrawRegionBlended"/>'s alpha: 32 = opaque, as in the original's blends.</summary>
    const int OpaqueAlpha = 32;

    /// <summary>
    /// <see cref="DrawRegion"/> mixed with what is already in the frame: <c>(source · alpha + frame · (32 − alpha)) / 32</c> per channel,
    /// <paramref name="alpha"/> clamped to 0..<see cref="OpaqueAlpha"/>; transparent pixels stay out (✅ v322 <c>0x00874710</c>/<c>0x008749d0</c>,
    /// the mode −1 of <c>0x00876a30</c>).
    /// </summary>
    void DrawRegionBlended(ITexture texture, int x, int y, int sourceX, int sourceY, int width, int height, int alpha);

    /// <summary>
    /// Halves every colour channel of what is already in the frame under each opaque pixel of <paramref name="texture"/>; the
    /// texture's own colours are not used (✅ v322 mode 7 of <c>0x00876a30</c>: <c>0x008750f0</c>/<c>0x00875130</c>, <c>dst >> 1</c>).
    /// </summary>
    void DrawHalved(ITexture texture, int x, int y);

    /// <summary>
    /// Adds every colour channel of <paramref name="texture"/> onto what is already in the frame, saturating at 255
    /// (✅ v322 mode 5 of <c>0x00876a30</c>: <c>min(dst + src, max)</c>, used by portals and glow effects).
    /// </summary>
    void DrawAdditive(ITexture texture, int x, int y);

    /// <summary>
    /// Darkens what is already in the frame by the colours of <paramref name="texture"/>: <c>dst · (1 − src · strength/255)</c>
    /// per channel (✅ v322 mode 2 of <c>0x00876a30</c>, the lookup table <c>row · (32 − col) / 32</c> with the frame as the row,
    /// <paramref name="strength"/> = 255; mode 15 is this at 0.3 followed by <see cref="DrawAdditive"/>). Transparent pixels
    /// (RGB 0) leave the frame alone.
    /// </summary>
    void DrawInverseMultiply(ITexture texture, int x, int y, byte strength = 255);

    /// <summary>
    /// Subtracts <paramref name="amount"/> (0..255) from every colour channel of what is already in the frame, never
    /// below 0: the fade to black of the scene changes (✅ v322 <c>FUN_00b55f10</c>).
    /// </summary>
    void Darken(int amount);

    void EndFrame();

    /// <summary>Copies the last frame (frame coordinates) to an RGBA8888 buffer, for screenshots and tests.</summary>
    uint[] Capture();
}
