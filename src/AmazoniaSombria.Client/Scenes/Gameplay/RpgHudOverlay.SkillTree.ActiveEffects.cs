using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private readonly List<ActiveStatusEffect> _activeEffectScratch = new(8);
    private readonly List<string> _passiveSkillScratch = new(16);
    private readonly System.Text.StringBuilder _passiveGroupText = new(256);
    private int _passiveGroupCountShown = -1;
    private string _passiveGroupCountText = string.Empty;

    /// <summary>
    /// Centered queue of active character effects above the compact HUD (most time left first), then ONE grouped badge
    /// for every unlocked passive, modifier and mastery (V61: a full tree holds up to eight of them), up to eight columns.
    /// Each timed icon disappears as soon as its effect expires. The badge lists are reused frame to frame; the grouped
    /// badge's name list is only built while it is hovered.
    /// </summary>
    private void DrawActiveEffectsStrip(SpriteBatch sb, RpgSessionController rpg, float uiWidth, float uiHeight, Point virtualCursor)
    {
        _hudEffectBadges.Clear();

        // 1. Active temporary status effects (Shield, Invisible, HoT extracts, Slow, Stun, Marked, Shocked)
        _activeEffectScratch.Clear();
        var activeEffects = rpg.PlayerActor.StatusEffects.Active;
        for (int i = 0; i < activeEffects.Count; i++)
        {
            if (activeEffects[i].RemainingSeconds > 0f)
                _activeEffectScratch.Add(activeEffects[i]);
        }
        // Sort is not stable, so ties break on kind and source to keep badges from swapping places frame to frame.
        _activeEffectScratch.Sort(static (a, b) =>
        {
            int byTimeLeft = (b.RemainingSeconds / Math.Max(0.01f, b.TotalDurationSeconds))
                .CompareTo(a.RemainingSeconds / Math.Max(0.01f, a.TotalDurationSeconds));
            if (byTimeLeft != 0)
                return byTimeLeft;
            int byKind = a.Kind.CompareTo(b.Kind);
            return byKind != 0 ? byKind : string.CompareOrdinal(a.SourceId, b.SourceId);
        });

        foreach (var fx in _activeEffectScratch)
        {
            SkillDefinition? srcSkill = !string.IsNullOrEmpty(fx.SourceId) && rpg.Data.Skills.TryGetValue(fx.SourceId, out var sk) ? sk : null;
            ItemDefinition? srcItem = srcSkill is null && !string.IsNullOrEmpty(fx.SourceId) && rpg.Data.Items.TryGetValue(fx.SourceId, out var it) ? it : null;

            bool isDebuff = IsDebuff(fx.Kind);
            string title = srcSkill?.DisplayName ?? srcItem?.DisplayName ?? GetStatusEffectFallbackName(fx.Kind);
            string desc = srcSkill?.Description ?? srcItem?.Description ?? GetStatusEffectFallbackDescription(fx.Kind);
            Color accent = isDebuff
                ? new Color(224, 68, 68)
                : srcSkill is not null
                    ? ResolveElementColor(rpg, srcSkill.ElementId)
                    : GetStatusEffectAccent(fx.Kind);
            string fallbackIcon = GetStatusEffectFallbackIcon(fx.Kind);
            float? shieldRem = fx.Kind == StatusEffectKind.Shield ? fx.Magnitude : null;

            _hudEffectBadges.Add(new ActiveHudEffectBadge(
                srcSkill, srcItem, fallbackIcon, title, desc, accent,
                fx.RemainingSeconds, fx.TotalDurationSeconds, shieldRem, IsPassive: false,
                IsDebuff: isDebuff));
        }

        // 2. One grouped badge for every unlocked passive / modifier skill (tree passives, modifiers, masteries), in id order
        CollectUnlockedPassiveSkills(rpg);
        if (_passiveSkillScratch.Count > 0)
        {
            string elementId = rpg.PlayerActor.ClassDef?.ElementId
                ?? (rpg.Data.Skills.TryGetValue(_passiveSkillScratch[0], out var first) ? first.ElementId : string.Empty);
            Color accent = Color.Lerp(ResolveElementColor(rpg, elementId), new Color(118, 242, 174), 0.35f);
            _hudEffectBadges.Add(new ActiveHudEffectBadge(
                null, null, elementId, _text.Get("ui.status.passives_group_title"), string.Empty, accent,
                RemainingSeconds: null, TotalDurationSeconds: null, ShieldRemaining: null, IsPassive: true,
                PassiveCount: _passiveSkillScratch.Count));
        }

        if (_hudEffectBadges.Count == 0)
            return;

        const int tileSize = 32;
        const int gap = 4;
        const int maxColumns = 8;
        int rowCount = (int)Math.Ceiling(_hudEffectBadges.Count / (float)maxColumns);
        int columns = Math.Min(maxColumns, _hudEffectBadges.Count);
        int gridWidth = (columns * tileSize) + ((columns - 1) * gap);
        int leftX = (int)MathF.Round((uiWidth - gridWidth) * 0.5f);
        int hudTop = (int)uiHeight - CompactHudHeight - CompactHudBottom;
        int topY = hudTop - 8 - (rowCount * tileSize) - ((rowCount - 1) * gap);

        ActiveHudEffectBadge? hoveredBadge = null;
        Rectangle hoveredRect = Rectangle.Empty;
        bool allowHover = rpg.ActiveModal == RpgModalKind.None;

        for (int i = 0; i < _hudEffectBadges.Count; i++)
        {
            var badge = _hudEffectBadges[i];
            int col = i % maxColumns;
            int row = i / maxColumns;
            int bx = leftX + col * (tileSize + gap);
            int by = topY + row * (tileSize + gap);
            var rect = new Rectangle(bx, by, tileSize, tileSize);

            bool hovered = allowHover && rect.Contains(virtualCursor);
            if (hovered)
            {
                hoveredBadge = badge;
                hoveredRect = rect;
            }

            // Subtle active glow halo + carved dark frame
            sb.Draw(_ui.Glow, new Rectangle(rect.X - 6, rect.Y - 6, rect.Width + 12, rect.Height + 12), badge.Accent * (hovered ? 0.36f : 0.22f));
            sb.Draw(_pixel, rect, new Color(10, 15, 12, 224));
            _ui.DrawRectBorder(sb, rect, hovered ? 2 : 1, badge.Accent * (hovered ? 1.0f : 0.85f));

            if (badge.IsDebuff)
                sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, 2), new Color(224, 68, 68));

            var iconRect = new Rectangle(rect.X + 4, rect.Y + 4, rect.Width - 8, rect.Height - 8);
            if (badge.Skill is not null)
                DrawSkillIcon(sb, badge.Skill, iconRect, Color.White);
            else if (badge.Item is not null)
                DrawItemIcon(sb, badge.Item, broken: false, iconRect, Color.White);
            else
                _ui.DrawIcon(sb, badge.FallbackIconKey, iconRect, Color.White);

            if (badge.RemainingSeconds is { } rem && badge.TotalDurationSeconds is { } total && total > 0.01f)
            {
                // Elapsed countdown veil sweeping down from the top
                float elapsedFrac = Math.Clamp(1f - rem / total, 0f, 1f);
                int veilH = (int)((rect.Height - 2) * elapsedFrac);
                if (veilH > 0)
                    sb.Draw(_pixel, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, veilH), new Color(4, 7, 6, 155));

                // Remaining seconds pill at bottom-center
                string timerText = rem < 10f
                    ? _numbers.SecondsFixed1(rem)
                    : _numbers.Seconds(MathF.Ceiling(rem));
                var tm = _font.Measure(timerText, 0.28f);
                var pill = new Rectangle(rect.X + 2, rect.Bottom - 11, rect.Width - 4, 10);
                sb.Draw(_pixel, pill, new Color(6, 10, 8, 205));
                _font.Draw(sb, timerText, new Vector2(rect.Center.X - tm.X * 0.5f, rect.Bottom - 11), AmazoniaUiTheme.AmberBright, 0.28f);
            }
            else if (badge.IsPassive)
            {
                // How many passives the group holds, in the bottom-right corner
                string count = PassiveGroupCountText(badge.PassiveCount);
                var cm = _font.Measure(count, 0.28f);
                var pRect = new Rectangle(rect.Right - (int)cm.X - 5, rect.Bottom - 12, (int)cm.X + 4, 11);
                sb.Draw(_pixel, pRect, new Color(8, 14, 11, 220));
                _ui.DrawRectBorder(sb, pRect, 1, badge.Accent * 0.75f);
                _font.Draw(sb, count, new Vector2(pRect.X + 2, pRect.Y), badge.Accent, 0.28f);
            }
        }

        if (hoveredBadge is { } hb)
        {
            if (hb.IsPassive)
                hb = hb with { Description = BuildPassiveGroupDescription(rpg) };
            DrawActiveEffectTooltip(sb, hb, hoveredRect, uiWidth, uiHeight);
        }
    }

    /// <summary>Refills <see cref="_passiveSkillScratch"/> with the unlocked passive and modifier skills, in id order.</summary>
    private void CollectUnlockedPassiveSkills(RpgSessionController rpg)
    {
        _passiveSkillScratch.Clear();
        if (rpg.PlayerActor.Abilities is not { } abilities)
            return;

        foreach (string skillId in abilities.UnlockedSkills)
        {
            if (rpg.Data.Skills.TryGetValue(skillId, out var sk) &&
                (string.Equals(sk.SkillKind, SkillEffectCatalog.PassiveKind, StringComparison.Ordinal) ||
                 string.Equals(sk.SkillKind, SkillEffectCatalog.ModifierKind, StringComparison.Ordinal)))
            {
                _passiveSkillScratch.Add(skillId);
            }
        }
        _passiveSkillScratch.Sort(StringComparer.Ordinal);
    }

    private string PassiveGroupCountText(int count)
    {
        if (count != _passiveGroupCountShown)
        {
            _passiveGroupCountShown = count;
            _passiveGroupCountText = UiNumberFormat.Integer(count);
        }
        return _passiveGroupCountText;
    }

    /// <summary>Names of the grouped passives ("Basalto Vivo · Pisada Funda · …"), built only while the badge is hovered.</summary>
    private string BuildPassiveGroupDescription(RpgSessionController rpg)
    {
        _passiveGroupText.Clear();
        string separator = _text.Get("ui.format.list_separator");
        foreach (string skillId in _passiveSkillScratch)
        {
            if (!rpg.Data.Skills.TryGetValue(skillId, out var sk))
                continue;
            if (_passiveGroupText.Length > 0)
                _passiveGroupText.Append(separator);
            _passiveGroupText.Append(sk.DisplayName);
        }
        return _passiveGroupText.ToString();
    }

    private void DrawActiveEffectTooltip(SpriteBatch sb, ActiveHudEffectBadge badge, Rectangle anchor, float uiWidth, float uiHeight)
    {
        const int cardW = 264;
        const int pad = 10;
        const int innerW = cardW - pad * 2;

        string subLine;
        if (badge.RemainingSeconds is { } rem)
        {
            subLine = badge.ShieldRemaining is { } sh
                ? _numbers.Template("ui.status.shield_line", _text.Get("ui.skill.stat_shield"), UiNumberFormat.Whole(MathF.Ceiling(sh)), _numbers.SecondsFixed1(rem))
                : _numbers.Template("ui.stat.label_value", _text.Get("ui.skill.stat_duration"), _numbers.SecondsFixed1(rem));
        }
        else
        {
            subLine = badge.PassiveCount switch
            {
                <= 0 => _text.Get("ui.status.passive_active"),
                1 => _text.Get("ui.status.passives_group_line_one"),
                _ => _numbers.Template("ui.status.passives_group_line", UiNumberFormat.Integer(badge.PassiveCount)),
            };
        }

        var descLines = WrapText(badge.Description, innerW, 0.40f);
        int cardH = pad + 20 + 18 + (descLines.Count > 0 ? 6 + descLines.Count * 16 : 0) + pad;

        int tx = Math.Clamp(anchor.Center.X - cardW / 2, 14, (int)uiWidth - cardW - 14);
        int ty = anchor.Y - cardH - 8;
        if (ty < 14)
            ty = anchor.Bottom + 8;
        ty = Math.Clamp(ty, 14, (int)uiHeight - cardH - 14);
        var cardRect = new Rectangle(tx, ty, cardW, cardH);

        _ui.DrawTooltipCard(sb, cardRect, badge.Accent);
        int cy = ty + pad;
        _font.Draw(sb, Truncate(badge.Title, innerW, 0.48f), new Vector2(tx + pad, cy), AmazoniaUiTheme.AmberBright, 0.48f);
        cy += 20;
        _font.Draw(sb, subLine, new Vector2(tx + pad, cy), badge.Accent, 0.40f);
        cy += 18;
        if (descLines.Count > 0)
        {
            cy += 6;
            for (int i = 0; i < descLines.Count; i++)
            {
                _font.Draw(sb, descLines[i], new Vector2(tx + pad, cy), AmazoniaUiTheme.TextPrimary, 0.40f);
                cy += 16;
            }
        }
    }

    private string GetStatusEffectFallbackName(StatusEffectKind kind) => kind switch
    {
        StatusEffectKind.Shield => _text.Get("ui.status.shield"),
        StatusEffectKind.Invisible => _text.Get("ui.status.invisible"),
        StatusEffectKind.HealHealthOverTime => _text.Get("ui.status.heal_health"),
        StatusEffectKind.HealSapOverTime => _text.Get("ui.status.heal_sap"),
        StatusEffectKind.Slow => _text.Get("ui.status.slow"),
        StatusEffectKind.Stun => _text.Get("ui.status.stun"),
        StatusEffectKind.Shocked => _text.Get("ui.status.shocked"),
        StatusEffectKind.Weakened => _text.Get("ui.status.weakened"),
        StatusEffectKind.Poisoned => _text.Get("ui.status.poisoned"),
        _ => _text.Get("ui.status.marked"),
    };

    private static bool IsDebuff(StatusEffectKind kind) => kind is
        StatusEffectKind.Slow or
        StatusEffectKind.Stun or
        StatusEffectKind.Marked or
        StatusEffectKind.Shocked or
        StatusEffectKind.Weakened or
        StatusEffectKind.Poisoned;

    private string GetStatusEffectFallbackDescription(StatusEffectKind kind) => kind switch
    {
        StatusEffectKind.Slow => _text.Get("ui.status.slow_desc"),
        StatusEffectKind.Stun => _text.Get("ui.status.stun_desc"),
        StatusEffectKind.Marked => _text.Get("ui.status.marked_desc"),
        StatusEffectKind.Shocked => _text.Get("ui.status.shocked_desc"),
        StatusEffectKind.Weakened => _text.Get("ui.status.weakened_desc"),
        StatusEffectKind.Poisoned => _text.Get("ui.status.poisoned_desc"),
        _ => string.Empty,
    };

    private static Color GetStatusEffectAccent(StatusEffectKind kind) => kind switch
    {
        StatusEffectKind.Shield => AmazoniaUiTheme.AmberBright,
        StatusEffectKind.Invisible => new Color(164, 232, 255),
        StatusEffectKind.HealHealthOverTime => new Color(118, 238, 148),
        StatusEffectKind.HealSapOverTime => AmazoniaUiTheme.SapBright,
        StatusEffectKind.Slow => new Color(238, 152, 86),
        StatusEffectKind.Stun or StatusEffectKind.Marked => new Color(242, 88, 88),
        StatusEffectKind.Shocked => new Color(120, 242, 255),
        StatusEffectKind.Weakened => new Color(212, 108, 178),
        StatusEffectKind.Poisoned => new Color(156, 204, 72),
        _ => AmazoniaUiTheme.AmberBright,
    };

    private static string GetStatusEffectFallbackIcon(StatusEffectKind kind) => kind switch
    {
        StatusEffectKind.HealHealthOverTime => "consumable_health",
        StatusEffectKind.HealSapOverTime => "consumable_sap",
        StatusEffectKind.Invisible => "dead",
        StatusEffectKind.Shield => "stone",
        StatusEffectKind.Shocked => "seasons",
        StatusEffectKind.Poisoned => "flora",
        _ => "talisman",
    };
}
