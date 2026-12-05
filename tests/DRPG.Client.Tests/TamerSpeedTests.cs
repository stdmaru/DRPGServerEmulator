using DRPG.Client.Features.Field;
using DRPG.Client.World;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Tests;

/// <summary>F3: the speed costume (✅ <c>0x00b4d290</c> lines 350-386, CostumeSet = tail slot 9 of <c>0x02</c>).</summary>
public sealed class TamerSpeedTests
{
    private const long Now = 1_800_000_000;

    private static CharacterDataPacket Wearing(uint itemId, uint amount = 1)
    {
        var data = ClientPacket.Parse<CharacterDataPacket>(new byte[CharacterDataPacket.Length.Min]);
        var tail = data.TailEquipment.ToArray();
        tail[TamerSpeed.CostumeSlot] = ItemData.Empty with { Uid = 1, ItemId = itemId, Amount = amount };
        return data with { TailEquipment = tail };
    }

    [Theory]
    [InlineData(7529u)]     // Luxury "The Emperor's New Clothes" Costume
    [InlineData(7531u)]     // Rash Guard (Male)
    [InlineData(7532u)]
    [InlineData(23753u)]    // Swift Legs [7 Days] X
    [InlineData(24579u)]    // Swift Legs (S)
    [InlineData(24599u)]
    [InlineData(75_290_000u)]   // 7529 in the top digits
    public void These_costumes_always_run_fast(uint id) =>
        Assert.Equal(MoveState.Fast, TamerSpeed.StateFor(Wearing(id), Now));

    [Theory]
    [InlineData(0u)]
    [InlineData(7528u)]     // a costume without speed
    [InlineData(7530u)]
    [InlineData(7533u)]
    [InlineData(24580u)]
    public void Other_costumes_run(uint id) =>
        Assert.Equal(MoveState.Run, TamerSpeed.StateFor(Wearing(id), Now));

    [Fact]
    public void Timed_costumes_run_fast_until_their_expiry()
    {
        // ✅ 7601..7999: fast while expiry − server now ≥ 1
        Assert.Equal(MoveState.Fast, TamerSpeed.StateFor(Wearing(7601, (uint)(Now + 1)), Now));
        Assert.Equal(MoveState.Run, TamerSpeed.StateFor(Wearing(7601, (uint)Now), Now));
        Assert.Equal(MoveState.Run, TamerSpeed.StateFor(Wearing(7620, (uint)(Now - 50)), Now));
        // a permanent record carries Amount = 1 at +12: it reads as long expired
        Assert.Equal(MoveState.Run, TamerSpeed.StateFor(Wearing(7601, 1), Now));
        // ✅ 7610..7615 never run fast
        Assert.Equal(MoveState.Run, TamerSpeed.StateFor(Wearing(7612, (uint)(Now + 1000)), Now));
        Assert.Equal(MoveState.Fast, TamerSpeed.StateFor(Wearing(7999, (uint)(Now + 1000)), Now));
        Assert.Equal(MoveState.Run, TamerSpeed.StateFor(Wearing(8000, (uint)(Now + 1000)), Now));
    }

    [Theory]
    [InlineData(uint.MaxValue, uint.MaxValue)]
    [InlineData(0x80000000u, 0u)]
    [InlineData(7700u, uint.MaxValue)]
    public void Hostile_records_do_not_throw(uint id, uint amount) =>
        Assert.True(TamerSpeed.StateFor(Wearing(id, amount), Now) is MoveState.Run or MoveState.Fast);

    [Fact]
    public void A_click_with_a_speed_costume_runs_the_tamer_fast_and_queues_the_state()
    {
        using var field = new FieldFixture(FieldFixture.Open(10, 10), new Cell(2, 2), tamerSpeed: () => MoveState.Fast);
        field.Actions.PressGround(new Cell(6, 2));
        Assert.Equal(MoveState.Fast, field.Tamer.State);

        using var plain = new FieldFixture(FieldFixture.Open(10, 10), new Cell(2, 2));
        plain.Actions.PressGround(new Cell(6, 2));
        Assert.Equal(MoveState.Run, plain.Tamer.State);
    }

    [Fact]
    public void The_queue_keeps_the_state_of_the_last_click()
    {
        var queue = new MovePacketQueue();
        queue.Enqueue(new Cell(1, 1), MoveState.Fast);
        Assert.True(queue.TryDequeue(0, out var cell, out var state));
        Assert.Equal((new Cell(1, 1), MoveState.Fast), (cell, state));
    }
}
