namespace DRPG.Client.Features.Battle;

/// <summary>
/// Battle background music selection (✅ v322 <c>0x00afb2a0</c> lines 872-1011).
/// Default is <c>sound\bgm_bt1.ogg</c>, with dungeon/boss overrides matching the original client.
/// </summary>
public static class BattleBgm
{
    public const string DefaultTrack = "sound\\bgm_bt1.ogg";

    public static string TrackFor(int mapId, ushort leadEnemySpeciesId, bool hasBossStage)
    {
        return (mapId, leadEnemySpeciesId) switch
        {
            (0x69, _) when hasBossStage => "sound\\WS_BossBt1.ogg",
            (0x6A, 0x191) => "sound\\Riddle_Yukimi.ogg",
            (0x75, 0xCC) or (0x77, 0xCF) => "sound\\Boss_Battle_XUANWUMON.ogg",
            (0x8D, _) or (0x8E, 0x313) => "sound\\Boss_Battle_ZhuqiaomonDungeon.ogg",
            (>= 0x90 and <= 0x95, _) or (0x8F, 0x39D) => "sound\\UnderGroundPassage_Hard_Battle.ogg",
            (0x9B, 0x181) or (0x9C, 0x3F4) => "sound\\HellsField_Battle.ogg",
            (0x96, 0x11B) => "sound\\Boss_Battle_MugenMountain.ogg",
            _ => DefaultTrack,
        };
    }
}
