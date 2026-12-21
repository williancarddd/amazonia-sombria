using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.MainMenu;

/// <summary>
/// Dark Amazonian main menu: carved itaúba &amp; amber plates over the animated <see cref="TitleBackdrop"/>
/// ("A última fogueira antes do Breu"), with centered start options, simple hover tooltips, and an explicit
/// title-screen toggle to enable Dev Mode (player final-version mode is the default).
/// </summary>
public sealed class MainMenuScene : IScene
{
    private const int MenuPanelWidth = 390;
    private const int MenuButtonHeight = 48;
    private const int MenuButtonGap = 16;
    private const int MenuPanelPaddingY = 24;
    private const int MenuPanelPaddingX = 26;

    private readonly ITextProvider _text;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly EventBus _events;
    private readonly Action _onStartGameplay;
    private readonly Action _onOpenSettings;
    private readonly Action _onQuit;
    private readonly Func<string?>? _retryPlayAvailability;
    private string? _playUnavailableMessageKey;
    private readonly Func<bool>? _getDevMode;
    private readonly Action<bool>? _setDevMode;
    private readonly string _version;
    private readonly GraphicsDevice _device;
    private readonly AssetCatalog? _assets;
    private readonly ILog _log;

    private TitleBackdrop? _backdrop;
    private Action? _pendingAction;
    private float _uiWidth = DisplayService.VirtualWidth;
    private float _uiHeight = DisplayService.VirtualHeight;
    private int _selectedIndex;
    private int _hoveredOption = -1;
    private bool _hoveringDevToggle;
    private bool _pointerDown;
    private Point _lastCursor;
    private readonly string[] _optionKeys = ["ui.menu.play", "ui.menu.settings", "ui.menu.quit"];
    private readonly string[] _optionTooltipKeys = ["ui.menu.tooltip.play", "ui.menu.tooltip.settings", "ui.menu.tooltip.quit"];

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    public MainMenuScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        string version,
        GraphicsDevice device,
        AssetCatalog? assets,
        ILog log,
        Action onStartGameplay,
        Action onOpenSettings,
        Action onQuit,
        Func<bool>? getDevMode = null,
        Action<bool>? setDevMode = null,
        string? playUnavailableMessageKey = null,
        Func<string?>? retryPlayAvailability = null)
    {
        _text = text;
        _font = font;
        _ui = ui;
        _events = events;
        _version = version;
        _onStartGameplay = onStartGameplay;
        _onOpenSettings = onOpenSettings;
        _onQuit = onQuit;
        _playUnavailableMessageKey = playUnavailableMessageKey;
        _retryPlayAvailability = retryPlayAvailability;
        _getDevMode = getDevMode;
        _setDevMode = setDevMode;
        _device = device;
        _assets = assets;
        _log = log;
    }

    public void Enter()
    {
        _selectedIndex = 0;
        _hoveredOption = -1;
        _hoveringDevToggle = false;
        _pendingAction = null;
        _backdrop ??= new TitleBackdrop(_device, _ui, _assets, _log);
    }

    public void Exit()
    {
        _backdrop?.Dispose();
        _backdrop = null;
    }

    private CursorState _cursorState;

    public CursorState Cursor => _cursorState;

    public void Update(in FrameTime time, in InputFrame input)
    {
        _cursorState = CursorState.Default;
        _hoveredOption = -1;
        _hoveringDevToggle = false;
        _pointerDown = input.IsHeld(GameAction.UiClick);
        _lastCursor = input.VirtualCursor;
        _backdrop?.Update(time.RealDeltaSeconds, input.VirtualCursor.ToVector2(), boostFire: _selectedIndex == 0, _uiWidth, _uiHeight);

        // "Iniciar Jornada" waits for the fire to die down and the screen to darken before leaving the menu.
        if (_pendingAction is not null)
        {
            if (_backdrop is null || _backdrop.IsFadeComplete)
            {
                var action = _pendingAction;
                _pendingAction = null;
                action();
            }
            return;
        }

        var mouse = input.VirtualCursor;
        bool clicked = input.IsPressed(GameAction.UiClick);
        var panel = GetMenuPanelRect(_uiWidth, _uiHeight);

        for (int i = 0; i < _optionKeys.Length; i++)
        {
            var btnRect = GetOptionButtonRect(panel, i);
            if (btnRect.Contains(mouse))
            {
                _cursorState = i == 0 && _playUnavailableMessageKey is not null
                    ? CursorState.Blocked : CursorState.Hover;
                _hoveredOption = i;
                // Only a moving (or clicking) mouse takes the selection: a pointer resting on a button must not
                // undo every W/S press on the next frame (R6-N3).
                if (input.PointerMoved || clicked)
                    _selectedIndex = i;
                if (clicked)
                {
                    _events.Publish(new UiFeedback(UiSound.Confirm));
                    ActivateOption(_selectedIndex);
                    return;
                }
            }
        }

        if (_getDevMode is not null && _setDevMode is not null)
        {
            var devRect = GetDevToggleRect(_uiWidth, _uiHeight);
            if (devRect.Contains(mouse))
            {
                _cursorState = CursorState.Hover;
                _hoveringDevToggle = true;
                if (clicked)
                {
                    _setDevMode(!_getDevMode());
                    _events.Publish(new UiFeedback(UiSound.Select));
                    return;
                }
            }
        }

        // Fixed UI keys (arrows and W/S always), not the rebindable movement actions (V26).
        if (input.IsPressed(GameAction.NavigateDown))
        {
            _selectedIndex = (_selectedIndex + 1) % _optionKeys.Length;
            _events.Publish(new UiFeedback(UiSound.Select));
        }
        else if (input.IsPressed(GameAction.NavigateUp))
        {
            _selectedIndex = (_selectedIndex - 1 + _optionKeys.Length) % _optionKeys.Length;
            _events.Publish(new UiFeedback(UiSound.Select));
        }
        else if (input.IsPressed(GameAction.MenuConfirm))
        {
            // A front-end menu: Enter or Space confirms (V52).
            _events.Publish(new UiFeedback(UiSound.Confirm));
            ActivateOption(_selectedIndex);
        }
        else if (input.IsPressed(GameAction.Cancel))
        {
            _events.Publish(new UiFeedback(UiSound.Back));
            _onQuit();
        }
    }

    private void ActivateOption(int index)
    {
        // Play pressed while blocked asks the host to try again (a save file another window held may be free now);
        // the answer is the message that still blocks Play, or null.
        if (index == 0 && _playUnavailableMessageKey is not null && _retryPlayAvailability is not null)
            _playUnavailableMessageKey = _retryPlayAvailability();

        if (index == 0 && _playUnavailableMessageKey is not null)
        {
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        if (index == 0 && _backdrop is not null)
        {
            _backdrop.BeginFadeOut();
            _pendingAction = _onStartGameplay;
        }
        else if (index == 0) _onStartGameplay();
        else if (index == 1) _onOpenSettings();
        else _onQuit();
    }

    public void Draw(RenderContext context)
    {
        var device = context.Device;
        var sb = context.SpriteBatch;
        var display = context.Display;
        float w = display.UiWidth;
        float h = display.UiHeight;
        _uiWidth = w;
        _uiHeight = h;

        device.Clear(new Color(6, 12, 10));
        _backdrop?.Draw(sb, display.UiTransform, w, h);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        // 1. Carved title emblem crest (centered at top)
        float cx = w * 0.5f;
        string title = _text.Get("ui.game.title");
        string subtitle = _text.Get("ui.game.subtitle");
        var titleSize = _font.Measure(title, 1.62f);
        var subSize = _font.Measure(subtitle, 0.72f);

        int crestW = (int)MathF.Max(titleSize.X + 120f, 560f);
        const int crestH = 144;
        int crestX = (int)(cx - crestW * 0.5f);
        int crestY = GetCrestY(h);
        _ui.DrawCarvedPanel(sb, new Rectangle(crestX, crestY, crestW, crestH), warmBorder: true, UiPanelSurface.Bark);

        _ui.DrawMedallionSocket(sb, new Rectangle((int)cx - 20, crestY - 20, 40, 40), "node_chosen");
        _ui.DrawIcon(sb, "amber", new Rectangle((int)cx - 12, crestY - 12, 24, 24), Color.White);

        var titlePos = new Vector2(cx - titleSize.X * 0.5f, crestY + 24f);
        _font.Draw(sb, title, titlePos + new Vector2(2f, 3f), new Color(4, 8, 6, 220), 1.62f);
        _font.Draw(sb, title, titlePos, AmazoniaUiTheme.AmberBright, 1.62f);

        _ui.DrawDivider(sb, crestX + 46, crestY + 86, crestW - 92);
        _font.Draw(sb, subtitle, new Vector2(cx - subSize.X * 0.5f, crestY + 100f), new Color(188, 212, 192), 0.72f);

        // 2. Centered carved Itaúba menu panel with the 3 start options
        var panel = GetMenuPanelRect(w, h);
        _ui.DrawCarvedPanel(sb, panel, warmBorder: true);

        for (int i = 0; i < _optionKeys.Length; i++)
        {
            bool selected = i == _selectedIndex;
            bool disabled = i == 0 && _playUnavailableMessageKey is not null;
            bool pressed = _pointerDown && _hoveredOption == i && !disabled;
            string label = _text.Get(_optionKeys[i]);
            var btnRect = GetOptionButtonRect(panel, i);

            _ui.DrawButtonFrame(sb, btnRect, selected, pressed, disabled);

            if (selected && !disabled)
            {
                int cy = btnRect.Center.Y + (pressed ? 1 : 0);
                _ui.DrawStatDiamond(sb, btnRect.X + 18, cy, AmazoniaUiTheme.AmberBright);
                _ui.DrawStatDiamond(sb, btnRect.Right - 18, cy, AmazoniaUiTheme.AmberBright);
            }

            var color = disabled
                ? AmazoniaUiTheme.MossMuted
                : selected ? AmazoniaUiTheme.AmberBright : new Color(198, 212, 198);
            var textArea = new Rectangle(btnRect.X + 30, btnRect.Y + (pressed ? 3 : 2), btnRect.Width - 60, btnRect.Height - 4);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, label, textArea, color, maxScale: 0.84f, minScale: 0.52f);
        }

        // 3. Explicit Dev Mode toggle button (bottom-right, OFF by default so player mode is the default)
        bool devOn = _getDevMode is not null && _getDevMode();
        if (_getDevMode is not null && _setDevMode is not null)
        {
            var devRect = GetDevToggleRect(w, h);
            bool devPressed = _pointerDown && _hoveringDevToggle;
            _ui.DrawButtonFrame(sb, devRect, selected: devOn || _hoveringDevToggle, pressed: devPressed);

            var switchRect = new Rectangle(devRect.X + 10, devRect.Y + (devRect.Height - 16) / 2, 30, 16);
            _ui.DrawToggleSwitch(sb, switchRect, devOn, _hoveringDevToggle);

            string devState = _text.Get(devOn ? "ui.settings.on" : "ui.settings.off");
            string devLabel = $"{_text.Get("ui.menu.dev_mode")}: {devState}";
            var devTextArea = new Rectangle(switchRect.Right + 8, devRect.Y + 2, devRect.Right - switchRect.Right - 16, devRect.Height - 4);
            AmazoniaUiTheme.DrawTextFitted(
                sb,
                _font,
                devLabel,
                devTextArea,
                devOn ? AmazoniaUiTheme.AmberBright : (_hoveringDevToggle ? AmazoniaUiTheme.TextPrimary : AmazoniaUiTheme.TextSubtle),
                maxScale: 0.44f,
                minScale: 0.30f);
        }

        // 4. Version tag at bottom-left
        _font.Draw(sb, $"v{_version}", new Vector2(22f, h - 36f), new Color(138, 162, 142), 0.48f);

        if (_playUnavailableMessageKey is not null)
        {
            var notice = new Rectangle(panel.X, panel.Bottom + 12, panel.Width, 42);
            AmazoniaUiTheme.DrawTextFitted(sb, _font, _text.Get(_playUnavailableMessageKey), notice,
                AmazoniaUiTheme.TextPrimary, maxScale: 0.50f, minScale: 0.33f);
        }

        // 5. Simple hover tooltip explaining the hovered option
        if (_pendingAction is null)
        {
            if (_hoveredOption is >= 0 and < 3)
            {
                _ui.DrawSimpleTooltip(
                    sb,
                    _font,
                    _lastCursor,
                    _text.Get(_optionKeys[_hoveredOption]),
                    _text.Get(_hoveredOption == 0 && _playUnavailableMessageKey is not null
                        ? _playUnavailableMessageKey : _optionTooltipKeys[_hoveredOption]),
                    w,
                    h);
            }
            else if (_hoveringDevToggle)
            {
                _ui.DrawSimpleTooltip(
                    sb,
                    _font,
                    _lastCursor,
                    _text.Get("ui.menu.dev_mode"),
                    _text.Get(devOn ? "ui.menu.tooltip.dev_on" : "ui.menu.tooltip.dev_off"),
                    w,
                    h,
                    accent: devOn ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.MossMuted);
            }
        }

        _backdrop?.DrawFadeOverlay(sb, w, h);
        sb.End();
    }

    private static int GetCrestY(float uiHeight) => (int)(uiHeight * 0.13f);

    private Rectangle GetMenuPanelRect(float uiWidth, float uiHeight)
    {
        int count = _optionKeys.Length;
        int panelH = MenuPanelPaddingY * 2 + count * MenuButtonHeight + (count - 1) * MenuButtonGap;
        int crestBottom = GetCrestY(uiHeight) + 144;
        int bottomSafeY = (int)uiHeight - 66;
        int panelX = (int)(uiWidth * 0.5f - MenuPanelWidth * 0.5f);
        int panelY = crestBottom + Math.Max(22, (bottomSafeY - crestBottom - panelH) / 2);
        return new Rectangle(panelX, panelY, MenuPanelWidth, panelH);
    }

    private static Rectangle GetOptionButtonRect(Rectangle panel, int index) =>
        new(
            panel.X + MenuPanelPaddingX,
            panel.Y + MenuPanelPaddingY + index * (MenuButtonHeight + MenuButtonGap),
            panel.Width - MenuPanelPaddingX * 2,
            MenuButtonHeight);

    private static Rectangle GetDevToggleRect(float uiWidth, float uiHeight) =>
        new((int)uiWidth - 238, (int)uiHeight - 54, 216, 34);
}
