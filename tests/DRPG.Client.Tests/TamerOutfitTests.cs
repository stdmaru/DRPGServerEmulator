using DRPG.Client.Data;
using DRPG.Client.Startup;
using DRPG.Client.Text;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>F3: the equipment that dresses the tamer (✅ <c>0x0099fb90</c> and the <c>Avatar</c> table).</summary>
public sealed class TamerOutfitTests
{
    // rows in the shape of v322 avatar_us (row|item|type|icon|frame|visible|per tamer|bare hands|sprite|mode|?|alt|?|?)
    private static readonly string[][] Rows =
    [
        ["1", "2001", "15", "ni_15_1.spr", "0", "1", "0", "1", "a_15_01", "0", "0", "0", "0", "0"],
        ["10", "3001", "16", "ni_16_1.spr", "0", "1", "0", "1", "a_16_01", "0", "0", "0", "0", "0"],
        ["11", "3002", "16", "ni_16_1.spr", "0", "1", "0", "1", "a_16_02", "1", "0", "0", "0", "0"],
        ["12", "3003", "16", "ni_16_1.spr", "0", "1", "0", "1", "a_16_03", "2", "0", "0", "0", "0"],
        ["13", "3004", "16", "ni_16_1.spr", "0", "0", "0", "1", "0", "0", "0", "0", "0", "0"],
        ["20", "4001", "17", "ni_17_1.spr", "0", "1", "0", "1", "a_17_01", "0", "0", "0", "0", "0"],
        ["21", "4002", "17", "ni_17_1.spr", "0", "1", "0", "1", "a_17_missing", "0", "0", "0", "0", "0"],
        ["82", "5001", "18", "ni_18_1.spr", "0", "1", "0", "1", "a_18_01", "0", "0", "0", "0", "0"],
        ["85", "5004", "18", "ni_18_1.spr", "3", "1", "0", "0", "a_18_04", "7", "0", "0", "0", "0"],
        ["86", "5009", "18", "ni_18_1.spr", "7", "1", "0", "1", "0", "3", "1", "Sprite\\a_hand_candy", "Effect\\a_hand_candy_eff", "0"],
        ["100", "6001", "19", "ni_19_1.spr", "0", "1", "0", "1", "a_19_01", "0", "0", "0", "0", "0"],
        ["101", "6002", "19", "ni_19_1.spr", "0", "0", "0", "1", "0", "0", "0", "0", "0", "0"],
        ["174", "7001", "20", "ni_20_1.spr", "0", "1", "0", "1", "a_20_01", "0", "0", "0", "0", "0"],
        ["175", "7002", "20", "ni_20_1.spr", "0", "0", "0", "1", "0", "0", "0", "0", "0", "0"],
        ["190", "8001", "21", "ni_21_1.spr", "0", "1", "1", "1", "a_21_%0.2d_01", "0", "0", "0", "0", "0"],
        ["191", "8002", "21", "ni_21_1.spr", "0", "0", "0", "1", "0", "0", "0", "0", "0", "0"],
        ["206", "7501", "28", "ni_22_1.spr", "0", "1", "0", "1", "a_22_00_01", "5", "0", "a_22_%0.2d_01", "0", "0"],
        ["207", "7502", "28", "ni_22_1.spr", "1", "1", "0", "1", "a_22_00_02", "6", "0", "0", "0", "0"],
        ["224", "7519", "28", "ni_22_1.spr", "18", "1", "1", "1", "a_22_%0.2d_19", "0", "0", "0", "0", "0"],
        ["231", "7526", "28", "ni_22_1.spr", "25", "0", "0", "1", "0", "0", "0", "0", "0", "0"],
        ["235", "7601", "28", "ni_23_1.spr", "0", "1", "1", "1", "a_23_%0.2d_01", "9", "0", "0", "0", "0"],
        ["240", "7700", "28", "ni_23_1.spr", "0", "1", "0", "1", "a_23_00_99", "10", "0", "0", "0", "0"],
    ];

    private static readonly AvatarTable Table = AvatarTable.From(new Dictionary<string, IReadOnlyList<string[]>> { ["Avatar"] = Rows });

    /// <summary>The pack: each file a one-frame sprite; the costume a_22_02_19 also has a shadow layer.</summary>
    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase)
    {
        "Sprite\\a_15_01.spr", "Sprite\\a_16_01.spr", "Sprite\\a_16_02.spr", "Sprite\\a_16_03.spr", "Sprite\\a_17_01.spr",
        "Sprite\\a_18_01.spr", "Sprite\\a_18_04.spr", "Sprite\\a_19_01.spr", "Sprite\\a_20_01.spr", "Sprite\\a_21_02_01.spr",
        "Sprite\\a_22_00_01.spr", "Sprite\\a_22_02_01.spr", "Sprite\\a_22_00_02.spr", "Sprite\\a_22_02_19.spr", "Sprite\\a_23_00_99.spr",
    };

    private static (List<string> Parts, DressedTamer Dressed) Dress(TamerOutfit outfit, int tamer = 2)
    {
        var names = new Dictionary<object, string>(ReferenceEqualityComparer.Instance);
        IReadOnlyList<ITexture>? Open(string path)
        {
            bool isDefault = path.EndsWith($"_{tamer:00}_00.spr", StringComparison.Ordinal) && path.StartsWith("Sprite\\a_", StringComparison.Ordinal);
            if (!isDefault && !Files.Contains(path))
                return null;
            var frames = new ITexture[] { new FakeTexture(1, 1) };
            names[frames] = Path.GetFileNameWithoutExtension(path.Replace('\\', '/'));
            return frames;
        }
        var dressed = new TamerDresser(tamer, Table, Open).Dress(outfit);
        var parts = dressed.Parts.Where(p => p.Kind != TamerPartKind.Shadow).Select(p => p.Kind switch
        {
            TamerPartKind.Body => "body",
            TamerPartKind.GlovesBack => "gloves behind",
            TamerPartKind.GlovesFront => "gloves in front",
            _ => names[p.Frames!],
        });
        return (parts.ToList(), dressed);
    }

    [Fact]
    public void The_empty_outfit_is_the_body_and_the_default_clothes_in_the_original_order()
    {
        var (parts, dressed) = Dress(default);

        Assert.Equal(["body", "a_15_02_00", "a_16_02_00", "a_17_02_00", "a_16_02_00", "a_18_02_00", "a_19_02_00", "a_20_02_00", "a_21_02_00"], parts);
        Assert.Equal(TamerPart.Shadow, dressed.Parts[0]);                // ✅ 0x00b1d0f0: the shadow under everything
        Assert.Null(dressed.Shadow);
    }

    [Fact]
    public void Each_equipped_piece_takes_the_place_of_its_default()
    {
        var (parts, _) = Dress(new TamerOutfit(2001, 3001, 4001, 5001, 6001, 7001, 8001, 0));

        // the jacket over the shirt; the per-tamer hat formatted with the tamer id
        Assert.Equal(["body", "a_15_01", "a_16_01", "a_17_01", "a_18_01", "a_19_01", "a_20_01", "a_21_02_01"], parts);
    }

    [Fact]
    public void A_shirt_of_its_own_hides_the_default_jacket_but_an_invisible_one_does_not()
    {
        Assert.DoesNotContain("a_20_02_00", Dress(new TamerOutfit(0, 0, 0, 0, 6001, 0, 0, 0)).Parts);
        Assert.Contains("a_20_02_00", Dress(new TamerOutfit(0, 0, 0, 0, 6002, 0, 0, 0)).Parts);       // column 5 == 0: the default shirt
        // an invisible jacket shows the default one only over the default shirt
        Assert.Contains("a_20_02_00", Dress(new TamerOutfit(0, 0, 0, 0, 0, 7002, 0, 0)).Parts);
        Assert.DoesNotContain("a_20_02_00", Dress(new TamerOutfit(0, 0, 0, 0, 6001, 7002, 0, 0)).Parts);
        // a shirt the table does not know is drawn as nothing and hides the default jacket too
        var unknown = Dress(new TamerOutfit(0, 0, 0, 0, 9999, 0, 0, 0)).Parts;
        Assert.DoesNotContain("a_19_02_00", unknown);
        Assert.DoesNotContain("a_20_02_00", unknown);
    }

    [Fact]
    public void Shoes_are_drawn_behind_or_in_front_by_their_mode_and_take_the_socks_with_them()
    {
        // mode 0: behind the pants, after the socks; nothing in front
        Assert.Equal(["body", "a_15_02_00", "a_16_01", "a_17_02_00", "a_18_02_00"], Dress(new TamerOutfit(0, 3001, 0, 0, 0, 0, 0, 0)).Parts[..5]);
        // mode 1: only in front, and no socks
        Assert.Equal(["body", "a_17_02_00", "a_16_02", "a_18_02_00"], Dress(new TamerOutfit(0, 3002, 0, 0, 0, 0, 0, 0)).Parts[..4]);
        // mode 2: behind, without the socks
        Assert.Equal(["body", "a_16_03", "a_17_02_00"], Dress(new TamerOutfit(0, 3003, 0, 0, 0, 0, 0, 0)).Parts[..3]);
        // column 5 == 0: the default pair, behind only
        Assert.Equal(["body", "a_15_02_00", "a_16_02_00", "a_17_02_00", "a_18_02_00"], Dress(new TamerOutfit(0, 3004, 0, 0, 0, 0, 0, 0)).Parts[..5]);
    }

    [Fact]
    public void Gloves_with_an_effect_leave_the_glove_out_and_may_keep_the_bare_hands()
    {
        // column 7 == 0 keeps the bare hands; column 9 != 0 leaves the glove to its effect (not drawn)
        var hands = Dress(new TamerOutfit(0, 0, 0, 5004, 0, 0, 0, 0)).Parts;
        Assert.Contains("a_18_02_00", hands);
        Assert.DoesNotContain("a_18_04", hands);
        var candy = Dress(new TamerOutfit(0, 0, 0, 5009, 0, 0, 0, 0)).Parts;
        Assert.DoesNotContain(candy, p => p.StartsWith("a_18", StringComparison.Ordinal));
    }

    [Fact]
    public void A_missing_sprite_draws_nothing_except_for_the_hat_that_falls_back_to_the_default()
    {
        Assert.DoesNotContain(Dress(new TamerOutfit(0, 0, 4002, 0, 0, 0, 0, 0)).Parts, p => p.StartsWith("a_17", StringComparison.Ordinal));
        Assert.Equal("a_21_02_00", Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 8002, 0)).Parts[^1]);
    }

    [Fact]
    public void A_costume_replaces_the_body_and_the_clothes_and_brings_its_shadow()
    {
        var (parts, dressed) = Dress(new TamerOutfit(2001, 3001, 4001, 5001, 6001, 7001, 8001, 7519));

        Assert.Equal(["a_22_02_19"], parts);                           // per tamer: a_22_%0.2d_19 of tamer 2
        Assert.Equal(TamerPart.Shadow, dressed.Parts[0]);
    }

    [Fact]
    public void A_costume_whose_sprite_is_missing_leaves_the_body_alone()
    {
        Assert.Equal(["body"], Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 0, 7601)).Parts);      // a_23_02_01 is not in the pack
    }

    [Fact]
    public void An_invisible_costume_is_the_body_and_its_clothes_and_an_unknown_one_draws_nothing()
    {
        Assert.Equal(Dress(default).Parts, Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 0, 7526)).Parts);
        var (parts, dressed) = Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 0, 7999));
        Assert.Empty(parts);
        Assert.Empty(dressed.Parts);                                    // not even the shadow
    }

    [Fact]
    public void Costume_modes_5_6_and_10_draw_the_hands_the_body_the_costume_and_their_overlay()
    {
        Assert.Equal(["a_18_02_00", "body", "a_22_00_01", "a_22_02_01"], Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 0, 7501)).Parts);
        Assert.Equal(["a_18_02_00", "body", "a_22_00_02", "a_21_02_00"], Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 0, 7502)).Parts);
        Assert.Equal(["a_18_02_00", "body", "a_23_00_99", "a_21_02_01"], Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 8001, 7700)).Parts);
    }

    [Fact]
    public void Gloves_with_an_effect_put_it_behind_the_shoes_and_after_the_hat()
    {
        var parts = Dress(new TamerOutfit(0, 0, 0, 5009, 0, 0, 0, 0, RawGloves: 5009)).Parts;

        Assert.Equal(["body", "gloves behind", "a_15_02_00"], parts[..3]);
        Assert.Equal(["a_21_02_00", "gloves in front"], parts[^2..]);
    }

    [Fact]
    public void A_costume_puts_the_glove_effects_around_everything_but_mode_9_leaves_them_out()
    {
        var (parts, dressed) = Dress(new TamerOutfit(0, 0, 0, 5009, 0, 0, 0, 7519, RawGloves: 5009));
        Assert.Equal(["gloves behind", "a_22_02_19", "gloves in front"], parts);
        Assert.Equal([TamerPartKind.GlovesBack, TamerPartKind.Shadow], dressed.Parts.Take(2).Select(p => p.Kind));   // ✅ before the shadow
        Assert.Equal(5009, dressed.Gloves?.ItemId);

        Assert.DoesNotContain("gloves behind", Dress(new TamerOutfit(0, 0, 0, 5009, 0, 0, 0, 7601, RawGloves: 5009)).Parts);
        Assert.Empty(Dress(new TamerOutfit(0, 0, 0, 5009, 0, 0, 0, 7999, RawGloves: 5009)).Parts);    // unknown costume: nothing at all
    }

    [Fact]
    public void A_glove_id_the_table_does_not_know_has_no_effect()
    {
        Assert.Null(Dress(new TamerOutfit(0, 0, 0, 0, 0, 0, 0, 0, RawGloves: 123456)).Dressed.Gloves);
    }

    private static CharacterDataPacket Wearing(params (int Slot, uint Id)[] items)
    {
        var data = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]);
        var tail = data.TailEquipment.ToArray();
        foreach (var (slot, id) in items)
            tail[slot] = ItemData.Empty with { Uid = 1, ItemId = id };
        return data with { TailEquipment = tail };
    }

    [Fact]
    public void The_outfit_reads_tail_slots_2_to_9_and_reduces_ids_above_each_limit()
    {
        var outfit = TamerOutfit.Of(Wearing((2, 2001), (3, 30_010_101), (8, 8001), (9, 75_190_000)));

        Assert.Equal(new TamerOutfit(2001, 3001, 0, 0, 0, 0, 8001, 7519, RawCostume: 75_190_000), outfit);
        // the hat limit is 80 010 100: 80 010 000 itself is not reduced
        Assert.Equal(80_010_000, TamerOutfit.Of(Wearing((8, 80_010_000))).Hat);
    }

    [Fact]
    public void The_wings_floating_effect_and_emblem_are_tail_slots_17_to_19_read_raw()
    {
        var outfit = TamerOutfit.Of(Wearing((5, 50_090_000), (17, 9300), (18, 9706), (19, 9673)));

        Assert.Equal((9300, 9706, 9673), (outfit.Wings, outfit.Floating, outfit.Emblem));
        Assert.Equal((5009, 50_090_000), (outfit.Gloves, outfit.RawGloves));
    }

    [Theory]
    [InlineData(uint.MaxValue)]
    [InlineData(0x80000000u)]
    [InlineData(0x7fffffffu)]
    public void Hostile_ids_do_not_throw_and_dress_nothing_unknown(uint id)
    {
        var outfit = TamerOutfit.Of(Wearing((2, id), (3, id), (4, id), (5, id), (6, id), (7, id), (8, id), (9, id)));

        var (parts, _) = Dress(outfit);
        Assert.Empty(parts);                                // an unknown costume draws nothing
        Assert.NotNull(Dress(outfit with { Costume = 0 }).Parts);
    }

    [Fact]
    public void The_avatar_table_rejects_short_rows_and_text_in_number_columns()
    {
        Tables(["1", "2001", "15"]).ThrowsMessage("3 columns");
        Tables(["1", "x", "15", "s", "0", "1", "0", "1", "a", "0", "0", "0"]).ThrowsMessage("column 1");
        Tables(["1", "2001", "15", "s", "0", "yes", "0", "1", "a", "0", "0", "0"]).ThrowsMessage("column 5");
        Assert.Equal(0, AvatarTable.From(new Dictionary<string, IReadOnlyList<string[]>>()).Count);
        Assert.Null(Table.Find(AvatarTable.Shirt, 2001));                  // a socks id is not a shirt
        Assert.Equal(Rows.Length, Table.Count);
    }

    private static Action Tables(string[] row) =>
        () => AvatarTable.From(new Dictionary<string, IReadOnlyList<string[]>> { ["Avatar"] = new[] { row } });

    [Theory]
    [InlineData("Sprite\\a_22_%0.2d_19.spr", 1, "Sprite\\a_22_01_19.spr")]
    [InlineData("%0.2d", 12, "12")]
    [InlineData("%0.2d", 123, "123")]
    [InlineData("%5.3d", 7, "  007")]
    [InlineData("%.2d", -3, "-03")]
    public void The_precision_of_d_is_the_least_number_of_digits(string format, int value, string expected) =>
        Assert.Equal(expected, PrintfFormat.Format(format, value));
}

internal static class ActionAssert
{
    public static void ThrowsMessage(this Action action, string part) =>
        Assert.Contains(part, Assert.Throws<InvalidDataException>(action).Message);
}
