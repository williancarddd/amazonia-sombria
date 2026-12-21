using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private readonly List<TargetTraitBadge> _targetBadges = new(12);

    /// <summary>
    /// Dynamic top-left Target Frame: shows the currently marked enemy, hovered enemy/NPC, or engaged boss with
    /// portrait, Vitality and Sap bars (numeric values inside), and smaller active/passive trait icons.
    /// Returns the Y coordinate where status badges below the frame should begin.
    /// </summary>
    private int DrawTargetFrame(
        SpriteBatch sb,
        RpgSessionController rpg,
        Vector3 aimWorldPoint,
        Point virtualCursor,
        IReadOnlyDictionary<ActorId, EnemyView>? enemyViews,
        float uiWidth,
        float uiHeight)
    {
        var activeNpc = rpg.GetActiveInteractingNpc();
        EnemyUnit? enemy = activeNpc is null ? (rpg.GetMarkedEnemyUnit() ?? rpg.FindEnemyNear(aimWorldPoint, 1.35f)) : null;
        NpcDefinition? npcTarget = activeNpc?.Npc;
        string? npcPortraitMood = activeNpc?.PortraitMood;

        if (enemy is null && npcTarget is null)
            npcTarget = rpg.FindNpcNear(aimWorldPoint, 1.5f)?.Npc;
        if (enemy is null && npcTarget is null)
            enemy = rpg.FindEngagedBoss();
        if (enemy is null && npcTarget is null)
            npcTarget = rpg.GetNearbyInteractableNpc();

        if (enemy is null && npcTarget is null)
            return 20;

        _targetBadges.Clear();

        TargetKind kind;
        string displayName;
        string tagText;
        Color frameAccent;
        float hpCurrent;
        float hpMax;
        float hpGateRatio = 0f;
        float sapCurrent;
        float sapMax;
        Texture2D? portraitTex = null;
        Rectangle? portraitSrc = null;

        if (enemy is not null)
        {
            bool isBoss = enemy.Definition.IsBoss;
            kind = isBoss ? TargetKind.Boss : TargetKind.Enemy;
            displayName = enemy.Definition.DisplayName;
            frameAccent = isBoss ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet;

            var hp = enemy.Actor.Health;
            hpCurrent = hp?.Current ?? 0f;
            hpMax = MathF.Max(1f, hp?.Max ?? 1f);
            if (hp is { DamageFloor: > 0f })
                hpGateRatio = Math.Clamp(hp.DamageFloor / hpMax, 0f, 1f);

            var sap = enemy.Actor.Sap;
            sapCurrent = sap?.Current ?? 0f;
            sapMax = sap?.Max ?? 0f;

            if (isBoss && enemy.BossPhases is { } phases)
                tagText = _numbers.Template("ui.target.boss_phase", UiNumberFormat.Integer(phases.CurrentPhase.PhaseIndex));
            else
                tagText = _numbers.Template("ui.target.tier", UiNumberFormat.Integer(enemy.Definition.DifficultyTier));

            // Portrait: Kauê uses his revealed dialogue portrait if available; other enemies crop the upper sprite frame.
            if (string.Equals(enemy.Definition.Id, "master_kaue", StringComparison.Ordinal) &&
                rpg.Data.Npcs.TryGetValue("master_kaue", out var kaueNpc))
            {
                portraitTex = _portraits?.Get(kaueNpc, "revealed");
            }

            if (portraitTex is null && enemyViews is not null &&
                enemyViews.TryGetValue(enemy.Actor.Id, out var ev) && ev.HasFrame)
            {
                portraitTex = ev.Texture;
                var src = ev.SourceRectangle;
                int cropW = Math.Max(1, (int)(src.Width * 0.72f));
                int cropH = Math.Max(1, (int)(src.Height * 0.65f));
                portraitSrc = new Rectangle(src.X + (src.Width - cropW) / 2, src.Y, cropW, cropH);
            }

            CollectEnemyTraitBadges(rpg, enemy);
        }
        else
        {
            var npc = npcTarget!;
            kind = TargetKind.Npc;
            displayName = npc.DisplayName;
            tagText = npc.Title;
            frameAccent = AmazoniaUiTheme.AmberFillet;
            hpCurrent = 100f;
            hpMax = 100f;
            sapCurrent = 100f;
            sapMax = 100f;
            portraitTex = _portraits?.Get(npc, npcPortraitMood);

            if (!string.IsNullOrEmpty(npc.GiftSkillId) &&
                rpg.Data.Skills.TryGetValue(npc.GiftSkillId, out var giftSkill))
            {
                string elemIcon = !string.IsNullOrEmpty(npc.ElementId) ? npc.ElementId : giftSkill.ElementId;
                _targetBadges.Add(new TargetTraitBadge(
                    elemIcon,
                    _numbers.Template("ui.target.trait.village_gift", giftSkill.DisplayName),
                    giftSkill.Description,
                    ResolveElementColor(rpg, giftSkill.ElementId),
                    RemainingSeconds: null,
                    TotalDurationSeconds: null,
                    IsActive: false));
            }
        }

        var layout = TargetFrameLayout.Compute(_targetBadges.Count > 0, _targetBadges.Count);

        // Carved itaúba wood panel matching the main HUD
        _ui.DrawCarvedPanel(sb, layout.Card, warmBorder: true, surface: UiPanelSurface.Wood);

        // Portrait frame (slot backdrop first, portrait on top at full brightness, border last)
        _ui.DrawSlotFrame(sb, layout.Portrait, selected: kind == TargetKind.Boss, accentBorder: frameAccent, recessed: true);
        var portraitInner = new Rectangle(layout.Portrait.X + 2, layout.Portrait.Y + 2, layout.Portrait.Width - 4, layout.Portrait.Height - 4);
        if (portraitTex is not null)
        {
            Rectangle srcRect = portraitSrc ?? portraitTex.Bounds;
            Rectangle fit = FitAspect(srcRect.Width, srcRect.Height, portraitInner);
            sb.Draw(portraitTex, fit, srcRect, Color.White);
        }
        else
        {
            string fallbackIcon = kind == TargetKind.Npc ? "flora" : kind == TargetKind.Boss ? "dead" : "stone";
            _ui.DrawIcon(sb, fallbackIcon, new Rectangle(layout.Portrait.X + 12, layout.Portrait.Y + 12, 40, 40), frameAccent);
        }
        _ui.DrawRectBorder(sb, layout.Portrait, kind == TargetKind.Boss ? 2 : 1, frameAccent);

        // Name + right-aligned tag
        int headerX = layout.VitalityBar.X;
        int headerY = layout.Card.Y + 7;
        var tagSize = _font.Measure(tagText, 0.36f);
        float maxNameWidth = MathF.Max(60f, layout.VitalityBar.Width - tagSize.X - 10f);
        _font.Draw(sb, Truncate(displayName, maxNameWidth, 0.46f), new Vector2(headerX, headerY),
            kind == TargetKind.Boss ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.46f, shadow: true);
        _font.Draw(sb, tagText, new Vector2(layout.VitalityBar.Right - tagSize.X, headerY + 2f),
            frameAccent, 0.36f, shadow: true);

        // Vitality bar + numeric value inside (matching main HUD Vitality orb colors)
        DrawTargetBar(
            sb,
            layout.VitalityBar,
            hpCurrent,
            hpMax,
            AmazoniaUiTheme.BloodDeep,
            AmazoniaUiTheme.BloodBright,
            AmazoniaUiTheme.AmberFillet * 0.75f,
            hpGateRatio);

        // Sap bar + numeric value inside (matching main HUD Sap orb colors)
        DrawTargetBar(
            sb,
            layout.SapBar,
            sapCurrent,
            sapMax,
            AmazoniaUiTheme.SapDeep,
            AmazoniaUiTheme.SapBright,
            AmazoniaUiTheme.AmberFillet * 0.75f,
            gateRatio: 0f);

        // Smaller ability & status icons below bars
        TargetTraitBadge? hoveredBadge = null;
        Rectangle hoveredRect = Rectangle.Empty;
        bool allowHover = rpg.ActiveModal == RpgModalKind.None;

        for (int i = 0; i < _targetBadges.Count; i++)
        {
            var badge = _targetBadges[i];
            var rect = layout.BadgeRect(i);
            bool hovered = allowHover && rect.Contains(virtualCursor);
            if (hovered)
            {
                hoveredBadge = badge;
                hoveredRect = rect;
            }

            if (badge.IsActive)
                sb.Draw(_ui.Glow, new Rectangle(rect.X - 3, rect.Y - 3, rect.Width + 6, rect.Height + 6),
                    (badge.IsDebuff ? new Color(224, 68, 68) : AmazoniaUiTheme.AmberBright) * 0.24f);

            Color slotBorder = hovered
                ? AmazoniaUiTheme.AmberBright
                : badge.IsDebuff
                    ? new Color(224, 68, 68)
                    : badge.IsActive
                        ? AmazoniaUiTheme.AmberBright
                        : AmazoniaUiTheme.AmberFillet * 0.8f;
            _ui.DrawSlotFrame(sb, rect, selected: hovered, accentBorder: slotBorder, recessed: !badge.IsActive);

            if (badge.IsDebuff)
                sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, 2), new Color(224, 68, 68));

            var iconRect = new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6);
            if (badge.Skill is not null)
                DrawSkillIcon(sb, badge.Skill, iconRect, Color.White);
            else
                _ui.DrawIcon(sb, badge.IconKey, iconRect, badge.IsActive ? Color.White : Color.White * 0.88f);

            if (badge.RemainingSeconds is { } rem && rem > 0f)
            {
                string timer = _numbers.Seconds(MathF.Ceiling(rem));
                var tm = _font.Measure(timer, 0.25f);
                _font.Draw(sb, timer, new Vector2(rect.Center.X - tm.X * 0.5f, rect.Bottom - 9), AmazoniaUiTheme.AmberBright, 0.25f);
            }
        }

        if (hoveredBadge is { } hb)
            DrawTargetTraitTooltip(sb, hb, hoveredRect, uiWidth, uiHeight);

        return layout.StatusBadgesTopY;
    }

    private void CollectEnemyTraitBadges(RpgSessionController rpg, EnemyUnit unit)
    {
        // 1. Active temporary status effects on the target (including KnockbackImmune / Ambush)
        var effects = unit.Actor.StatusEffects.Active;
        bool hasActiveKnockbackImmunity = false;
        for (int i = 0; i < effects.Count; i++)
        {
            var fx = effects[i];
            if (fx.RemainingSeconds <= 0f)
                continue;

            if (fx.Kind == StatusEffectKind.KnockbackImmune)
            {
                hasActiveKnockbackImmunity = true;
                _targetBadges.Add(new TargetTraitBadge(
                    "stone",
                    _text.Get("ui.target.trait.knockback_immune_active"),
                    _text.Get("ui.target.trait.knockback_immune_active_desc"),
                    new Color(236, 176, 84),
                    fx.RemainingSeconds,
                    fx.TotalDurationSeconds,
                    IsActive: true));
                continue;
            }

            if (fx.Kind == StatusEffectKind.Ambush)
            {
                _targetBadges.Add(new TargetTraitBadge(
                    "dead",
                    _text.Get("ui.target.trait.ambush"),
                    _text.Get("ui.target.trait.ambush_desc"),
                    new Color(232, 86, 86),
                    fx.RemainingSeconds,
                    fx.TotalDurationSeconds,
                    IsActive: true));
                continue;
            }

            SkillDefinition? srcSkill = !string.IsNullOrEmpty(fx.SourceId) && rpg.Data.Skills.TryGetValue(fx.SourceId, out var sk)
                ? sk
                : null;
            bool isDebuff = IsDebuff(fx.Kind);

            _targetBadges.Add(new TargetTraitBadge(
                GetStatusEffectFallbackIcon(fx.Kind),
                srcSkill?.DisplayName ?? GetStatusEffectFallbackName(fx.Kind),
                srcSkill?.Description ?? GetStatusEffectFallbackDescription(fx.Kind),
                isDebuff ? new Color(224, 68, 68) : GetStatusEffectAccent(fx.Kind),
                fx.RemainingSeconds,
                fx.TotalDurationSeconds,
                IsActive: true,
                IsDebuff: isDebuff,
                Skill: srcSkill));
        }

        // 2. Boss phase & passive pattern traits so the player can read the encounter
        if (unit.Definition.IsBoss && unit.BossPhases is { } phases)
        {
            var phase = phases.CurrentPhase;
            var encounter = rpg.GetBossEncounter(unit.Definition.Id);

            if (phase.AggressionMultiplier > 1.01f)
            {
                _targetBadges.Add(new TargetTraitBadge(
                    "animals",
                    _text.Get("ui.target.trait.enrage"),
                    _text.Get("ui.target.trait.enrage_desc"),
                    new Color(238, 92, 68),
                    RemainingSeconds: null,
                    TotalDurationSeconds: null,
                    IsActive: true));
            }

            if (encounter?.MistPulse is not null &&
                phase.AttackPattern.Contains(BossEncounterProfile.MistPulseAttackId))
            {
                float? cd = phases.PatternCooldownRemaining > 0.5f ? phases.PatternCooldownRemaining : null;
                _targetBadges.Add(new TargetTraitBadge(
                    "seasons",
                    _text.Get("ui.target.trait.mist_pulse"),
                    _text.Get("ui.target.trait.mist_pulse_desc"),
                    new Color(118, 212, 238),
                    cd,
                    TotalDurationSeconds: null,
                    IsActive: cd is null));
            }

            if (encounter?.ReactsToLight == true)
            {
                _targetBadges.Add(new TargetTraitBadge(
                    "amber",
                    _text.Get("ui.target.trait.light_weakness"),
                    _text.Get("ui.target.trait.light_weakness_desc"),
                    AmazoniaUiTheme.AmberBright,
                    RemainingSeconds: null,
                    TotalDurationSeconds: null,
                    IsActive: false));
            }

            if (phase.Adds is not null)
            {
                _targetBadges.Add(new TargetTraitBadge(
                    "flora",
                    _text.Get("ui.target.trait.summons"),
                    _text.Get("ui.target.trait.summons_desc"),
                    new Color(148, 224, 146),
                    RemainingSeconds: null,
                    TotalDurationSeconds: null,
                    IsActive: false));
            }
        }

        // 3. Archetype / catalog passive abilities
        if (!hasActiveKnockbackImmunity && rpg.HasNpcAbility(unit.Definition.Id, "knockback_immunity"))
        {
            _targetBadges.Add(new TargetTraitBadge(
                "stone",
                _text.Get("ui.target.trait.knockback_immune_passive"),
                _text.Get("ui.target.trait.knockback_immune_passive_desc"),
                new Color(188, 164, 128),
                RemainingSeconds: null,
                TotalDurationSeconds: null,
                IsActive: false));
        }

        if (unit.Profile.FrontalArmorArcCos > -0.99f && unit.Profile.FrontalDamageMult < 1f)
        {
            _targetBadges.Add(new TargetTraitBadge(
                "stone",
                _text.Get("ui.target.trait.frontal_armor"),
                _text.Get("ui.target.trait.frontal_armor_desc"),
                new Color(172, 188, 198),
                RemainingSeconds: null,
                TotalDurationSeconds: null,
                IsActive: false));
        }

        if (rpg.HasNpcAbility(unit.Definition.Id, "voice_lure"))
        {
            _targetBadges.Add(new TargetTraitBadge(
                "dead",
                _text.Get("ui.target.trait.voice_lure"),
                _text.Get("ui.target.trait.voice_lure_desc"),
                new Color(176, 152, 228),
                RemainingSeconds: null,
                TotalDurationSeconds: null,
                IsActive: false));
        }

        if (unit.Definition.IsNightOnly)
        {
            _targetBadges.Add(new TargetTraitBadge(
                "dead",
                _text.Get("ui.target.trait.night_creature"),
                _text.Get("ui.target.trait.night_creature_desc"),
                new Color(134, 168, 218),
                RemainingSeconds: null,
                TotalDurationSeconds: null,
                IsActive: false));
        }
    }

    private void DrawTargetBar(
        SpriteBatch sb,
        Rectangle rect,
        float current,
        float max,
        Color deepColor,
        Color brightColor,
        Color borderColor,
        float gateRatio)
    {
        sb.Draw(_pixel, rect, new Color(14, 10, 8, 235));

        float ratio = max > 0f ? Math.Clamp(current / max, 0f, 1f) : 0f;
        int fillW = (int)MathF.Round((rect.Width - 2) * ratio);
        if (fillW > 0)
        {
            sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Y + 1, fillW, rect.Height - 2), deepColor);
            sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Y + 1, fillW, Math.Max(1, (rect.Height - 2) / 2)),
                brightColor * 0.85f);
        }

        if (gateRatio > 0.01f && gateRatio < 0.99f)
        {
            int gx = rect.X + 1 + (int)MathF.Round((rect.Width - 2) * gateRatio);
            sb.Draw(_pixel, new Rectangle(gx, rect.Y + 1, 2, rect.Height - 2), AmazoniaUiTheme.AmberBright * 0.9f);
        }

        _ui.DrawRectBorder(sb, rect, 1, borderColor);

        string valueText = _numbers.Template("ui.target.bar_numbers",
            UiNumberFormat.Whole(MathF.Ceiling(current)),
            UiNumberFormat.Whole(MathF.Ceiling(max)));
        const float textScale = 0.34f;
        var textSize = _font.Measure(valueText, textScale);
        var textPos = new Vector2(
            MathF.Round(rect.Center.X - textSize.X * 0.5f),
            MathF.Round(rect.Center.Y - textSize.Y * 0.5f) - 1f);
        _font.Draw(sb, valueText, textPos + new Vector2(1f, 1f), new Color(4, 6, 5, 230), textScale, shadow: false);
        _font.Draw(sb, valueText, textPos, Color.White, textScale, shadow: false);
    }

    private void DrawTargetTraitTooltip(SpriteBatch sb, TargetTraitBadge badge, Rectangle anchor, float uiWidth, float uiHeight)
    {
        const int cardW = 252;
        const int pad = 9;
        const int innerW = cardW - pad * 2;

        var descLines = WrapText(badge.Description, innerW, 0.38f);
        string? timerLine = badge.RemainingSeconds is { } rem
            ? _numbers.Template("ui.stat.label_value", _text.Get("ui.skill.stat_duration"), _numbers.SecondsFixed1(rem))
            : null;

        int cardH = pad + 18 + (timerLine is not null ? 16 : 0) + (descLines.Count > 0 ? 4 + descLines.Count * 15 : 0) + pad;
        int tx = Math.Clamp(anchor.X, 14, (int)uiWidth - cardW - 14);
        int ty = Math.Clamp(anchor.Bottom + 6, 14, (int)uiHeight - cardH - 14);
        var cardRect = new Rectangle(tx, ty, cardW, cardH);

        _ui.DrawTooltipCard(sb, cardRect, badge.Accent);
        int cy = ty + pad;
        _font.Draw(sb, Truncate(badge.Title, innerW, 0.44f), new Vector2(tx + pad, cy), AmazoniaUiTheme.AmberBright, 0.44f);
        cy += 18;
        if (timerLine is not null)
        {
            _font.Draw(sb, timerLine, new Vector2(tx + pad, cy), badge.Accent, 0.38f);
            cy += 16;
        }
        if (descLines.Count > 0)
        {
            cy += 4;
            for (int i = 0; i < descLines.Count; i++)
            {
                _font.Draw(sb, descLines[i], new Vector2(tx + pad, cy), AmazoniaUiTheme.TextPrimary, 0.38f);
                cy += 15;
            }
        }
    }

    private static Rectangle FitAspect(int srcW, int srcH, Rectangle box)
    {
        if (srcW <= 0 || srcH <= 0)
            return box;
        float scale = MathF.Min(box.Width / (float)srcW, box.Height / (float)srcH);
        int w = Math.Max(1, (int)MathF.Round(srcW * scale));
        int h = Math.Max(1, (int)MathF.Round(srcH * scale));
        return new Rectangle(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }
}
