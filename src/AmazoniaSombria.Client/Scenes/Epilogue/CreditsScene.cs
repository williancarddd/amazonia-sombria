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
/// Final credits screen shown between the epilogue narration cards and the post-credits sequel teaser.
/// Pushed on top of the frozen world and transitions into the post-credits scene when complete or skipped.
/// </summary>
public sealed class CreditsScene : IScene
{
    private readonly ITextProvider _text;
    private readonly KeyLabels _keys;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly EventBus _events;
    private readonly Action _onComplete;
    private readonly CreditsTimeline _timeline = new();

    private readonly List<CreditRow> _rows = new();
    private float _totalHeightPx;
    private float _lastUiHeight = 720f;
    private bool _finished;

    private readonly record struct CreditRow(string Text, float Scale, Color Color, float GapAfter, bool Divider = false);

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    public CreditsScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        EventBus events,
        Action onComplete)
    {
        _text = text;
        _keys = new KeyLabels(text, bindings: null);
        _font = font;
        _ui = ui;
        _events = events;
        _onComplete = onComplete;
    }

    public void Enter()
    {
        _finished = false;
        BuildRows();
    }

    public void Exit() { }

    public void Update(in FrameTime time, in InputFrame input)
    {
        bool fastForward = input.IsHeld(GameAction.MenuConfirm) || input.IsHeld(GameAction.UiClick);
        bool skip = input.IsPressed(GameAction.Cancel);
        bool leavingBefore = _timeline.IsLeaving;

        float maxScroll = _lastUiHeight + _totalHeightPx + 60f;
        _timeline.Update(time.RealDeltaSeconds, maxScroll, fastForward, skip);

        if (!leavingBefore && _timeline.IsLeaving && skip)
            _events.Publish(new UiFeedback(UiSound.Confirm));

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
        _lastUiHeight = h;

        context.Device.Clear(EpilogueBackdrop.Void);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        DrawAmbientEmbers(sb, w, h, _timeline.TotalElapsed);

        float cx = w * 0.5f;
        float y = h + 40f - _timeline.ScrollOffsetPx;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (y > -80f && y < h + 80f)
            {
                if (row.Divider)
                {
                    _ui.DrawDivider(sb, (int)(cx - 180f), (int)y, 360, new Color(156, 126, 68, 175));
                }
                else
                {
                    var m = _font.Measure(row.Text, row.Scale);
                    _font.Draw(sb, row.Text, new Vector2(cx - m.X * 0.5f, y), row.Color, row.Scale);
                }
            }
            y += row.GapAfter;
        }

        // Top and bottom subtle vignette bars so scrolling lines fade smoothly near the edges.
        DrawEdgeFade(sb, w, h);

        if (_timeline.ShowsHint)
        {
            string hint = _keys.Hint(ControlHints.Credits);
            var hintM = _font.Measure(hint, 0.48f);
            _font.Draw(sb, hint, new Vector2(cx - hintM.X * 0.5f, h - 34f), AmazoniaUiTheme.TextSubtle * 0.85f, 0.48f);
        }

        float black = _timeline.BlackOverlay;
        if (black > 0f)
            sb.Draw(_ui.Pixel, new Rectangle(0, 0, (int)w + 1, (int)h + 1), Color.Black * Math.Clamp(black, 0f, 1f));

        sb.End();
    }

    private void BuildRows()
    {
        _rows.Clear();

        void AddTitle(string key) =>
            _rows.Add(new CreditRow(_text.Get(key), 1.15f, AmazoniaUiTheme.AmberBright, 58f));
        void AddSubtitle(string key) =>
            _rows.Add(new CreditRow(_text.Get(key), 0.66f, AmazoniaUiTheme.TextSubtle, 44f));
        void AddDivider() =>
            _rows.Add(new CreditRow("", 0f, Color.Transparent, 46f, Divider: true));
        void AddSection(string key) =>
            _rows.Add(new CreditRow(_text.Get(key), 0.60f, AmazoniaUiTheme.AmberBright * 0.92f, 34f));
        void AddLine(string key, float gap = 32f) =>
            _rows.Add(new CreditRow(_text.Get(key), 0.58f, AmazoniaUiTheme.TextPrimary, gap));

        AddTitle("app.title");
        AddSubtitle("ui.credits.title");
        AddDivider();

        AddSection("ui.credits.section_creation");
        AddLine("ui.credits.creator_name", 52f);

        AddSection("ui.credits.section_tech");
        AddLine("ui.credits.tech_stack", 52f);

        AddSection("ui.credits.section_assets");
        AddLine("ui.credits.assets_3d");
        AddLine("ui.credits.assets_fonts", 52f);

        AddSection("ui.credits.section_shaders");
        AddLine("ui.credits.shaders", 64f);

        AddDivider();
        AddLine("ui.credits.thanks", 40f);

        _totalHeightPx = 0f;
        for (int i = 0; i < _rows.Count; i++)
            _totalHeightPx += _rows[i].GapAfter;
    }

    private void DrawAmbientEmbers(SpriteBatch sb, float w, float h, float elapsed)
    {
        const int Count = 28;
        for (int i = 0; i < Count; i++)
        {
            float seed = i * 1.6180339f;
            float xNorm = (seed * 0.73f) % 1f;
            float yNorm = 1f - ((elapsed * (0.018f + (i % 5) * 0.005f) + seed * 0.41f) % 1f);
            float drift = MathF.Sin(elapsed * 0.9f + seed * 4f) * 14f;
            float alpha = (0.12f + 0.14f * MathF.Sin(elapsed * 1.4f + seed * 3f)) * MathF.Sin(yNorm * MathF.PI);
            int size = 2 + (i % 3);
            sb.Draw(_ui.Pixel, new Rectangle((int)(xNorm * w + drift), (int)(yNorm * h), size, size),
                AmazoniaUiTheme.AmberBright * Math.Clamp(alpha, 0f, 0.35f));
        }
    }

    private void DrawEdgeFade(SpriteBatch sb, float w, float h)
    {
        const int Steps = 16;
        const float Band = 88f;
        float stepH = Band / Steps;
        for (int i = 0; i < Steps; i++)
        {
            float a = (1f - i / (float)Steps);
            a *= a;
            int yTop = (int)(i * stepH);
            int yBot = (int)(h - (i + 1) * stepH);
            sb.Draw(_ui.Pixel, new Rectangle(0, yTop, (int)w + 1, (int)stepH + 2), EpilogueBackdrop.Void * a);
            sb.Draw(_ui.Pixel, new Rectangle(0, yBot, (int)w + 1, (int)stepH + 2), EpilogueBackdrop.Void * a);
        }
    }
}
