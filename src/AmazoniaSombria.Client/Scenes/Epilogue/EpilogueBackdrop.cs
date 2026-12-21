using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Scenes.MainMenu;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Epilogue;

/// <summary>
/// Backdrop of the epilogue's three cards (catalog id <c>ui_epilogue_scenes</c>): one painted illustration per card,
/// cover-fitted with a very slow camera push and crossfaded between cards, with a few subtle code-driven overlays
/// (drifting mist on card 1, a warm shimmer in the light shaft on card 2, and on card 3 the spark, which the art
/// deliberately leaves unpainted). If a texture is missing the card falls back to simple procedural pictures
/// (gradients, rim, glows) so the scene never breaks.
/// </summary>
public sealed class EpilogueBackdrop : IDisposable
{
    /// <summary>The screen clear colour: the near-black the third card rests on.</summary>
    public static readonly Color Void = new(3, 4, 7);

    /// <summary>Catalog id of the folder entry holding the three illustrations (I-19: resolved by id, never by path).</summary>
    public const string AssetId = "ui_epilogue_scenes";

    /// <summary>The illustration of each card, in order, inside the <see cref="AssetId"/> folder.</summary>
    public static readonly IReadOnlyList<string> CardFiles =
        ["epilogue_1_crater.png", "epilogue_2_sunrise.png", "epilogue_3_fissure.png"];

    /// <summary>Size of the illustrations (the same crop convention as the prologue's).</summary>
    public const float ImageWidth = 1536f;
    public const float ImageHeight = 864f;

    /// <summary>Where the spark appears on card 3, in unit coordinates of the illustration: the dark centre where the cracks converge.</summary>
    public const float SparkImageX = 0.50f;
    public const float SparkImageY = 0.64f;

    /// <summary>Camera push per card: zoom from <see cref="ZoomStart"/> to <see cref="ZoomEnd"/> over <see cref="PushSeconds"/>.</summary>
    public const float ZoomStart = 1.00f;
    public const float ZoomEnd = 1.06f;
    public const float PushSeconds = 14f;

    /// <summary>Crossfade from the previous card's illustration into the next one.</summary>
    public const float CrossfadeSeconds = 1.0f;

    private const int Bands = 72;
    private const int RimColumn = 2;
    private const float HorizonRatio = 0.62f;
    private const float MistFadeSeconds = 12f;
    private const int CaptionedCards = 2;

    private readonly AmazoniaUiTheme _ui;
    private readonly PaintedBackdrop _kit;
    private readonly Texture2D?[] _images;

    private int _card = -1;
    private int _previousCard = -1;
    private float _previousTime;
    private float _lastCardTime;

    public EpilogueBackdrop(GraphicsDevice? device, AmazoniaUiTheme ui, AssetCatalog? assets, ILog log)
    {
        _ui = ui;
        _kit = new PaintedBackdrop(ui, log, "Epilogue", fadeOutSeconds: 1f);
        _images = new Texture2D?[CardFiles.Count];
        if (device is null || assets is null)
            return;

        try
        {
            for (int i = 0; i < _images.Length; i++)
                _images[i] = _kit.TryLoadTexture(device, assets.ResolveInFolder(AssetId, CardFiles[i]));
        }
        catch
        {
            Dispose(); // a failure after some textures loaded must not leak them (I-10)
            throw;
        }

        if (Array.Exists(_images, t => t is null))
            log.Warn("Epilogue", "Epilogue illustrations missing; the affected cards draw procedural fallbacks.");
    }

    /// <summary>True when card <paramref name="card"/> has its painted illustration (otherwise it draws the fallback).</summary>
    public bool HasImage(int card) => (uint)card < (uint)_images.Length && _images[card] is not null;

    public void Dispose() => _kit.Dispose();

    public void Draw(SpriteBatch sb, Matrix uiTransform, int card, float cardTime, float spark, float w, float h)
    {
        if (card != _card)
        {
            if (_card >= 0)
            {
                _previousCard = _card;
                _previousTime = _lastCardTime;
            }
            _card = card;
        }
        _lastCardTime = cardTime;

        float cross = _previousCard >= 0 ? Math.Clamp(cardTime / CrossfadeSeconds, 0f, 1f) : 1f;
        if (cross < 1f && HasImage(_previousCard) && HasImage(card))
            DrawIllustration(sb, uiTransform, _previousCard, _previousTime, 0f, 1f, w, h);

        if (HasImage(card))
            DrawIllustration(sb, uiTransform, card, cardTime, spark, cross, w, h);
        else
            DrawFallback(sb, uiTransform, card, cardTime, spark, w, h);

        if (card < CaptionedCards)
            DrawCaptionShade(sb, uiTransform, w, h);
    }

    // ── Painted cards ──

    private readonly struct View(Vector2 origin, float scale)
    {
        public readonly float Scale = scale;

        /// <summary>Screen position of a point given in unit coordinates of the illustration.</summary>
        public Vector2 ToScreen(float u, float v) => origin + new Vector2(u * ImageWidth, v * ImageHeight) * Scale;
    }

    /// <summary>Cover-fit of the illustration to the UI rectangle with the slow push, centred.</summary>
    private static View ViewAt(float t, float w, float h)
    {
        float u = Math.Clamp(t / PushSeconds, 0f, 1f);
        u = u * u * (3f - 2f * u);
        float scale = MathHelper.Lerp(ZoomStart, ZoomEnd, u) * MathF.Max(w / ImageWidth, h / ImageHeight);
        return new View(new Vector2((w - ImageWidth * scale) * 0.5f, (h - ImageHeight * scale) * 0.5f), scale);
    }

    private void DrawIllustration(SpriteBatch sb, Matrix transform, int card, float t, float spark, float alpha, float w, float h)
    {
        var view = ViewAt(t, w, h);
        var tex = _images[card]!;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
        sb.Draw(tex, view.ToScreen(0f, 0f), null, Color.White * alpha, 0f, Vector2.Zero, view.Scale * ImageWidth / tex.Width, SpriteEffects.None, 0f);
        sb.End();

        if (alpha < 1f)
            return;

        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, transform);
        switch (card)
        {
            case 0:
                DrawDriftingMist(sb, view, t);
                break;
            case 1:
                DrawShaftShimmer(sb, view, t);
                break;
            default:
                if (spark > 0f)
                    DrawSparkGlow(sb, view.ToScreen(SparkImageX, SparkImageY), spark);
                break;
        }
        sb.End();

        if (card >= 2 && spark > 0f)
        {
            var at = view.ToScreen(SparkImageX, SparkImageY);
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
            sb.Draw(_ui.Pixel, new Rectangle((int)at.X - 2, (int)at.Y - 2, 4, 4), new Color(238, 246, 255) * spark);
            sb.End();
        }
    }

    /// <summary>Thin pale wisps crossing the crater and thinning out over the card (no flame, no light: only the Bruma-Fria leaving).</summary>
    private void DrawDriftingMist(SpriteBatch sb, View view, float t)
    {
        float strength = 1f - 0.85f * Smooth(t / MistFadeSeconds);
        for (int i = 0; i < 4; i++)
        {
            float u = 0.5f + 0.28f * MathF.Sin(t * 0.11f + i * 1.9f) + (i - 1.5f) * 0.08f;
            float v = 0.36f + 0.09f * i;
            var size = new Vector2(ImageWidth * 0.55f, ImageHeight * 0.075f) * view.Scale;
            DrawGlow(sb, view.ToScreen(u, v), size, PaintedBackdrop.Light(new Color(150, 172, 190), 0.16f * strength * (1f - i * 0.12f)));
        }
    }

    /// <summary>A faint, slow warm pulse in the light shaft falling from the canopy (the painted light itself is in the art).</summary>
    private void DrawShaftShimmer(SpriteBatch sb, View view, float t)
    {
        float pulse = 0.55f + 0.45f * MathF.Sin(t * 0.9f);
        DrawGlow(sb, view.ToScreen(0.72f, 0.2f), new Vector2(ImageWidth * 0.42f, ImageHeight * 0.5f) * view.Scale,
            PaintedBackdrop.Light(new Color(255, 190, 110), 0.07f + 0.07f * pulse));
    }

    private void DrawSparkGlow(SpriteBatch sb, Vector2 at, float intensity)
    {
        DrawGlow(sb, at, new Vector2(200, 200), PaintedBackdrop.Light(new Color(130, 160, 190), 0.6f * intensity));
        DrawGlow(sb, at, new Vector2(64, 64), PaintedBackdrop.Light(new Color(214, 230, 244), intensity));
    }

    /// <summary>Soft dark veil over the lower part so the narration reads over any illustration (the art keeps it calm already).</summary>
    private void DrawCaptionShade(SpriteBatch sb, Matrix transform, float w, float h)
    {
        const int ShadeBands = 16;
        float top = h * 0.62f;
        float bandH = (h - top) / ShadeBands;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
        for (int i = 0; i < ShadeBands; i++)
        {
            int y0 = (int)(top + i * bandH);
            int y1 = i == ShadeBands - 1 ? (int)h + 1 : (int)(top + (i + 1) * bandH);
            float a = 0.8f * MathF.Pow((i + 1) / (float)ShadeBands, 0.8f);
            sb.Draw(_ui.Pixel, new Rectangle(0, y0, (int)w + 1, y1 - y0), PaintedBackdrop.Veil(new Color(3, 5, 8), a));
        }
        sb.End();
    }

    // ── Procedural fallback (a card whose illustration is missing) ──

    private void DrawFallback(SpriteBatch sb, Matrix uiTransform, int card, float cardTime, float spark, float w, float h)
    {
        switch (card)
        {
            case 0:
                DrawColdDawn(sb, uiTransform, cardTime, w, h);
                break;
            case 1:
                DrawSunrise(sb, uiTransform, cardTime, w, h);
                break;
            default:
                DrawSpark(sb, uiTransform, spark, w, h);
                break;
        }
    }

    // ── Card 1: the dark lifts, the mist thins ──

    private void DrawColdDawn(SpriteBatch sb, Matrix transform, float t, float w, float h)
    {
        float lift = Smooth(t / 8f); // 0 = still dark, 1 = grey light
        var top = Color.Lerp(new Color(4, 7, 12), new Color(22, 32, 46), lift);
        var horizon = Color.Lerp(new Color(18, 28, 40), new Color(112, 132, 148), lift);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
        DrawGradient(sb, 0, (int)(h * HorizonRatio), w, top, horizon);
        DrawRim(sb, w, h, Color.Lerp(new Color(2, 4, 7), new Color(18, 24, 30), lift), warm: 0f);
        sb.End();

        // Bruma-Fria: wide soft bands drifting slowly and fading as the card goes on.
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, transform);
        float mistStrength = 1f - 0.8f * Smooth(t / 9f);
        for (int i = 0; i < 5; i++)
        {
            float drift = MathF.Sin(t * 0.18f + i * 1.7f) * w * 0.06f;
            float y = h * (0.40f + 0.1f * i);
            var size = new Vector2(w * (1.25f + 0.1f * (i % 2)), h * 0.24f);
            var center = new Vector2(w * 0.5f + drift + (i - 2) * w * 0.05f, y);
            sb.Draw(_ui.Glow, new Rectangle((int)(center.X - size.X * 0.5f), (int)(center.Y - size.Y * 0.5f), (int)size.X, (int)size.Y),
                PaintedBackdrop.Light(new Color(150, 172, 190), 0.3f * mistStrength));
        }
        sb.End();
    }

    // ── Card 2: Kuaracy rises on the rock ──

    private void DrawSunrise(SpriteBatch sb, Matrix transform, float t, float w, float h)
    {
        float rise = Smooth(t / 7f);
        var top = Color.Lerp(new Color(26, 30, 52), new Color(58, 66, 104), rise);
        var horizon = Color.Lerp(new Color(120, 76, 70), new Color(246, 168, 96), rise);

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
        DrawGradient(sb, 0, (int)(h * HorizonRatio), w, top, horizon);
        sb.End();

        // The sun: a warm disc of glow climbing from behind the rim, plus a wide halo.
        var sun = new Vector2(w * 0.68f, h * (HorizonRatio + 0.05f - 0.13f * rise));
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, transform);
        DrawGlow(sb, sun, new Vector2(w * 0.95f, h * 0.9f), PaintedBackdrop.Light(new Color(255, 170, 96), 0.55f * rise + 0.1f));
        DrawGlow(sb, sun, new Vector2(w * 0.34f, h * 0.5f), PaintedBackdrop.Light(new Color(255, 214, 150), 0.7f * rise + 0.15f));
        DrawGlow(sb, sun, new Vector2(w * 0.1f, h * 0.18f), PaintedBackdrop.Light(new Color(255, 244, 214), 0.5f + 0.5f * rise));
        sb.End();

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
        DrawRim(sb, w, h, new Color(20, 14, 16), warm: rise);
        DrawRock(sb, w, h, rise);
        sb.End();

        // Warm light spilling off the rock's sunlit flank.
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, transform);
        DrawGlow(sb, new Vector2(w * 0.28f + w * 0.058f, h * HorizonRatio - h * 0.06f), new Vector2(w * 0.1f, h * 0.2f), PaintedBackdrop.Light(new Color(255, 160, 90), 0.4f * rise));
        sb.End();
    }

    // ── Card 3: a single spark ──

    private void DrawSpark(SpriteBatch sb, Matrix transform, float intensity, float w, float h)
    {
        if (intensity <= 0f)
            return;

        var at = new Vector2(w * 0.5f, h * 0.60f);
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, transform);
        DrawGlow(sb, at, new Vector2(200, 200), PaintedBackdrop.Light(new Color(130, 160, 190), 0.6f * intensity));
        DrawGlow(sb, at, new Vector2(64, 64), PaintedBackdrop.Light(new Color(214, 230, 244), intensity));
        sb.End();

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, transform);
        sb.Draw(_ui.Pixel, new Rectangle((int)at.X - 2, (int)at.Y - 2, 4, 4), new Color(238, 246, 255) * intensity);
        sb.End();
    }

    // ── Shared primitives ──

    private void DrawGradient(SpriteBatch sb, int y0, int y1, float w, Color top, Color bottom)
    {
        int span = Math.Max(1, y1 - y0);
        for (int i = 0; i < Bands; i++)
        {
            int ya = y0 + span * i / Bands;
            int yb = y0 + span * (i + 1) / Bands;
            sb.Draw(_ui.Pixel, new Rectangle(0, ya, (int)w + 1, Math.Max(1, yb - ya + 1)), Color.Lerp(top, bottom, (i + 0.5f) / Bands));
        }
    }

    private void DrawGlow(SpriteBatch sb, Vector2 center, Vector2 size, Color color) =>
        sb.Draw(_ui.Glow, new Rectangle((int)(center.X - size.X * 0.5f), (int)(center.Y - size.Y * 0.5f), (int)size.X, (int)size.Y), color);

    /// <summary>Crater rim: a jagged silhouette from the horizon down, with an optional warm lip where the sun reaches it.</summary>
    private void DrawRim(SpriteBatch sb, float w, float h, Color rock, float warm)
    {
        int horizon = (int)(h * HorizonRatio);
        for (int x = 0; x < (int)w; x += RimColumn)
        {
            int top = horizon - (int)RimHeight(x / w, h);
            int height = (int)h - top;
            sb.Draw(_ui.Pixel, new Rectangle(x, top, RimColumn, height), rock);
            if (warm > 0f)
            {
                float facing = Math.Clamp(0.4f + 0.6f * (x / w), 0f, 1f); // the sun sits right of centre
                sb.Draw(_ui.Pixel, new Rectangle(x, top, RimColumn, 2), new Color(255, 176, 104) * (0.75f * warm * facing));
            }
        }
    }

    private static float RimHeight(float u, float h) =>
        h * (0.035f + 0.03f * MathF.Sin(u * 9.3f + 0.6f) + 0.018f * MathF.Sin(u * 23.1f + 2.2f) + 0.012f * MathF.Sin(u * 57f));

    /// <summary>
    /// The vitrified rock where the Calado left the amulet: a boulder standing on the crater floor against the sky,
    /// dark on its shadow side and catching the first warm light on the flank that faces the sun.
    /// </summary>
    private void DrawRock(SpriteBatch sb, float w, float h, float light)
    {
        const int Rows = 48;
        float cx = w * 0.28f;
        int baseY = (int)(h * HorizonRatio) + 12;
        float halfW = w * 0.07f;
        float height = h * 0.17f;
        for (int row = 0; row < Rows; row++)
        {
            float v = (row + 0.5f) / Rows;       // 0 = top of the boulder, 1 = its foot
            float half = halfW * MathF.Pow(1f - (1f - v) * (1f - v), 0.5f);
            int y = baseY - (int)(height * (1f - row / (float)Rows));
            int rowH = (int)MathF.Ceiling(height / Rows) + 1;
            sb.Draw(_ui.Pixel, new Rectangle((int)(cx - half), y, Math.Max(1, (int)(half * 2f)), rowH), new Color(22, 15, 17));

            // The lit flank: the sun-side edge of every row picks up the warm light, stronger towards the top.
            int lit = Math.Max(2, (int)(half * (0.22f + 0.16f * (1f - v))));
            var warm = Color.Lerp(new Color(40, 24, 22), new Color(224, 134, 78), light * (0.45f + 0.55f * (1f - v)));
            sb.Draw(_ui.Pixel, new Rectangle((int)(cx + half) - lit, y, lit, rowH), warm);
        }
    }

    private static float Smooth(float x)
    {
        x = Math.Clamp(x, 0f, 1f);
        return x * x * (3f - 2f * x);
    }
}
