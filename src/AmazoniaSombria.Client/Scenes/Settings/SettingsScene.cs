using System.Globalization;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Time;
using AmazoniaSombria.Infrastructure.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.Scenes.Settings;

/// <summary>
/// Friendly tabbed Settings overlay scene:
/// - Geral: Audio sliders (click &amp; drag), Video toggles/resolution, and Gameplay preferences;
/// - Controles: mouse-scrollable interactive key rebinding synchronized with InputBindings;
/// - Manual: interactive visual keyboard &amp; mouse diagram with synchronized hover tooltips.
/// </summary>
public sealed class SettingsScene : IScene
{
    private enum SettingsTab
    {
        General,
        Controls,
        Manual,
    }

    private const float VolumeStep = 0.1f;
    private const int PanelWidth = 980;
    private const int PanelHeight = 660;
    private const int GeneralOptionCount = 12;
    private const int VolumeRowCount = 5; // rows 0..4: master, effects, interface, ambience, music
    private const int ControlsVisibleRows = 10;

    /// <summary>Height of a tab's content area (the Manual's cards must fit in it; Client tests check that).</summary>
    internal const int ContentAreaHeight = PanelHeight - 130;

    /// <summary>How long a rebind notice (swap, reserved key) stays on the Controls tab.</summary>
    private const float RebindNoticeSeconds = 4.5f;

    // Derived from the single action table, so a new action shows up here and in the Manual together (R6-04).
    private static readonly IReadOnlyList<GameAction> RebindableActions = GameActionCatalog.RebindableActions;
    private static readonly SettingsTab[] Tabs = [SettingsTab.General, SettingsTab.Controls, SettingsTab.Manual];

    private readonly IReadOnlyList<string> _difficultyOrder; // gentlest to harshest, from the data (CampaignStart)
    private static readonly string[] SkillCastModeOrder = [UserSettings.CastModeHoldToAim, UserSettings.CastModeInstant];

    private readonly ITextProvider _text;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly Texture2D _pixel;
    private readonly EventBus _events;
    private readonly InputBindings _bindings;
    private readonly KeyLabels _keys;
    private readonly Func<UserSettings> _getCurrentSettings;
    private readonly Func<UserSettings, bool> _applyAndSave;
    private readonly Action<UserSettings> _previewAudio;
    private UserSettings? _lastPersisted;
    private readonly Action _onClose;
    private readonly ManualInputDiagram _manualDiagram;

    private UserSettings _working = new();
    private float _uiWidth = DisplayService.VirtualWidth;
    private float _uiHeight = DisplayService.VirtualHeight;
    private SettingsTab _activeTab = SettingsTab.General;
    private int _selectedIndex;
    private bool _waitingForKey;
    private int _controlsScroll;
    private int _draggingSlider = -1;
    private bool _pointerDown;
    private Point _lastCursor;

    // True after the mouse moved or clicked, false after a keyboard navigation key: only then does a row under a
    // resting pointer light up, so the keyboard selection is the one shown (R6-N3).
    private bool _pointerActive;
    private string? _rebindNotice;
    private bool _rebindNoticeIsWarning;
    private float _rebindNoticeSeconds;
    private string? _tooltipTitle;
    private string? _tooltipBody;
    private Color? _tooltipAccent;

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => false;

    public SettingsScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        InputBindings bindings,
        Func<UserSettings> getCurrentSettings,
        Func<UserSettings, bool> applyAndSave,
        Action<UserSettings> previewAudio,
        Action onClose,
        IReadOnlyList<string> difficultyOrder)
    {
        _difficultyOrder = difficultyOrder ?? throw new ArgumentNullException(nameof(difficultyOrder));
        _text = text;
        _font = font;
        _ui = ui;
        _pixel = ui.Pixel;
        _events = events;
        _bindings = bindings;
        _keys = new KeyLabels(text, bindings);
        _getCurrentSettings = getCurrentSettings;
        _applyAndSave = applyAndSave;
        _previewAudio = previewAudio;
        _onClose = onClose;
        _manualDiagram = new ManualInputDiagram(text, font, ui, bindings);
    }

    public void Enter()
    {
        _working = _getCurrentSettings().Normalized();
        _lastPersisted = _working;
        _activeTab = SettingsTab.General;
        _selectedIndex = 0;
        _waitingForKey = false;
        _controlsScroll = 0;
        _draggingSlider = -1;
        _pointerActive = false;
        _rebindNotice = null;
        _rebindNoticeSeconds = 0f;
        _tooltipTitle = null;
        _tooltipBody = null;
    }

    public void Exit() => PersistWorking();

    private CursorState _cursorState;

    public CursorState Cursor => _cursorState;

    public void Update(in FrameTime time, in InputFrame input)
    {
        _cursorState = CursorState.Default;
        _lastCursor = input.VirtualCursor;
        _tooltipTitle = null;
        _tooltipBody = null;
        _tooltipAccent = null;
        if (input.PointerMoved || input.IsPressed(GameAction.UiClick))
            _pointerActive = true;
        if (input.IsPressed(GameAction.NavigateUp) || input.IsPressed(GameAction.NavigateDown) ||
            input.IsPressed(GameAction.NavigateLeft) || input.IsPressed(GameAction.NavigateRight))
            _pointerActive = false;
        if (_rebindNoticeSeconds > 0f)
        {
            _rebindNoticeSeconds -= time.RealDeltaSeconds;
            if (_rebindNoticeSeconds <= 0f)
                _rebindNotice = null;
        }

        if (_waitingForKey)
        {
            HandleKeyCapture(in input);
            return;
        }

        if (_draggingSlider >= 0 && !input.IsHeld(GameAction.UiClick))
        {
            _draggingSlider = -1;
            PersistWorking();
        }

        var panel = GetPanelRect(_uiWidth, _uiHeight);
        var mouse = input.VirtualCursor;
        bool clicked = input.IsPressed(GameAction.UiClick);
        _pointerDown = input.IsHeld(GameAction.UiClick);

        // 1. Header tabs (always clickable)
        for (int i = 0; i < Tabs.Length; i++)
        {
            var tabRect = GetTabRect(panel, i);
            if (!tabRect.Contains(mouse))
                continue;
            _cursorState = CursorState.Hover;
            _tooltipTitle = _text.Get(TabTitleKey(Tabs[i]));
            _tooltipBody = _text.Get(TabTooltipKey(Tabs[i]));
            if (clicked && _activeTab != Tabs[i])
            {
                SwitchTab(Tabs[i]);
                return;
            }
        }

        // 2. Footer Back & Reset buttons (always clickable)
        var backRect = GetBackButtonRect(panel);
        if (backRect.Contains(mouse))
        {
            _cursorState = CursorState.Hover;
            _tooltipTitle = _text.Get("ui.settings.back");
            _tooltipBody = _text.Get("ui.settings.tooltip.back");
            if (clicked)
            {
                CloseSettings();
                return;
            }
        }

        if (_activeTab != SettingsTab.Manual)
        {
            var resetRect = GetResetButtonRect(panel);
            if (resetRect.Contains(mouse))
            {
                _cursorState = CursorState.Hover;
                _tooltipTitle = _text.Get("ui.settings.reset_defaults");
                _tooltipBody = _text.Get(_activeTab == SettingsTab.Controls
                    ? "ui.settings.tooltip.reset_controls"
                    : "ui.settings.tooltip.reset_defaults");
                if (clicked)
                {
                    ResetActiveTabDefaults();
                    return;
                }
            }
        }

        if (input.IsPressed(GameAction.Cancel))
        {
            CloseSettings();
            return;
        }

        switch (_activeTab)
        {
            case SettingsTab.General:
                UpdateGeneralTab(panel, in input, mouse, clicked);
                break;
            case SettingsTab.Controls:
                UpdateControlsTab(panel, in input, mouse, clicked);
                break;
            case SettingsTab.Manual:
                UpdateManualTab(panel, in input, mouse);
                break;
        }
    }

    private void UpdateGeneralTab(Rectangle panel, in InputFrame input, Point mouse, bool clicked)
    {
        // Active slider drag update
        if (_draggingSlider >= 0 && _draggingSlider < VolumeRowCount && input.IsHeld(GameAction.UiClick))
        {
            var bar = GetSliderTrackRect(GetGeneralRowRect(panel, _draggingSlider));
            ApplySliderFromMouse(_draggingSlider, mouse.X, bar);
            _cursorState = CursorState.Hover;
            return;
        }

        // Hover & click across the settings rows (volume sliders on the left, video/gameplay on the right)
        for (int i = 0; i < GeneralOptionCount; i++)
        {
            var rowRect = GetGeneralRowRect(panel, i);
            if (!rowRect.Contains(mouse))
                continue;

            bool resolutionLocked = i == 6 && _working.Fullscreen;
            _cursorState = resolutionLocked ? CursorState.Blocked : CursorState.Hover;
            // A pointer resting on a row does not steal the keyboard selection (R6-N3).
            if (input.PointerMoved || clicked)
                _selectedIndex = i;
            SetGeneralTooltip(i);

            if (!clicked || resolutionLocked)
                break;

            if (i < VolumeRowCount)
            {
                var bar = GetSliderTrackRect(rowRect);
                _draggingSlider = i;
                ApplySliderFromMouse(i, mouse.X, bar);
                _events.Publish(new UiFeedback(UiSound.Select));
            }
            else if (i is 6 or 8 or 10) // the cycle rows: resolution, difficulty, cast mode
            {
                var prev = GetOptionPrevRect(rowRect);
                int dir = prev.Contains(mouse) ? -1 : +1;
                AdjustGeneralItem(i, dir);
            }
            else
            {
                AdjustGeneralItem(i, +1);
            }
            return;
        }

        // Friendly shortcut button to open the visual Manual right from Geral
        var manualShortcut = GetManualShortcutRect(panel);
        if (manualShortcut.Contains(mouse))
        {
            _cursorState = CursorState.Hover;
            _tooltipTitle = _text.Get("ui.settings.manual");
            _tooltipBody = _text.Get("ui.settings.tooltip.tab_manual");
            if (clicked)
            {
                SwitchTab(SettingsTab.Manual);
                return;
            }
        }

        // Fixed UI keys (arrows and WASD always), not the rebindable movement actions (V26).
        if (input.IsPressed(GameAction.NavigateDown))
        {
            _selectedIndex = (_selectedIndex + 1) % GeneralOptionCount;
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateUp))
        {
            _selectedIndex = (_selectedIndex - 1 + GeneralOptionCount) % GeneralOptionCount;
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateLeft))
        {
            AdjustGeneralItem(_selectedIndex, -1);
        }
        else if (input.IsPressed(GameAction.NavigateRight) || input.IsPressed(GameAction.MenuConfirm))
        {
            AdjustGeneralItem(_selectedIndex, +1);
        }
    }

    private void UpdateControlsTab(Rectangle panel, in InputFrame input, Point mouse, bool clicked)
    {
        int maxScroll = Math.Max(0, RebindableActions.Count - ControlsVisibleRows);

        if (input.ScrollDelta != 0)
        {
            int delta = input.ScrollDelta > 0 ? -1 : +1;
            _controlsScroll = Math.Clamp(_controlsScroll + delta, 0, maxScroll);
        }

        var upBtn = GetControlsScrollUpRect(panel);
        var downBtn = GetControlsScrollDownRect(panel);
        if (upBtn.Contains(mouse))
        {
            _cursorState = _controlsScroll > 0 ? CursorState.Hover : CursorState.Default;
            if (clicked && _controlsScroll > 0)
            {
                _controlsScroll--;
                _events.Publish(new UiFeedback(UiSound.Click));
                return;
            }
        }
        else if (downBtn.Contains(mouse))
        {
            _cursorState = _controlsScroll < maxScroll ? CursorState.Hover : CursorState.Default;
            if (clicked && _controlsScroll < maxScroll)
            {
                _controlsScroll++;
                _events.Publish(new UiFeedback(UiSound.Click));
                return;
            }
        }

        int end = Math.Min(RebindableActions.Count, _controlsScroll + ControlsVisibleRows);
        for (int i = _controlsScroll; i < end; i++)
        {
            var rowRect = GetControlRowRect(panel, i - _controlsScroll);
            if (!rowRect.Contains(mouse))
                continue;

            _cursorState = CursorState.Hover;
            if (input.PointerMoved || clicked)
                _selectedIndex = i;
            var action = RebindableActions[i];
            _tooltipTitle = $"{ActionLabel(action)}  [{KeyDisplay.For(_text, _bindings.GetKey(action))}]";
            _tooltipBody = $"{GetControlDescription(action)}\n{_text.Get("ui.settings.tooltip.rebind_click")}";
            _tooltipAccent = ManualInputDiagram.ColorFor(GameActionCatalog.CategoryOf(action));

            if (clicked)
            {
                BeginKeyCapture();
                return;
            }
        }

        if (input.IsPressed(GameAction.NavigateDown))
        {
            _selectedIndex = (_selectedIndex + 1) % RebindableActions.Count;
            EnsureControlsScrollVisible();
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.NavigateUp))
        {
            _selectedIndex = (_selectedIndex - 1 + RebindableActions.Count) % RebindableActions.Count;
            EnsureControlsScrollVisible();
            _events.Publish(new UiFeedback(UiSound.Click));
        }
        else if (input.IsPressed(GameAction.MenuConfirm))
        {
            // Settings is a front-end menu: Enter or Space opens the key capture (V52).
            BeginKeyCapture();
        }
    }

    private void UpdateManualTab(Rectangle panel, in InputFrame input, Point mouse)
    {
        if (GetContentRect(panel).Contains(mouse))
            _cursorState = CursorState.Hover;

        if (input.IsPressed(GameAction.NavigateLeft))
            SwitchTab(SettingsTab.Controls);
        else if (input.IsPressed(GameAction.NavigateRight))
            SwitchTab(SettingsTab.General);
    }

    private void BeginKeyCapture()
    {
        _waitingForKey = true;
        _rebindNotice = null;
        _rebindNoticeSeconds = 0f;
        _events.Publish(new UiFeedback(UiSound.Select));
    }

    private void HandleKeyCapture(in InputFrame input)
    {
        if (input.IsPressed(GameAction.UiClick))
        {
            _waitingForKey = false;
            _events.Publish(new UiFeedback(UiSound.Back));
            return;
        }

        if (input.FirstPressedKey is not { } key)
            return;

        _waitingForKey = false;
        if (IsCancelKey(key))
        {
            _events.Publish(new UiFeedback(UiSound.Back));
            return;
        }

        var action = RebindableActions[_selectedIndex];
        var result = _bindings.TryRebind(action, key);
        switch (result.Outcome)
        {
            case RebindOutcome.Assigned:
            case RebindOutcome.Unchanged:
                _events.Publish(new UiFeedback(UiSound.Confirm));
                break;
            case RebindOutcome.Swapped when result.Other is { } swapped:
                // V25: the key's previous owner takes the key this action gave up, and the player is told so.
                ShowRebindNotice(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.settings.rebind_swapped"),
                    ActionLabel(action), KeyDisplay.For(_text, key), ActionLabel(swapped), KeyDisplay.For(_text, result.OtherNewKey)),
                    warning: false);
                _events.Publish(new UiFeedback(UiSound.Confirm));
                break;
            case RebindOutcome.RejectedConflict when result.Other is { } holder:
                ShowRebindNotice(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.settings.rebind_conflict"),
                    KeyDisplay.For(_text, key), ActionLabel(holder)), warning: true);
                _events.Publish(new UiFeedback(UiSound.Error));
                break;
            default:
                ShowRebindNotice(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.settings.rebind_reserved"),
                    KeyDisplay.For(_text, key)), warning: true);
                _events.Publish(new UiFeedback(UiSound.Error));
                break;
        }

        if (result.Changed)
        {
            _working = _working with { KeyBindings = _bindings.Export() };
            PersistWorking();
        }
    }

    private static bool IsCancelKey(Keys key)
    {
        var cancel = InputBindings.GetFixedKeys(GameAction.Cancel);
        for (int i = 0; i < cancel.Count; i++)
        {
            if (cancel[i] == key)
                return true;
        }
        return false;
    }

    private void ShowRebindNotice(string message, bool warning)
    {
        _rebindNotice = message;
        _rebindNoticeIsWarning = warning;
        _rebindNoticeSeconds = RebindNoticeSeconds;
    }

    private string ActionLabel(GameAction action) =>
        GameActionCatalog.Get(action).LabelKey is { } key ? _text.Get(key) : action.ToString();

    private void SwitchTab(SettingsTab tab)
    {
        _activeTab = tab;
        _selectedIndex = 0;
        _controlsScroll = 0;
        _waitingForKey = false;
        _draggingSlider = -1;
        _events.Publish(new UiFeedback(UiSound.Select));
    }

    private void CloseSettings()
    {
        PersistWorking();
        _events.Publish(new UiFeedback(UiSound.Back));
        _onClose();
    }

    private void ResetActiveTabDefaults()
    {
        if (_activeTab == SettingsTab.Controls)
        {
            _bindings.ResetDefaults();
            _working = _working with { KeyBindings = _bindings.Export() };
        }
        else
        {
            _bindings.ResetDefaults();
            _working = new UserSettings(KeyBindings: _bindings.Export());
        }
        PersistWorking();
        _events.Publish(new UiFeedback(UiSound.Confirm));
    }

    private void ApplySliderFromMouse(int index, int mouseX, Rectangle track)
    {
        float pct = MathF.Round(Math.Clamp((mouseX - track.X) / (float)Math.Max(1, track.Width), 0f, 1f) * 20f) / 20f;
        var next = index switch
        {
            0 => _working with { MasterVolume = pct },
            1 => _working with { SfxVolume = pct },
            2 => _working with { UiVolume = pct },
            3 => _working with { AmbienceVolume = pct },
            _ => _working with { MusicVolume = pct },
        };
        if (next == _working)
            return;

        _working = next;
        _previewAudio(next);
    }

    private void AdjustGeneralItem(int index, int dir)
    {
        bool changed = true;
        switch (index)
        {
            case 0:
                _working = _working with { MasterVolume = StepVolume(_working.MasterVolume, dir) };
                break;
            case 1:
                _working = _working with { SfxVolume = StepVolume(_working.SfxVolume, dir) };
                break;
            case 2:
                _working = _working with { UiVolume = StepVolume(_working.UiVolume, dir) };
                break;
            case 3:
                _working = _working with { AmbienceVolume = StepVolume(_working.AmbienceVolume, dir) };
                break;
            case 4:
                _working = _working with { MusicVolume = StepVolume(_working.MusicVolume, dir) };
                break;
            case 5:
                _working = _working with { Fullscreen = !_working.Fullscreen };
                break;
            case 6:
            {
                if (_working.Fullscreen)
                    return;
                var list = UserSettings.SupportedResolutions;
                int idx = Array.FindIndex(list, r => r.Width == _working.ResolutionWidth && r.Height == _working.ResolutionHeight);
                if (idx < 0) idx = 0;
                int next = (idx + dir + list.Length) % list.Length;
                _working = _working with { ResolutionWidth = list[next].Width, ResolutionHeight = list[next].Height };
                break;
            }
            case 7:
                _working = _working with { VSync = !_working.VSync };
                break;
            case 8:
            {
                if (_difficultyOrder.Count == 0)
                    break;
                int idx = -1;
                for (int i = 0; i < _difficultyOrder.Count; i++)
                    if (string.Equals(_difficultyOrder[i], _working.DefaultDifficultyId, StringComparison.Ordinal))
                        idx = i;
                if (idx < 0) idx = _difficultyOrder.Count / 2;
                int next = (idx + dir + _difficultyOrder.Count) % _difficultyOrder.Count;
                _working = _working with { DefaultDifficultyId = _difficultyOrder[next] };
                break;
            }
            case 9:
                _working = _working with { ShowNpcNames = !_working.ShowNpcNames };
                break;
            case 10:
            {
                int idx = Array.IndexOf(SkillCastModeOrder, _working.SkillCastMode);
                if (idx < 0) idx = 0;
                int next = (idx + dir + SkillCastModeOrder.Length) % SkillCastModeOrder.Length;
                _working = _working with { SkillCastMode = SkillCastModeOrder[next] };
                break;
            }
            case 11:
                _working = _working with { ShowRangedAttackIndicator = !_working.ShowRangedAttackIndicator };
                break;
            default:
                changed = false;
                break;
        }

        if (changed)
        {
            PersistWorking();
            _events.Publish(new UiFeedback(UiSound.Select));
        }
    }

    private void SetGeneralTooltip(int index)
    {
        (_tooltipTitle, _tooltipBody) = index switch
        {
            0 => (_text.Get("ui.settings.master_volume"), _text.Get("ui.settings.tooltip.master_volume")),
            1 => (_text.Get("ui.settings.sfx_volume"), _text.Get("ui.settings.tooltip.sfx_volume")),
            2 => (_text.Get("ui.settings.ui_volume"), _text.Get("ui.settings.tooltip.ui_volume")),
            3 => (_text.Get("ui.settings.ambience_volume"), _text.Get("ui.settings.tooltip.ambience_volume")),
            4 => (_text.Get("ui.settings.music_volume"), _text.Get("ui.settings.tooltip.music_volume")),
            5 => (_text.Get("ui.settings.fullscreen"), _text.Get("ui.settings.tooltip.fullscreen")),
            6 => (_text.Get("ui.settings.resolution"), _text.Get("ui.settings.tooltip.resolution")),
            7 => (_text.Get("ui.settings.vsync"), _text.Get("ui.settings.tooltip.vsync")),
            8 => (_text.Get("ui.settings.difficulty"), _text.Get("ui.settings.tooltip.difficulty")),
            9 => (_text.Get("ui.settings.show_npc_names"), _text.Get("ui.settings.tooltip.show_npc_names")),
            10 => (_text.Get("ui.settings.skill_cast_mode"), _keys.Hint(ControlHints.SettingsCastModeTooltip)),
            11 => (_text.Get("ui.settings.show_ranged_attack_indicator"), _text.Get("ui.settings.tooltip.show_ranged_attack_indicator")),
            _ => (null, null),
        };
    }

    private string GetControlDescription(GameAction action) =>
        GameActionCatalog.Get(action).DescriptionKey is { } key ? _text.Get(key) : string.Empty;

    private void PersistWorking()
    {
        _working = _working.Normalized();
        if (_working == _lastPersisted)
            return;

        if (_applyAndSave(_working))
            _lastPersisted = _working;
    }

    private static float StepVolume(float current, int dir) =>
        MathF.Round(Math.Clamp(current + dir * VolumeStep, 0f, 1f) * 10f) / 10f;

    private void EnsureControlsScrollVisible()
    {
        if (_selectedIndex < _controlsScroll)
            _controlsScroll = _selectedIndex;
        else if (_selectedIndex >= _controlsScroll + ControlsVisibleRows)
            _controlsScroll = _selectedIndex - ControlsVisibleRows + 1;
    }

    public void Draw(RenderContext context)
    {
        var sb = context.SpriteBatch;
        var display = context.Display;
        _uiWidth = display.UiWidth;
        _uiHeight = display.UiHeight;

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        sb.Draw(_pixel, new Rectangle(0, 0, (int)_uiWidth + 1, (int)_uiHeight + 1), new Color(5, 10, 8, 170));
        sb.Draw(_ui.Vignette, new Rectangle(0, 0, (int)_uiWidth, (int)_uiHeight), Color.White);

        var panel = GetPanelRect(_uiWidth, _uiHeight);
        _ui.DrawCarvedPanel(sb, panel, warmBorder: true, UiPanelSurface.Bark);

        // Header: title + 3 carved navigation tabs
        string headerTitle = _text.Get("ui.settings.title");
        _font.Draw(sb, headerTitle, new Vector2(panel.X + 28, panel.Y + 17), new Color(4, 8, 6, 210), 0.90f);
        _font.Draw(sb, headerTitle, new Vector2(panel.X + 26, panel.Y + 15), AmazoniaUiTheme.AmberBright, 0.90f);

        for (int i = 0; i < Tabs.Length; i++)
        {
            var tabRect = GetTabRect(panel, i);
            bool active = _activeTab == Tabs[i];
            bool hovered = tabRect.Contains(_lastCursor);
            _ui.DrawButtonFrame(sb, tabRect, selected: active || hovered, pressed: _pointerDown && hovered);
            if (active)
            {
                _ui.DrawStatDiamond(sb, tabRect.X + 12, tabRect.Center.Y, AmazoniaUiTheme.AmberBright);
                sb.Draw(_pixel, new Rectangle(tabRect.X + 10, tabRect.Bottom - 3, tabRect.Width - 20, 2), AmazoniaUiTheme.AmberBright);
            }
            var tabTextRect = active
                ? new Rectangle(tabRect.X + 20, tabRect.Y + 2, tabRect.Width - 26, tabRect.Height - 4)
                : new Rectangle(tabRect.X + 8, tabRect.Y + 2, tabRect.Width - 16, tabRect.Height - 4);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get(TabTitleKey(Tabs[i])), tabTextRect,
                active ? AmazoniaUiTheme.AmberBright : (hovered ? AmazoniaUiTheme.TextPrimary : AmazoniaUiTheme.TextSubtle),
                maxScale: 0.50f, minScale: 0.36f);
        }

        _ui.DrawDivider(sb, panel.X + 24, panel.Y + 56, panel.Width - 48);

        ManualInputDiagram.HoverInfo? manualHover = null;
        switch (_activeTab)
        {
            case SettingsTab.General:
                DrawGeneralTab(sb, panel);
                break;
            case SettingsTab.Controls:
                DrawControlsTab(sb, panel);
                break;
            case SettingsTab.Manual:
                manualHover = _manualDiagram.Draw(sb, GetContentRect(panel), _lastCursor);
                break;
        }

        DrawFooter(sb, panel);

        // Draw simple hover tooltip on top of everything
        if (!_waitingForKey)
        {
            if (manualHover is { } mh && string.IsNullOrEmpty(_tooltipBody))
            {
                _ui.DrawSimpleTooltip(sb, _font, _lastCursor, mh.Title, mh.Body, _uiWidth, _uiHeight, mh.Accent);
            }
            else if (!string.IsNullOrEmpty(_tooltipBody))
            {
                _ui.DrawSimpleTooltip(sb, _font, _lastCursor, _tooltipTitle ?? string.Empty, _tooltipBody, _uiWidth, _uiHeight, _tooltipAccent);
            }
        }

        sb.End();
    }

    private void DrawGeneralTab(SpriteBatch sb, Rectangle panel)
    {
        var leftCard = GetGeneralLeftCardRect(panel);
        var rightCard = GetGeneralRightCardRect(panel);
        _ui.DrawCardPlate(sb, leftCard, selected: false, UiPanelSurface.Leather);
        _ui.DrawCardPlate(sb, rightCard, selected: false, UiPanelSurface.Leather);

        // Left section: Audio
        _font.Draw(sb, _text.Get("ui.settings.section_audio"), new Vector2(leftCard.X + 18, leftCard.Y + 14), AmazoniaUiTheme.AmberBright, 0.58f);
        _ui.DrawDivider(sb, leftCard.X + 16, leftCard.Y + 42, leftCard.Width - 32);

        (string Label, float Ratio)[] audioRows =
        [
            (_text.Get("ui.settings.master_volume"), _working.MasterVolume),
            (_text.Get("ui.settings.sfx_volume"), _working.SfxVolume),
            (_text.Get("ui.settings.ui_volume"), _working.UiVolume),
            (_text.Get("ui.settings.ambience_volume"), _working.AmbienceVolume),
            (_text.Get("ui.settings.music_volume"), _working.MusicVolume),
        ];

        for (int i = 0; i < audioRows.Length; i++)
        {
            var row = GetGeneralRowRect(panel, i);
            bool dragging = _draggingSlider == i;
            bool sel = i == _selectedIndex || PointerOver(row) || dragging;
            if (sel)
            {
                sb.Draw(_pixel, row, new Color(40, 62, 46, 125));
                sb.Draw(_pixel, new Rectangle(row.X, row.Y + 4, 3, row.Height - 8), AmazoniaUiTheme.AmberBright);
            }

            Color textCol = sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary;
            _font.Draw(sb, audioRows[i].Label, new Vector2(row.X + 12, row.Y + 6), textCol, 0.48f);

            string pct = FormatPercent(audioRows[i].Ratio);
            var pm = _font.Measure(pct, 0.46f);
            _font.Draw(sb, pct, new Vector2(row.Right - pm.X - 12, row.Y + 7), textCol, 0.46f);

            var track = GetSliderTrackRect(row);
            _ui.DrawCarvedSlider(sb, track, audioRows[i].Ratio, sel, dragging);
        }

        // Right section: Video + Gameplay
        _font.Draw(sb, _text.Get("ui.settings.section_video"), new Vector2(rightCard.X + 18, rightCard.Y + 14), AmazoniaUiTheme.AmberBright, 0.58f);
        _ui.DrawDivider(sb, rightCard.X + 16, rightCard.Y + 42, rightCard.Width - 32);

        DrawToggleRow(sb, GetGeneralRowRect(panel, 5), _text.Get("ui.settings.fullscreen"), _working.Fullscreen, _selectedIndex == 5);
        DrawCycleRow(sb, GetGeneralRowRect(panel, 6), _text.Get("ui.settings.resolution"), $"{_working.ResolutionWidth}x{_working.ResolutionHeight}", _selectedIndex == 6, disabled: _working.Fullscreen);
        DrawToggleRow(sb, GetGeneralRowRect(panel, 7), _text.Get("ui.settings.vsync"), _working.VSync, _selectedIndex == 7);

        int gameSecY = rightCard.Y + 228;
        _font.Draw(sb, _text.Get("ui.settings.section_gameplay"), new Vector2(rightCard.X + 18, gameSecY), AmazoniaUiTheme.AmberBright, 0.58f);
        _ui.DrawDivider(sb, rightCard.X + 16, gameSecY + 28, rightCard.Width - 32);

        DrawCycleRow(sb, GetGeneralRowRect(panel, 8), _text.Get("ui.settings.difficulty"), _text.Get($"ui.settings.diff.{_working.DefaultDifficultyId}"), _selectedIndex == 8);
        DrawToggleRow(sb, GetGeneralRowRect(panel, 9), _text.Get("ui.settings.show_npc_names"), _working.ShowNpcNames, _selectedIndex == 9);
        DrawCycleRow(sb, GetGeneralRowRect(panel, 10), _text.Get("ui.settings.skill_cast_mode"), _text.Get($"ui.settings.cast_mode.{_working.SkillCastMode}"), _selectedIndex == 10);
        DrawToggleRow(sb, GetGeneralRowRect(panel, 11), _text.Get("ui.settings.show_ranged_attack_indicator"), _working.ShowRangedAttackIndicator, _selectedIndex == 11);

        // Friendly shortcut button to the visual keyboard & mouse Manual
        var shortcut = GetManualShortcutRect(panel);
        bool hoverShortcut = shortcut.Contains(_lastCursor);
        _ui.DrawButtonFrame(sb, shortcut, hoverShortcut, pressed: _pointerDown && hoverShortcut);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.settings.open_manual_cta"), shortcut,
            hoverShortcut ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.48f, minScale: 0.34f);
    }

    /// <summary>The pointer lights up a row only while it is the input in use (mouse moved after the last W/S).</summary>
    private bool PointerOver(Rectangle row) => _pointerActive && row.Contains(_lastCursor);

    private void DrawToggleRow(SpriteBatch sb, Rectangle row, string label, bool isOn, bool selected)
    {
        bool hot = selected || PointerOver(row);
        if (hot)
        {
            sb.Draw(_pixel, row, new Color(40, 62, 46, 125));
            sb.Draw(_pixel, new Rectangle(row.X, row.Y + 4, 3, row.Height - 8), AmazoniaUiTheme.AmberBright);
        }

        _font.Draw(sb, label, new Vector2(row.X + 12, row.Y + 11),
            hot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, 0.48f);

        var switchRect = new Rectangle(row.Right - 134, row.Y + 11, 42, 22);
        _ui.DrawToggleSwitch(sb, switchRect, isOn, hot);

        var stateRect = new Rectangle(switchRect.Right + 8, row.Y + 8, row.Right - switchRect.Right - 16, 28);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get(isOn ? "ui.settings.on" : "ui.settings.off"),
            stateRect, isOn ? AmazoniaUiTheme.AmberBright : (hot ? AmazoniaUiTheme.TextPrimary : AmazoniaUiTheme.TextSubtle),
            maxScale: 0.44f, minScale: 0.32f);
    }

    private void DrawCycleRow(SpriteBatch sb, Rectangle row, string label, string value, bool selected, bool disabled = false)
    {
        bool hot = !disabled && (selected || PointerOver(row));
        if (hot)
        {
            sb.Draw(_pixel, row, new Color(40, 62, 46, 125));
            sb.Draw(_pixel, new Rectangle(row.X, row.Y + 4, 3, row.Height - 8), AmazoniaUiTheme.AmberBright);
        }

        Color labelCol = disabled
            ? AmazoniaUiTheme.TextSubtle * 0.65f
            : (hot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary);
        _font.Draw(sb, label, new Vector2(row.X + 12, row.Y + 11), labelCol, 0.48f);

        var prev = GetOptionPrevRect(row);
        var valBox = GetOptionValueRect(row);
        var next = GetOptionNextRect(row);
        bool hoverPrev = !disabled && prev.Contains(_lastCursor);
        bool hoverNext = !disabled && next.Contains(_lastCursor);

        _ui.DrawButtonFrame(sb, prev, hoverPrev, pressed: _pointerDown && hoverPrev, disabled: disabled);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, "<", prev,
            disabled ? AmazoniaUiTheme.TextSubtle * 0.45f : (hoverPrev ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary), 0.48f);

        _ui.DrawCardPlate(sb, valBox, hot, UiPanelSurface.Wood);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, value, valBox,
            disabled ? AmazoniaUiTheme.TextSubtle * 0.60f : (hot ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary), 0.45f, 0.32f);

        _ui.DrawButtonFrame(sb, next, hoverNext, pressed: _pointerDown && hoverNext, disabled: disabled);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, ">", next,
            disabled ? AmazoniaUiTheme.TextSubtle * 0.45f : (hoverNext ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary), 0.48f);
    }

    private void DrawControlsTab(SpriteBatch sb, Rectangle panel)
    {
        var content = GetContentRect(panel);
        if (_rebindNotice is not null)
        {
            // Swap or refusal from the last rebind replaces the subtitle for a few seconds (V25).
            var noticeRect = new Rectangle(content.X + 4, content.Y, content.Width - 52, 26);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _rebindNotice, noticeRect,
                _rebindNoticeIsWarning ? AmazoniaUiTheme.BloodBright : AmazoniaUiTheme.AmberBright, maxScale: 0.46f, minScale: 0.32f);
        }
        else
        {
            _font.Draw(sb, _keys.Hint(ControlHints.SettingsControlsSubtitle), new Vector2(content.X + 4, content.Y + 2), AmazoniaUiTheme.TextSubtle, 0.46f);
        }

        int end = Math.Min(RebindableActions.Count, _controlsScroll + ControlsVisibleRows);
        for (int i = _controlsScroll; i < end; i++)
        {
            var row = GetControlRowRect(panel, i - _controlsScroll);
            bool sel = i == _selectedIndex;
            bool waiting = sel && _waitingForKey;
            var action = RebindableActions[i];
            Color catAccent = ManualInputDiagram.ColorFor(GameActionCatalog.CategoryOf(action));

            sb.Draw(_pixel, row, sel
                ? new Color(42, 66, 48, 175)
                : ((i - _controlsScroll) % 2 == 0 ? new Color(18, 28, 22, 165) : new Color(14, 22, 18, 145)));
            if (sel)
                sb.Draw(_pixel, new Rectangle(row.X, row.Y + 3, 3, row.Height - 6), waiting ? AmazoniaUiTheme.AmberBright : catAccent);

            // Category accent diamond (replaces flat 10x10 pixel square)
            _ui.DrawStatDiamond(sb, row.X + 17, row.Center.Y, catAccent);

            string actionLabel = ActionLabel(action);
            Color labelColor = sel ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary;
            _font.Draw(sb, actionLabel, new Vector2(row.X + 32, row.Y + 9), labelColor, 0.50f);

            var keyRect = waiting
                ? new Rectangle(row.Right - 300, row.Y + 4, 288, row.Height - 8)
                : new Rectangle(row.Right - 148, row.Y + 4, 136, row.Height - 8);
            string keyLabel = waiting
                ? _keys.Hint(ControlHints.SettingsPressKey)
                : KeyDisplay.For(_text, _bindings.GetKey(action));
            _ui.DrawKeyCap(sb, _font, keyRect, keyLabel, bound: true, hovered: sel || waiting, waiting ? AmazoniaUiTheme.AmberBright : catAccent);
        }

        // Scroll controls on right edge
        int maxScroll = Math.Max(0, RebindableActions.Count - ControlsVisibleRows);
        var upRect = GetControlsScrollUpRect(panel);
        var downRect = GetControlsScrollDownRect(panel);
        var trackRect = new Rectangle(upRect.X + 8, upRect.Bottom + 6, upRect.Width - 16, downRect.Y - upRect.Bottom - 12);

        bool canUp = _controlsScroll > 0;
        bool hoverUp = canUp && upRect.Contains(_lastCursor);
        _ui.DrawButtonFrame(sb, upRect, hoverUp, pressed: _pointerDown && hoverUp, disabled: !canUp);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, "↑", upRect, canUp ? (hoverUp ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary) : AmazoniaUiTheme.TextSubtle * 0.45f, 0.50f);

        float scrollRatio = maxScroll > 0 ? _controlsScroll / (float)maxScroll : 0f;
        float thumbRatio = ControlsVisibleRows / (float)Math.Max(1, RebindableActions.Count);
        _ui.DrawScrollbar(sb, trackRect, scrollRatio, thumbRatio, trackRect.Contains(_lastCursor));

        bool canDown = _controlsScroll < maxScroll;
        bool hoverDown = canDown && downRect.Contains(_lastCursor);
        _ui.DrawButtonFrame(sb, downRect, hoverDown, pressed: _pointerDown && hoverDown, disabled: !canDown);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, "↓", downRect, canDown ? (hoverDown ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary) : AmazoniaUiTheme.TextSubtle * 0.45f, 0.50f);
    }

    private void DrawFooter(SpriteBatch sb, Rectangle panel)
    {
        _ui.DrawDivider(sb, panel.X + 24, panel.Bottom - 56, panel.Width - 48);

        var backRect = GetBackButtonRect(panel);
        bool hoverBack = backRect.Contains(_lastCursor);
        _ui.DrawButtonFrame(sb, backRect, hoverBack, pressed: _pointerDown && hoverBack);
        AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.settings.back"), backRect,
            hoverBack ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.48f, minScale: 0.34f);

        if (_activeTab != SettingsTab.Manual)
        {
            var resetRect = GetResetButtonRect(panel);
            bool hoverReset = resetRect.Contains(_lastCursor);
            _ui.DrawButtonFrame(sb, resetRect, hoverReset, pressed: _pointerDown && hoverReset);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get("ui.settings.reset_defaults"), resetRect,
                hoverReset ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.TextPrimary, maxScale: 0.46f, minScale: 0.32f);
        }

        string hint = _keys.Hint(_activeTab switch
        {
            SettingsTab.Controls => ControlHints.SettingsControls,
            SettingsTab.Manual => ControlHints.SettingsManual,
            _ => ControlHints.SettingsGeneral,
        });
        var hm = _font.Measure(hint, 0.42f);
        int centerLeft = backRect.Right + 16;
        int centerRight = _activeTab != SettingsTab.Manual ? GetResetButtonRect(panel).X - 16 : panel.Right - 24;
        float hintX = centerLeft + MathF.Max(0f, (centerRight - centerLeft - hm.X) * 0.5f);
        _font.Draw(sb, hint, new Vector2(hintX, panel.Bottom - 36), AmazoniaUiTheme.TextSubtle, 0.42f);
    }

    private static string TabTitleKey(SettingsTab tab) => tab switch
    {
        SettingsTab.Controls => "ui.settings.tab_controls",
        SettingsTab.Manual => "ui.settings.tab_manual",
        _ => "ui.settings.tab_general",
    };

    private static string TabTooltipKey(SettingsTab tab) => tab switch
    {
        SettingsTab.Controls => "ui.settings.tooltip.tab_controls",
        SettingsTab.Manual => "ui.settings.tooltip.tab_manual",
        _ => "ui.settings.tooltip.tab_general",
    };

    private static Rectangle GetPanelRect(float uiWidth, float uiHeight) =>
        new((int)(uiWidth * 0.5f - PanelWidth * 0.5f), (int)(uiHeight * 0.5f - PanelHeight * 0.5f), PanelWidth, PanelHeight);

    private static Rectangle GetTabRect(Rectangle panel, int index)
    {
        int[] widths = [126, 146, 132];
        int totalW = widths[0] + widths[1] + widths[2] + 16;
        int x = panel.Right - 26 - totalW;
        for (int i = 0; i < index; i++)
            x += widths[i] + 8;
        return new Rectangle(x, panel.Y + 14, widths[index], 34);
    }

    private static Rectangle GetContentRect(Rectangle panel) =>
        new(panel.X + 24, panel.Y + 66, panel.Width - 48, ContentAreaHeight);

    private static Rectangle GetGeneralLeftCardRect(Rectangle panel)
    {
        var c = GetContentRect(panel);
        int w = (c.Width - 16) / 2;
        return new Rectangle(c.X, c.Y + 4, w, c.Height - 8);
    }

    private static Rectangle GetGeneralRightCardRect(Rectangle panel)
    {
        var c = GetContentRect(panel);
        int w = (c.Width - 16) / 2;
        return new Rectangle(c.X + w + 16, c.Y + 4, c.Width - w - 16, c.Height - 8);
    }

    private static Rectangle GetGeneralRowRect(Rectangle panel, int index)
    {
        if (index < VolumeRowCount)
        {
            var left = GetGeneralLeftCardRect(panel);
            // Five sliders share the card: the pitch shrinks from 78 px when the card is short, never below the row.
            int pitch = Math.Clamp((left.Height - 56 - 68 - 8) / (VolumeRowCount - 1), 68, 78);
            return new Rectangle(left.X + 12, left.Y + 56 + index * pitch, left.Width - 24, 68);
        }

        var right = GetGeneralRightCardRect(panel);
        if (index is >= VolumeRowCount and <= VolumeRowCount + 2)
            return new Rectangle(right.X + 12, right.Y + 54 + (index - VolumeRowCount) * 52, right.Width - 24, 44);

        return new Rectangle(right.X + 12, right.Y + 264 + (index - VolumeRowCount - 3) * 50, right.Width - 24, 44);
    }

    private static Rectangle GetManualShortcutRect(Rectangle panel)
    {
        var right = GetGeneralRightCardRect(panel);
        return new Rectangle(right.X + 16, right.Bottom - 54, right.Width - 32, 38);
    }

    private static Rectangle GetSliderTrackRect(Rectangle row) =>
        new(row.X + 12, row.Y + 38, row.Width - 24, 14);

    private static Rectangle GetOptionPrevRect(Rectangle row) => new(row.Right - 196, row.Y + 7, 28, 30);

    private static Rectangle GetOptionValueRect(Rectangle row) => new(row.Right - 164, row.Y + 7, 120, 30);

    private static Rectangle GetOptionNextRect(Rectangle row) => new(row.Right - 40, row.Y + 7, 28, 30);

    private static Rectangle GetControlRowRect(Rectangle panel, int visibleRow)
    {
        var c = GetContentRect(panel);
        return new Rectangle(c.X, c.Y + 34 + visibleRow * 44, c.Width - 46, 38);
    }

    private static Rectangle GetControlsScrollUpRect(Rectangle panel)
    {
        var c = GetContentRect(panel);
        return new Rectangle(c.Right - 36, c.Y + 34, 34, 34);
    }

    private static Rectangle GetControlsScrollDownRect(Rectangle panel)
    {
        var c = GetContentRect(panel);
        return new Rectangle(c.Right - 36, c.Y + 34 + ControlsVisibleRows * 44 - 40, 34, 34);
    }

    private static Rectangle GetBackButtonRect(Rectangle panel) =>
        new(panel.X + 24, panel.Bottom - 46, 134, 34);

    private static Rectangle GetResetButtonRect(Rectangle panel) =>
        new(panel.Right - 220, panel.Bottom - 46, 196, 34);

    private static string FormatPercent(float value) => $"{(int)MathF.Round(value * 100f)}%";
}
