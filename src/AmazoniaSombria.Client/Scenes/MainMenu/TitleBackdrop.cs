using System.Text.Json.Serialization;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.MainMenu;

/// <summary>
/// Animated title backdrop "A última fogueira antes do Breu" (docs/prompts/11_title_screen.md): static parallax
/// layers from the ui_title_backdrop folder plus code-driven life — wind sway, cursor parallax, campfire light,
/// flames and sparks, drifting mist, fireflies, rare jaguar eyeshine in the dark gap, distant lightning and the
/// protagonist's idle sprite. Positions and depths come from title_backdrop.json; without layer art it draws
/// procedural scenery so the effects still run.
/// </summary>
public sealed class TitleBackdrop : IDisposable
{
    private const string AssetId = "ui_title_backdrop";
    private const string ConfigFileName = "title_backdrop.json";
    private const string ProtagonistAssetId = "char_protagonist_base";

    private const float FadeOutSeconds = 0.9f;
    private const float EyesOpenSeconds = 0.35f;
    private const float EyesCloseSeconds = 0.15f;
    private const float LightningSeconds = 1.2f;
    private const float FireBoostLevel = 1.35f;
    private const float EmberLevel = 0.12f;

    private static readonly Color MoonTint = new(128, 138, 156);
    private static readonly Color FireTint = new(255, 186, 120);
    private static readonly Color EyeshineColor = new(205, 236, 120);

    private readonly record struct Firefly(float XFrac, float YFrac, float SpeedX, float SpeedY, float Phase, float Size, bool Warm);

    private struct Spark
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Age;
        public float Life;
    }

    private readonly AmazoniaUiTheme _ui;
    private readonly PaintedBackdrop _kit;
    private readonly Random _rng = new(1976);
    private readonly SpriteSheet? _protagonistSheet;
    private readonly BackdropConfig? _config;
    private readonly Texture2D?[] _layers;
    private readonly bool _hasLayerArt;
    private readonly SpriteAnimator? _protagonist;
    private readonly Spark[] _sparks = new Spark[64];
    private readonly Firefly[] _fireflies = new Firefly[28];

    private float _time;
    private Vector2 _parallax;
    private float _fireLevel = 1f;
    private float _crackle;
    private float _crackleTimer;
    private float _sparkAccumulator;
    private float _eyesTimer;
    private float _eyesAge = -1f;
    private float _eyesWatchSeconds;
    private bool _eyesCrackled;
    private Vector2 _eyesPosition;
    private float _lightningTimer;
    private float _lightningAge = -1f;

    /// <summary>True once <see cref="BeginFadeOut"/> has fully darkened the screen.</summary>
    public bool IsFadeComplete => _kit.IsFadeComplete;
    public bool IsFading => _kit.IsFading;

    public TitleBackdrop(GraphicsDevice device, AmazoniaUiTheme ui, AssetCatalog? assets, ILog log)
    {
        _ui = ui;
        _kit = new PaintedBackdrop(ui, log, "Title", FadeOutSeconds);
        try
        {
            (_config, _layers, _hasLayerArt, _protagonistSheet, _protagonist) = LoadArt(device, assets, log);
        }
        catch
        {
            _kit.Dispose(); // a failure after some layers loaded must not leak them (I-10)
            throw;
        }

        for (int i = 0; i < _fireflies.Length; i++)
        {
            _fireflies[i] = new Firefly(
                (float)_rng.NextDouble(),
                0.30f + (float)_rng.NextDouble() * 0.62f,
                ((float)_rng.NextDouble() - 0.5f) * 0.018f,
                -((float)_rng.NextDouble() * 0.012f + 0.004f),
                (float)(_rng.NextDouble() * Math.PI * 2.0),
                10f + (float)_rng.NextDouble() * 14f,
                _rng.NextDouble() > 0.25);
        }

        _crackleTimer = NextRange(4f, 9f);
        if (_config is not null)
        {
            // First events come sooner than the steady interval so a player lingering on the menu sees them.
            _eyesTimer = 0.5f * NextRange(_config.Eyes.IntervalSeconds);
            _lightningTimer = 0.5f * NextRange(_config.LightningIntervalSeconds);
        }
    }

    private (BackdropConfig? Config, Texture2D?[] Layers, bool HasLayerArt, SpriteSheet? Sheet, SpriteAnimator? Animator)
        LoadArt(GraphicsDevice device, AssetCatalog? assets, ILog log)
    {
        // Files live in the catalog folder entry (I-19): resolved by id, never by a path into Content.
        var config = assets is null ? null : _kit.TryLoad(() => PaintedBackdrop.LoadConfig<BackdropConfig>(assets.ResolveInFolder(AssetId, ConfigFileName)));
        var layers = new Texture2D?[config?.Layers.Count ?? 0];
        for (int i = 0; i < layers.Length; i++)
            layers[i] = _kit.TryLoadTexture(device, assets!.ResolveInFolder(AssetId, config!.Layers[i].File));

        bool hasLayerArt = Array.Exists(layers, t => t is not null);
        if (config is not null && !hasLayerArt)
            log.Info("Title", "Title layer art not found yet; drawing procedural scenery behind the animated backdrop.");

        SpriteSheet? sheet = null;
        SpriteAnimator? animator = null;
        if (config is not null && assets is not null)
        {
            sheet = _kit.TryLoad(() => _kit.Track(SpriteSheetLoader.Load(
                device,
                assets.ResolveProtagonistBody(ProtagonistAssetId, "neutral", action: false))));
            if (sheet is not null)
            {
                animator = new SpriteAnimator(sheet);
                animator.Play(config.Protagonist.Clip);
            }
        }

        return (config, layers, hasLayerArt, sheet, animator);
    }

    /// <summary>Darkens the screen while the fire dies down; the menu acts once <see cref="IsFadeComplete"/>.</summary>
    public void BeginFadeOut() => _kit.BeginFadeOut();

    public void Update(float dt, Vector2 cursorVirtual, bool boostFire, float uiWidth, float uiHeight)
    {
        _time += dt;
        _kit.AdvanceFade(dt);

        _protagonist?.Update(dt);
        if (_config is null)
            return;

        // Cursor parallax: layers drift opposite to the cursor, nearer layers more (depth scales it at draw time).
        var n = new Vector2(
            Math.Clamp((cursorVirtual.X - uiWidth * 0.5f) / (uiWidth * 0.5f), -1f, 1f),
            Math.Clamp((cursorVirtual.Y - uiHeight * 0.5f) / (uiHeight * 0.5f), -1f, 1f));
        var target = -n * new Vector2(_config.ParallaxPx[0], _config.ParallaxPx[1]);
        _parallax += (target - _parallax) * (1f - MathF.Exp(-dt * 2.5f));

        float fireTarget = IsFading ? EmberLevel : boostFire ? FireBoostLevel : 1f;
        _fireLevel += (fireTarget - _fireLevel) * (1f - MathF.Exp(-dt * 3f));
        _crackle = MathF.Max(0f, _crackle - dt * 3f);

        _crackleTimer -= dt;
        if (_crackleTimer <= 0f)
        {
            TriggerCrackle(0.6f);
            _crackleTimer = NextRange(4f, 9f);
        }

        UpdateSparks(dt);
        UpdateEyes(dt);
        UpdateLightning(dt);
    }

    public void Draw(SpriteBatch sb, Matrix uiTransform, float w, float h)
    {
        if (_config is null)
        {
            Begin(sb, BlendState.AlphaBlend, SamplerState.LinearClamp, uiTransform);
            DrawSkyGradient(sb, w, h);
            DrawCanopySilhouettes(sb, w, h);
            End(sb);
            Begin(sb, BlendState.Additive, SamplerState.LinearClamp, uiTransform);
            DrawFireflies(sb, w, h, null);
            End(sb);
            DrawVignette(sb, uiTransform, w, h);
            return;
        }

        var view = new ViewMapping(_config, w, h);
        float fire = FireIntensity();

        // 1. Sky, then the lightning flash (nearer layers drawn after it occlude it, so it reads behind the canopy).
        Begin(sb, BlendState.AlphaBlend, SamplerState.PointClamp, uiTransform);
        if (_hasLayerArt) DrawLayer(sb, view, 0);
        else DrawSkyGradient(sb, w, h);
        End(sb);
        if (LightningIntensity() is var flash and > 0.001f)
        {
            Begin(sb, BlendState.Additive, SamplerState.LinearClamp, uiTransform);
            // Only the sky flashes: stop at the mist line so gaps near the ground (dark undergrowth) stay dark.
            float horizon = MathF.Min(h, ToScreen(view, new Vector2(0f, _config.MistY[0]), 0).Y);
            sb.Draw(_ui.Pixel, new Rectangle(0, 0, (int)w + 1, (int)horizon), Light(new Color(170, 200, 220), 0.55f * flash));
            End(sb);
        }

        // 2. Far canopy, mist at its base, middle forest.
        Begin(sb, BlendState.AlphaBlend, SamplerState.PointClamp, uiTransform);
        if (_hasLayerArt) DrawLayer(sb, view, 1);
        else DrawCanopySilhouettes(sb, w, h);
        End(sb);
        // The glow texture is premultiplied like every UI texture, so its alpha passes use AlphaBlend (R6-09).
        Begin(sb, BlendState.AlphaBlend, SamplerState.LinearClamp, uiTransform);
        DrawMist(sb, view);
        End(sb);
        Begin(sb, BlendState.AlphaBlend, SamplerState.PointClamp, uiTransform);
        if (_hasLayerArt) DrawLayer(sb, view, 2);
        End(sb);

        // 3. Eyeshine inside the dark gap of the middle forest.
        Begin(sb, BlendState.Additive, SamplerState.LinearClamp, uiTransform);
        DrawEyes(sb, view, fire);
        End(sb);

        // 4. Clearing floor, warm light pool, protagonist, flames and sparks, fireflies.
        if (_hasLayerArt)
        {
            Begin(sb, BlendState.AlphaBlend, SamplerState.PointClamp, uiTransform);
            DrawLayer(sb, view, 3);
        }
        else
        {
            Begin(sb, BlendState.AlphaBlend, SamplerState.LinearClamp, uiTransform);
            DrawProceduralGround(sb, view, w, h);
        }
        End(sb);
        Begin(sb, BlendState.Additive, SamplerState.LinearClamp, uiTransform);
        DrawFireLight(sb, view, fire);
        End(sb);
        Begin(sb, BlendState.AlphaBlend, SamplerState.PointClamp, uiTransform);
        DrawProtagonist(sb, view, fire);
        End(sb);
        Begin(sb, BlendState.Additive, SamplerState.LinearClamp, uiTransform);
        DrawFlames(sb, view, fire);
        DrawSparks(sb, view);
        DrawFireflies(sb, w, h, view);
        End(sb);

        // 5. Near framing foliage and the vignette.
        if (_hasLayerArt && _layers.Length > 4)
        {
            Begin(sb, BlendState.AlphaBlend, SamplerState.PointClamp, uiTransform);
            DrawLayer(sb, view, 4);
            End(sb);
        }
        DrawVignette(sb, uiTransform, w, h);
    }

    /// <summary>Black overlay of the exit fade; draw it last, over the menu UI, inside an AlphaBlend batch.</summary>
    public void DrawFadeOverlay(SpriteBatch sb, float w, float h) => _kit.DrawBlackOverlay(sb, w, h, _kit.FadeProgress);

    /// <summary>Releases every layer texture and the protagonist sheet (all owned by the backdrop's scope).</summary>
    public void Dispose() => _kit.Dispose();

    // ---- Simulation of the ambient life -------------------------------------------------------------

    private float FireIntensity()
    {
        float flicker = 0.88f
            + 0.07f * MathF.Sin(_time * 13.1f)
            + 0.05f * MathF.Sin(_time * 23.7f + 1.3f)
            + 0.04f * MathF.Sin(_time * 7.3f + 0.4f);
        return _fireLevel * flicker + _crackle * 0.35f;
    }

    private void TriggerCrackle(float strength)
    {
        _crackle = MathF.Max(_crackle, strength);
        int burst = 6 + (int)(strength * 10f);
        for (int i = 0; i < burst; i++)
            SpawnSpark(fast: true);
    }

    private void UpdateSparks(float dt)
    {
        _sparkAccumulator += dt * 5f * _fireLevel;
        while (_sparkAccumulator >= 1f)
        {
            _sparkAccumulator -= 1f;
            SpawnSpark(fast: false);
        }

        for (int i = 0; i < _sparks.Length; i++)
        {
            ref var s = ref _sparks[i];
            if (s.Age >= s.Life)
                continue;
            s.Age += dt;
            s.Velocity.X += MathF.Sin(_time * 3f + i) * 18f * dt;
            s.Position += s.Velocity * dt;
        }
    }

    private void SpawnSpark(bool fast)
    {
        if (_config is null)
            return;

        for (int i = 0; i < _sparks.Length; i++)
        {
            if (_sparks[i].Age < _sparks[i].Life)
                continue;

            _sparks[i] = new Spark
            {
                Position = new Vector2(_config.Fire.X + NextRange(-18f, 18f) * _config.Fire.Scale, _config.Fire.Y - 10f * _config.Fire.Scale),
                Velocity = new Vector2(NextRange(-12f, 12f), -NextRange(45f, 85f) * (fast ? 1.6f : 1f)) * MathF.Max(1f, _config.Fire.Scale * 0.8f),
                Age = 0f,
                Life = NextRange(0.8f, 1.6f),
            };
            return;
        }
    }

    private void UpdateEyes(float dt)
    {
        if (_eyesAge < 0f)
        {
            _eyesTimer -= dt;
            if (_eyesTimer > 0f || IsFading)
                return;

            var zone = _config!.Eyes;
            _eyesAge = 0f;
            _eyesCrackled = false;
            _eyesWatchSeconds = NextRange(2.0f, 3.5f);
            // Animal height: the lower part of the gap.
            _eyesPosition = new Vector2(zone.X + NextRange(0.2f, 0.8f) * zone.Width, zone.Y + NextRange(0.45f, 0.9f) * zone.Height);
            return;
        }

        _eyesAge += dt;
        float closeStart = EyesOpenSeconds + _eyesWatchSeconds;
        if (_eyesAge >= closeStart && !_eyesCrackled)
        {
            TriggerCrackle(1f); // the fire snaps and the eyes vanish
            _eyesCrackled = true;
        }

        if (_eyesAge >= closeStart + EyesCloseSeconds)
        {
            _eyesAge = -1f;
            _eyesTimer = NextRange(_config!.Eyes.IntervalSeconds);
        }
    }

    private float EyesOpenness()
    {
        if (_eyesAge < 0f)
            return 0f;

        float closeStart = EyesOpenSeconds + _eyesWatchSeconds;
        if (_eyesAge < EyesOpenSeconds)
            return _eyesAge / EyesOpenSeconds;
        if (_eyesAge >= closeStart)
            return 1f - Math.Clamp((_eyesAge - closeStart) / EyesCloseSeconds, 0f, 1f);

        float blinkAt = EyesOpenSeconds + _eyesWatchSeconds * 0.55f;
        return MathF.Abs(_eyesAge - blinkAt) < 0.07f ? 0.1f : 1f;
    }

    private void UpdateLightning(float dt)
    {
        if (_lightningAge >= 0f)
        {
            _lightningAge += dt;
            if (_lightningAge > LightningSeconds)
            {
                _lightningAge = -1f;
                _lightningTimer = NextRange(_config!.LightningIntervalSeconds);
            }
            return;
        }

        _lightningTimer -= dt;
        if (_lightningTimer <= 0f && !IsFading)
            _lightningAge = 0f;
    }

    private float LightningIntensity()
    {
        float a = _lightningAge;
        if (a < 0f) return 0f;
        if (a < 0.06f) return 1f;
        if (a < 0.16f) return MathHelper.Lerp(1f, 0.12f, (a - 0.06f) / 0.10f);
        if (a < 0.24f) return 0.8f;
        return 0.8f * MathF.Exp(-(a - 0.24f) * 5f);
    }

    // ---- Drawing helpers ----------------------------------------------------------------------------

    /// <summary>Maps title canvas pixels (1536x864 art space) to virtual UI space, covering the screen.</summary>
    private readonly struct ViewMapping
    {
        public readonly float Scale;
        public readonly Vector2 Origin;

        public ViewMapping(BackdropConfig config, float w, float h)
        {
            Scale = config.ViewCoverMargin * MathF.Max(w / config.CanvasWidth, h / config.CanvasHeight);
            Origin = new Vector2(w * 0.5f - config.CanvasWidth * Scale * 0.5f, h * 0.5f - config.CanvasHeight * Scale * 0.5f);
        }
    }

    private Vector2 LayerOffset(int layer)
    {
        if (_config is null || layer < 0 || layer >= _config.Layers.Count)
            return Vector2.Zero;

        var l = _config.Layers[layer];
        float sway = l.SwayPx * (MathF.Sin(_time * 0.6f + layer * 1.7f) + 0.35f * MathF.Sin(_time * 1.7f + layer));
        return _parallax * l.Depth + new Vector2(sway, 0f);
    }

    private Vector2 ToScreen(in ViewMapping view, Vector2 canvas, int layer) =>
        view.Origin + (canvas + LayerOffset(layer)) * view.Scale;

    private void DrawLayer(SpriteBatch sb, in ViewMapping view, int index)
    {
        if (index >= _layers.Length || _layers[index] is not { } tex)
            return;

        float texScale = view.Scale * _config!.CanvasWidth / tex.Width;
        sb.Draw(tex, ToScreen(view, Vector2.Zero, index), null, Color.White, 0f, Vector2.Zero, texScale, SpriteEffects.None, 0f);
    }

    private void DrawGlow(SpriteBatch sb, Vector2 center, Vector2 size, Color color) => _kit.DrawGlow(sb, center, size, color);

    private void DrawFireLight(SpriteBatch sb, in ViewMapping view, float fire)
    {
        var c = ToScreen(view, new Vector2(_config!.Fire.X, _config.Fire.Y), _config.Fire.Layer);
        float s = view.Scale * _config.Fire.Scale;
        DrawGlow(sb, c, new Vector2(560f, 300f) * s * (0.85f + 0.15f * fire), Light(new Color(255, 132, 46), 0.30f * fire));
        DrawGlow(sb, c, new Vector2(240f, 120f) * s, Light(new Color(255, 170, 80), 0.25f * fire));
    }

    private void DrawFlames(SpriteBatch sb, in ViewMapping view, float fire)
    {
        var baseC = ToScreen(view, new Vector2(_config!.Fire.X, _config.Fire.Y), _config.Fire.Layer);
        float s = view.Scale * _config.Fire.Scale;
        DrawGlow(sb, baseC, new Vector2(60f, 20f) * s, Light(new Color(255, 90, 30), 0.6f * MathF.Min(fire, 1.4f)));

        // Body of the fire: a wide low glow the tongues rise from.
        DrawGlow(sb, baseC - new Vector2(0f, 12f * s), new Vector2(90f * s, 50f * s * MathF.Min(fire, 1.4f)), Light(new Color(255, 120, 40), 0.45f * fire));

        // Five tongues, each tapering upward through three nested glows (orange -> amber -> pale yellow core).
        for (int k = 0; k < 5; k++)
        {
            float height = (26f + 16f * MathF.Sin(_time * (8f + k) + k * 1.7f)) * fire * s;
            if (height < 2f)
                continue;
            float sway = MathF.Sin(_time * 5f + k * 2.3f) * 3f * s;
            var root = baseC + new Vector2((k - 2) * 9f * s + sway, -4f * s);
            DrawGlow(sb, root - new Vector2(0f, height * 0.45f), new Vector2(26f * s, height), Light(new Color(255, 100, 25), 0.5f));
            DrawGlow(sb, root - new Vector2(0f, height * 0.33f), new Vector2(18f * s, height * 0.7f), Light(new Color(255, 150, 50), 0.55f));
            DrawGlow(sb, root - new Vector2(0f, height * 0.22f), new Vector2(10f * s, height * 0.45f), Light(new Color(255, 226, 150), 0.6f));
        }
    }

    private void DrawSparks(SpriteBatch sb, in ViewMapping view)
    {
        int layer = _config!.Fire.Layer;
        foreach (var spark in _sparks)
        {
            if (spark.Age >= spark.Life)
                continue;
            float life = 1f - spark.Age / spark.Life;
            var p = ToScreen(view, spark.Position, layer);
            int size = Math.Max(1, (int)(2f * view.Scale));
            sb.Draw(_ui.Pixel, new Rectangle((int)p.X, (int)p.Y, size, size), Light(new Color(255, 196, 110), life));
            DrawGlow(sb, p, new Vector2(8f, 8f) * view.Scale, Light(new Color(255, 140, 50), 0.35f * life));
        }
    }

    private void DrawEyes(SpriteBatch sb, in ViewMapping view, float fire)
    {
        float open = EyesOpenness();
        if (open <= 0.01f)
            return;

        // Eyeshine reflects the campfire, so it brightens with the fire.
        float glow = open * (0.6f + 0.4f * Math.Clamp(fire, 0f, 1f));
        float eyeScale = _config!.Eyes.Scale;
        foreach (float side in (ReadOnlySpan<float>)[-5f, 5f])
        {
            var p = ToScreen(view, _eyesPosition + new Vector2(side * eyeScale, 0f), _config.Eyes.Layer);
            float s = view.Scale * eyeScale;
            DrawGlow(sb, p, new Vector2(14f * s, 9f * s * open), Light(EyeshineColor, 0.55f * glow));
            sb.Draw(_ui.Pixel, new Rectangle((int)(p.X - 1.5f * s), (int)(p.Y - s * open), (int)MathF.Max(1f, 3f * s), (int)MathF.Max(1f, 2f * s * open)),
                Light(new Color(245, 255, 200), 0.9f * glow));
        }
    }

    private void DrawProtagonist(SpriteBatch sb, in ViewMapping view, float fire)
    {
        if (_protagonist is null || _protagonistSheet is null || _protagonist.CurrentClipName is null)
            return;

        var cfg = _config!.Protagonist;
        var feet = ToScreen(view, new Vector2(cfg.X, cfg.Y), cfg.Layer);
        float size = cfg.Scale * view.Scale;
        var src = _protagonist.GetCurrentSourceRectangle();
        // Feet anchor at the cell's bottom centre minus ground_offset_px (ADR 0001 §5.2), lit by moonlight warmed by the fire.
        var pos = feet - new Vector2(src.Width * size * 0.5f, (src.Height - _protagonistSheet.GroundOffsetPixels) * size);
        var tint = Color.Lerp(MoonTint, FireTint, Math.Clamp(fire * 0.55f, 0f, 1f));
        sb.Draw(_protagonistSheet.Texture, pos, src, tint, 0f, Vector2.Zero, size, SpriteEffects.None, 0f);
    }

    private void DrawMist(SpriteBatch sb, in ViewMapping view)
    {
        var cfg = _config!;
        float bandWidth = cfg.CanvasWidth * 0.9f;
        for (int i = 0; i < 3; i++)
        {
            float t = i / 2f;
            float y = MathHelper.Lerp(cfg.MistY[0], cfg.MistY[1], t);
            float span = cfg.CanvasWidth + bandWidth;
            float x = ((_time * (9f + i * 5f) + i * 480f) % span + span) % span - bandWidth;
            var center = ToScreen(view, new Vector2(x + bandWidth * 0.5f, y), 1);
            DrawGlow(sb, center, new Vector2(bandWidth, 90f) * view.Scale, PaintedBackdrop.Veil(new Color(150, 182, 176), 0.10f - i * 0.02f));
        }
    }

    private void DrawFireflies(SpriteBatch sb, float w, float h, ViewMapping? view)
    {
        for (int i = 0; i < _fireflies.Length; i++)
        {
            var f = _fireflies[i];
            float fx = ((f.XFrac + _time * f.SpeedX) % 1f + 1f) % 1f * w;
            float fy = ((f.YFrac + _time * f.SpeedY) % 1f + 1f) % 1f * h;
            if (view is { } v)
                (fx, fy) = (fx + LayerOffset(3).X * v.Scale, fy + LayerOffset(3).Y * v.Scale);

            float blink = 0.35f + 0.65f * MathF.Pow(0.5f + 0.5f * MathF.Sin(_time * 2.2f + f.Phase), 2f);
            Color tint = f.Warm ? new Color(248, 212, 118) : new Color(132, 224, 192);
            int s = (int)f.Size;
            sb.Draw(_ui.Glow, new Rectangle((int)fx - s / 2, (int)fy - s / 2, s, s), Light(tint, 0.45f * blink));
            sb.Draw(_ui.Pixel, new Rectangle((int)fx - 1, (int)fy - 1, 2, 2), Light(Color.White, 0.8f * blink));
        }
    }

    private void DrawVignette(SpriteBatch sb, Matrix uiTransform, float w, float h)
    {
        Begin(sb, BlendState.AlphaBlend, SamplerState.LinearClamp, uiTransform);
        sb.Draw(_ui.Vignette, new Rectangle(0, 0, (int)w, (int)h), Color.White);
        End(sb);
    }

    // ---- Procedural fallback scenery (until the layer art exists) -----------------------------------

    private void DrawSkyGradient(SpriteBatch sb, float w, float h)
    {
        const int Bands = 18;
        for (int i = 0; i < Bands; i++)
        {
            float t = i / (float)(Bands - 1);
            Color c = Color.Lerp(new Color(7, 15, 13), new Color(18, 30, 22), t * t);
            sb.Draw(_ui.Pixel, new Rectangle(0, (int)(h * i / Bands), (int)w + 2, (int)(h / Bands) + 2), c);
        }
    }

    private void DrawCanopySilhouettes(SpriteBatch sb, float w, float h)
    {
        var px = _ui.Pixel;
        Color farTree = new(9, 17, 13, 215);
        Color nearTree = new(5, 10, 8, 240);

        int[] farX = [60, 175, 310, (int)w - 340, (int)w - 200, (int)w - 90];
        int[] farW = [42, 28, 34, 32, 46, 36];
        for (int i = 0; i < farX.Length; i++)
            sb.Draw(px, new Rectangle(farX[i], 0, farW[i], (int)h), farTree);

        sb.Draw(px, new Rectangle(0, 0, 74, (int)h), nearTree);
        sb.Draw(px, new Rectangle(74, (int)(h * 0.58f), 42, (int)(h * 0.42f)), nearTree);
        sb.Draw(px, new Rectangle((int)w - 78, 0, 78, (int)h), nearTree);
        sb.Draw(px, new Rectangle((int)w - 118, (int)(h * 0.62f), 40, (int)(h * 0.38f)), nearTree);
        sb.Draw(px, new Rectangle(0, 0, (int)w, 28), nearTree);
        sb.Draw(px, new Rectangle(0, 28, (int)(w * 0.28f), 26), farTree);
        sb.Draw(px, new Rectangle((int)(w * 0.72f), 28, (int)(w * 0.28f), 26), farTree);
    }

    private void DrawProceduralGround(SpriteBatch sb, in ViewMapping view, float w, float h)
    {
        var fire = new Vector2(_config!.Fire.X, _config.Fire.Y);
        var top = ToScreen(view, new Vector2(0f, fire.Y - 120f), _config.Fire.Layer);
        sb.Draw(_ui.Pixel, new Rectangle(0, (int)top.Y, (int)w + 1, (int)(h - top.Y) + 1), new Color(22, 16, 12));

        // Ring of river stones around the campfire.
        for (int i = 0; i < 10; i++)
        {
            float a = i / 10f * MathHelper.TwoPi;
            var stone = ToScreen(view, fire + new Vector2(MathF.Cos(a) * 60f, MathF.Sin(a) * 22f), _config.Fire.Layer);
            DrawGlow(sb, stone, new Vector2(34f, 22f) * view.Scale, new Color(58, 52, 46));
        }
    }

    // ---- Infrastructure -----------------------------------------------------------------------------

    private static void Begin(SpriteBatch sb, BlendState blend, SamplerState sampler, Matrix transform) =>
        sb.Begin(SpriteSortMode.Deferred, blend, sampler, null, null, null, transform);

    private static void End(SpriteBatch sb) => sb.End();

    private static Color Light(Color color, float intensity) => PaintedBackdrop.Light(color, intensity);

    private float NextRange(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

    private float NextRange(float[] range) => range.Length >= 2 ? NextRange(range[0], range[1]) : 30f;

    private sealed record BackdropConfig(
        [property: JsonPropertyName("canvas_width")] int CanvasWidth,
        [property: JsonPropertyName("canvas_height")] int CanvasHeight,
        [property: JsonPropertyName("view_cover_margin")] float ViewCoverMargin,
        [property: JsonPropertyName("parallax_px")] float[] ParallaxPx,
        [property: JsonPropertyName("layers")] List<LayerConfig> Layers,
        [property: JsonPropertyName("fire")] AnchorConfig Fire,
        [property: JsonPropertyName("protagonist")] ProtagonistConfig Protagonist,
        [property: JsonPropertyName("eyes")] EyesConfig Eyes,
        [property: JsonPropertyName("lightning_interval_s")] float[] LightningIntervalSeconds,
        [property: JsonPropertyName("mist_y")] float[] MistY);

    private sealed record LayerConfig(
        [property: JsonPropertyName("file")] string File,
        [property: JsonPropertyName("depth")] float Depth,
        [property: JsonPropertyName("sway_px")] float SwayPx);

    /// <summary>Fire anchor; <c>scale</c> sizes flames and light to the painted stone ring (1 = a 90 px ring).</summary>
    private sealed record AnchorConfig(
        [property: JsonPropertyName("x")] float X,
        [property: JsonPropertyName("y")] float Y,
        [property: JsonPropertyName("layer")] int Layer,
        [property: JsonPropertyName("scale")] float Scale);

    private sealed record ProtagonistConfig(
        [property: JsonPropertyName("x")] float X,
        [property: JsonPropertyName("y")] float Y,
        [property: JsonPropertyName("layer")] int Layer,
        [property: JsonPropertyName("scale")] float Scale,
        [property: JsonPropertyName("clip")] string Clip);

    private sealed record EyesConfig(
        [property: JsonPropertyName("x")] float X,
        [property: JsonPropertyName("y")] float Y,
        [property: JsonPropertyName("width")] float Width,
        [property: JsonPropertyName("height")] float Height,
        [property: JsonPropertyName("layer")] int Layer,
        [property: JsonPropertyName("scale")] float Scale,
        [property: JsonPropertyName("interval_s")] float[] IntervalSeconds);
}
