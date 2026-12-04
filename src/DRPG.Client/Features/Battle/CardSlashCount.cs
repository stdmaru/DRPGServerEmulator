using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// ✅ <c>0x00afb2a0</c> (battle created): the Card Slash count of a battle (<c>[DAT_011584f0]+0xe374</c>, copied to <c>+0x2ce8</c>).
/// <list type="number">
/// <item>No Digivice (<c>+0x3714</c>, tail slot 1 of S2C <c>0x02</c>): 20. Its first effect with code <c>0x26c</c>: 33. Otherwise the
/// value of its first effect (<c>+0x3740</c>).</item>
/// <item>Every effect with code <c>0x31</c> of Spirits 1..3 (<c>+0x3c98</c>, <c>+0x3d04</c>, <c>+0x3d70</c>) adds its value.</item>
/// <item>The buffs (<c>+0x4078</c>, S2C <c>0x02</c> tail 1860): 0x82 level 1 sets 10, each 0x90 takes 7.</item>
/// <item>The first effect with code <c>0x31</c> of the Dark Card (<c>+0x3c2c</c>) adds its value.</item>
/// </list>
/// That is the cap (<c>+0x2ce8</c>); then the buffs 0x8c (level 0x0f −7, 0x11 −5) only lower the count the battle starts with
/// (<see cref="StartAdjustment"/>). ❓ Not ported: the Battle Zone/ladder modes (<c>[DAT_0135a2fc]+0x6d5</c>/<c>+4</c>: 20 or 40).
/// </summary>
public static class CardSlashCount
{
    public const int NoDigivice = 20, SpecialDigivice = 33;
    public const uint SpecialDigiviceCode = 0x26c, AddCode = 0x31;

    // ✅ CharacterDataPacket.TailEquipment order (docs/protocolo: 0x02 tail): 1 Digivice, 13 Dark Card, 14..16 Spirits
    private const int TailDigivice = 1, TailDarkCard = 13, TailSpirit1 = 14, SpiritCount = 3;

    public static int Of(CharacterDataPacket? character)
    {
        if (character is null || character.TailEquipment.Length <= TailSpirit1 + SpiritCount - 1)
            return NoDigivice;
        var tail = character.TailEquipment;
        var digivice = tail[TailDigivice];
        int limit;
        if (digivice.ItemId == 0)
            limit = NoDigivice;
        else if (digivice.Effects.Length > 0 && (digivice.Effects[0].Code & 0xffff) == SpecialDigiviceCode)
            limit = SpecialDigivice;
        else
            limit = digivice.Effects.Length > 0 ? digivice.Effects[0].Value : 0;
        for (int i = 0; i < SpiritCount; i++)
            foreach (var effect in tail[TailSpirit1 + i].Effects)
                if ((effect.Code & 0xffff) == AddCode)
                    limit += effect.Value;
        foreach (var buff in character.Buffs)
        {
            if (buff.Code == 0x82 && buff.Level == 1)
                limit = 10;
            else if (buff.Code == 0x90)
                limit -= 7;
        }
        var darkCard = tail[TailDarkCard];
        if (darkCard.ItemId != 0)
            foreach (var effect in darkCard.Effects)
                if ((effect.Code & 0xffff) == AddCode)
                {
                    limit += effect.Value;
                    break;
                }
        return limit;
    }

    /// <summary>✅ <c>0x00afb2a0</c> (after <c>+0x2ce8</c> is set): each buff 0x8c of level 0x0f takes 7, of level 0x11 takes 5.</summary>
    public static int StartAdjustment(CharacterDataPacket? character)
    {
        int adjustment = 0;
        foreach (var buff in character?.Buffs ?? [])
        {
            if (buff.Code != 0x8c)
                continue;
            if (buff.Level == 0x0f)
                adjustment -= 7;
            else if (buff.Level == 0x11)
                adjustment -= 5;
        }
        return adjustment;
    }
}
