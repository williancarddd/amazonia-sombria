using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.Scenes.Settings;

/// <summary>
/// Interactive visual keyboard and mouse diagram for the in-game Manual tab.
/// Highlights every key currently bound in <see cref="InputBindings"/>, color-coded by role
/// (Movement, Combat, World &amp; Screens), with synchronized hover highlighting across the keyboard,
/// mouse silhouette, and categorized quick-reference cards. Categories, descriptions and card rows all come
/// from <see cref="GameActionCatalog"/> (R6-04); labels and tooltips are rebuilt only when the bindings change.
/// </summary>
internal sealed class ManualInputDiagram
{
    public readonly record struct HoverInfo(string Title, string Body, Color Accent);

    private readonly record struct KeyDef(Keys Key, string Label, float Units);

    private sealed record SummaryEntry(
        ManualCategory Category,
        string LabelKey,
        string TooltipKey,
        Keys[] BoundKeys,
        string KeyBadge,
        string HoverTitle,
        MouseZone MouseTarget);

    private enum MouseZone
    {
        None,
        LeftButton,
        RightButton,
        ScrollWheel,
        Body,
    }

    public static readonly Color MovementAccent = new(82, 198, 122);
    public static readonly Color CombatAccent = new(234, 166, 72);
    public static readonly Color WorldAccent = new(88, 192, 214);

    /// <summary>Content-area layout of the Manual tab (keyboard/mouse trays above the three cards).</summary>
    internal const int DiagramTopOffset = 34;
    internal const int DiagramHeight = 266;
    internal const int CardsGap = 12;
    internal const int CardHeaderHeight = 32;
    internal const int CardBottomPadding = 4;

    /// <summary>Below this a card row's text no longer fits; the card capacity test keeps the table above it.</summary>
    internal const int MinSummaryRowStepPx = 20;

    private const int KeyboardTrayWidth = 636;
    private const int TrayGap = 14;

    private static readonly ManualCategory[] Categories = [ManualCategory.Movement, ManualCategory.Combat, ManualCategory.World];
    private static readonly int[] LegendPillWidths = [122, 186, 152];
    private static readonly int[] KeyboardRowHeights = [30, 34, 34, 34, 34, 34];

    // Compact 6-row QWERTY layout covering all default and common rebind keys. Labels are keycap glyphs;
    // an empty label means the cap shows the key's pt-BR name (KeyDisplay).
    private static readonly KeyDef[][] KeyboardRows =
    [
        [
            new(Keys.Escape, "Esc", 1.25f),
            new(Keys.None, "", 0.55f),
            new(Keys.F1, "F1", 1.0f), new(Keys.F2, "F2", 1.0f), new(Keys.F3, "F3", 1.0f), new(Keys.F4, "F4", 1.0f),
            new(Keys.None, "", 0.35f),
            new(Keys.F5, "F5", 1.0f), new(Keys.F6, "F6", 1.0f), new(Keys.F7, "F7", 1.0f), new(Keys.F8, "F8", 1.0f),
            new(Keys.None, "", 0.35f),
            new(Keys.F9, "F9", 1.0f), new(Keys.F10, "F10", 1.0f), new(Keys.F11, "F11", 1.0f), new(Keys.F12, "F12", 1.0f),
        ],
        [
            new(Keys.D1, "1", 1.0f), new(Keys.D2, "2", 1.0f), new(Keys.D3, "3", 1.0f), new(Keys.D4, "4", 1.0f),
            new(Keys.D5, "5", 1.0f), new(Keys.D6, "6", 1.0f), new(Keys.D7, "7", 1.0f), new(Keys.D8, "8", 1.0f),
            new(Keys.D9, "9", 1.0f), new(Keys.D0, "0", 1.0f), new(Keys.OemMinus, "-", 1.0f), new(Keys.OemPlus, "=", 1.0f),
            new(Keys.Back, "Bksp", 1.85f),
        ],
        [
            new(Keys.Tab, "Tab", 1.45f),
            new(Keys.Q, "Q", 1.0f), new(Keys.W, "W", 1.0f), new(Keys.E, "E", 1.0f), new(Keys.R, "R", 1.0f),
            new(Keys.T, "T", 1.0f), new(Keys.Y, "Y", 1.0f), new(Keys.U, "U", 1.0f), new(Keys.I, "I", 1.0f),
            new(Keys.O, "O", 1.0f), new(Keys.P, "P", 1.0f), new(Keys.OemOpenBrackets, "[", 1.0f), new(Keys.OemCloseBrackets, "]", 1.40f),
        ],
        [
            new(Keys.CapsLock, "Caps", 1.70f),
            new(Keys.A, "A", 1.0f), new(Keys.S, "S", 1.0f), new(Keys.D, "D", 1.0f), new(Keys.F, "F", 1.0f),
            new(Keys.G, "G", 1.0f), new(Keys.H, "H", 1.0f), new(Keys.J, "J", 1.0f), new(Keys.K, "K", 1.0f),
            new(Keys.L, "L", 1.0f), new(Keys.Enter, "Enter", 2.15f),
        ],
        [
            new(Keys.LeftShift, "Shift", 2.10f),
            new(Keys.Z, "Z", 1.0f), new(Keys.X, "X", 1.0f), new(Keys.C, "C", 1.0f), new(Keys.V, "V", 1.0f),
            new(Keys.B, "B", 1.0f), new(Keys.N, "N", 1.0f), new(Keys.M, "M", 1.0f),
            new(Keys.None, "", 1.75f),
            new(Keys.Up, "↑", 1.0f),
            new(Keys.None, "", 1.0f),
        ],
        [
            new(Keys.LeftControl, "Ctrl", 1.55f),
            new(Keys.LeftAlt, "Alt", 1.30f),
            new(Keys.Space, "", 5.80f),
            new(Keys.None, "", 1.20f),
            new(Keys.Left, "←", 1.0f), new(Keys.Down, "↓", 1.0f), new(Keys.Right, "→", 1.0f),
        ],
    ];

    /// <summary>Every key drawn on the Manual keyboard (the KeyDisplay name test walks this list).</summary>
    internal static IReadOnlyList<Keys> KeyboardKeys { get; } =
        KeyboardRows.SelectMany(row => row).Where(k => k.Key != Keys.None).Select(k => k.Key).ToArray();

    private readonly ITextProvider _text;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly InputBindings _bindings;

    // Rebuilt when InputBindings.Version changes, never per frame (NFR-3, R6-17).
    private int _cachedBindingsVersion = int.MinValue;
    private readonly Dictionary<Keys, GameAction[]> _keyMap = new();
    private readonly Dictionary<Keys, HoverInfo> _keyTooltips = new();
    private readonly Dictionary<Keys, string> _capLabels = new();
    private SummaryEntry[] _summaryEntries = [];

    // Rebuilt when the content rectangle changes (window resize).
    private Rectangle _cachedTray;
    private (Keys Key, Rectangle Rect)[] _keyRects = [];
    private Rectangle _cachedCardsArea;
    private Rectangle[] _summaryRowRects = [];

    private ManualCategory _hoveredCategory;
    private Keys _hoveredKey;
    private MouseZone _hoveredMouse;
    private int _hoveredSummaryIndex = -1;

    public ManualInputDiagram(ITextProvider text, BitmapFont font, AmazoniaUiTheme ui, InputBindings bindings)
    {
        _text = text;
        _font = font;
        _ui = ui;
        _bindings = bindings;
    }

    public static Color ColorFor(ManualCategory category) => category switch
    {
        ManualCategory.Movement => MovementAccent,
        ManualCategory.Combat => CombatAccent,
        ManualCategory.World => WorldAccent,
        _ => AmazoniaUiTheme.AmberFillet,
    };

    /// <summary>Rows each card holds, counted from <see cref="GameActionCatalog.ManualRows"/> (no hard-coded sizes).</summary>
    internal static int RowsInCategory(ManualCategory category)
    {
        int count = 0;
        foreach (var row in GameActionCatalog.ManualRows)
        {
            if (row.Category == category)
                count++;
        }
        return count;
    }

    /// <summary>Height of one card row when a card of <paramref name="cardsAreaHeight"/> holds <paramref name="rows"/> rows.</summary>
    internal static int SummaryRowStep(int cardsAreaHeight, int rows) =>
        rows <= 0 ? 0 : (cardsAreaHeight - CardHeaderHeight - CardBottomPadding) / rows;

    /// <summary>Height left for the cards under the trays, for a Manual content area of <paramref name="contentHeight"/>.</summary>
    internal static int CardsAreaHeight(int contentHeight) => contentHeight - DiagramTopOffset - DiagramHeight - CardsGap;

    /// <summary>
    /// Draws the complete visual manual (legend bar, keyboard diagram, mouse diagram, and 3 categorized
    /// quick-reference cards) and returns the tooltip for whatever element the cursor is currently hovering.
    /// </summary>
    public HoverInfo? Draw(SpriteBatch sb, Rectangle content, Point cursor)
    {
        _hoveredCategory = ManualCategory.None;
        _hoveredKey = Keys.None;
        _hoveredMouse = MouseZone.None;
        _hoveredSummaryIndex = -1;

        EnsureBindingCache();

        int topY = content.Y + DiagramTopOffset;
        var kbTray = new Rectangle(content.X, topY, KeyboardTrayWidth, DiagramHeight);
        var mouseTray = new Rectangle(content.X + KeyboardTrayWidth + TrayGap, topY, content.Width - KeyboardTrayWidth - TrayGap, DiagramHeight);
        int cardsY = topY + DiagramHeight + CardsGap;
        var cardsArea = new Rectangle(content.X, cardsY, content.Width, content.Bottom - cardsY);
        EnsureLayoutCache(kbTray, cardsArea);

        // 1. Pre-evaluate hovers so highlighting stays synchronized across keyboard, mouse, and cards.
        HoverInfo? hover = DetectHover(content, cursor, mouseTray);

        // 2. Category legend strip at top
        DrawLegendBar(sb, content);

        // 3. Visual Keyboard (left) + Visual Mouse (right)
        DrawKeyboardTray(sb, kbTray);
        DrawMouseTray(sb, mouseTray);

        // 4. Bottom 3 categorized quick-reference cards
        DrawSummaryCards(sb, cardsArea);

        return hover;
    }

    private HoverInfo? DetectHover(Rectangle content, Point cursor, Rectangle mouseTray)
    {
        // Legend pills
        for (int i = 0; i < Categories.Length; i++)
        {
            if (GetLegendPillRect(content, i).Contains(cursor))
            {
                _hoveredCategory = Categories[i];
                return new HoverInfo(_text.Get(LegendTitleKey(Categories[i])), _text.Get(LegendTipKey(Categories[i])), ColorFor(Categories[i]));
            }
        }

        // Keyboard keys
        for (int i = 0; i < _keyRects.Length; i++)
        {
            var (key, rect) = _keyRects[i];
            if (!rect.Contains(cursor))
                continue;
            _hoveredKey = key;
            return _keyTooltips[key];
        }

        // Mouse diagram zones
        var (lmb, rmb, wheel, mouseBody) = GetMousePartRects(mouseTray);
        if (wheel.Contains(cursor))
        {
            _hoveredMouse = MouseZone.ScrollWheel;
            return new HoverInfo(_text.Get("ui.manual.mouse_wheel_title"), _text.Get("ui.manual.mouse_wheel_desc"), WorldAccent);
        }
        if (lmb.Contains(cursor))
        {
            _hoveredMouse = MouseZone.LeftButton;
            var moveClick = GameActionCatalog.Get(GameAction.MoveClick);
            return new HoverInfo(LeftButtonTitle(), _text.Get(moveClick.DescriptionKey!), MovementAccent);
        }
        if (rmb.Contains(cursor))
        {
            _hoveredMouse = MouseZone.RightButton;
            var attack = GameActionCatalog.Get(GameAction.Attack);
            return new HoverInfo(RightButtonTitle(), _text.Get(attack.DescriptionKey!), CombatAccent);
        }
        if (mouseBody.Contains(cursor))
        {
            _hoveredMouse = MouseZone.Body;
            return new HoverInfo(_text.Get("ui.manual.mouse_aim_title"), _text.Get("ui.manual.mouse_aim_desc"), WorldAccent);
        }

        // Bottom 3 summary cards
        for (int i = 0; i < _summaryRowRects.Length; i++)
        {
            if (!_summaryRowRects[i].Contains(cursor))
                continue;
            _hoveredSummaryIndex = i;
            var entry = _summaryEntries[i];
            return new HoverInfo(entry.HoverTitle, _text.Get(entry.TooltipKey), ColorFor(entry.Category));
        }

        return null;
    }

    private void DrawLegendBar(SpriteBatch sb, Rectangle content)
    {
        for (int i = 0; i < Categories.Length; i++)
        {
            var pill = GetLegendPillRect(content, i);
            bool hovered = _hoveredCategory == Categories[i];
            Color accent = ColorFor(Categories[i]);
            _ui.DrawButtonFrame(sb, pill, hovered);
            _ui.DrawStatDiamond(sb, pill.X + 14, pill.Center.Y, accent);
            var textRect = new Rectangle(pill.X + 24, pill.Y + 1, pill.Width - 30, pill.Height - 2);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get(LegendTitleKey(Categories[i])), textRect,
                hovered ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.42f, minScale: 0.30f);
        }

        string tipHint = _text.Get("ui.manual.diagram_tip");
        var hm = _font.Measure(tipHint, 0.40f);
        _font.Draw(sb, tipHint, new Vector2(content.Right - hm.X - 4, content.Y + 6), AmazoniaUiTheme.TextSubtle, 0.40f);
    }

    private void DrawKeyboardTray(SpriteBatch sb, Rectangle tray)
    {
        _ui.DrawCardPlate(sb, tray, selected: false, UiPanelSurface.Leather);
        _font.Draw(sb, _text.Get("ui.manual.keyboard_title"), new Vector2(tray.X + 14, tray.Y + 7), AmazoniaUiTheme.AmberBright, 0.46f);

        SummaryEntry? hoveredEntry = _hoveredSummaryIndex >= 0 ? _summaryEntries[_hoveredSummaryIndex] : null;

        for (int i = 0; i < _keyRects.Length; i++)
        {
            var (key, rect) = _keyRects[i];
            bool isArrow = key is Keys.Up or Keys.Down or Keys.Left or Keys.Right;
            bool bound = _keyMap.TryGetValue(key, out var actions) && actions.Length > 0;
            ManualCategory cat = bound
                ? GameActionCatalog.CategoryOf(actions![0])
                : isArrow ? ManualCategory.Movement : ManualCategory.None;

            bool effectiveBound = bound || isArrow;
            bool linkedByCategory = _hoveredCategory != ManualCategory.None && cat == _hoveredCategory;
            bool linkedBySummary = hoveredEntry is { } se && Array.IndexOf(se.BoundKeys, key) >= 0;
            bool hovered = _hoveredKey == key || linkedByCategory || linkedBySummary;
            Color accent = ColorFor(cat);

            _ui.DrawKeyCap(sb, _font, rect, _capLabels[key], effectiveBound, hovered, accent);

            if (effectiveBound)
                sb.Draw(_ui.Pixel, new Rectangle(rect.Right - 6, rect.Y + 3, 3, 3), accent);
        }
    }

    private void DrawMouseTray(SpriteBatch sb, Rectangle tray)
    {
        _ui.DrawCardPlate(sb, tray, selected: false, UiPanelSurface.Leather);
        _font.Draw(sb, _text.Get("ui.manual.mouse_title"), new Vector2(tray.X + 14, tray.Y + 7), AmazoniaUiTheme.AmberBright, 0.46f);

        SummaryEntry? hoveredEntry = _hoveredSummaryIndex >= 0 ? _summaryEntries[_hoveredSummaryIndex] : null;
        var (lmb, rmb, wheel, body) = GetMousePartRects(tray);

        bool lmbHot = _hoveredMouse == MouseZone.LeftButton
            || _hoveredCategory == ManualCategory.Movement
            || hoveredEntry?.MouseTarget == MouseZone.LeftButton;
        bool rmbHot = _hoveredMouse == MouseZone.RightButton
            || _hoveredCategory == ManualCategory.Combat
            || hoveredEntry?.MouseTarget == MouseZone.RightButton;
        bool wheelHot = _hoveredMouse == MouseZone.ScrollWheel
            || _hoveredCategory is ManualCategory.World or ManualCategory.Combat
            || hoveredEntry?.MouseTarget == MouseZone.ScrollWheel;
        bool bodyHot = _hoveredMouse == MouseZone.Body;

        var px = _ui.Pixel;

        // Cable leading up from the mouse nose
        int cableX = body.Center.X - 1;
        sb.Draw(px, new Rectangle(cableX, tray.Y + 28, 3, body.Y - (tray.Y + 28)), new Color(92, 110, 94, 185));

        // Lower palm shell (carved wood plate instead of raw flat box)
        var palmRect = new Rectangle(body.X, lmb.Bottom + 3, body.Width, body.Bottom - (lmb.Bottom + 3));
        _ui.DrawCardPlate(sb, palmRect, bodyHot, UiPanelSurface.Wood,
            bodyHot ? AmazoniaUiTheme.AmberBright : new Color(96, 114, 96, 220));
        _ui.DrawStatDiamond(sb, palmRect.Center.X, palmRect.Y + 11, bodyHot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet * 0.7f);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.manual.mouse_aim_short"),
            new Rectangle(palmRect.X + 6, palmRect.Y + 18, palmRect.Width - 12, palmRect.Height - 24),
            bodyHot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextSubtle, maxScale: 0.38f, minScale: 0.28f);

        // Left button (Move / Interact)
        DrawMouseButton(sb, lmb, _text.Get("ui.manual.mouse_lmb_short"), MovementAccent, lmbHot);

        // Right button (Basic Attack)
        DrawMouseButton(sb, rmb, _text.Get("ui.manual.mouse_rmb_short"), CombatAccent, rmbHot);

        // Center scroll wheel
        Color wheelFill = wheelHot ? Color.Lerp(new Color(32, 46, 40), WorldAccent, 0.55f) : new Color(26, 42, 44, 245);
        sb.Draw(px, wheel, wheelFill);
        DrawBorder(sb, wheel, wheelHot ? 2 : 1, wheelHot ? AmazoniaUiTheme.AmberBright : WorldAccent);
        for (int ty = wheel.Y + 6; ty < wheel.Bottom - 5; ty += 6)
            sb.Draw(px, new Rectangle(wheel.X + 3, ty, wheel.Width - 6, 2), new Color(180, 220, 226, 150));

        // Two concise legend lines at the bottom of the mouse tray
        int noteY = body.Bottom + 12;
        DrawMouseLegendRow(sb, tray.X + 14, noteY, tray.Width - 28, MovementAccent,
            _text.Get("ui.manual.mouse_lmb_tag"), _text.Get("ui.manual.mouse_lmb_brief"), lmbHot);
        DrawMouseLegendRow(sb, tray.X + 14, noteY + 24, tray.Width - 28, CombatAccent,
            _text.Get("ui.manual.mouse_rmb_tag"), _text.Get("ui.manual.mouse_rmb_brief"), rmbHot);
    }

    private void DrawMouseButton(SpriteBatch sb, Rectangle rect, string label, Color accent, bool hot)
    {
        _ui.DrawKeyCap(sb, _font, rect, label, bound: true, hovered: hot, accent);
    }

    private void DrawMouseLegendRow(SpriteBatch sb, int x, int y, int width, Color accent, string tag, string brief, bool hot)
    {
        _ui.DrawStatDiamond(sb, x + 4, y + 8, accent);
        _font.Draw(sb, tag, new Vector2(x + 12, y), hot ? AmazoniaUiTheme.AmberBright : accent, 0.40f);
        var tm = _font.Measure(tag, 0.40f);
        var briefRect = new Rectangle(x + 18 + (int)tm.X, y - 1, Math.Max(40, width - 20 - (int)tm.X), 20);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, brief, briefRect, hot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.39f, minScale: 0.28f);
    }

    private void DrawSummaryCards(SpriteBatch sb, Rectangle area)
    {
        int cardW = (area.Width - CardsGap * 2) / 3;

        for (int c = 0; c < Categories.Length; c++)
        {
            var card = new Rectangle(area.X + c * (cardW + CardsGap), area.Y, cardW, area.Height);
            Color accent = ColorFor(Categories[c]);
            bool catHot = _hoveredCategory == Categories[c];
            _ui.DrawCardPlate(sb, card, catHot, UiPanelSurface.Leather, catHot ? accent : accent * 0.65f);

            _ui.DrawStatDiamond(sb, card.X + 14, card.Y + 13, accent);
            _font.Draw(sb, _text.Get(LegendTitleKey(Categories[c])), new Vector2(card.X + 24, card.Y + 5), AmazoniaUiTheme.AmberBright, 0.44f);
            _ui.DrawDivider(sb, card.X + 10, card.Y + 26, card.Width - 20, accent * 0.50f);
        }

        for (int index = 0; index < _summaryEntries.Length; index++)
        {
            var entry = _summaryEntries[index];
            var rect = _summaryRowRects[index];
            bool rowHot = _hoveredSummaryIndex == index
                || (_hoveredCategory != ManualCategory.None && entry.Category == _hoveredCategory)
                || (_hoveredKey != Keys.None && Array.IndexOf(entry.BoundKeys, _hoveredKey) >= 0)
                || (_hoveredMouse != MouseZone.None && entry.MouseTarget == _hoveredMouse);

            if (rowHot)
                sb.Draw(_ui.Pixel, rect, new Color(46, 68, 52, 165));

            Color accent = ColorFor(entry.Category);
            var keyBox = new Rectangle(rect.X + 2, rect.Y + 1, 92, rect.Height - 2);
            _ui.DrawKeyCap(sb, _font, keyBox, entry.KeyBadge, bound: true, hovered: rowHot, accent);

            var labelRect = new Rectangle(keyBox.Right + 8, rect.Y + 1, rect.Right - keyBox.Right - 10, rect.Height - 2);
            string label = _text.Get(entry.LabelKey);
            float scale = 0.39f;
            var lm = _font.Measure(label, scale);
            if (lm.X > labelRect.Width)
                scale = MathF.Max(0.28f, scale * (labelRect.Width / lm.X));
            var fm = _font.Measure(label, scale);
            _font.Draw(sb, label, new Vector2(labelRect.X, labelRect.Y + (labelRect.Height - fm.Y) * 0.5f),
                rowHot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, scale);
        }
    }

    // ---- Binding-dependent data (rebuilt only when InputBindings.Version changes) -------------------

    private void EnsureBindingCache()
    {
        if (_cachedBindingsVersion == _bindings.Version)
            return;
        _cachedBindingsVersion = _bindings.Version;

        _keyMap.Clear();
        var grouped = new Dictionary<Keys, List<GameAction>>();
        foreach (var action in GameActionCatalog.ManualKeyboardActions)
        {
            var key = _bindings.GetKey(action);
            if (key == Keys.None)
                continue;
            if (!grouped.TryGetValue(key, out var list))
                grouped[key] = list = [];
            list.Add(action);
        }
        foreach (var (key, list) in grouped)
            _keyMap[key] = list.ToArray();

        _summaryEntries = BuildSummaryEntries();

        _capLabels.Clear();
        _keyTooltips.Clear();
        foreach (var row in KeyboardRows)
        {
            foreach (var def in row)
            {
                if (def.Key == Keys.None)
                    continue;
                _capLabels[def.Key] = def.Label.Length > 0 ? def.Label : KeyDisplay.For(_text, def.Key);
                _keyTooltips[def.Key] = BuildKeyTooltip(def.Key);
            }
        }
    }

    private SummaryEntry[] BuildSummaryEntries()
    {
        var rows = GameActionCatalog.ManualRows;
        var entries = new SummaryEntry[rows.Count];
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var boundKeys = new List<Keys>();
            foreach (var action in row.Actions)
            {
                if (_bindings.GetKey(action) is var key && key != Keys.None)
                    AddUnique(boundKeys, key);
                foreach (var fixedKey in InputBindings.GetFixedKeys(action))
                    AddUnique(boundKeys, fixedKey);
            }

            string badge = FormatBadge(row);
            entries[i] = new SummaryEntry(
                row.Category,
                row.ShortLabelKey,
                row.DescriptionKey,
                boundKeys.ToArray(),
                badge,
                $"{_text.Get(row.ShortLabelKey)} ({badge})",
                row.MouseZone switch
                {
                    ManualMouseZone.LeftButton => MouseZone.LeftButton,
                    ManualMouseZone.RightButton => MouseZone.RightButton,
                    ManualMouseZone.ScrollWheel => MouseZone.ScrollWheel,
                    _ => MouseZone.None,
                });
        }
        return entries;
    }

    /// <summary>"WASD" (concat), "1-4" (range), "Q / R" (slash); a mouse-only action shows its button.</summary>
    private string FormatBadge(ManualRowInfo row)
    {
        var parts = new string[row.Actions.Count];
        for (int i = 0; i < parts.Length; i++)
            parts[i] = BadgePart(row.Actions[i]);

        return row.Badge switch
        {
            ManualBadgeStyle.Concat => string.Concat(parts),
            ManualBadgeStyle.Range when parts.Length > 1 => $"{parts[0]}-{parts[^1]}",
            ManualBadgeStyle.Slash => string.Join(" / ", parts),
            _ => parts.Length > 0 ? parts[0] : string.Empty,
        };
    }

    private string BadgePart(GameAction action)
    {
        var key = _bindings.GetKey(action);
        if (key != Keys.None)
            return KeyDisplay.For(_text, key);

        return GameActionCatalog.Get(action).Mouse switch
        {
            MouseButtonBinding.Left => _text.Get("ui.manual.mouse_lmb_short"),
            MouseButtonBinding.Right => _text.Get("ui.manual.mouse_rmb_short"),
            _ => string.Empty,
        };
    }

    private HoverInfo BuildKeyTooltip(Keys key)
    {
        if (_keyMap.TryGetValue(key, out var actions) && actions.Length > 0)
        {
            var primary = GameActionCatalog.Get(actions[0]);
            string title = $"{KeyDisplay.For(_text, key)} - {(primary.LabelKey is { } labelKey ? _text.Get(labelKey) : actions[0].ToString())}";
            var lines = new List<string>();
            foreach (var action in actions)
            {
                if (GameActionCatalog.Get(action).DescriptionKey is { } descKey)
                    AddUnique(lines, _text.Get(descKey));
            }

            // Mention Bornal preview rotation when Q/E matches it too.
            if (key == _bindings.GetKey(GameAction.RotatePreviewLeft) || key == _bindings.GetKey(GameAction.RotatePreviewRight))
                AddUnique(lines, _text.Get(GameActionCatalog.Get(GameAction.RotatePreviewLeft).DescriptionKey!));

            return new HoverInfo(title, string.Join("\n", lines), ColorFor(primary.Category));
        }

        if (key is Keys.Up or Keys.Down or Keys.Left or Keys.Right)
            return new HoverInfo(_text.Get("ui.manual.arrows_title"), _text.Get("ui.manual.move_desc"), MovementAccent);

        return new HoverInfo(KeyDisplay.For(_text, key), _text.Get("ui.manual.key_unbound"), AmazoniaUiTheme.MossMuted);
    }

    private string? _leftButtonTitle;
    private string? _rightButtonTitle;

    /// <summary>"Botão Esquerdo do Mouse (M1)": the button name comes from ui.mousename.Left, built once.</summary>
    internal string LeftButtonTitle() =>
        _leftButtonTitle ??= string.Format(System.Globalization.CultureInfo.InvariantCulture,
            _text.Get(GameActionCatalog.Get(GameAction.MoveClick).LabelKey!), _text.Get("ui.mousename.Left"));

    /// <summary>"Botão Direito do Mouse (M2)": the button name comes from ui.mousename.Right, built once.</summary>
    internal string RightButtonTitle() =>
        _rightButtonTitle ??= string.Format(System.Globalization.CultureInfo.InvariantCulture,
            _text.Get(GameActionCatalog.Get(GameAction.Attack).LabelKey!), _text.Get("ui.mousename.Right"));

    private static void AddUnique<T>(List<T> list, T value)
    {
        if (!list.Contains(value))
            list.Add(value);
    }

    // ---- Layout (rebuilt only when the content rectangle changes) ------------------------------------

    private void EnsureLayoutCache(Rectangle keyboardTray, Rectangle cardsArea)
    {
        if (keyboardTray != _cachedTray || _keyRects.Length == 0)
        {
            _cachedTray = keyboardTray;
            _keyRects = ComputeKeyRects(keyboardTray);
        }
        if (cardsArea != _cachedCardsArea || _summaryRowRects.Length != _summaryEntries.Length)
        {
            _cachedCardsArea = cardsArea;
            _summaryRowRects = ComputeSummaryRowRects(cardsArea, _summaryEntries);
        }
    }

    private static (Keys Key, Rectangle Rect)[] ComputeKeyRects(Rectangle tray)
    {
        const int padX = 12;
        const int startY = 30;
        const int gap = 4;
        float availW = tray.Width - padX * 2;
        int curY = tray.Y + startY;
        var rects = new List<(Keys, Rectangle)>();

        for (int r = 0; r < KeyboardRows.Length; r++)
        {
            var row = KeyboardRows[r];
            float totalUnits = 0f;
            int count = row.Length;
            foreach (var k in row)
                totalUnits += k.Units;

            float unitW = (availW - gap * (count - 1)) / totalUnits;
            float curX = tray.X + padX;
            int rowH = KeyboardRowHeights[r];

            for (int c = 0; c < count; c++)
            {
                float w = row[c].Units * unitW;
                if (row[c].Key != Keys.None)
                    rects.Add((row[c].Key, new Rectangle((int)MathF.Round(curX), curY, Math.Max(14, (int)MathF.Round(w)), rowH)));
                curX += w + gap;
            }
            curY += rowH + (r == 0 ? 8 : 5);
        }
        return rects.ToArray();
    }

    private static (Rectangle Lmb, Rectangle Rmb, Rectangle Wheel, Rectangle Body) GetMousePartRects(Rectangle tray)
    {
        const int bodyW = 132;
        const int bodyH = 166;
        int bx = tray.Center.X - bodyW / 2;
        int by = tray.Y + 38;
        var body = new Rectangle(bx, by, bodyW, bodyH);

        const int wheelW = 18;
        const int wheelH = 40;
        int btnH = 66;
        int halfW = (bodyW - wheelW - 8) / 2;

        var lmb = new Rectangle(bx, by, halfW, btnH);
        var wheel = new Rectangle(bx + halfW + 4, by + 12, wheelW, wheelH);
        var rmb = new Rectangle(wheel.Right + 4, by, body.Right - (wheel.Right + 4), btnH);
        return (lmb, rmb, wheel, body);
    }

    /// <summary>Each card splits its height evenly among the rows the table gives it (cards size to their content).</summary>
    private static Rectangle[] ComputeSummaryRowRects(Rectangle area, SummaryEntry[] entries)
    {
        int cardW = (area.Width - CardsGap * 2) / 3;
        int[] rowCounts = new int[Categories.Length];
        int[] rowSteps = new int[Categories.Length];
        for (int c = 0; c < Categories.Length; c++)
            rowSteps[c] = SummaryRowStep(area.Height, RowsInCategory(Categories[c]));

        var rects = new Rectangle[entries.Length];
        for (int i = 0; i < entries.Length; i++)
        {
            int col = Array.IndexOf(Categories, entries[i].Category);
            if (col < 0)
                col = Categories.Length - 1;
            int row = rowCounts[col]++;
            int cardX = area.X + col * (cardW + CardsGap);
            int ry = area.Y + CardHeaderHeight + row * rowSteps[col];
            rects[i] = new Rectangle(cardX + 8, ry, cardW - 16, Math.Max(18, rowSteps[col] - 2));
        }
        return rects;
    }

    private static Rectangle GetLegendPillRect(Rectangle content, int index)
    {
        int x = content.X;
        for (int i = 0; i < index; i++)
            x += LegendPillWidths[i] + 8;
        return new Rectangle(x, content.Y, LegendPillWidths[index], 26);
    }

    private static string LegendTitleKey(ManualCategory category) => category switch
    {
        ManualCategory.Movement => "ui.manual.cat.movement",
        ManualCategory.Combat => "ui.manual.cat.combat",
        _ => "ui.manual.cat.world",
    };

    private static string LegendTipKey(ManualCategory category) => category switch
    {
        ManualCategory.Movement => "ui.manual.cat.movement_tip",
        ManualCategory.Combat => "ui.manual.cat.combat_tip",
        _ => "ui.manual.cat.world_tip",
    };

    private void DrawBorder(SpriteBatch sb, Rectangle rect, int thickness, Color color)
    {
        var px = _ui.Pixel;
        sb.Draw(px, new Rectangle(rect.X, rect.Y, rect.Width, thickness), color);
        sb.Draw(px, new Rectangle(rect.X, rect.Bottom - thickness, rect.Width, thickness), color);
        sb.Draw(px, new Rectangle(rect.X, rect.Y, thickness, rect.Height), color);
        sb.Draw(px, new Rectangle(rect.Right - thickness, rect.Y, thickness, rect.Height), color);
    }
}
