using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Balance;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private void DrawBagItemTooltip(
        SpriteBatch sb,
        RpgSessionController rpg,
        int quantity,
        int currentDurability,
        ItemDefinition def,
        Rectangle anchorRect,
        bool isEquipped,
        UiViewport viewport,
        int? headerPriceOverride = null,
        string? footerActionOverride = null,
        Color? footerActionColorOverride = null,
        bool anchorToCursor = false,
        Point virtualCursor = default)
    {
        const int cardW = 352;
        const int pad = 14;
        const int innerW = cardW - pad * 2;
        const int iconBoxSize = 52;
        const int titleTextOffset = iconBoxSize + 12;

        Color rarityColor = GetRarityColor(def.Rarity);
        Color titleColor = string.Equals(def.Rarity, "common", StringComparison.OrdinalIgnoreCase)
            ? new Color(242, 228, 188)
            : rarityColor;
        bool broken = def.MaxDurability > 0 && currentDurability <= 0;

        // Top-right Amber price badge (LoL signature: cost pinned top-right beside the item name)
        int headerPriceValue = headerPriceOverride ?? (def.BuyPriceAmber > 0 ? def.BuyPriceAmber : def.SellPriceAmber);
        string headerPriceText = headerPriceValue > 0 ? UiNumberFormat.Integer(headerPriceValue) : string.Empty;
        int priceBlockW = headerPriceText.Length > 0 ? (int)_font.Measure(headerPriceText, 0.52f).X + 24 : 0;
        int titleW = Math.Max(120, innerW - titleTextOffset - priceBlockW);

        string subtitle = _numbers.Template("ui.bag.subtitle", GetRarityLabel(def.Rarity), GetItemCategoryLabel(def, rpg));
        string? metaTag = isEquipped
            ? _text.Get("ui.bag.equipped_tag")
            : def.MaxStack > 1
                ? _numbers.Template("ui.bag.stack_value", _text.Get("ui.bag.stack_label"), UiNumberFormat.Integer(quantity), UiNumberFormat.Integer(def.MaxStack))
                : null;

        var titleLines = WrapText(def.DisplayName, titleW, 0.55f);
        var loreLines = WrapText(_numbers.Template("ui.bag.lore_quote", def.Description), innerW, 0.42f);
        IReadOnlyList<string> brokenLines = broken ? WrapText(_text.Get("ui.bag.broken_detail"), innerW - 16, 0.40f) : [];

        bool isEquipment = string.Equals(def.ItemType, "equipment", StringComparison.OrdinalIgnoreCase);
        WeaponCombatRange combatRange = default;
        bool hasCombatRange = isEquipment && WeaponCombatRangeParser.TryParse(def.CombatRange, out combatRange);
        int equipMetaRows = isEquipment ? (hasCombatRange ? 2 : 1) : 0;
        bool isWearable = EquipmentRules.IsWearableBy(def, rpg.Progression.ClassId);
        string requiredPathName = ResolveRequiredPathName(rpg, def);

        // Live comparison against currently equipped item in the same slot (only when hovering a non-equipped item)
        ItemDefinition? comparedDef = null;
        ItemStack? comparedStack = null;
        bool hasSlotEquipped = false;
        if (!isEquipped &&
            isEquipment &&
            EquipmentSlotParser.TryParse(def.EquipmentSlot, out var targetSlot))
        {
            comparedStack = rpg.Equipment.Get(targetSlot);
            if (comparedStack is not null && rpg.Data.Items.TryGetValue(comparedStack.ItemId, out var cDef))
            {
                hasSlotEquipped = true;
                if (!string.Equals(cDef.Id, def.Id, StringComparison.Ordinal))
                    comparedDef = cDef;
            }
        }

        bool comparedBroken = comparedStack is not null && comparedDef is { MaxDurability: > 0 } && comparedStack.CurrentDurability <= 0;
        ItemStatsPresenter.Collect(def, broken, comparedDef, comparedBroken, _itemStatLines);
        var statRows = _itemStatLines;
        var effectCallout = BuildTooltipEffectCallout(rpg, def, innerW - 18);

        // Pre-calculate exact dynamic height so every section breathes cleanly with zero overflow
        int titleBlockH = titleLines.Count * 20 + 16 + (metaTag is not null ? 18 : 0);
        int headerH = Math.Max(iconBoxSize, titleBlockH);

        int equipMetaBlockH = equipMetaRows > 0 ? equipMetaRows * 20 + 8 : 0;

        int statsBlockH = 0;
        if (statRows.Count > 0)
        {
            statsBlockH = statRows.Count * 20;
            if (comparedDef is not null)
                statsBlockH += 17;
            statsBlockH += 8;
        }

        int effectBlockH = 0;
        if (effectCallout is { } eff)
            effectBlockH = 14 + 17 + eff.BodyLines.Count * 17 + 8;

        int durabilityBlockH = 0;
        if (def.MaxDurability > 0)
        {
            durabilityBlockH = 30;
            if (brokenLines.Count > 0)
                durabilityBlockH += 12 + brokenLines.Count * 16;
            durabilityBlockH += 6;
        }

        int loreBlockH = loreLines.Count > 0 ? 10 + loreLines.Count * 17 + 6 : 0;
        const int footerBarH = 30;

        int cardH = pad + headerH + 16 + equipMetaBlockH + statsBlockH + effectBlockH + durabilityBlockH + loreBlockH + footerBarH + 4;

        // Place beside the hovered slot (or beside the cursor for wide list rows such as the Shop)
        const int gap = 12;
        const int margin = 14;
        int tx;
        int uiWidth = (int)viewport.Width;
        int uiHeight = (int)viewport.Height;
        if (anchorToCursor)
        {
            const int cursorGap = 18;
            tx = virtualCursor.X + cursorGap;
            if (tx + cardW > uiWidth - margin)
                tx = virtualCursor.X - cardW - cursorGap;
        }
        else
        {
            tx = anchorRect.Right + gap;
            if (tx + cardW > uiWidth - margin)
                tx = anchorRect.Left - cardW - gap;
        }
        tx = Math.Clamp(tx, margin, Math.Max(margin, uiWidth - cardW - margin));
        int ty = Math.Clamp(anchorRect.Top - 8, margin, Math.Max(margin, uiHeight - cardH - margin));

        var cardRect = new Rectangle(tx, ty, cardW, cardH);
        _ui.DrawTooltipCard(sb, cardRect, rarityColor);

        // 1. HEADER: framed icon + rarity glow | title + rarity/slot + badge | top-right Amber price
        int cy = ty + pad;
        var iconBox = new Rectangle(tx + pad, cy, iconBoxSize, iconBoxSize);
        sb.Draw(_ui.Glow, new Rectangle(iconBox.X - 12, iconBox.Y - 12, iconBoxSize + 24, iconBoxSize + 24), rarityColor * 0.36f);
        _ui.DrawItemSlot(sb, iconBox, selected: false, rarityColor, hovered: true);
        DrawItemIcon(sb, def, broken, new Rectangle(iconBox.X + 7, iconBox.Y + 7, iconBoxSize - 14, iconBoxSize - 14), Color.White);

        int textX = tx + pad + titleTextOffset;
        int textY = cy;
        for (int i = 0; i < titleLines.Count; i++)
        {
            _font.Draw(sb, titleLines[i], new Vector2(textX, textY), titleColor, 0.55f);
            textY += 20;
        }
        _font.Draw(sb, subtitle, new Vector2(textX, textY + 1), AmazoniaUiTheme.TextSubtle, 0.40f);
        if (def.Tier is { } tier)
        {
            var subSize = _font.Measure(subtitle, 0.40f);
            string tierText = _numbers.Template("ui.tier.badge", TierMapping.ToRoman(tier));
            _font.Draw(sb, tierText, new Vector2(textX + subSize.X + 8, textY + 1), AmazoniaUiTheme.GetTierColor(tier), 0.40f);
        }

        if (metaTag is not null)
        {
            var tagSize = _font.Measure(metaTag, 0.36f);
            var tagRect = new Rectangle(textX, textY + 18, (int)tagSize.X + 12, 16);
            Color tagAccent = isEquipped ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.MossMuted;
            sb.Draw(_pixel, tagRect, tagAccent * 0.16f);
            _ui.DrawRectBorder(sb, tagRect, 1, tagAccent * 0.65f);
            _font.Draw(sb, metaTag, new Vector2(tagRect.X + 6, tagRect.Y + 2), tagAccent, 0.36f);
        }

        if (headerPriceText.Length > 0)
        {
            var pm = _font.Measure(headerPriceText, 0.52f);
            float priceX = tx + cardW - pad - pm.X;
            _font.Draw(sb, headerPriceText, new Vector2(priceX, cy + 1), AmazoniaUiTheme.AmberBright, 0.52f);
            _ui.DrawIcon(sb, "amber", new Rectangle((int)priceX - 19, cy + 1, 16, 16), Color.White);
        }

        // 2. ORNATE DIVIDER
        cy += headerH + 8;
        _ui.DrawDivider(sb, tx + pad, cy, innerW, Color.Lerp(AmazoniaUiTheme.AmberFillet, rarityColor, 0.45f));
        cy += 8;

        // 2.5. EQUIPMENT METADATA: Combat range (melee / ranged) + Required path (D30)
        if (equipMetaRows > 0)
        {
            if (hasCombatRange)
            {
                bool isRanged = combatRange == WeaponCombatRange.Ranged;
                Color rangeColor = isRanged ? new Color(118, 224, 194) : new Color(238, 178, 106);
                string rangeLabel = _numbers.Template("ui.format.label_colon", _text.Get("ui.bag.combat_range_label"));
                string rangeValue = _text.Get(isRanged ? "ui.bag.combat_range.ranged" : "ui.bag.combat_range.melee");

                _ui.DrawStatDiamond(sb, tx + pad + 5, cy + 8, rangeColor);
                var rlm = _font.Measure(rangeLabel, 0.43f);
                _font.Draw(sb, rangeLabel, new Vector2(tx + pad + 15, cy + 1), AmazoniaUiTheme.TextSubtle, 0.43f);
                _font.Draw(sb, rangeValue, new Vector2(tx + pad + 15 + rlm.X + 6, cy), rangeColor, 0.44f);
                cy += 20;
            }

            bool hasClassRestriction = !string.IsNullOrEmpty(def.RequiredClassId);
            Color pathColor = !isWearable
                ? new Color(242, 118, 112)
                : hasClassRestriction
                    ? new Color(138, 226, 152)
                    : new Color(180, 196, 178);
            Color pathLabelColor = isWearable ? AmazoniaUiTheme.TextSubtle : new Color(238, 172, 168);

            if (!isWearable)
                sb.Draw(_pixel, new Rectangle(tx + pad - 2, cy - 1, innerW + 4, 19), new Color(96, 24, 24, 128));

            string pathLabel = _numbers.Template("ui.format.label_colon", _text.Get("ui.bag.path_label"));
            _ui.DrawStatDiamond(sb, tx + pad + 5, cy + 8, pathColor);
            var plm = _font.Measure(pathLabel, 0.43f);
            _font.Draw(sb, pathLabel, new Vector2(tx + pad + 15, cy + 1), pathLabelColor, 0.43f);
            int pathValueMaxW = Math.Max(80, innerW - 15 - (int)plm.X - 6);
            string pathValue = Truncate(requiredPathName, pathValueMaxW, 0.44f);
            _font.Draw(sb, pathValue, new Vector2(tx + pad + 15 + plm.X + 6, cy), pathColor, 0.44f);
            cy += 20;

            sb.Draw(_pixel, new Rectangle(tx + pad, cy + 2, innerW, 1), AmazoniaUiTheme.AmberFillet * 0.24f);
            cy += 8;
        }

        // 3. COLOR-CODED STAT BLOCK (LoL style: colored diamond pip + colored value + stat name + live delta)
        if (statRows.Count > 0)
        {
            if (comparedDef is not null)
            {
                string cmpText = Truncate(_numbers.Template("ui.stat.label_value", _text.Get("ui.bag.compare_prefix"), comparedDef.DisplayName), innerW, 0.37f);
                _font.Draw(sb, cmpText, new Vector2(tx + pad, cy), AmazoniaUiTheme.TextSubtle, 0.37f);
                cy += 17;
            }

            var dimmed = new Color(132, 138, 132);
            Color labelColor = broken ? dimmed : AmazoniaUiTheme.TextPrimary;
            for (int i = 0; i < statRows.Count; i++)
            {
                var row = statRows[i];
                Color accent = broken || row.IsZero ? dimmed : ItemToneColor(row.Tone);
                _ui.DrawStatDiamond(sb, tx + pad + 5, cy + 8, accent);

                var vm = _font.Measure(row.ValueText, 0.46f);
                _font.Draw(sb, row.ValueText, new Vector2(tx + pad + 15, cy), accent, 0.46f);
                _font.Draw(sb, _text.Get(row.LabelKey), new Vector2(tx + pad + 15 + vm.X + 6, cy + 1), labelColor, 0.44f);

                if (row.Delta is { } delta)
                {
                    string deltaText = _numbers.Template("ui.bag.delta", UiNumberFormat.Signed(delta));
                    var dm = _font.Measure(deltaText, 0.42f);
                    _font.Draw(sb, deltaText, new Vector2(tx + cardW - pad - dm.X, cy + 1),
                        delta > 0f ? new Color(118, 226, 136) : new Color(238, 108, 102), 0.42f);
                }

                cy += 20;
            }

            cy += 8;
        }

        // 4. ACTIVE / PASSIVE / RELIC EFFECT CALLOUT BOX (LoL signature highlighted tag)
        if (effectCallout is { } callout)
        {
            int boxH = 14 + 17 + callout.BodyLines.Count * 17;
            var boxRect = new Rectangle(tx + pad, cy, innerW, boxH);
            sb.Draw(_pixel, boxRect, new Color(14, 20, 16, 225));
            sb.Draw(_pixel, new Rectangle(boxRect.X, boxRect.Y, 3, boxRect.Height), callout.AccentColor);
            _ui.DrawRectBorder(sb, boxRect, 1, callout.AccentColor * 0.38f);

            int ex = boxRect.X + 11;
            int ey = boxRect.Y + 7;
            _font.Draw(sb, callout.Header, new Vector2(ex, ey), callout.AccentColor, 0.42f);
            ey += 17;
            for (int i = 0; i < callout.BodyLines.Count; i++)
            {
                _font.Draw(sb, callout.BodyLines[i], new Vector2(ex, ey), callout.BodyColor, 0.43f);
                ey += 17;
            }

            cy += boxH + 8;
        }

        // 5. SEGMENTED DURABILITY GAUGE + BROKEN ALERT
        if (def.MaxDurability > 0)
        {
            float dRatio = Math.Clamp(currentDurability / (float)def.MaxDurability, 0f, 1f);
            Color dColor = broken ? new Color(236, 98, 92) : dRatio < 0.35f ? new Color(234, 168, 66) : new Color(92, 198, 114);

            _font.Draw(sb, _text.Get("ui.bag.durability_label"), new Vector2(tx + pad, cy), AmazoniaUiTheme.TextSubtle, 0.41f);
            string durVal = _numbers.Template("ui.bag.durability_value", UiNumberFormat.Integer(currentDurability), UiNumberFormat.Integer(def.MaxDurability));
            var dvm = _font.Measure(durVal, 0.41f);
            _font.Draw(sb, durVal, new Vector2(tx + cardW - pad - dvm.X, cy), dColor, 0.41f);

            int barY = cy + 17;
            const int barH = 8;
            sb.Draw(_pixel, new Rectangle(tx + pad, barY, innerW, barH), new Color(16, 20, 18, 240));
            int fillW = (int)((innerW - 2) * dRatio);
            if (fillW > 0)
                sb.Draw(_pixel, new Rectangle(tx + pad + 1, barY + 1, fillW, barH - 2), dColor);

            // Subtle LoL-style quarter tick notches across the durability gauge
            for (int tick = 1; tick <= 3; tick++)
            {
                int tickX = tx + pad + innerW * tick / 4;
                sb.Draw(_pixel, new Rectangle(tickX, barY + 1, 1, barH - 2), new Color(6, 9, 8, 180));
            }
            _ui.DrawRectBorder(sb, new Rectangle(tx + pad, barY, innerW, barH), 1, new Color(84, 96, 82, 200));

            cy += 30;

            if (brokenLines.Count > 0)
            {
                int warnH = 8 + brokenLines.Count * 16;
                var warnRect = new Rectangle(tx + pad, cy, innerW, warnH);
                sb.Draw(_pixel, warnRect, new Color(92, 22, 24, 140));
                _ui.DrawRectBorder(sb, warnRect, 1, new Color(220, 76, 72, 210));
                int wy = warnRect.Y + 4;
                for (int i = 0; i < brokenLines.Count; i++)
                {
                    _font.Draw(sb, brokenLines[i], new Vector2(warnRect.X + 8, wy), new Color(248, 134, 128), 0.40f);
                    wy += 16;
                }
                cy += warnH + 4;
            }

            cy += 6;
        }

        // 6. QUOTED ATMOSPHERIC LORE FLAVOR
        if (loreLines.Count > 0)
        {
            sb.Draw(_pixel, new Rectangle(tx + pad, cy, innerW, 1), AmazoniaUiTheme.AmberFillet * 0.24f);
            cy += 8;
            Color loreColor = new(186, 178, 152);
            for (int i = 0; i < loreLines.Count; i++)
            {
                _font.Draw(sb, loreLines[i], new Vector2(tx + pad, cy), loreColor, 0.42f);
                cy += 17;
            }
            cy += 6;
        }

        // 7. SLEEK BOTTOM ACTION & SELL STRIP
        var footerRect = new Rectangle(tx + 3, cardRect.Bottom - footerBarH - 3, cardW - 6, footerBarH);
        sb.Draw(_pixel, footerRect, new Color(12, 16, 14, 242));
        sb.Draw(_pixel, new Rectangle(footerRect.X, footerRect.Y, footerRect.Width, 1), AmazoniaUiTheme.AmberFillet * 0.35f);

        int fy = footerRect.Y + 8;
        int rightPriceWidth;
        if (def.SellPriceAmber > 0)
        {
            string sellText = _numbers.Template("ui.stat.label_value", _text.Get("ui.bag.sell_label"), UiNumberFormat.Integer(def.SellPriceAmber));
            var sm = _font.Measure(sellText, 0.40f);
            rightPriceWidth = (int)sm.X + 20;
            float sellX = tx + cardW - pad - sm.X - 18;
            _font.Draw(sb, sellText, new Vector2(sellX, fy), AmazoniaUiTheme.TextSubtle, 0.40f);
            _ui.DrawIcon(sb, "amber", new Rectangle(tx + cardW - pad - 15, fy - 1, 14, 14), Color.White);
        }
        else
        {
            string priceless = _text.Get("ui.bag.priceless");
            var pm = _font.Measure(priceless, 0.40f);
            rightPriceWidth = (int)pm.X;
            _font.Draw(sb, priceless, new Vector2(tx + cardW - pad - pm.X, fy), AmazoniaUiTheme.TextSubtle, 0.40f);
        }

        string actionText;
        Color actionColor;
        if (footerActionOverride is not null)
        {
            actionText = footerActionOverride;
            actionColor = footerActionColorOverride ?? AmazoniaUiTheme.AmberBright;
        }
        else if (!isEquipped && isEquipment && !isWearable)
        {
            actionText = _numbers.Template("ui.bag.action_wrong_path", requiredPathName);
            actionColor = new Color(242, 118, 112);
        }
        else
        {
            actionText = ResolveTooltipActionText(def, rpg, isEquipped, hasSlotEquipped);
            actionColor = isEquipped ? AmazoniaUiTheme.MossMuted : AmazoniaUiTheme.AmberBright;
        }

        if (actionText.Length > 0)
        {
            int actionMaxW = Math.Max(80, innerW - rightPriceWidth - 10);
            _font.Draw(sb, Truncate(actionText, actionMaxW, 0.40f), new Vector2(tx + pad, fy), actionColor, 0.40f);
        }
    }

    private string ResolveRequiredPathName(RpgSessionController rpg, ItemDefinition def)
    {
        if (string.IsNullOrEmpty(def.RequiredClassId))
            return _text.Get("ui.bag.path_any");

        return rpg.Data.Classes.TryGetValue(def.RequiredClassId, out var cls)
            ? cls.DisplayName
            : def.RequiredClassId;
    }

    private static Color ItemToneColor(StatTone tone) => tone switch
    {
        StatTone.Attack => new Color(244, 140, 78),
        StatTone.Defense => new Color(224, 192, 104),
        StatTone.Strength => new Color(238, 118, 92),
        StatTone.Dexterity => new Color(148, 224, 128),
        StatTone.Vitality => new Color(98, 214, 118),
        StatTone.Spirit => new Color(94, 208, 234),
        _ => AmazoniaUiTheme.AmberBright,
    };

    private readonly record struct TooltipEffectCallout(
        string Header,
        IReadOnlyList<string> BodyLines,
        Color AccentColor,
        Color BodyColor);

    private TooltipEffectCallout? BuildTooltipEffectCallout(RpgSessionController rpg, ItemDefinition def, int maxWidth)
    {
        string separator = _text.Get("ui.format.list_separator");
        if (string.Equals(def.ItemType, "consumable", StringComparison.OrdinalIgnoreCase))
        {
            string? health = def.HealHealthAmount > 0f
                ? _numbers.Template("ui.stat.value_label", UiNumberFormat.Signed(MathF.Round(def.HealHealthAmount)), _text.Get("ui.hud.vitality"))
                : null;
            string? sap = def.HealSapAmount > 0f
                ? _numbers.Template("ui.stat.value_label", UiNumberFormat.Signed(MathF.Round(def.HealSapAmount)), _text.Get("ui.hud.sap"))
                : null;
            if (health is null && sap is null)
                return null;

            string amounts = health is not null && sap is not null ? string.Concat(health, separator, sap) : health ?? sap!;
            string body = def.HealDurationSeconds > 0f
                ? _numbers.Template("ui.bag.consume_effect_timed", amounts, _numbers.Seconds(def.HealDurationSeconds))
                : _numbers.Template("ui.bag.consume_effect", amounts);
            Color accent = def.HealSapAmount > def.HealHealthAmount ? AmazoniaUiTheme.SapBright : new Color(236, 106, 102);
            string header = _numbers.Template("ui.bag.callout_header", _text.Get("ui.bag.tag.active"), _text.Get("ui.bag.type.consumable"));
            return new TooltipEffectCallout(header, WrapText(body, maxWidth, 0.43f), accent, AmazoniaUiTheme.TextPrimary);
        }

        if (string.Equals(def.ItemType, "repair", StringComparison.OrdinalIgnoreCase))
        {
            string header = _numbers.Template("ui.bag.callout_header", _text.Get("ui.bag.tag.active"), _text.Get("ui.bag.type.repair"));
            return new TooltipEffectCallout(
                header,
                WrapText(_text.Get("ui.bag.repair_effect"), maxWidth, 0.43f),
                AmazoniaUiTheme.AmberBright,
                AmazoniaUiTheme.TextPrimary);
        }

        if (!string.Equals(def.ItemType, "tool", StringComparison.OrdinalIgnoreCase))
            return null;

        // Parsed once when the session loads (ItemEffectCatalog), never while drawing.
        var effect = rpg.ItemEffects.Get(def.Id);
        string? line = null;
        string tagKey = "ui.bag.tag.passive";
        Color toolAccent = new(98, 206, 184);

        if (effect.InvisibilitySeconds is { } invisibility)
        {
            tagKey = "ui.bag.tag.active";
            toolAccent = new Color(156, 188, 224);
            line = _numbers.Template("ui.bag.tool_stealth", _numbers.Seconds(invisibility));
            if (effect.CooldownSeconds is { } cooldown)
                line = string.Concat(line, separator, _numbers.Template("ui.stat.label_value", _text.Get("ui.bag.tool_cooldown"), _numbers.Seconds(cooldown)));
        }
        else if (effect.LightRadiusMeters is { } light)
        {
            toolAccent = AmazoniaUiTheme.AmberBright;
            line = _numbers.Template("ui.bag.tool_light", _numbers.Meters(light));
            if (effect.DispelsMist)
                line = string.Concat(line, separator, _text.Get("ui.bag.tool_dispels_mist"));
        }
        else if (effect.OpensZoneId is { } zoneId && rpg.Data.Zones.TryGetValue(zoneId, out var zone))
        {
            // The catalog rejects an unknown zone at load, so the player always reads the zone's name, never its id.
            tagKey = "ui.bag.tag.relic";
            toolAccent = AmazoniaUiTheme.AmberBright;
            line = _numbers.Template("ui.stat.label_value", _text.Get("ui.bag.tool_opens_seal"), zone.DisplayName);
        }

        if (line is null)
            return null;

        string toolHeader = _numbers.Template("ui.bag.callout_header", _text.Get(tagKey), _text.Get("ui.bag.type.tool"));
        return new TooltipEffectCallout(toolHeader, WrapText(line, maxWidth, 0.43f), toolAccent, AmazoniaUiTheme.TextPrimary);
    }

    private string GetRarityLabel(string rarity) => rarity.ToLowerInvariant() switch
    {
        "relic" => _text.Get("ui.bag.rarity.relic"),
        "rare" => _text.Get("ui.bag.rarity.rare"),
        _ => _text.Get("ui.bag.rarity.common"),
    };

    private string GetItemCategoryLabel(ItemDefinition def, RpgSessionController rpg)
    {
        if (string.Equals(rpg.ItemEffects.Get(def.Id).WorldAction, "ash_rite", StringComparison.Ordinal))
            return _text.Get("ui.bag.type.teleport");
        if (string.Equals(def.ItemType, "equipment", StringComparison.OrdinalIgnoreCase) &&
            EquipmentSlotParser.TryParse(def.EquipmentSlot, out var slot))
        {
            return slot switch
            {
                EquipmentSlot.Weapon => _text.Get("ui.slot.weapon"),
                EquipmentSlot.Outfit => _text.Get("ui.slot.outfit"),
                _ => _text.Get("ui.slot.talisman"),
            };
        }

        return def.ItemType.ToLowerInvariant() switch
        {
            "consumable" => _text.Get("ui.bag.type.consumable"),
            "repair" => _text.Get("ui.bag.type.repair"),
            "tool" => _text.Get("ui.bag.type.tool"),
            "quest" => _text.Get("ui.bag.type.quest"),
            "material" => _text.Get("ui.bag.type.material"),
            _ => _text.Get("ui.bag.type.equipment"),
        };
    }

    private string ResolveTooltipActionText(ItemDefinition def, RpgSessionController rpg, bool isEquipped, bool hasSlotEquipped)
    {
        if (isEquipped)
            return _text.Get("ui.bag.action_unequip");

        if (string.Equals(rpg.ItemEffects.Get(def.Id).WorldAction, "ash_rite", StringComparison.Ordinal))
            return _text.Get("ui.bag.action_teleport");

        return def.ItemType.ToLowerInvariant() switch
        {
            "consumable" => _text.Get("ui.bag.action_consume"),
            "equipment" => _text.Get(hasSlotEquipped ? "ui.bag.action_swap" : "ui.bag.action_equip"),
            "repair" => _text.Get("ui.bag.action_repair"),
            _ => _text.Get("ui.bag.action_special"),
        };
    }

    private void DrawEquipmentCard(SpriteBatch sb, RpgSessionController rpg, EquipmentSlot slot, string label, Rectangle rect, bool hovered)
    {
        int x = rect.X, y = rect.Y, w = rect.Width;
        var st = rpg.Equipment.Get(slot);
        ItemDefinition? def = st is not null && rpg.Data.Items.TryGetValue(st.ItemId, out var d) ? d : null;
        bool broken = st is not null && def is { MaxDurability: > 0 } && st.CurrentDurability <= 0;
        Color border = broken ? new Color(214, 58, 58) : def is not null ? GetRarityColor(def.Rarity) : new Color(68, 82, 68, 190);

        _ui.DrawSlotFrame(sb, rect, selected: hovered && def is not null, border, recessed: true);
        _ui.DrawItemSlot(sb, new Rectangle(x + 5, y + 7, 46, 46), selected: false, border, hovered: hovered && def is not null);
        var iconRect = new Rectangle(x + 12, y + 14, 32, 32);
        if (def is not null)
        {
            DrawItemIcon(sb, def, broken, iconRect, Color.White);
        }
        else
        {
            string slotKey = slot switch
            {
                EquipmentSlot.Weapon => "weapon",
                EquipmentSlot.Outfit => "outfit",
                _ => "talisman",
            };
            _ui.DrawIcon(sb, slotKey, iconRect, Color.Gray * 0.45f);
        }

        const int textX = 58;
        _font.Draw(sb, label, new Vector2(x + textX, y + 6), AmazoniaUiTheme.TextSubtle, 0.42f);
        if (def?.Tier is { } eqTier)
        {
            string roman = TierMapping.ToRoman(eqTier);
            var rm = _font.Measure(roman, 0.42f);
            _font.Draw(sb, roman, new Vector2(x + w - rm.X - 10, y + 6), AmazoniaUiTheme.GetTierColor(eqTier), 0.42f);
        }
        if (st is not null && def is not null)
        {
            int nameRoom = w - textX - 12;
            float nameScale = Math.Max(0.40f, _layout.FitScale(def.DisplayName, 0.50f, nameRoom));
            _font.Draw(sb, Truncate(def.DisplayName, nameRoom, nameScale), new Vector2(x + textX, y + 24),
                broken ? new Color(238, 108, 108) : AmazoniaUiTheme.TextPrimary, nameScale);

            if (def.MaxDurability > 0)
            {
                float ratio = st.CurrentDurability / (float)def.MaxDurability;
                Color barColor = broken ? new Color(214, 52, 52) : ratio < 0.35f ? new Color(228, 162, 62) : new Color(92, 192, 108);
                sb.Draw(_pixel, new Rectangle(x + textX, y + 46, w - textX - 12, 5), new Color(18, 24, 20, 220));
                sb.Draw(_pixel, new Rectangle(x + textX, y + 46, (int)((w - textX - 12) * Math.Clamp(ratio, 0f, 1f)), 5), barColor);
            }
        }
        else
        {
            _font.Draw(sb, _text.Get("ui.empty"), new Vector2(x + textX, y + 24), new Color(114, 126, 114), 0.48f);
        }
    }
}
