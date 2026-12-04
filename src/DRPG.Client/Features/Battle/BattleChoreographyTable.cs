using System.IO.Compression;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>What a choreography step does (tools/re/extract_battle_choreography.py).</summary>
public enum ChoreographyAction : byte
{
    /// <summary>✅ <c>0x00a1b670</c>: starts effect <see cref="ChoreographyEvent.A"/> at an anchor + (C, D), direction E.</summary>
    Effect = 0,

    /// <summary>✅ <c>0x00a18890</c>: plays sound A.</summary>
    Sound = 1,

    /// <summary>✅ <c>0x007f3b00</c>: the impact, the targets show effect A.</summary>
    Impact = 2,

    /// <summary>✅ <c>+0x168</c>: world X = X at the start of the animation + A.</summary>
    MoveX = 3,

    /// <summary>✅ <c>+0x16c</c>: world Y = Y at the start of the animation + A.</summary>
    MoveY = 4,

    /// <summary>✅ <c>[0x01158534]+0x18394</c>: the battle screen darkening on (A ≠ 0) or off.</summary>
    DimOn = 5,

    /// <summary>✅ <c>[0x01158534]+0x18397</c>: darkening level A.</summary>
    DimLevel = 6,

    /// <summary>✅ <c>0x0085e8e0</c>: the digimon jumps to an anchor cell + (C, D).</summary>
    Teleport = 7,
}

/// <summary>
/// One step of a species' choreography. <see cref="Steps"/>: 1 = on the first step of the frame, 2 = on its later steps, 3 = on
/// every step. <see cref="Anchors"/> = X anchor · 8 + Y anchor: 0 the digimon's position at the start of the animation, 1..5 the
/// attack cell of target 0..4 (<c>+0x212</c>/<c>+0x21c</c>), 6 fixed, 7 the home slot (<c>+0x20a</c>/<c>+0x20c</c>).
/// </summary>
public readonly record struct ChoreographyEvent(byte Frame, byte Steps, ChoreographyAction Action, int A, byte Anchors, int C, int D, byte E);

/// <summary>
/// ✅ The per-species choreography of the attack (<c>0x007f55d0</c>), skill 1 (<c>0x007ff330</c>) and skill 2 (<c>0x0082a030</c>),
/// extracted from the binary by <c>tools/re/extract_battle_choreography.py</c> (embedded <c>battle-choreography.bin</c>, zlib):
/// for each species (1..0x44c), direction (3, 7) and value of <c>rand() % 2</c> (0, 1), the steps in frame order.
/// A missing entry (≈1 % of the cases, code the extractor does not follow) is null.
/// </summary>
public sealed class BattleChoreographyTable
{
    public const string ResourceName = "battle-choreography.bin";
    private const int SpeciesCount = 0x44c;
    private const ushort Missing = 0xffff;

    private readonly ChoreographyEvent[][] _timelines;
    private readonly ushort[] _index;

    private BattleChoreographyTable(ChoreographyEvent[][] timelines, ushort[] index)
    {
        _timelines = timelines;
        _index = index;
    }

    public static BattleChoreographyTable Instance { get; } = Load();

    /// <summary>0 = attack, 1 = skill 1, 2 = skill 2.</summary>
    public IReadOnlyList<ChoreographyEvent>? Find(int function, int species, Direction direction, int roll)
    {
        if (species is < 1 or > SpeciesCount || function is < 0 or > 2)
            return null;
        int dir = direction == Direction.NorthWest ? 0 : 1;
        int slot = ((function * SpeciesCount + species - 1) * 2 + dir) * 2 + (roll & 1);
        ushort id = _index[slot];
        return id == Missing ? null : _timelines[id];
    }

    private static BattleChoreographyTable Load()
    {
        using var stream = typeof(BattleChoreographyTable).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded");
        using var zlib = new ZLibStream(stream, CompressionMode.Decompress);
        using var buffer = new MemoryStream();
        zlib.CopyTo(buffer);
        var reader = new BinaryReader(new MemoryStream(buffer.ToArray()));
        if (new string(reader.ReadChars(8)) != "DRPGCHO1")
            throw new InvalidDataException($"{ResourceName}: bad magic");
        int count = reader.ReadUInt16();
        var timelines = new ChoreographyEvent[count][];
        for (int t = 0; t < count; t++)
        {
            var events = new ChoreographyEvent[reader.ReadUInt16()];
            for (int e = 0; e < events.Length; e++)
            {
                events[e] = new ChoreographyEvent(reader.ReadByte(), reader.ReadByte(), (ChoreographyAction)reader.ReadByte(),
                    reader.ReadInt32(), reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadByte());
            }
            timelines[t] = events;
        }
        var index = new ushort[3 * SpeciesCount * 2 * 2];
        for (int i = 0; i < index.Length; i++)
            index[i] = reader.ReadUInt16();
        return new BattleChoreographyTable(timelines, index);
    }
}
