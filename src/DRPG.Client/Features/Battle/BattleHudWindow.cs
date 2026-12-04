using DRPG.Client.Data;
using DRPG.Client.Scenes;
using DRPG.Client.Ui;
using DRPG.Engine.Platform;
using DRPG.Engine.Rendering;
using DRPG.Shared.Packets.Map;

namespace DRPG.Client.Features.Battle;

/// <summary>
/// The battle command, skill, Card Slash, summon, evolve and flee UI (✅ v322 <c>0x00b67b10</c>, <c>0x00b68320</c>,
/// <c>0x00b65470</c>, <c>0x00b65a70</c>, <c>0x00b664a0</c>, <c>0x00b666a0</c>, <c>0x00b68870</c>, <c>0x00b68e30</c>).
/// Every position is the original 800×600 coordinate inside an anchored <see cref="UiGroup"/> (docs/arquitetura/resolucao.md).
/// </summary>
public sealed class BattleHudWindow(GameContext game, UiSprites ui, Tooltips tooltips, BattleState state, BattleActions actions)
{
    /// <summary>Top-left Card Slash remaining counter (<c>0x00b4e550</c> lines 768-820).</summary>
    public static readonly UiGroup TopLeftGroup = UiGroup.TopLeft;

    /// <summary>Top-right command/Card Slash/skill/evolve strip anchored together.</summary>
    public static readonly UiGroup TopBarGroup = UiGroup.TopRight;

    /// <summary>Top-center Summon Digimon strip (<c>0x00b68870</c> / <c>0x00b68e30</c>).</summary>
    public static readonly UiGroup SummonPanelGroup = new(Anchor.TopCenter);

    /// <summary>Bottom-right Flee button anchored with the main bottom bar.</summary>
    public static readonly UiGroup BottomBarGroup = FieldHud.BottomBarGroup;

    // ✅ 0x009b8d30 / 0x009b8ac0: card icon sheet (frame index from Card_Info_US.dat column 11 / +0x3c)
    public const string CardIconSprite = "sprite\\nc_001.spr";

    // ✅ 0x00b4e550 lines 768-820: Card Slash remaining turns counter (frame 10 bg at (0, 0), tens at (75, 7), ones at (76 + w0, 7))
    public const string CardSlashCounterSprite = "dr2_main_001_013";
    public const int CardCounterBgFrame = 10, CardCounterTensX = 0x4b, CardCounterOnesBaseX = 0x4c, CardCounterY = 7;

    // ✅ 0x00b67b10: background frames 0, 1, 2 (and dropdown frame 3, 0x00b666a0) of GUI\dr2_main_001_001.spr
    public const string PanelSpriteName = "dr2_main_001_001";
    public const int CommandBgX = 0x209, CommandBgY = 0;        // (521, 0) frame 0
    public const int SkillBgX = 0x2eb, SkillBgY = 0;            // (747, 0) frame 1
    public const int CardBgX = 0x27b, CardBgY = 0;              // (635, 0) frame 2

    // ✅ 0x00b68320 + 0x00b65a70: Capture, Summon, Evolve (top bar) and Flee (bottom bar)
    public const string CaptureSpriteName = "dr2_main_001_002";
    public const string FleeSpriteName = "dr2_main_001_003";
    public const string SummonSpriteName = "dr2_main_001_004";
    public const string EvolveSpriteName = "dr2_main_001_005";
    public const int CaptureX = 0x20e, CaptureY = 0x12;         // (526, 18)
    public const int SummonX = 0x232, SummonY = 0x12;           // (562, 18)
    public const int EvolveX = 0x256, EvolveY = 0x12;           // (598, 18)
    public const int FleeX = 0x2e8, FleeY = 0x1dd;              // (744, 477)
    public const int FleeFrameX = FleeX - 4, FleeFrameY = FleeY - 4;    // ✅ 0x00b65a70 lines 253-254

    // ✅ 0x00b68320 + 0x00b65470: Attack (F1), Skill 1 (F2), Skill 2 (F3)
    public const string AttackSpriteName = "dr2_main_001_006";
    public const string Skill1SpriteName = "dr2_main_001_007";
    public const string Skill2SpriteName = "dr2_main_001_008";
    public const int AttackX = 0x2ee, AttackY = 0x14;           // (750, 20)
    public const int Skill1X = 0x2ee, Skill1Y = 0x35;           // (750, 53)
    public const int Skill2X = 0x2ee, Skill2Y = 0x56;           // (750, 86)

    // ✅ 0x00b68320 + 0x00b666a0: 3 Card Slash slots (32x32) and 6-row dropdown (step 0x26 = 38 px)
    public static readonly int[] CardSlotX = [0x27f, 0x2a3, 0x2c7];     // 639, 675, 711
    public const int CardSlotY = 0x12;                                  // 18
    public const int CardSlotSize = 0x20;                               // 32
    public const int CardDropdownStepY = 0x26;                          // 38
    public const int CardSlotCount = 3, CardInventorySlots = 6;

    // ✅ 0x00b68870 & 0x00b68e30: Summon (Call Digimon) panel (GUI\dr2_main_001_009.spr at (249, 0), 4 slots 64x64)
    public const string SummonPanelSpriteName = "dr2_main_001_009";
    public const int SummonBgX = 0xf9, SummonBgY = 0;                   // (249, 0)
    public static readonly int[] SummonSlotX = [0xfc, 0x140, 0x183, 0x1c6]; // 252, 320, 387, 454
    public static readonly int[] SummonSlotY = [4, 3, 3, 3];
    public const int SummonSlotSize = 0x40;                             // 64

    // ✅ 0x00b65a70 lines 322-413 + 0x00b664a0 + 0x00b68320 lines 26-28: Evolve panel
    public const string EvolvePanelSpriteName = "dr2_main_001_000";
    public static readonly string[] EvolveStageSprites = ["dr2_main_001_010", "dr2_main_001_011", "dr2_main_001_012"];
    public const int EvolveBgX = 0x22f - 6, EvolveBgY = 0x37;           // (553, 55)
    public const int SubOptionX = 0x22f;                                // 559
    public static readonly int[] SubOptionY = [0x37, 0x5a, 0x7d];       // 55, 90, 125
    public const int EvolvePortraitOffsetX = 0x2c, EvolvePortraitOffsetY = 5; // ✅ 0x00b664a0 lines 33-34

    // ✅ 0x00b65a70 tooltips & 0x00b4e550 capture prompt
    public const int CaptureHint = 0xf6a, FleeHint = 0xf6b, SummonHint = 0xf6c, EvolveHint = 0xf6d;
    public const int CapturePromptText = 0xede;
    private const int SummonBgAlpha = 0x16, UnavailablePortraitAlpha = 0x10;

    private const string FallbackPortrait = "sprite\\icon_065.spr";

    private Button? _capture, _summon, _evolve, _flee;
    private Button? _attack, _skill1, _skill2;
    private Button[]? _evolveStageButtons;
    private int _openCardDropdown = -1;
    private bool _summonPanelOpen;
    private bool _evolvePanelOpen;
    private (UiGroup Group, int X, int Y, string Text)? _pendingHint;

    public bool SummonPanelOpen => _summonPanelOpen;
    public bool EvolvePanelOpen => _evolvePanelOpen;
    public int OpenCardDropdown => _openCardDropdown;

    public void ResetPopups()
    {
        _openCardDropdown = -1;
        _summonPanelOpen = false;
        _evolvePanelOpen = false;
    }

    /// <summary>True when (<paramref name="logicalX"/>, <paramref name="logicalY"/>) hits any part of the battle UI.</summary>
    public bool Covers(int logicalX, int logicalY, PresentationLayout layout)
    {
        var (tx, ty) = TopBarGroup.ToOriginal(logicalX, logicalY, layout);
        if (tx >= CommandBgX && tx < OriginalScreen.Width && ty >= 0 && ty < 120)
            return true;
        if (_openCardDropdown >= 0)
        {
            int cx = CardSlotX[_openCardDropdown];
            if (tx >= cx - 4 && tx < cx + CardSlotSize + 4 && ty >= CardSlotY && ty < CardSlotY + CardDropdownStepY * (CardInventorySlots + 1))
                return true;
        }
        if (_evolvePanelOpen && tx >= EvolveBgX && tx < EvolveBgX + 120 && ty >= EvolveBgY && ty < SubOptionY[^1] + 40)
            return true;

        if (_summonPanelOpen)
        {
            var (sx, sy) = SummonPanelGroup.ToOriginal(logicalX, logicalY, layout);
            if (sx >= SummonBgX && sx < SummonSlotX[^1] + SummonSlotSize + 8 && sy >= SummonBgY && sy < SummonBgY + 80)
                return true;
        }

        var (bx, by) = BottomBarGroup.ToOriginal(logicalX, logicalY, layout);
        if (bx >= FleeFrameX && bx < FleeFrameX + 48 && by >= FleeFrameY && by < FleeFrameY + 48)
            return true;

        return false;
    }

    /// <summary>✅ <c>0x00b65470</c> / <c>0x00b65a70</c> / <c>0x00b666a0</c> / <c>0x00b498d0</c>: battle keyboard shortcuts.</summary>
    public bool HandleKey(KeyEvent key)
    {
        if (!state.InputEnabled)
            return false;

        switch (key.Key)
        {
            case GameKey.Tab:
                state.CycleActiveDigimon();
                return true;
            case GameKey.F1:
                actions.SetAttackMode(BattleAttackMode.Attack);
                return true;
            case GameKey.F2:
                actions.SetAttackMode(BattleAttackMode.Skill1);
                return true;
            case GameKey.F3:
                actions.SetAttackMode(BattleAttackMode.Skill2);
                return true;
            case GameKey.C:
                CloseSubPanels();
                actions.ToggleCaptureMode();
                return true;
            case GameKey.A when !key.Shift:
                // ✅ 0x00b65a70 line 50: key A cancels Capture targeting mode
                state.CaptureMode = false;
                return true;
            case GameKey.Q when key.Shift:
                // ✅ 0x00b65a70 lines 65-85: Shift+Q/A/Z quick-evolve Champion/Ultimate/Mega
                CloseSubPanels();
                actions.RequestEvolve(0);
                return true;
            case GameKey.A when key.Shift:
                CloseSubPanels();
                actions.RequestEvolve(1);
                return true;
            case GameKey.Z when key.Shift:
                CloseSubPanels();
                actions.RequestEvolve(2);
                return true;
            case GameKey.R:
                _evolvePanelOpen = false;
                _openCardDropdown = -1;
                _summonPanelOpen = !_summonPanelOpen;
                return true;
            case GameKey.E:
                _summonPanelOpen = false;
                _openCardDropdown = -1;
                _evolvePanelOpen = !_evolvePanelOpen;
                if (_evolvePanelOpen)
                    actions.RequestEvolutionList();
                return true;
            case GameKey.X when key.Ctrl:
                CloseSubPanels();
                actions.RequestFlee();
                return true;
            case GameKey.Grave:
                if (_openCardDropdown >= 0)
                {
                    actions.UnequipCard(_openCardDropdown);
                    _openCardDropdown = -1;
                }
                else
                {
                    actions.UnequipAllCards();
                }
                return true;
            case GameKey.D1:
                HandleNumberKey(0);
                return true;
            case GameKey.D2:
                HandleNumberKey(1);
                return true;
            case GameKey.D3:
                HandleNumberKey(2);
                return true;
            case GameKey.D4 when _openCardDropdown >= 0:
                HandleNumberKey(3);
                return true;
            case GameKey.D5 when _openCardDropdown >= 0:
                HandleNumberKey(4);
                return true;
            case GameKey.D6 when _openCardDropdown >= 0:
                HandleNumberKey(5);
                return true;
            case GameKey.Escape when _openCardDropdown >= 0 || _summonPanelOpen || _evolvePanelOpen || state.CaptureMode:
                CloseSubPanels();
                state.CaptureMode = false;
                return true;
            default:
                return false;
        }
    }

    private void HandleNumberKey(int index)
    {
        if (_openCardDropdown >= 0)
        {
            actions.EquipCard(_openCardDropdown, index);
            _openCardDropdown = -1;
        }
        else if (index < CardSlotCount)
        {
            _summonPanelOpen = false;
            _evolvePanelOpen = false;
            _openCardDropdown = index;
        }
    }

    private void CloseSubPanels()
    {
        _openCardDropdown = -1;
        _summonPanelOpen = false;
        _evolvePanelOpen = false;
    }

    /// <summary>Draws and updates all battle HUD controls for this frame.</summary>
    public void Frame(IRenderer renderer, MouseState mouse)
    {
        EnsureButtons();
        _pendingHint = null;
        var layout = renderer.Presentation;
        var topMouse = mouse.For(TopBarGroup, layout);
        var bottomMouse = mouse.For(BottomBarGroup, layout);

        renderer.BeginUi(TopLeftGroup);
        DrawCardSlashCounter(renderer);

        renderer.BeginUi(TopBarGroup);
        DrawBackgroundPanels(renderer);
        DrawCommandButtons(renderer, topMouse);
        DrawSkillButtons(renderer, topMouse);
        DrawCardSlashSlots(renderer, topMouse);
        if (_evolvePanelOpen && state.InputEnabled)
            DrawEvolvePanel(renderer, topMouse);

        if (_summonPanelOpen && state.InputEnabled)
        {
            renderer.BeginUi(SummonPanelGroup);
            DrawSummonPanel(renderer, mouse.For(SummonPanelGroup, layout));
        }

        renderer.BeginUi(BottomBarGroup);
        DrawFleeButton(renderer, bottomMouse);

        // ✅ 0x00b4e550 lines 758-761: centered capture targeting prompt text[0xede] at (400, 300)
        if (state.CaptureMode && state.InputEnabled)
        {
            string prompt = game.Texts[CapturePromptText];
            if (!string.IsNullOrEmpty(prompt))
            {
                renderer.BeginUi(UiGroup.Center);
                int textW = game.Text.Measure(renderer, prompt).Width;
                game.Text.Draw(renderer, prompt, OriginalScreen.Width / 2 - textW / 2, OriginalScreen.Height / 2, 0xFFFFFF, shadow: true);
            }
        }

        // Draw hovered tooltip LAST so it always appears above all battle HUD panels and buttons
        if (_pendingHint is { } hint)
        {
            renderer.BeginUi(hint.Group);
            tooltips.DrawPanel(renderer, game.SpriteOptions, hint.Text, hint.X, hint.Y);
        }
        renderer.BeginUi();
    }

    private void EnsureButtons()
    {
        if (_attack is not null)
            return;
        _capture = new Button(ui.Gui(CaptureSpriteName), CaptureX, CaptureY);
        _summon = new Button(ui.Gui(SummonSpriteName), SummonX, SummonY);
        _evolve = new Button(ui.Gui(EvolveSpriteName), EvolveX, EvolveY);
        _flee = new Button(ui.Gui(FleeSpriteName), FleeX, FleeY);
        _attack = new Button(ui.Gui(AttackSpriteName), AttackX, AttackY);
        _skill1 = new Button(ui.Gui(Skill1SpriteName), Skill1X, Skill1Y);
        _skill2 = new Button(ui.Gui(Skill2SpriteName), Skill2X, Skill2Y);
        _evolveStageButtons =
        [
            new Button(ui.Gui(EvolveStageSprites[0]), SubOptionX, SubOptionY[0]),
            new Button(ui.Gui(EvolveStageSprites[1]), SubOptionX, SubOptionY[1]),
            new Button(ui.Gui(EvolveStageSprites[2]), SubOptionX, SubOptionY[2]),
        ];
    }

    private void DrawBackgroundPanels(IRenderer renderer)
    {
        var panel = ui.Gui(PanelSpriteName);
        if (panel.Length > 0) renderer.Draw(panel[0], CommandBgX, CommandBgY);
        if (panel.Length > 1) renderer.Draw(panel[1], SkillBgX, SkillBgY);
        if (panel.Length > 2) renderer.Draw(panel[2], CardBgX, CardBgY);
    }

    private void DrawCommandButtons(IRenderer renderer, MouseState mouse)
    {
        bool enabled = state.InputEnabled;

        // Capture (C)
        bool canCapture = enabled && state.CanCaptureMore;
        _capture!.Update(mouse, canCapture);
        if (_capture.Clicked)
        {
            CloseSubPanels();
            actions.ToggleCaptureMode();
        }
        _capture.DrawFrame(renderer, canCapture ? (state.CaptureMode ? 2 : _capture.State) : 3);
        if (_capture.IsHot(mouse))
            DrawSmallHint(renderer, CaptureX + 36, CaptureY, game.Texts[CaptureHint]);

        // Summon (R)
        _summon!.Update(mouse, enabled);
        if (_summon.Clicked)
        {
            _evolvePanelOpen = false;
            _openCardDropdown = -1;
            _summonPanelOpen = !_summonPanelOpen;
        }
        _summon.DrawFrame(renderer, enabled ? (_summonPanelOpen ? 2 : _summon.State) : 3);
        if (_summon.IsHot(mouse))
            DrawSmallHint(renderer, SummonX + 36, SummonY, game.Texts[SummonHint]);

        // Evolve (E)
        _evolve!.Update(mouse, enabled);
        if (_evolve.Clicked)
        {
            _summonPanelOpen = false;
            _openCardDropdown = -1;
            _evolvePanelOpen = !_evolvePanelOpen;
            if (_evolvePanelOpen)
                actions.RequestEvolutionList();
        }
        _evolve.DrawFrame(renderer, enabled ? (_evolvePanelOpen ? 2 : _evolve.State) : 3);
        if (_evolve.IsHot(mouse))
            DrawSmallHint(renderer, EvolveX + 36, EvolveY, game.Texts[EvolveHint]);
    }

    private void DrawSkillButtons(IRenderer renderer, MouseState mouse)
    {
        var active = state.ActiveDigimon;
        bool enabled = state.InputEnabled && active is { IsAlive: true };
        var mode = active?.AttackMode ?? BattleAttackMode.Attack;

        // ✅ 0x00b65470 lines 54-95: auto-revert selected skill mode when VP is no longer sufficient
        if (active is { IsAlive: true })
        {
            if (mode == BattleAttackMode.Skill1 && !BattleActions.CanUseSkill(active, active.Status.Skill1))
                mode = active.AttackMode = BattleAttackMode.Attack;
            else if (mode == BattleAttackMode.Skill2 && !BattleActions.CanUseSkill(active, active.Status.Skill2))
                mode = active.AttackMode = BattleActions.CanUseSkill(active, active.Status.Skill1)
                    ? BattleAttackMode.Skill1
                    : BattleAttackMode.Attack;
        }

        // Attack (F1)
        _attack!.Update(mouse, enabled);
        if (_attack.Clicked)
            actions.SetAttackMode(BattleAttackMode.Attack);
        _attack.DrawFrame(renderer, enabled ? (mode == BattleAttackMode.Attack ? 2 : _attack.State) : 3);
        if (enabled && _attack.IsHot(mouse))
            QueueHint(TopBarGroup, AttackX - 90, AttackY, "Attack (F1)");

        // Skill 1 (F2)
        bool hasSkill1 = enabled && BattleActions.CanUseSkill(active!, active!.Status.Skill1);
        _skill1!.Update(mouse, hasSkill1);
        if (_skill1.Clicked)
            actions.SetAttackMode(BattleAttackMode.Skill1);
        _skill1.DrawFrame(renderer, hasSkill1 ? (mode == BattleAttackMode.Skill1 ? 2 : _skill1.State) : 3);
        if (active is { IsAlive: true } && _skill1.IsHot(mouse) && active.Status.Skill1.Id != 0)
            QueueSkillHint(Skill1X - 130, Skill1Y, active.Status.Skill1);

        // Skill 2 (F3)
        bool hasSkill2 = enabled && BattleActions.CanUseSkill(active!, active!.Status.Skill2);
        _skill2!.Update(mouse, hasSkill2);
        if (_skill2.Clicked)
            actions.SetAttackMode(BattleAttackMode.Skill2);
        _skill2.DrawFrame(renderer, hasSkill2 ? (mode == BattleAttackMode.Skill2 ? 2 : _skill2.State) : 3);
        if (active is { IsAlive: true } && _skill2.IsHot(mouse) && active.Status.Skill2.Id != 0)
            QueueSkillHint(Skill2X - 130, Skill2Y, active.Status.Skill2);
    }

    private void QueueSkillHint(int x, int y, DigimonSkill skill)
    {
        string name = game.Data?.Skills.Name(skill.Id) ?? "";
        if (string.IsNullOrEmpty(name))
            return;
        int vpCost = 20 + skill.RequiredLevel;
        QueueHint(TopBarGroup, x, y, $"{name} (VP {vpCost})");
    }

    /// <summary>✅ <c>0x00b4e550</c> lines 768-820: draws the top-left Card Slash remaining count (<c>GUI\dr2_main_001_013.spr</c>).</summary>
    private void DrawCardSlashCounter(IRenderer renderer)
    {
        var frames = ui.Gui(CardSlashCounterSprite);
        if (frames.Length <= CardCounterBgFrame)
            return;
        renderer.Draw(frames[CardCounterBgFrame], 0, 0);
        int remaining = Math.Clamp(state.RemainingCardSlashes, 0, 99);
        int tens = remaining / 10;
        int ones = remaining % 10;
        if (tens < frames.Length)
            renderer.Draw(frames[tens], CardCounterTensX, CardCounterY);
        int onesX = CardCounterOnesBaseX + frames[0].Width;
        if (ones < frames.Length)
            renderer.Draw(frames[ones], onesX, CardCounterY);
    }

    private void DrawCardSlashSlots(IRenderer renderer, MouseState mouse)
    {
        bool enabled = state.InputEnabled;
        for (int slot = 0; slot < CardSlotCount; slot++)
        {
            int x = CardSlotX[slot];
            int y = CardSlotY;
            if (state.EquippedCards[slot] is { IsEmpty: false } equipped)
                DrawCardIcon(renderer, equipped.CardId, x, y);

            bool hovered = mouse.X >= x && mouse.X < x + CardSlotSize && mouse.Y >= y && mouse.Y < y + CardSlotSize;
            if (hovered && state.EquippedCards[slot] is { IsEmpty: false } hoveredCard)
                QueueCardHint(x - 120, y + CardSlotSize + 4, hoveredCard);

            if (enabled && hovered && mouse.Pressed)
            {
                _summonPanelOpen = false;
                _evolvePanelOpen = false;
                _openCardDropdown = _openCardDropdown == slot ? -1 : slot;
            }
        }

        if (_openCardDropdown >= 0 && enabled)
            DrawCardDropdown(renderer, mouse, _openCardDropdown);
    }

    /// <summary>✅ <c>0x00b666a0</c> lines 93-214: draws <c>GUI\dr2_main_001_001.spr</c> frame 3 dropdown and card icons (<c>0x009b8ac0</c>) for 6 card slots.</summary>
    private void DrawCardDropdown(IRenderer renderer, MouseState mouse, int battleSlot)
    {
        var cards = game.World?.Session?.Character?.CardSlots;
        if (cards is null)
            return;

        int x = CardSlotX[battleSlot];
        var panel = ui.Gui(PanelSpriteName);
        if (panel.Length > 3)
            renderer.Draw(panel[3], x - 4, CardSlotY + CardDropdownStepY - 4);

        for (int row = 0; row < CardInventorySlots && row < cards.Length; row++)
        {
            int ry = CardSlotY + CardDropdownStepY * (row + 1);
            bool hovered = mouse.X >= x && mouse.X < x + CardSlotSize && mouse.Y >= ry && mouse.Y < ry + CardSlotSize;
            var card = cards[row];

            if (card is { IsEmpty: false })
            {
                DrawCardIcon(renderer, card.CardId, x, ry);
                if (hovered)
                    QueueCardHint(x - 140, ry, card);
            }

            if (hovered && mouse.Pressed)
            {
                if (card is { IsEmpty: false })
                    actions.EquipCard(battleSlot, row);
                else
                    actions.UnequipCard(battleSlot);
                _openCardDropdown = -1;
                return;
            }
        }
    }

    /// <summary>✅ <c>0x009b8ac0</c> &amp; <c>0x009b8d30</c>: draws a card icon from <c>Sprite\nc_001.spr</c> using <c>Card_Info_US.dat</c> col 11.</summary>
    private void DrawCardIcon(IRenderer renderer, uint cardId, int x, int y)
    {
        int iconIndex = game.Data?.Cards.IconIndex(cardId) ?? -1;
        if (iconIndex < 0)
            return;
        var frames = ui.Load(CardIconSprite);
        if (iconIndex < frames.Length)
            renderer.Draw(frames[iconIndex], x, y);
    }

    private void QueueCardHint(int x, int y, CardData card)
    {
        var entry = game.Data?.Cards.Find(card.CardId);
        string name = !string.IsNullOrEmpty(entry?.Name) ? entry.Name : $"Card #{card.CardId}";
        QueueHint(TopBarGroup, x, y, $"{name} (x{card.Amount})");
    }

    /// <summary>✅ <c>0x00b68870</c> &amp; <c>0x00b68e30</c>: Summon panel using <c>GUI\dr2_main_001_009.spr</c> and party portraits.</summary>
    private void DrawSummonPanel(IRenderer renderer, MouseState mouse)
    {
        var party = game.World?.Session?.Character?.Party;
        if (party is null)
            return;

        var frames = ui.Gui(SummonPanelSpriteName);
        if (frames.Length > 0)
            game.SpriteOptions.DrawBlended(renderer, frames[0], SummonBgX, SummonBgY, SummonBgAlpha);

        for (int i = 0; i < SummonSlotX.Length && i < party.Length; i++)
        {
            var digimon = party[i];
            if (digimon is null || digimon.IsEmpty)
                continue;

            int x = SummonSlotX[i];
            int y = SummonSlotY[i];
            bool inBattle = state.FindPlayer(digimon.Serial) is not null;
            bool alive = digimon.Hp > 0;
            bool clickable = !inBattle && alive;

            DrawPortrait(renderer, digimon.SpeciesId, frame: 0, x, y, clickable ? IRenderer.OpaqueAlpha : UnavailablePortraitAlpha);
            int overlayFrame = inBattle || !alive ? 2 : 1;
            if (overlayFrame < frames.Length)
                renderer.Draw(frames[overlayFrame], x, y);

            bool hovered = mouse.X >= x && mouse.X < x + SummonSlotSize && mouse.Y >= y && mouse.Y < y + SummonSlotSize;
            if (hovered && !string.IsNullOrEmpty(digimon.Name))
                QueueHint(SummonPanelGroup, x, y + SummonSlotSize + 4, digimon.Name);
            if (hovered && mouse.Pressed && clickable)
            {
                actions.RequestSummon(digimon.Serial);
                _summonPanelOpen = false;
                return;
            }
        }
    }

    /// <summary>✅ <c>0x00b65a70</c> lines 322-413 &amp; <c>0x00b664a0</c>: Evolve panel using <c>dr2_main_001_000</c> + <c>010..012</c> + portraits.</summary>
    private void DrawEvolvePanel(IRenderer renderer, MouseState mouse)
    {
        var bg = ui.Gui(EvolvePanelSpriteName);
        if (bg.Length > 1)
            renderer.Draw(bg[1], EvolveBgX, EvolveBgY);

        for (int i = 0; i < 3; i++)
        {
            ushort species = state.EvolutionOptions[i];
            bool available = species != 0;
            var btn = _evolveStageButtons![i];
            btn.Update(mouse, available);
            btn.DrawFrame(renderer, available ? btn.State : 3);

            if (available)
                DrawPortrait(renderer, species, frame: 2, SubOptionX + EvolvePortraitOffsetX, SubOptionY[i] + EvolvePortraitOffsetY);

            if (available && btn.Clicked)
            {
                actions.RequestEvolve(i);
                _evolvePanelOpen = false;
                return;
            }
        }
    }

    private void DrawFleeButton(IRenderer renderer, MouseState mouse)
    {
        var frames = ui.Gui(FleeSpriteName);
        if (frames.Length > 4)
            renderer.Draw(frames[4], FleeFrameX, FleeFrameY);

        bool enabled = state.InputEnabled;
        _flee!.Update(mouse, enabled);
        if (_flee.Clicked)
        {
            CloseSubPanels();
            actions.RequestFlee();
        }
        _flee.DrawFrame(renderer, enabled ? _flee.State : 3);
        if (_flee.IsHot(mouse))
            QueueHint(BottomBarGroup, FleeX - 48, FleeY - 20, game.Texts[FleeHint]);
    }

    private void DrawPortrait(IRenderer renderer, int speciesId, int frame, int x, int y, int alpha = IRenderer.OpaqueAlpha)
    {
        var frames = SpeciesTables.IconId(speciesId) is { } icon
            ? ui.Load($"sprite\\icon_{icon:000}.spr")
            : ui.Load(FallbackPortrait);
        if (frames.Length == 0)
            frames = ui.Load(FallbackPortrait);
        ITexture? tex = frame >= 0 && frame < frames.Length ? frames[frame] : (frames.Length > 0 ? frames[0] : null);
        if (tex is null)
            return;
        if (alpha >= IRenderer.OpaqueAlpha)
            renderer.Draw(tex, x, y);
        else
            game.SpriteOptions.DrawBlended(renderer, tex, x, y, alpha);
    }

    private void DrawSmallHint(IRenderer renderer, int x, int y, string hint)
        => QueueHint(TopBarGroup, x, y, hint);

    private void QueueHint(UiGroup group, int x, int y, string hint)
    {
        if (!string.IsNullOrEmpty(hint))
            _pendingHint = (group, x, y, hint);
    }
}
