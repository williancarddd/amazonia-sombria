using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Client.UI.Widgets;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>
/// Styled Amazonian RPG HUD & modal renderer ("Casca, Itaúba & Âmbar"):
/// - Diablo-style bottom-left circular liquid orbs (Vitality + Sap), extract vials (Q/R), and carved skill hotbar
/// - Bornal (B): rotatable character preview wearing the equipment + 3 slots & attributes, 4x5 visual item grid
/// - Mata-Mãe World Map (Tab): the world chart generated from the Tiled layout + local compass radar
/// - Carved panels for Class Selection, Skill Tree, Journal, Shop, Campfire, Dialogue, and Pause
/// Geometry comes from <see cref="ScreenLayouts"/> (Client/UI), computed once per viewport and shared by drawing,
/// hover and click; numbers, key names and text layout come from the shared presenters.
/// </summary>
public sealed partial class RpgHudOverlay
{
    /// <summary>Chart of the real world built from the Tiled maps (set by GameplayScene); null draws the backdrop only.</summary>
    public WorldMapImage? WorldMap { get; set; }

    // The minimap anchors the whole right column: clock above it, compass inside, and quest tracker below it.
    private const int MinimapDiameter = 120;
    private const int MinimapMargin = 23;
    private const int MinimapTop = 28;

    private readonly ITextProvider _text;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly Texture2D _pixel;
    private readonly EventBus _events;
    private readonly DialogueInputGate _dialogueInput;
    private readonly PortraitCache? _portraits;
    private readonly MinimapCartographer? _cartographer;
    private readonly LiquidFlow _vitalityFlow = new();
    private readonly LiquidFlow _sapFlow = new();
    private readonly KeyLabels _keys;
    private readonly UiTextLayout _layout;
    private readonly UiNumberFormat _numbers;
    private readonly List<ShopInventoryEntry> _offeredShopEntries = new();
    private readonly List<(int BagSlot, ItemStack Stack, ItemDefinition Def)> _sellables = new();
    private readonly Dictionary<string, int> _shopCart = new(StringComparer.Ordinal);
    private readonly List<(string ItemId, int Quantity)> _shopBatchScratch = new();
    private readonly List<ItemStatLine> _itemStatLines = new(6);
    private readonly List<StatLine> _skillStatLines = new(8);
    private double _lastFlowSeconds;
    private bool _shopSellMode;
    private int _shopFirstRow;
    private bool _worldMapSeasonsOpen;

    private DisplayService? _display;
    private ScreenLayouts _layouts = ScreenLayouts.For(new UiViewport(DisplayService.VirtualWidth, DisplayService.VirtualHeight));

    /// <param name="dialogueInput">The dialogue modal's input rule, with its advance grace (V63).</param>
    /// <param name="display">
    /// The host's live UI size. Passed here so a modal's hit-tests use the real layout from the very first input,
    /// before any frame is drawn; without it the reference 1280x720 size is used until the first Draw.
    /// </param>
    public RpgHudOverlay(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        DialogueInputGate dialogueInput,
        PortraitCache? portraits = null,
        MinimapCartographer? cartographer = null,
        InputBindings? bindings = null,
        DisplayService? display = null)
    {
        _display = display;
        _text = text;
        _font = font;
        _ui = ui;
        _pixel = ui.Pixel;
        _events = events;
        _dialogueInput = dialogueInput ?? throw new ArgumentNullException(nameof(dialogueInput));
        _portraits = portraits;
        _cartographer = cartographer;
        _keys = new KeyLabels(text, bindings);
        _layout = UiTextLayout.For(font);
        _numbers = new UiNumberFormat(text);
    }

    /// <summary>
    /// Screen geometry for the current UI size (<see cref="DisplayService"/>, given at construction or captured from
    /// the render context), rebuilt only when the size changes. Input runs before the frame's draw, so it uses exactly
    /// the rectangles the player saw when clicking.
    /// </summary>
    private ScreenLayouts Layouts()
    {
        if (_display is not null)
        {
            var viewport = UiViewport.From(_display);
            if (viewport != _layouts.Viewport)
                _layouts = ScreenLayouts.For(viewport);
        }
        return _layouts;
    }

    /// <summary>Pause menu button under the cursor (same rectangles as <see cref="DrawPauseOverlay"/>), or -1.</summary>
    public int HitTestPauseButton(Point virtualCursor) => Layouts().Pause.HitTestButton(virtualCursor);

    /// <param name="realDeltaSeconds">The frame's real delta (the dialogue advance grace runs on real time, V63).</param>
    public bool HandleModalInput(RpgSessionController rpg, in InputFrame input, float realDeltaSeconds)
    {
        if (rpg.ActiveModal == RpgModalKind.None)
            return false;

        if (rpg.ActiveModal == RpgModalKind.Dialogue)
        {
            HandleDialogueInput(rpg, in input, realDeltaSeconds);
            return true;
        }

        var layouts = Layouts();

        if (rpg.ActiveModal == RpgModalKind.WorldMap && _worldMapSeasonsOpen && input.IsPressed(GameAction.Cancel))
        {
            _worldMapSeasonsOpen = false;
            _events.Publish(new UiFeedback(UiSound.Back));
            return true;
        }

        if (input.IsPressed(GameAction.Cancel) ||
            (rpg.ActiveModal == RpgModalKind.Bag && input.IsPressed(GameAction.ToggleBag)) ||
            (rpg.ActiveModal == RpgModalKind.WorldMap && input.IsPressed(GameAction.ToggleMap)) ||
            (rpg.ActiveModal == RpgModalKind.SkillTree && input.IsPressed(GameAction.ToggleSkillTree)) ||
            (rpg.ActiveModal == RpgModalKind.Journal && input.IsPressed(GameAction.ToggleJournal)) ||
            (rpg.ActiveModal == RpgModalKind.AshRite && input.IsPressed(GameAction.RiteOfAshes)))
        {
            CloseActiveModal(rpg);
            return true;
        }

        var mouse = input.VirtualCursor;
        bool clicked = input.IsPressed(GameAction.UiClick);

        switch (rpg.ActiveModal)
        {
            case RpgModalKind.Bag:
                return HandleBagInput(rpg, in input, layouts.Bag, mouse, clicked);
            case RpgModalKind.WorldMap:
                return HandleWorldMapInput(rpg, in input, layouts.WorldMap, mouse, clicked);
            case RpgModalKind.ClassSelection:
                return HandleClassSelectionInput(rpg, in input, layouts.Totem, mouse, clicked);
            case RpgModalKind.SkillTree:
                return HandleSkillTreeInput(rpg, in input, layouts.SkillTree, mouse, clicked);
            case RpgModalKind.Journal:
                HandleJournalInput(rpg, in input, layouts.Journal, mouse, clicked);
                return true;
            case RpgModalKind.Shop:
                return HandleShopInput(rpg, in input, layouts.Shop, mouse, clicked);
            case RpgModalKind.Loot:
                HandleLootInput(rpg, in input, realDeltaSeconds, layouts.Loot, mouse, clicked);
                return true;
            case RpgModalKind.Campfire:
                HandleListInput(rpg, in input, layouts.Campfire.HitTestRow(mouse), CampfireScreenLayout.OptionCount, clicked);
                return true;
            case RpgModalKind.AshRite:
            {
                int count = rpg.GetVillageBaseDestinations().Count;
                HandleListInput(rpg, in input, layouts.AshRite.HitTestRow(mouse, count), count, clicked);
                return true;
            }
            case RpgModalKind.NatureNote:
                if (input.IsPressed(GameAction.Interact) ||
                    input.IsPressed(GameAction.Confirm) ||
                    (clicked && (layouts.NatureNote.CloseButton.Contains(mouse) || !layouts.NatureNote.Panel.Contains(mouse))))
                {
                    CloseActiveModal(rpg);
                }
                return true;
            default:
                return true;
        }
    }

    /// <summary>
    /// The dialogue modal: Esc closes it at once; the advance presses (V52: Space joins Enter, since advancing a line is
    /// not a transaction) wait out the grace that follows a dialogue opening (<see cref="DialogueInputGate"/>, V63).
    /// </summary>
    private void HandleDialogueInput(RpgSessionController rpg, in InputFrame input, float realDeltaSeconds)
    {
        switch (_dialogueInput.Read(rpg.Dialogue, in input, realDeltaSeconds))
        {
            case DialogueInputAction.Close:
                rpg.Dialogue.Dismiss(_events);
                CloseActiveModal(rpg);
                break;

            case DialogueInputAction.Advance:
                if (!rpg.Dialogue.Advance(_events))
                    rpg.ActiveModal = RpgModalKind.None;
                _events.Publish(new UiFeedback(UiSound.Click));
                break;
        }
    }

    /// <summary>Closes the open modal and forgets its transient state (the shared Esc / toggle-key path).</summary>
    private void CloseActiveModal(RpgSessionController rpg)
    {
        if (rpg.ActiveModal == RpgModalKind.ClassSelection)
            ResetTotemModalTransientState();
        _worldMapSeasonsOpen = false;
        _shopSellMode = false;
        _shopFirstRow = 0;
        _shopCart.Clear();
        rpg.ActiveModal = RpgModalKind.None;
        _events.Publish(new UiFeedback(UiSound.Back));
    }

    private bool HandleBagInput(RpgSessionController rpg, in InputFrame input, BagScreenLayout bag, Point mouse, bool clicked)
    {
        if (HandleCharacterPreviewInput(bag, mouse, in input))
            return true;

        if (clicked && bag.HitTestEquipment(mouse) is { } equipSlot)
        {
            ExecuteEquipmentSlotAction(rpg, equipSlot);
            return true;
        }

        int hitIdx = bag.HitTestCell(mouse);
        if (hitIdx >= 0)
        {
            rpg.ModalSelectionIndex = hitIdx;
            if (clicked)
            {
                ExecuteBagSlotAction(rpg, hitIdx);
                return true;
            }
        }

        const int cols = BagScreenLayout.Columns;
        const int rows = BagScreenLayout.Rows;
        int idx = Math.Clamp(rpg.ModalSelectionIndex, 0, BagScreenLayout.CellCount - 1);
        int col = idx % cols;
        int row = idx / cols;

        // Fixed UI keys (W/A/S/D and the arrows, V26); Enter confirms, never Space (V52).
        if (input.IsPressed(GameAction.NavigateLeft))
            SelectBagCell(rpg, row, (col - 1 + cols) % cols);
        else if (input.IsPressed(GameAction.NavigateRight))
            SelectBagCell(rpg, row, (col + 1) % cols);
        else if (input.IsPressed(GameAction.NavigateUp))
            SelectBagCell(rpg, (row - 1 + rows) % rows, col);
        else if (input.IsPressed(GameAction.NavigateDown))
            SelectBagCell(rpg, (row + 1) % rows, col);
        else if (input.IsPressed(GameAction.Confirm))
        {
            ExecuteBagSlotAction(rpg, idx);
        }
        return true;
    }

    private void SelectBagCell(RpgSessionController rpg, int row, int col)
    {
        rpg.ModalSelectionIndex = row * BagScreenLayout.Columns + col;
        _events.Publish(new UiFeedback(UiSound.Click));
    }

    private bool HandleShopInput(RpgSessionController rpg, in InputFrame input, ShopScreenLayout shop, Point mouse, bool clicked)
    {
        if (clicked && (shop.BuyTab.Contains(mouse) || shop.SellTab.Contains(mouse)))
        {
            SetShopMode(rpg, sell: shop.SellTab.Contains(mouse));
            return true;
        }
        if (input.IsPressed(GameAction.NavigateLeft) || input.IsPressed(GameAction.NavigateRight))
        {
            SetShopMode(rpg, sell: !_shopSellMode);
            return true;
        }

        int total = GetShopRowCount(rpg);
        if (input.ScrollDelta != 0 && total > ShopScreenLayout.VisibleRows)
        {
            _shopFirstRow = ListWindow.Scroll(_shopFirstRow, input.ScrollDelta > 0 ? -1 : 1, ShopScreenLayout.VisibleRows, total);
            rpg.ModalSelectionIndex = Math.Clamp(rpg.ModalSelectionIndex, _shopFirstRow, _shopFirstRow + ShopScreenLayout.VisibleRows - 1);
        }

        if (!_shopSellMode)
        {
            if (clicked && shop.ClearCartButton.Contains(mouse))
            {
                if (_shopCart.Count > 0)
                {
                    _shopCart.Clear();
                    _events.Publish(new UiFeedback(UiSound.Back));
                }
                return true;
            }

            if (clicked && shop.BuyAllButton.Contains(mouse))
            {
                ExecuteShopCartPurchase(rpg);
                return true;
            }

            int hoveredRow = shop.HitTestRow(mouse, _shopFirstRow, total);
            bool rightClicked = input.IsPressed(GameAction.Attack);
            if (hoveredRow >= 0)
            {
                rpg.ModalSelectionIndex = hoveredRow;
                int visibleIdx = hoveredRow - _shopFirstRow;
                var offered = GetOfferedShopEntries(rpg);
                if (hoveredRow < offered.Count)
                {
                    string itemId = offered[hoveredRow].ItemId;
                    if (rightClicked || (clicked && shop.RowDecrementButton(visibleIdx).Contains(mouse)))
                    {
                        AdjustShopCartQuantity(rpg, itemId, -1);
                        return true;
                    }
                    if (clicked)
                    {
                        AdjustShopCartQuantity(rpg, itemId, +1);
                        return true;
                    }
                }
            }

            if (total > 0)
            {
                if (rpg.ModalSelectionIndex >= total)
                    rpg.ModalSelectionIndex = total - 1;
                if (input.IsPressed(GameAction.NavigateUp))
                {
                    rpg.ModalSelectionIndex = (rpg.ModalSelectionIndex - 1 + total) % total;
                    _events.Publish(new UiFeedback(UiSound.Click));
                }
                else if (input.IsPressed(GameAction.NavigateDown))
                {
                    rpg.ModalSelectionIndex = (rpg.ModalSelectionIndex + 1) % total;
                    _events.Publish(new UiFeedback(UiSound.Click));
                }
                else if (input.IsPressed(GameAction.Confirm))
                {
                    if (_shopCart.Count > 0)
                        ExecuteShopCartPurchase(rpg);
                    else
                        ExecuteModalAction(rpg);
                }
            }
        }
        else
        {
            HandleListInput(rpg, in input, shop.HitTestRow(mouse, _shopFirstRow, total), total, clicked);
        }

        _shopFirstRow = ListWindow.FollowSelection(_shopFirstRow, rpg.ModalSelectionIndex, ShopScreenLayout.VisibleRows, total);
        return true;
    }

    private void SetShopMode(RpgSessionController rpg, bool sell)
    {
        _shopSellMode = sell;
        _shopFirstRow = 0;
        _shopCart.Clear();
        rpg.ModalSelectionIndex = 0;
        _events.Publish(new UiFeedback(UiSound.Click));
    }

    /// <summary>
    /// Hover, click and W/S navigation shared by the list screens (shop, campfire, Ash Rite). The fixed UI keys browse
    /// (V26) and Enter or a click confirms: Space never buys, rests or travels (V52).
    /// </summary>
    private void HandleListInput(RpgSessionController rpg, in InputFrame input, int hoveredRow, int count, bool clicked)
    {
        if (count <= 0)
            return;

        if (rpg.ModalSelectionIndex >= count)
            rpg.ModalSelectionIndex = count - 1;
        if (hoveredRow >= 0)
        {
            rpg.ModalSelectionIndex = hoveredRow;
            if (clicked)
            {
                ExecuteModalAction(rpg);
                return;
            }
        }

        if (input.IsPressed(GameAction.NavigateUp))
        {
            rpg.ModalSelectionIndex = (rpg.ModalSelectionIndex - 1 + count) % count;
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateDown))
        {
            rpg.ModalSelectionIndex = (rpg.ModalSelectionIndex + 1) % count;
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.Confirm))
        {
            ExecuteModalAction(rpg);
        }
    }

    /// <summary>
    /// Pointer state for the open modal (IScene.Cursor): hover over actionable cells and rows, blocked over
    /// unavailable ones (shop item still locked, unaffordable or with no room in the Bornal, sealed region on the map).
    /// </summary>
    public CursorState GetModalCursor(RpgSessionController rpg, Point mouse)
    {
        var layouts = Layouts();
        switch (rpg.ActiveModal)
        {
            case RpgModalKind.None:
            case RpgModalKind.Dialogue:
            case RpgModalKind.Journal:
                return CursorState.Default;

            case RpgModalKind.Bag:
                return GetBagCursor(rpg, layouts.Bag, mouse);

            case RpgModalKind.WorldMap:
                return GetWorldMapCursor(rpg, layouts.WorldMap, mouse);

            case RpgModalKind.SkillTree:
                return GetSkillTreeCursor(rpg, layouts.SkillTree, mouse);

            case RpgModalKind.ClassSelection:
                return GetClassSelectionCursor(rpg, layouts.Totem, mouse);

            case RpgModalKind.Shop:
            {
                var shop = layouts.Shop;
                if (shop.BuyTab.Contains(mouse) || shop.SellTab.Contains(mouse))
                    return CursorState.Hover;
                if (!_shopSellMode)
                {
                    if (shop.ClearCartButton.Contains(mouse))
                        return _shopCart.Count > 0 ? CursorState.Hover : CursorState.Default;
                    if (shop.BuyAllButton.Contains(mouse))
                        return CanBuyShopCart(rpg) ? CursorState.Hover : CursorState.Blocked;
                }
                int row = shop.HitTestRow(mouse, _shopFirstRow, GetShopRowCount(rpg));
                if (row < 0)
                    return CursorState.Default;
                if (!_shopSellMode)
                {
                    int visibleIdx = row - _shopFirstRow;
                    var offered = GetOfferedShopEntries(rpg);
                    if (row < offered.Count && shop.RowDecrementButton(visibleIdx).Contains(mouse))
                        return GetShopCartQuantity(offered[row].ItemId) > 0 ? CursorState.Hover : CursorState.Default;
                }
                return IsShopRowBlocked(rpg, row) ? CursorState.Blocked : CursorState.Hover;
            }

            case RpgModalKind.Loot:
                return GetLootCursor(rpg, layouts.Loot, mouse);

            case RpgModalKind.Campfire:
            {
                int row = layouts.Campfire.HitTestRow(mouse);
                if (row < 0)
                    return CursorState.Default;
                return row == 1 && !rpg.GetCampfireRespecStatus().CanPerform ? CursorState.Blocked : CursorState.Hover;
            }

            case RpgModalKind.AshRite:
            {
                var destinations = rpg.GetVillageBaseDestinations();
                int row = layouts.AshRite.HitTestRow(mouse, destinations.Count);
                if (row < 0)
                    return CursorState.Default;
                return rpg.CanPerformAshRiteToZone(destinations[row].ZoneId) ? CursorState.Hover : CursorState.Blocked;
            }

            default:
                return CursorState.Default;
        }
    }

    private CursorState GetBagCursor(RpgSessionController rpg, BagScreenLayout bag, Point mouse)
    {
        if (_previewDragging || bag.Stage.Contains(mouse))
            return CursorState.Hover;
        if (bag.HitTestEquipment(mouse) is { } worn)
            return rpg.Equipment.Get(worn) is not null ? CursorState.Hover : CursorState.Default;
        int idx = bag.HitTestCell(mouse);
        if (idx < 0 || rpg.Bag.GetSlot(idx) is not { } hoveredBagItem)
            return CursorState.Default;
        if (rpg.Data.Items.TryGetValue(hoveredBagItem.ItemId, out var hoveredBagDef) &&
            !EquipmentRules.IsWearableBy(hoveredBagDef, rpg.Progression.ClassId))
            return CursorState.Blocked;
        return CursorState.Hover;
    }

    /// <summary>Buy-tab rows of the active shop: only what the player's path can use (R-9, D30). Reused list.</summary>
    private List<ShopInventoryEntry> GetOfferedShopEntries(RpgSessionController rpg)
    {
        if (rpg.Data.Shops.TryGetValue(rpg.ActiveShopId, out var shop))
            ShopService.CollectOffered(shop, rpg.Data, rpg.Progression.ClassId, _offeredShopEntries);
        else
            _offeredShopEntries.Clear();
        return _offeredShopEntries;
    }

    private int GetShopRowCount(RpgSessionController rpg) =>
        _shopSellMode ? GetSellableBagSlots(rpg).Count : GetOfferedShopEntries(rpg).Count;

    /// <summary>Buy row the player cannot take right now: locked, sold out, unaffordable or no room in the Bornal.</summary>
    private bool IsShopRowBlocked(RpgSessionController rpg, int row)
    {
        if (_shopSellMode)
            return false;
        var offered = GetOfferedShopEntries(rpg);
        return row < offered.Count && rpg.GetBuyBlockReason(offered[row]) is not null;
    }

    private void DrawItemIcon(SpriteBatch sb, ItemDefinition item, bool broken, Rectangle dest, Color tint)
    {
        if (item.IconAssetId is not { } sheet)
        {
            _ui.DrawIcon(sb, ResolveItemIconKey(item), dest, tint);
            return;
        }

        string brokenId = item.Id + "_broken";
        string iconId = broken && _ui.TryGetIconArt(sheet, brokenId, out _) ? brokenId : item.Id;
        _ui.DrawIcon(sb, iconId, dest, tint, ResolveItemIconKey(item), sheet);
    }

    /// <summary>Generated skill icon from skills.icon_asset_id, or the element emblem when the skill has none.</summary>
    private void DrawSkillIcon(SpriteBatch sb, SkillDefinition skill, Rectangle dest, Color tint)
    {
        if (skill.IconAssetId is { } sheet)
            _ui.DrawIcon(sb, skill.Id, dest, tint, skill.ElementId, sheet);
        else
            _ui.DrawIcon(sb, skill.ElementId, dest, tint);
    }

    private static string ResolveItemIconKey(ItemDefinition item)
    {
        if (string.Equals(item.ItemType, "consumable", StringComparison.OrdinalIgnoreCase))
            return item.HealSapAmount > item.HealHealthAmount ? "consumable_sap" : "consumable_health";
        if (string.Equals(item.ItemType, "repair", StringComparison.OrdinalIgnoreCase))
            return "repair";
        if (string.Equals(item.ItemType, "tool", StringComparison.OrdinalIgnoreCase))
            return "tool";
        if (string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase))
            return item.EquipmentSlot ?? "weapon";
        return "talisman";
    }

    private static Color GetRarityColor(string rarity) => rarity.ToLowerInvariant() switch
    {
        "relic" => AmazoniaUiTheme.AmberBright,
        "rare" => new Color(98, 206, 184),
        _ => new Color(138, 128, 96),
    };

    /// <summary>Element colour from <c>elements.color_hex</c>, lifted slightly toward amber so frames read over wood.</summary>
    private static Color ResolveElementColor(RpgSessionController rpg, string? elementId)
    {
        if (!string.IsNullOrEmpty(elementId) &&
            rpg.Data.Elements.TryGetValue(elementId, out var elem) &&
            HexColor.TryParse(elem.ColorHex, out var parsed))
        {
            return Color.Lerp(parsed, AmazoniaUiTheme.AmberBright, 0.22f);
        }
        return AmazoniaUiTheme.AmberBright;
    }

    private string Truncate(string value, float maxWidth, float scale) => _layout.Truncate(value, maxWidth, scale);

    private IReadOnlyList<string> WrapText(string text, float maxWidth, float scale) => _layout.Wrap(text, maxWidth, scale);

    /// <summary>Line step of wrapped body text at <paramref name="scale"/>.</summary>
    private static int WrappedLineStep(float scale) => (int)(26 * scale + 8);

    /// <summary>Draws wrapped text and returns the height it took, so lists can advance by what was really drawn.</summary>
    private int DrawWrappedText(SpriteBatch sb, string text, int x, int y, int maxWidth, Color color, float scale)
    {
        var lines = WrapText(text, maxWidth, scale);
        int step = WrappedLineStep(scale);
        for (int i = 0; i < lines.Count; i++)
            _font.Draw(sb, lines[i], new Vector2(x, y + i * step), color, scale);
        return lines.Count * step;
    }

    private void DrawRectOutline(SpriteBatch sb, Rectangle r, float thickness, Color color)
    {
        _ui.DrawLine(sb, new Vector2(r.Left, r.Top), new Vector2(r.Right, r.Top), thickness, color);
        _ui.DrawLine(sb, new Vector2(r.Right, r.Top), new Vector2(r.Right, r.Bottom), thickness, color);
        _ui.DrawLine(sb, new Vector2(r.Right, r.Bottom), new Vector2(r.Left, r.Bottom), thickness, color);
        _ui.DrawLine(sb, new Vector2(r.Left, r.Bottom), new Vector2(r.Left, r.Top), thickness, color);
    }

    /// <summary>Small triangle marking more list rows above (<paramref name="up"/>) or below.</summary>
    private void DrawScrollMarker(SpriteBatch sb, Point anchor, bool up, Color color)
    {
        for (int row = 0; row < 5; row++)
        {
            int span = 1 + row * 2;
            int y = up ? anchor.Y - 2 + row : anchor.Y + 2 - row;
            sb.Draw(_pixel, new Rectangle(anchor.X - span / 2, y, span, 1), color);
        }
    }
}
