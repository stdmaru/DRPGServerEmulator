using DRPG.Client.Data;
using DRPG.Client.Features.Field;
using DRPG.Client.Ui;
using DRPG.Client.World;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;
using DRPG.Shared.Protocol;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// Renders the battlefield 1:1 with v322 (<c>0x00b498d0</c>, <c>0x00a0d340</c>, <c>0x00a13e60</c>, <c>0x00a11d50</c>,
/// <c>0x00b66f60</c>, <c>0x00a1bc27</c>): battle map with fixed focal camera (original scroll <c>(250, 206)</c> in 800×600),
/// active digimon turn ring (<c>effect_turn.spr</c>), y-sorted combatants with exact <c>.ani</c> states, stacked
/// <c>dr2_sub_007_014.spr</c> HP/VP/Gauge bars (3 rows for own party, 2 rows for hovered enemy only), hover name plate,
/// reserved action icons (<c>DR2_bt_reserve_01..06</c>), sprite damage numbers/MISS (<c>df_normal_num</c>/<c>df_normal_text</c>),
/// <c>effect_winmark.spr</c>/<c>effect_defeatmark.spr</c> on battle end, and the 14-frame return brighten fade.
/// </summary>
public sealed class BattleView(IFieldSprites sprites, UiSprites ui, EntityPlates plates, SpriteOptions options)
{
    /// <summary>✅ <c>0x00a159a0</c> line 152 &amp; <c>0x00a0d340</c> lines 148-175: active digimon ground turn ring.</summary>
    public const string ActiveRingSprite = "Effect\\effect_turn.spr";
    private const int ActiveRingAlpha = 0x10;

    /// <summary>✅ <c>0x00a2774e</c> (0x59) &amp; <c>0x00a27786</c> (0x5a): Victory / Defeat centered effect sprites.</summary>
    public const string WinMarkSprite = "Effect\\effect_winmark.spr";
    public const string DefeatMarkSprite = "Effect\\effect_defeatmark.spr";

    /// <summary>✅ <c>0x00a159a0</c> lines 9-10 &amp; <c>0x00a11d50</c>: damage digits and HIT/MISS/CRIT text sprites.</summary>
    public const string DamageNumSprite = "Interface\\df_normal_num.spr";
    public const string DamageTextSprite = "Interface\\df_normal_text.spr";

    /// <summary>✅ <c>0x00a11d50</c> line 177: horizontal step between damage digits (right-to-left).</summary>
    private const int DamageDigitStepX = 0x21;

    /// <summary>✅ <c>0x00a0d340</c> lines 1471-1483: damage popup anchor offset above feet.</summary>
    private const int DamageOffsetX = -0x14, DamageOffsetY = -0x28, DamageMaxHeight = 0x55;

    /// <summary>✅ <c>0x00b66f60</c>: reserved action icons floating over target/actor.</summary>
    private static readonly string[] ReserveSprites =
    [
        "gui\\DR2_bt_reserve_01.spr",   // Attack / Skill1 / Skill2
        "gui\\DR2_bt_reserve_02.spr",   // Evolve 1..3
        "gui\\DR2_bt_reserve_03.spr",   // Summon
        "gui\\DR2_bt_reserve_04.spr",   // Capture
        "gui\\DR2_bt_reserve_05.spr",   // Flee
        "gui\\DR2_bt_reserve_06.spr",   // Item
    ];

    /// <summary>✅ <c>0x00b66f60</c>: normal offset (-25, -130) and large/boss offset (-20, -170) above combatant feet.</summary>
    private const int ReserveOffsetX = -0x19, ReserveOffsetY = -0x82;
    private const int LargeReserveOffsetX = -0x14, LargeReserveOffsetY = -0xaa;

    /// <summary>✅ Focal center of the original 800×600 battle camera (<c>250 + 400, 206 + 300</c>).</summary>
    public const int FocalWorldX = BattleSlotLayout.CameraScrollX + OriginalScreen.Width / 2;
    public const int FocalWorldY = BattleSlotLayout.CameraScrollY + OriginalScreen.Height / 2;

    /// <summary>Hit-test bounding box around a combatant's feet in world pixels.</summary>
    private const int HitHalfWidth = 36, HitHeight = 84;

    private readonly EffectFrames _activeRing = new(sprites, ActiveRingSprite);
    private readonly EffectFrames _winMark = new(sprites, WinMarkSprite);
    private readonly EffectFrames _defeatMark = new(sprites, DefeatMarkSprite);
    private readonly EntityDrawer _drawer = new(options, mapId: 0);
    private readonly List<DrawItem> _queue = [];
    private readonly Dictionary<Serial, (ushort SpeciesId, CombatantAnimator Animator)> _animators = [];
    private int _reserveTick;
    private int _activeRingTick;

    /// <summary>True when at least one combatant has a loaded <c>.ani</c> animator driving frame completion.</summary>
    public bool HasLoadedAnimators => _animators.Count > 0;

    /// <summary>
    /// Computes the battle map camera top-left scroll in world pixels using <see cref="FieldMap.Camera(int, int, Viewport)"/>
    /// on the original 800×600 battle focal point <c>(650, 506)</c> (<c>(250, 206)</c> at 800×600, ✅ <c>0x00afe310</c> /
    /// <c>0x00b36b80</c>). Clamps to <c>0 .. mapSize − viewport</c> so real map tiles fill the viewport without edge artifacts.
    /// </summary>
    public static (int X, int Y) Camera(FieldMap map, Viewport viewport)
        => map.Camera(FocalWorldX, FocalWorldY, viewport);

    /// <summary>
    /// Computes the battle entity camera top-left scroll that always keeps the original battle focal point <c>(650, 506)</c>
    /// centered horizontally and vertically in <paramref name="viewport"/> (<c>(250, 206)</c> at 800×600, identical to
    /// <see cref="Camera"/>). In widescreen resolutions where <c>FocalWorldX &lt; viewport.Width / 2</c>, this prevents
    /// combatants from shifting left when the background map clamps at <c>X = 0</c>.
    /// </summary>
    public static (int X, int Y) EntityCamera(Viewport viewport)
        => (FocalWorldX - viewport.Width / 2, FocalWorldY - viewport.Height / 2);

    /// <summary>Returns the combatant under viewport pixel (<paramref name="worldScreenX"/>, <paramref name="worldScreenY"/>), or null.</summary>
    public static BattleCombatant? HitTest(FieldMap map, BattleState state, int worldScreenX, int worldScreenY, Viewport viewport)
    {
        var (cameraX, cameraY) = EntityCamera(viewport);
        float wx = worldScreenX + cameraX;
        float wy = worldScreenY + cameraY;

        BattleCombatant? best = null;
        float bestY = float.MinValue;

        CheckList(state.TeamB);
        CheckList(state.TeamA);
        return best;

        void CheckList(IReadOnlyList<BattleCombatant> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c.HasFled)
                    continue;
                if (wx >= c.WorldX - HitHalfWidth && wx <= c.WorldX + HitHalfWidth
                    && wy >= c.WorldY - HitHeight && wy <= c.WorldY + 12
                    && c.WorldY >= bestY)
                {
                    best = c;
                    bestY = c.WorldY;
                }
            }
        }
    }

    /// <summary>Advances combatant <c>.ani</c> animators by one 30 Hz step (✅ <c>0x007f4080</c>), paused during Card Slash (<c>0x00afdba0</c>).</summary>
    public void Step(BattleState state)
    {
        _reserveTick = (_reserveTick + 1) % 10;
        _activeRingTick++;
        if (state.IsCardSlashPlaying)
            return;
        StepList(state, state.TeamA);
        StepList(state, state.TeamB);
    }

    /// <summary>Clears cached combatant animators when leaving battle.</summary>
    public void Clear() => _animators.Clear();

    /// <summary>Draws the battlefield ground, active turn ring, objects, y-sorted combatants, and world-space battle effects.</summary>
    public void DrawWorld(IRenderer renderer, FieldMap map, int mapId, BattleState state, SpriteOptions spriteOptions)
    {
        var viewport = renderer.WorldViewport;
        var (mapCameraX, mapCameraY) = Camera(map, viewport);
        var (entityCameraX, entityCameraY) = EntityCamera(viewport);
        map.DrawGround(renderer, mapCameraX, mapCameraY);

        // ✅ 0x00a0d340 lines 148-175 (0x00a0ee50..0x00a0ef29): effect_turn.spr under active player digimon
        //    (frame 0 while ServerGauge +0x8bc < MaxGauge +0x8e8; animated every 2 steps when full, additive mode 1)
        if (state.ActiveDigimon is { IsAlive: true, AnimState: CombatantAnimState.Idle } active
            && _activeRing.Frames is { Count: > 0 } ringFrames)
        {
            int frameIdx = active.ServerGauge >= active.MaxGauge ? (_activeRingTick / 2) % ringFrames.Count : 0;
            var ring = ringFrames[frameIdx];
            renderer.DrawAdditive(ring,
                active.WorldX - entityCameraX - ring.Width / 2,
                active.WorldY - entityCameraY - ring.Height / 2);
        }

        _drawer.Begin(spriteOptions, mapId);
        _queue.Clear();
        map.QueueObjects(_queue, mapCameraX, mapCameraY, SpriteEffects.ObjectLookOf(mapId, spriteOptions), viewport);

        QueueTeam(state.TeamB, entityCameraX, entityCameraY);
        QueueTeam(state.TeamA, entityCameraX, entityCameraY);

        FieldMap.Sort(_queue);
        FieldMap.DrawQueue(renderer, _queue);
        DrawWorldEffects(renderer, state, entityCameraX, entityCameraY);
    }

    /// <summary>
    /// Draws battle HP/VP/Gauge bars (<c>0x00a13e60</c>), hovered combatant name plate (<c>0x00a0d340</c>),
    /// reserved action icons (<c>0x00b66f60</c>), and sprite damage numbers/MISS (<c>0x00a11d50</c>).
    /// </summary>
    public void DrawOverlay(IRenderer renderer, FieldMap map, BattleState state, int language = 0)
    {
        var (cameraX, cameraY) = EntityCamera(renderer.WorldViewport);

        // ✅ 0x00a0d340 lines 1450-1466 (0x00a0fe11): player's own alive idle digimons always show 3 stacked bars (HP, VP, local +0xac0) at y + 13
        for (int i = 0; i < state.TeamA.Count; i++)
        {
            var c = state.TeamA[i];
            if (c.HasFled || !c.IsAlive || c.AnimState != CombatantAnimState.Idle)
                continue;
            plates.DrawBattleBars(renderer, c.WorldX - cameraX, c.WorldY - cameraY,
                c.Status.Hp, c.Status.MaxHp, c.Status.Vp, c.Status.MaxVp, c.Gauge, c.MaxGauge,
                barCount: 3, yDrop: EntityPlates.BattleBarDrop);
        }

        // ✅ 0x00a0d340 lines 1413-1448 (0x00a0ff34, 0x00a0ff79): hovered enemy shows 2 bars (HP, server +0x8bc) at y + 10
        if (state.Find(state.HoveredCombatant) is { HasFled: false } hovered)
        {
            int sx = hovered.WorldX - cameraX;
            int sy = hovered.WorldY - cameraY;
            if (hovered.Side == BattleTeamSide.Enemy && hovered.AnimState == CombatantAnimState.Idle && hovered.IsAlive)
            {
                plates.DrawBattleBars(renderer, sx, sy,
                    hovered.Status.Hp, hovered.Status.MaxHp, 0, 0, hovered.ServerGauge, hovered.MaxGauge,
                    barCount: 2, yDrop: EntityPlates.BarDrop);
            }
            plates.DrawDigimonPlate(renderer, options, hovered.Status.SpeciesId, hovered.Status.Name,
                hovered.Status.Level, hovered.Status.Stage, wild: hovered.Side == BattleTeamSide.Enemy,
                grade: hovered.Side == BattleTeamSide.Enemy ? hovered.Status.Owner : (byte)0,
                sx, sy, language, dead: !hovered.IsAlive);
        }

        DrawReservedIcons(renderer, state, cameraX, cameraY);
        DrawDamagePopups(renderer, state, cameraX, cameraY);
    }

    /// <summary>✅ <c>0x00a1b670</c> / <c>0x00a45230</c> (<c>0x00a47e80</c>): draws active world-space battle effects inside <c>BeginWorld</c>.</summary>
    private void DrawWorldEffects(IRenderer renderer, BattleState state, int cameraX, int cameraY)
    {
        if (state.Effects.Count == 0)
            return;
        for (int i = 0; i < state.Effects.Count; i++)
        {
            var eff = state.Effects[i];
            if (eff.Finished || eff.Space == BattleEffectSpace.ScreenCenter)
                continue;
            var frames = ui.Load(eff.SpritePath);
            if (frames.Length == 0)
            {
                eff.MarkFinished();
                continue;
            }

            // Directional skill sprites (✅ 0x00a1b7a0 + 0x00a4d8f2):
            //   dir == 3 (NW, Player) sets endFrame (+0x24) = half -> plays 0..half-1
            //   dir == 7 (SE, Enemy)  sets curFrame (+0x20) = half -> plays half..N-1
            int startFrame = 0;
            int frameCount = frames.Length;
            if (eff.Space is BattleEffectSpace.DirectionalSkillSE or BattleEffectSpace.DirectionalSkillNW && frames.Length >= 2)
            {
                int half = frames.Length / 2;
                startFrame = eff.Space == BattleEffectSpace.DirectionalSkillSE ? half : 0;
                frameCount = half;
            }
            if (eff.FrameIndex >= frameCount)
            {
                eff.MarkFinished();
                continue;
            }

            var frame = frames[startFrame + eff.FrameIndex];
            int dx, dy;
            switch (eff.Space)
            {
                case BattleEffectSpace.WorldOffset:
                    dx = eff.WorldX - cameraX + eff.OffsetX;
                    dy = eff.WorldY - cameraY + eff.OffsetY;
                    break;
                case BattleEffectSpace.DirectionalSkillSE:
                    // ✅ 0x00a4d7df: dir == 7 (SE) -> (x - 200, y - 200)
                    dx = eff.WorldX - cameraX - 0xc8;
                    dy = eff.WorldY - cameraY - 0xc8;
                    break;
                case BattleEffectSpace.DirectionalSkillNW:
                    // ✅ 0x00a4d82d: dir == 3 (NW) -> (x - (w - 200), y - (h - 200))
                    dx = eff.WorldX - cameraX - (frame.Width - 0xc8);
                    dy = eff.WorldY - cameraY - (frame.Height - 0xc8);
                    break;
                default:
                    dx = eff.WorldX - cameraX - frame.Width / 2;
                    dy = eff.WorldY - cameraY - frame.Height / 2;
                    break;
            }
            DrawEffectFrame(renderer, frame, dx, dy, eff.Blend, eff.Alpha);
        }
    }

    /// <summary>✅ <c>0x00a1bdaa</c> / <c>0x00a452b6</c> / <c>0x00a46e0a</c>: draws active screen-centered battle effects (Card Slash) in <c>UiGroup.Center</c>.</summary>
    private void DrawScreenEffects(IRenderer renderer, BattleState state)
    {
        if (state.Effects.Count == 0)
            return;
        bool began = false;
        for (int i = 0; i < state.Effects.Count; i++)
        {
            var eff = state.Effects[i];
            if (eff.Finished || eff.Space != BattleEffectSpace.ScreenCenter)
                continue;
            var frames = ui.Load(eff.SpritePath);
            if (frames.Length == 0 || eff.FrameIndex >= frames.Length)
            {
                eff.MarkFinished();
                continue;
            }
            if (!began)
            {
                renderer.BeginUi(UiGroup.Center);
                began = true;
            }
            var frame = frames[eff.FrameIndex];
            int sx = OriginalScreen.Width / 2 - frame.Width / 2;
            int sy = OriginalScreen.Height / 2 - frame.Height / 2;
            DrawEffectFrame(renderer, frame, sx, sy, eff.Blend, eff.Alpha);
        }
        if (began)
            renderer.BeginUi();
    }

    private void DrawEffectFrame(IRenderer renderer, ITexture frame, int x, int y, BattleEffectBlend blend, int alpha)
    {
        switch (blend)
        {
            case BattleEffectBlend.Additive:
                renderer.DrawAdditive(frame, x, y);
                break;
            case BattleEffectBlend.Alpha when alpha < IRenderer.OpaqueAlpha:
                options.DrawBlended(renderer, frame, x, y, alpha);
                break;
            default:
                renderer.Draw(frame, x, y);
                break;
        }
    }

    /// <summary>
    /// Draws the official Victory (<c>Effect\effect_winmark.spr</c>) or Defeat (<c>Effect\effect_defeatmark.spr</c>)
    /// effect sprite centered in 800×600 (✅ <c>0x00b4e550</c> step >= 280, <c>0x00a1bc37</c> speed = 1 → 2 steps/frame).
    /// WinMark (<c>0x00a4ff38</c>) holds frame 8 for 40 cycles (<c>0x28</c>) and fades out after frame 12 (<c>0x1c − (frame − 12) · 2</c>);
    /// DefeatMark (<c>0x00a5002b</c>) holds frame 3 for 40 cycles (<c>0x28</c>) and stays opaque (<c>0x20</c>) through its final frame.
    /// There is no text summary box in the original client.
    /// </summary>
    public void DrawResultEffect(IRenderer renderer, BattleState state)
    {
        DrawScreenEffects(renderer, state);

        if (state.Phase != BattlePhase.Finishing || !state.ResultBannerShown || state.Result is not { } result)
            return;

        var effect = result == BattleEndResult.Victory ? _winMark
            : result == BattleEndResult.Defeat ? _defeatMark
            : null;
        if (effect?.Frames is not { Count: > 0 } frames)
            return;

        // ✅ 0x00a1bc37: speed = 1 (tick 0 -> 1 -> advance => 2 steps per frame/hold-cycle)
        const int stepsPerAdvance = 2, holdCycles = 0x28;
        int holdFrame = result == BattleEndResult.Victory ? 8 : 3;
        int holdSteps = holdCycles * stepsPerAdvance;
        int step = state.ResultEffectStep;
        int preHoldSteps = holdFrame * stepsPerAdvance;
        int frameIndex;
        if (step < preHoldSteps)
            frameIndex = step / stepsPerAdvance;
        else if (step < preHoldSteps + holdSteps)
            frameIndex = holdFrame;
        else
            frameIndex = holdFrame + 1 + (step - preHoldSteps - holdSteps) / stepsPerAdvance;

        if (frameIndex >= frames.Count)
            return;

        // ✅ 0x00a4ff38 (WinMark): fades out after frame 12; 0x00a50052 (DefeatMark): stays opaque (0x20)
        int alpha = result == BattleEndResult.Victory && frameIndex > 0xc
            ? Math.Max(0, 0x1c - (frameIndex - 0xc) * 2)
            : 0x20;
        if (alpha <= 0)
            return;

        var frame = frames[frameIndex];
        renderer.BeginUi(UiGroup.Center);
        if (alpha >= 0x20)
            renderer.Draw(frame, OriginalScreen.Width / 2 - frame.Width / 2, OriginalScreen.Height / 2 - frame.Height / 2);
        else
            options.DrawBlended(renderer, frame, OriginalScreen.Width / 2 - frame.Width / 2, OriginalScreen.Height / 2 - frame.Height / 2, alpha);
        renderer.BeginUi();
    }

    /// <summary>Draws the 14-frame return-to-field brighten fade (✅ <c>0x00b4e550</c> lines 395-409).</summary>
    public static void DrawReturnFade(IRenderer renderer, BattleState state)
    {
        int darkness = state.ReturnFadeDarkness;
        if (darkness <= 0)
            return;
        renderer.Darken(Math.Clamp(darkness * 28, 0, 224));
    }

    private void StepList(BattleState state, IReadOnlyList<BattleCombatant> team)
    {
        for (int i = 0; i < team.Count; i++)
        {
            var c = team[i];
            if (GetAnimator(c) is not { } animator)
                continue;
            animator.SyncAndStep(state, c);
        }
    }

    private void QueueTeam(IReadOnlyList<BattleCombatant> team, int cameraX, int cameraY)
    {
        for (int i = 0; i < team.Count; i++)
        {
            var c = team[i];
            if (c.HasFled && c.AnimStep > 30)
                continue;
            if (GetAnimator(c) is { } animator)
            {
                int alpha = c.AnimState == CombatantAnimState.Dead
                    ? DeadAlphaFor(c.Status.SpeciesId, animator.FrameOffset)
                    : IRenderer.OpaqueAlpha;
                _drawer.QueueSprite(_queue, animator.View, c.Status.SpeciesId, (int)c.WorldX - cameraX, (int)c.WorldY - cameraY, alpha);
            }
        }
    }

    /// <summary>✅ <c>0x007e79d0</c> lines 63-86: dead digimons fade from 25/32 down to 10/32 as their death frames play.</summary>
    public static int DeadAlphaFor(ushort speciesId, int frameOffset)
    {
        if (speciesId is 0x141 or 0x142 or 0x143)
            return 0;
        bool fadesToZero = speciesId is 0xfe or 0xff or 0x3f2;
        if (0x1e - frameOffset * 3 < 0xb)
            return fadesToZero ? 0 : 10;
        return Math.Clamp(0x19 - frameOffset * 3, 0, IRenderer.OpaqueAlpha);
    }

    /// <summary>✅ <c>0x00b66f60</c>: draws the active digimon's reserved action icon above its target (or itself for self actions).</summary>
    private void DrawReservedIcons(IRenderer renderer, BattleState state, int cameraX, int cameraY)
    {
        // ✅ 0x00b66f60 line 20: only drawn for the active player digimon ([DAT_01158504]+0x2ce0)
        var actor = state.ActiveDigimon;
        if (actor is null || actor.ReservedIcon == BattleActionIcon.None)
            return;

        int spriteIndex = actor.ReservedIcon switch
        {
            BattleActionIcon.Attack or BattleActionIcon.Skill1 or BattleActionIcon.Skill2 => 0,
            BattleActionIcon.Evolve1 or BattleActionIcon.Evolve2 or BattleActionIcon.Evolve3 => 1,
            BattleActionIcon.Summon => 2,
            BattleActionIcon.Capture => 3,
            BattleActionIcon.Flee => 4,
            _ => -1,
        };
        if (spriteIndex < 0)
            return;
        var anchor = actor.ReservedIcon is BattleActionIcon.Attack or BattleActionIcon.Skill1
            or BattleActionIcon.Skill2 or BattleActionIcon.Capture
            ? state.Find(actor.ReservedTarget) ?? actor
            : actor;
        var frames = ui.Load(ReserveSprites[spriteIndex]);
        int frameIdx = frames.Length > 1 ? _reserveTick / 5 % frames.Length : 0;
        if (frames.Length > 0)
        {
            bool large = anchor.Status.Stage >= 5;
            int ox = large ? LargeReserveOffsetX : ReserveOffsetX;
            int oy = large ? LargeReserveOffsetY : ReserveOffsetY;
            renderer.Draw(frames[frameIdx],
                anchor.WorldX - cameraX + ox,
                anchor.WorldY - cameraY + oy);
        }
    }

    /// <summary>✅ <c>0x00a11d50</c> (table at <c>0x01136838</c>): Y bounce offsets for damage digit steps 1..5.</summary>
    private static readonly int[] DamageBounceY = [0, 0, -9, -10, -1, 2];

    /// <summary>✅ <c>0x00a11d50</c> (<c>0x01136854</c>): vertical offset for HIT/MISS/CRIT text relative to digit height.</summary>
    private const int DamageTextBaseOffsetY = -23;

    /// <summary>✅ <c>0x00a11d50</c>: draws floating sprite damage numbers (<c>df_normal_num.spr</c>) and stationary-fade HIT/MISS/CRIT text (<c>df_normal_text.spr</c>).</summary>
    private void DrawDamagePopups(IRenderer renderer, BattleState state, int cameraX, int cameraY)
    {
        if (state.Popups.Count == 0)
            return;
        var numFrames = ui.Load(DamageNumSprite);
        var textFrames = ui.Load(DamageTextSprite);
        if (numFrames.Length == 0 && textFrames.Length == 0)
            return;

        int numW = numFrames.Length > 0 ? numFrames[0].Width : 0;
        int numH = numFrames.Length > 0 ? numFrames[0].Height : 0;

        for (int i = 0; i < state.Popups.Count; i++)
        {
            var p = state.Popups[i];
            int step = p.ElapsedSteps;
            int anchorX = p.WorldX - cameraX + DamageOffsetX;
            int anchorY = p.WorldY - cameraY - Math.Min(p.Height, DamageMaxHeight) + DamageOffsetY;

            // ✅ 0x00a11d50 lines 88-111: digits bounce (steps 1..5), hold at -10 (steps 6..18), then rise & fade (step >= 19)
            int numY = anchorY;
            int numAlpha = 0x20;
            int numPhase = 0;
            if (step >= 1 && step <= 5)
            {
                numY += DamageBounceY[step];
                numPhase = step - 1;
            }
            else if (step >= 6 && step < 0x13)
            {
                numY -= 10;
                numPhase = 5;
            }
            else if (step >= 0x13)
            {
                numY += (0x0d - step) * 2;
                numAlpha = Math.Clamp(0x56 - step * 3, 0, 0x20);
                numPhase = Math.Min(9, step - 0x0d);
            }

            // Draw digits right-to-left (0x00a11d50 lines 149-178)
            if (numAlpha > 0 && p.Kind != DamageKind.Miss && p.Damage > 0 && numFrames.Length > 0)
            {
                string digits = p.Damage.ToString();
                int x = anchorX;
                int critOffset = p.Kind is DamageKind.Critical or DamageKind.Special ? 100 : 0;
                for (int d = digits.Length - 1; d >= 0; d--)
                {
                    int digit = digits[d] - '0';
                    int frameIdx = critOffset + digit * 10 + numPhase;
                    if (frameIdx >= 0 && frameIdx < numFrames.Length)
                        options.DrawBlended(renderer, numFrames[frameIdx], x, numY, numAlpha);
                    x -= DamageDigitStepX;
                }
            }

            // ✅ 0x00a11d50 lines 55-59 & 113-138: HIT/MISS/CRIT anchors to fixed (anchorX + numW/2, anchorY + numH - 23),
            // slides in over steps 6..9, then STAYS STATIONARY at (+16, -12) and fades in place (0x32 - step) from step 19+
            if (textFrames.Length > 0 && step >= 6)
            {
                int textBase = p.Kind switch
                {
                    DamageKind.Hit => 0,
                    DamageKind.Miss => 4,
                    DamageKind.Critical => 8,
                    DamageKind.Special => 12,
                    _ => -1,
                };
                if (textBase >= 0)
                {
                    int tx = anchorX + numW / 2;
                    int ty = anchorY + numH + DamageTextBaseOffsetY;
                    int textAlpha;
                    int textPhase;
                    if (step < 10)
                    {
                        tx += step * 4 - 0x18;
                        ty += (6 - step) * 3;
                        textAlpha = Math.Clamp(step * 2 + 0x0e, 0, 0x20);
                        textPhase = step - 6;
                    }
                    else if (step < 0x13)
                    {
                        tx += 0x10;
                        ty -= 0x0c;
                        textAlpha = 0x20;
                        textPhase = 3;
                    }
                    else
                    {
                        tx += 0x10;
                        ty -= 0x0c;
                        textAlpha = Math.Clamp(0x32 - step, 0, 0x20);
                        textPhase = 3;
                    }

                    int textFrame = textBase + textPhase;
                    if (textAlpha > 0 && textFrame < textFrames.Length)
                        options.DrawBlended(renderer, textFrames[textFrame], tx, ty, textAlpha);
                }
            }
        }
    }

    private CombatantAnimator? GetAnimator(BattleCombatant combatant)
    {
        if (_animators.TryGetValue(combatant.Serial, out var entry) && entry.SpeciesId == combatant.Status.SpeciesId)
            return entry.Animator;
        int spriteId = SpeciesTables.SpriteId(combatant.Status.SpeciesId);
        if (sprites.OpenDigimon(spriteId) is not { } view)
            return null;
        var anim = new CombatantAnimator(view, combatant.Status.SpeciesId, combatant.Direction);
        _animators[combatant.Serial] = (combatant.Status.SpeciesId, anim);
        return anim;
    }

    /// <summary>
    /// 1:1 battle sprite animator (<c>0x007f4080</c>, <c>0x007f55d0</c>, <c>0x0085e4c0</c>, <c>0x00b1ed70</c>):
    /// supports Battle Idle (<c>0x11</c> fallback <c>1</c>), exact impact frame (<c>offset == 7</c>), post-attack
    /// BattleIdle recovery (<c>offset 6</c> / <c>3</c>), <c>TwoStepSpecies</c>, and Dead (<c>8</c>) freezing on the last frame.
    /// </summary>
    private sealed class CombatantAnimator
    {
        /// <summary>✅ <c>0x00b1ed70</c>: species whose frames always hold 2 extra steps (3 steps per frame).</summary>
        private static readonly HashSet<int> TwoStepSpecies = [0x11b, 0x11c, 0x15d, 0x343, 0x360];

        private readonly SpriteAnimator _view;
        private readonly int _speciesId;
        private CombatantAnimState _lastState;
        private int _animation;
        private Direction _direction;
        private int _offset;
        private int _counter;

        public CombatantAnimator(SpriteAnimator view, int speciesId, Direction initialDirection)
        {
            _view = view;
            _speciesId = speciesId;
            _direction = initialDirection;
            bool hasBattleIdle = _view.Ani.Range(BattleCombatant.AnimBattleIdle, (int)initialDirection).Count > 0;
            Switch(hasBattleIdle ? BattleCombatant.AnimBattleIdle : BattleCombatant.AnimStanding, startOffset: 0);
        }

        public SpriteAnimator View => _view;
        public int FrameOffset => _offset;

        public void SyncAndStep(BattleState state, BattleCombatant combatant)
        {
            _direction = combatant.Direction;
            bool hasBattleIdle = _view.Ani.Range(BattleCombatant.AnimBattleIdle, (int)_direction).Count > 0;
            int targetAnim = BattleCombatant.AnimationIdFor(combatant.AnimState, hasBattleIdle);
            if (_view.Ani.Range(targetAnim, (int)_direction).Count == 0 && _view.Ani.Range(targetAnim, 0).Count == 0)
                targetAnim = hasBattleIdle ? BattleCombatant.AnimBattleIdle : BattleCombatant.AnimStanding;

            bool stateChanged = _lastState != combatant.AnimState;
            if (_animation != targetAnim || stateChanged)
            {
                _lastState = combatant.AnimState;
                int startOffset = combatant.AnimState == CombatantAnimState.PostAttackPause ? combatant.PostAttackStartOffset : 0;
                Switch(targetAnim, startOffset);
            }

            var range = _view.Ani.Range(_animation, (int)_direction);
            if (range.Count == 0)
                range = _view.Ani.Range(_animation, 0);
            if (range.Count == 0)
                return;

            // ✅ 0x007f4080 lines 241-247: Dead (anim 8) freezes on the last frame and never loops
            if (_animation == BattleCombatant.AnimDead && _offset >= range.Count - 1)
            {
                _offset = range.Count - 1;
                _view.ShowFrame(_animation, range.Start + _offset);
                return;
            }

            if (_offset > range.Count - 1)
                _offset = 0;

            int frame = range.Start + _offset;
            _view.ShowFrame(_animation, frame);

            int duration = TwoStepSpecies.Contains(_speciesId)
                ? 2
                : (frame >= 0 && frame < _view.Ani.Frames.Count ? (short)_view.Ani.Frames[frame].Unknown : 0);

            // ✅ 0x00856433 + 0x00a4d4cc: spawn pending skill effect on its cast frame synced to the digimon's frame duration
            if (combatant.IsAttackAnim && _counter == 0 && combatant.PendingSkillEffect is { } pending)
            {
                int triggerFrame = Math.Min(pending.SpawnFrame, Math.Max(0, range.Count - 2));
                if (_offset >= triggerFrame)
                {
                    int wx = pending.UseActorPosition ? combatant.WorldX : pending.WorldX;
                    int wy = pending.UseActorPosition ? combatant.WorldY : pending.WorldY;
                    state.SpawnEffect(pending.SpritePath, pending.Space, wx, wy,
                        stepsPerFrame: Math.Max(1, duration + 1), blend: BattleEffectBlend.Additive);
                    combatant.ClearPendingSkillEffect();
                }
            }

            // ✅ 0x007f55d0 default case: basic attack impacts at offset 7 (clamped for short animations); skills at final frame
            int impactFrame = combatant.AnimState == CombatantAnimState.Attacking
                ? Math.Min(7, range.Count - 1)
                : range.Count - 1;
            if (combatant.IsAttackAnim && _counter == 0 && _offset == impactFrame)
                combatant.NotifyAttackImpact();

            if (_counter < duration)
            {
                _counter++;
                return;
            }

            _counter = 0;
            _offset++;

            if (_offset >= range.Count)
            {
                if (_animation == BattleCombatant.AnimDead)
                {
                    _offset = range.Count - 1;
                }
                else if (combatant.IsOneShotAnim)
                {
                    _offset = range.Count - 1;
                    combatant.NotifyOneShotComplete();
                }
                else
                {
                    _offset = 0;
                }
            }
        }

        private void Switch(int animation, int startOffset)
        {
            var range = _view.Ani.Range(animation, (int)_direction);
            if (range.Count == 0)
                range = _view.Ani.Range(animation, 0);
            if (range.Count == 0)
                return;
            _animation = animation;
            _offset = Math.Clamp(startOffset, 0, Math.Max(0, range.Count - 1));
            _counter = 0;
            _view.ShowFrame(animation, range.Start + _offset);
        }
    }
}
