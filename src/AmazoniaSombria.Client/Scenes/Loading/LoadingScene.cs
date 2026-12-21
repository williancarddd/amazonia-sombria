using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Loading;

/// <summary>
/// Animated dark-Amazonian loading screen (§8.4, §6.4): drives background CPU preparation plus stepped
/// main-thread GPU stages of <see cref="GameplayScene"/> while animating fireflies, orbiting amber runes,
/// a shimmering progress bar, and rotating expedition tips. A stage that throws does not crash the game: the error is
/// logged, the screen says the world could not be prepared, and Confirm, Cancel or a click returns to the menu (R7-08).
/// The hand-over is guarded the same way: <c>onReady</c> must enter the scene without dropping this one first
/// (<see cref="SceneStack.HandOver"/>), so an exception thrown by <see cref="GameplayScene.Enter"/> leaves this screen on
/// the stack in its error state, still owning (and later disposing) the half-entered scene.
/// </summary>
public sealed class LoadingScene : IScene, IDisposable
{
    private const float MinHoldAfterDoneSeconds = 0.25f;
    private const float FadeOutSeconds = 0.35f;
    private const float TipRotateSeconds = 4.5f;

    private static readonly string[] TipKeys =
    [
        "ui.loading.tip1",
        "ui.loading.tip2",
        "ui.loading.tip3",
        "ui.loading.tip4",
        "ui.loading.tip5",
    ];

    // A tip that names keys goes through ControlHints (AGENTS.md section 3); null means the tip is plain text.
    private static readonly ControlHint?[] TipHints = [null, null, null, null, ControlHints.LoadingTip5];

    private static readonly string[] BackdropFiles =
    [
        "prologue_1_house.png",
        "prologue_2_igarape.png",
        "prologue_3_trail.png",
    ];

    private readonly record struct EmberMote(float XFrac, float YFrac, float SpeedY, float DriftX, float Phase, float Size, bool Warm);

    private readonly ITextProvider _text;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _ui;
    private readonly GraphicsDevice _device;
    private readonly GameplayScene _targetScene;
    private readonly Action<GameplayScene> _onReady;
    private readonly Action _onFailed;
    private readonly ILog _log;
    private readonly AssetCatalog? _assets;
    private readonly KeyLabels _keys;
    private readonly EmberMote[] _motes = new EmberMote[34];

    private AssetScope? _scope;
    private Texture2D? _iconTex;
    private Texture2D? _backdropTex;
    private int _backdropVariant;
    private int _framesAtLastStage = -1;
    private float _elapsed;
    private float _targetProgress;
    private float _displayProgress;
    private string _stageKey = "ui.loading.stage_world";
    private bool _loadCompleted;
    private float _doneElapsed;
    private float _fadeOut;
    private int _tipIndex;
    private bool _transitioned;
    private int _framesRendered;
    private bool _failed;
    private bool _failureHandled;

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    public LoadingScene(
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme ui,
        GraphicsDevice device,
        GameplayScene targetScene,
        Action<GameplayScene> onReady,
        Action onFailed,
        ILog log,
        AssetCatalog? assets = null,
        InputBindings? bindings = null)
    {
        _text = text;
        _font = font;
        _ui = ui;
        _device = device;
        _targetScene = targetScene;
        _onReady = onReady;
        _onFailed = onFailed ?? throw new ArgumentNullException(nameof(onFailed));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _assets = assets;
        _keys = new KeyLabels(text, bindings); // the tips and the error screen name keys through ControlHints

        var rng = new Random(Environment.TickCount);
        _tipIndex = rng.Next(TipKeys.Length);
        _backdropVariant = rng.Next(BackdropFiles.Length);
        for (int i = 0; i < _motes.Length; i++)
        {
            _motes[i] = new EmberMote(
                (float)rng.NextDouble(),
                (float)rng.NextDouble(),
                0.025f + (float)rng.NextDouble() * 0.045f,
                ((float)rng.NextDouble() - 0.5f) * 0.020f,
                (float)(rng.NextDouble() * Math.PI * 2.0),
                6f + (float)rng.NextDouble() * 14f,
                rng.NextDouble() > 0.30);
        }
    }

    public void Enter()
    {
        _elapsed = 0f;
        _targetProgress = 0.06f;
        _displayProgress = 0.02f;
        _stageKey = "ui.loading.stage_world";
        _loadCompleted = false;
        _doneElapsed = 0f;
        _fadeOut = 0f;
        _transitioned = false;
        _framesRendered = 0;
        _framesAtLastStage = -1;
        _failed = false;
        _failureHandled = false;

        _scope = new AssetScope("LoadingScene");
        if (_assets is not null && _assets.Entries.ContainsKey("app_icon"))
        {
            string iconPath = _assets.ResolvePath("app_icon");
            if (File.Exists(iconPath))
                _iconTex = TextureLoader.LoadPremultiplied(_device, iconPath, _scope);
        }

        if (_assets is not null)
        {
            try
            {
                string candidate = _assets.ResolveInFolder("ui_prologue_scenes", BackdropFiles[_backdropVariant % BackdropFiles.Length]);
                if (File.Exists(candidate))
                    _backdropTex = TextureLoader.LoadPremultiplied(_device, candidate, _scope);
            }
            catch (Exception ex) when (!IsFatal(ex))
            {
                _log.Warn("Loading", $"Loading backdrop unavailable, using atmospheric fallback: {ex.Message}");
            }
        }

        try
        {
            _targetScene.BeginPreload();
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            Fail(ex);
        }
    }

    public void Exit()
    {
        Dispose();
        if (!_transitioned)
            _targetScene.Dispose();
    }

    /// <summary>Releases the loading screen's own textures (Exit calls it; safe to call twice).</summary>
    public void Dispose()
    {
        _iconTex = null;
        _backdropTex = null;
        _scope?.Dispose();
        _scope = null;
    }

    public void Update(in FrameTime time, in InputFrame input)
    {
        float dt = MathF.Min(time.RealDeltaSeconds, 0.08f);
        _elapsed += dt;

        // Rotate helpful expedition tip every few seconds while loading
        if (_elapsed > TipRotateSeconds && (int)((_elapsed - dt) / TipRotateSeconds) != (int)(_elapsed / TipRotateSeconds))
            _tipIndex = (_tipIndex + 1) % TipKeys.Length;

        if (_failed)
        {
            // Front-end keys (V26/V52): Enter/Space, Esc or a click go back to the menu, which disposes the half-built scene.
            if (!_failureHandled && (input.IsPressed(GameAction.MenuConfirm) || input.IsPressed(GameAction.Cancel)
                                     || input.IsPressed(GameAction.UiClick)))
            {
                _failureHandled = true;
                _onFailed();
            }
            return;
        }

        // Render at least 2 frames before stepping heavy GPU work so the animated loading screen appears immediately,
        // then at most one GPU stage per drawn frame (I-9): an Update that runs without a Draw in between (the host
        // catching up after a slow stage) waits, so the bar and the fade keep moving.
        if (!_loadCompleted && _framesRendered >= 2 && _framesRendered != _framesAtLastStage)
        {
            _framesAtLastStage = _framesRendered;
            bool stageDone;
            float stageProgress;
            string stageKey;
            try
            {
                stageDone = _targetScene.AdvancePreload(out stageProgress, out stageKey);
            }
            catch (Exception ex) when (!IsFatal(ex))
            {
                Fail(ex);
                return;
            }

            if (stageDone)
            {
                _loadCompleted = true;
                _targetProgress = 1f;
                _stageKey = stageKey;
            }
            else
            {
                // Creep gently while waiting on the CPU task so the bar always feels alive.
                float softCreep = MathF.Min(0.27f, _targetProgress + dt * 0.09f);
                _targetProgress = MathF.Max(stageProgress, stageProgress <= 0.25f ? softCreep : stageProgress);
                _stageKey = stageKey;
            }
        }

        // Smooth visual catch-up toward the real stage progress
        float rate = _loadCompleted ? 8.5f : 4.5f;
        _displayProgress += (_targetProgress - _displayProgress) * (1f - MathF.Exp(-rate * dt));
        if (_loadCompleted && _displayProgress > 0.992f)
            _displayProgress = 1f;

        if (_loadCompleted)
        {
            _doneElapsed += dt;
            if (_doneElapsed >= MinHoldAfterDoneSeconds)
            {
                _fadeOut = MathF.Min(1f, _fadeOut + dt / FadeOutSeconds);
                if (_fadeOut >= 1f && !_transitioned)
                    HandOver();
            }
        }
    }

    /// <summary>
    /// Gives the prepared scene to <c>onReady</c>. If entering it throws, the hand-over left this screen on the stack:
    /// it shows the same recoverable error as a failed stage and keeps ownership of the scene (Exit disposes it).
    /// </summary>
    private void HandOver()
    {
        _transitioned = true;
        try
        {
            _onReady(_targetScene);
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            _transitioned = false;
            _fadeOut = 0f;
            _failed = true;
            _log.Error("Loading", $"Entering the prepared gameplay scene failed: {ex}");
        }
    }

    /// <summary>A loading stage threw: log it and switch the screen to its recoverable error state.</summary>
    private void Fail(Exception ex)
    {
        _failed = true;
        _log.Error("Loading", $"Preparing the gameplay scene failed at stage '{_stageKey}': {ex}");
    }

    /// <summary>
    /// Errors no screen can recover from (the process is out of memory or corrupted) still crash. Everything else a
    /// stage throws, a broken content row included (<c>ContentValidationException</c>, V64), shows the error screen.
    /// </summary>
    internal static bool IsFatal(Exception ex) =>
        ex is OutOfMemoryException or InsufficientExecutionStackException or AccessViolationException;

    public void Draw(RenderContext context)
    {
        _framesRendered++;
        var sb = context.SpriteBatch;
        var display = context.Display;
        float w = display.UiWidth;
        float h = display.UiHeight;
        float cx = w * 0.5f;
        float cy = h * 0.45f;
        var px = _ui.Pixel;

        context.Device.Clear(new Color(5, 11, 8));
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);

        // 1. Painted Amazonian atmosphere backdrop (slow Ken Burns drift) + soft drifting mist
        if (_backdropTex is not null)
        {
            float zoom = 1.04f + 0.035f * MathF.Sin(_elapsed * 0.22f);
            float cover = MathF.Max(w / _backdropTex.Width, h / _backdropTex.Height) * zoom;
            float drawW = _backdropTex.Width * cover;
            float drawH = _backdropTex.Height * cover;
            float panX = MathF.Sin(_elapsed * 0.17f) * MathF.Min(26f, (drawW - w) * 0.45f);
            float panY = MathF.Cos(_elapsed * 0.13f) * MathF.Min(14f, (drawH - h) * 0.45f);
            var bgRect = new Rectangle(
                (int)MathF.Round((w - drawW) * 0.5f + panX),
                (int)MathF.Round((h - drawH) * 0.5f + panY),
                (int)MathF.Round(drawW),
                (int)MathF.Round(drawH));
            sb.Draw(_backdropTex, bgRect, new Color(164, 178, 166, 255));
            sb.Draw(px, new Rectangle(0, 0, (int)w + 1, (int)h + 1), new Color(6, 12, 9, 138));
        }
        else
        {
            sb.Draw(px, new Rectangle(0, 0, (int)w + 1, (int)h + 1), new Color(6, 13, 10));
        }

        // Soft emerald canopy aura + layered glowing mist plumes (no hard-edged horizontal seam)
        sb.Draw(_ui.Glow, new Rectangle((int)(cx - 460), (int)(cy - 280), 920, 560),
            new Color(24, 58, 38) * (0.28f + 0.06f * MathF.Sin(_elapsed * 1.6f)));
        for (int b = 0; b < 3; b++)
        {
            float drift = ((_elapsed * (18f + b * 7f) + b * 430f) % (w + 640f)) - 320f;
            int mw = 740 + b * 140;
            int mh = 220 + b * 45;
            int my = (int)(h * (0.64f + b * 0.09f)) - mh / 2;
            sb.Draw(_ui.Glow, new Rectangle((int)(drift - mw * 0.5f), my, mw, mh),
                new Color(18, 42, 30) * (0.24f + 0.06f * MathF.Sin(_elapsed * 0.9f + b * 1.7f)));
        }

        // 2. Floating animated forest fireflies & golden ember sparks
        for (int i = 0; i < _motes.Length; i++)
        {
            var m = _motes[i];
            float yFrac = 1f - ((m.YFrac + _elapsed * m.SpeedY) % 1f);
            float xFrac = (m.XFrac + MathF.Sin(_elapsed * 0.9f + m.Phase) * 0.025f + _elapsed * m.DriftX + 10f) % 1f;
            float pulse = 0.35f + 0.65f * (0.5f + 0.5f * MathF.Sin(_elapsed * 3.1f + m.Phase));
            float edgeFade = MathF.Sin(yFrac * MathF.PI);
            float alpha = pulse * edgeFade * (m.Warm ? 0.68f : 0.46f);
            Color col = m.Warm ? new Color(246, 196, 98) : new Color(118, 224, 152);
            int size = (int)MathF.Round(m.Size);
            sb.Draw(_ui.Glow, new Rectangle((int)(xFrac * w - size * 0.5f), (int)(yFrac * h - size * 0.5f), size, size), col * alpha);
        }

        sb.Draw(_ui.Vignette, new Rectangle(0, 0, (int)w, (int)h), Color.White);

        // 3. Central carved medallion + orbiting amber diamond sparks
        float ringCenterY = cy - 62f;
        float glowPulse = 0.68f + 0.22f * MathF.Sin(_elapsed * 2.8f);
        sb.Draw(_ui.Glow, new Rectangle((int)(cx - 128), (int)(ringCenterY - 128), 256, 256),
            new Color(228, 162, 66) * (0.34f * glowPulse));

        // Orbiting diamond embers around the medallion (no flat pixel squares)
        const int orbitDots = 8;
        const float orbitRadius = 70f;
        for (int i = 0; i < orbitDots; i++)
        {
            float angle = _elapsed * 1.55f + i * (MathF.PI * 2f / orbitDots);
            float trail = i / (float)orbitDots;
            float dotAlpha = 0.30f + 0.70f * (0.5f + 0.5f * MathF.Sin(_elapsed * 3.2f - i * 0.7f));
            int ox = (int)(cx + MathF.Cos(angle) * orbitRadius);
            int oy = (int)(ringCenterY + MathF.Sin(angle) * orbitRadius);
            int glowSize = i % 2 == 0 ? 28 : 20;
            Color dotCol = Color.Lerp(AmazoniaUiTheme.AmberFillet, AmazoniaUiTheme.AmberBright, trail);
            sb.Draw(_ui.Glow, new Rectangle(ox - glowSize / 2, oy - glowSize / 2, glowSize, glowSize), dotCol * (dotAlpha * 0.52f));
            _ui.DrawStatDiamond(sb, ox, oy, dotCol * dotAlpha);
        }

        // Sculpted medallion socket framing the emblem icon
        const int socketSize = 116;
        var socketRect = new Rectangle((int)(cx - socketSize * 0.5f), (int)(ringCenterY - socketSize * 0.5f), socketSize, socketSize);
        _ui.DrawMedallionSocket(sb, socketRect, "node_chosen");

        int iconSize = 82;
        var iconDest = new Rectangle((int)(cx - iconSize * 0.5f), (int)(ringCenterY - iconSize * 0.5f), iconSize, iconSize);
        if (_iconTex is not null)
        {
            sb.Draw(_iconTex, iconDest, Color.White);
        }
        else
        {
            _ui.DrawIcon(sb, "amber", new Rectangle((int)(cx - 26), (int)(ringCenterY - 26), 52, 52), Color.White);
        }

        // 4. Title + Animated stage subtitle
        string title = _text.Get("ui.game.title");
        var tm = _font.Measure(title, 1.16f);
        var titlePos = new Vector2(cx - tm.X * 0.5f, cy + 32f);
        _font.Draw(sb, title, titlePos + new Vector2(2f, 3f), new Color(4, 8, 6, 225), 1.16f);
        _font.Draw(sb, title, titlePos, AmazoniaUiTheme.AmberBright, 1.16f);

        if (_failed)
        {
            DrawFailure(sb, cx, cy);
            sb.End();
            return;
        }

        int dotCount = ((int)(_elapsed * 2.6f) % 3) + 1;
        string dots = new('.', dotCount);
        string stageLabel = $"{_text.Get(_stageKey)}{dots}";
        var sm = _font.Measure(stageLabel, 0.54f);
        _font.Draw(sb, stageLabel, new Vector2(cx - sm.X * 0.5f + 1f, cy + 87f), new Color(4, 8, 6, 200), 0.54f);
        _font.Draw(sb, stageLabel, new Vector2(cx - sm.X * 0.5f, cy + 86f), AmazoniaUiTheme.TextPrimary, 0.54f);

        // 5. Sculpted progress bar (bar_frame 9-slice + textured fill + soft glow sweep)
        const int barW = 540;
        const int barH = 24;
        var barRect = new Rectangle((int)(cx - barW * 0.5f), (int)(cy + 120f), barW, barH);
        float shimmerPhase = (_elapsed * 0.55f) % 1f;
        _ui.DrawSculptedProgressBar(sb, barRect, _displayProgress, shimmerPhase);

        string pctText = $"{(int)MathF.Round(_displayProgress * 100f)}%";
        var pm = _font.Measure(pctText, 0.48f);
        _font.Draw(sb, pctText, new Vector2(cx - pm.X * 0.5f, barRect.Bottom + 10f), AmazoniaUiTheme.AmberBright, 0.48f);

        // 6. Rotating expedition field-note card on aged parchment
        const int tipW = 680;
        const int tipH = 82;
        var tipRect = new Rectangle((int)(cx - tipW * 0.5f), (int)(h - 118f), tipW, tipH);
        _ui.DrawCarvedPanel(sb, tipRect, warmBorder: true, UiPanelSurface.Parchment);

        string tipHeader = _text.Get("ui.loading.tip_title");
        var thm = _font.Measure(tipHeader, 0.42f);
        _font.Draw(sb, tipHeader, new Vector2(cx - thm.X * 0.5f, tipRect.Y + 12f), _ui.InkHeading, 0.42f);

        string tipBody = TipHints[_tipIndex] is { } tipHint ? _keys.Hint(tipHint) : _text.Get(TipKeys[_tipIndex]);
        var tipLines = AmazoniaUiTheme.WrapText(_font, tipBody, tipW - 64, 0.44f);
        int tipY = tipRect.Y + 34;
        for (int i = 0; i < Math.Min(2, tipLines.Count); i++)
        {
            var lm = _font.Measure(tipLines[i], 0.44f);
            _font.Draw(sb, tipLines[i], new Vector2(cx - lm.X * 0.5f, tipY + i * 19), _ui.InkBody, 0.44f);
        }

        // Smooth fade-out into gameplay
        if (_fadeOut > 0.001f)
            sb.Draw(px, new Rectangle(0, 0, (int)w, (int)h), Color.Black * _fadeOut);

        sb.End();
    }

    /// <summary>The recoverable error state: what happened (it is in the log) and how to go back to the menu.</summary>
    private void DrawFailure(SpriteBatch sb, float cx, float cy)
    {
        const float messageScale = 0.54f;
        const float hintScale = 0.46f;
        var lines = AmazoniaUiTheme.WrapText(_font, _text.Get("ui.loading.failed"), 600, messageScale);
        int cardH = Math.Max(110, lines.Count * 24 + 66);
        var cardRect = new Rectangle((int)(cx - 330f), (int)(cy + 82f), 660, cardH);
        _ui.DrawCarvedPanel(sb, cardRect, warmBorder: true, UiPanelSurface.Bark);

        float y = cardRect.Y + 20f;
        for (int i = 0; i < lines.Count; i++)
        {
            var lm = _font.Measure(lines[i], messageScale);
            _font.Draw(sb, lines[i], new Vector2(cx - lm.X * 0.5f, y), new Color(242, 138, 114), messageScale);
            y += 24f;
        }

        string hint = _keys.Hint(ControlHints.LoadingFailed);
        var hm = _font.Measure(hint, hintScale);
        _font.Draw(sb, hint, new Vector2(cx - hm.X * 0.5f, cardRect.Bottom - 34f), AmazoniaUiTheme.AmberBright, hintScale);
    }
}
