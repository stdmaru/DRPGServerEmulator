using DRPG.Client.Data;
using DRPG.Client.Features.Field;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Scenes;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;
using Xunit;

namespace DRPG.Client.Tests;

public sealed class EntityPlatesTests : IDisposable
{
    private const int Language = 0;
    private static readonly Serial Wild = new(9, 9), Leader = new(7, 7);

    private readonly SceneFixture _scene = new();

    private EntityPlates Plates(MonsterRegenTable? regen = null, DigimonTitleTable? titles = null) =>
        new(new UiSprites(_scene.Game), _scene.Game.Text, regen ?? MonsterRegenTable.Empty, titles ?? DigimonTitleTable.Empty);

    private int Width(string text) => _scene.Game.Text.Measure(_scene.Renderer, text).Width;

    private static FieldDigimonPacket WildPacket(string name = "Yuramon", ushort species = 14, ushort stage = 2, ushort level = 3,
        byte grade = 2) => new(Wild, name, species, stage, level, grade, 1, 0, 6, 6, 6, 6);

    private static Func<CharacterDataPacket, CharacterDataPacket> WithLeader(byte tamerId = 1, ushort tamerClass = 1) => c =>
    {
        var party = c.Party.ToArray();
        party[0] = DigimonStatus.Empty with { Uid = 1, Serial = Leader, SpeciesId = 14, Name = "Agumon", Level = 5, Stage = 2, Hp = 30, MaxHp = 60 };
        return c with { Name = "Marcus", TamerId = tamerId, TamerClass = tamerClass, Party = party };
    };

    [Fact]
    public void Nothing_under_the_mouse_shows_nothing()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2));
        field.State.Hover(new Cell(9, 9));
        Assert.Null(Plates().PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language));
        Assert.Null(Plates().BarOf(field.State, field.Character, 0, 0));
    }

    [Fact]
    public void A_wild_shows_its_level_and_name_in_yellow_with_its_grade_above_its_height()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2));
        field.Handlers.Handle(WildPacket());
        field.State.Hover(new Cell(6, 6));

        var plate = Plates().PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language)!;

        var wild = new Cell(6, 6);
        Assert.Equal("LV3 Yuramon", plate.Text);
        Assert.Equal((wild.CenterX - Width("LV3 Yuramon") / 2 - 7, wild.CenterY - 0x55), (plate.X, plate.Y));      // stage 2: 85 px
        Assert.Equal((PlateStyle.Wild, 2), (plate.Style, plate.Icon));
        Assert.Null(Plates().BarOf(field.State, field.Character, 0, 0));                                          // not the leader
    }

    [Fact]
    public void A_wild_name_cut_by_the_packet_shows_the_full_name_of_monster_regen()
    {
        var regen = MonsterRegenTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["MonsterRegen"] = new List<string[]> { new[] { "10710203", "203", "Dukemon : Crimson Mode", "71", "1", "0" } },
        });
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2));
        field.Handlers.Handle(WildPacket(name: "Dukemon : Crimson Mo", species: 203, level: 71));
        field.State.Hover(new Cell(6, 6));

        var plate = Plates(regen).PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language)!;

        Assert.Equal("LV71 Dukemon : Crimson Mode", plate.Text);
    }

    [Fact]
    public void Above_language_1_a_digimon_shows_no_plate()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2));
        field.Handlers.Handle(WildPacket());
        field.State.Hover(new Cell(6, 6));
        Assert.Null(Plates().PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, language: 2));
    }

    [Fact]
    public void The_tamer_shows_its_name_in_brackets_with_its_class_13_px_left_of_its_feet()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(5, 5), character: WithLeader(tamerId: 1, tamerClass: 2));
        field.State.Hover(new Cell(5, 5));

        var plate = Plates().PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language)!;

        var tamer = new Cell(5, 5);
        Assert.Equal("[Marcus]", plate.Text);
        Assert.Equal((tamer.CenterX - 13 - Width("[Marcus]") / 2, tamer.CenterY - 100), (plate.X, plate.Y));
        Assert.Equal((PlateStyle.Tamer, 2), (plate.Style, plate.Icon));
    }

    [Theory]
    [InlineData(8, 0x8c)]
    [InlineData(1, 100)]
    public void Tamer_8_is_taller(byte tamerId, int height)
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(5, 5), character: WithLeader(tamerId: tamerId, tamerClass: 0));
        field.State.Hover(new Cell(5, 5));

        var plate = Plates().PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language)!;

        Assert.Equal(new Cell(5, 5).CenterY - height, plate.Y);
        Assert.Equal(PlateStyle.Plain, plate.Style);                                                              // class 0: no icon
        Assert.Equal(new Cell(5, 5).CenterX - 13 - Width("[Marcus]") / 2 - 7, plate.X);
    }

    [Fact]
    public void The_leader_shows_its_plate_and_its_hp_bar_ten_px_below_its_feet()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(5, 5), character: WithLeader());
        var partner = field.State.Party.Partner!.Cell;
        field.State.Hover(partner);
        var plates = Plates();

        var plate = plates.PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language)!;
        var bar = plates.BarOf(field.State, field.Character, 0, 0)!;

        Assert.Equal(("LV5 Agumon", PlateStyle.Plain), (plate.Text, plate.Style));
        Assert.Equal((partner.CenterX - 20, partner.CenterY + 10, 30L, 60L), (bar.X, bar.Y, bar.Hp, bar.MaxHp));
        _scene.Renderer.Draws.Clear();
        plates.DrawBar(_scene.Renderer, bar);
        var fill = Assert.Single(_scene.Renderer.Draws, d => d.Y == bar.Y + 1);
        Assert.Equal(EntityPlates.FillWidth(40, 30, 60), fill.PartWidth);
        Assert.Equal(20, EntityPlates.FillWidth(40, 30, 60));                                                     // (int)(39 · 50 / 100 + 1)
    }

    [Theory]
    [InlineData(0x2b, false)]
    [InlineData(0x49, false)]
    [InlineData(0x93, true)]
    [InlineData(0x50, true)]
    public void An_npc_shows_its_name_in_brackets_except_two(int npcId, bool shown)
    {
        var npcs = NpcTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["NPC_INFO"] = new List<string[]>
            {
                new[] { "79", npcId.ToString(), "Nyang", "0", "8", "8", "NPC_a", "icon_npc", "0", "1", "0", "0", "0", "1", "0" },
            },
        });
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2), npcs: npcs);
        field.State.Hover(new Cell(8, 8));

        var plate = Plates().PlateOf(_scene.Renderer, field.State, field.Character, 0, 0, Language);

        if (!shown)
        {
            Assert.Null(plate);
            return;
        }
        int lift = npcId == 0x93 ? 50 : 0;
        Assert.Equal(("[Nyang]", PlateStyle.Plain), (plate!.Text, plate.Style));
        Assert.Equal((new Cell(8, 8).CenterX - Width("[Nyang]") / 2 - 7, new Cell(8, 8).CenterY - 100 - lift), (plate.X, plate.Y));
    }

    [Fact]
    public void The_plate_is_four_rows_of_7_px_pieces_mixed_at_16_with_the_grade_icon_and_the_text()
    {
        var plates = Plates();
        var plate = new EntityPlate("LV3 Yuramon", 100, 200, 2, PlateStyle.Wild);
        int pieces = (Width(plate.Text) + 14 + 4) / 7;
        _scene.Renderer.Draws.Clear();

        plates.DrawPlate(_scene.Renderer, _scene.Game.SpriteOptions, plate);

        var draws = _scene.Renderer.Draws;
        var box = draws.Where(d => (d.Texture.Width, d.Texture.Height) == (8, 7)).ToList();
        Assert.Equal(4 * (pieces + 2), box.Count);                                                        // y − 7, y, y + 7, y + 14
        Assert.Contains(box, d => (d.X, d.Y, d.PartWidth) == (100, 193, 7));                                      // top-left
        Assert.Contains(box, d => (d.X, d.Y, d.PartWidth) == (100 + (pieces + 1) * 7, 214, 8));                   // bottom-right: 14 asked, 8 drawn
        Assert.All(box, d => Assert.Equal(0x10, d.Alpha));
        Assert.Contains(draws, d => (d.Texture.Width, d.Texture.Height, d.X, d.Y) == (13, 11, 103, 199));       // grade at (x + 3, y − 1)
    }

    [Theory]
    [InlineData(25, 10, CursorKind.Attack1)]                                                                      // +15 (≥ 10)
    [InlineData(20, 10, CursorKind.Attack1)]                                                                      // +10
    [InlineData(19, 10, CursorKind.Attack2)]                                                                      // +9 (7..9)
    [InlineData(17, 10, CursorKind.Attack2)]                                                                      // +7
    [InlineData(16, 10, CursorKind.Attack3)]                                                                      // +6 (4..6)
    [InlineData(14, 10, CursorKind.Attack3)]                                                                      // +4
    [InlineData(13, 10, CursorKind.Attack4)]                                                                      // +3 (−3..3)
    [InlineData(10, 10, CursorKind.Attack4)]                                                                      // 0
    [InlineData(7, 10, CursorKind.Attack4)]                                                                       // −3
    [InlineData(6, 10, CursorKind.Attack5)]                                                                       // −4 (−6..−4)
    [InlineData(4, 10, CursorKind.Attack5)]                                                                       // −6
    [InlineData(3, 10, CursorKind.Attack6)]                                                                       // −7 (−9..−7)
    [InlineData(1, 10, CursorKind.Attack6)]                                                                       // −9
    [InlineData(1, 11, CursorKind.Attack7)]                                                                       // −10 (≤ −10)
    public void Attack_cursor_class_follows_the_level_difference_to_the_leader(int targetLevel, int leaderLevel, CursorKind expected) =>
        Assert.Equal(expected, EntityPlates.AttackCursor(targetLevel, leaderLevel));

    [Fact]
    public void Hover_cursor_is_attack_on_digimon_and_normal_on_tamer_or_empty_ground()
    {
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2), character: WithLeader());
        field.Handlers.Handle(WildPacket(level: 20));                                                             // leader is Lv5 → +15 → Attack1
        field.State.Hover(new Cell(6, 6));
        Assert.Equal(CursorKind.Attack1, EntityPlates.HoverCursor(field.State, field.Character));

        field.State.Hover(field.State.Party.Partner!.Cell);                                                        // own partner → diff 0 → Attack4
        Assert.Equal(CursorKind.Attack4, EntityPlates.HoverCursor(field.State, field.Character));

        field.State.Hover(new Cell(2, 2));                                                                         // tamer → Normal
        Assert.Equal(CursorKind.Normal, EntityPlates.HoverCursor(field.State, field.Character));

        field.State.Hover(new Cell(10, 10));                                                                       // empty → Normal
        Assert.Equal(CursorKind.Normal, EntityPlates.HoverCursor(field.State, field.Character));
    }

    [Theory]
    [InlineData(0x58, true)]
    [InlineData(0x78, true)]
    [InlineData(0x7b, true)]
    [InlineData(0x77, false)]
    [InlineData(0x7c, false)]
    [InlineData(79, false)]
    public void Always_visible_npc_names_apply_only_to_personal_store_maps(int mapId, bool expected) =>
        Assert.Equal(expected, EntityPlates.ShowsAlwaysNames(mapId));

    [Fact]
    public void Personal_store_npcs_always_draw_their_name_plate_on_market_maps()
    {
        var npcs = NpcTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["PersonalStore_NPC"] = new List<string[]>
            {
                new[] { "1", "901", "88", "4", "4", "1", "NPC_a", "0", "0", "icon_npc", "1" },                     // map 0x58 = 88, +0x70 = 1
                new[] { "2", "902", "88", "5", "4", "0", "NPC_a", "0", "0", "icon_npc", "1" },                     // +0x70 = 0 → not drawn
            },
        });
        using var field = new FieldFixture(FieldFixture.Open(12, 12), new Cell(2, 2), mapId: 0x58, npcs: npcs);
        _scene.Renderer.Draws.Clear();

        Plates().DrawAlwaysNames(_scene.Renderer, field.State, npcs, 0, 0, _scene.Game.SpriteOptions);

        Assert.NotEmpty(_scene.Renderer.Draws);
        var boxCount = _scene.Renderer.Draws.Count(d => (d.Texture.Width, d.Texture.Height) == (8, 7));
        Assert.True(boxCount > 0);
    }

    [Fact]
    public void Tamer_title_and_guild_lines_are_drawn_above_the_tamer_name_plate()
    {
        var plates = Plates();
        var extras = new TamerPlateExtras(TitlePrefix: "Rookie", TitleSuffix: "Tamer", GuildName: "Knights", GuildEmblem: 0);
        var plate = new EntityPlate("[Marcus]", 200, 300, 1, PlateStyle.Tamer, extras);
        _scene.Renderer.Draws.Clear();

        plates.DrawPlate(_scene.Renderer, _scene.Game.SpriteOptions, plate);

        // ✅ 0x00a11180 lines 135-242: title text in green (0xFF00) above plate.Y, guild text in cyan (0x99FFFF) above that
        Assert.Contains(_scene.Renderer.Draws, d => d.Y < plate.Y - 10);
    }

    public void Dispose() => _scene.Dispose();
}

public sealed class DigimonTitleTableTests
{
    private static DigimonTitleTable Table(params string[][] rows) =>
        DigimonTitleTable.From(new Dictionary<string, IReadOnlyList<string[]>> { ["Digimon_Title"] = rows });

    [Fact]
    public void Parses_id_name_sprite_and_fixed_frame()
    {
        var table = Table(
            new[] { "10001", "First Win", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "title_01.spr", "-1", "0" },
            new[] { "10002", "Static", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "title_02.spr", "3", "0" });

        var first = table.Find(10001)!;
        Assert.Equal(("First Win", "title_01.spr", -1), (first.Name, first.SpriteFile, first.FixedFrame));
        var second = table.Find(10002)!;
        Assert.Equal(("Static", "title_02.spr", 3), (second.Name, second.SpriteFile, second.FixedFrame));
        Assert.Null(table.Find(99999));
    }

    [Theory]
    [InlineData("10001", "TooShort")]
    [InlineData("bad", "Name", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "0", "a.spr", "-1", "0")]
    public void A_malformed_row_stops_the_load(params string[] row) =>
        Assert.Throws<InvalidDataException>(() => Table(row));
}

public sealed class MonsterRegenTableTests
{
    private static MonsterRegenTable Table(params string[][] rows) =>
        MonsterRegenTable.From(new Dictionary<string, IReadOnlyList<string[]>> { ["MonsterRegen"] = rows });

    [Fact]
    public void The_first_row_of_the_species_whose_first_20_characters_match_gives_the_name()
    {
        var table = Table(
            new[] { "1", "203", "Other : Long Name Mode", "1", "1", "0" },
            new[] { "2", "203", "Dukemon : Crimson Mode", "1", "1", "0" },
            new[] { "3", "203", "Dukemon : Crimson Modeee", "1", "1", "0" });
        Assert.Equal("Dukemon : Crimson Mode", table.FullName(203, "Dukemon : Crimson Mo"));
        Assert.Equal("Dukemon : Crimson Mo", table.FullName(204, "Dukemon : Crimson Mo"));                    // another species
        Assert.Equal("Agumon", table.FullName(203, "Agumon"));
    }

    [Theory]
    [InlineData("1", "203", "Name", "1", "1")]                                                                     // 5 columns
    [InlineData("1", "x", "Name", "1", "1", "0")]                                                                  // species not a number
    public void A_malformed_row_stops_the_load(params string[] row) =>
        Assert.Throws<InvalidDataException>(() => Table(row));

    [Fact]
    public void A_pack_without_the_table_has_no_names() =>
        Assert.Equal("Agumon", MonsterRegenTable.From(new Dictionary<string, IReadOnlyList<string[]>>()).FullName(1, "Agumon"));

    [Fact]
    public void The_language_file_replaces_row_names_in_order()
    {
        var table = Table(
            new[] { "1", "14", "Orig1", "1", "1", "0" },
            new[] { "2", "203", "Orig2", "71", "1", "0" });
        var bytes = System.Text.Encoding.UTF8.GetBytes("\uFEFFYuramon\rDukemon : Crimson Mode\rExtra");

        var localized = table.WithLanguage(bytes);

        Assert.Equal("Yuramon", localized.Rows[0].Name);
        Assert.Equal("Dukemon : Crimson Mode", localized.FullName(203, "Dukemon : Crimson Mo"));
    }
}

public sealed class NameHeightTests
{
    [Theory]
    [InlineData(0x35, 3, 0x41)]
    [InlineData(0x292, 1, 0x41)]
    [InlineData(0xa0, 1, 0x82)]
    [InlineData(14, 1, 0x37)]
    [InlineData(14, 5, 0x82)]
    [InlineData(14, 2, 0x55)]
    [InlineData(0x54, 1, 0x37)]                                                                                    // counts as 0x33: by stage
    [InlineData(14, 0x101, 0x37)]                                                                                  // ✅ the stage is a byte
    public void A_digimon_is_as_tall_as_its_species_or_its_stage(int species, int stage, int height) =>
        Assert.Equal(height, SpeciesTables.NameHeight(species, stage));
}
