using System.Text;
using DRPG.Client.Features.Field;
using DRPG.Client.World;
using DRPG.Engine.Rendering;
using DRPG.Shared.Formats.Map;
using DRPG.Shared.Formats.Pack;

namespace DRPG.Client.Tests;

public sealed class WidescreenWorldTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("drpg-widescreen-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Camera_expands_view_for_1920x1080_and_clamps_to_map_edges()
    {
        var pack = Pack(BuildTile("g.til"));
        var renderer = new FakeRenderer { Presentation = PresentationLayout.For(1920, 1080, UiScaleMode.One) };
        var viewport = renderer.Presentation.WorldViewport;
        var map = SyntheticMap(width: 60, height: 60, tileName: "g.til"); // 3840×1920 px
        using var field = new FieldMap(map, pack, renderer, _ => { });

        // Centered on (2000, 1000) with 1920×1080 viewport → (1040, 460)
        Assert.Equal((1040, 460), field.Camera(2000, 1000, viewport));
        // Clamped at top-left
        Assert.Equal((0, 0), field.Camera(100, 100, viewport));
        // Clamped at bottom-right (3840 - 1920 = 1920, 1920 - 1080 = 840)
        Assert.Equal((1920, 840), field.Camera(3800, 1900, viewport));
    }

    [Fact]
    public void Camera_centers_a_map_smaller_than_the_viewport()
    {
        var pack = Pack(BuildTile("g.til"));
        var renderer = new FakeRenderer { Presentation = PresentationLayout.For(1920, 1080, UiScaleMode.One) };
        var viewport = renderer.Presentation.WorldViewport;
        var map = SyntheticMap(width: 20, height: 20, tileName: "g.til"); // 1280×640 px
        using var field = new FieldMap(map, pack, renderer, _ => { });

        // Smaller on both axes: -(1920 - 1280)/2 = -320, -(1080 - 640)/2 = -220
        Assert.Equal((-320, -220), field.Camera(640, 320, viewport));
        Assert.Equal((-320, -220), field.Camera(0, 0, viewport));
    }

    [Fact]
    public void DrawGround_draws_more_cells_in_1920x1080_than_in_800x600()
    {
        var pack = Pack(BuildTile("g.til"));
        var map = SyntheticMap(width: 40, height: 40, tileName: "g.til");

        var r800 = new FakeRenderer { Presentation = PresentationLayout.For(800, 600) };
        using var field800 = new FieldMap(map, pack, r800, _ => { });
        field800.DrawGround(r800, 0, 0);

        var r1080 = new FakeRenderer { Presentation = PresentationLayout.For(1920, 1080, UiScaleMode.One) };
        using var field1080 = new FieldMap(map, pack, r1080, _ => { });
        field1080.DrawGround(r1080, 0, 0);

        Assert.True(r1080.Draws.Count > r800.Draws.Count);
        Assert.Contains(r1080.Draws, d => d.X == 25 * MapFile.CellWidth && d.Y == 25 * MapFile.CellHeight);
    }

    [Fact]
    public void CellAt_returns_null_on_the_black_margin_of_a_small_map()
    {
        var pack = Pack(BuildTile("g.til"));
        var renderer = new FakeRenderer { Presentation = PresentationLayout.For(1920, 1080, UiScaleMode.One) };
        var viewport = renderer.Presentation.WorldViewport;
        using var fixture = new FieldFixture(FieldFixture.Open(20, 20), new Cell(5, 5)); // 1280×640, centered at (320, 220)
        using var field = new FieldMap(fixture.Area.Map, pack, renderer, _ => { });

        // Left black margin (screenX = 100 → worldX = -220) must not wrap to cell 0
        Assert.Null(FieldView.CellAt(field, fixture.State, 100, 300, viewport));
        // Inside map: (320, 220) is world (0, 0) → cell (0, 0)
        Assert.Equal(new Cell(0, 0), FieldView.CellAt(field, fixture.State, 320, 220, viewport));
    }

    [Fact]
    public void Wild_keep_range_matches_original_at_800x600_and_expands_for_1920x1080()
    {
        Assert.Equal((FieldWilds.KeepRangeX, FieldWilds.KeepRangeY), FieldWilds.KeepRangeFor(Viewport.Original));

        using var fixture = new FieldFixture(FieldFixture.Open(40, 40), new Cell(10, 10));
        var serial = new DRPG.Shared.Protocol.Serial(1, 2);
        fixture.Wilds.Add(new WildSpawn(serial, Name: "Koromon", SpeciesId: 1, Level: 1, Stage: 1, Grade: 0, Cell: new Cell(22, 10),
            Direction: DRPG.Shared.Protocol.Direction.South));

        // 12 cells away horizontally: kept at 1920×1080 (visible on screen), dropped at 800×600 (beyond KeepRangeX = 10)
        fixture.State.Step(new Viewport(1920, 1080));
        Assert.NotNull(fixture.Wilds.Find(serial));

        fixture.State.Step(Viewport.Original);
        Assert.Null(fixture.Wilds.Find(serial));
    }

    private PackArchive Pack((string Path, byte[] Data) entry)
    {
        var hf = Path.Combine(_dir, $"{Guid.NewGuid():N}.hf");
        PackWriter.Create(hf, [entry]);
        return PackArchive.Open(hf);
    }

    private static (string Path, byte[] Data) BuildTile(string name)
    {
        var words = new List<ushort> { (ushort)MapFile.CellHeight };
        for (int y = 0; y < MapFile.CellHeight; y++)
        {
            words.Add(1);
            words.Add(0);
            words.Add((ushort)MapFile.CellWidth);
            for (int x = 0; x < MapFile.CellWidth; x++)
                words.Add(0x07E0);
        }
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Encoding.ASCII.GetBytes(TileSetFile.Signature));
        w.Write(640u);
        w.Write(640u);
        w.Write(1u);
        w.Write((uint)MapFile.CellWidth);
        w.Write((uint)MapFile.CellHeight);
        w.Write(0u);
        w.Write((uint)words.Count);
        foreach (var word in words)
            w.Write(word);
        return ($"map\\{name}", ms.ToArray());
    }

    private static MapFile SyntheticMap(int width, int height, string tileName)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((uint)width);
        w.Write((uint)height);
        w.Write((uint)MapFile.CellWidth);
        w.Write((uint)MapFile.CellHeight);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                w.Write(0u);
                w.Write(-1);       // no object
                w.Write(-1);
                w.Write((short)0); // tileset 0
                w.Write((short)0); // no flip
                w.Write(0u);       // frame 0
                w.Write(1u);       // walkable
            }
        w.Write((ushort)1);
        var buf = new byte[MapFile.NameBytes];
        Encoding.ASCII.GetBytes(tileName, buf);
        w.Write(buf);
        w.Write((ushort)0);
        return MapFile.Parse(ms.ToArray());
    }
}
