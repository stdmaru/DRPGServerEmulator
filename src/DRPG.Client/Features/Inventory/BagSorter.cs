using DRPG.Client.Text;
using DRPG.Client.Ui;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Inventory;

/// <summary>
/// ✅ The bag's auto-sort (<c>0x00ae3820</c> with a request of kind 0, docs/cliente/janelas.md#inventário-janela-4): refused while one of
/// <see cref="BlockingWindows"/> is open (<see cref="BlockedText"/>) or within a second of the last sort (<see cref="WaitText"/> with the
/// seconds left); otherwise the time is kept (<c>scene+0x3f2c</c>) and <c>C2S 0x148</c> goes out with the bag. The server answers
/// with <c>0xFC</c>.
/// </summary>
public sealed class BagSorter(WindowManager windows, TextAttach texts, Action<string, byte, byte, byte> say, Action<SortBagRequest> send)
{
    /// <summary>✅ <c>0xe8b</c> in yellow (0xff, 0xff, 0); <c>0xe8c</c> with <c>1.0 − elapsed / 1000.0</c> in (0x7d, 0xbc, 0xf0).</summary>
    public const int BlockedText = 0xe8b, WaitText = 0xe8c;

    /// <summary>✅ <c>0x00ae3820</c> (<c>0x00b12db0</c> as well): a sort waits this long after the last one.</summary>
    public const int CooldownMs = 1000;

    /// <summary>✅ <c>0x00ae387b..0x00ae3b6c</c>, in the order it asks <c>0x00b9a230</c>.</summary>
    public static readonly int[] BlockingWindows =
    [
        0x24, 0x3a, 0x35, 0xea, 0xbc, 0xbd, 0xbe, 0xbf, 0x133, 0x13b, 0xa1, 0xcb, 0xdc, 0x7b, 0x107, 0x110, 0x10a, 0x112, 0x117, 0x119,
        0x140, 0x17e, 0x82, 0x176, 0xc6, 0xc9, 0xc8, 0x16, 0x118, 0x11a, 0x190, 0x1b4, 0x1d4,
    ];

    /// <summary>✅ <c>scene+0x3f2c</c>: when the last sort went out (null: never).</summary>
    public ulong? LastSortMs { get; private set; }

    /// <summary>✅ <c>0x00b12db0</c>: within a second of a sort the button is disabled (frame 3).</summary>
    public bool CoolingDown(ulong nowMs) => LastSortMs is { } last && nowMs - last <= CooldownMs;

    /// <summary>✅ <c>0x00ae3820</c>: sorts the card bag (<see cref="InventoryWindow.CardPage"/>) or the item bag.</summary>
    public void Sort(int page, ulong nowMs)
    {
        if (Array.Exists(BlockingWindows, windows.IsOpen))
        {
            say(texts[BlockedText], 0xff, 0xff, 0);
            return;
        }
        if (LastSortMs is { } last && nowMs - last <= CooldownMs)
        {
            double left = 1.0 - (nowMs - last) / 1000.0;
            say(PrintfFormat.Format(texts[WaitText], left), 0x7d, 0xbc, 0xf0);
            return;
        }
        LastSortMs = nowMs;
        send(new SortBagRequest(page == InventoryWindow.CardPage ? SortBagRequest.CardBag : SortBagRequest.ItemBag));
    }
}
