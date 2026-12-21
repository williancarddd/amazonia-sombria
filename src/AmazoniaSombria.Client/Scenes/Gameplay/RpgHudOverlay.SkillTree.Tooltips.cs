using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Balance;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Progression;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    /// <summary>
    /// League-of-Legends-inspired floating skill card (matching <see cref="DrawBagItemTooltip"/>):
    /// Header (framed icon + title + element/kind + Sap cost), technical stats, "COMO USAR" callout
    /// with live keybind & behavior explanation, lore description, and contextual action footer.
    /// </summary>
    private void DrawSkillTooltipCard(SpriteBatch sb, RpgSessionController rpg, HoveredSkillInfo info, UiViewport viewport)
    {
        const int cardW = 366;
        const int pad = 14;
        const int innerW = cardW - pad * 2;
        const int iconBoxSize = 52;
        const int titleTextOffset = iconBoxSize + 12;

        var sk = info.Skill;
        var effect = rpg.SkillEffects.Get(sk.Id);
        Color elementColor = ResolveElementColor(rpg, sk.ElementId);
        bool isActive = rpg.IsActiveSkill(sk.Id);
        var abilities = rpg.PlayerActor.Abilities;
        bool unlocked = info.TreeNode is { } tn
            ? (rpg.Progression.UnlockedNodeIds.Contains(tn.Id) || (abilities?.IsUnlocked(sk.Id) ?? false))
            : (abilities?.IsUnlocked(sk.Id) ?? false);
        int equippedSlot = unlocked && isActive && abilities is not null ? abilities.FindHotbarSlot(sk.Id) : -1;

        string? blockReason = null;
        bool unlockable = !unlocked && info.TreeNode is not null &&
                          SkillTreeService.CanUnlockNode(rpg.Progression, info.TreeNode.Id, rpg.Data, out blockReason);

        string sapBadge = isActive && sk.SapCost > 0f
            ? _numbers.Template("ui.stat.value_label", UiNumberFormat.Whole(sk.SapCost), _text.Get("ui.hud.sap"))
            : string.Empty;
        int sapBadgeW = sapBadge.Length > 0 ? (int)_font.Measure(sapBadge, 0.44f).X + 10 : 0;
        int titleW = Math.Max(120, innerW - titleTextOffset - sapBadgeW);

        string elemName = rpg.Data.Elements.TryGetValue(sk.ElementId, out var elemDef) ? elemDef.DisplayName : sk.ElementId;
        string kindLabel = GetSkillKindLabel(sk, isActive);
        string subtitle = _numbers.Template("ui.skill.subtitle", elemName, kindLabel);

        string statusBadge;
        Color statusColor;
        if (equippedSlot >= 0)
        {
            statusBadge = _numbers.Template("ui.skill.status_equipped", UiNumberFormat.Integer(equippedSlot + 1));
            statusColor = AmazoniaUiTheme.AmberBright;
        }
        else if (string.Equals(sk.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase))
        {
            statusBadge = _text.Get("ui.skill.mastery_tag");
            statusColor = new Color(118, 242, 174);
        }
        else if (string.Equals(sk.GrantSource, "village_gift", StringComparison.OrdinalIgnoreCase))
        {
            statusBadge = _text.Get("ui.skill.gift_tag");
            statusColor = elementColor;
        }
        else if (unlocked)
        {
            statusBadge = _text.Get("ui.skill.status_unlocked");
            statusColor = new Color(122, 232, 162);
        }
        else if (unlockable)
        {
            statusBadge = _text.Get("ui.skill.status_unlockable");
            statusColor = new Color(118, 242, 168);
        }
        else
        {
            statusBadge = _text.Get("ui.skill.status_locked");
            statusColor = new Color(214, 118, 112);
        }

        var titleLines = WrapText(sk.DisplayName, titleW, 0.54f);
        float? estimatedDamage = null;
        if (isActive && sk.BaseDamage > 0f && rpg.Progression.ClassId is { } classId && rpg.Data.Classes.TryGetValue(classId, out var pathDef))
        {
            float equipAtk = rpg.Equipment.ComputeActiveBonuses(rpg.Data).AttackPower;
            float strAtk = rpg.AbilityCaster.Stats.StrengthAttackBonus(rpg.PlayerActor.Attributes);
            float pow = rpg.PlayerActor.Attributes?.ComputeClassPower(pathDef) ?? 0f;
            float dmgMult = PassiveModifiers.Compute(rpg.PlayerActor, rpg.AbilityCaster.Catalog, sk.Id).DamageMult;
            estimatedDamage = SkillDamageEstimator.EstimateActiveSkillDamage(sk, equipAtk, pow, dmgMult, rpg.Data, strAtk);
        }
        SkillStatsPresenter.Collect(sk, effect, isActive, _numbers, _skillStatLines, estimatedDamage);
        string howToUseText = BuildSkillHowToUseText(rpg, sk, effect, isActive, equippedSlot);
        var howLines = WrapText(howToUseText, innerW - 18, 0.42f);
        var descLines = WrapText(sk.Description, innerW, 0.42f);

        string footerText;
        Color footerColor;
        int pointCost = info.TreeNode?.PointCost ?? 1;
        if (unlockable)
        {
            footerText = pointCost > 1
                ? _numbers.Template("ui.skill.action_unlock_points", UiNumberFormat.Integer(pointCost))
                : _text.Get("ui.skill.action_unlock");
            footerColor = new Color(122, 242, 168);
        }
        else if (unlocked && isActive)
        {
            footerText = _keys.Hint("ui.skill.action_equip", GameAction.Skill1, HotbarModel.SkillAction(HotbarModel.SkillSlotCount - 1));
            footerColor = AmazoniaUiTheme.AmberBright;
        }
        else if (unlocked)
        {
            footerText = effect.IsModifier
                ? _text.Get("ui.skill.action_modifier")
                : string.Equals(sk.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase)
                    ? _text.Get("ui.skill.action_passive")
                    : _text.Get("ui.skill.action_tree_passive");
            footerColor = new Color(118, 242, 174);
        }
        else
        {
            footerText = FormatSkillBlockReason(blockReason, info.TreeNode?.RequiredLevel ?? 1, pointCost);
            footerColor = new Color(230, 128, 118);
        }

        int titleBlockH = titleLines.Count * 20 + 16 + 20;
        int headerH = Math.Max(iconBoxSize, titleBlockH);
        int statsBlockH = _skillStatLines.Count > 0 ? _skillStatLines.Count * 20 + 8 : 0;
        int howBoxH = 14 + 17 + howLines.Count * 17;
        int descBlockH = descLines.Count > 0 ? 8 + descLines.Count * 17 + 8 : 0;
        const int footerH = 28;
        int cardH = pad + headerH + 16 + statsBlockH + howBoxH + 8 + descBlockH + footerH + 4;

        // Place beside the hovered node/cell (prefer right, flip left if near right edge)
        const int gap = 12;
        const int margin = 14;
        int tx = info.AnchorRect.Right + gap;
        if (tx + cardW > (int)viewport.Width - margin)
            tx = info.AnchorRect.Left - cardW - gap;
        tx = Math.Clamp(tx, margin, Math.Max(margin, (int)viewport.Width - cardW - margin));
        int ty = Math.Clamp(info.AnchorRect.Top - 8, margin, Math.Max(margin, (int)viewport.Height - cardH - margin));

        var cardRect = new Rectangle(tx, ty, cardW, cardH);
        _ui.DrawTooltipCard(sb, cardRect, elementColor);

        // 1. HEADER
        int cy = ty + pad;
        var iconBox = new Rectangle(tx + pad, cy, iconBoxSize, iconBoxSize);
        sb.Draw(_ui.Glow, new Rectangle(iconBox.X - 12, iconBox.Y - 12, iconBoxSize + 24, iconBoxSize + 24), elementColor * 0.36f);
        _ui.DrawItemSlot(sb, iconBox, selected: false, elementColor, hovered: true);
        DrawSkillIcon(sb, sk, new Rectangle(iconBox.X + 7, iconBox.Y + 7, iconBoxSize - 14, iconBoxSize - 14), Color.White);

        int textX = tx + pad + titleTextOffset;
        int textY = cy;
        for (int i = 0; i < titleLines.Count; i++)
        {
            _font.Draw(sb, titleLines[i], new Vector2(textX, textY), AmazoniaUiTheme.AmberBright, 0.54f);
            textY += 20;
        }
        _font.Draw(sb, subtitle, new Vector2(textX, textY + 1), AmazoniaUiTheme.TextSubtle, 0.40f);

        var tagSize = _font.Measure(statusBadge, 0.35f);
        var tagRect = new Rectangle(textX, textY + 18, (int)tagSize.X + 12, 16);
        sb.Draw(_pixel, tagRect, statusColor * 0.16f);
        _ui.DrawRectBorder(sb, tagRect, 1, statusColor * 0.65f);
        _font.Draw(sb, statusBadge, new Vector2(tagRect.X + 6, tagRect.Y + 2), statusColor, 0.35f);

        if (sapBadge.Length > 0)
        {
            var sm = _font.Measure(sapBadge, 0.44f);
            _font.Draw(sb, sapBadge, new Vector2(tx + cardW - pad - sm.X, cy + 2), AmazoniaUiTheme.SapBright, 0.44f);
        }

        // 2. ORNATE DIVIDER
        cy += headerH + 8;
        _ui.DrawDivider(sb, tx + pad, cy, innerW, Color.Lerp(AmazoniaUiTheme.AmberFillet, elementColor, 0.50f));
        cy += 8;

        // 3. TECHNICAL STATS BLOCK
        if (_skillStatLines.Count > 0)
        {
            for (int i = 0; i < _skillStatLines.Count; i++)
            {
                var row = _skillStatLines[i];
                Color toneColor = SkillToneColor(row.Tone);
                _ui.DrawStatDiamond(sb, tx + pad + 5, cy + 8, toneColor);
                string label = _text.Get(row.LabelKey);
                if (!string.IsNullOrEmpty(row.ValueText))
                {
                    var vm = _font.Measure(row.ValueText, 0.45f);
                    _font.Draw(sb, row.ValueText, new Vector2(tx + pad + 15, cy), toneColor, 0.45f);
                    _font.Draw(sb, label, new Vector2(tx + pad + 15 + vm.X + 6, cy + 1), AmazoniaUiTheme.TextPrimary, 0.43f);
                }
                else
                {
                    _font.Draw(sb, label, new Vector2(tx + pad + 15, cy + 1), toneColor, 0.43f);
                }
                cy += 20;
            }
            cy += 8;
        }

        // 4. "COMO USAR" CALLOUT BOX
        var calloutRect = new Rectangle(tx + pad, cy, innerW, howBoxH);
        Color calloutAccent = isActive ? elementColor : new Color(118, 242, 174);
        sb.Draw(_pixel, calloutRect, new Color(14, 20, 16, 228));
        sb.Draw(_pixel, new Rectangle(calloutRect.X, calloutRect.Y, 3, calloutRect.Height), calloutAccent);
        _ui.DrawRectBorder(sb, calloutRect, 1, calloutAccent * 0.40f);

        int hx = calloutRect.X + 11;
        int hy = calloutRect.Y + 7;
        _font.Draw(sb, _text.Get("ui.skill.how_to_use_title"), new Vector2(hx, hy), calloutAccent, 0.42f);
        hy += 17;
        for (int i = 0; i < howLines.Count; i++)
        {
            _font.Draw(sb, howLines[i], new Vector2(hx, hy), AmazoniaUiTheme.TextPrimary, 0.42f);
            hy += 17;
        }
        cy += howBoxH + 8;

        // 5. SKILL DESCRIPTION
        if (descLines.Count > 0)
        {
            cy += 4;
            for (int i = 0; i < descLines.Count; i++)
            {
                _font.Draw(sb, descLines[i], new Vector2(tx + pad, cy), AmazoniaUiTheme.TextSubtle, 0.42f);
                cy += 17;
            }
        }

        // 6. FOOTER ACTION BAR
        var footerRect = new Rectangle(tx + 2, cardRect.Bottom - footerH - 2, cardW - 4, footerH);
        sb.Draw(_pixel, footerRect, new Color(10, 15, 12, 235));
        sb.Draw(_pixel, new Rectangle(footerRect.X + 10, footerRect.Y, footerRect.Width - 20, 1), AmazoniaUiTheme.AmberFillet * 0.30f);
        _font.Draw(sb, Truncate(footerText, innerW, 0.40f), new Vector2(tx + pad, footerRect.Y + 7), footerColor, 0.40f);
    }

    private static Color SkillToneColor(StatTone tone) => tone switch
    {
        StatTone.Damage => new Color(246, 152, 92),
        StatTone.Time => new Color(146, 212, 240),
        StatTone.Reach => new Color(176, 224, 156),
        StatTone.Bonus => new Color(122, 238, 166),
        StatTone.Penalty => new Color(236, 112, 104),
        _ => AmazoniaUiTheme.AmberBright,
    };

    /// <summary>D10: "Habilidade Ativa", "Habilidade Passiva" (tree), "Modificador", or "Maestria Passiva" (village).</summary>
    private string GetSkillKindLabel(SkillDefinition skill, bool isActive)
    {
        if (isActive)
            return _text.Get("ui.skill.kind_active");
        if (string.Equals(skill.SkillKind, SkillEffectCatalog.ModifierKind, StringComparison.Ordinal))
            return _text.Get("ui.skill.kind_modifier");
        return string.Equals(skill.GrantSource, "village_mastery", StringComparison.OrdinalIgnoreCase)
            ? _text.Get("ui.skill.kind_mastery")
            : _text.Get("ui.skill.kind_passive");
    }

    private string BuildSkillHowToUseText(RpgSessionController rpg, SkillDefinition skill, SkillEffectInfo effect, bool isActive, int equippedSlot)
    {
        if (!isActive)
        {
            if (!effect.IsModifier)
                return _text.Get("ui.skill.how_passive");

            // A modifier names the skills it changes ("Fenda da Serra ou Casca de Rocha").
            _modifierTargetsText.Clear();
            string separator = _text.Get("ui.skill.targets_separator");
            for (int i = 0; i < effect.TargetSkillIds.Count; i++)
            {
                if (i > 0)
                    _modifierTargetsText.Append(separator);
                string id = effect.TargetSkillIds[i];
                _modifierTargetsText.Append(rpg.Data.Skills.TryGetValue(id, out var target) ? target.DisplayName : id);
            }
            return _numbers.Template("ui.skill.how_modifier", _modifierTargetsText.ToString());
        }

        string trigger;
        if (equippedSlot >= 0)
        {
            string keys = _keys.For(HotbarModel.SkillAction(equippedSlot));
            trigger = _numbers.Template("ui.skill.how_press_key", keys);
        }
        else
        {
            trigger = _keys.Hint("ui.skill.how_equip_first", GameAction.Skill1, HotbarModel.SkillAction(HotbarModel.SkillSlotCount - 1));
        }

        string templateKey = effect.Behavior?.ToLowerInvariant() switch
        {
            "line_fissure" => "ui.skill.how_line_fissure",
            "self_shield" => "ui.skill.how_self_shield",
            "stealth_veil" => "ui.skill.how_stealth_veil",
            "projectile" => "ui.skill.how_projectile",
            "dash_strike" => "ui.skill.how_dash_strike",
            "ground_zone" => "ui.skill.how_ground_zone",
            "mark_target" => "ui.skill.how_mark_target",
            // range_meters 0: the burst is centred on the caster, nothing to aim (Estouro de Estilhaços, Aperto da Sucuri).
            "area_slam" when skill.RangeMeters <= 0f => "ui.skill.how_area_self",
            _ => "ui.skill.how_area_slam",
        };
        return _numbers.Template(templateKey, trigger);
    }

    private string FormatSkillBlockReason(string? reason, int requiredLevel, int pointCost) => reason switch
    {
        "level_too_low" => _numbers.Template("ui.skill.reason_level", UiNumberFormat.Integer(requiredLevel)),
        "parent_not_unlocked" => _text.Get("ui.skill.reason_parent"),
        "exclusive_tier_already_chosen" => _text.Get("ui.skill.reason_exclusive"),
        SkillTreeService.NoSkillPointsReason => _text.Get("ui.skill.reason_points"),
        SkillTreeService.InsufficientSkillPointsReason => _numbers.Template("ui.skill.reason_points_cost", UiNumberFormat.Integer(pointCost)),
        _ => _text.Get("ui.skill.status_locked"),
    };

    private readonly System.Text.StringBuilder _modifierTargetsText = new(64);

    private readonly record struct ActiveHudEffectBadge(
        SkillDefinition? Skill,
        ItemDefinition? Item,
        string FallbackIconKey,
        string Title,
        string Description,
        Color Accent,
        float? RemainingSeconds,
        float? TotalDurationSeconds,
        float? ShieldRemaining,
        bool IsPassive,
        int PassiveCount = 0,
        bool IsDebuff = false);

    private readonly List<ActiveHudEffectBadge> _hudEffectBadges = new(8);
}
