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
    private readonly Dictionary<Serial, (ushort SpeciesId, SpriteAnimator View)> _views = [];
    private int _reserveTick;
    private int _activeRingTick;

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

    /// <summary>Advances the HUD-side counters (reserved icon, turn ring) by one 30 Hz step.</summary>
    public void Step()
    {
        _reserveTick = (_reserveTick + 1) % 10;
        _activeRingTick++;
    }

    /// <summary>Forgets the digimon sprites when leaving battle.</summary>
    public void Clear() => _views.Clear();

    /// <summary>Draws the battlefield ground, active turn ring, objects, y-sorted combatants, and world-space battle effects.</summary>
    public void DrawWorld(IRenderer renderer, FieldMap map, int mapId, BattleState state, SpriteOptions spriteOptions)
    {
        var viewport = renderer.WorldViewport;
        var (mapCameraX, mapCameraY) = Camera(map, viewport);
        var (entityCameraX, entityCameraY) = EntityCamera(viewport);
        map.DrawGround(renderer, mapCameraX, mapCameraY);

        // ✅ 0x00a0d340 lines 148-175 (0x00a0ee50..0x00a0ef29): effect_turn.spr under active player digimon
        //    (frame 0 while ServerGauge +0x8bc < MaxGauge +0x8e8; animated every 2 steps when full, additive mode 1)
        if (state.ActiveDigimon is { IsAlive: true, IsStanding: true } active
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
            if (c.HasFled || !c.IsAlive || !c.IsStanding)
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
            if (hovered.Side == BattleTeamSide.Enemy && hovered.IsStanding && hovered.IsAlive)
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

    /// <summary>
    /// ✅ <c>0x00a45230</c> (draw table <c>0x00a47e80</c>): each world effect at its anchor − camera + halves·W/2 (and H), with its
    /// blend. Before them, the darkening of the skills (<c>0x00b498d0</c>: <c>max(1, +0x18397)</c> while <c>+0x18394</c>, with the
    /// <c>card</c> option).
    /// </summary>
    private void DrawWorldEffects(IRenderer renderer, BattleState state, int cameraX, int cameraY)
    {
        if (state.ScreenDimOn && options.Card)
            renderer.Darken(Math.Clamp(Math.Max(1, state.ScreenDimLevel) * 28, 0, 224));
        for (int i = 0; i < state.Effects.Count; i++)
        {
            var eff = state.Effects[i];
            if (eff.Finished || eff.Space == BattleEffectSpace.ScreenCenter)
                continue;
            var frames = ui.Load(eff.SpritePath);
            if (eff.FrameIndex < 0 || eff.FrameIndex >= frames.Length)
                continue;
            var frame = frames[eff.FrameIndex];
            int dx = eff.AnchorX - cameraX + eff.Motion.XHalves * frame.Width / 2;
            int dy = eff.AnchorY - cameraY + eff.Motion.YHalves * frame.Height / 2;
            DrawEffectFrame(renderer, frame, dx, dy, eff.Blend, eff.Alpha);
        }
    }

    /// <summary>
    /// ✅ <c>0x00a1bdaa</c> / <c>0x00a452b6</c> / <c>0x00a46e0a</c>: draws active screen-centered battle effects (Card Slash) in
    /// <c>UiGroup.Center</c>; before them the exclusive characteristic banners at their screen point (<c>0x00a245e0</c>, colour-key).
    /// </summary>
    private void DrawScreenEffects(IRenderer renderer, BattleState state)
    {
        if (state.Effects.Count == 0 && state.Banners.Count == 0)
            return;
        bool began = false;
        for (int i = 0; i < state.Banners.Count; i++)
        {
            var banner = state.Banners[i];
            var frames = ui.Load(banner.SpritePath);
            if (banner.Finished || banner.FrameIndex < 0 || banner.FrameIndex >= frames.Length)
                continue;
            if (!began)
            {
                renderer.BeginUi(UiGroup.Center);
                began = true;
            }
            DrawEffectFrame(renderer, frames[banner.FrameIndex], banner.WorldX, banner.WorldY, banner.Blend, banner.Alpha);
        }
        for (int i = 0; i < state.Effects.Count; i++)
        {
            var eff = state.Effects[i];
            if (eff.Finished || eff.Space != BattleEffectSpace.ScreenCenter)
                continue;
            var frames = ui.Load(eff.SpritePath);
            if (eff.FrameIndex >= frames.Length)
                continue;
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
            case BattleEffectBlend.Alpha:
                DrawAlpha(renderer, frame, x, y, alpha);
                break;
            default:
                renderer.Draw(frame, x, y);
                break;
        }
    }

    /// <summary>
    /// Draws the screen effects (Card Slash) and the victory / defeat mark (<see cref="BattleResultMark"/>, effects 0x59 / 0x5a)
    /// centred in 800×600 (✅ <c>0x00a1bc4b</c>: <c>400 − w/2, 300 − h/2</c>).
    /// </summary>
    public void DrawResultEffect(IRenderer renderer, BattleState state)
    {
        DrawScreenEffects(renderer, state);
        if (state.ResultMark is not { Finished: false } mark || mark.Outcome == BattleOutcome.Fled)
            return;
        var effect = mark.Outcome == BattleOutcome.Victory ? _winMark : _defeatMark;
        if (effect.Frames is not { Count: > 0 } frames || mark.Frame >= frames.Count)
            return;
        var frame = frames[mark.Frame];
        int x = OriginalScreen.Width / 2 - frame.Width / 2;
        int y = OriginalScreen.Height / 2 - frame.Height / 2;
        renderer.BeginUi(UiGroup.Center);
        if (mark.Alpha >= IRenderer.OpaqueAlpha)
            renderer.Draw(frame, x, y);
        else if (mark.Alpha > 0)
            options.DrawBlended(renderer, frame, x, y, mark.Alpha);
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

    /// <summary>
    /// ✅ <c>0x007e79d0</c>: the frame the logic chose (<c>.ani</c> start of the animation in the direction + offset); dead
    /// digimons fade (<see cref="DeadAlphaFor"/>), a captured one fades out step by step (<c>+0x208 == 7</c>).
    /// </summary>
    private void QueueTeam(IReadOnlyList<BattleCombatant> team, int cameraX, int cameraY)
    {
        for (int i = 0; i < team.Count; i++)
        {
            var c = team[i];
            if (GetView(c) is not { } view)
                continue;
            var range = view.Ani.Range(c.Animation, (int)c.Direction);
            if (range.Count > 0)
                view.ShowFrame(c.Animation, range.Start + Math.Min(c.FrameOffset, range.Count - 1));
            int alpha = IRenderer.OpaqueAlpha;
            if (c.ActionStep == 7)
                alpha = c.StepCapturedFade();
            else if (c.IsDead)
                alpha = DeadAlphaFor(c.Status.SpeciesId, c.FrameOffset);
            _drawer.QueueSprite(_queue, view, c.Status.SpeciesId, c.WorldX - cameraX, c.WorldY - cameraY, alpha);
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

    /// <summary>✅ <c>0x00a11d50</c>: the digits' height offsets for steps 1..6 (table <c>0x01136838</c>).</summary>
    private static readonly int[] DamageBounceY = [0, 0, -9, -10, -1, 2, -16];

    /// <summary>✅ <c>0x00a11d50</c> (<c>0x01136854</c>): the text sits this far below the top of the digits.</summary>
    private const int DamageTextBaseOffsetY = -23;

    /// <summary>
    /// ✅ <c>0x00a11d50</c> with the damage font of <c>+0x3735</c> (<see cref="DamageFonts"/>, <c>0x00a151b0</c>): digits right to
    /// left, 0x21 px apart. Sets below 5 animate: digit frame <c>phase + digit·10</c> (+100 for CRIT/special), text frame
    /// <c>text phase + 0/4/8/12</c> (HIT/MISS/CRIT/special); sets from 5 have one frame per glyph (digit, digit + 10; text 0..3)
    /// and draw their mark (<c>_ef</c>) left of the digits on CRIT/special. Steps 1..6 bounce (set 2: 2 px up a step), 7..18 hold
    /// 10 px up (phase 5), from 19 they rise and fade (set 2: 10 px a step, alpha <c>0x32 − step</c>, phase <c>(step % 10) / 2 + 5</c>;
    /// others: 2 px, <c>0x56 − 3·step</c>, phase <c>step − 13</c> cycling 6..9). The text enters on steps 6..9, holds at (+16, −12)
    /// and fades from step 19 (<c>0x32 − step</c>); MISS is the text alone (value 0). ❓ The number override <c>+0xb14</c> is not ported.
    /// </summary>
    private void DrawDamagePopups(IRenderer renderer, BattleState state, int cameraX, int cameraY)
    {
        var font = DamageFonts.Of(state.DamageFont);
        var numFrames = ui.Load(font.Digits);
        var textFrames = ui.Load(font.Text);
        var markFrames = font.Mark is { } mark ? ui.Load(mark) : [];
        if (numFrames.Length == 0 || textFrames.Length == 0)
            return;
        int set = state.DamageFont < DamageFonts.Count ? state.DamageFont : 0;
        DrawTeamPopups(state.TeamB);
        DrawTeamPopups(state.TeamA);

        void DrawTeamPopups(IReadOnlyList<BattleCombatant> team)
        {
            for (int i = 0; i < team.Count; i++)
                if (team[i].Popup is { } popup)
                    DrawPopup(renderer, team[i], popup, set, numFrames, textFrames, markFrames, cameraX, cameraY);
        }
    }

    private void DrawPopup(IRenderer renderer, BattleCombatant c, DamagePopup popup, int set, ITexture[] numFrames,
        ITexture[] textFrames, ITexture[] markFrames, int cameraX, int cameraY)
    {
        if (popup.Value < 0)
            return;
        int step = popup.Step;
        int x = c.WorldX - cameraX + DamageOffsetX;
        int y = c.WorldY - cameraY - Math.Min(c.NameHeight, DamageMaxHeight) + DamageOffsetY;
        int textX = x + numFrames[0].Width / 2;
        int textY = y + numFrames[0].Height + DamageTextBaseOffsetY;
        bool animated = set < DamageFonts.FirstSingleFrameSet;

        int numAlpha = 0x20, phase = 0;
        if (step is >= 1 and <= 6)
        {
            y += set == DamageFonts.OldSet ? -2 * step : DamageBounceY[step];
            phase = step - 1;
        }
        if (step is >= 7 and <= 0x12)
        {
            y -= 10;
            phase = 5;
        }
        if (step > 0x12)
        {
            if (set == DamageFonts.OldSet)
            {
                y += (0x11 - step) * 10;
                numAlpha = 0x32 - step;
                phase = step % 10 / 2 + 5;
            }
            else
            {
                y += (0xd - step) * 2;
                numAlpha = 0x56 - step * 3;
                phase = step - 0xd;
                if (phase > 9)
                    phase = (phase & 3) + 6;
            }
        }

        bool showText = false;
        int textAlpha = 0x20, textPhase = 0;
        if (step is >= 6 and <= 9)
        {
            textX += step * 4 - 0x18;
            textY += (6 - step) * 3;
            textAlpha = step * 2 + 0xe;
            textPhase = step - 6;
            showText = true;
        }
        if (step >= 10)
        {
            textX += 0x10;
            textY -= 0xc;
            textPhase = 3;
            showText = true;
            if (step > 0x12)
                textAlpha = 0x32 - step;
        }

        int textFrame;
        if (popup.Value == 0)
        {
            if (!showText || popup.Kind != DamageKind.Miss)
                return;
            textFrame = animated ? textPhase + 4 : 1;
        }
        else
        {
            bool strong = popup.Kind is DamageKind.Critical or DamageKind.Special;
            string digits = popup.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int digitX = x;
            for (int d = digits.Length - 1; d >= 0; d--)
            {
                int digit = digits[d] - '0';
                int frame = -1;
                if (popup.Kind == DamageKind.Hit)
                    frame = animated ? Math.Min(phase, 9) + digit * 10 : digit;
                else if (strong)
                    frame = animated ? Math.Min(phase, 9) + digit * 10 + 100 : digit + 10;
                if (frame >= 0 && frame < numFrames.Length)
                    DrawAlpha(renderer, numFrames[frame], digitX, y, numAlpha);
                digitX -= DamageDigitStepX;
            }
            if (strong && markFrames.Length > 0)
                DrawAlpha(renderer, markFrames[0], digitX, y, numAlpha);
            if (!showText)
                return;
            switch (popup.Kind)
            {
                case DamageKind.Hit:
                    textFrame = animated ? textPhase : 0;
                    break;
                case DamageKind.Critical:
                    textFrame = animated ? textPhase + 8 : 2;
                    break;
                case DamageKind.Special:
                    textFrame = animated ? textPhase + 0xc : 3;
                    break;
                default:
                    return;
            }
        }
        if (textFrame < textFrames.Length)
            DrawAlpha(renderer, textFrames[textFrame], textX, textY, textAlpha);
    }

    private void DrawAlpha(IRenderer renderer, ITexture frame, int x, int y, int alpha)
    {
        if (alpha >= IRenderer.OpaqueAlpha)
            renderer.Draw(frame, x, y);
        else if (alpha > 0)
            options.DrawBlended(renderer, frame, x, y, alpha);
    }

    private SpriteAnimator? GetView(BattleCombatant combatant)
    {
        if (_views.TryGetValue(combatant.Serial, out var entry) && entry.SpeciesId == combatant.Status.SpeciesId)
            return entry.View;
        if (sprites.OpenDigimon(combatant.Status.SpeciesId) is not { } view)
            return null;
        _views[combatant.Serial] = (combatant.Status.SpeciesId, view);
        return view;
    }
}
