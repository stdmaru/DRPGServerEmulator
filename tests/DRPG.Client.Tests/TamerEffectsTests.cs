using DRPG.Client.Data;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Engine.Rendering;
using DRPG.Shared.Formats.Sprite;

namespace DRPG.Client.Tests;

/// <summary>F3: the wings, floating effects, emblems and glove effects of the paper doll (✅ <c>0x0099fb90</c>).</summary>
public sealed class TamerEffectsTests
{
    private const int Emblem = 500, Floating = 700, Wings = 300;

    // sprite i, frame f is a texture (10·(i+1) + f) wide
    private const string Text = """
        # a comment
        sprite 0 Effect\a.spr
        sprite 1 Effect\b c.spr
        sprite 2 Effect\wing.spr
        sprite 3 Effect\old.spr
        draw FloatBehindEmblem 700 F 0 -1 -1 plain 32
        draw EmblemBack 500 E 1 -10 -20 5 16
        draw FloatBehindWings 700 F 0 -2 -2 plain 32
        draw FloatBack 700 F 0 0 0 plain 32
        draw WingsBack 300 W 2 5 5 15 32
        draw EmblemFront 500 2 1 0 0 2 16
        draw FloatFront 700 F 0 1 1 -1 16 alone
        draw FloatFront 700 F 0 2 2 14 32
        draw WingsFront 300 W 2 6 6 3 32
        oldwing 300 0 4 3 5 16
        oldwing 300 1 4 3 plain 32
        wrap F 700 0
        wrap E 500 1
        wrap W 300 2
        """;

    private static readonly OutfitEffectTable Table = OutfitEffectTable.Parse(Text.Replace("\r", ""));

    private static readonly Dictionary<string, (int Index, int Frames)> Sprites = new()
    {
        ["Effect\\a.spr"] = (0, 4), ["Effect\\b c.spr"] = (1, 3), ["Effect\\wing.spr"] = (2, 6), ["Effect\\old.spr"] = (3, 16),
        ["Sprite\\a_hand_candy.spr"] = (4, 16), ["Effect\\a_hand_candy_eff.spr"] = (5, 16), ["Effect\\big_eff.spr"] = (6, 16),
    };

    private static IReadOnlyList<ITexture>? Open(string path) =>
        Sprites.TryGetValue(path, out var sprite)
            ? Enumerable.Range(0, sprite.Frames).Select(f => (ITexture)new FakeTexture(10 * (sprite.Index + 1) + f, 1)).ToArray()
            : null;

    private static TamerEffects Effects(int emblem = 0, int floating = 0, int wings = 0, int costume = 0, AvatarRow? gloves = null,
        Func<string, IReadOnlyList<ITexture>?>? open = null) =>
        new(Table, emblem, floating, wings, costume, gloves, open ?? Open, _ => null);

    /// <summary>Each draw as (sprite, frame, x, y, how): plain, additive, alpha N, inverse N.</summary>
    private static List<(int Sprite, int Frame, int X, int Y, string How)> Drawn(FakeRenderer renderer) =>
        renderer.Draws.Select(d => (d.Texture.Width / 10 - 1, d.Texture.Width % 10, d.X, d.Y, How(d))).ToList();

    private static string How(FakeRenderer.DrawCall d) =>
        d.Additive ? "additive"
        : d.InverseMultiply != 0 ? $"inverse {d.InverseMultiply}"
        : d.Alpha != IRenderer.OpaqueAlpha ? $"alpha {d.Alpha}"
        : "plain";

    [Fact]
    public void The_table_reads_every_kind_of_line()
    {
        Assert.Equal(4, Table.SpriteCount);
        Assert.Equal("Effect\\b c.spr", Table.SpritePath(1));                   // a path may hold a space
        Assert.Null(Table.SpritePath(9));
        Assert.Equal(new EffectDraw(EffectFrame.Emblem, 0, 1, -10, -20, 5, 16), Assert.Single(Table.Draws(OutfitLayer.EmblemBack, Emblem)));
        Assert.Equal(new EffectDraw(EffectFrame.Fixed, 2, 1, 0, 0, 2, 16), Assert.Single(Table.Draws(OutfitLayer.EmblemFront, Emblem)));
        Assert.True(Table.Draws(OutfitLayer.FloatFront, Floating)[0].Alone);
        Assert.Equal(EffectDraw.PlainMode, Assert.Single(Table.OldWings(Wings, 1, 4)).Mode);
        Assert.Empty(Table.OldWings(Wings, 1, 5));
        Assert.Equal([2], Table.Wraps(EffectFrame.Wings, Wings));
        Assert.Empty(Table.Draws(OutfitLayer.EmblemBack, 12345));
    }

    [Theory]
    [InlineData("draw Nowhere 1 E 0 0 0 plain 32")]
    [InlineData("draw EmblemBack 1 E 0 0 0")]
    [InlineData("draw EmblemBack 1 Q 0 0 0 plain 32")]
    [InlineData("draw EmblemBack 1 E 0 0 0 multiply 32")]
    [InlineData("sprite x Effect\\a.spr")]
    [InlineData("sprite 1")]
    [InlineData("oldwing 1 0 0 0 5")]
    [InlineData("wrap E 99999999999 1")]
    [InlineData("wrap E 1")]
    [InlineData("bogus 1 2 3")]
    [InlineData(" ")]
    public void A_malformed_line_is_rejected_with_its_number(string line)
    {
        var e = Assert.Throws<InvalidDataException>(() => OutfitEffectTable.Parse("# header\n" + line + "\n"));
        Assert.Contains("line 2", e.Message);
    }

    [Fact]
    public void The_v322_table_is_built_in()
    {
        var table = OutfitEffectTable.V322;

        Assert.Equal(509, table.SpriteCount);
        Assert.Equal("Effect\\effect_buildup_6_L.spr", table.SpritePath(0));
        Assert.Contains(' ', table.SpritePath(127)!);
        Assert.NotEmpty(table.Draws(OutfitLayer.EmblemBack, 9500));
        Assert.NotEmpty(table.OldWings(9300, 0, 0));
        Assert.NotEmpty(table.Wraps(EffectFrame.Floating, 9706));
    }

    [Fact]
    public void The_floating_counter_steps_every_second_step_and_wraps_at_the_frame_count()
    {
        var effects = Effects(floating: Floating);
        var frames = new List<int>();
        for (int i = 0; i < 8; i++)
        {
            effects.Step();
            frames.Add(effects.FloatingFrame);
        }

        Assert.Equal([0, 1, 1, 2, 2, 3, 3, 0], frames);                       // sprite 0 has 4 frames
    }

    [Theory]
    [InlineData(Emblem, new[] { 1, 1, 2, 2, 0 })]                             // every second step, wrapped by the 3 frames of sprite 1
    [InlineData(0x254f, new[] { 1, 2, 3, 4, 5 })]                             // every step, no wrap sprite
    public void The_emblem_counter_steps_by_its_item(int emblem, int[] expected)
    {
        var effects = Effects(emblem: emblem);
        var frames = new List<int>();
        for (int i = 0; i < expected.Length; i++)
        {
            effects.Step();
            frames.Add(effects.EmblemFrame);
        }

        Assert.Equal(expected, frames);
    }

    [Theory]
    [InlineData(Wings, new[] { 1, 2, 3, 4, 5, 0 })]                           // wrapped by the 6 frames of sprite 2
    [InlineData(0x2463, new[] { 2, 4, 6 })]                                   // two frames a step
    [InlineData(0x248b, new[] { 1, 1, 2, 2 })]                                // one step of delay
    public void The_wings_counter_steps_by_its_item(int wings, int[] expected)
    {
        var effects = Effects(wings: wings);
        var frames = new List<int>();
        for (int i = 0; i < expected.Length; i++)
        {
            effects.Step();
            frames.Add(effects.WingsFrame);
        }

        Assert.Equal(expected, frames);
    }

    [Fact]
    public void A_wrap_sprite_the_pack_lacks_holds_the_counter_at_0()
    {
        var effects = Effects(wings: Wings, open: _ => null);
        effects.Step();
        effects.Step();

        Assert.Equal(0, effects.WingsFrame);
    }

    [Fact]
    public void The_layers_are_drawn_in_the_original_order_with_their_blends()
    {
        var renderer = new FakeRenderer();
        var effects = Effects(Emblem, Floating, Wings);

        effects.DrawBack(renderer, 100, 200, bodyFrame: 5, direction: 4, SpriteOptions.Default);
        effects.DrawFront(renderer, 100, 200, bodyFrame: 5, direction: 4, SpriteOptions.Default);

        Assert.Equal(
        [
            (0, 0, 99, 199, "plain"),               // the floating effect behind the emblem
            (1, 0, 90, 180, "additive"),            // the emblem behind
            (3, 5, -20, 38, "additive"),            // the old wings' back pass, by the body frame at the body's corner
            (0, 0, 100, 200, "plain"),              // the floating effect behind
            (2, 0, 105, 205, "inverse 77"),         // mode 15: the soft add in two passes
            (2, 0, 105, 205, "additive"),
            (1, 2, 100, 200, "inverse 255"),        // the emblem in front, mode 2, a fixed frame
            (3, 5, -20, 38, "plain"),               // the old wings' front pass
            (0, 0, 102, 202, "additive"),           // mode 14 at 32; the "alone" draw is left out
        ], Drawn(renderer));                         // the wings in front are mode 3: nothing
    }

    [Fact]
    public void Without_an_emblem_or_wings_the_floating_effect_draws_its_alone_part()
    {
        var renderer = new FakeRenderer();
        var effects = Effects(floating: Floating);

        effects.DrawBack(renderer, 0, 0, 0, 0, SpriteOptions.Default);
        effects.DrawFront(renderer, 0, 0, 0, 0, SpriteOptions.Default);

        Assert.Equal([(0, 0, 0, 0, "plain"), (0, 0, 1, 1, "alpha 16"), (0, 0, 2, 2, "additive")], Drawn(renderer));
    }

    [Fact]
    public void With_wings_and_no_emblem_the_floating_effect_goes_behind_the_wings()
    {
        var renderer = new FakeRenderer();
        Effects(floating: Floating, wings: Wings).DrawBack(renderer, 0, 0, 0, 7, SpriteOptions.Default);

        Assert.Equal((0, 0, -2, -2, "plain"), Drawn(renderer)[0]);
    }

    [Theory]
    [InlineData(0x1db1)]
    [InlineData(0x1db4)]
    [InlineData(0x1db7)]
    public void A_cycle_costume_hides_the_old_wings(int costume)
    {
        var renderer = new FakeRenderer();
        var effects = Effects(wings: Wings, costume: costume);

        effects.DrawBack(renderer, 0, 0, 0, 4, SpriteOptions.Default);
        effects.DrawFront(renderer, 0, 0, 0, 4, SpriteOptions.Default);

        Assert.DoesNotContain(Drawn(renderer), d => d.Sprite == 3);
        Assert.Contains(Drawn(renderer), d => d.Sprite == 2);
    }

    [Fact]
    public void Without_the_alpha_option_the_alpha_mode_draws_plain()
    {
        var renderer = new FakeRenderer();
        TamerEffects.Blend(renderer, new FakeTexture(1, 1), 0, 0, TamerEffects.AlphaMode, 16, SpriteOptions.Default with { Alpha = false });
        TamerEffects.Blend(renderer, new FakeTexture(1, 1), 0, 0, 1, 16, SpriteOptions.Default);     // 1, 3 and 4: nothing
        TamerEffects.Blend(renderer, new FakeTexture(1, 1), 0, 0, 4, 16, SpriteOptions.Default);

        Assert.Equal(IRenderer.OpaqueAlpha, Assert.Single(renderer.Draws).Alpha);
    }

    [Fact]
    public void Effects_whose_frame_is_out_of_range_draw_nothing()
    {
        var renderer = new FakeRenderer();
        // the old wings use the body frame: sprite 3 has 16 frames
        Effects(wings: Wings).DrawBack(renderer, 0, 0, bodyFrame: 99, direction: 4, SpriteOptions.Default);

        Assert.DoesNotContain(Drawn(renderer), d => d.Sprite == 3);
    }

    private static AvatarRow Glove(int item, int mode, string hand = "Sprite\\a_hand_candy", string glow = "Effect\\a_hand_candy_eff", string second = "0") =>
        new(item, AvatarTable.Gloves, true, false, true, "0", mode, hand, glow, second);

    [Fact]
    public void A_glove_effect_draws_the_hand_and_its_glows_by_the_body_frame_at_the_corner()
    {
        var renderer = new FakeRenderer();
        var effects = Effects(gloves: Glove(5009, 3, second: "Effect\\big_eff"));

        effects.DrawGloves(renderer, front: true, 120, 162, bodyFrame: 2, direction: 0, animation: 1, walkStart: 0, SpriteOptions.Default);

        Assert.Equal([(4, 2, 0, 0, "plain"), (5, 2, 0, 0, "additive"), (6, 2, 0, 0, "additive")], Drawn(renderer));
    }

    [Fact]
    public void The_large_gloves_draw_blended_120_px_up_and_left()
    {
        var renderer = new FakeRenderer();
        var effects = Effects(gloves: Glove(0x1393, 3));

        effects.DrawGloves(renderer, front: true, 120, 162, bodyFrame: 0, direction: 0, animation: 1, walkStart: 0, SpriteOptions.Default);

        Assert.Equal([(4, 0, -120, -120, "alpha 16"), (5, 0, -120, -120, "alpha 16")], Drawn(renderer));
    }

    [Fact]
    public void A_mode_4_glove_or_one_without_its_hand_sprite_draws_nothing()
    {
        var opened = new List<string>();
        var renderer = new FakeRenderer();
        Effects(gloves: Glove(5009, 4), open: p => { opened.Add(p); return Open(p); })
            .DrawGloves(renderer, true, 0, 0, 0, 0, 1, 0, SpriteOptions.Default);
        Effects(gloves: Glove(5009, 3, hand: "Sprite\\missing"))
            .DrawGloves(renderer, true, 0, 0, 0, 0, 1, 0, SpriteOptions.Default);

        Assert.Empty(opened);
        Assert.Empty(renderer.Draws);
    }

    [Theory]
    // behind (0x009a6b00): never facing 7; standing only facing 1..3
    [InlineData(false, 5009, 0, 2, 1, true)]
    [InlineData(false, 5009, 0, 0, 1, false)]
    [InlineData(false, 5009, 0, 7, 5, false)]
    // behind while walking: by the frame's distance from the walk start
    [InlineData(false, 5009, 0, 0, 5, true)]
    [InlineData(false, 5009, 3, 0, 5, false)]
    [InlineData(false, 5009, 3, 1, 5, false)]
    [InlineData(false, 0x1393, 3, 1, 5, true)]
    [InlineData(false, 5009, 3, 4, 5, true)]
    [InlineData(false, 0x1393, 3, 4, 5, false)]
    // in front (0x009a6d00): never facing 3; standing not facing 1 or 2
    [InlineData(true, 5009, 0, 3, 1, false)]
    [InlineData(true, 5009, 0, 0, 1, true)]
    [InlineData(true, 5009, 0, 2, 1, false)]
    [InlineData(true, 5009, 3, 0, 5, true)]
    [InlineData(true, 5009, 0, 0, 5, false)]
    [InlineData(true, 0x1393, 3, 2, 5, false)]
    [InlineData(true, 0x1393, 3, 4, 5, true)]
    public void The_glove_effect_shows_by_side_direction_and_walk_frame(bool front, int item, int k, int direction, int animation, bool shows) =>
        Assert.Equal(shows, TamerEffects.GloveShows(front, item, k, direction, animation));

    [Fact]
    public void The_doll_draws_the_effects_around_the_body_from_its_entity_point()
    {
        var renderer = new FakeRenderer();
        var body = new SpriteAnimator(AniFile.Parse(FakeInstall.Ani("a_00.spr", 16)),
            Enumerable.Range(0, 16).Select(_ => (ITexture)new FakeTexture(1, 1)).ToArray(), null, null);
        var dressed = new DressedTamer([TamerPart.Shadow, TamerPart.Body], null, null);
        var doll = new TamerDoll(body, dressed, Effects(emblem: Emblem));

        doll.Draw(renderer, 0, 0, SpriteOptions.Default, mapHasShadow: true);

        Assert.Equal([(1, 0, 110, 142, "additive"), (-1, 1, 0, 0, "plain"), (1, 2, 120, 162, "inverse 255")], Drawn(renderer));
    }
}
