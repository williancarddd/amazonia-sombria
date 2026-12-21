using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private TotemTooltipPayload? DrawTotemClassDossier(
        SpriteBatch sb,
        RpgSessionController rpg,
        ClassDefinition cls,
        Color elemColor,
        TotemScreenLayout totem, Point virtualCursor)
    {
        TotemTooltipPayload? tooltip = null;
        var texts = TotemTexts(rpg, cls);

        // -----------------------------------------------------------
        // Card A: Class Identity + Attack Type & Combat Style
        // -----------------------------------------------------------
        var idCard = totem.IdentityCard;
        _ui.DrawSlotFrame(sb, idCard, selected: false, elemColor * 0.72f, recessed: true);

        _ui.DrawIcon(sb, cls.ElementId, new Rectangle(idCard.X + 12, idCard.Y + 10, 26, 26), Color.White);
        _font.Draw(sb, cls.DisplayName, new Vector2(idCard.X + 44, idCard.Y + 10), AmazoniaUiTheme.AmberBright, 0.56f);

        // Power scaling attribute pill on top-right
        string powerAttr = texts.PowerLabel;
        var pm = _font.Measure(powerAttr, 0.39f);
        var powerPill = new Rectangle(idCard.Right - (int)pm.X - 24, idCard.Y + 10, (int)pm.X + 14, 22);
        sb.Draw(_pixel, powerPill, elemColor * 0.22f);
        _ui.DrawRectBorder(sb, powerPill, 1, elemColor * 0.85f);
        _font.Draw(sb, powerAttr, new Vector2(powerPill.X + 7, powerPill.Y + 4), Color.Lerp(elemColor, Color.White, 0.45f), 0.39f);

        _font.Draw(sb, Truncate(texts.LoreQuote, idCard.Width - 24, 0.40f),
            new Vector2(idCard.X + 12, idCard.Y + 40), AmazoniaUiTheme.TextPrimary, 0.40f);

        sb.Draw(_pixel, new Rectangle(idCard.X + 12, idCard.Y + 62, idCard.Width - 24, 1), elemColor * 0.35f);

        // Attack type row (read from currently previewed weapon's CombatRange + style)
        ItemDefinition? activeWeapon = _totemPreviewWeaponId is not null && rpg.Data.Items.TryGetValue(_totemPreviewWeaponId, out var aw) ? aw : null;
        bool isRanged = string.Equals(activeWeapon?.CombatRange, "ranged", StringComparison.OrdinalIgnoreCase);
        string rangeText = CombatRangeLabel(activeWeapon?.CombatRange);
        Color rangeColor = isRanged ? new Color(112, 214, 244) : new Color(240, 178, 108);

        string atkLabel = _totemAttackTypeLabel ??= _numbers.Template("ui.format.label_colon", _text.Get("ui.totem.attack_type_label"));
        _font.Draw(sb, atkLabel, new Vector2(idCard.X + 12, idCard.Y + 72), AmazoniaUiTheme.TextSubtle, 0.41f);
        float afterLabelX = idCard.X + 14 + _font.Measure(atkLabel, 0.41f).X;

        var rangePill = new Rectangle((int)afterLabelX, idCard.Y + 69, (int)_font.Measure(rangeText, 0.40f).X + 16, 22);
        sb.Draw(_pixel, rangePill, rangeColor * 0.18f);
        _ui.DrawRectBorder(sb, rangePill, 1, rangeColor * 0.85f);
        _font.Draw(sb, rangeText, new Vector2(rangePill.X + 8, rangePill.Y + 3), rangeColor, 0.40f);

        string attackTip = isRanged
            ? _keys.Hint("ui.totem.attack_tip_ranged", GameAction.MarkTarget)
            : _keys.Hint("ui.totem.attack_tip_melee", GameAction.Dodge, GameAction.Jump);
        int tipX = rangePill.Right + 10;
        int tipRoom = idCard.Right - tipX - 10;
        if (tipRoom > 40)
            _font.Draw(sb, Truncate(attackTip, tipRoom, 0.37f), new Vector2(tipX, idCard.Y + 73), AmazoniaUiTheme.TextSubtle, 0.37f);

        // -----------------------------------------------------------
        // Card B: Equipment Types of this Class (Interactive!)
        // -----------------------------------------------------------
        var equipCard = totem.EquipCard;
        _ui.DrawSlotFrame(sb, equipCard, selected: false, new Color(96, 114, 92, 200), recessed: true);
        _font.Draw(sb, _text.Get("ui.totem.equip_title"), new Vector2(equipCard.X + 12, equipCard.Y + 8), AmazoniaUiTheme.AmberBright, 0.45f);

        string tryHint = _text.Get("ui.totem.equip_click_hint");
        var thm = _font.Measure(tryHint, 0.36f);
        _font.Draw(sb, tryHint, new Vector2(equipCard.Right - thm.X - 12, equipCard.Y + 10), AmazoniaUiTheme.TextSubtle, 0.36f);

        var weapons = GetClassWeapons(rpg, cls);
        for (int i = 0; i < weapons.Length; i++)
        {
            var wep = weapons[i];
            var chip = totem.WeaponChip(i, weapons.Length);
            bool active = string.Equals(wep.Id, _totemPreviewWeaponId, StringComparison.Ordinal);
            bool hovered = chip.Contains(virtualCursor);
            Color rarityCol = GetRarityColor(wep.Rarity);
            _ui.DrawSlotFrame(sb, chip, active || hovered, active ? AmazoniaUiTheme.AmberBright : rarityCol * 0.8f, recessed: !active);

            DrawItemIcon(sb, wep, broken: false, new Rectangle(chip.X + 6, chip.Y + 5, 28, 28), Color.White);
            int wtx = chip.X + 38;
            int wtw = chip.Right - wtx - 6;
            _font.Draw(sb, Truncate(wep.DisplayName, wtw, 0.38f), new Vector2(wtx, chip.Y + 5),
                active ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.38f);

            _font.Draw(sb, Truncate(texts.WeaponTags[i], wtw, 0.33f), new Vector2(wtx, chip.Y + 21), rarityCol, 0.33f);

            if (hovered)
                tooltip = TotemItemTooltip(rpg, wep, cls);
        }

        // Row 2 of Equipment card: Veste & Talismã (clickable to try on the live hero!)
        var outfits = GetUniversalSlotItems(rpg, "outfit");
        var talismans = GetUniversalSlotItems(rpg, "talisman");
        ItemDefinition? wornOutfit = _totemPreviewOutfitIndex >= 0 && _totemPreviewOutfitIndex < outfits.Length ? outfits[_totemPreviewOutfitIndex] : null;
        ItemDefinition? wornTalisman = _totemPreviewTalismanIndex >= 0 && _totemPreviewTalismanIndex < talismans.Length ? talismans[_totemPreviewTalismanIndex] : null;

        var outfitChip = totem.OtherSlotChip(0);
        bool outfitHover = outfitChip.Contains(virtualCursor);
        _ui.DrawSlotFrame(sb, outfitChip, wornOutfit is not null || outfitHover, AmazoniaUiTheme.MossMuted * 0.75f, recessed: wornOutfit is null);
        if (wornOutfit is not null)
            DrawItemIcon(sb, wornOutfit, broken: false, new Rectangle(outfitChip.X + 6, outfitChip.Y + 4, 22, 22), Color.White);
        else
            _ui.DrawIcon(sb, "outfit", new Rectangle(outfitChip.X + 6, outfitChip.Y + 4, 22, 22), AmazoniaUiTheme.TextSubtle);
        string outfitLabel = TryOnLabel(ref _totemOutfitLabel, "ui.slot.outfit", wornOutfit);
        _font.Draw(sb, Truncate(outfitLabel, outfitChip.Width - 36, 0.36f),
            new Vector2(outfitChip.X + 32, outfitChip.Y + 8),
            wornOutfit is not null ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, 0.36f);
        if (outfitHover)
        {
            tooltip = wornOutfit is not null
                ? TotemItemTooltip(rpg, wornOutfit, cls)
                : new TotemTooltipPayload(_text.Get("ui.slot.outfit"), _text.Get("ui.totem.slot_outfit_tip"), AmazoniaUiTheme.MossMuted);
        }

        var talismanChip = totem.OtherSlotChip(1);
        bool talismanHover = talismanChip.Contains(virtualCursor);
        _ui.DrawSlotFrame(sb, talismanChip, wornTalisman is not null || talismanHover, AmazoniaUiTheme.AmberFillet * 0.75f, recessed: wornTalisman is null);
        if (wornTalisman is not null)
            DrawItemIcon(sb, wornTalisman, broken: false, new Rectangle(talismanChip.X + 6, talismanChip.Y + 4, 22, 22), Color.White);
        else
            _ui.DrawIcon(sb, "talisman", new Rectangle(talismanChip.X + 6, talismanChip.Y + 4, 22, 22), AmazoniaUiTheme.TextSubtle);
        string talismanLabel = TryOnLabel(ref _totemTalismanLabel, "ui.slot.talisman", wornTalisman);
        _font.Draw(sb, Truncate(talismanLabel, talismanChip.Width - 36, 0.36f),
            new Vector2(talismanChip.X + 32, talismanChip.Y + 8),
            wornTalisman is not null ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, 0.36f);
        if (talismanHover)
        {
            tooltip = wornTalisman is not null
                ? TotemItemTooltip(rpg, wornTalisman, cls)
                : new TotemTooltipPayload(_text.Get("ui.slot.talisman"), _text.Get("ui.totem.slot_talisman_tip"), AmazoniaUiTheme.AmberFillet);
        }

        // -----------------------------------------------------------
        // Card C: Smoothly Animated Attribute Bars
        // -----------------------------------------------------------
        var statsCard = totem.StatsCard;
        _ui.DrawSlotFrame(sb, statsCard, selected: false, new Color(96, 114, 92, 200), recessed: true);
        _font.Draw(sb, _text.Get("ui.totem.stats_title"), new Vector2(statsCard.X + 12, statsCard.Y + 6), AmazoniaUiTheme.AmberBright, 0.44f);

        int colW = (statsCard.Width - 36) / 2;
        int leftColX = statsCard.X + 12;
        int rightColX = leftColX + colW + 12;
        int row0Y = statsCard.Y + 28;
        const int rowStep = 19;

        DrawTotemStatBar(sb, leftColX, row0Y, colW, _text.Get("ui.hud.vitality"), _totemDispHealth, 130f, AmazoniaUiTheme.BloodBright, isPrimary: false);
        DrawTotemStatBar(sb, rightColX, row0Y, colW, _text.Get("ui.hud.sap"), _totemDispSap, 100f, AmazoniaUiTheme.SapBright, isPrimary: false);
        DrawTotemStatBar(sb, leftColX, row0Y + rowStep, colW, _text.Get("ui.attr.strength"), _totemDispStr, 12f, new Color(224, 152, 82), isPrimary: cls.PowerWeightStrength > 0f);
        DrawTotemStatBar(sb, rightColX, row0Y + rowStep, colW, _text.Get("ui.attr.dexterity"), _totemDispDex, 12f, new Color(164, 214, 118), isPrimary: cls.PowerWeightDexterity > 0f);
        DrawTotemStatBar(sb, leftColX, row0Y + rowStep * 2, colW, _text.Get("ui.attr.vitality"), _totemDispVit, 12f, new Color(214, 114, 102), isPrimary: cls.PowerWeightVitality > 0f);
        DrawTotemStatBar(sb, rightColX, row0Y + rowStep * 2, colW, _text.Get("ui.attr.spirit"), _totemDispSpi, 12f, new Color(128, 198, 236), isPrimary: cls.PowerWeightSpirit > 0f);

        // -----------------------------------------------------------
        // Card D: Interactive Signature Skills (Click to Preview!)
        // -----------------------------------------------------------
        var skillsCard = totem.SkillsCard;
        _ui.DrawSlotFrame(sb, skillsCard, selected: false, elemColor * 0.65f, recessed: true);
        _font.Draw(sb, _text.Get("ui.totem.skills_title"), new Vector2(skillsCard.X + 12, skillsCard.Y + 7), AmazoniaUiTheme.AmberBright, 0.45f);

        string skHint = _text.Get("ui.totem.skills_click_hint");
        var shm = _font.Measure(skHint, 0.36f);
        _font.Draw(sb, skHint, new Vector2(skillsCard.Right - shm.X - 12, skillsCard.Y + 9), AmazoniaUiTheme.TextSubtle, 0.36f);

        var sigSkills = GetClassSignatureSkills(rpg, cls);
        for (int i = 0; i < sigSkills.Length; i++)
        {
            var (node, sk) = sigSkills[i];
            var chip = totem.SkillChip(i, sigSkills.Length);
            bool active = _totemVfxIsSkill && i == _totemSelectedSkillIdx && _totemVfxElapsed < _totemVfxDuration + 0.5f;
            bool hovered = chip.Contains(virtualCursor);

            _ui.DrawSlotFrame(sb, chip, active || hovered, active ? elemColor : elemColor * 0.65f, recessed: !active);
            DrawSkillIcon(sb, sk, new Rectangle(chip.X + 7, chip.Y + 7, 30, 30), Color.White);

            int sx = chip.X + 42;
            int sw = chip.Right - sx - 6;
            _font.Draw(sb, Truncate(sk.DisplayName, sw, 0.38f), new Vector2(sx, chip.Y + 7),
                active || hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.38f);

            string beh = GetSkillBehaviorShortLabel(rpg.SkillEffects.Get(sk.Id).Behavior);
            _font.Draw(sb, Truncate(beh, sw, 0.34f), new Vector2(sx, chip.Y + 24), Color.Lerp(elemColor, Color.White, 0.35f), 0.34f);

            _font.Draw(sb, Truncate(texts.SkillMeta[i], chip.Width - 14, 0.33f), new Vector2(chip.X + 7, chip.Bottom - 18), AmazoniaUiTheme.TextSubtle, 0.33f);

            if (hovered)
                tooltip = TotemSkillTooltip(rpg, sk, node, elemColor);
        }

        return tooltip;
    }

    private string? _totemAttackTypeLabel;
    private (string? ItemId, string? Text) _totemOutfitLabel;
    private (string? ItemId, string? Text) _totemTalismanLabel;

    /// <summary>"Veste: name" for the piece being tried on (or the try-on prompt), rebuilt only when the piece changes.</summary>
    private string TryOnLabel(ref (string? ItemId, string? Text) cache, string slotKey, ItemDefinition? worn)
    {
        if (cache.Text is null || !string.Equals(cache.ItemId, worn?.Id, StringComparison.Ordinal))
        {
            cache = (worn?.Id, _numbers.Template("ui.stat.label_value", _text.Get(slotKey),
                worn?.DisplayName ?? _text.Get("ui.totem.slot_any_try")));
        }
        return cache.Text!;
    }

    private void DrawTotemStatBar(
        SpriteBatch sb,
        int x,
        int y,
        int width,
        string label,
        float value,
        float maxValue,
        Color barColor,
        bool isPrimary)
    {
        int labelW = 78;
        int valW = 34;
        int barX = x + labelW;
        int barW = Math.Max(36, width - labelW - valW - 8);

        if (isPrimary)
            _ui.DrawStatDiamond(sb, x + 4, y + 7, AmazoniaUiTheme.AmberBright);

        _font.Draw(sb, Truncate(label, labelW - 10, 0.38f),
            new Vector2(x + (isPrimary ? 11 : 0), y + 1),
            isPrimary ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.38f);

        var track = new Rectangle(barX, y + 4, barW, 8);
        sb.Draw(_pixel, track, new Color(14, 20, 16, 235));
        _ui.DrawRectBorder(sb, track, 1, new Color(56, 70, 58, 210));

        float ratio = Math.Clamp(value / MathF.Max(1f, maxValue), 0f, 1f);
        int fillW = Math.Max(1, (int)MathF.Round((barW - 2) * ratio));
        sb.Draw(_pixel, new Rectangle(track.X + 1, track.Y + 1, fillW, track.Height - 2), barColor);
        sb.Draw(_pixel, new Rectangle(track.X + 1, track.Y + 1, fillW, 2), Color.Lerp(barColor, Color.White, 0.35f));

        string num = UiNumberFormat.Whole(value);
        _font.Draw(sb, num, new Vector2(track.Right + 6, y + 1), isPrimary ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.39f);
    }

    // Keys named inside each guide card body, in template order ({0}, {1}, ...).
    private static readonly GameAction[] GuidePathsKeys = [GameAction.ToggleSkillTree];
    private static readonly GameAction[] GuideCombatKeys =
    [
        GameAction.MoveClick, GameAction.Attack, GameAction.Skill1, GameAction.Skill7,
        GameAction.MarkTarget, GameAction.Sprint, GameAction.Dodge, GameAction.Jump,
    ];
    private static readonly GameAction[] GuideGearKeys = [GameAction.ToggleBag];
    private static readonly GameAction[] GuideWorldKeys =
        [GameAction.QuickHealHealth, GameAction.QuickHealSap, GameAction.RiteOfAshes, GameAction.ToggleJournal];

    private static GameAction[] GuideBodyKeys(int card) => card switch
    {
        0 => GuidePathsKeys,
        1 => GuideCombatKeys,
        2 => GuideGearKeys,
        _ => GuideWorldKeys,
    };

    private static readonly (string TitleKey, string BodyKey, string IconKey, Color Accent)[] GuideCards =
    [
        ("ui.totem.guide.paths_title", "ui.totem.guide.paths_body", "stone", new Color(214, 168, 92)),
        ("ui.totem.guide.combat_title", "ui.totem.guide.combat_body", "animals", new Color(224, 124, 88)),
        ("ui.totem.guide.gear_title", "ui.totem.guide.gear_body", "flora", new Color(122, 198, 126)),
        ("ui.totem.guide.world_title", "ui.totem.guide.world_body", "seasons", new Color(102, 194, 224)),
    ];

    private readonly record struct GuideKeyCell(string KeyLabel, string ShortLabel, string DescKey, Color Accent, string TooltipTitle);

    private GuideKeyCell[]? _guideKeyCells;
    private int _guideKeyCellsVersion = -1;

    /// <summary>The guide's key strip: labels from the live bindings, rebuilt only when a binding changes.</summary>
    private GuideKeyCell[] GuideKeyCells()
    {
        if (_guideKeyCells is not null && _guideKeyCellsVersion == _keys.BindingsVersion)
            return _guideKeyCells;

        (string KeyLabel, string ShortLabel, string DescKey, Color Accent)[] keys =
        [
            (_keys.Hint("ui.keys.move_cluster", GameAction.MoveUp, GameAction.MoveLeft, GameAction.MoveDown, GameAction.MoveRight),
                _text.Get("ui.manual.short.move"), "ui.manual.move_desc", new Color(138, 206, 146)),
            (_keys.For(GameAction.Dodge), _text.Get("ui.manual.short.dodge"), "ui.manual.dodge_desc", new Color(138, 206, 146)),
            (_keys.For(GameAction.Jump), _text.Get("ui.manual.short.jump"), "ui.manual.jump_desc", new Color(138, 206, 146)),
            (_keys.For(GameAction.Attack), _text.Get("ui.manual.short.attack"), "ui.manual.attack_desc", new Color(234, 152, 92)),
            (_keys.Hint("ui.keys.skills_cluster", GameAction.Skill1, UI.Hud.HotbarModel.SkillAction(UI.Hud.HotbarModel.SkillSlotCount - 1)),
                _text.Get("ui.manual.short.skills"), "ui.manual.skills_desc", new Color(234, 152, 92)),
            (_keys.For(GameAction.MarkTarget), _text.Get("ui.manual.short.mark_target"), "ui.manual.mark_target_desc", new Color(234, 152, 92)),
            (_keys.Hint("ui.keys.pair", GameAction.QuickHealHealth, GameAction.QuickHealSap), _text.Get("ui.manual.short.extracts"), "ui.manual.extracts_desc", new Color(234, 152, 92)),
            (_keys.For(GameAction.Interact), _text.Get("ui.manual.short.interact"), "ui.manual.interact_desc", new Color(116, 198, 224)),
            (_keys.For(GameAction.ToggleBag), _text.Get("ui.manual.short.bag"), "ui.manual.bag_desc", new Color(116, 198, 224)),
            (_keys.For(GameAction.ToggleSkillTree), _text.Get("ui.panel.skill_tree"), "ui.manual.tree_desc", new Color(116, 198, 224)),
            (_keys.For(GameAction.RiteOfAshes), _text.Get("ui.manual.short.ash_rite"), "ui.manual.ash_rite_desc", new Color(116, 198, 224)),
        ];

        var cells = new GuideKeyCell[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            cells[i] = new GuideKeyCell(k.KeyLabel, k.ShortLabel, k.DescKey, k.Accent,
                _numbers.Template("ui.totem.key_tooltip_title", k.ShortLabel, k.KeyLabel));
        }
        _guideKeyCells = cells;
        _guideKeyCellsVersion = _keys.BindingsVersion;
        return cells;
    }

    private TotemTooltipPayload? DrawTotemMechanicsGuide(SpriteBatch sb, TotemScreenLayout totem, Point virtualCursor)
    {
        var cards = GuideCards;
        for (int i = 0; i < cards.Length; i++)
        {
            var card = totem.GuideCard(i);
            var c = cards[i];
            _ui.DrawSlotFrame(sb, card, selected: false, c.Accent * 0.80f, recessed: true);
            sb.Draw(_pixel, new Rectangle(card.X + 2, card.Y + 2, card.Width - 4, 3), c.Accent * 0.85f);

            _ui.DrawIcon(sb, c.IconKey, new Rectangle(card.X + 14, card.Y + 14, 30, 30), Color.White);
            _font.Draw(sb, _text.Get(c.TitleKey), new Vector2(card.X + 52, card.Y + 18), AmazoniaUiTheme.AmberBright, 0.54f);
            _ui.DrawDivider(sb, card.X + 14, card.Y + 50, card.Width - 28, c.Accent * 0.55f);
            DrawWrappedText(sb, _keys.Hint(c.BodyKey, GuideBodyKeys(i)), card.X + 16, card.Y + 60, card.Width - 32, AmazoniaUiTheme.TextPrimary, 0.41f);
        }

        // Bottom controls quick-reference bar: every key label comes from the live bindings.
        var strip = totem.GuideControls;
        _ui.DrawSlotFrame(sb, strip, selected: false, AmazoniaUiTheme.AmberFillet * 0.65f, recessed: true);
        _font.Draw(sb, _text.Get("ui.totem.guide.controls_title"), new Vector2(strip.X + 14, strip.Y + 8), AmazoniaUiTheme.AmberBright, 0.44f);

        var keys = GuideKeyCells();

        TotemTooltipPayload? hoveredTip = null;
        int gap = 8;
        int innerW = strip.Width - 28;
        int cellW = (innerW - gap * (keys.Length - 1)) / keys.Length;
        for (int i = 0; i < keys.Length; i++)
        {
            var k = keys[i];
            var capRect = new Rectangle(strip.X + 14 + i * (cellW + gap), strip.Y + 34, cellW, 30);
            bool hovered = capRect.Contains(virtualCursor);
            _ui.DrawKeyCap(sb, _font, capRect, k.KeyLabel, bound: true, hovered: hovered, k.Accent);

            var captionRect = new Rectangle(capRect.X - 2, capRect.Bottom + 3, capRect.Width + 4, 18);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, k.ShortLabel, captionRect,
                hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, maxScale: 0.34f, minScale: 0.25f, shadow: false);

            if (hovered)
                hoveredTip = new TotemTooltipPayload(k.TooltipTitle, _text.Get(k.DescKey), k.Accent);
        }

        return hoveredTip;
    }

}
