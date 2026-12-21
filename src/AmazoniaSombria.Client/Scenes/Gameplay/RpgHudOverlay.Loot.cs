using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// The Espólio panel (V102): what a boss rematch left on the body, in slots. A double click (or Enter) takes one slot;
/// "Coletar tudo" takes them all. The session closes the panel when nothing is left.
/// </summary>
public sealed partial class RpgHudOverlay
{
    private const float LootDoubleClickSeconds = 0.4f;

    private int _lootClickedSlot = -1;
    private float _lootClickAge;

    private void HandleLootInput(RpgSessionController rpg, in InputFrame input, float realDeltaSeconds, LootScreenLayout layout,
        Point mouse, bool clicked)
    {
        _lootClickAge += realDeltaSeconds;
        int count = rpg.OpenLoot.Count;

        if (clicked)
        {
            if (layout.TakeAllButton.Contains(mouse))
            {
                rpg.TakeAllLoot();
                return;
            }

            int slot = layout.HitTestSlot(mouse);
            if (slot < 0 || slot >= count)
                return;
            rpg.ModalSelectionIndex = slot;
            if (slot == _lootClickedSlot && _lootClickAge <= LootDoubleClickSeconds)
            {
                _lootClickedSlot = -1;
                rpg.TryTakeLoot(slot);
                return;
            }
            _lootClickedSlot = slot;
            _lootClickAge = 0f;
            _events.Publish(new UiFeedback(UiSound.Click));
            return;
        }

        // The slots in order, then "Coletar tudo" as the last stop.
        int stops = count + 1;
        int selected = Math.Clamp(rpg.ModalSelectionIndex, 0, count);
        if (input.IsPressed(GameAction.NavigateRight))
            selected = (selected + 1) % stops;
        else if (input.IsPressed(GameAction.NavigateLeft))
            selected = (selected - 1 + stops) % stops;
        else if (input.IsPressed(GameAction.NavigateDown))
            selected = count;
        else if (input.IsPressed(GameAction.NavigateUp))
            selected = 0;
        else if (input.IsPressed(GameAction.Confirm))
        {
            if (selected == count)
                rpg.TakeAllLoot();
            else
                rpg.TryTakeLoot(selected);
            return;
        }
        rpg.ModalSelectionIndex = selected;
    }

    private static CursorState GetLootCursor(RpgSessionController rpg, LootScreenLayout layout, Point mouse)
    {
        int slot = layout.HitTestSlot(mouse);
        return layout.TakeAllButton.Contains(mouse) || (slot >= 0 && slot < rpg.OpenLoot.Count)
            ? CursorState.Hover
            : CursorState.Default;
    }

    private void DrawLoot(SpriteBatch sb, RpgSessionController rpg, LootScreenLayout layout, Point mouse)
    {
        var panel = layout.Panel;
        _font.Draw(sb, _text.Get("ui.panel.loot"), new Vector2(panel.X + 28, panel.Y + 18), AmazoniaUiTheme.AmberBright, 0.88f);
        _ui.DrawDivider(sb, panel.X + 28, panel.Y + 52, panel.Width - 56);

        var loot = rpg.OpenLoot;
        int selected = Math.Clamp(rpg.ModalSelectionIndex, 0, loot.Count);
        for (int i = 0; i < LootScreenLayout.SlotCount; i++)
        {
            var cell = layout.Slot(i);
            var def = i < loot.Count && rpg.Data.Items.TryGetValue(loot[i].ItemId, out var found) ? found : null;
            _ui.DrawItemSlot(sb, cell, def is not null && i == selected,
                def is null ? new Color(62, 74, 62, 180) : GetRarityColor(def.Rarity), cell.Contains(mouse));
            if (def is null)
                continue;
            DrawItemIcon(sb, def, broken: false, new Rectangle(cell.Center.X - 24, cell.Y + 14, 48, 48), Color.White);
            var lines = WrapText(def.DisplayName, cell.Width - 16, 0.34f);
            int lineStep = WrappedLineStep(0.34f);
            int shown = Math.Min(2, lines.Count);
            for (int l = 0; l < shown; l++)
            {
                var lineSize = _font.Measure(lines[l], 0.34f);
                _font.Draw(sb, lines[l], new Vector2(cell.Center.X - lineSize.X * 0.5f, cell.Bottom - 12 - (shown - l) * lineStep),
                    AmazoniaUiTheme.TextPrimary, 0.34f);
            }
            string quantity = UiNumberFormat.Integer(loot[i].Quantity);
            _font.Draw(sb, quantity, new Vector2(cell.Right - 12 - _font.Measure(quantity, 0.5f).X, cell.Y + 8),
                AmazoniaUiTheme.AmberBright, 0.5f);
        }

        var button = layout.TakeAllButton;
        bool onButton = selected == loot.Count || button.Contains(mouse);
        _ui.DrawButtonFrame(sb, button, onButton);
        string label = _text.Get("ui.loot.take_all");
        var size = _font.Measure(label, 0.6f);
        _font.Draw(sb, label, new Vector2(button.Center.X - size.X * 0.5f, button.Y + 11),
            onButton ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.6f);

        _font.Draw(sb, _keys.Hint(ControlHints.Loot), new Vector2(panel.X + 28, panel.Bottom - 32), AmazoniaUiTheme.TextSubtle, 0.48f);
    }
}
