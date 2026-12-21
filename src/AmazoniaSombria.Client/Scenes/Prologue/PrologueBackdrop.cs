using System.Text.Json.Serialization;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Scenes.MainMenu;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Prologue;

/// <summary>
/// Animated backdrop of "Prólogo - A Boca da Noite" (docs/prompts/12_prologue.md): one illustration per narrative card
/// with a slow camera push, crossfades, flickering window light, Bruma-Fria mist, fireflies and per-card ambience —
/// including the Canto do Silêncio, where the forest sound cuts out at once on the second card. Scene data comes from
/// prologue_scenes.json in the ui_prologue_scenes folder; without the illustrations it draws per-scene gradients.
/// </summary>
public sealed class PrologueBackdrop : IDisposable
{
    private const string AssetId = "ui_prologue_scenes";
    private const string ConfigFileName = "prologue_scenes.json";
    private const float AmbienceFadeInSeconds = 1.5f;
    private const float FadeInSeconds = 1.2f;
    private const float FadeOutSeconds = 0.9f;
    private const float VoiceFadeSeconds = 0.12f; // fast: the code shapes every envelope, including the silence cut

    private readonly AmazoniaUiTheme _ui;
    private readonly PaintedBackdrop _kit;
    private readonly AudioService _audio;
    private readonly PrologueConfig? _config;
    private readonly Texture2D?[] _images;
    private readonly Dictionary<string, LoopVoice> _voices = new(StringComparer.Ordinal);
    private readonly Random _rng = new(2009);
    private readonly Vector4[] _fireflies = new Vector4[24]; // x, y (canvas), phase, speed

    private int _scene = -1;
    private int _previousScene = -1;
    private float _sceneTime;
    private float _time;

    public bool IsFadeComplete => _kit.IsFadeComplete;
    public bool IsFading => _kit.IsFading;

    public PrologueBackdrop(GraphicsDevice device, AmazoniaUiTheme ui, AudioService audio, AssetCatalog? assets, ILog log)
    {
        _ui = ui;
        _audio = audio;
        _kit = new PaintedBackdrop(ui, log, "Prologue", FadeOutSeconds);
        try
        {
            // Files live in the catalog folder entry (I-19): resolved by id, never by a path into Content.
            _config = assets is null ? null : _kit.TryLoad(() => PaintedBackdrop.LoadConfig<PrologueConfig>(assets.ResolveInFolder(AssetId, ConfigFileName)));
            _images = new Texture2D?[_config?.Scenes.Count ?? 0];
            for (int i = 0; i < _images.Length; i++)
                _images[i] = _kit.TryLoadTexture(device, assets!.ResolveInFolder(AssetId, _config!.Scenes[i].File));
            if (_config is not null && Array.TrueForAll(_images, t => t is null))
                log.Info("Prologue", "Prologue illustrations not found yet; drawing per-scene gradients.");

            foreach (var scene in _config?.Scenes ?? [])
            {
                foreach (var amb in scene.Ambience)
                {
                    if (!_voices.ContainsKey(amb.Cue) && audio.CreateLoop(amb.Cue, VoiceFadeSeconds) is { } voice)
                        _voices[amb.Cue] = voice;
                }
            }
        }
        catch
        {
            Dispose(); // a failure after some images or voices loaded must not leak them (I-10)
            throw;
        }

        for (int i = 0; i < _fireflies.Length; i++)
            _fireflies[i] = new Vector4((float)_rng.NextDouble(), 0.35f + 0.5f * (float)_rng.NextDouble(), (float)(_rng.NextDouble() * Math.PI * 2), 0.5f + (float)_rng.NextDouble());
    }

    /// <summary>Switches to narrative card <paramref name="index"/> (crossfade, new camera move, new ambience).</summary>
    public void SetScene(int index)
    {
        if (_config is null || index == _scene)
            return;
        _previousScene = _scene;
        _scene = Math.Clamp(index, 0, _config.Scenes.Count - 1);
        _sceneTime = 0f;
    }

    public void BeginFadeOut() => _kit.BeginFadeOut();

    public void Update(float dt)
    {
        _time += dt;
        _sceneTime += dt;
        _kit.AdvanceFade(dt);
        UpdateAmbience();
    }

    public void Draw(SpriteBatch sb, Matrix uiTransform, float w, float h)
    {
        if (_config is null || _scene < 0)
            return;

        float crossfade = _previousScene >= 0 ? Math.Clamp(_sceneTime / _config.CrossfadeSeconds, 0f, 1f) : 1f;

        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, uiTransform);
        if (crossfade < 1f)
            DrawSceneImage(sb, _previousScene, _sceneTime + _config.Scenes[_previousScene].DurationSeconds, w, h, 1f);
        DrawSceneImage(sb, _scene, _sceneTime, w, h, crossfade);
        sb.End();

        var scene = _config.Scenes[_scene];
        var view = View(scene, _sceneTime, w, h);

        // Warm window / doorway light flickering like an oil lamp.
        sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, null, null, null, uiTransform);
        foreach (var light in scene.Lights)
        {
            float flicker = 1f - light.Flicker * (0.5f + 0.25f * MathF.Sin(_time * 9.3f) + 0.25f * MathF.Sin(_time * 21.7f + 1.1f));
            var c = view.ToScreen(new Vector2(light.X, light.Y));
            float r = light.Radius * view.Scale;
            DrawGlow(sb, c, new Vector2(r * 2f, r * 1.6f), Light(light.Color, light.Intensity * flicker * crossfade));
        }
        DrawFireflies(sb, scene, view, crossfade);
        sb.End();

        // Bruma-Fria: slow, low mist bands. The glow texture is premultiplied, so the veils use AlphaBlend (R6-09).
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, uiTransform);
        DrawMist(sb, scene, view, crossfade);
        DrawCaptionShade(sb, w, h);
        sb.End();
    }

    /// <summary>Opening fade from black and closing fade to black; draw last, over the caption.</summary>
    public void DrawFadeOverlay(SpriteBatch sb, float w, float h)
    {
        float fadeIn = 1f - Math.Clamp(_time / FadeInSeconds, 0f, 1f);
        _kit.DrawBlackOverlay(sb, w, h, MathF.Max(fadeIn, _kit.FadeProgress));
    }

    public void Dispose()
    {
        foreach (var voice in _voices.Values)
            _audio.ReleaseLoop(voice);
        _voices.Clear();
        _kit.Dispose();
    }

    // ---- Ambience -----------------------------------------------------------------------------------

    private void UpdateAmbience()
    {
        if (_config is null || _scene < 0)
            return;

        foreach (var voice in _voices.Values)
            voice.Target = 0f;

        var scene = _config.Scenes[_scene];
        float master = 1f - _kit.FadeProgress;

        // Previous card fades out over the crossfade, unless this card opens with the silence cut.
        if (_previousScene >= 0 && !scene.SilenceCut && _sceneTime < _config.CrossfadeSeconds)
        {
            float k = 1f - _sceneTime / _config.CrossfadeSeconds;
            foreach (var amb in _config.Scenes[_previousScene].Ambience)
                Raise(amb.Cue, amb.Volume * k * master);
        }

        float rise = Math.Clamp((_sceneTime - scene.AmbienceDelaySeconds) / AmbienceFadeInSeconds, 0f, 1f);
        foreach (var amb in scene.Ambience)
            Raise(amb.Cue, amb.Volume * rise * master);
    }

    private void Raise(string cue, float volume)
    {
        if (_voices.TryGetValue(cue, out var voice))
            voice.Target = MathF.Max(voice.Target, volume);
    }

    // ---- Drawing ------------------------------------------------------------------------------------

    private readonly struct ViewMapping(Vector2 origin, float scale)
    {
        public readonly float Scale = scale;
        public Vector2 ToScreen(Vector2 canvas) => origin + canvas * Scale;
    }

    /// <summary>Slow camera push (Ken Burns): cover-scaled canvas, zoom and pan eased over the card's duration.</summary>
    private ViewMapping View(SceneConfig scene, float t, float w, float h)
    {
        float u = Math.Clamp(t / MathF.Max(0.1f, scene.DurationSeconds), 0f, 1f);
        u = u * u * (3f - 2f * u);
        float zoom = MathHelper.Lerp(scene.Zoom[0], scene.Zoom[1], u);
        var pan = Vector2.Lerp(new Vector2(scene.Pan[0][0], scene.Pan[0][1]), new Vector2(scene.Pan[1][0], scene.Pan[1][1]), u);

        float cw = _config!.CanvasWidth, ch = _config.CanvasHeight;
        float scale = MathF.Max(1f, zoom) * MathF.Max(w / cw, h / ch);
        // Keep the camera inside the illustration: a pan never reveals the canvas edge.
        float halfW = w * 0.5f / scale, halfH = h * 0.5f / scale;
        var center = new Vector2(
            Math.Clamp(cw * (0.5f + pan.X), halfW, cw - halfW),
            Math.Clamp(ch * (0.5f + pan.Y), halfH, ch - halfH));
        return new ViewMapping(new Vector2(w * 0.5f, h * 0.5f) - center * scale, scale);
    }

    private void DrawSceneImage(SpriteBatch sb, int index, float t, float w, float h, float alpha)
    {
        var scene = _config!.Scenes[index];
        if (_images[index] is { } tex)
        {
            var view = View(scene, t, w, h);
            float texScale = view.Scale * _config.CanvasWidth / tex.Width;
            sb.Draw(tex, view.ToScreen(Vector2.Zero), null, Color.White * alpha, 0f, Vector2.Zero, texScale, SpriteEffects.None, 0f);
            return;
        }

        // Fallback: vertical gradient in the scene's mood colors.
        var top = new Color(scene.Fallback[0][0], scene.Fallback[0][1], scene.Fallback[0][2]);
        var bottom = new Color(scene.Fallback[1][0], scene.Fallback[1][1], scene.Fallback[1][2]);
        const int Bands = 24;
        for (int i = 0; i < Bands; i++)
        {
            var c = Color.Lerp(top, bottom, i / (float)(Bands - 1));
            sb.Draw(_ui.Pixel, new Rectangle(0, (int)(h * i / Bands), (int)w + 1, (int)(h / Bands) + 2), c * alpha);
        }
    }

    private void DrawMist(SpriteBatch sb, SceneConfig scene, ViewMapping view, float alpha)
    {
        if (scene.Mist.Intensity <= 0f)
            return;

        float cw = _config!.CanvasWidth;
        float band = cw * 0.8f;
        for (int i = 0; i < 4; i++)
        {
            float y = MathHelper.Lerp(scene.Mist.Y[0], scene.Mist.Y[1], i / 3f);
            float span = cw + band;
            // Creeps in from the right, like the mist seeping under the door.
            float x = span - ((_time * scene.Mist.Speed * (1f + i * 0.35f) + i * 420f) % span) - band * 0.5f;
            var c = view.ToScreen(new Vector2(x, y));
            DrawGlow(sb, c, new Vector2(band, 110f) * view.Scale,
                PaintedBackdrop.Veil(new Color(150, 182, 176), scene.Mist.Intensity * (1f - i * 0.15f) * alpha));
        }
    }

    private void DrawFireflies(SpriteBatch sb, SceneConfig scene, ViewMapping view, float alpha)
    {
        int count = Math.Min(scene.Fireflies, _fireflies.Length);
        for (int i = 0; i < count; i++)
        {
            var f = _fireflies[i];
            var canvas = new Vector2(
                (f.X * _config!.CanvasWidth + MathF.Sin(_time * 0.3f * f.W + f.Z) * 60f + _config.CanvasWidth) % _config.CanvasWidth,
                f.Y * _config.CanvasHeight + MathF.Sin(_time * 0.5f * f.W + f.Z * 2f) * 25f);
            var p = view.ToScreen(canvas);
            float blink = MathF.Pow(0.5f + 0.5f * MathF.Sin(_time * 2.1f * f.W + f.Z), 3f);
            DrawGlow(sb, p, new Vector2(14f, 14f), Light(new Color(236, 220, 120), 0.5f * blink * alpha));
            sb.Draw(_ui.Pixel, new Rectangle((int)p.X - 1, (int)p.Y - 1, 2, 2), Light(new Color(255, 250, 200), 0.9f * blink * alpha));
        }
    }

    /// <summary>Dark gradient over the lower third so the narration reads over any illustration.</summary>
    private void DrawCaptionShade(SpriteBatch sb, float w, float h)
    {
        const int Bands = 20;
        float top = h * 0.56f;
        float bandH = (h - top) / Bands;
        for (int i = 0; i < Bands; i++)
        {
            // Bands must not overlap: overlapping translucent rows would print darker lines.
            int y0 = (int)(top + i * bandH);
            int y1 = i == Bands - 1 ? (int)h + 1 : (int)(top + (i + 1) * bandH);
            float a = 0.78f * MathF.Pow((i + 1) / (float)Bands, 0.8f);
            sb.Draw(_ui.Pixel, new Rectangle(0, y0, (int)w + 1, y1 - y0), PaintedBackdrop.Veil(new Color(3, 6, 5), a));
        }
    }

    private void DrawGlow(SpriteBatch sb, Vector2 center, Vector2 size, Color color) => _kit.DrawGlow(sb, center, size, color);

    private static Color Light(Color color, float intensity) => PaintedBackdrop.Light(color, intensity);

    private static Color Light(int[] rgb, float intensity) => Light(new Color(rgb[0], rgb[1], rgb[2]), intensity);

    // ---- Configuration ------------------------------------------------------------------------------

    private sealed record PrologueConfig(
        [property: JsonPropertyName("canvas_width")] int CanvasWidth,
        [property: JsonPropertyName("canvas_height")] int CanvasHeight,
        [property: JsonPropertyName("crossfade_s")] float CrossfadeSeconds,
        [property: JsonPropertyName("scenes")] List<SceneConfig> Scenes);

    private sealed record SceneConfig(
        [property: JsonPropertyName("file")] string File,
        [property: JsonPropertyName("duration_s")] float DurationSeconds,
        [property: JsonPropertyName("zoom")] float[] Zoom,
        [property: JsonPropertyName("pan")] float[][] Pan,
        [property: JsonPropertyName("fallback")] int[][] Fallback,
        [property: JsonPropertyName("lights")] List<LightConfig> Lights,
        [property: JsonPropertyName("mist")] MistConfig Mist,
        [property: JsonPropertyName("fireflies")] int Fireflies,
        [property: JsonPropertyName("ambience")] List<AmbienceConfig> Ambience,
        [property: JsonPropertyName("silence_cut")] bool SilenceCut,
        [property: JsonPropertyName("ambience_delay_s")] float AmbienceDelaySeconds);

    private sealed record LightConfig(
        [property: JsonPropertyName("x")] float X,
        [property: JsonPropertyName("y")] float Y,
        [property: JsonPropertyName("radius")] float Radius,
        [property: JsonPropertyName("color")] int[] Color,
        [property: JsonPropertyName("intensity")] float Intensity,
        [property: JsonPropertyName("flicker")] float Flicker);

    private sealed record MistConfig(
        [property: JsonPropertyName("intensity")] float Intensity,
        [property: JsonPropertyName("y")] float[] Y,
        [property: JsonPropertyName("speed")] float Speed);

    private sealed record AmbienceConfig(
        [property: JsonPropertyName("cue")] string Cue,
        [property: JsonPropertyName("volume")] float Volume);
}
