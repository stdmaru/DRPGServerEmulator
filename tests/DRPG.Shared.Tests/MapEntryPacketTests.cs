using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Shared.Tests;

public sealed class MapEntryPacketTests
{
    private static byte[] Payload<T>(T packet) where T : ITwoWayPacket<T> => TwoWayPacket.EncodePayload(packet);

    private static T RoundTrip<T>(T packet) where T : ITwoWayPacket<T> => ClientPacket.Parse<T>(Payload(packet));

    /// <summary>Read(Write(x)) writes the same bytes again (records with arrays do not compare by value).</summary>
    private static void AssertRoundTrip<T>(T packet) where T : ITwoWayPacket<T> =>
        Assert.Equal(Payload(packet), Payload(RoundTrip(packet)));

    private static ItemData Item(uint uid = 7, uint itemId = 215, params ItemEffect[] effects) =>
        new(uid, itemId, 2, 1, 3, 999, 100, 50, 10_000, 5, effects, 9999, 32000, 1_000_000, 1, 2, 3);

    private static CardData Card(uint uid = 9, uint cardId = 74) =>
        new(uid, cardId, 3, 4, 5, 1, 6, 12, 999, 100, 50, 3000, 7, 20, 9999, 32000, 1_000_000, 1, 2, 3);

    private static DigimonStatus Digimon(uint uid = 11, string name = "Agumon") =>
        new(uid, new Serial(0x1122334455667788, 0x99AABBCCDDEEFF00), 619, 3, name, 14, 10, 11, 12, 13,
            2, 1, 0x80, 100, 90, 80, 30, 20, 10, 0x8000_0000, 123_456_789_012, 500, 1000, 900, 800, 100_000,
            987_654_321_098, 6, 9, 4, 3, new DigimonSkill(21, 11, 3), new DigimonSkill(0, 0, 0), 77, 0, 8,
            20030, 1, 1, 2, 3, 4);

    private static ItemData[] Items(int count) =>
        Enumerable.Range(0, count).Select(i => i % 3 == 0 ? ItemData.Empty : Item((uint)(100 + i), (uint)(200 + i))).ToArray();

    private static CharacterDataPacket Character(Action<List<ItemData>>? editTail = null)
    {
        var tail = Items(CharacterDataPacket.TailOffsets.Length).ToList();
        editTail?.Invoke(tail);
        return new(
            1234, new Serial(1, 2), "Tamer", 3, 1, 14, 0, 0, 75, 1234.5, 6, 9, 0, 0, 1800, 4, 77,
            Items(CharacterDataPacket.PrimaryCount),
            Enumerable.Range(0, CharacterDataPacket.CardSlotCount).Select(i => i % 2 == 0 ? CardData.Empty : Card((uint)i)).ToArray(),
            [Digimon(), DigimonStatus.Empty, Digimon(12, "Gabumon"), DigimonStatus.Empty, DigimonStatus.Empty],
            57, 91, tail.ToArray(), 3, 4, 1_800_000_123);
    }

    private static InventoryBags Bags() => new(
        Enumerable.Range(0, InventoryBags.Size).Select(i => i % 4 == 0 ? Card((uint)(i + 1)) : CardData.Empty).ToArray(),
        Enumerable.Range(0, InventoryBags.Size).Select(i => i % 5 == 0 ? Item((uint)(i + 1), 41) : ItemData.Empty).ToArray());

    [Fact]
    public void Every_packet_round_trips()
    {
        AssertRoundTrip(new JoinCharacterRequest("Tamer", "user"));
        AssertRoundTrip(new MoveCharacterRequest(57, 91));
        AssertRoundTrip(new MoveCharacterRequest(-1, short.MaxValue));
        AssertRoundTrip(new TeleportCharacterPacket(46, 15, 15));
        AssertRoundTrip(new TeleportCharacterPacket(0, -1, short.MaxValue));
        AssertRoundTrip(new TeleportAckRequest());
        AssertRoundTrip(new FieldDigimonPacket(new Serial(1, 2), "Yuramon", 14, 1, 2, 2, 4, 6, 25, 65, 28, 65));
        AssertRoundTrip(new FieldNpcPacket(141, 85, 200, 255, FieldNpcPacket.ActionAdd));
        AssertRoundTrip(new FieldNpcPacket(0, 85, 0, 0, FieldNpcPacket.ActionRemove));
        AssertRoundTrip(Character());
        AssertRoundTrip(new InventoryDataPacket(Bags()));
        AssertRoundTrip(new InventoryDataPacket(new InventoryBags(
            Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray(),
            Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray())));
    }

    [Fact]
    public void Fields_survive_the_round_trip()
    {
        var join = RoundTrip(new JoinCharacterRequest("Tamer", "user"));
        Assert.Equal(("Tamer", "user"), (join.CharacterName, join.Username));
        Assert.Equal(new MoveCharacterRequest(57, 91), RoundTrip(new MoveCharacterRequest(57, 91)));

        var character = Character();
        var read = RoundTrip(character);
        Assert.Equal((character.Uid, character.Serial, character.Name, character.Level, character.Bits),
            (read.Uid, read.Serial, read.Name, read.Level, read.Bits));
        Assert.Equal((57, 91, 3, 4, 1_800_000_123u), (read.X, read.Y, read.Medals, read.Coins, read.ServerUnixTime));
        Assert.Equal(character.Party[0], read.Party[0]);
        Assert.True(read.Party[1].IsEmpty);
        Assert.Equal(character.CardSlots[1], read.CardSlots[1]);
        Assert.Equal(character.TailEquipment[1].Uid, read.TailEquipment[1].Uid);
        Assert.Equal(CharacterDataPacket.TailOffsets.Length, read.TailEquipment.Length);

        // ✅ captures.db 0x02 (session 56): buff entry 24 = fa 15 0000 60f5026b at tail 1860 + 24·8
        var buffed = character with { Buffs = [.. new TamerBuff[24], new TamerBuff(0xfa, 0x15, 0x6b02f560)] };
        var bytes = Payload(buffed);
        Assert.Equal(Convert.FromHexString("fa15000060f5026b"), bytes.AsSpan(4724 + 1860 + 24 * 8, 8).ToArray());
        var buffs = RoundTrip(buffed).Buffs;
        Assert.Equal(CharacterDataPacket.BuffCount, buffs.Length);
        Assert.Equal(new TamerBuff(0xfa, 0x15, 0x6b02f560), buffs[24]);
        Assert.Equal(default, buffs[0]);

        var bags = RoundTrip(new InventoryDataPacket(Bags())).Bags;
        Assert.Equal(Card(1), bags.Cards[0]);
        Assert.True(bags.Cards[1].IsEmpty);
        Assert.Equal(41u, bags.Items[5].ItemId);
    }

    [Fact]
    public void The_pet_and_byte_105_survive_the_round_trip_at_their_offsets()
    {
        var tail = Character().TailEquipment.ToArray();
        tail[0] = tail[1] with { Byte105 = 0xff };
        var character = Character() with { PetType = 5, PetHp = 4999, TailEquipment = tail };
        var bytes = Payload(character);
        // ✅ payload 4940 / 4944: the pet's type and HP (0x00b5bb50 → tamer+0x1dc, +0x1e0)
        Assert.Equal(5u, BitConverter.ToUInt32(bytes, 4940));
        Assert.Equal(4999u, BitConverter.ToUInt32(bytes, 4944));
        var read = RoundTrip(character);
        Assert.Equal((5u, 4999u), (read.PetType, read.PetHp));
        Assert.Equal(0xff, read.TailEquipment[0].Byte105);
        Assert.Equal(0, read.TailEquipment[1].Byte105);
        Assert.Equal(bytes, Payload(read));
    }

    [Fact]
    public void Records_keep_their_effect_triplets()
    {
        var item = Item(5, 107, new ItemEffect(10_003, 301, 3), new ItemEffect(1, 1, 7));
        var read = ItemRoundTrip(item);
        Assert.Equal(item.Effects, read.Effects);
        Assert.Equal(item with { Effects = [] }, read with { Effects = [] });
        Assert.Empty(ItemRoundTrip(Item()).Effects);
        Assert.Equal(DigimonStatus.Empty, DigimonRoundTrip(DigimonStatus.Empty));
        Assert.Equal(Digimon(), DigimonRoundTrip(Digimon()));
        Assert.Equal(Card(), CardRoundTrip(Card()));
    }

    [Fact]
    public void Layouts_match_the_captured_packets()
    {
        // ✅ docs/protocolo/opcodes.md: 0x20 is i16 5, x, y and 14 zero bytes
        Assert.Equal(Convert.FromHexString("0500" + "3900" + "5B00" + new string('0', 28)), Payload(new MoveCharacterRequest(57, 91)));
        // ✅ 0x00ae1130..0x00ae116a: u8 state, u8 0, x, y; a speed costume sends 0x0f
        Assert.Equal(Convert.FromHexString("0F00" + "3900" + "5B00" + new string('0', 28)),
            Payload(new MoveCharacterRequest(57, 91, MoveCharacterRequest.Fast)));
        Assert.Equal(new MoveCharacterRequest(1, 2, 0xff), RoundTrip(new MoveCharacterRequest(1, 2, 0xff)));
        // ✅ captures.db 0xB0 S2C: map 0x2E (46), cell (15, 15)
        Assert.Equal(Convert.FromHexString("2E0000000F000F00"), Payload(new TeleportCharacterPacket(46, 15, 15)));
        // ✅ captures.db 0xB0 C2S (packet 1658): 14 zero bytes after map transition loading finishes
        Assert.Equal(new byte[14], Payload(new TeleportAckRequest()));
        // ✅ captures.db 0x11 S2C: Yuramon species 14, stage 1, level 2, grade 2, state 1, dir 2, (25, 65) -> (25, 65)
        var wildGolden = Convert.FromHexString("2E709CEA6897AE41B514A9EAAEAC2949597572616D6F6E0000000000000000000000000000000E0001000200020102001900410019004100");
        var wildParsed = ClientPacket.Parse<FieldDigimonPacket>(wildGolden);
        Assert.Equal(("Yuramon", (ushort)14, (ushort)1, (ushort)2, (byte)2, (byte)1, (ushort)2, (short)25, (short)65, (short)25, (short)65),
            (wildParsed.Name, wildParsed.SpeciesId, wildParsed.Stage, wildParsed.Level, wildParsed.Grade, wildParsed.State, wildParsed.Direction, wildParsed.X, wildParsed.Y, wildParsed.DestX, wildParsed.DestY));
        Assert.Equal(wildGolden, Payload(wildParsed));
        // ✅ captures.db 0x09 S2C (packet 15512): map 141 (0x8D), npc 85 (0x55), cell (200, 255), action 1 (add)
        var npcGolden = Convert.FromHexString("8D005500C800FF000100");
        var npcParsed = ClientPacket.Parse<FieldNpcPacket>(npcGolden);
        Assert.Equal(new FieldNpcPacket(141, 85, 200, 255, FieldNpcPacket.ActionAdd), npcParsed);
        Assert.Equal(npcGolden, Payload(npcParsed));
        Assert.Equal(57, Payload(new JoinCharacterRequest("Tamer", "user")).Length);

        var item = Payload(new ItemRecordPacket(Item(7, 215)));
        Assert.Equal(7u, BitConverter.ToUInt32(item, 0));
        Assert.Equal(215u, BitConverter.ToUInt32(item, 4));
        Assert.Equal(222u, BitConverter.ToUInt32(item, 100));           // ✅ the check is uid + item

        var card = Payload(new CardRecordPacket(Card(9, 74)));
        Assert.Equal(74u, BitConverter.ToUInt32(card, 4));
        Assert.Equal(9999, BitConverter.ToUInt16(card, 64));

        var status = Payload(new StatusBlockPacket(Digimon()));
        Assert.Equal((ushort)619, BitConverter.ToUInt16(status, 20));
        Assert.Equal((byte)2, status[160]);                               // stage
        Assert.Equal((ushort)0x80, BitConverter.ToUInt16(status, 162));   // element mask
        Assert.Equal(21u, BitConverter.ToUInt32(status, 276));            // skill 1
        Assert.Equal(20030u, BitConverter.ToUInt32(status, 320));         // title
    }

    [Fact]
    public void Payload_sizes_match_the_captures()
    {
        Assert.Equal(57, Payload(new JoinCharacterRequest("a", "b")).Length);
        Assert.Equal(20, Payload(new MoveCharacterRequest(1, 2)).Length);
        Assert.Equal(7600, Payload(Character()).Length);                  // ✅ v322 0x02
        Assert.Equal(4416, Payload(new InventoryDataPacket(Bags())).Length); // ✅ v322 0x03
        Assert.Equal(108, Payload(new ItemRecordPacket(Item())).Length);
        Assert.Equal(76, Payload(new CardRecordPacket(Card())).Length);
        Assert.Equal(696, Payload(new StatusBlockPacket(Digimon())).Length);
    }

    [Fact]
    public void The_tail_currencies_sit_after_Spirit3()
    {
        var payload = Payload(Character());
        const int tail = 4724;
        Assert.Equal((ushort)3, BitConverter.ToUInt16(payload, tail + 1844));       // ✅ 0x19A8
        Assert.Equal((ushort)4, BitConverter.ToUInt16(payload, tail + 1846));       // ✅ 0x19AA
        Assert.Equal(1_800_000_123u, BitConverter.ToUInt32(payload, tail + 1852));  // ✅ 0x19B0
        Assert.Equal((short)57, BitConverter.ToInt16(payload, 4720));
    }

    [Fact]
    public void An_empty_payload_reads_as_empty_records()
    {
        Assert.Equal(DigimonStatus.Empty, ClientPacket.Parse<StatusBlockPacket>(new byte[696]).Status);
        Assert.True(ClientPacket.Parse<ItemRecordPacket>(new byte[108]).Item.IsEmpty);
        Assert.True(ClientPacket.Parse<CardRecordPacket>(new byte[76]).Card.IsEmpty);
        Assert.Equal(new byte[696], Payload(new StatusBlockPacket(DigimonStatus.Empty)));
    }

    [Fact]
    public void A_truncated_or_padded_payload_is_malformed()
    {
        foreach (var packet in new[] { Payload(Character()), Payload(new InventoryDataPacket(Bags())) })
        {
            Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<CharacterDataPacket>(packet[..^1]));
            Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<InventoryDataPacket>(packet[..^1]));
            Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<InventoryDataPacket>(packet.Append((byte)0).ToArray()));
        }
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<CharacterDataPacket>(Array.Empty<byte>()));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<JoinCharacterRequest>(new byte[56]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<JoinCharacterRequest>(new byte[58]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<MoveCharacterRequest>(new byte[19]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<MoveCharacterRequest>(new byte[21]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<TeleportCharacterPacket>(new byte[7]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<TeleportCharacterPacket>(new byte[9]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<TeleportAckRequest>(new byte[13]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<TeleportAckRequest>(new byte[15]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<FieldDigimonPacket>(new byte[55]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<FieldDigimonPacket>(new byte[57]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<FieldNpcPacket>(new byte[9]));
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<FieldNpcPacket>(new byte[11]));
    }

    [Fact]
    public void An_item_record_with_a_wrong_check_is_malformed()
    {
        var payload = Payload(new InventoryDataPacket(Bags()));
        int firstItem = InventoryBags.Size * CardData.Length;       // item slot 0 (uid 1, item 41)
        payload[firstItem + 100] ^= 0x01;
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<InventoryDataPacket>(payload));

        var character = Payload(Character());
        character[100 + 108 + 100] ^= 0x01;                          // primary equipment 1
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<CharacterDataPacket>(character));
    }

    [Fact]
    public void Hostile_strings_and_numbers_are_read_without_failing()
    {
        var hostile = new byte[57];
        Array.Fill(hostile, (byte)0xFF);                                // no \0 in either name
        var join = ClientPacket.Parse<JoinCharacterRequest>(hostile);
        Assert.Equal(21, join.CharacterName.Length);
        Assert.Equal(21, join.Username.Length);

        var move = ClientPacket.Parse<MoveCharacterRequest>(Enumerable.Repeat((byte)0xFF, 20).ToArray());
        Assert.Equal(new MoveCharacterRequest(-1, -1, 0xff), move);

        var status = new byte[696];
        Array.Fill(status, (byte)0xFF);
        var digimon = ClientPacket.Parse<StatusBlockPacket>(status).Status;
        Assert.Equal(21, digimon.Name.Length);
        Assert.Equal(-1, digimon.Hp);
    }

    [Fact]
    public void A_packet_that_cannot_be_written_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => Payload(Character() with { Party = [] }));
        Assert.Throws<InvalidOperationException>(() => Payload(Character() with { PrimaryEquipment = Items(5) }));
        Assert.Throws<InvalidOperationException>(() => Payload(Character() with { CardSlots = [CardData.Empty] }));
        Assert.Throws<InvalidOperationException>(() => Payload(Character() with { TailEquipment = Items(22) }));
        Assert.Throws<InvalidOperationException>(() => Payload(new InventoryDataPacket(new InventoryBags([], []))));
        var tooMany = Item(1, 2, Enumerable.Repeat(new ItemEffect(1, 1, 1), 5).ToArray());
        Assert.Throws<InvalidOperationException>(() => Payload(new ItemRecordPacket(tooMany)));
    }

    [Fact]
    public void The_tail_offsets_are_in_order_and_do_not_overlap()
    {
        var offsets = CharacterDataPacket.TailOffsets;
        for (int i = 1; i < offsets.Length; i++)
            Assert.True(offsets[i] >= offsets[i - 1] + ItemData.Length);
        Assert.True(offsets[^1] + ItemData.Length <= 2876);
        Assert.Contains(offsets, o => o > 1844);
        Assert.DoesNotContain(offsets, o => o > 1844 - ItemData.Length && o < 1856);   // room for the currencies
    }

    private static ItemData ItemRoundTrip(ItemData item) => RoundTrip(new ItemRecordPacket(item)).Item;
    private static CardData CardRoundTrip(CardData card) => RoundTrip(new CardRecordPacket(card)).Card;
    private static DigimonStatus DigimonRoundTrip(DigimonStatus status) => RoundTrip(new StatusBlockPacket(status)).Status;

    // single-record wrappers so each record has a packet-shaped round trip of its own
    private sealed record ItemRecordPacket(ItemData Item) : ITwoWayPacket<ItemRecordPacket>
    {
        public static ushort Opcode => 0;
        public static PacketLength Length => PacketLength.Exact(ItemData.Length);
        public static ItemRecordPacket Read(PacketReader r) => new(ItemData.Read(r));
        public void Write(PacketWriter w) => Item.Write(w);
    }

    private sealed record CardRecordPacket(CardData Card) : ITwoWayPacket<CardRecordPacket>
    {
        public static ushort Opcode => 0;
        public static PacketLength Length => PacketLength.Exact(CardData.Length);
        public static CardRecordPacket Read(PacketReader r) => new(CardData.Read(r));
        public void Write(PacketWriter w) => Card.Write(w);
    }

    private sealed record StatusBlockPacket(DigimonStatus Status) : ITwoWayPacket<StatusBlockPacket>
    {
        public static ushort Opcode => 0;
        public static PacketLength Length => PacketLength.Exact(DigimonStatus.Length);
        public static StatusBlockPacket Read(PacketReader r) => new(DigimonStatus.Read(r));
        public void Write(PacketWriter w) => Status.Write(w);
    }
}

/// <summary>✅ <c>0x91</c> both ways (C2S 250 B, <c>0x00adfbad</c>; S2C 236 B, <c>0x00aefe40</c>).</summary>
public sealed class ItemMovePacketTests
{
    private static ItemData Item(uint uid, uint id) => new(uid, id, 1, 0, 3, 99, 0, 0, 0, 5, [], 0, 0, 0, 0, 0, 0);

    [Fact]
    public void The_request_is_the_route_the_two_records_and_14_zeros()
    {
        var request = new MoveItemRequest(new ItemMoveRoute(3, 4, 1, 2, 0, 0), Item(7, 100), ItemData.Empty);
        var payload = TwoWayPacket.EncodePayload(request);
        Assert.Equal(250, payload.Length);
        Assert.Equal(new byte[] { 3, 4, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0 }, payload[..12]);
        Assert.Equal(7u, BitConverter.ToUInt32(payload, 20));
        Assert.Equal(100u, BitConverter.ToUInt32(payload, 24));
        Assert.All(payload[^14..], b => Assert.Equal(0, b));
        var back = ClientPacket.Parse<MoveItemRequest>(payload);
        Assert.Equal(request.Route, back.Route);
        Assert.Equal(payload, TwoWayPacket.EncodePayload(back));
    }

    [Fact]
    public void The_answer_is_236_bytes_and_reads_back()
    {
        var moved = new ItemMovedPacket(new ItemMoveRoute(3, 3, 0, 0, 3, 5), Item(7, 100), Item(8, 101));
        var payload = TwoWayPacket.EncodePayload(moved);
        Assert.Equal(236, payload.Length);
        var back = ClientPacket.Parse<ItemMovedPacket>(payload);
        Assert.Equal((moved.Route, 7u, 8u), (back.Route, back.Item.Uid, back.Displaced.Uid));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(235)]
    [InlineData(237)]
    [InlineData(250)]
    public void An_answer_of_another_size_is_refused(int size) =>
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<ItemMovedPacket>(new byte[size]));

    [Fact]
    public void An_answer_whose_record_check_is_wrong_is_refused()
    {
        var payload = TwoWayPacket.EncodePayload(new ItemMovedPacket(new ItemMoveRoute(3, 3, 0, 0, 0, 1), Item(7, 100), ItemData.Empty));
        payload[20 + 100] ^= 1;
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<ItemMovedPacket>(payload));
    }

    [Fact]
    public void A_refusal_is_all_zeros_and_reads()
    {
        var back = ClientPacket.Parse<ItemMovedPacket>(new byte[236]);
        Assert.Equal(0u, back.Item.Uid);
    }
    private static CardData Card(uint uid, uint id) => CardData.Empty with { Uid = uid, CardId = id, Amount = 2 };

    [Fact]
    public void The_card_request_is_the_route_the_two_cards_and_14_zeros()
    {
        var request = new MoveCardRequest(new ItemMoveRoute(3, 2, 1, 2, 0, 4), Card(7, 74), CardData.Empty);
        var payload = TwoWayPacket.EncodePayload(request);
        Assert.Equal(186, payload.Length);
        Assert.Equal(new byte[] { 3, 2, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0 }, payload[..12]);
        Assert.Equal(7u, BitConverter.ToUInt32(payload, 20));
        Assert.Equal(74u, BitConverter.ToUInt32(payload, 24));
        Assert.All(payload[^14..], b => Assert.Equal(0, b));
        Assert.Equal(payload, TwoWayPacket.EncodePayload(ClientPacket.Parse<MoveCardRequest>(payload)));
    }

    [Fact]
    public void The_card_answer_is_172_bytes_and_reads_back_and_all_zeros_is_a_refusal()
    {
        var moved = new CardMovedPacket(new ItemMoveRoute(3, 2, 0, 0, 0, 1), Card(7, 74), Card(8, 5));
        var payload = TwoWayPacket.EncodePayload(moved);
        Assert.Equal(172, payload.Length);
        var back = ClientPacket.Parse<CardMovedPacket>(payload);
        Assert.Equal((moved.Route, 7u, 8u), (back.Route, back.Card.Uid, back.Displaced.Uid));
        Assert.Equal(0u, ClientPacket.Parse<CardMovedPacket>(new byte[172]).Card.Uid);
        Assert.Throws<PacketFormatException>(() => ClientPacket.Parse<CardMovedPacket>(new byte[186]));
    }

    [Theory]
    [InlineData(SortBagRequest.ItemBag)]
    [InlineData(SortBagRequest.CardBag)]
    public void The_sort_request_is_38_bytes_with_the_bag_at_8(ushort bag)
    {
        var payload = TwoWayPacket.EncodePayload(new SortBagRequest(bag));
        Assert.Equal(38, payload.Length);
        Assert.Equal(bag, BitConverter.ToUInt16(payload, 8));
        Assert.Equal(bag, ClientPacket.Parse<SortBagRequest>(payload).Bag);
    }

    [Fact]
    public void The_bags_sent_again_are_the_bits_and_both_bags()
    {
        var items = Enumerable.Repeat(ItemData.Empty, InventoryBags.Size).ToArray();
        items[4] = Item(9, 25);
        var cards = Enumerable.Repeat(CardData.Empty, InventoryBags.Size).ToArray();
        cards[1] = Card(10, 74);
        var payload = TwoWayPacket.EncodePayload(new InventoryRefreshS2CPacket(1234.5, new InventoryBags(cards, items)));
        Assert.Equal(4424, payload.Length);
        Assert.Equal(1234.5, BitConverter.ToDouble(payload, 0));
        var back = ClientPacket.Parse<InventoryRefreshS2CPacket>(payload);
        Assert.Equal((1234.5, 25u, 74u), (back.Bits, back.Bags.Items[4].ItemId, back.Bags.Cards[1].CardId));
    }
}
