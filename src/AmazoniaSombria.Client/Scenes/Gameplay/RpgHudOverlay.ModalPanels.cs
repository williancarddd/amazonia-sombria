using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgHudOverlay
{
    private static readonly string[] AttributeKeys = ["strength", "dexterity", "vitality", "spirit"];

    /// <summary>Draws the open modal (except the world map, see <see cref="DrawWorldMapModal"/>) on the full UI space.</summary>
    private void DrawActiveModal(SpriteBatch sb, RpgSessionController rpg, ScreenLayouts layouts, Point virtualCursor)
    {
        var viewport = layouts.Viewport;
        sb.Draw(_pixel, viewport.Bounds, new Color(4, 8, 6, 175));
        sb.Draw(_ui.Vignette, viewport.Bounds, Color.White);

        if (rpg.ActiveModal == RpgModalKind.Dialogue)
        {
            DrawDialogue(sb, rpg, layouts.Dialogue.Box);
            return;
        }

        Rectangle panel = rpg.ActiveModal switch
        {
            RpgModalKind.ClassSelection => layouts.Totem.Panel,
            RpgModalKind.Bag => layouts.Bag.Panel,
            RpgModalKind.SkillTree => layouts.SkillTree.Panel,
            RpgModalKind.NatureNote => layouts.NatureNote.Panel,
            _ => ListScreenPanel.For(viewport),
        };
        _ui.DrawCarvedPanel(sb, panel, warmBorder: true, ModalSurface(rpg.ActiveModal));

        switch (rpg.ActiveModal)
        {
            case RpgModalKind.ClassSelection:
                DrawClassSelection(sb, rpg, layouts.Totem, viewport, virtualCursor);
                break;
            case RpgModalKind.Bag:
                DrawBagGrid(sb, rpg, layouts.Bag, viewport, virtualCursor);
                break;
            case RpgModalKind.SkillTree:
                DrawSkillTreeVisual(sb, rpg, layouts.SkillTree, viewport, virtualCursor);
                break;
            case RpgModalKind.Journal:
                DrawJournal(sb, rpg, layouts.Journal);
                break;
            case RpgModalKind.Shop:
                DrawShop(sb, rpg, layouts.Shop, viewport, virtualCursor);
                break;
            case RpgModalKind.Campfire:
                DrawCampfire(sb, rpg, layouts.Campfire);
                break;
            case RpgModalKind.AshRite:
                DrawAshRite(sb, rpg, layouts.AshRite);
                break;
            case RpgModalKind.Loot:
                DrawLoot(sb, rpg, layouts.Loot, virtualCursor);
                break;
            case RpgModalKind.NatureNote:
                DrawNatureNote(sb, rpg, layouts.NatureNote, virtualCursor);
                break;
        }
    }

    private void DrawDialogue(SpriteBatch sb, RpgSessionController rpg, Rectangle box)
    {
        int dx = box.X, dy = box.Y, dw = box.Width, dh = box.Height;
        _ui.DrawCarvedPanel(sb, box, warmBorder: true, frame: UiPanelFrame.Dialogue);
        if (rpg.Dialogue.CurrentLine is not { } line)
            return;

        bool narrator = string.IsNullOrEmpty(line.SpeakerNpcId);
        NpcDefinition? npc = !string.IsNullOrEmpty(line.SpeakerNpcId) && rpg.Data.Npcs.TryGetValue(line.SpeakerNpcId, out var n) ? n : null;
        string speaker = npc is not null ? _numbers.Template("ui.dialogue.speaker", npc.DisplayName, npc.Title) : _text.Get("ui.dialogue.unknown_speaker");

        // Speaker portrait on the left (variant by dialogue_lines.portrait_mood); text shifts right.
        int textX = dx + 28;
        if (npc is not null && _portraits?.Get(npc, line.PortraitMood) is { } portrait)
        {
            var portraitRect = new Rectangle(dx + 26, dy + 26, dh - 52, dh - 52);
            _ui.DrawPortraitFrame(sb, portraitRect, portrait);
            textX = portraitRect.Right + 26;
        }
        int textW = dx + dw - 28 - textX;

        if (narrator)
        {
            // A narrator line (no speaker, e.g. a Rastro de Medo or the fall of Kauê) has no name tag: the text starts higher.
            DrawWrappedText(sb, line.Text, textX, dy + 34, textW, AmazoniaUiTheme.TextPrimary, 0.60f);
        }
        else
        {
            _font.Draw(sb, speaker, new Vector2(textX, dy + 18), AmazoniaUiTheme.AmberBright, 0.72f);
            _ui.DrawDivider(sb, textX, dy + 48, textW);
            DrawWrappedText(sb, line.Text, textX, dy + 60, textW, AmazoniaUiTheme.TextPrimary, 0.60f);
        }
        string hint = _keys.Hint(ControlHints.Dialogue);
        // Dimmed while the opening grace holds advance presses back (V63), so the keys read as "not yet".
        var hintColor = _dialogueInput.IsHoldingBack ? AmazoniaUiTheme.TextSubtle * 0.45f : AmazoniaUiTheme.TextSubtle;
        _font.Draw(sb, Truncate(hint, textW, 0.48f), new Vector2(textX, dy + dh - 32), hintColor, 0.48f);
    }

    private void DrawNatureNote(SpriteBatch sb, RpgSessionController rpg, NatureNoteScreenLayout layout, Point virtualCursor)
    {
        var panel = layout.Panel;
        int x = panel.X + 28;
        int contentW = panel.Width - 56;
        var entry = rpg.ActiveNatureEntry;

        string header = _text.Get("ui.panel.nature_note_header");
        _font.Draw(sb, header, new Vector2(x, panel.Y + 18), _ui.InkSubtle, 0.50f);

        if (entry is not null)
        {
            string category = _text.Get(entry.CategoryKey);
            var catSize = _font.Measure(category, 0.46f);
            _font.Draw(sb, category, new Vector2(panel.Right - 28 - catSize.X, panel.Y + 20), _ui.InkSubtle, 0.46f);

            string title = _text.Get(entry.NameKey);
            _font.Draw(sb, title, new Vector2(x, panel.Y + 40), _ui.InkHeading, 0.92f);

            string subtitle = _text.Get(entry.SubtitleKey);
            _font.Draw(sb, subtitle, new Vector2(x, panel.Y + 72), _ui.InkSubtle, 0.48f);
            _ui.DrawDivider(sb, x, panel.Y + 98, contentW, _ui.InkHeading);

            int y = panel.Y + 110;
            _font.Draw(sb, _text.Get("ui.panel.nature_note_biology"), new Vector2(x, y), _ui.InkHeading, 0.54f);
            y += 22;
            y += DrawWrappedText(sb, _text.Get(entry.SummaryKey), x, y, contentW, AmazoniaUiTheme.TextPrimary, 0.48f);
            y += 12;

            _font.Draw(sb, _text.Get("ui.panel.nature_note_role"), new Vector2(x, y), _ui.InkHeading, 0.54f);
            y += 22;
            y += DrawWrappedText(sb, _text.Get(entry.RoleKey), x, y, contentW, AmazoniaUiTheme.TextPrimary, 0.48f);
            y += 10;

            _font.Draw(sb, _text.Get(entry.SourceKey), new Vector2(x, Math.Min(y, layout.CloseButton.Top - 24)), _ui.InkSubtle, 0.44f);
        }

        var closeBtn = layout.CloseButton;
        bool hoverClose = closeBtn.Contains(virtualCursor);
        sb.Draw(_pixel, closeBtn, hoverClose ? new Color(92, 76, 43, 140) : new Color(48, 38, 22, 110));
        _ui.DrawRectBorder(sb, closeBtn, 1, hoverClose ? AmazoniaUiTheme.AmberBright : _ui.InkHeading * 0.65f);
        string closeLabel = _text.Get("ui.panel.nature_note_close");
        var closeSize = _font.Measure(closeLabel, 0.48f);
        _font.Draw(sb, closeLabel, new Vector2(closeBtn.Center.X - closeSize.X * 0.5f, closeBtn.Center.Y - closeSize.Y * 0.5f - 1f),
            hoverClose ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.48f);

        string hint = _keys.Hint(ControlHints.NatureNote);
        _font.Draw(sb, Truncate(hint, contentW - 140, 0.46f), new Vector2(x, layout.HintY), _ui.InkSubtle, 0.46f);
    }

    /// <summary>
    /// Panel material per modal: worn leather for the Bag, torn-edge parchment for the Journal and Nature Note, dark wood for the rest.
    /// </summary>
    private static UiPanelSurface ModalSurface(RpgModalKind kind) => kind switch
    {
        RpgModalKind.Bag => UiPanelSurface.Leather,
        RpgModalKind.Journal or RpgModalKind.NatureNote => UiPanelSurface.Parchment,
        _ => UiPanelSurface.Wood,
    };

    private void DrawPauseOverlay(SpriteBatch sb, ScreenLayouts layouts, int pauseSelectedIndex, Point virtualCursor)
    {
        var viewport = layouts.Viewport;
        sb.Draw(_pixel, viewport.Bounds, new Color(4, 8, 6, 190));
        sb.Draw(_ui.Vignette, viewport.Bounds, Color.White);

        var pause = layouts.Pause;
        var panel = pause.Panel;
        _ui.DrawCarvedPanel(sb, panel, warmBorder: true, UiPanelSurface.Bark);

        // Top carved amber medallion matching the main menu crest
        _ui.DrawMedallionSocket(sb, new Rectangle(panel.Center.X - 18, panel.Y - 18, 36, 36), "node_chosen");
        _ui.DrawIcon(sb, "amber", new Rectangle(panel.Center.X - 10, panel.Y - 10, 20, 20), Color.White);

        string pauseTitle = _text.Get("ui.pause.title");
        var ts = _font.Measure(pauseTitle, 1.15f);
        var titlePos = new Vector2(panel.Center.X - ts.X * 0.5f, panel.Y + 22f);
        _font.Draw(sb, pauseTitle, titlePos + new Vector2(2f, 2f), new Color(4, 8, 6, 215), 1.15f);
        _font.Draw(sb, pauseTitle, titlePos, AmazoniaUiTheme.AmberBright, 1.15f);
        _ui.DrawDivider(sb, panel.X + 36, panel.Y + 66, panel.Width - 72);

        ReadOnlySpan<string> optionKeys = ["ui.pause.resume", "ui.pause.settings", "ui.pause.main_menu"];
        ReadOnlySpan<string> tipKeys = ["ui.pause.tooltip.resume", "ui.pause.tooltip.settings", "ui.pause.tooltip.main_menu"];
        int hovered = pause.HitTestButton(virtualCursor);
        for (int i = 0; i < PauseMenuLayout.ButtonCount; i++)
        {
            bool sel = i == pauseSelectedIndex;
            var btnRect = pause.Button(i);
            _ui.DrawButtonFrame(sb, btnRect, sel);
            if (sel)
            {
                _ui.DrawStatDiamond(sb, btnRect.X + 16, btnRect.Center.Y, AmazoniaUiTheme.AmberBright);
                _ui.DrawStatDiamond(sb, btnRect.Right - 16, btnRect.Center.Y, AmazoniaUiTheme.AmberBright);
            }
            var textArea = new Rectangle(btnRect.X + 28, btnRect.Y + 2, btnRect.Width - 56, btnRect.Height - 4);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get(optionKeys[i]), textArea,
                sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.72f, minScale: 0.45f);
        }

        string pauseHint = _keys.Hint(ControlHints.Pause);
        float hintScale = _layout.FitScale(pauseHint, 0.46f, panel.Width - 24);
        var hs = _font.Measure(pauseHint, hintScale);
        _font.Draw(sb, pauseHint, new Vector2(panel.Center.X - hs.X * 0.5f, panel.Bottom - 32f), AmazoniaUiTheme.TextSubtle, hintScale);

        if (hovered >= 0)
            _ui.DrawSimpleTooltip(sb, _font, virtualCursor, _text.Get(optionKeys[hovered]), _text.Get(tipKeys[hovered]), viewport.Width, viewport.Height);
    }

    /// <summary>
    /// Diablo-style Bornal: left character sheet (3 equipment slots with durability bars + 4 attributes + Amber),
    /// right 4x5 visual item grid (20 slots), and a detailed floating item card shown beside the hovered item.
    /// </summary>
    private void DrawBagGrid(SpriteBatch sb, RpgSessionController rpg, BagScreenLayout bag, UiViewport viewport, Point virtualCursor)
    {
        var panel = bag.Panel;
        int x = panel.X, y = panel.Y, w = panel.Width;
        _font.Draw(sb, _text.Get("ui.panel.bag"), new Vector2(x + 28, y + 18), AmazoniaUiTheme.AmberBright, 0.88f);

        // Amber purse on top-right
        string amberStr = _numbers.Template("ui.hud.amber_amount", UiNumberFormat.Integer(rpg.Wallet.Amber));
        var am = _font.Measure(amberStr, 0.58f);
        _font.Draw(sb, amberStr, new Vector2(x + w - am.X - 28, y + 24), AmazoniaUiTheme.AmberBright, 0.58f);
        _ui.DrawIcon(sb, "amber", new Rectangle((int)(x + w - am.X - 54), y + 22, 22, 22), Color.White);

        _ui.DrawDivider(sb, x + 28, y + 52, w - 56);

        int hoveredBagSlot = bag.HitTestCell(virtualCursor);
        EquipmentSlot? hoveredEquipSlot = hoveredBagSlot < 0 ? bag.HitTestEquipment(virtualCursor) : null;

        // Left: the character stage wearing the equipment; beside it the 3 slot cards and the attributes.
        _font.Draw(sb, _text.Get("ui.bag.equipment_title"), new Vector2(bag.Stage.X, y + 64), AmazoniaUiTheme.AmberFillet, 0.58f);
        DrawCharacterPreview(sb, bag, virtualCursor);

        DrawEquipmentCard(sb, rpg, EquipmentSlot.Weapon, _text.Get("ui.slot.weapon"), bag.EquipmentCard(EquipmentSlot.Weapon), hoveredEquipSlot == EquipmentSlot.Weapon);
        DrawEquipmentCard(sb, rpg, EquipmentSlot.Outfit, _text.Get("ui.slot.outfit"), bag.EquipmentCard(EquipmentSlot.Outfit), hoveredEquipSlot == EquipmentSlot.Outfit);
        DrawEquipmentCard(sb, rpg, EquipmentSlot.Talisman, _text.Get("ui.slot.talisman"), bag.EquipmentCard(EquipmentSlot.Talisman), hoveredEquipSlot == EquipmentSlot.Talisman);

        // Attributes & combat summary box (flush with the bottom of the stage and of the 4x5 grid)
        var attrBox = bag.AttributeBox;
        const float attrScale = 0.44f;
        _ui.DrawSlotFrame(sb, attrBox, selected: false, new Color(92, 108, 86, 200), recessed: true);
        _font.Draw(sb, _text.Get("ui.bag.attributes_title"), new Vector2(attrBox.X + 12, attrBox.Y + 10), AmazoniaUiTheme.AmberBright, 0.50f);
        if (rpg.PlayerActor.Attributes is { } a)
        {
            DrawAttributeLine(sb, bag.AttributeRow(0), "ui.attr.strength", a.TotalStrength, a.BonusStrength, attrScale);
            DrawAttributeLine(sb, bag.AttributeRow(1), "ui.attr.dexterity", a.TotalDexterity, a.BonusDexterity, attrScale);
            DrawAttributeLine(sb, bag.AttributeRow(2), "ui.attr.vitality", a.TotalVitality, a.BonusVitality, attrScale);
            DrawAttributeLine(sb, bag.AttributeRow(3), "ui.attr.spirit", a.TotalSpirit, a.BonusSpirit, attrScale);

            sb.Draw(_pixel, new Rectangle(attrBox.X + 12, attrBox.Y + 116, attrBox.Width - 24, 1), AmazoniaUiTheme.AmberFillet * 0.35f);

            var bonus = rpg.Equipment.ComputeActiveBonuses(rpg.Data);
            string attack = _numbers.Template("ui.stat.label_value_signed", _text.Get("ui.stat.attack"), UiNumberFormat.Signed(MathF.Round(bonus.AttackPower)));
            string defense = _numbers.Template("ui.stat.label_value_signed", _text.Get("ui.stat.defense"), UiNumberFormat.Signed(MathF.Round(bonus.Defense)));
            string atkDefLine = $"{attack}  |  {defense}";
            float atkDefScale = _layout.FitScale(atkDefLine, attrScale, attrBox.Width - 26);
            _font.Draw(sb, atkDefLine, new Vector2(attrBox.X + 13, attrBox.Y + 121), AmazoniaUiTheme.AmberBright, atkDefScale);

            string atkSpeedVal = _numbers.Template("ui.stat.attacks_per_sec", UiNumberFormat.Fixed1(rpg.CurrentAttacksPerSecond));
            string atkSpeedLine = _numbers.Template("ui.stat.label_value", _text.Get("ui.stat.attack_speed"), atkSpeedVal);
            float atkSpdScale = _layout.FitScale(atkSpeedLine, attrScale, attrBox.Width - 26);
            _font.Draw(sb, atkSpeedLine, new Vector2(attrBox.X + 13, attrBox.Y + 140), AmazoniaUiTheme.AmberBright, atkSpdScale);
        }

        // Right column: 5x4 visual item grid
        var firstCell = bag.Cell(0);
        string gridTitle = _numbers.Template("ui.bag.grid_title", UiNumberFormat.Integer(rpg.Bag.Capacity));
        _font.Draw(sb, gridTitle, new Vector2(firstCell.X, y + 64), AmazoniaUiTheme.AmberFillet, 0.58f);

        int selSlot = Math.Clamp(rpg.ModalSelectionIndex, 0, BagScreenLayout.CellCount - 1);
        const int cell = BagScreenLayout.CellSize;
        for (int slotIdx = 0; slotIdx < BagScreenLayout.CellCount; slotIdx++)
        {
            var cellRect = bag.Cell(slotIdx);
            var stack = rpg.Bag.GetSlot(slotIdx);
            ItemDefinition? def = stack is not null && rpg.Data.Items.TryGetValue(stack.ItemId, out var d) ? d : null;
            bool sel = slotIdx == selSlot;
            bool hovered = slotIdx == hoveredBagSlot;

            Color rarityBorder = def is null
                ? new Color(62, 74, 62, 180)
                : GetRarityColor(def.Rarity);

            _ui.DrawItemSlot(sb, cellRect, sel, rarityBorder, hovered);

            if (stack is not null && def is not null)
            {
                bool broken = def.MaxDurability > 0 && stack.CurrentDurability <= 0;
                DrawItemIcon(sb, def, broken, new Rectangle(cellRect.X + cell / 2 - 20, cellRect.Y + 12, 40, 40), Color.White);

                // Text and bars sit inside the carved slot border (12 px).
                string shortTitle = Truncate(def.DisplayName, cell - 20, 0.36f);
                _font.Draw(sb, shortTitle, new Vector2(cellRect.X + 10, cellRect.Y + 55), AmazoniaUiTheme.TextPrimary, 0.36f);

                if (stack.Quantity > 1)
                {
                    string q = _numbers.Template("ui.bag.quantity", UiNumberFormat.Integer(stack.Quantity));
                    var qm = _font.Measure(q, 0.42f);
                    _font.Draw(sb, q, new Vector2(cellRect.X + cell - qm.X - 10, cellRect.Y + 8), AmazoniaUiTheme.AmberBright, 0.42f);
                }

                if (def.MaxDurability > 0)
                {
                    float dRatio = stack.CurrentDurability / (float)def.MaxDurability;
                    Color dColor = dRatio <= 0f ? new Color(220, 48, 48) : dRatio < 0.35f ? new Color(228, 162, 62) : new Color(92, 192, 108);
                    sb.Draw(_pixel, new Rectangle(cellRect.X + 12, cellRect.Y + cell - 16, cell - 24, 4), new Color(18, 24, 20, 220));
                    sb.Draw(_pixel, new Rectangle(cellRect.X + 12, cellRect.Y + cell - 16, (int)((cell - 24) * Math.Clamp(dRatio, 0f, 1f)), 4), dColor);
                }
            }
        }

        // Floating detailed item tooltip card rendered beside the hovered item (bag cell or equipped card)
        if (hoveredBagSlot >= 0)
        {
            var hoveredStack = rpg.Bag.GetSlot(hoveredBagSlot);
            if (hoveredStack is not null && rpg.Data.Items.TryGetValue(hoveredStack.ItemId, out var hoveredDef))
            {
                DrawBagItemTooltip(sb, rpg, hoveredStack.Quantity, hoveredStack.CurrentDurability, hoveredDef,
                    bag.Cell(hoveredBagSlot), isEquipped: false, viewport);
            }
        }
        else if (hoveredEquipSlot is { } eqSlot)
        {
            var eqStack = rpg.Equipment.Get(eqSlot);
            if (eqStack is not null && rpg.Data.Items.TryGetValue(eqStack.ItemId, out var eqDef))
            {
                DrawBagItemTooltip(sb, rpg, eqStack.Quantity, eqStack.CurrentDurability, eqDef,
                    bag.EquipmentCard(eqSlot), isEquipped: true, viewport);
            }
        }

        int hoveredAttribute = bag.HitTestAttribute(virtualCursor);
        if (hoveredAttribute >= 0)
        {
            string key = AttributeKeys[hoveredAttribute];
            _ui.DrawSimpleTooltip(sb, _font, virtualCursor, _text.Get($"ui.attr.{key}"),
                _text.Get($"ui.attr.tip.{key}"), viewport.Width, viewport.Height);
        }
    }

    private void DrawAttributeLine(SpriteBatch sb, Rectangle row, string labelKey, int total, int bonus, float scale)
    {
        string text = _numbers.Template("ui.bag.attribute_line", _text.Get(labelKey), UiNumberFormat.Integer(total), UiNumberFormat.Signed(bonus));
        _font.Draw(sb, text, new Vector2(row.X + 2, row.Y + 4), AmazoniaUiTheme.TextPrimary, scale);
    }
}
