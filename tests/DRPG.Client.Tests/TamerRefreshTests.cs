using DRPG.Client.Data;
using DRPG.Client.Features.Tamer;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>✅ <c>S2C 0xB1</c> applied by <c>0x00b5c170</c>: its messages and the tamer dressed again.</summary>
public sealed class TamerRefreshTests
{
    private static CharacterDataPacket Tamer() =>
        ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min])
            with { TamerId = 1, TamerClass = 1, Level = 10, Fame = 50, Exp = 100 };

    private static TextAttach Texts()
    {
        var texts = new TextAttach();
        texts.AddTableRows(
        [
            [$"{TamerHandlers.FameUpText}", "Fame +%d"], [$"{TamerHandlers.FameDownText}", "Fame -%d"],
            [$"{TamerHandlers.ExpText}", "EXP %d"], [$"{TamerHandlers.LevelText}", "Level up"],
            [$"{TamerHandlers.ClassText}", "Class %s"], [$"{TamerHandlers.ClassNamesText}", "Zero†Rookie†Veteran"],
        ]);
        return texts;
    }

    private static TamerRefreshPacket Refresh(byte tamerClass, ushort level, int fame, int exp) =>
        TamerRefreshPacket.Of(level, exp, 0, tamerClass, fame);

    [Fact]
    public void What_went_up_is_printed_in_the_order_of_0x00b5c170()
    {
        var lines = TamerHandlers.Messages(Tamer(), Refresh(2, 11, 60, 130), Texts());

        Assert.Equal(
        [
            ("Fame +10", (byte)0xa4, (byte)0xe5, (byte)0xc5),
            ("EXP 30", (byte)0xa4, (byte)0xe5, (byte)0xc5),
            ("Level up", (byte)0xa4, (byte)0xe5, (byte)0xc5),
            ("Class Veteran", (byte)0x7d, (byte)0xbc, (byte)0xf0),
        ], lines);
    }

    [Fact]
    public void Fame_that_went_down_is_printed_and_nothing_else_that_did_not_go_up()
    {
        var lines = TamerHandlers.Messages(Tamer(), Refresh(1, 10, 45, 90), Texts());

        Assert.Equal([("Fame -5", (byte)0xa4, (byte)0xe5, (byte)0xc5)], lines);
    }

    [Fact]
    public void The_same_values_print_nothing() => Assert.Empty(TamerHandlers.Messages(Tamer(), Refresh(1, 10, 50, 100), Texts()));

    [Fact]
    public void New_clothes_dress_the_tamer_again_over_the_same_body()
    {
        using var sprites = new RecordingSprites();
        var tamer = Tamer();
        var party = FieldParty.Of(tamer, sprites, new Random(0));
        var body = party.TamerDoll!.Body;
        var animation = party.TamerAnimation;

        party.Redress(tamer, sprites);
        Assert.Single(sprites.Opened);                                     // the same outfit changes nothing

        tamer.TailEquipment[TamerOutfit.FirstTailSlot + 4] = ItemData.Empty with { Uid = 3, ItemId = 777 };   // a shirt
        party.Redress(tamer, sprites);

        Assert.Equal(2, sprites.Opened.Count);
        Assert.Equal(777, sprites.Opened[1].Outfit.Shirt);
        Assert.Same(body, sprites.Opened[1].Body);
        Assert.Same(body, party.TamerDoll!.Body);
        Assert.Same(animation, party.TamerAnimation);
    }

    [Fact]
    public void A_new_aura_changes_the_aura_and_leaves_the_doll()
    {
        using var sprites = new RecordingSprites();
        var tamer = Tamer();
        var party = FieldParty.Of(tamer, sprites, new Random(0));
        var doll = party.TamerDoll;
        Assert.Null(party.Aura);

        tamer.TailEquipment[TamerOutfit.AuraTailSlot] = ItemData.Empty with { Uid = 4, ItemId = 0x193 };
        party.Redress(tamer, sprites);

        Assert.NotNull(party.Aura);
        Assert.Same(doll, party.TamerDoll);
        Assert.Single(sprites.Opened);
    }

    /// <summary>The fake install's tamers (<see cref="AnimatedSprites"/>), recording each dressing; every effect is one frame.</summary>
    private sealed class RecordingSprites : IFieldSprites, IDisposable
    {
        private readonly SceneFixture _fixture = new();
        private readonly AnimatedSprites _inner;

        public RecordingSprites() =>
            _inner = new AnimatedSprites(_fixture.Resource, _fixture.Sprites, _fixture.Log.Add, DRPG.Client.Startup.AvatarTable.Empty,
                OutfitEffectTable.Empty);

        public List<(TamerOutfit Outfit, SpriteAnimator? Body)> Opened { get; } = [];

        public SpriteAnimator? OpenDigimon(int species) => null;
        public SpriteAnimator? OpenNpc(string spriteName) => null;

        public TamerDoll? OpenTamer(int tamerId, TamerOutfit outfit = default, SpriteAnimator? body = null)
        {
            Opened.Add((outfit, body));
            return _inner.OpenTamer(tamerId, outfit, body);
        }

        public IReadOnlyList<ITexture>? OpenEffect(string path) => [new FakeTexture(1, 1)];

        public void Dispose() => _fixture.Dispose();
    }
}
