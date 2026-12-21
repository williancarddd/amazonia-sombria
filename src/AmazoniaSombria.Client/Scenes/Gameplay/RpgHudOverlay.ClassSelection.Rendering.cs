using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private void DrawClassSelection(
        SpriteBatch sb,
        RpgSessionController rpg,
        TotemScreenLayout totem,
        UiViewport viewport,
        Point virtualCursor)
    {
        var panel = totem.Panel;
        int x = panel.X, y = panel.Y, w = panel.Width;
        var classes = GetEnabledClasses(rpg);
        if (classes.Length == 0)
            return;

        int selIdx = Math.Clamp(rpg.ModalSelectionIndex, 0, classes.Length - 1);
        var cls = classes[selIdx];
        SyncSelectedClassForTotem(rpg, cls, triggerDemo: true);
        Color elemColor = ResolveElementColor(rpg, cls.ElementId);

        // Header: title + subtitle + 2 tabs
        _ui.DrawIcon(sb, cls.ElementId, new Rectangle(x + 24, y + 14, 30, 30), Color.White);
        _font.Draw(sb, _text.Get("ui.totem.title"), new Vector2(x + 62, y + 14), AmazoniaUiTheme.AmberBright, 0.80f);

        DrawTotemHeaderTabs(sb, totem, virtualCursor);
        _ui.DrawDivider(sb, x + 24, y + 52, w - 48, elemColor * 0.85f);

        TotemTooltipPayload? hoveredTooltip = null;

        if (_totemTab == 1)
        {
            hoveredTooltip = DrawTotemMechanicsGuide(sb, totem, virtualCursor);
        }
        else
        {
            DrawTotemMechanicsBanner(sb, totem, virtualCursor);
            DrawTotemClassList(sb, rpg, classes, selIdx, totem, virtualCursor);
            DrawTotemInteractiveStage(sb, cls, elemColor, totem, virtualCursor);
            hoveredTooltip = DrawTotemClassDossier(sb, rpg, cls, elemColor, totem, virtualCursor);
        }

        DrawTotemFooter(sb, rpg, cls, elemColor, totem, virtualCursor);

        if (hoveredTooltip is { } tip)
            _ui.DrawSimpleTooltip(sb, _font, virtualCursor, tip.Title, tip.Body, viewport.Width, viewport.Height, tip.Accent, maxWidth: 350);
    }

    private void DrawTotemHeaderTabs(SpriteBatch sb, TotemScreenLayout totem, Point virtualCursor)
    {
        var pathsTab = totem.Tab(0);
        var guideTab = totem.Tab(1);

        bool pathsActive = _totemTab == 0;
        bool guideActive = _totemTab == 1;
        bool pathsHover = pathsTab.Contains(virtualCursor);
        bool guideHover = guideTab.Contains(virtualCursor);

        _ui.DrawButtonFrame(sb, pathsTab, pathsActive || pathsHover);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.totem.tab_paths"), pathsTab,
            pathsActive ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.48f, minScale: 0.34f);

        _ui.DrawButtonFrame(sb, guideTab, guideActive || guideHover);
        // Gentle golden pulse on the Guide tab until the player opens it, making it inviting and unmistakable.
        if (!guideActive && !_totemGuideVisited)
        {
            float pulse = 0.45f + 0.40f * MathF.Sin(_totemAnimTime * 3.4f);
            _ui.DrawRectBorder(sb, guideTab, 2, AmazoniaUiTheme.AmberBright * pulse);
        }
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.totem.tab_guide"), guideTab,
            guideActive ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.48f, minScale: 0.34f);
    }

    private void DrawTotemMechanicsBanner(SpriteBatch sb, TotemScreenLayout totem, Point virtualCursor)
    {
        var banner = totem.Banner;
        _ui.DrawSlotFrame(sb, banner, selected: false, AmazoniaUiTheme.AmberFillet * 0.65f, recessed: true);
        sb.Draw(_pixel, new Rectangle(banner.X + 2, banner.Y + 2, 4, banner.Height - 4), AmazoniaUiTheme.AmberBright);

        int textX = banner.X + 16;
        int textMaxW = banner.Width - 196;
        string line1 = Truncate(_text.Get("ui.totem.banner_line1"), textMaxW, 0.43f);
        string line2 = Truncate(_keys.Hint("ui.totem.banner_line2", GameAction.ToggleSkillTree), textMaxW, 0.40f);
        _font.Draw(sb, line1, new Vector2(textX, banner.Y + 7), AmazoniaUiTheme.AmberBright, 0.43f);
        _font.Draw(sb, line2, new Vector2(textX, banner.Y + 27), AmazoniaUiTheme.TextPrimary, 0.40f);

        var guideBtn = totem.BannerGuideButton;
        bool hovered = guideBtn.Contains(virtualCursor);
        _ui.DrawButtonFrame(sb, guideBtn, hovered);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.totem.banner_cta"), guideBtn,
            hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.43f, minScale: 0.32f);
    }

    private void DrawTotemClassList(
        SpriteBatch sb,
        RpgSessionController rpg,
        ClassDefinition[] classes,
        int selIdx,
        TotemScreenLayout totem, Point virtualCursor)
    {
        for (int i = 0; i < classes.Length; i++)
        {
            var c = classes[i];
            var rect = totem.ClassCard(i);
            bool sel = i == selIdx;
            bool hovered = rect.Contains(virtualCursor);
            bool isAwakened = string.Equals(rpg.Progression.ClassId, c.Id, StringComparison.Ordinal);
            Color elemColor = ResolveElementColor(rpg, c.ElementId);

            Color border = sel ? elemColor : hovered ? AmazoniaUiTheme.AmberFillet : new Color(76, 94, 78, 200);
            _ui.DrawSlotFrame(sb, rect, sel, border, recessed: !sel);

            // Subtle element tint wash when selected or hovered
            if (sel || hovered)
                sb.Draw(_pixel, new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, rect.Height - 4), elemColor * (sel ? 0.16f : 0.08f));

            // Left elemental ribbon bar
            sb.Draw(_pixel, new Rectangle(rect.X + 3, rect.Y + 4, 5, rect.Height - 8), sel ? elemColor : elemColor * 0.60f);

            // Emblem icon
            var iconRect = new Rectangle(rect.X + 15, rect.Y + (rect.Height - 40) / 2, 40, 40);
            if (sel)
                sb.Draw(_ui.Glow, new Rectangle(iconRect.X - 8, iconRect.Y - 8, iconRect.Width + 16, iconRect.Height + 16), elemColor * 0.34f);
            _ui.DrawIcon(sb, c.ElementId, iconRect, Color.White);

            int tx = rect.X + 64;
            int availW = rect.Right - tx - 10;

            string title = Truncate(c.DisplayName, availW, 0.49f);
            _font.Draw(sb, title, new Vector2(tx, rect.Y + 9), sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.49f);

            string roleLabel = GetRoleDisplayName(c.Role);
            Color roleColor = Color.Lerp(elemColor, Color.White, 0.32f);
            _font.Draw(sb, Truncate(roleLabel, availW, 0.40f), new Vector2(tx, rect.Y + 32), roleColor, 0.40f);

            // Combat range micro-tag + starting weapon short label
            ItemDefinition? startWeapon = c.StartingWeaponId is not null && rpg.Data.Items.TryGetValue(c.StartingWeaponId, out var sw) ? sw : null;
            bool isRanged = string.Equals(startWeapon?.CombatRange, "ranged", StringComparison.OrdinalIgnoreCase);
            Color rangeColor = isRanged ? new Color(118, 212, 240) : new Color(236, 178, 114);

            var texts = TotemTexts(rpg, c);
            string bottomLine = isAwakened ? texts.RangeTagAwakened : texts.RangeTag;
            _font.Draw(sb, Truncate(bottomLine, availW, 0.36f), new Vector2(tx, rect.Y + 53),
                isAwakened ? new Color(138, 224, 152) : rangeColor, 0.36f);
        }
    }

    private void DrawTotemInteractiveStage(
        SpriteBatch sb,
        ClassDefinition cls,
        Color elemColor,
        TotemScreenLayout totem, Point virtualCursor)
    {
        var stage = totem.Stage;
        bool hovered = _totemPreviewDragging || stage.Contains(virtualCursor);
        _ui.DrawSlotFrame(sb, stage, selected: hovered, elemColor * 0.85f, recessed: true);

        // Deep atmospheric radial backdrop inside the altar
        float breathe = 0.5f + 0.5f * MathF.Sin(_totemAnimTime * 2.1f);
        var feet = new Vector2(stage.Center.X, stage.Bottom - TotemStageFeetInset);
        sb.Draw(_ui.Glow, new Rectangle(stage.X + 12, stage.Y + 14, stage.Width - 24, stage.Height - 40), elemColor * (0.14f + 0.08f * breathe));
        sb.Draw(_ui.Glow, new Rectangle((int)feet.X - 120, (int)feet.Y - 220, 240, 240), elemColor * (0.12f + 0.06f * breathe));

        // Ceremonial animated pedestal rings under the hero's feet
        DrawTotemPedestalRings(sb, feet, elemColor, breathe);

        // Ambient elemental motes behind the hero
        DrawTotemElementalMotes(sb, stage, cls.ElementId, elemColor, foregroundPass: false);

        // Ground-plane VFX behind the character (ground zones, shockwave rings, fissures)
        bool vfxActive = _totemVfxElapsed < _totemVfxDuration;
        float vfxT = vfxActive ? Math.Clamp(_totemVfxElapsed / MathF.Max(0.05f, _totemVfxDuration), 0f, 1f) : 1f;
        if (vfxActive)
            DrawTotemStageVfx(sb, stage, feet, vfxT, foregroundPass: false);

        // Contact shadow + live 3D pre-rendered paper-doll protagonist
        sb.Draw(_ui.Glow, new Rectangle((int)feet.X - 66, (int)feet.Y - 12, 132, 24), Color.Black * 0.72f);

        float heroAlpha = 1f;
        if (vfxActive && _totemVfxIsSkill && _totemVfxStyle.Shape == TotemVfxShape.Veil)
            heroAlpha = 0.32f + 0.68f * MathF.Abs(vfxT * 2f - 1f);

        if (_characterPreview is { VisibleLayers.Count: > 0 } view)
        {
            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp, null, null, null, _uiTransform);

            var effects = view.FlipX ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            var layers = view.VisibleLayers;
            Color tint = Color.White * heroAlpha;
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i];
                var src = layer.SourceRectangle;
                var pos = feet - new Vector2(src.Width * TotemPreviewScale * 0.5f, (src.Height - layer.GroundOffsetPixels) * TotemPreviewScale);
                sb.Draw(layer.Texture, pos, src, tint, 0f, Vector2.Zero, TotemPreviewScale, effects, 0f);
            }

            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, _uiTransform);
        }

        // Foreground VFX (slashes, projectiles, shields, claws, sparks) + front motes
        if (vfxActive)
            DrawTotemStageVfx(sb, stage, feet, vfxT, foregroundPass: true);
        DrawTotemElementalMotes(sb, stage, cls.ElementId, elemColor, foregroundPass: true);

        // Top badge inside stage showing active demo / pose caption
        string caption = !string.IsNullOrEmpty(_totemDemoCaption) && _totemVfxElapsed < _totemVfxDuration + 0.9f
            ? _totemDemoCaption
            : _totemPreviewRunning ? _text.Get("ui.totem.pose_running") : _text.Get("ui.totem.pose_ready");
        var capRect = new Rectangle(stage.X + 12, stage.Y + 10, stage.Width - 24, 24);
        sb.Draw(_pixel, capRect, new Color(10, 14, 12, 200));
        _ui.DrawRectBorder(sb, capRect, 1, elemColor * 0.55f);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, caption, capRect,
            vfxActive ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.40f, minScale: 0.30f);

        // Rotation arrows & drag hint at bottom of stage
        DrawPreviewArrow(sb, totem.StageArrow(-1), -1, virtualCursor);
        DrawPreviewArrow(sb, totem.StageArrow(+1), +1, virtualCursor);
        DrawStageHint(sb, stage, _text.Get("ui.totem.rotate_hint"), 0.37f);

        // 4 interactive action buttons below the stage
        DrawTotemDemoButton(sb, totem.DemoButton(0, 0), _text.Get("ui.totem.btn_test_attack"),
            elemColor, active: vfxActive && !_totemVfxIsSkill, virtualCursor);
        DrawTotemDemoButton(sb, totem.DemoButton(0, 1), _text.Get("ui.totem.btn_test_skill"),
            elemColor, active: vfxActive && _totemVfxIsSkill, virtualCursor);
        DrawTotemDemoButton(sb, totem.DemoButton(1, 0),
            _totemPreviewRunning ? _text.Get("ui.totem.btn_pose_idle") : _text.Get("ui.totem.btn_pose_run"),
            AmazoniaUiTheme.AmberFillet, active: _totemPreviewRunning, virtualCursor);
        DrawTotemDemoButton(sb, totem.DemoButton(1, 1),
            _totemPreviewOutfitIndex >= 0 || _totemPreviewTalismanIndex >= 0
                ? _text.Get("ui.totem.btn_try_gear_next")
                : _text.Get("ui.totem.btn_try_gear"),
            AmazoniaUiTheme.AmberFillet, active: _totemPreviewOutfitIndex >= 0 || _totemPreviewTalismanIndex >= 0, virtualCursor);
    }

    private void DrawTotemDemoButton(SpriteBatch sb, Rectangle rect, string label, Color accent, bool active, Point virtualCursor)
    {
        bool hovered = rect.Contains(virtualCursor);
        _ui.DrawButtonFrame(sb, rect, active || hovered);
        if (active)
            _ui.DrawRectBorder(sb, rect, 2, accent);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, label, new Rectangle(rect.X + 6, rect.Y + 2, rect.Width - 12, rect.Height - 4),
            active || hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.43f, minScale: 0.30f);
    }

    private void DrawTotemPedestalRings(SpriteBatch sb, Vector2 feet, Color elemColor, float breathe)
    {
        DrawEllipseOutline(sb, feet, 92f, 22f, 28, 1.8f, elemColor * (0.38f + 0.18f * breathe));
        DrawEllipseOutline(sb, feet, 64f, 15f, 22, 1.4f, AmazoniaUiTheme.AmberFillet * (0.32f + 0.14f * breathe));

        // Slowly orbiting runic tick pips on the outer ring
        const int runes = 8;
        for (int i = 0; i < runes; i++)
        {
            float ang = _totemAnimTime * 0.55f + i * (MathHelper.TwoPi / runes);
            float rx = feet.X + MathF.Cos(ang) * 92f;
            float ry = feet.Y + MathF.Sin(ang) * 22f;
            float depthAlpha = 0.35f + 0.45f * ((MathF.Sin(ang) + 1f) * 0.5f);
            sb.Draw(_pixel, new Rectangle((int)rx - 2, (int)ry - 2, 4, 4), elemColor * depthAlpha);
        }
    }

    /// <summary>
    /// Ambient motes behind and in front of the hero, styled by the element's in-game zone preset
    /// (<see cref="SkillVfxPresets"/>): rain-bearing elements fall as streaks, the others drift up as sparks, and the
    /// preset's pulse speed sets the pace. No element id is named here (I-12).
    /// </summary>
    private void DrawTotemElementalMotes(SpriteBatch sb, Rectangle stage, string elementId, Color elemColor, bool foregroundPass)
    {
        var zone = (_vfxPalette ??= new ElementVfxPalette(null)).ResolveGroundZone(elementId, zoneTag: null);
        bool falling = zone.Ambient == ZoneAmbient.RainAndBubbles;
        float baseSpeed = 0.08f + zone.PulseSpeed * 0.08f;
        int start = foregroundPass ? TotemMoteCount / 2 : 0;
        int end = foregroundPass ? TotemMoteCount : TotemMoteCount / 2;

        for (int i = start; i < end; i++)
        {
            float seed = i * 1.6180339f;
            float speed = baseSpeed + (i % 5) * 0.04f;
            float progress = (_totemAnimTime * speed + seed) % 1f;
            float fade = MathF.Sin(progress * MathF.PI);

            float normX = (seed * 3.7f) % 1f;
            float sway = MathF.Sin(_totemAnimTime * (1.4f + (i % 3) * 0.5f) + seed * 6f) * (falling ? 18f : 10f);
            float mx = stage.X + 24 + normX * (stage.Width - 48) + sway;
            float my = falling
                ? stage.Y + 40 + progress * (stage.Height - 96)
                : stage.Bottom - 54 - progress * (stage.Height - 104);

            int size = (i % 3 == 0) ? 4 : 3;
            Color c = Color.Lerp(elemColor, AmazoniaUiTheme.AmberBright, (i % 4) * 0.18f) * (fade * (foregroundPass ? 0.55f : 0.38f));

            if (falling)
                _ui.DrawLine(sb, new Vector2(mx, my), new Vector2(mx - 4f, my + 8f), 1.6f, c);
            else
                sb.Draw(_pixel, new Rectangle((int)mx, (int)my, size, size), c);
        }
    }

    /// <summary>
    /// The demo effect on the Totem stage, drawn from <see cref="_totemVfxStyle"/> (same presets and profiles as the
    /// game, see <see cref="TotemVfxStyles"/>). Ground shapes go behind the hero, strokes and bursts in front.
    /// </summary>
    private void DrawTotemStageVfx(
        SpriteBatch sb,
        Rectangle stage,
        Vector2 feet,
        float t,
        bool foregroundPass)
    {
        var style = _totemVfxStyle;
        Vector2 center = feet - new Vector2(0f, 88f);
        Vector2 dir = new(MathF.Sin(_totemPreviewYaw), MathF.Cos(_totemPreviewYaw) * 0.35f);
        if (dir.LengthSquared() < 0.02f) dir = new Vector2(0.85f, 0.2f);
        dir.Normalize();
        Vector2 perp = new(-dir.Y, dir.X);
        float invT = 1f - t;

        if (!foregroundPass)
        {
            switch (style.Shape)
            {
                case TotemVfxShape.Shockwave:
                case TotemVfxShape.SlashWithBurst:
                {
                    float r1 = 30f + t * 118f;
                    float r2 = 16f + t * 84f;
                    sb.Draw(_ui.Glow, new Rectangle((int)(feet.X - r1), (int)(feet.Y - r1 * 0.3f), (int)(r1 * 2f), (int)(r1 * 0.6f)), style.Glow * (invT * 0.35f));
                    DrawEllipseOutline(sb, feet, r1, r1 * 0.26f, 28, 3.0f * invT + 0.8f, style.Primary * (invT * 0.9f));
                    DrawEllipseOutline(sb, feet, r2, r2 * 0.26f, 24, 2.0f * invT + 0.5f, style.Core * (invT * 0.75f));
                    break;
                }
                case TotemVfxShape.GroundZone:
                {
                    float r = 42f + MathF.Sin(t * MathF.PI) * 76f;
                    float pulse = MathF.Sin(t * MathF.PI);
                    sb.Draw(_ui.Glow, new Rectangle((int)(feet.X - r), (int)(feet.Y - r * 0.28f), (int)(r * 2f), (int)(r * 0.56f)), style.Primary * (pulse * 0.55f));
                    DrawEllipseOutline(sb, feet, r, r * 0.28f, 28, 2.4f, style.Core * (invT * 0.9f));
                    break;
                }
                case TotemVfxShape.LineFissure:
                {
                    Vector2 prev = feet;
                    for (int s = 1; s <= 6; s++)
                    {
                        float frac = MathF.Min(1f, t * 1.45f) * (s / 6f);
                        float jag = ((s % 2 == 0) ? 1f : -1f) * 9f * (1f - frac * 0.4f);
                        Vector2 next = feet + dir * (frac * 135f) + perp * jag;
                        _ui.DrawLine(sb, prev, next, 6f * invT + 1.5f, style.Glow * (invT * 0.55f));
                        _ui.DrawLine(sb, prev, next, 4.2f * invT + 1.2f, style.Primary * (invT * 0.95f));
                        _ui.DrawLine(sb, prev, next, 1.8f * invT + 0.5f, style.Core * (invT * 0.85f));
                        prev = next;
                    }
                    break;
                }
            }
            return;
        }

        switch (style.Shape)
        {
            case TotemVfxShape.Projectile:
            {
                int count = Math.Max(1, style.ProjectileCount);
                for (int p = 0; p < count; p++)
                {
                    float spread = (p - (count - 1) * 0.5f) * 0.22f;
                    Vector2 pDir = new(
                        dir.X * MathF.Cos(spread) - dir.Y * MathF.Sin(spread),
                        dir.X * MathF.Sin(spread) + dir.Y * MathF.Cos(spread));
                    float travel = Math.Clamp((t - 0.14f) / 0.72f, 0f, 1f);
                    if (travel <= 0f) continue;

                    Vector2 head = center + pDir * (26f + travel * 112f);
                    Vector2 tail = center + pDir * MathF.Max(14f, 26f + travel * 112f - 44f);
                    head.X = Math.Clamp(head.X, stage.X + 16, stage.Right - 16);
                    head.Y = Math.Clamp(head.Y, stage.Y + 38, stage.Bottom - 44);
                    _ui.DrawLine(sb, tail, head, 4.5f * invT + 1.5f, style.Primary * (invT * 0.95f));
                    _ui.DrawLine(sb, tail, head, 1.6f, style.Core * invT);
                    sb.Draw(_ui.Glow, new Rectangle((int)head.X - 18, (int)head.Y - 18, 36, 36), style.Glow * (invT * 0.85f));
                    sb.Draw(_pixel, new Rectangle((int)head.X - 3, (int)head.Y - 3, 6, 6), style.Core * invT);
                }
                break;
            }

            case TotemVfxShape.Claws:
            {
                float slashT = Math.Clamp((t - 0.12f) / 0.65f, 0f, 1f);
                if (slashT <= 0f) break;
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 offset = perp * (k * 12f);
                    Vector2 a = center + dir * 24f + offset - new Vector2(24f, 26f);
                    Vector2 b = Vector2.Lerp(a, center + dir * 64f + offset + new Vector2(28f, 26f), MathF.Min(1f, slashT * 1.4f));
                    _ui.DrawLine(sb, a, b, 3.2f * invT + 0.8f, style.Primary * invT);
                    _ui.DrawLine(sb, a, b, 1.3f, style.Core * (invT * 0.9f));
                }
                break;
            }

            case TotemVfxShape.Slash:
            case TotemVfxShape.SlashWithBurst:
            {
                Vector2 arcCenter = center + dir * 28f;
                const int segs = 12;
                float startAng = MathF.Atan2(dir.Y, dir.X) - 1.15f;
                float sweep = 2.3f * MathF.Min(1f, t * 1.5f);
                for (int s = 0; s < segs; s++)
                {
                    float a0 = startAng + sweep * (s / (float)segs);
                    float a1 = startAng + sweep * ((s + 1) / (float)segs);
                    Vector2 p0 = arcCenter + new Vector2(MathF.Cos(a0) * 62f, MathF.Sin(a0) * 44f);
                    Vector2 p1 = arcCenter + new Vector2(MathF.Cos(a1) * 62f, MathF.Sin(a1) * 44f);
                    _ui.DrawLine(sb, p0, p1, 5.5f * invT + 1.2f, style.Primary * invT);
                    _ui.DrawLine(sb, p0, p1, 2.2f * invT + 0.6f, style.Core * invT);
                }
                break;
            }

            case TotemVfxShape.Thrust:
            {
                float thrust = MathF.Sin(MathF.Min(1f, t * 1.3f) * MathF.PI);
                Vector2 a = center + dir * 18f;
                Vector2 b = center + dir * (40f + thrust * 95f);
                _ui.DrawLine(sb, a, b, 5f * invT + 1.2f, style.Primary * invT);
                _ui.DrawLine(sb, a, b, 2f * invT + 0.6f, style.Core * invT);
                sb.Draw(_ui.Glow, new Rectangle((int)b.X - 20, (int)b.Y - 20, 40, 40), style.Glow * (invT * 0.8f));
                break;
            }

            case TotemVfxShape.Shield:
            {
                float pulse = MathF.Sin(t * MathF.PI);
                sb.Draw(_ui.Glow, new Rectangle((int)center.X - 78, (int)center.Y - 88, 156, 176), style.Glow * (pulse * 0.42f));
                DrawEllipseOutline(sb, center, 68f, 84f, 28, 2.8f, style.Primary * (pulse * 0.95f));
                for (int k = 0; k < 6; k++)
                {
                    float ang = _totemAnimTime * 4f + k * (MathHelper.TwoPi / 6f);
                    Vector2 orb = center + new Vector2(MathF.Cos(ang) * 68f, MathF.Sin(ang) * 84f);
                    sb.Draw(_pixel, new Rectangle((int)orb.X - 3, (int)orb.Y - 3, 6, 6), style.Core * pulse);
                }
                break;
            }

            case TotemVfxShape.Veil:
            {
                float puff = MathF.Sin(t * MathF.PI);
                for (int k = 0; k < 10; k++)
                {
                    float ang = k * (MathHelper.TwoPi / 10f) + t * 2.2f;
                    float dist = 16f + t * 62f;
                    Vector2 p = center + new Vector2(MathF.Cos(ang) * dist, MathF.Sin(ang) * dist * 0.7f);
                    sb.Draw(_ui.Glow, new Rectangle((int)p.X - 24, (int)p.Y - 24, 48, 48), style.Primary * (puff * 0.42f));
                }
                break;
            }

            case TotemVfxShape.Mark:
            {
                Vector2 mark = center + dir * 74f;
                mark.X = Math.Clamp(mark.X, stage.X + 44, stage.Right - 44);
                mark.Y = Math.Clamp(mark.Y, stage.Y + 62, stage.Bottom - 62);
                float sz = 28f * (1.25f - 0.35f * MathF.Sin(t * MathF.PI));
                float fade = MathF.Sin(t * MathF.PI);
                Color mc = style.Primary * fade;
                _ui.DrawLine(sb, mark + new Vector2(0, -sz), mark + new Vector2(sz, 0), 2.6f, mc);
                _ui.DrawLine(sb, mark + new Vector2(sz, 0), mark + new Vector2(0, sz), 2.6f, mc);
                _ui.DrawLine(sb, mark + new Vector2(0, sz), mark + new Vector2(-sz, 0), 2.6f, mc);
                _ui.DrawLine(sb, mark + new Vector2(-sz, 0), mark + new Vector2(0, -sz), 2.6f, mc);
                sb.Draw(_ui.Glow, new Rectangle((int)mark.X - 24, (int)mark.Y - 24, 48, 48), style.Core * (fade * 0.65f));
                break;
            }

            default:
            {
                // Shockwave / ground shapes: radial sparks rising from the impact.
                const int rays = 10;
                for (int k = 0; k < rays; k++)
                {
                    float ang = k * (MathHelper.TwoPi / rays) + 0.3f;
                    Vector2 p0 = feet + new Vector2(MathF.Cos(ang) * (18f + t * 24f), MathF.Sin(ang) * 8f - t * 26f);
                    Vector2 p1 = feet + new Vector2(MathF.Cos(ang) * (36f + t * 72f), MathF.Sin(ang) * 16f - t * 56f);
                    _ui.DrawLine(sb, p0, p1, 2.8f * invT + 0.8f, style.Core * invT);
                }
                break;
            }
        }
    }

    private void DrawEllipseOutline(SpriteBatch sb, Vector2 center, float rx, float ry, int segments, float thickness, Color color)
    {
        Vector2 prev = center + new Vector2(rx, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float ang = i * (MathHelper.TwoPi / segments);
            Vector2 next = center + new Vector2(MathF.Cos(ang) * rx, MathF.Sin(ang) * ry);
            _ui.DrawLine(sb, prev, next, thickness, color);
            prev = next;
        }
    }


}
