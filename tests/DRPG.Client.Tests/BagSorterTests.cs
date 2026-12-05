using DRPG.Client.Features.Inventory;
using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Tests;

/// <summary>✅ <c>0x00ae3820</c>: the bag's auto-sort and its refusals.</summary>
public sealed class BagSorterTests : IDisposable
{
    private readonly SceneFixture _fixture = new();
    private readonly List<(string Text, byte Red, byte Green, byte Blue)> _said = [];
    private readonly List<SortBagRequest> _sent = [];
    private readonly BagSorter _sorter;

    public BagSorterTests()
    {
        var texts = new TextAttach();
        texts.AddTableRows([[$"{BagSorter.BlockedText}", "Blocked"], [$"{BagSorter.WaitText}", "Wait %.1f"]]);
        _sorter = new BagSorter(_fixture.Windows, texts, (text, r, g, b) => _said.Add((text, r, g, b)), _sent.Add);
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void A_sort_sends_the_bag_and_keeps_the_time()
    {
        _sorter.Sort(InventoryWindow.ItemPage, 5_000);
        _sorter.Sort(InventoryWindow.CardPage, 6_001);

        Assert.Equal([new SortBagRequest(SortBagRequest.ItemBag), new SortBagRequest(SortBagRequest.CardBag)], _sent);
        Assert.Equal(6_001ul, _sorter.LastSortMs);
        Assert.Empty(_said);
    }

    [Fact]
    public void Within_a_second_it_says_how_long_is_left_and_sends_nothing()
    {
        _sorter.Sort(InventoryWindow.ItemPage, 5_000);
        Assert.True(_sorter.CoolingDown(5_400));

        _sorter.Sort(InventoryWindow.ItemPage, 5_400);

        Assert.Single(_sent);
        Assert.Equal([("Wait 0.6", (byte)0x7d, (byte)0xbc, (byte)0xf0)], _said);
        Assert.Equal(5_000ul, _sorter.LastSortMs);                         // ✅ a refused sort keeps the old time
        Assert.True(_sorter.CoolingDown(6_000));
        Assert.False(_sorter.CoolingDown(6_001));
    }

    [Fact]
    public void A_blocking_window_refuses_in_yellow()
    {
        var blocking = new TestWindow(0x16);
        _fixture.Windows.Register(blocking);
        _fixture.Windows.Open(0x16);

        _sorter.Sort(InventoryWindow.ItemPage, 5_000);

        Assert.Empty(_sent);
        Assert.Equal([("Blocked", (byte)0xff, (byte)0xff, (byte)0)], _said);
        Assert.Null(_sorter.LastSortMs);
    }

    private sealed class TestWindow(int id) : GameWindow(id)
    {
        public override void Frame(DRPG.Engine.Rendering.IRenderer renderer, MouseState mouse, ulong nowMs) { }
    }
}
