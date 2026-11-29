using DRPG.Shared.Formats.Sprite;

namespace DRPG.Engine.Assets;

/// <summary>
/// Resolves optional HD UI sprites from <c>&lt;hdDirectory&gt;/&lt;n&gt;x/&lt;packPath&gt;</c> (<c>n = 2, 3, 4</c>)
/// (docs/arquitetura/resolucao.md#densidade-de-assets-ui). Every frame must have exact dimensions <c>original × n</c>;
/// any mismatch is logged once and rejected in favour of the original 1× asset.
/// </summary>
public sealed class HdAssetResolver(string? hdDirectory, Action<string> log)
{
    public static readonly int[] SupportedDensities = [2, 3, 4];

    private readonly HashSet<string> _loggedFailures = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Selects the smallest available density <c>&gt;= uiScale</c>, or the largest available if none reaches
    /// <paramref name="uiScale"/>. Returns <c>1</c> when <paramref name="uiScale"/> ≤ 1 or no HD density exists.
    /// </summary>
    public static int SelectDensity(double uiScale, ReadOnlySpan<int> availableDensities)
    {
        if (uiScale <= 1.001 || availableDensities.IsEmpty)
            return 1;
        int bestAtOrAbove = int.MaxValue;
        int largest = 1;
        foreach (int density in availableDensities)
        {
            if (density < 2)
                continue;
            if (density > largest)
                largest = density;
            if (density >= uiScale - 0.001 && density < bestAtOrAbove)
                bestAtOrAbove = density;
        }
        return bestAtOrAbove != int.MaxValue ? bestAtOrAbove : largest;
    }

    /// <summary>Validates that every frame of <paramref name="hd"/> is exactly <paramref name="density"/>× the original.</summary>
    public static bool ValidateDimensions(SpriteFile original, SpriteFile hd, int density, out string? error)
    {
        if (hd.Frames.Count != original.Frames.Count)
        {
            error = $"frame count {hd.Frames.Count} != original {original.Frames.Count}";
            return false;
        }
        for (int i = 0; i < original.Frames.Count; i++)
        {
            var o = original.Frames[i];
            var h = hd.Frames[i];
            if (h.Width != o.Width * density || h.Height != o.Height * density)
            {
                error = $"frame {i} is {h.Width}x{h.Height}, expected {o.Width * density}x{o.Height * density}";
                return false;
            }
        }
        error = null;
        return true;
    }

    public bool TryLoad(string packPath, SpriteFile original, double uiScale, out SpriteFile? hdSprite, out int density)
    {
        hdSprite = null;
        density = 1;
        if (string.IsNullOrEmpty(hdDirectory) || uiScale <= 1.001 || !Directory.Exists(hdDirectory))
            return false;

        var relative = packPath.Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        Span<int> available = stackalloc int[SupportedDensities.Length];
        int count = 0;
        foreach (int n in SupportedDensities)
        {
            var candidate = Path.Combine(hdDirectory, $"{n}x", relative);
            if (File.Exists(candidate))
                available[count++] = n;
        }

        int chosen = SelectDensity(uiScale, available[..count]);
        if (chosen <= 1)
            return false;

        var path = Path.Combine(hdDirectory, $"{chosen}x", relative);
        try
        {
            var parsed = SpriteFile.Parse(File.ReadAllBytes(path));
            if (!ValidateDimensions(original, parsed, chosen, out var mismatch))
            {
                LogOnce(path, $"HD asset rejected ({path}): {mismatch}");
                return false;
            }
            hdSprite = parsed;
            density = chosen;
            return true;
        }
        catch (Exception e) when (e is IOException or SpriteFormatException)
        {
            LogOnce(path, $"HD asset failed ({path}): {e.Message}");
            return false;
        }
    }

    private void LogOnce(string key, string message)
    {
        if (_loggedFailures.Add(key))
            log(message);
    }
}
