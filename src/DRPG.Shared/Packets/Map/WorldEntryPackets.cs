using System.Buffers.Binary;
using DRPG.Shared.Protocol;

namespace DRPG.Shared.Packets.Map;

// The packets of the map connection around the world entry (✅ captures.db session 52, connections 87–89; v322 server
// sequence in docs/cliente/cena-jogo.md#sequência-na-rede). The layouts the RE has not read in the client are taken from
// the captures: they are marked ❓.

/// <summary>
/// ✅ 0x0E S2C on the map and global connections (16 B, v322): the seed of the session's AES key (the map seed feeds the
/// <c>0xE6</c> experience event). The client answers with <see cref="SeedHelloEcho"/>.
/// </summary>
public sealed record SeedHelloPacket(byte[] Seed) : ITwoWayPacket<SeedHelloPacket>
{
    public const int SeedBytes = 16;

    public static ushort Opcode => 0x0E;
    public static PacketLength Length => PacketLength.Exact(SeedBytes);

    public static SeedHelloPacket Read(PacketReader r) => new(r.ReadBytes(SeedBytes));

    public void Write(PacketWriter w)
    {
        if (Seed.Length != SeedBytes)
            throw new InvalidOperationException($"the seed has {Seed.Length} bytes, expected {SeedBytes}");
        w.WriteBytes(Seed);
    }
}

/// <summary>✅ 0x0E C2S on the map and global connections (30 B, v322): the seed as received, then 14 zero bytes (❓ the header is 14 B more than the hello).</summary>
public sealed record SeedHelloEcho(byte[] Seed) : ITwoWayPacket<SeedHelloEcho>
{
    public static ushort Opcode => 0x0E;
    public static PacketLength Length => PacketLength.Exact(SeedHelloPacket.SeedBytes + 14);

    public static SeedHelloEcho Read(PacketReader r)
    {
        var seed = r.ReadBytes(SeedHelloPacket.SeedBytes);
        r.Skip(14);
        return new(seed);
    }

    public void Write(PacketWriter w)
    {
        if (Seed.Length != SeedHelloPacket.SeedBytes)
            throw new InvalidOperationException($"the seed has {Seed.Length} bytes, expected {SeedHelloPacket.SeedBytes}");
        w.WriteBytes(Seed);
        w.WriteZeros(14);
    }
}

/// <summary>
/// ✅ 0x49 C2S (18 B, v322): the first request on the map connection, sent three times before <c>0x01</c> in the
/// capture (✅ <c>0x009b5840</c>). ❓ The first byte is 1 in every capture, the rest zero; the server reads nothing.
/// </summary>
public sealed record JoinHandshakeRequest : ITwoWayPacket<JoinHandshakeRequest>
{
    public const int Times = 3;

    public static ushort Opcode => (ushort)MapOpcode.JoinHandshakeReq;
    public static PacketLength Length => PacketLength.Exact(18);

    public static JoinHandshakeRequest Read(PacketReader r)
    {
        r.Skip(18);
        return new();
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8(1);                           // ❓
        w.WriteZeros(17);
    }
}

/// <summary>✅ 0x04 C2S (30 B, v322 <c>0x00abbb20</c>): the 16-byte id of the character (the serial of the <c>0x02</c> packet) and 14 B.</summary>
public sealed record RefreshCharacterInfoRequest(Serial Character) : ITwoWayPacket<RefreshCharacterInfoRequest>
{
    public static ushort Opcode => (ushort)MapOpcode.RefreshCharacterInfoReq;
    public static PacketLength Length => PacketLength.Exact(Serial.Length + 14);

    public static RefreshCharacterInfoRequest Read(PacketReader r)
    {
        var serial = Serial.Read(r);
        r.Skip(14);
        return new(serial);
    }

    public void Write(PacketWriter w)
    {
        Character.Write(w);
        w.WriteZeros(14);
    }
}

public enum RenameKind : byte { Tamer = 1, Digimon = 2 }

/// <summary>
/// ✅ 0xF0 C2S (42 B, v322): rename. u8 0, u8 kind (1 tamer, 2 digimon), u16 0, u32 uid, name[20] and 14 B. Without a name
/// it is a query. The client sends <c>(Tamer, 0, "")</c> when it enters the map (✅ capture: <c>00 01 00 00 …</c>).
/// </summary>
public sealed record RenameRequest(RenameKind Kind, uint Uid, string Name) : ITwoWayPacket<RenameRequest>
{
    public const int NameLength = 20;

    public static ushort Opcode => (ushort)MapOpcode.Rename;
    public static PacketLength Length => PacketLength.Exact(8 + NameLength + 14);

    public static RenameRequest Read(PacketReader r)
    {
        r.ReadU8();
        var kind = (RenameKind)r.ReadU8();
        r.ReadU16();
        var uid = r.ReadU32();
        var name = r.ReadFixedString(NameLength);
        r.Skip(14);
        return new(kind, uid, name);
    }

    public void Write(PacketWriter w)
    {
        w.WriteU8(0);
        w.WriteU8((byte)Kind);
        w.WriteU16(0);
        w.WriteU32(Uid);
        w.WriteFixedString(Name, NameLength);
        w.WriteZeros(14);
    }
}

/// <summary>✅ 0x121 C2S (14 B, v322 <c>0x00ae07b0(0x121)</c>): empty request sent once, on the first entry; the server answers with the captured block.</summary>
public sealed record Unknown121Request : ITwoWayPacket<Unknown121Request>
{
    public static ushort Opcode => (ushort)MapOpcode.Unknown121;
    public static PacketLength Length => PacketLength.Exact(14);

    public static Unknown121Request Read(PacketReader r)
    {
        r.Skip(14);
        return new();
    }

    public void Write(PacketWriter w) => w.WriteZeros(14);
}

/// <summary>
/// ✅ 0xE6 S2C (32 B, v322 <c>0x00ac0093</c> / <c>0x00aef8b0</c>): EXP bonus event badge, encrypted in AES-128-ECB with the key
/// derived from the map connection's <c>0x0E</c> seed (<see cref="GlobalSessionCipher.DeriveKey"/>).
/// </summary>
public sealed record ExpEventRawPacket(byte[] Data) : ITwoWayPacket<ExpEventRawPacket>
{
    public const int PayloadLength = 32;

    public static ushort Opcode => (ushort)MapOpcode.ExpEvent;
    public static PacketLength Length => PacketLength.Exact(PayloadLength);

    public static ExpEventRawPacket Read(PacketReader r) => new(r.ReadBytes(PayloadLength));

    public void Write(PacketWriter w)
    {
        if (Data.Length != PayloadLength)
            throw new InvalidOperationException($"EXP event has {Data.Length} bytes, expected {PayloadLength}");
        w.WriteBytes(Data);
    }
}

/// <summary>
/// ✅ Decoded plaintext of S2C <c>0xE6</c> (<c>0x00ac0093</c> → <c>0x00aef8b0</c>): u8 spriteIndex (25% steps; 0 turns off),
/// u32 year (+4; 0x7F6 = 2038 is ignored), u32 month (+8), u32 day (+12), u8 isHotTime (+16), u8 mode (+17: 0 date <c>0xE63</c>,
/// 1 expired <c>0xE62</c>).
/// </summary>
public sealed record ExpEventState(bool Active, byte SpriteIndex, bool IsHotTime, uint Year, uint Month, uint Day, bool Expired)
{
    /// <summary>✅ <c>0x00ac00b6</c>: packets with year 2038 (<c>0x7F6</c>) are ignored.</summary>
    public const uint IgnoredYear = 0x7F6;

    /// <summary>
    /// Decrypts <paramref name="payload"/> with <paramref name="mapSeed"/> (if 16 bytes) and applies the update on top of
    /// <paramref name="current"/> as <c>0x00ac0093</c> / <c>0x00aef8b0</c> do. Returns <paramref name="current"/> when ignored.
    /// </summary>
    public static ExpEventState? Apply(ExpEventState? current, ReadOnlySpan<byte> payload, ReadOnlySpan<byte> mapSeed)
    {
        if (payload.Length != ExpEventRawPacket.PayloadLength)
            return current;
        var plain = mapSeed.Length == GlobalSessionCipher.BlockSize
            ? GlobalSessionCipher.DecryptBlocks(GlobalSessionCipher.DeriveKey(mapSeed), payload)
            : payload.ToArray();
        uint year = BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(4, 4));
        if (year == IgnoredYear)
            return current;
        byte spriteIndex = plain[0];
        if (spriteIndex == 0)
            return new ExpEventState(Active: false, 0, false, 0, 0, 0, false);
        byte mode = plain[17];
        if (mode == 1)
            return new ExpEventState(Active: true, current?.SpriteIndex ?? 0, current?.IsHotTime ?? false, 0, 0, 0, Expired: true);
        if (mode == 0)
        {
            uint month = BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(8, 4));
            uint day = BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(12, 4));
            bool isHotTime = plain[16] != 0;
            return new ExpEventState(Active: true, spriteIndex, isHotTime, year, month, day, Expired: false);
        }
        return current;
    }
}
