using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Scenes.MainMenu;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Profiles;

/// <summary>
/// 3-slot Save Profile selection screen (P16/P41): continue saved profiles, start a new journey
/// with chosen difficulty (keyboard or mouse), or delete an existing profile with compact inline
/// confirmation buttons and simple hover tooltips. A save file that was found corrupted and replaced (V29) or that
/// cannot be read right now is reported on the panel instead of crashing; while the file is unreadable no journey
/// starts, so a new profile can never overwrite one that is only temporarily out of reach.
/// </summary>
public sealed class ProfileSelectScene : IScene, IDisposable
{
    private const int SlotCount = 3;
    private const int PanelWidth = 860;
    private const int PanelHeight = 560;
    private const int DeleteButtonGap = 12;
    private readonly IReadOnlyList<string> _difficultyOrder; // gentlest to harshest, from the data (CampaignStart)

    private readonly ITextProvider _text;
    private readonly KeyLabels _keys;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly EventBus _events;
    private readonly ISaveRepository _saves;
    private readonly GameDataSet? _gameData;
    private readonly Action<int, string, SessionSnapshot?> _onSelectProfile;
    private readonly Action _onBack;
    private readonly GraphicsDevice? _device;
    private readonly AssetCatalog? _assets;
    private readonly ILog? _log;
    private TitleBackdrop? _backdrop;

    private readonly SaveSlotSummary?[] _slots = new SaveSlotSummary?[SlotCount];
    private readonly int[] _slotDifficultyIndices = new int[SlotCount];
    private readonly int _defaultDifficultyIndex;
    private float _uiWidth = DisplayService.VirtualWidth;
    private float _uiHeight = DisplayService.VirtualHeight;
    private int _selectedSlot;
    private readonly ProfileDeleteConfirmation _deleteConfirmation = new();
    private bool _storageUnavailable;
    private bool _pointerDown;
    private Point _lastCursor;
    private string? _tooltipTitle;
    private string? _tooltipBody;
    private Color? _tooltipAccent;

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    private static int IndexOf(IReadOnlyList<string> ids, string id)
    {
        for (int i = 0; i < ids.Count; i++)
            if (string.Equals(ids[i], id, StringComparison.Ordinal))
                return i;
        return -1;
    }

    public ProfileSelectScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        ISaveRepository saves,
        GameDataSet? gameData,
        string defaultDifficultyId,
        Action<int, string, SessionSnapshot?> onSelectProfile,
        Action onBack,
        GraphicsDevice? device = null,
        AssetCatalog? assets = null,
        ILog? log = null)
    {
        _text = text;
        _keys = new KeyLabels(text, bindings: null); // the profile screen names only fixed UI keys
        _font = font;
        _ui = ui;
        _events = events;
        _saves = saves;
        _gameData = gameData;
        _onSelectProfile = onSelectProfile;
        _onBack = onBack;
        _device = device;
        _assets = assets;
        _log = log;

        _difficultyOrder = gameData is not null ? CampaignStart.DifficultyOrder(gameData) : [defaultDifficultyId];
        int idx = IndexOf(_difficultyOrder, defaultDifficultyId);
        _defaultDifficultyIndex = idx >= 0 ? idx : Math.Max(0, _difficultyOrder.Count / 2); // the middle preset
        Array.Fill(_slotDifficultyIndices, _defaultDifficultyIndex);
    }

    public void Enter()
    {
        _selectedSlot = 0;
        _deleteConfirmation.Close();
        _tooltipTitle = null;
        _tooltipBody = null;
        if (_device is not null && _log is not null)
            _backdrop = new TitleBackdrop(_device, _ui, _assets, _log);
        RefreshSlots();
    }

    public void Exit() => Dispose();

    public void Dispose()
    {
        _backdrop?.Dispose();
        _backdrop = null;
    }

    private CursorState _cursorState;

    public CursorState Cursor => _cursorState;

    public void Update(in FrameTime time, in InputFrame input)
    {
        var panel = GetPanelRect(_uiWidth, _uiHeight);
        var mouse = input.VirtualCursor;
        bool clicked = input.IsPressed(GameAction.UiClick);
        _pointerDown = input.IsHeld(GameAction.UiClick);
        _lastCursor = mouse;
        _cursorState = CursorState.Default;
        _tooltipTitle = null;
        _tooltipBody = null;
        _tooltipAccent = null;
        _backdrop?.Update(time.RealDeltaSeconds, mouse.ToVector2(), boostFire: false, _uiWidth, _uiHeight);

        var backRect = GetBackButtonRect(panel);
        if (backRect.Contains(mouse))
        {
            _cursorState = CursorState.Hover;
            _tooltipTitle = _text.Get("ui.settings.back");
            _tooltipBody = _text.Get("ui.profiles.tooltip.back");
            if (clicked)
            {
                _events.Publish(new UiFeedback(UiSound.Back));
                _onBack();
                return;
            }
        }

        if (input.IsPressed(GameAction.Cancel))
        {
            if (_deleteConfirmation.IsOpen)
            {
                _deleteConfirmation.Close();
                _events.Publish(new UiFeedback(UiSound.Back));
                return;
            }
            _events.Publish(new UiFeedback(UiSound.Back));
            _onBack();
            return;
        }

        for (int i = 0; i < SlotCount; i++)
        {
            var cardRect = GetCardRect(panel, i);
            if (!cardRect.Contains(mouse))
                continue;

            _cursorState = CursorState.Hover;
            // A resting pointer keeps the keyboard's choice; only moving or clicking selects the card (R6-N3).
            if (_selectedSlot != i && (input.PointerMoved || clicked))
            {
                _selectedSlot = i;
                _deleteConfirmation.Close();
            }
            if (_selectedSlot != i)
                continue;

            if (_slots[i] is not null)
            {
                if (_deleteConfirmation.IsOpenFor(i))
                {
                    var confirmRect = GetConfirmDeleteRect(cardRect);
                    var cancelRect = GetCancelDeleteRect(cardRect);
                    // A moving pointer carries the keyboard focus, so the highlighted button is the one Enter picks; a
                    // resting pointer leaves it alone, and the tooltip only describes the focused button so the two agree.
                    if (confirmRect.Contains(mouse))
                    {
                        if (input.PointerMoved)
                            _deleteConfirmation.Focus(confirm: true);
                        if (_deleteConfirmation.ConfirmFocused)
                        {
                            _tooltipTitle = _text.Get("ui.profiles.confirm_delete");
                            _tooltipBody = _text.Get("ui.profiles.tooltip.confirm_delete");
                            _tooltipAccent = AmazoniaUiTheme.BloodBright;
                        }
                        if (clicked)
                        {
                            ExecuteDelete(i);
                            return;
                        }
                        continue;
                    }

                    if (cancelRect.Contains(mouse))
                    {
                        if (input.PointerMoved)
                            _deleteConfirmation.Focus(confirm: false);
                        if (!_deleteConfirmation.ConfirmFocused)
                        {
                            _tooltipTitle = _text.Get("ui.profiles.cancel_delete");
                            _tooltipBody = _text.Get("ui.profiles.tooltip.cancel_delete");
                        }
                        if (clicked)
                        {
                            _deleteConfirmation.Close();
                            _events.Publish(new UiFeedback(UiSound.Back));
                            return;
                        }
                        continue;
                    }
                }
                else
                {
                    var delRect = GetDeleteRect(cardRect);
                    if (delRect.Contains(mouse))
                    {
                        _tooltipTitle = _text.Get("ui.profiles.delete");
                        _tooltipBody = _text.Get("ui.profiles.tooltip.delete");
                        _tooltipAccent = AmazoniaUiTheme.BloodBright;
                        if (clicked)
                        {
                            BeginDeleteConfirmation(i);
                            return;
                        }
                        continue;
                    }
                }

                _tooltipTitle = _text.Get("ui.profiles.continue");
                _tooltipBody = _text.Get("ui.profiles.tooltip.continue");
                if (clicked)
                {
                    LaunchSelectedSlot();
                    return;
                }
            }
            else
            {
                var prevRect = GetDiffPrevRect(cardRect);
                var nextRect = GetDiffNextRect(cardRect);
                var diffArea = GetDiffGroupRect(cardRect);
                if (prevRect.Contains(mouse) || nextRect.Contains(mouse) || diffArea.Contains(mouse))
                {
                    string diffId = _difficultyOrder[_slotDifficultyIndices[i]];
                    _tooltipTitle = $"{_text.Get("ui.profiles.difficulty")}: {_text.Get($"ui.settings.diff.{diffId}")}";
                    _tooltipBody = _text.Get($"ui.profiles.tooltip.diff.{diffId}");
                    if (clicked)
                    {
                        int dir = prevRect.Contains(mouse) ? -1 : +1;
                        _slotDifficultyIndices[i] = (_slotDifficultyIndices[i] + dir + _difficultyOrder.Count) % _difficultyOrder.Count;
                        _events.Publish(new UiFeedback(UiSound.Select));
                        return;
                    }
                    continue;
                }

                _tooltipTitle = _text.Get("ui.profiles.create");
                _tooltipBody = _text.Get("ui.profiles.tooltip.new");
                if (clicked)
                {
                    LaunchSelectedSlot();
                    return;
                }
            }
        }

        // Fixed UI keys (arrows and WASD always, Del to delete), not the rebindable movement actions (V26).
        if (_deleteConfirmation.IsOpen && (input.IsPressed(GameAction.NavigateLeft) || input.IsPressed(GameAction.NavigateRight)))
        {
            // Confirmar sits left of Cancelar.
            _deleteConfirmation.Focus(confirm: input.IsPressed(GameAction.NavigateLeft));
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (_deleteConfirmation.IsOpen && (input.IsPressed(GameAction.NavigateUp) || input.IsPressed(GameAction.NavigateDown)))
        {
            // The keyboard stays on the two buttons while the confirmation is open (ui.profiles.hint_delete: "Setas").
            _deleteConfirmation.ToggleFocus();
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateDown))
        {
            _selectedSlot = (_selectedSlot + 1) % SlotCount;
            _deleteConfirmation.Close();
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateUp))
        {
            _selectedSlot = (_selectedSlot - 1 + SlotCount) % SlotCount;
            _deleteConfirmation.Close();
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (_slots[_selectedSlot] is null && input.IsPressed(GameAction.NavigateLeft))
        {
            _slotDifficultyIndices[_selectedSlot] = (_slotDifficultyIndices[_selectedSlot] - 1 + _difficultyOrder.Count) % _difficultyOrder.Count;
            _events.Publish(new UiFeedback(UiSound.Select));
        }
        else if (_slots[_selectedSlot] is null && input.IsPressed(GameAction.NavigateRight))
        {
            _slotDifficultyIndices[_selectedSlot] = (_slotDifficultyIndices[_selectedSlot] + 1) % _difficultyOrder.Count;
            _events.Publish(new UiFeedback(UiSound.Select));
        }
        else if (input.IsPressed(GameAction.DeleteEntry) && _slots[_selectedSlot] is not null)
        {
            // Del opens the confirmation and Del again closes it: only Confirmar deletes (R6-06).
            if (_deleteConfirmation.ToggleWithDeleteKey(_selectedSlot))
                _events.Publish(new UiFeedback(UiSound.Alert));
            else
                _events.Publish(new UiFeedback(UiSound.Back));
        }
        else if (input.IsPressed(GameAction.MenuConfirm))
        {
            // With a confirmation open, Enter presses the focused button (Cancelar unless the player moved to Confirmar).
            if (_deleteConfirmation.IsOpen)
            {
                int toDelete = _deleteConfirmation.ActivateFocused();
                if (toDelete >= 0)
                    ExecuteDelete(toDelete);
                else
                    _events.Publish(new UiFeedback(UiSound.Back));
            }
            else
            {
                LaunchSelectedSlot();
            }
        }
    }

    public void Draw(RenderContext context)
    {
        var sb = context.SpriteBatch;
        var display = context.Display;
        float w = display.UiWidth;
        float h = display.UiHeight;
        _uiWidth = w;
        _uiHeight = h;

        context.Device.Clear(new Color(7, 13, 10));
        _backdrop?.Draw(sb, display.UiTransform, w, h);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        // Soft canopy dim over the animated forest backdrop so the carved profile panel stands out clearly
        sb.Draw(_ui.Pixel, new Rectangle(0, 0, (int)w + 1, (int)h + 1), new Color(5, 10, 8, _backdrop is not null ? 148 : 0));
        sb.Draw(_ui.Vignette, new Rectangle(0, 0, (int)w, (int)h), Color.White);

        var panel = GetPanelRect(w, h);
        _ui.DrawCarvedPanel(sb, panel, warmBorder: true, UiPanelSurface.Bark);

        // Carved top amber medallion crest
        _ui.DrawMedallionSocket(sb, new Rectangle(panel.Center.X - 18, panel.Y - 18, 36, 36), "node_chosen");
        _ui.DrawIcon(sb, "amber", new Rectangle(panel.Center.X - 10, panel.Y - 10, 20, 20), Color.White);

        string title = _text.Get("ui.profiles.title");
        string sub = _text.Get("ui.profiles.subtitle");
        _font.Draw(sb, title, new Vector2(panel.X + 32, panel.Y + 22), new Color(4, 8, 6, 210), 0.96f);
        _font.Draw(sb, title, new Vector2(panel.X + 30, panel.Y + 20), AmazoniaUiTheme.AmberBright, 0.96f);
        _font.Draw(sb, sub, new Vector2(panel.X + 30, panel.Y + 56), AmazoniaUiTheme.TextSubtle, 0.52f);
        _ui.DrawDivider(sb, panel.X + 30, panel.Y + 84, panel.Width - 60);

        for (int i = 0; i < SlotCount; i++)
        {
            var card = GetCardRect(panel, i);
            bool sel = i == _selectedSlot;
            var summary = _slots[i];

            _ui.DrawCardPlate(sb, card, sel, summary is not null ? UiPanelSurface.Leather : UiPanelSurface.Wood);

            if (summary is { } s)
            {
                ClassDefinition? cls = null;
                bool hasClass = _gameData?.Classes.TryGetValue(s.ClassId, out cls) == true;
                string className = hasClass && cls is not null ? cls.DisplayName : s.ClassId;
                string elementIcon = cls?.ElementId ?? "amber";
                string zoneName = _gameData?.Zones.TryGetValue(s.CurrentZoneId, out var z) == true
                    ? z.DisplayName
                    : s.CurrentZoneId;

                var socketRect = new Rectangle(card.X + 14, card.Y + (card.Height - 60) / 2, 60, 60);
                _ui.DrawMedallionSocket(sb, socketRect, sel ? "node_chosen" : "node_available");
                _ui.DrawIcon(sb, elementIcon, new Rectangle(socketRect.X + 11, socketRect.Y + 11, 38, 38), Color.White);

                if (sel)
                    _ui.DrawStatDiamond(sb, card.X + 86, card.Y + 26, AmazoniaUiTheme.AmberBright);

                int textX = sel ? card.X + 98 : card.X + 86;
                _font.Draw(sb, $"{_text.Get("ui.profiles.slot")} {s.SlotIndex}  -  {s.ProfileName}",
                    new Vector2(textX, card.Y + 14), AmazoniaUiTheme.AmberBright, 0.64f);
                _font.Draw(sb, $"{className}  |  {_text.Get("ui.hud.level")} {s.Level}  |  {zoneName}",
                    new Vector2(card.X + 86, card.Y + 46), AmazoniaUiTheme.TextPrimary, 0.50f);
                _font.Draw(sb, $"{FormatDuration(s.PlayedSeconds)}  -  {_text.Get("ui.profiles.continue")}",
                    new Vector2(card.X + 86, card.Y + 72), sel ? AmazoniaUiTheme.AmberBright * 0.92f : AmazoniaUiTheme.MossMuted, 0.45f);

                if (_deleteConfirmation.IsOpenFor(i))
                {
                    var confirmRect = GetConfirmDeleteRect(card);
                    var cancelRect = GetCancelDeleteRect(card);
                    bool confirmFocused = _deleteConfirmation.ConfirmFocused;
                    bool confirmPressed = _pointerDown && confirmRect.Contains(_lastCursor);
                    bool cancelPressed = _pointerDown && cancelRect.Contains(_lastCursor);

                    _ui.DrawButtonFrame(sb, confirmRect, selected: confirmFocused || confirmRect.Contains(_lastCursor),
                        pressed: confirmPressed, tint: new Color(246, 152, 146));
                    AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.profiles.confirm_delete"), confirmRect,
                        confirmFocused ? Color.White : new Color(255, 224, 216), maxScale: 0.46f, minScale: 0.30f);

                    _ui.DrawButtonFrame(sb, cancelRect, selected: !confirmFocused || cancelRect.Contains(_lastCursor),
                        pressed: cancelPressed);
                    AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.profiles.cancel_delete"), cancelRect,
                        !confirmFocused ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.46f, minScale: 0.30f);
                }
                else
                {
                    var delRect = GetDeleteRect(card);
                    bool hoverDel = delRect.Contains(_lastCursor);
                    _ui.DrawButtonFrame(sb, delRect, selected: hoverDel, pressed: _pointerDown && hoverDel,
                        tint: hoverDel ? new Color(246, 156, 150) : new Color(214, 156, 150));
                    AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.profiles.delete"), delRect,
                        hoverDel ? Color.White : new Color(240, 166, 158), maxScale: 0.46f, minScale: 0.30f);
                }
            }
            else
            {
                var socketRect = new Rectangle(card.X + 16, card.Y + (card.Height - 54) / 2, 54, 54);
                _ui.DrawMedallionSocket(sb, socketRect, sel ? "node_available" : "node_locked");
                _ui.DrawIcon(sb, "amber", new Rectangle(socketRect.X + 12, socketRect.Y + 12, 30, 30), Color.White * (sel ? 0.85f : 0.55f));

                if (sel)
                    _ui.DrawStatDiamond(sb, card.X + 86, card.Y + 34, AmazoniaUiTheme.AmberBright);

                int textX = sel ? card.X + 98 : card.X + 86;
                _font.Draw(sb, $"{_text.Get("ui.profiles.slot")} {i + 1}  -  {_text.Get("ui.profiles.empty")}",
                    new Vector2(textX, card.Y + 22), sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.60f);
                _font.Draw(sb, _text.Get("ui.profiles.create"),
                    new Vector2(card.X + 86, card.Y + 58), sel ? new Color(204, 222, 198) : AmazoniaUiTheme.MossMuted, 0.48f);

                // Clickable difficulty stepper on empty slots with carved button affordance
                var prevRect = GetDiffPrevRect(card);
                var boxRect = GetDiffBoxRect(card);
                var nextRect = GetDiffNextRect(card);
                string diffHeader = _text.Get("ui.profiles.difficulty");
                var hm = _font.Measure(diffHeader, 0.40f);
                _font.Draw(sb, diffHeader, new Vector2(boxRect.Center.X - hm.X * 0.5f, card.Y + 14), AmazoniaUiTheme.TextSubtle, 0.40f);

                bool hoverPrev = prevRect.Contains(_lastCursor);
                bool hoverNext = nextRect.Contains(_lastCursor);
                _ui.DrawButtonFrame(sb, prevRect, hoverPrev, pressed: _pointerDown && hoverPrev);
                AmazoniaUiTheme.DrawTextFitted(sb, _font, "<", prevRect, hoverPrev ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.52f);

                _ui.DrawCardPlate(sb, boxRect, sel, UiPanelSurface.Wood);
                string diffLabel = _text.Get($"ui.settings.diff.{_difficultyOrder[_slotDifficultyIndices[i]]}");
                AmazoniaUiTheme.DrawTextFitted(sb, _font, diffLabel, boxRect, sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.48f);

                _ui.DrawButtonFrame(sb, nextRect, hoverNext, pressed: _pointerDown && hoverNext);
                AmazoniaUiTheme.DrawTextFitted(sb, _font, ">", nextRect, hoverNext ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.52f);
            }
        }

        // Back button with carved button frame and press state
        var backRect = GetBackButtonRect(panel);
        bool hoverBack = backRect.Contains(_lastCursor);
        _ui.DrawButtonFrame(sb, backRect, hoverBack, pressed: _pointerDown && hoverBack);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.settings.back"), backRect,
            hoverBack ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.52f);

        DrawStorageNotice(sb, panel);
        var hint = _deleteConfirmation.IsOpen ? ControlHints.ProfilesDelete : ControlHints.Profiles;
        _font.Draw(sb, _keys.Hint(hint), new Vector2(panel.X + 30, panel.Bottom - 28), AmazoniaUiTheme.TextSubtle, 0.43f);

        if (!string.IsNullOrEmpty(_tooltipBody))
            _ui.DrawSimpleTooltip(sb, _font, _lastCursor, _tooltipTitle ?? string.Empty, _tooltipBody, w, h, _tooltipAccent);

        sb.End();
    }

    private void RefreshSlots()
    {
        Array.Clear(_slots);
        try
        {
            foreach (var summary in _saves.ListSlots())
            {
                if (summary.SlotIndex is >= 1 and <= SlotCount)
                    _slots[summary.SlotIndex - 1] = summary;
            }
            _storageUnavailable = false;
        }
        catch (SaveStorageException)
        {
            // Logged by the repository; the panel shows ui.profiles.save_read_failed and no journey starts.
            _storageUnavailable = true;
        }
    }

    private void BeginDeleteConfirmation(int zeroIdx)
    {
        _deleteConfirmation.Open(zeroIdx);
        _events.Publish(new UiFeedback(UiSound.Alert));
    }

    private void ExecuteDelete(int zeroIdx)
    {
        _deleteConfirmation.Close();
        try
        {
            _saves.DeleteSlot(zeroIdx + 1);
        }
        catch (SaveStorageException)
        {
            RefreshSlots();
            _storageUnavailable = true;
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        _slotDifficultyIndices[zeroIdx] = _defaultDifficultyIndex;
        RefreshSlots();
        _events.Publish(new UiFeedback(UiSound.Confirm));
    }

    private void LaunchSelectedSlot()
    {
        if (_storageUnavailable)
        {
            RefreshSlots(); // the file may be reachable again (e.g. another window of the game was closed)
            if (_storageUnavailable)
            {
                _events.Publish(new UiFeedback(UiSound.Error));
                return;
            }
        }

        int slotNumber = _selectedSlot + 1;
        SessionSnapshot? existing = null;
        if (_slots[_selectedSlot] is not null)
        {
            try
            {
                existing = _saves.Load(slotNumber);
            }
            catch (SaveStorageException)
            {
                _storageUnavailable = true;
                _events.Publish(new UiFeedback(UiSound.Error));
                return;
            }

            if (existing is null)
            {
                // The file turned out to be corrupted and was replaced by a clean one: show what is left (now empty)
                // and the warning instead of silently starting a new journey in place of the listed profile.
                RefreshSlots();
                _events.Publish(new UiFeedback(UiSound.Error));
                return;
            }
        }

        string difficultyId = existing?.DifficultyId ?? _difficultyOrder[_slotDifficultyIndices[_selectedSlot]];
        _events.Publish(new UiFeedback(UiSound.Confirm));
        _onSelectProfile(slotNumber, difficultyId, existing);
    }

    /// <summary>Warns, under the cards, that the save file could not be read or was replaced after being found corrupted.</summary>
    private void DrawStorageNotice(SpriteBatch sb, Rectangle panel)
    {
        string? notice = _storageUnavailable
            ? _text.Get("ui.profiles.save_read_failed")
            : _saves.RecoveredFromCorruptFile ? _text.Get("ui.profiles.save_recovered") : null;
        if (notice is null)
            return;

        const float scale = 0.44f;
        var area = GetNoticeRect(panel);
        Color color = _storageUnavailable ? AmazoniaUiTheme.BloodBright : AmazoniaUiTheme.AmberBright;
        float y = area.Y;
        foreach (string line in AmazoniaUiTheme.WrapText(_font, notice, area.Width, scale))
        {
            _font.Draw(sb, line, new Vector2(area.X, y), color, scale);
            y += _font.Measure(line, scale).Y + 2f;
        }
    }

    private static Rectangle GetPanelRect(float uiWidth, float uiHeight) =>
        new((int)(uiWidth * 0.5f - PanelWidth * 0.5f), (int)(uiHeight * 0.5f - PanelHeight * 0.5f), PanelWidth, PanelHeight);

    private static Rectangle GetCardRect(Rectangle panel, int index) =>
        new(panel.X + 32, panel.Y + 102 + index * 114, panel.Width - 64, 100);

    private static Rectangle GetDeleteRect(Rectangle card) => new(card.Right - 134, card.Y + 32, 118, 36);

    // R6-06: once a delete is pending, Cancelar takes the exact place of Apagar (a double click there is harmless) and
    // Confirmar sits clear of it, 12 px further left.
    private static Rectangle GetCancelDeleteRect(Rectangle card) => GetDeleteRect(card);

    private static Rectangle GetConfirmDeleteRect(Rectangle card)
    {
        var delete = GetDeleteRect(card);
        return new Rectangle(delete.X - DeleteButtonGap - delete.Width, delete.Y, delete.Width, delete.Height);
    }

    /// <summary>Band between the last card and the back button for the save file warnings.</summary>
    private static Rectangle GetNoticeRect(Rectangle panel) =>
        new(panel.X + 32, GetCardRect(panel, SlotCount - 1).Bottom + 10, panel.Width - 64, 42);

    private static Rectangle GetDiffPrevRect(Rectangle card) => new(card.Right - 216, card.Y + 38, 32, 34);

    private static Rectangle GetDiffBoxRect(Rectangle card) => new(card.Right - 180, card.Y + 38, 128, 34);

    private static Rectangle GetDiffNextRect(Rectangle card) => new(card.Right - 48, card.Y + 38, 32, 34);

    private static Rectangle GetDiffGroupRect(Rectangle card) => new(card.Right - 216, card.Y + 38, 200, 34);

    private static Rectangle GetBackButtonRect(Rectangle panel) => new(panel.X + 32, panel.Bottom - 76, 150, 36);

    private static string FormatDuration(int totalSeconds)
    {
        int mins = totalSeconds / 60;
        int secs = totalSeconds % 60;
        return $"{mins:D2}m {secs:D2}s";
    }
}
