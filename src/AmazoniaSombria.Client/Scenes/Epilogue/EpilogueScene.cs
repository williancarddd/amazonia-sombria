using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Epilogue;

/// <summary>
/// "Epílogo - O Nascer de Kuaracy" (GDD_ROTEIRO_MISSOES.md): three short cards played over the live world when the last
/// story mission is won. Cards 1 and 2 carry the narration in the lower third (same caption layout as the prologue);
/// card 3 has no text, only a spark in the dark. Pushed on the scene stack, so the world below stays frozen and the
/// player returns to it afterwards. The pictures are the painted illustrations of <see cref="EpilogueBackdrop"/>.
/// </summary>
public sealed class EpilogueScene : IScene
{
    private readonly string[] _captionKeys = ["ui.epilogue.slide1", "ui.epilogue.slide2"];

    private readonly ITextProvider _text;
    private readonly KeyLabels _keys;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly EventBus _events;
    private readonly Action _onComplete;
    private readonly EpilogueTimeline _timeline;
    private readonly GraphicsDevice? _device;
    private readonly AssetCatalog? _assets;
    private readonly ILog _log;
    private EpilogueBackdrop? _backdrop;

    private string? _wrappedSource;
    private int _wrappedWidth;
    private List<string> _wrappedLines = [];
    private bool _finished;

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    public EpilogueScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        GraphicsDevice? device,
        AssetCatalog? assets,
        ILog log,
        Action onComplete,
        int startCard = 0,
        int endCard = EpilogueTimeline.FinalCardIndex,
        bool showPostCreditsTeaser = false)
    {
        _text = text;
        _keys = new KeyLabels(text, bindings: null); // the epilogue names only fixed UI keys
        _font = font;
        _ui = ui;
        _events = events;
        _onComplete = onComplete;
        _timeline = new EpilogueTimeline(startCard, endCard, showPostCreditsTeaser);
        _device = device;
        _assets = assets;
        _log = log;
    }

    public void Enter()
    {
        _finished = false;
        _backdrop ??= new EpilogueBackdrop(_device, _ui, _assets, _log);
    }

    public void Exit()
    {
        _backdrop?.Dispose();
        _backdrop = null;
    }

    public void Update(in FrameTime time, in InputFrame input)
    {
        int before = _timeline.CardIndex;
        bool advance = input.IsPressed(GameAction.MenuConfirm) || input.IsPressed(GameAction.UiClick);
        bool skip = input.IsPressed(GameAction.Cancel);
        bool leavingBefore = _timeline.IsLeaving;
        _timeline.Update(time.RealDeltaSeconds, advance, skip);

        if (_timeline.CardIndex != before || (!leavingBefore && _timeline.IsLeaving && (advance || skip)))
            _events.Publish(new UiFeedback(skip ? UiSound.Confirm : UiSound.Click));

        if (_timeline.IsComplete && !_finished)
        {
            _finished = true;
            _onComplete();
        }
    }

    public void Draw(RenderContext context)
    {
        var sb = context.SpriteBatch;
        var display = context.Display;
        float w = display.UiWidth;
        float h = display.UiHeight;

        context.Device.Clear(EpilogueBackdrop.Void);
        _backdrop?.Draw(sb, display.UiTransform, _timeline.CardIndex, _timeline.CardElapsed, _timeline.SparkIntensity, w, h);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);
        if (_timeline.HasCaption)
            DrawCaption(sb, w, h);
        else if (_timeline.PostCreditsTeaserAlpha > 0f)
            DrawPostCreditsTeaser(sb, w, h, _timeline.PostCreditsTeaserAlpha);
        if (_timeline.ShowsHint)
        {
            string hint = _keys.Hint(ControlHints.Epilogue);
            var hintM = _font.Measure(hint, 0.48f);
            _font.Draw(sb, hint, new Vector2(w * 0.5f - hintM.X * 0.5f, h - 34), AmazoniaUiTheme.TextSubtle * 0.85f, 0.48f);
        }

        float black = _timeline.BlackOverlay;
        if (black > 0f)
            sb.Draw(_ui.Pixel, new Rectangle(0, 0, (int)w + 1, (int)h + 1), Color.Black * Math.Clamp(black, 0f, 1f));
        sb.End();
    }

    private void DrawCaption(SpriteBatch sb, float w, float h)
    {
        const int CaptionWidth = 920;
        const float Scale = 0.70f;
        int cx = (int)(w * 0.5f);
        int captionTop = (int)(h * 0.78f);

        // The narration fades and rises in a little after each card change, like the prologue's.
        float fade = Math.Clamp((_timeline.CardElapsed - 0.5f) / 1.0f, 0f, 1f);
        int rise = (int)((1f - fade) * 10f);

        string header = _text.Get("ui.epilogue.title");
        var hm = _font.Measure(header, 0.56f);
        _font.Draw(sb, header, new Vector2(cx - hm.X * 0.5f, captionTop - 40), AmazoniaUiTheme.AmberBright * (0.9f * fade), 0.56f);
        _ui.DrawDivider(sb, cx - 220, captionTop - 10, 440, new Color(156, 126, 68, 190) * fade);

        string caption = _text.Get(_captionKeys[_timeline.CardIndex]);
        // The caption only changes with the card, so it is wrapped once per card, not on every Draw.
        if (!ReferenceEquals(caption, _wrappedSource) || CaptionWidth != _wrappedWidth)
        {
            _wrappedLines = AmazoniaUiTheme.WrapText(_font, caption, CaptionWidth, Scale);
            _wrappedSource = caption;
            _wrappedWidth = CaptionWidth;
        }

        int y = captionTop + 8 + rise;
        for (int i = 0; i < _wrappedLines.Count; i++)
        {
            var m = _font.Measure(_wrappedLines[i], Scale);
            _font.Draw(sb, _wrappedLines[i], new Vector2(cx - m.X * 0.5f, y), AmazoniaUiTheme.TextPrimary * fade, Scale);
            y += (int)(32 * Scale + 10);
        }
    }

    private void DrawPostCreditsTeaser(SpriteBatch sb, float w, float h, float alpha)
    {
        float cx = w * 0.5f;
        float baseY = h * 0.78f;

        string line = _text.Get("ui.epilogue.teaser_line");
        var lineM = _font.Measure(line, 0.68f);
        _font.Draw(sb, line, new Vector2(cx - lineM.X * 0.5f, baseY), AmazoniaUiTheme.TextPrimary * alpha, 0.68f);

        float contAlpha = Math.Clamp((alpha - 0.35f) / 0.65f, 0f, 1f);
        if (contAlpha > 0f)
        {
            string cont = _text.Get("ui.epilogue.teaser_continue");
            var contM = _font.Measure(cont, 0.74f);
            _font.Draw(sb, cont, new Vector2(cx - contM.X * 0.5f, baseY + 46f), AmazoniaUiTheme.AmberBright * contAlpha, 0.74f);
        }
    }
}
