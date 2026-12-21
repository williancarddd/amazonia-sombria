using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Prologue;

/// <summary>
/// Official 3-card narrative opening ("Prólogo - A Boca da Noite", GDD_ROTEIRO_MISSOES.md) played when starting a
/// brand-new save profile: an animated illustration per card (<see cref="PrologueBackdrop"/>) with the narration as a
/// cinematic caption in the lower third.
/// </summary>
public sealed class PrologueScene : IScene
{
    private readonly ITextProvider _text;
    private readonly KeyLabels _keys;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly EventBus _events;
    private readonly GraphicsDevice _device;
    private readonly AudioService _audio;
    private readonly AssetCatalog? _assets;
    private readonly ILog _log;
    private readonly Action _onComplete;

    private readonly string[] _slideKeys = ["ui.prologue.slide1", "ui.prologue.slide2", "ui.prologue.slide3"];
    private PrologueBackdrop? _backdrop;
    private readonly int _startCard;
    private int _slideIndex;
    private float _slideElapsed;
    private bool _completing;
    private string? _wrappedSource;
    private int _wrappedWidth;
    private float _wrappedScale;
    private List<string> _wrappedLines = [];
    private string? _header;
    private int _headerSlide = -1;

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    public PrologueScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        GraphicsDevice device,
        AudioService audio,
        AssetCatalog? assets,
        ILog log,
        Action onComplete,
        int startCard = 0)
    {
        _text = text;
        _keys = new KeyLabels(text, bindings: null); // the prologue names only fixed UI keys
        _font = font;
        _ui = ui;
        _events = events;
        _device = device;
        _audio = audio;
        _assets = assets;
        _log = log;
        _onComplete = onComplete;
        _startCard = Math.Clamp(startCard, 0, _slideKeys.Length - 1);
    }

    public void Enter()
    {
        _slideIndex = _startCard;
        _slideElapsed = 0f;
        _completing = false;
        _backdrop ??= new PrologueBackdrop(_device, _ui, _audio, _assets, _log);
        _backdrop.SetScene(_slideIndex);
    }

    public void Exit()
    {
        _backdrop?.Dispose();
        _backdrop = null;
    }

    public void Update(in FrameTime time, in InputFrame input)
    {
        _slideElapsed += time.RealDeltaSeconds;
        _backdrop?.Update(time.RealDeltaSeconds);

        // Leaving (end or skip) waits for the fade to black so the cut into gameplay is not abrupt.
        if (_completing)
        {
            if (_backdrop is null || _backdrop.IsFadeComplete)
            {
                _completing = false;
                _onComplete();
            }
            return;
        }

        if (input.IsPressed(GameAction.Cancel))
        {
            _events.Publish(new UiFeedback(UiSound.Confirm));
            Complete();
            return;
        }

        // Like a dialogue, a slide advances on Enter or Space as well as a click (V52: MenuConfirm).
        if (input.IsPressed(GameAction.MenuConfirm) || input.IsPressed(GameAction.UiClick))
        {
            _events.Publish(new UiFeedback(UiSound.Click));
            if (_slideIndex + 1 < _slideKeys.Length)
            {
                _slideIndex++;
                _slideElapsed = 0f;
                _backdrop?.SetScene(_slideIndex);
            }
            else
            {
                Complete();
            }
        }
    }

    private void Complete()
    {
        if (_backdrop is null)
        {
            _onComplete();
            return;
        }
        _completing = true;
        _backdrop.BeginFadeOut();
    }

    public void Draw(RenderContext context)
    {
        var sb = context.SpriteBatch;
        var display = context.Display;
        float w = display.UiWidth;
        float h = display.UiHeight;

        context.Device.Clear(new Color(4, 9, 8));
        _backdrop?.Draw(sb, display.UiTransform, w, h);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        // Caption in the lower third: the narration fades and rises in a little after each card change.
        float fade = Math.Clamp((_slideElapsed - 0.35f) / 0.9f, 0f, 1f);
        float rise = (1f - fade) * 10f;
        const int CaptionWidth = 920;
        int cx = (int)(w * 0.5f);
        int captionTop = (int)(h * 0.70f);

        if (_headerSlide != _slideIndex || _header is null)
        {
            _header = $"{_text.Get("ui.prologue.title")}   ({_slideIndex + 1}/{_slideKeys.Length})";
            _headerSlide = _slideIndex;
        }
        string header = _header;
        var hm = _font.Measure(header, 0.56f);
        _font.Draw(sb, header, new Vector2(cx - hm.X * 0.5f, captionTop - 40), AmazoniaUiTheme.AmberBright * 0.9f, 0.56f);
        _ui.DrawDivider(sb, cx - 220, captionTop - 10, 440);

        DrawCenteredWrapped(sb, _text.Get(_slideKeys[_slideIndex]), cx - CaptionWidth / 2, captionTop + 8 + (int)rise,
            CaptionWidth, AmazoniaUiTheme.TextPrimary * fade, 0.70f);

        string hint = _keys.Hint(ControlHints.Prologue);
        var hintM = _font.Measure(hint, 0.48f);
        _font.Draw(sb, hint, new Vector2(cx - hintM.X * 0.5f, h - 34), AmazoniaUiTheme.TextSubtle * 0.85f, 0.48f);

        _backdrop?.DrawFadeOverlay(sb, w, h);
        sb.End();
    }

    private void DrawCenteredWrapped(SpriteBatch sb, string text, int x, int y, int maxWidth, Color color, float scale)
    {
        // The caption only changes with the card, so it is wrapped once per card, not on every Draw (R6-17).
        if (!ReferenceEquals(text, _wrappedSource) || maxWidth != _wrappedWidth || scale != _wrappedScale)
        {
            _wrappedLines = AmazoniaUiTheme.WrapText(_font, text, maxWidth, scale);
            _wrappedSource = text;
            _wrappedWidth = maxWidth;
            _wrappedScale = scale;
        }
        var lines = _wrappedLines;

        int cy = y;
        for (int i = 0; i < lines.Count; i++)
        {
            var m = _font.Measure(lines[i], scale);
            _font.Draw(sb, lines[i], new Vector2(x + (maxWidth - m.X) * 0.5f, cy), color, scale);
            cy += (int)(32 * scale + 10);
        }
    }
}
