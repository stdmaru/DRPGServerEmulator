using System.Text;
using DRPG.Engine.Assets;
using DRPG.Shared.Formats.Sprite;

namespace DRPG.Engine.Tests;

public sealed class HdAssetResolverTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("drpg-hd-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(1.0, new[] { 2, 4 }, 1)]
    [InlineData(1.2, new[] { 2, 4 }, 2)]
    [InlineData(1.8, new[] { 2, 4 }, 2)]
    [InlineData(2.0, new[] { 2, 4 }, 2)]
    [InlineData(2.4, new[] { 2, 3, 4 }, 3)]
    [InlineData(2.4, new[] { 2, 4 }, 4)]
    [InlineData(3.6, new[] { 2, 4 }, 4)]
    [InlineData(3.6, new[] { 2 }, 2)]
    [InlineData(1.8, new int[0], 1)]
    public void Selects_smallest_available_density_at_or_above_scale(double scale, int[] available, int expected) =>
        Assert.Equal(expected, HdAssetResolver.SelectDensity(scale, available));

    [Fact]
    public void Loads_valid_hd_sprite_and_rejects_mismatched_dimensions_with_a_single_log()
    {
        var original = SpriteFile.Parse(BuildSprite(16, 12));
        var hd2xPath = Path.Combine(_dir, "2x", "gui", "bar.spr");
        Directory.CreateDirectory(Path.GetDirectoryName(hd2xPath)!);
        File.WriteAllBytes(hd2xPath, BuildSprite(32, 24)); // exact 2×

        var logs = new List<string>();
        var resolver = new HdAssetResolver(_dir, logs.Add);

        Assert.True(resolver.TryLoad("gui\\bar.spr", original, uiScale: 1.8, out var loaded, out int density));
        Assert.Equal(2, density);
        Assert.NotNull(loaded);
        Assert.Equal(32, loaded!.Frames[0].Width);
        Assert.Empty(logs);

        // Wrong dimensions (30×24 instead of 32×24): rejected and logged once
        File.WriteAllBytes(hd2xPath, BuildSprite(30, 24));
        Assert.False(resolver.TryLoad("gui\\bar.spr", original, uiScale: 1.8, out _, out _));
        Assert.False(resolver.TryLoad("gui\\bar.spr", original, uiScale: 1.8, out _, out _));
        Assert.Single(logs);
        Assert.Contains("30x24", logs[0]);
    }

    private static byte[] BuildSprite(int width, int height)
    {
        var words = new List<ushort> { (ushort)height };
        for (int y = 0; y < height; y++)
        {
            words.Add(1);
            words.Add(0);
            words.Add((ushort)width);
            for (int x = 0; x < width; x++)
                words.Add(0xF800);
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(1u);               // frame count
        w.Write((uint)words.Count); // word count
        w.Write(0u);               // offset[0]
        w.Write((uint)width);      // width[0]
        w.Write((uint)height);     // height[0]
        foreach (var word in words)
            w.Write(word);
        w.Write(0u);               // no shadow layer
        w.Write(0u);               // no extra layer
        return ms.ToArray();
    }
}
