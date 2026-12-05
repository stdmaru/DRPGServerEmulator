using DRPG.Client.Data;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>F3: the aura of tail slot 0, queued behind the tamer on the field (✅ <c>0x00abade0</c>, <c>0x00a0d340</c>).</summary>
public sealed class TamerAuraTests
{
    /// <summary>Every sprite has <paramref name="frames"/> frames, frame f a texture f + 1 wide.</summary>
    private static Func<string, IReadOnlyList<ITexture>?> Pack(int frames, List<string>? opened = null) => path =>
    {
        opened?.Add(path);
        return Enumerable.Range(0, frames).Select(f => (ITexture)new FakeTexture(f + 1, 1)).ToArray();
    };

    [Theory]
    [InlineData(0x193, 8, "Effect\\effect_aura_1.spr")]
    [InlineData(0x210, 8, "Effect\\effect_aura_1.spr")]
    [InlineData(0x194, 9, "Effect\\effect_aura_2.spr")]
    [InlineData(0x20f, 9, "Effect\\effect_aura_2.spr")]
    [InlineData(0x195, 10, "Effect\\effect_aura_3.spr")]
    [InlineData(0x211, 10, "Effect\\effect_aura_3.spr")]
    [InlineData(0x217, 10, "Effect\\effect_aura_3.spr")]
    [InlineData(0x26ac, 0xd, "Effect\\effect_aura_6.spr")]
    [InlineData(0x22b, 0xe, "Effect\\effect_aura_7.spr")]
    [InlineData(0x239, 0xf, "Effect\\effect_aura_8.spr")]
    [InlineData(0x26ad, 0x10, "Effect\\effect_aura_9.spr")]
    [InlineData(0x26ae, 0x11, "Effect\\effect_aura_10.spr")]
    [InlineData(0x26af, 0x12, "Effect\\effect_aura_11.spr")]
    [InlineData(0x242, 0x13, "Effect\\effect_aura_12.spr")]
    [InlineData(0x26b0, 0x14, "Effect\\effect_aura_13.spr")]
    [InlineData(0x23aa, 0x15, "Effect\\effect_aura_21.spr")]
    [InlineData(0x5cc7, 0x15, "Effect\\effect_aura_21.spr")]
    [InlineData(0x23a1, 0x16, "Effect\\effect_aura_22.spr")]
    [InlineData(0x2ce, 0x17, "Effect\\effect_aura_23.spr")]
    [InlineData(0x26ba, 0x17, "Effect\\effect_aura_23.spr")]
    [InlineData(0x238f, 0x18, "Effect\\effect_aura_24.spr")]
    [InlineData(0x238d, 0x19, "Effect\\effect_aura_25.spr")]
    [InlineData(0x238e, 0x19, "Effect\\effect_aura_25.spr")]
    public void Each_aura_id_has_its_queue_type_and_sprite(int item, int type, string sprite)
    {
        Assert.Equal(type, TamerAura.Type(item));
        Assert.Equal(sprite, TamerAura.SpritePath(item));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0x192)]
    [InlineData(0x218)]
    [InlineData(0x196)]                                                       // aura_4 / aura_5 are loaded, but no id reaches them
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void Any_other_id_is_no_aura(int item)
    {
        Assert.Equal(0, TamerAura.Type(item));
        Assert.Null(TamerAura.SpritePath(item));
        var opened = new List<string>();
        Assert.Null(TamerAura.Open(item, Pack(4, opened)));
        Assert.Empty(opened);
    }

    [Fact]
    public void A_missing_or_empty_sprite_draws_nothing()
    {
        Assert.Null(TamerAura.Open(0x193, _ => null));
        Assert.Null(TamerAura.Open(0x193, Pack(0)));
    }

    [Fact]
    public void It_draws_additively_160_left_and_165_up_by_the_step_modulo_the_frames()
    {
        var aura = TamerAura.Open(0x193, Pack(3))!;
        var renderer = new FakeRenderer();
        aura.Draw(renderer, 400, 300, step: 7, SpriteOptions.Default);                // 7 % 3 = 1
        var draw = Assert.Single(renderer.Draws);
        Assert.Equal((2, 240, 135, true), (draw.Texture.Width, draw.X, draw.Y, draw.Additive));
    }

    [Fact]
    public void It_sorts_165_above_the_tamer_except_aura_2_at_its_feet()
    {
        Assert.Equal(135, TamerAura.SortY(0x193, 300));
        Assert.Equal(300, TamerAura.SortY(0x194, 300));
        Assert.Equal(300, TamerAura.SortY(0x20f, 300));
    }

    [Fact]
    public void Aura_2_queued_before_the_tamer_at_the_same_y_stays_behind_it()
    {
        var queue = new List<DrawItem>();
        var drawer = new EntityDrawer(SpriteOptions.Default, mapId: 0);
        drawer.QueueAura(queue, TamerAura.Open(0x194, Pack(1))!, 100, 300, () => 0);
        var tamer = new DrawItem(300, new FakeTexture(50, 1), 0, 0);
        queue.Add(tamer);
        FieldMap.Sort(queue);
        Assert.Equal(tamer, queue[1]);
    }

    [Fact]
    public void The_field_party_reads_tail_slot_0_and_queues_the_aura_by_the_tamer()
    {
        var data = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]);
        var tail = data.TailEquipment.ToArray();
        tail[TamerOutfit.AuraTailSlot] = ItemData.Empty with { Uid = 1, ItemId = 0x26ac };
        data = data with { TamerId = 5, X = 3, Y = 4, TailEquipment = tail };
        Assert.Equal(0x26ac, TamerOutfit.Of(data).Aura);

        var party = FieldParty.Of(data, new AuraSprites(), new Random(0));
        Assert.Equal(0x26ac, party.Aura?.Item);
        var queue = new List<DrawItem>();
        party.QueueDraw(queue, 0, 0, new EntityDrawer(SpriteOptions.Default, mapId: 0));
        var item = Assert.Single(queue);
        Assert.Equal(party.Tamer.WorldY - TamerAura.OffsetY, item.Y);
        var renderer = new FakeRenderer();
        item.Custom!(renderer, item.X, item.DrawY);
        var draw = Assert.Single(renderer.Draws);
        Assert.Equal((party.Tamer.WorldX - 160, party.Tamer.WorldY - 165), (draw.X, draw.Y));
    }

    [Fact]
    public void A_tamer_without_an_aura_queues_none()
    {
        var data = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]) with { TamerId = 5 };
        var party = FieldParty.Of(data, new AuraSprites(), new Random(0));
        Assert.Null(party.Aura);
        var queue = new List<DrawItem>();
        party.QueueDraw(queue, 0, 0, new EntityDrawer(SpriteOptions.Default, mapId: 0));
        Assert.Empty(queue);
    }

    private sealed class AuraSprites : IFieldSprites
    {
        public SpriteAnimator? OpenDigimon(int species) => null;
        public SpriteAnimator? OpenNpc(string spriteName) => null;
        public TamerDoll? OpenTamer(int tamerId, TamerOutfit outfit = default, SpriteAnimator? body = null) => null;
        public IReadOnlyList<ITexture>? OpenEffect(string path) => Pack(2)(path);
    }
}
