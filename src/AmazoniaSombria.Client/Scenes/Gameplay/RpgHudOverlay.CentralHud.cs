using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private const int CompactHudWidth = 580;
    private const int CompactHudHeight = 112;
    private const int CompactHudBottom = 12;
    private const int HotbarSlotSide = 42;
    private const int HotbarSlotGap = 6;

    /// <summary>Key glyph drawn as pixels on a keycap, for keys whose name is wider than the cap.</summary>
    private enum KeycapSymbol
    {
        None,
        Space,
        Control,
        Shift,
        Enter,
    }

    private void DrawCentralDiabloHud(SpriteBatch sb, RpgSessionController rpg, float uiWidth, float uiHeight, Point virtualCursor, int aimingHotbarSlot = -1)
    {
        if (!TryDrawSculptedCentralHud(sb, rpg, uiWidth, uiHeight, virtualCursor, aimingHotbarSlot))
            DrawProceduralCentralHud(sb, rpg, uiWidth, uiHeight, virtualCursor, aimingHotbarSlot);
    }

    /// <summary>
    /// Bottom-center action console with independent square cells, separated key labels and XP row.
    /// </summary>
    private void DrawProceduralCentralHud(SpriteBatch sb, RpgSessionController rpg, float uiWidth, float uiHeight, Point virtualCursor, int aimingHotbarSlot)
    {
        const int cradleW = CompactHudWidth;
        const int cradleH = CompactHudHeight;
        int x0 = (int)((uiWidth - cradleW) * 0.5f);
        int y0 = (int)uiHeight - cradleH - CompactHudBottom;
        float pulseTime = (float)rpg.PlayedSeconds;

        var hp = rpg.PlayerActor.Health;
        var sap = rpg.PlayerActor.Sap;
        float hpRatio = hp is null ? 0f : hp.Current / hp.Max;
        float sapRatio = sap is null ? 0f : sap.Current / sap.Max;

        const int orbDiam = 112;
        int orbCenterY = y0 + 50;
        int leftOrbCenterX = x0 + 34;
        int rightOrbCenterX = x0 + cradleW - 34;

        int hotbarW = HotbarWidth();
        int hotbarX = (int)((uiWidth - hotbarW) * 0.5f);
        int slotY = y0 + 32;

        DrawHudExperienceAndLevel(sb, rpg, hotbarX, y0 + 18, hotbarW);

        _ui.DrawLiquidOrb(sb, _font, leftOrbCenterX, orbCenterY, orbDiam, hpRatio,
            AmazoniaUiTheme.BloodDeep, AmazoniaUiTheme.BloodBright, pulseTime,
            _text.Get("ui.hud.extract_health_short"), VitalsText(ref _hpText, hp?.Current ?? 0f, hp?.Max ?? 0f));

        DrawHotbarRow(sb, rpg, hotbarX, slotY, virtualCursor, aimingHotbarSlot, sculptedFrames: null);

        _ui.DrawLiquidOrb(sb, _font, rightOrbCenterX, orbCenterY, orbDiam, sapRatio,
            AmazoniaUiTheme.SapDeep, AmazoniaUiTheme.SapBright, pulseTime + 1.4f,
            _text.Get("ui.hud.extract_sap_short"), VitalsText(ref _sapText, sap?.Current ?? 0f, sap?.Max ?? 0f));

        DrawOrbUtilityHints(sb, rpg, leftOrbCenterX, rightOrbCenterX, orbCenterY);
    }

    /// <summary>Draws the reviewed HUD atlas as independent pieces over live resource fills.</summary>
    private bool TryDrawSculptedCentralHud(
        SpriteBatch sb,
        RpgSessionController rpg,
        float uiWidth,
        float uiHeight,
        Point virtualCursor,
        int aimingHotbarSlot)
    {
        if (!_ui.TryGetHudPiece("vitality_frame", out var vitalityFrame)
            || !_ui.TryGetHudPiece("sap_frame", out var sapFrame)
            || !_ui.TryGetHudPiece("skill_slot", out var skillSlot)
            || !_ui.TryGetHudPiece("skill_slot_selected", out var selectedSkillSlot))
            return false;

        var hp = rpg.PlayerActor.Health;
        var sap = rpg.PlayerActor.Sap;
        float hpRatio = hp is null ? 0f : Math.Clamp(hp.Current / Math.Max(1f, hp.Max), 0f, 1f);
        float sapRatio = sap is null ? 0f : Math.Clamp(sap.Current / Math.Max(1f, sap.Max), 0f, 1f);

        float dt = (float)Math.Clamp(rpg.PlayedSeconds - _lastFlowSeconds, 0d, 0.1d);
        _lastFlowSeconds = rpg.PlayedSeconds;
        _vitalityFlow.Advance(hpRatio, dt);
        _sapFlow.Advance(sapRatio, dt);

        const int hudW = CompactHudWidth;
        const int hudH = CompactHudHeight;
        const int orbFrameWidth = 160;
        const int orbFrameHeight = 160;
        const int orbRadius = 44;
        int hudX = (int)MathF.Round((uiWidth - hudW) * 0.5f);
        int hudY = (int)MathF.Round(uiHeight - hudH - CompactHudBottom);
        int centerX = (int)MathF.Round(uiWidth * 0.5f);
        int leftOrbX = hudX + 34;
        int rightOrbX = hudX + hudW - 34;
        int orbCenterY = hudY + 50;
        float pulseTime = (float)rpg.PlayedSeconds;

        DrawRealisticLiquidOrb(sb, leftOrbX, orbCenterY, orbRadius, _vitalityFlow,
            deepColor: AmazoniaUiTheme.BloodDeep, brightColor: AmazoniaUiTheme.BloodBright, pulseTime: pulseTime, isLow: hpRatio < 0.35f);
        DrawRealisticLiquidOrb(sb, rightOrbX, orbCenterY, orbRadius, _sapFlow,
            deepColor: AmazoniaUiTheme.SapDeep, brightColor: AmazoniaUiTheme.SapBright, pulseTime: pulseTime + 1.4f, isLow: false);

        DrawGlassDomeHighlights(sb, leftOrbX, orbCenterY, orbRadius, AmazoniaUiTheme.BloodBright, pulseTime);
        DrawGlassDomeHighlights(sb, rightOrbX, orbCenterY, orbRadius, AmazoniaUiTheme.SapBright, pulseTime + 1.4f);
        DrawHudPiece(sb, vitalityFrame, new Rectangle(leftOrbX - orbFrameWidth / 2, orbCenterY - orbFrameHeight / 2, orbFrameWidth, orbFrameHeight), Color.White);
        DrawHudPiece(sb, sapFrame, new Rectangle(rightOrbX - orbFrameWidth / 2, orbCenterY - orbFrameHeight / 2, orbFrameWidth, orbFrameHeight), Color.White);

        DrawOrbValue(sb, VitalsText(ref _hpText, hp?.Current ?? 0f, hp?.Max ?? 0f), leftOrbX, orbCenterY, new Color(10, 6, 6, 240));
        DrawOrbValue(sb, VitalsText(ref _sapText, sap?.Current ?? 0f, sap?.Max ?? 0f), rightOrbX, orbCenterY, new Color(6, 8, 10, 240));

        DrawOrbUtilityHints(sb, rpg, leftOrbX, rightOrbX, orbCenterY);

        int hotbarW = HotbarWidth();
        int hotbarX = centerX - hotbarW / 2;
        DrawHudExperienceAndLevel(sb, rpg, hotbarX, hudY + 18, hotbarW);
        DrawHotbarRow(sb, rpg, hotbarX, hudY + 32, virtualCursor, aimingHotbarSlot, (skillSlot, selectedSkillSlot));
        return true;
    }

    private static int HotbarWidth()
    {
        int count = HotbarModel.Cells.Count;
        return count * HotbarSlotSide + (count - 1) * HotbarSlotGap;
    }

    private VitalsTextCache _hpText;
    private VitalsTextCache _sapText;

    /// <summary>"current/max" for an orb, rebuilt only when either number changes (no per-frame string).</summary>
    private string VitalsText(ref VitalsTextCache cache, float current, float max)
    {
        int c = (int)current;
        int m = (int)max;
        if (cache.Text is null || cache.Current != c || cache.Max != m)
            cache = new VitalsTextCache(c, m, _numbers.Template("ui.hud.vitals_value", UiNumberFormat.Integer(c), UiNumberFormat.Integer(m)));
        return cache.Text!;
    }

    private readonly record struct VitalsTextCache(int Current, int Max, string? Text);

    private void DrawOrbValue(SpriteBatch sb, string text, int centerX, int centerY, Color shadow)
    {
        var size = _font.Measure(text, 0.42f);
        Vector2 pos = new(centerX - size.X * 0.5f, centerY - size.Y * 0.5f);
        _font.Draw(sb, text, pos + new Vector2(1, 1), shadow, 0.42f, shadow: false);
        _font.Draw(sb, text, pos, Color.White, 0.42f, shadow: false);
    }

    /// <summary>
    /// The one hotbar loop (<see cref="HotbarModel.Cells"/>): quick extract, the keyboard skills and the two mouse
    /// actions, each with its live key label. <paramref name="sculptedFrames"/> null draws the procedural slot frames.
    /// </summary>
    private void DrawHotbarRow(
        SpriteBatch sb,
        RpgSessionController rpg,
        int hotbarX,
        int slotY,
        Point virtualCursor,
        int aimingHotbarSlot,
        (UiAtlasRegion Normal, UiAtlasRegion Selected)? sculptedFrames)
    {
        const int side = HotbarSlotSide;
        int iconInset = sculptedFrames is null ? 7 : 8;
        int keyY = slotY + side + 3;
        float aimPulse = 0.72f + 0.28f * MathF.Sin((float)rpg.PlayedSeconds * 8.5f);
        var cells = HotbarModel.Cells;

        for (int i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            var slotRect = new Rectangle(hotbarX + i * (side + HotbarSlotGap), slotY, side, side);
            bool isAiming = cell.SkillSlot >= 0 && aimingHotbarSlot == cell.SkillSlot;

            if (sculptedFrames is { } frames)
            {
                DrawHudPiece(sb, isAiming ? frames.Selected : frames.Normal, slotRect, Color.White);
            }
            else
            {
                Color accent = isAiming
                    ? AmazoniaUiTheme.AmberBright
                    : HotbarSlotBorder(rpg, cell.SkillSlot);
                _ui.DrawItemSlot(sb, slotRect, selected: isAiming, accent: accent, hovered: isAiming);
            }

            DrawSculptedSkillSlot(sb, rpg, cell.SkillSlot, slotRect);

            if (isAiming)
            {
                sb.Draw(_pixel, slotRect, AmazoniaUiTheme.AmberBright * (0.18f * aimPulse));
                DrawRectOutline(sb, slotRect, 2f, AmazoniaUiTheme.AmberBright * aimPulse);
            }
            else if (slotRect.Contains(virtualCursor))
            {
                DrawRectOutline(sb, slotRect, 1.5f, AmazoniaUiTheme.AmberBright * 0.65f);
            }

            DrawHotbarKeyHint(sb, _keys.For(cell.Action), SymbolFor(cell.Action), slotRect.Center.X, keyY, isAiming, cell.Action);
        }
    }

    private void DrawHudExperienceAndLevel(SpriteBatch sb, RpgSessionController rpg, int x, int y, int totalWidth)
    {
        const int diamondWidth = 26;
        const int diamondHeight = 26;
        const int gap = 4;
        const int height = 10;
        int diamondY = y + (height - diamondHeight) / 2;
        DrawLevelDiamond(sb, new Rectangle(x, diamondY, diamondWidth, diamondHeight), rpg.Progression.Level);

        // Progress inside the current level (R5-03): empty right after a level-up, full at the last level.
        float xpRatio = LevelingService.GetLevelProgress(rpg.Progression, rpg.Data);
        int barX = x + diamondWidth + gap;
        int barWidth = Math.Max(1, totalWidth - diamondWidth - gap);
        _ui.DrawExperienceBar(sb, new Rectangle(barX, y, barWidth, height), xpRatio, segments: 10);

        int markerX = x + diamondWidth + gap + 4;
        int markerY = y + 1;
        if (rpg.Progression.UnspentSkillPoints > 0)
            DrawPointMarker(sb, markerX, markerY, skill: true);
        if (rpg.Progression.UnspentAttributePoints > 0)
            DrawPointMarker(sb, markerX + 11, markerY, skill: false);
    }

    private void DrawPointMarker(SpriteBatch sb, int x, int y, bool skill)
    {
        Color color = skill ? new Color(255, 205, 98, 235) : new Color(144, 222, 184, 235);
        if (skill)
        {
            sb.Draw(_pixel, new Rectangle(x + 3, y, 2, 2), color);
            sb.Draw(_pixel, new Rectangle(x + 1, y + 2, 6, 2), color);
            sb.Draw(_pixel, new Rectangle(x + 3, y + 4, 2, 2), color);
            sb.Draw(_pixel, new Rectangle(x + 2, y + 2, 4, 2), Color.White * 0.78f);
        }
        else
        {
            sb.Draw(_pixel, new Rectangle(x + 3, y, 2, 8), color);
            sb.Draw(_pixel, new Rectangle(x, y + 3, 8, 2), color);
            sb.Draw(_pixel, new Rectangle(x + 3, y + 3, 2, 2), Color.White * 0.78f);
        }
    }

    private void DrawLevelDiamond(SpriteBatch sb, Rectangle rect, int level)
    {
        for (int row = 0; row < rect.Height; row++)
        {
            float verticalProgress = 1f - (MathF.Abs(row - (rect.Height - 1) * 0.5f) / ((rect.Height - 1) * 0.5f));
            int halfSpan = (int)MathF.Round(verticalProgress * ((rect.Width - 1) * 0.5f));
            int left = rect.Center.X - halfSpan;
            int width = (halfSpan * 2) + 1;
            sb.Draw(_pixel, new Rectangle(left, rect.Y + row, width, 1), AmazoniaUiTheme.AmberFillet);
            if (width > 2)
                sb.Draw(_pixel, new Rectangle(left + 1, rect.Y + row, width - 2, 1), new Color(12, 14, 12, 245));
        }

        string label = UiNumberFormat.Integer(level);
        const float scale = 0.36f;
        var size = _font.Measure(label, scale);
        _font.Draw(sb, label, new Vector2(rect.Center.X - size.X * 0.5f, rect.Y + 9), AmazoniaUiTheme.AmberBright, scale, shadow: false);
    }

    private void DrawOrbUtilityHints(SpriteBatch sb, RpgSessionController rpg, int leftOrbCenterX, int rightOrbCenterX, int orbCenterY)
    {
        // Action art is the primary cue; the smaller keycap beside it is a secondary hint.
        DrawOrbSocketActionHint(sb, "jump", "movement", leftOrbCenterX, leftOrbCenterX + 59, orbCenterY - 18, GameAction.Jump);
        DrawOrbSocketActionHint(sb, "sprint", "sprint", leftOrbCenterX, leftOrbCenterX + 59, orbCenterY + 21, GameAction.Sprint);

        // The quick-use extract is whichever item the data binds to the health quick slot.
        string? healItemId = rpg.ItemEffects.QuickSlotItem(QuickSlotKind.Health);
        ItemDefinition? healItem = healItemId is not null && rpg.Data.Items.TryGetValue(healItemId, out var heal) ? heal : null;
        Color healTint = rpg.CountQuickSlotItems(QuickSlotKind.Health) <= 0
            ? Color.Gray * 0.58f
            : rpg.ExtractCooldown.IsReady ? Color.White : Color.Gray * 0.8f;
        DrawOrbSocketActionHint(sb, healItem?.Id ?? "consumable_health", "consumable_health", rightOrbCenterX, rightOrbCenterX - 58, orbCenterY - 18,
            GameAction.QuickHealHealth, healItem?.IconAssetId, healTint);
        DrawOrbSocketActionHint(sb, "tool", "tool", rightOrbCenterX, rightOrbCenterX - 58, orbCenterY + 20, GameAction.UseTool);
    }

    private void DrawOrbSocketActionHint(
        SpriteBatch sb,
        string iconId,
        string fallbackKey,
        int orbCenterX,
        int socketCenterX,
        int centerY,
        GameAction action,
        string? sheetAssetId = null,
        Color? tint = null)
    {
        const int iconSize = 16;
        var iconRect = new Rectangle(socketCenterX - iconSize / 2, centerY - iconSize / 2, iconSize, iconSize);
        _ui.DrawIcon(sb, iconId, iconRect, tint ?? Color.White, fallbackKey, sheetAssetId);

        int keySide = socketCenterX < orbCenterX ? -1 : 1;
        int keyCenterX = socketCenterX + (keySide * 19);
        DrawHotbarKeyHint(sb, _keys.For(action), SymbolFor(action), keyCenterX, centerY - 7, selected: false, action, compact: true);
    }

    /// <summary>Keys drawn as a pixel glyph instead of their (long) name.</summary>
    private KeycapSymbol SymbolFor(GameAction action) => _keys.KeyOf(action) switch
    {
        Keys.Space => KeycapSymbol.Space,
        Keys.LeftControl or Keys.RightControl => KeycapSymbol.Control,
        Keys.LeftShift or Keys.RightShift => KeycapSymbol.Shift,
        Keys.Enter => KeycapSymbol.Enter,
        _ => KeycapSymbol.None,
    };

    private void DrawHotbarKeyHint(SpriteBatch sb, string label, KeycapSymbol symbol, int centerX, int y, bool selected, GameAction action, bool compact = false)
    {
        bool pressed = _lastHudInput.IsHeld(action);
        const float preferredTextScale = 0.58f;
        int symbolWidth = symbol switch { KeycapSymbol.Space => 22, KeycapSymbol.None => 0, _ => 20 };
        float naturalTextWidth = _layout.Width(label, 1f);
        int width = symbolWidth > 0
            ? symbolWidth
            : Math.Clamp((int)MathF.Ceiling(naturalTextWidth * preferredTextScale) + 7, 18, compact ? 36 : 38);
        float textScale = symbolWidth > 0
            ? preferredTextScale
            : MathF.Min(preferredTextScale, (width - 8f) / Math.Max(1f, naturalTextWidth));
        const int height = 14;
        var rect = new Rectangle(centerX - width / 2, y + (pressed ? 1 : 0), width, height);
        Color paperTint = pressed
            ? new Color(255, 237, 199, 255)
            : selected ? new Color(255, 247, 221, 255) : new Color(250, 247, 232, 255);
        _ui.DrawKeycapPaper(sb, rect, paperTint);

        const int cornerRadius = 2;
        for (int row = 0; row < rect.Height; row++)
        {
            int inset = RoundedRowInset(row, rect.Height, cornerRadius);
            int shadowInset = RoundedRowInset(Math.Max(0, row - 2), rect.Height, cornerRadius);
            sb.Draw(_pixel, new Rectangle(rect.X + shadowInset + 1, rect.Y + row + (pressed ? 1 : 2), rect.Width - (shadowInset + 1) * 2, 1), new Color(0, 0, 0, pressed ? 64 : 108));

            if (row == 0)
                sb.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + row, rect.Width - inset * 2, 1), new Color(77, 66, 48, 90));
            else if (row == rect.Height - 1)
                sb.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + row, rect.Width - inset * 2, 1), new Color(45, 38, 30, 125));
            else if (row > rect.Height / 2)
                sb.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + row, rect.Width - inset * 2, 1), new Color(72, 58, 39, 14));
        }

        int topInset = RoundedRowInset(2, rect.Height, cornerRadius) + 2;
        var topSheen = new Rectangle(rect.X + topInset, rect.Y + 1, Math.Max(1, rect.Width - (topInset * 2)), 1);
        sb.Draw(_pixel, topSheen, pressed ? AmazoniaUiTheme.AmberBright * 0.36f : selected ? AmazoniaUiTheme.AmberBright * 0.55f : new Color(220, 226, 226, 110));
        Color edge = pressed ? Color.Lerp(AmazoniaUiTheme.AmberFillet, AmazoniaUiTheme.AmberBright, 0.38f) : selected ? AmazoniaUiTheme.AmberFillet * 0.92f : new Color(110, 93, 67, 180);
        for (int row = 1; row < rect.Height - 1; row++)
        {
            int inset = RoundedRowInset(row, rect.Height, cornerRadius);
            sb.Draw(_pixel, new Rectangle(rect.X + inset, rect.Y + row, 1, 1), edge);
            sb.Draw(_pixel, new Rectangle(rect.Right - inset - 1, rect.Y + row, 1, 1), edge);
        }

        Color textColor = pressed ? new Color(55, 35, 16, 255) : selected ? new Color(48, 38, 24, 255) : new Color(34, 31, 25, 255);
        if (symbol != KeycapSymbol.None)
        {
            DrawKeycapSymbol(sb, rect, symbol, textColor);
        }
        else
        {
            var textSize = _font.Measure(label, textScale);
            var textPos = new Vector2(
                MathF.Round(rect.Center.X - textSize.X * 0.5f),
                MathF.Round(rect.Center.Y - textSize.Y * 0.5f - 1f));
            _font.Draw(sb, label, textPos, textColor, textScale, shadow: false);
        }
    }

    private void DrawKeycapSymbol(SpriteBatch sb, Rectangle rect, KeycapSymbol symbol, Color color)
    {
        int cx = rect.Center.X;
        int cy = rect.Center.Y;
        switch (symbol)
        {
            case KeycapSymbol.Enter:
                sb.Draw(_pixel, new Rectangle(cx - 2, cy - 3, 8, 2), color);
                sb.Draw(_pixel, new Rectangle(cx + 4, cy - 3, 2, 6), color);
                sb.Draw(_pixel, new Rectangle(cx - 4, cy - 4, 2, 2), color);
                sb.Draw(_pixel, new Rectangle(cx - 6, cy - 2, 2, 2), color);
                sb.Draw(_pixel, new Rectangle(cx - 4, cy, 2, 2), color);
                return;

            case KeycapSymbol.Space:
            {
                const int barWidth = 11;
                int barY = cy + 1;
                sb.Draw(_pixel, new Rectangle(cx - barWidth / 2, barY, barWidth, 2), color);
                sb.Draw(_pixel, new Rectangle(cx - barWidth / 2, barY - 2, 2, 3), color * 0.78f);
                sb.Draw(_pixel, new Rectangle(cx + barWidth / 2 - 2, barY - 2, 2, 3), color * 0.78f);
                return;
            }

            case KeycapSymbol.Control:
                for (int row = 0; row < 5; row++)
                {
                    int span = 2 + (row * 2);
                    sb.Draw(_pixel, new Rectangle(cx - span / 2, cy - 3 + row, span, 2), color * (1f - (row * 0.07f)));
                }
                return;

            default:
                sb.Draw(_pixel, new Rectangle(cx - 1, cy - 1, 2, 6), color);
                for (int row = 0; row < 4; row++)
                {
                    int span = 2 + (row * 2);
                    sb.Draw(_pixel, new Rectangle(cx - span / 2, cy - 5 + row, span, 2), color * (1f - (row * 0.06f)));
                }
                return;
        }
    }

    private static int RoundedRowInset(int row, int height, int radius)
    {
        int distanceToEdge = Math.Min(row, height - 1 - row);
        if (distanceToEdge >= radius)
            return 0;

        float dy = radius - distanceToEdge - 0.5f;
        return Math.Clamp((int)MathF.Ceiling(radius - MathF.Sqrt(Math.Max(0f, (radius * radius) - (dy * dy)))), 0, radius);
    }

    private void DrawRealisticLiquidOrb(
        SpriteBatch sb,
        int centerX,
        int centerY,
        int radius,
        LiquidFlow flow,
        Color deepColor,
        Color brightColor,
        float pulseTime,
        bool isLow)
    {
        float ratio = Math.Clamp(flow.Level, 0f, 1f);
        float slosh = Math.Clamp(flow.Slosh, 0f, 1f);

        var glowBounds = new Rectangle(centerX - radius * 2, centerY - radius * 2, radius * 4, radius * 4);
        sb.Draw(_ui.Glow, glowBounds, deepColor * 0.30f);

        for (int y = -radius; y <= radius; y++)
        {
            int span = (int)MathF.Sqrt(Math.Max(0, (radius * radius) - (y * y)));
            if (span <= 0)
                continue;

            float ny = y / (float)radius;
            float radial = Math.Clamp(1f - (MathF.Abs(ny) * 0.45f), 0f, 1f);
            Color cavityCol = Color.Lerp(new Color(8, 10, 10, 255), new Color(22, 28, 24, 255), radial);
            sb.Draw(_pixel, new Rectangle(centerX - span, centerY + y, span * 2, 1), cavityCol);
        }

        float pulseSpeed = isLow ? 6.5f : 2.2f;
        float pulse = 0.5f + (0.5f * MathF.Sin(pulseTime * pulseSpeed));
        if (ratio <= 0.005f)
            return;

        float fillHeight = radius * 2 * ratio;
        float targetSurfaceY = ratio >= 0.98f ? (-radius - 4f) : (radius - fillHeight);
        float waveAmp1 = (3.8f + slosh * 3f) * (1f - (MathF.Abs(ratio - 0.5f) * 0.65f));
        float waveAmp2 = (2.2f + slosh * 1.8f) * (1f - (MathF.Abs(ratio - 0.5f) * 0.65f));
        float tilt = Math.Clamp(flow.Velocity * 5f, -8f, 8f);

        for (int dx = -radius; dx <= radius; dx++)
        {
            int chord = (int)MathF.Sqrt(Math.Max(0, (radius * radius) - (dx * dx)));
            if (chord <= 0)
                continue;

            float nx = dx / (float)radius;
            float wave = (waveAmp1 * MathF.Sin((dx * 0.085f) + (pulseTime * 3.4f))) +
                         (waveAmp2 * MathF.Cos((dx * 0.17f) - (pulseTime * 5.1f))) +
                         (tilt * nx);
            int colTopY = Math.Clamp((int)MathF.Round(targetSurfaceY + wave), -chord, chord);
            int colLiquidHeight = chord - colTopY;
            if (colLiquidHeight <= 0)
                continue;

            int drawX = centerX + dx;
            int startY = centerY + colTopY;
            float sphericalLight = Math.Clamp(1f - (nx * nx * 0.34f), 0.62f, 1f);
            Color foamColor = Color.Lerp(brightColor, Color.White, 0.55f + (0.35f * pulse)) * sphericalLight;
            sb.Draw(_pixel, new Rectangle(drawX, startY, 1, Math.Min(2, colLiquidHeight)), foamColor);

            int upperH = Math.Min(colLiquidHeight - 2, (int)(colLiquidHeight * 0.45f));
            if (upperH > 0)
            {
                Color upperLiquid = Color.Lerp(deepColor, brightColor, 0.62f + (0.30f * pulse)) * sphericalLight;
                sb.Draw(_pixel, new Rectangle(drawX, startY + 2, 1, upperH), upperLiquid);
            }

            int lowerH = colLiquidHeight - 2 - upperH;
            if (lowerH > 0)
                sb.Draw(_pixel, new Rectangle(drawX, startY + 2 + upperH, 1, lowerH), deepColor * sphericalLight);
        }

        for (int b = 0; b < 6; b++)
        {
            float seed = b * 1.37f;
            float driftX = MathF.Sin((pulseTime * 1.6f) + seed) * (radius * 0.55f);
            float bubbleYNorm = ((pulseTime * 0.28f) + (b * 0.16f)) % 1f;
            float bubbleRelY = radius - (bubbleYNorm * fillHeight);
            int bx = (int)(centerX + driftX);
            int by = (int)(centerY + bubbleRelY);
            int offsetX = bx - centerX;
            int chordAtB = (int)MathF.Sqrt(Math.Max(0, (radius * radius) - (offsetX * offsetX)));

            if (MathF.Abs(by - centerY) < chordAtB - 2 && by > centerY + targetSurfaceY)
            {
                Color emberCol = Color.Lerp(brightColor, AmazoniaUiTheme.AmberBright, 0.4f + (0.3f * pulse));
                sb.Draw(_pixel, new Rectangle(bx, by, 3, 3), emberCol * 0.82f);
            }
        }
    }

    private void DrawGlassDomeHighlights(SpriteBatch sb, int centerX, int centerY, int radius, Color fluidGlowColor, float pulseTime)
    {
        float crescentShift = MathF.Sin(pulseTime * 0.42f) * 3f;
        for (int a = 0; a < 24; a++)
        {
            float t = a / 23.0f;
            float angle = MathHelper.ToRadians(110f + (t * 65f) + crescentShift);
            float dist = radius - 4.5f;
            int gx = (int)(centerX + (MathF.Cos(angle) * dist));
            int gy = (int)(centerY - (MathF.Sin(angle) * dist));
            float alpha = MathF.Sin(t * MathF.PI) * 0.80f;
            sb.Draw(_pixel, new Rectangle(gx, gy, 2, 2), Color.White * alpha);
        }

        for (int a = 0; a < 18; a++)
        {
            float t = a / 17.0f;
            float angle = MathHelper.ToRadians(118f + (t * 50f));
            float dist = radius * 0.76f;
            int gx = (int)(centerX + (MathF.Cos(angle) * dist));
            int gy = (int)(centerY - (MathF.Sin(angle) * dist));
            float alpha = MathF.Sin(t * MathF.PI) * 0.38f;
            sb.Draw(_pixel, new Rectangle(gx, gy, 2, 2), Color.White * alpha);
        }

        int spotX = centerX - (int)(radius * 0.36f) + (int)(MathF.Sin(pulseTime * 0.62f) * radius * 0.10f);
        int spotY = centerY - (int)(radius * 0.38f) + (int)(MathF.Cos(pulseTime * 0.48f) * radius * 0.04f);
        float glintPulse = 0.72f + 0.24f * MathF.Sin(pulseTime * 1.7f);
        var sheen = new Rectangle(spotX - radius / 3, spotY - radius / 5, (radius * 2) / 3, radius / 2);
        sb.Draw(_ui.Glow, sheen, Color.White * (0.30f * glintPulse));
        sb.Draw(_pixel, new Rectangle(spotX - 2, spotY - 2, 5, 5), Color.White * (0.55f * glintPulse));
        sb.Draw(_pixel, new Rectangle(spotX, spotY, 3, 3), Color.White * glintPulse);

        for (int i = 0; i < 11; i++)
        {
            float t = i / 10.0f;
            float angle = MathHelper.ToRadians(290f + (t * 50f));
            float rimDist = radius - 3.5f;
            int rx = (int)(centerX + (MathF.Cos(angle) * rimDist));
            int ry = (int)(centerY - (MathF.Sin(angle) * rimDist));
            float rimAlpha = MathF.Sin(t * MathF.PI) * 0.35f;
            sb.Draw(_pixel, new Rectangle(rx, ry, 2, 2), fluidGlowColor * rimAlpha);
        }
    }

    private void DrawSculptedSkillSlot(SpriteBatch sb, RpgSessionController rpg, int abilityIndex, Rectangle slotRect)
    {
        var abilities = rpg.PlayerActor.Abilities;
        if (abilities is null || abilityIndex < 0 || abilityIndex >= abilities.Hotbar.Count)
            return;

        string? skillId = abilities.Hotbar[abilityIndex];
        if (skillId is null || !rpg.Data.Skills.TryGetValue(skillId, out var skillDef))
            return;

        var iconRect = new Rectangle(slotRect.X + 3, slotRect.Y + 3, slotRect.Width - 6, slotRect.Height - 6);
        float cd = abilities.GetCooldownRemaining(skillId);
        bool onCd = cd > 0.05f;
        bool lowSap = !(rpg.PlayerActor.Sap?.CanSpend(rpg.AbilityCaster.GetEffectiveSapCost(rpg.PlayerActor, skillId)) ?? false);

        Color iconTint = onCd
            ? Color.Gray * 0.55f
            : lowSap
                ? new Color(190, 115, 115) * 0.80f
                : Color.White * 0.95f;
        DrawSkillIcon(sb, skillDef, iconRect, iconTint);

        // The veil drains over the cooldown this cast started (after modifiers), not the base cooldown.
        float cdTotal = abilities.GetCooldownDuration(skillId);
        if (cdTotal <= 0.01f)
            cdTotal = skillDef.CooldownSeconds;
        if (onCd && cdTotal > 0.01f)
        {
            float ratio = Math.Clamp(cd / cdTotal, 0f, 1f);
            int shadeH = (int)(iconRect.Height * ratio);
            sb.Draw(_pixel, new Rectangle(iconRect.X, iconRect.Bottom - shadeH, iconRect.Width, shadeH), new Color(6, 10, 8, 185));

            string cdText = UiNumberFormat.Whole(MathF.Ceiling(cd));
            var cm = _font.Measure(cdText, 0.42f);
            _font.Draw(sb, cdText, new Vector2(slotRect.Center.X - cm.X * 0.5f, slotRect.Center.Y - cm.Y * 0.5f), Color.White, 0.42f);
        }
    }

    private static void DrawHudPiece(SpriteBatch sb, UiAtlasRegion region, Rectangle dest, Color tint, SpriteEffects effects = SpriteEffects.None) =>
        sb.Draw(region.Texture, dest, region.Source, tint, 0f, Vector2.Zero, effects, 0f);

    /// <summary>
    /// How full one vessel looks right now, as opposed to how full it is. The level is pulled
    /// toward the real value by an underdamped spring, so damage drops it hard and lets it settle
    /// back with a small bounce, and <see cref="Slosh"/> carries that movement into the surface
    /// wave before fading out.
    /// </summary>
    private sealed class LiquidFlow
    {
        private const float Stiffness = 46f;
        private const float Damping = 9f;

        /// <summary>Negative until the first frame, which seeds the level without a swing.</summary>
        public float Level { get; private set; } = -1f;

        public float Velocity { get; private set; }

        public float Slosh { get; private set; }

        public void Advance(float target, float dt)
        {
            target = Math.Clamp(target, 0f, 1f);

            if (Level < 0f)
            {
                Level = target;
                return;
            }

            if (dt <= 0f)
                return;

            Velocity += (target - Level) * Stiffness * dt;
            Velocity *= MathF.Exp(-Damping * dt);
            Level = Math.Clamp(Level + (Velocity * dt), 0f, 1f);

            Slosh = MathF.Min(1f, Slosh + (MathF.Abs(Velocity) * dt * 3.2f));
            Slosh *= MathF.Exp(-2.4f * dt);
        }
    }

    /// <summary>
    /// Border colour for one hotbar cell: dim when the slot is empty, grey on cooldown, red when
    /// the Sap will not cover the skill, amber otherwise.
    /// </summary>
    private static Color HotbarSlotBorder(RpgSessionController rpg, int index)
    {
        if (index < 0 || index >= HotbarModel.SkillSlotCount)
            return AmazoniaUiTheme.AmberFillet;

        string? skillId = rpg.PlayerActor.Abilities?.Hotbar[index];
        SkillDefinition? skillDef = skillId is not null && rpg.Data.Skills.TryGetValue(skillId, out var def) ? def : null;
        if (skillDef is null)
            return new Color(64, 76, 66, 190);

        bool onCd = (rpg.PlayerActor.Abilities?.GetCooldownRemaining(skillId!) ?? 0f) > 0.05f;
        if (onCd)
            return new Color(108, 114, 108, 210);

        return rpg.PlayerActor.Sap?.CanSpend(rpg.AbilityCaster.GetEffectiveSapCost(rpg.PlayerActor, skillId!)) ?? false
            ? AmazoniaUiTheme.AmberFillet
            : new Color(156, 72, 72, 220);
    }

    private void DrawPromptAndToast(
        SpriteBatch sb,
        RpgSessionController rpg,
        float uiWidth,
        float uiHeight,
        TopDownCamera? camera,
        Viewport viewport,
        Platform.DisplayService display)
    {
        if (rpg.ActiveModal == RpgModalKind.None && rpg.PickupChannel.IsActive)
        {
            DrawPickupChannelBar(sb, rpg.PickupChannel, uiWidth, uiHeight);
        }
        else if (rpg.ActiveModal == RpgModalKind.None && rpg.FindNearestInteractable() is { } nearest)
        {
            string keyLabel = _keys.For(GameAction.Interact);
            string name = nearest.DisplayName;

            var keyMeasure = _font.Measure(keyLabel, 0.38f);
            var nameMeasure = _font.Measure(name, 0.42f);

            int btnSize = Math.Max(18, (int)MathF.Ceiling(keyMeasure.X) + 8);
            const int h = 26;
            const int padX = 8;
            const int gap = 8;
            int w = padX + btnSize + gap + (int)MathF.Ceiling(nameMeasure.X) + padX + 4;

            Vector2 promptPos;
            Vector3 worldPos = nearest.Position + Vector3.Up * 0.15f;
            if (camera is not null && camera.TryWorldToScreen(worldPos, viewport, out var screenPos))
            {
                Vector2 uiPos = display.ScreenToVirtual(new Point((int)screenPos.X, (int)screenPos.Y));
                promptPos = new Vector2(uiPos.X - w * 0.5f, uiPos.Y + 10f);
            }
            else
            {
                promptPos = new Vector2(uiWidth * 0.5f - w * 0.5f, uiHeight - 160f);
            }

            promptPos.X = Math.Clamp(promptPos.X, 10f, uiWidth - w - 10f);
            promptPos.Y = Math.Clamp(promptPos.Y, 10f, uiHeight - h - 10f);

            var capsuleRect = new Rectangle((int)promptPos.X, (int)promptPos.Y, w, h);
            DrawPillBadge(sb, capsuleRect, new Color(12, 8, 6, 215), new Color(165, 105, 55, 230));

            var keyRect = new Rectangle(capsuleRect.X + padX, capsuleRect.Y + 4, btnSize, 18);
            sb.Draw(_pixel, keyRect, new Color(20, 14, 10, 240));
            DrawRectOutline(sb, keyRect, 1f, new Color(190, 130, 60));
            _font.Draw(sb, keyLabel, new Vector2(keyRect.Center.X - keyMeasure.X * 0.5f, keyRect.Center.Y - keyMeasure.Y * 0.5f - 1f),
                AmazoniaUiTheme.AmberBright, 0.38f, shadow: false);

            _font.Draw(sb, name, new Vector2(keyRect.Right + gap, capsuleRect.Y + 5), new Color(240, 235, 220), 0.42f, shadow: true);
        }

        if (!string.IsNullOrEmpty(rpg.ToastMessage))
        {
            var m = _font.Measure(rpg.ToastMessage, 0.56f);
            int tw = (int)MathF.Ceiling(m.X) + 40;
            int tx = (int)(uiWidth * 0.5f - tw * 0.5f);
            var toastRect = new Rectangle(tx, 18, tw, 36);
            DrawPillBadge(sb, toastRect, new Color(14, 10, 8, 220), new Color(185, 120, 60, 240));
            _font.Draw(sb, rpg.ToastMessage, new Vector2(toastRect.Center.X - m.X * 0.5f, toastRect.Y + 8), AmazoniaUiTheme.AmberBright, 0.56f);
        }
    }

    private void DrawPickupChannelBar(SpriteBatch sb, PickupChannelState channel, float uiWidth, float uiHeight)
    {
        string label = _numbers.Template("ui.hud.collecting_pickup",
            channel.ItemDisplayName ?? string.Empty);

        var labelMeasure = _font.Measure(label, 0.46f);
        int barWidth = Math.Max(260, (int)MathF.Ceiling(labelMeasure.X) + 36);
        const int barHeight = 46;
        int x = (int)(uiWidth * 0.5f - barWidth * 0.5f);
        int y = (int)(uiHeight - 188f);

        var frame = new Rectangle(x, y, barWidth, barHeight);
        DrawPillBadge(sb, frame, new Color(14, 10, 8, 228), new Color(196, 134, 62, 240));

        _font.Draw(sb, label, new Vector2(frame.Center.X - labelMeasure.X * 0.5f, frame.Y + 6),
            new Color(246, 238, 214), 0.46f, shadow: true);

        int trackPadX = 16;
        var track = new Rectangle(frame.X + trackPadX, frame.Bottom - 16, frame.Width - trackPadX * 2, 8);
        sb.Draw(_pixel, track, new Color(28, 20, 14, 240));
        DrawRectOutline(sb, track, 1f, new Color(138, 96, 48, 210));

        int fillWidth = (int)MathF.Round(track.Width * channel.Progress);
        if (fillWidth > 0)
        {
            var fill = new Rectangle(track.X, track.Y, fillWidth, track.Height);
            sb.Draw(_pixel, fill, AmazoniaUiTheme.AmberBright);
            var highlight = new Rectangle(track.X, track.Y, fillWidth, Math.Max(1, track.Height / 2));
            sb.Draw(_pixel, highlight, new Color(255, 242, 184, 150));
        }
    }
}
