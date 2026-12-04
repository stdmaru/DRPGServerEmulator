using System.IO.Compression;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// One drawn state of an effect: sprite frame (−1 = not drawn), blend, alpha and the screen position
/// <c>x = (owner or spawn X) − camera + XHalves·W/2 + XK</c> (W/H = frame size), likewise y.
/// </summary>
public readonly record struct EffectTimelineRow(short Frame, BattleEffectBlend Blend, byte Alpha, bool XFollowsOwner, sbyte XHalves,
    short XK, bool YFollowsOwner, sbyte YHalves, short YK);

/// <summary>How a timeline is paced.</summary>
public enum EffectTimelinePacing : byte
{
    /// <summary>One row per logic step, whatever the owner's frame delay.</summary>
    Steps = 0,

    /// <summary>
    /// One row per frame advance, each lasting the owner's current <c>.ani</c> frame delay d + 1 steps, the first
    /// d + <see cref="EffectTimeline.FirstExtra"/>.
    /// </summary>
    Advances = 1,

    /// <summary>
    /// ✅ One row per step, recorded for each owner delay 0..5 (<c>0x00a9f6c2</c> re-syncs the speed to the owner's delay, and
    /// some ids rewrite the speed every step). ❓ The delay is the owner's when the effect starts (the original reads it every
    /// step); delays above 5 use 5.
    /// </summary>
    PerDelay = 2,
}

public sealed record EffectTimeline(EffectTimelinePacing Pacing, int FirstExtra, EffectTimelineRow[] Rows);

/// <summary>
/// ✅ The exact step-by-step drawing of the battle effects (<c>tools/re/extract_battle_effect_timelines.py</c>, embedded
/// <c>battle-effect-timelines.bin</c>, zlib): the effect manager's init (<c>0x00a1bf04</c>) once, then update
/// (<c>0x00a9f7ec</c>) and draw (<c>0x00a47e80</c>) every step until update erases it (<c>0x00aa1f30</c>), per id and
/// direction (3, 7) with the sprite's real frame count. ❓ Pairs the extractor cannot record are absent
/// (<see cref="EffectMotion"/> then).
/// </summary>
public sealed class BattleEffectTimelineTable
{
    public const string ResourceName = "battle-effect-timelines.bin";

    /// <summary>The owner delays recorded for <see cref="EffectTimelinePacing.PerDelay"/>.</summary>
    public const int MaxDelay = 5;

    private readonly Dictionary<(int Id, int Direction), EffectTimeline[]> _timelines;

    private BattleEffectTimelineTable(Dictionary<(int, int), EffectTimeline[]> timelines) => _timelines = timelines;

    public static BattleEffectTimelineTable Instance { get; } = Load();

    public int Count => _timelines.Count;

    /// <summary>The timeline of <paramref name="id"/> facing <paramref name="direction"/>, for an owner whose frame delay is
    /// <paramref name="ownerDelay"/> (used by <see cref="EffectTimelinePacing.PerDelay"/> only).</summary>
    public EffectTimeline? Find(int id, Direction direction, int ownerDelay = 2)
    {
        if (!_timelines.TryGetValue((id, direction == Direction.NorthWest ? 3 : 7), out var found))
            return null;
        return found.Length == 1 ? found[0] : found[Math.Clamp(ownerDelay, 0, found.Length - 1)];
    }

    private static BattleEffectTimelineTable Load()
    {
        using var stream = typeof(BattleEffectTimelineTable).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded");
        using var zlib = new ZLibStream(stream, CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        zlib.CopyTo(buffer);
        var reader = new BinaryReader(new MemoryStream(buffer.ToArray()));
        if (new string(reader.ReadChars(8)) != "DRPGETL1")
            throw new InvalidDataException($"{ResourceName}: bad magic");
        int count = reader.ReadInt32();
        var timelines = new Dictionary<(int, int), EffectTimeline[]>(count);
        for (int t = 0; t < count; t++)
        {
            int id = reader.ReadUInt16();
            int direction = reader.ReadByte();
            var pacing = (EffectTimelinePacing)reader.ReadByte();
            int first = reader.ReadByte();
            int runs = reader.ReadUInt16();
            var rows = new List<EffectTimelineRow>();
            for (int r = 0; r < runs; r++)
            {
                int repeat = reader.ReadByte();
                var row = new EffectTimelineRow(reader.ReadInt16(), (BattleEffectBlend)reader.ReadByte(), reader.ReadByte(),
                    reader.ReadByte() == 1, reader.ReadSByte(), reader.ReadInt16(), reader.ReadByte() == 1, reader.ReadSByte(),
                    reader.ReadInt16());
                for (int i = 0; i < repeat; i++)
                    rows.Add(row);
            }
            if (pacing == EffectTimelinePacing.PerDelay)
            {
                if (!timelines.TryGetValue((id, direction), out var byDelay))
                    timelines[(id, direction)] = byDelay = new EffectTimeline[MaxDelay + 1];
                byDelay[first] = new EffectTimeline(pacing, 0, [.. rows]);
            }
            else
            {
                timelines[(id, direction)] = [new EffectTimeline(pacing, first, [.. rows])];
            }
        }
        return new BattleEffectTimelineTable(timelines);
    }
}
