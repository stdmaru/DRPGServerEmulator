using System.Buffers.Binary;
using DRPG.Client.Features.Field;
using DRPG.Client.Startup;
using DRPG.Client.Ui;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;
using Xunit;

namespace DRPG.Client.Tests;

public sealed class QuestNoticeAndExpEventTests : IDisposable
{
    private readonly SceneFixture _scene = new();

    [Fact]
    public void Exp_event_decrypts_with_the_map_seed_and_ignores_year_2038()
    {
        byte[] seed = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16];
        var key = GlobalSessionCipher.DeriveKey(seed);
        byte[] plain = new byte[32];
        plain[0] = 80;                                                                                          // +2000%
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(4, 4), 2026);
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(8, 4), 11);
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(12, 4), 28);
        plain[16] = 0;                                                                                          // normal (not hot)
        plain[17] = 0;                                                                                          // date mode

        var state = ExpEventState.Apply(null, GlobalSessionCipher.EncryptBlocks(key, plain), seed);
        Assert.Equal(new ExpEventState(true, 80, false, 2026, 11, 28, false), state);

        // year 2038 (0x7F6) is ignored
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(4, 4), ExpEventState.IgnoredYear);
        Assert.Same(state, ExpEventState.Apply(state, GlobalSessionCipher.EncryptBlocks(key, plain), seed));

        // sprite index 0 turns the badge off
        plain[0] = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(4, 4), 2026);
        var off = ExpEventState.Apply(state, GlobalSessionCipher.EncryptBlocks(key, plain), seed);
        Assert.False(off!.Active);
    }

    [Fact]
    public void Pop_up_window_table_keeps_only_enabled_rows_and_rejects_malformed_rows()
    {
        var table = PopUpWindowTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["Pop-UpWindow"] = new List<string[]>
            {
                new[] { "22008", "10", "1", "2", "50", "60", "Find Nyang", "Admin Bureau", "1" },
                new[] { "22009", "11", "2", "3", "51", "61", "Disabled Quest", "Nowhere", "0" },
            },
        });
        var row = Assert.Single(table.Rows);
        Assert.Equal((22008, 2, "Find Nyang", "Admin Bureau"), (row.ItemId, row.IconFrame, row.Title, row.Location));

        Assert.Throws<InvalidDataException>(() => PopUpWindowTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["Pop-UpWindow"] = new List<string[]> { new[] { "22008", "10", "1" } },
        }));
    }

    [Fact]
    public void Quest_notice_window_stacks_panels_for_held_items_and_truncates_long_text()
    {
        var table = PopUpWindowTable.From(new Dictionary<string, IReadOnlyList<string[]>>
        {
            ["Pop-UpWindow"] = new List<string[]>
            {
                new[] { "22008", "10", "1", "1", "50", "60", "A very long quest title exceeding twenty five characters", "Admin Bureau", "1" },
                new[] { "24171", "11", "2", "2", "51", "61", "Second Quest", "A very long location name", "1" },
                new[] { "99999", "12", "3", "3", "52", "62", "Not Held", "Elsewhere", "1" },
            },
        });
        var items = new ItemData[InventoryBags.Size];
        for (int i = 0; i < items.Length; i++) items[i] = ItemData.Empty;
        items[0] = ItemData.Empty with { ItemId = 22008, Amount = 1 };
        items[1] = ItemData.Empty with { ItemId = 24171, Amount = 1 };
        var cards = new CardData[InventoryBags.Size];
        for (int i = 0; i < cards.Length; i++) cards[i] = CardData.Empty;
        var inventory = new InventoryDataPacket(new InventoryBags(cards, items));

        var ui = new UiSprites(_scene.Game);
        var tooltips = new Tooltips(ui.Load(Tooltips.PanelSprite), new MessageBox(ui.Load("gui\\dr2_in_000_003.spr"), _scene.Game.Text), _scene.Game.Text);
        var window = new QuestNoticeWindow(_scene.Game, ui, tooltips, table);

        Assert.True(window.Refresh(inventory));
        Assert.Equal(2, window.Panels.Count);
        Assert.True(window.Contains(10, QuestNoticeWindow.BaseY + 10));
        Assert.True(window.Contains(10, QuestNoticeWindow.BaseY - QuestNoticeWindow.StepY + 10));
        Assert.Equal("A very long quest tit...", QuestNoticeWindow.Truncate("A very long quest title exceeding twenty five characters", QuestNoticeWindow.MaxTitleLength));

        window.Open();
        _scene.Renderer.Draws.Clear();
        window.Frame(_scene.Renderer, new MouseState(), 0);
        Assert.Contains(_scene.Renderer.Draws, d => (d.X, d.Y, d.Alpha) == (2, QuestNoticeWindow.BaseY, 0x10));
        Assert.Contains(_scene.Renderer.Draws, d => (d.X, d.Y) == (10, QuestNoticeWindow.BaseY + 19));
        Assert.Contains(_scene.Renderer.Draws, d => (d.X, d.Y) == (2, QuestNoticeWindow.BaseY - QuestNoticeWindow.StepY));
    }

    public void Dispose() => _scene.Dispose();
}
