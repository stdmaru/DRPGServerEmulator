using DRPG.Client.Scenes;
using DRPG.Shared.Packets.Channel;

namespace DRPG.Client.Tests;

/// <summary>F4: the win/lose line of the character select (✅ <c>0x00b47350</c> / <c>0x00b31c00</c>).</summary>
public sealed class CharacterSelectRecordTests
{
    private static CharacterListSlot Slot(int battles, int wins) =>
        new(10, 1, "TamerA", 1, 10, 10, 10, 1, "Gigimon", battles, wins, 0, 0x4F, 100);

    [Fact]
    public void Losses_are_total_minus_wins_not_the_total()
    {
        var (wins, losses, rate) = CharacterSelectScene.Record(Slot(battles: 10, wins: 7));
        Assert.Equal(7, wins);
        Assert.Equal(3, losses);
        Assert.Equal(70f, (float)rate);
    }

    [Fact]
    public void No_battles_gives_zero_rate()
    {
        var (wins, losses, rate) = CharacterSelectScene.Record(Slot(battles: 0, wins: 0));
        Assert.Equal((0, 0, 0.0), (wins, losses, rate));
    }

    [Fact]
    public void Rate_is_computed_in_float_like_the_original()
    {
        var (_, _, rate) = CharacterSelectScene.Record(Slot(battles: 3, wins: 1));
        Assert.Equal((double)(1f / 3f * 100.0f), rate);
    }

    [Theory]
    [InlineData(5, 9)]                          // more wins than battles: negative losses, no clamp
    [InlineData(int.MinValue, int.MaxValue)]    // hostile list: must not throw
    [InlineData(-1, -1)]
    public void Hostile_counts_do_not_throw(int battles, int wins)
    {
        var (w, l, _) = CharacterSelectScene.Record(Slot(battles, wins));
        Assert.Equal(wins, w);
        Assert.Equal(unchecked(battles - wins), l);
    }
}
