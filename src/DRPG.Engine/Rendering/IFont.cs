namespace DRPG.Engine.Rendering;

/// <summary>A TTF face at one size that turns a line of text into a texture (RGBA8888, R in the low byte).</summary>
public interface IFont : IDisposable
{
    int LineHeight { get; }

    /// <summary>Pixels from the top of a rendered line to the baseline.</summary>
    int Ascent { get; }

    ITexture Render(IRenderer renderer, string text, uint rgba);

    /// <summary>
    /// Rasterizes <paramref name="text"/> at physical size <c>baseSize × scale</c> while keeping its logical texture
    /// dimensions in 800×600 UI units (docs/arquitetura/resolucao.md).
    /// </summary>
    ITexture RenderScaled(IRenderer renderer, string text, uint rgba, double scale) => Render(renderer, text, rgba);
}
