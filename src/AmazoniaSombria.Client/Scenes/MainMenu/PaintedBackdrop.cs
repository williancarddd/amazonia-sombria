using System.Text.Json;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.MainMenu;

/// <summary>
/// What the painted front-end backdrops (title screen, prologue) share (R6-09): an <see cref="AssetScope"/> that owns
/// every texture and sprite sheet they load, tolerant loading that falls back to procedural scenery, the exit fade,
/// and the glow/veil colour rules of their additive and alpha passes.
/// </summary>
public sealed class PaintedBackdrop : IDisposable
{
    private readonly AmazoniaUiTheme _ui;
    private readonly ILog _log;
    private readonly string _logCategory;
    private readonly AssetScope _scope;
    private readonly float _fadeOutSeconds;
    private float _fade = -1f;

    public PaintedBackdrop(AmazoniaUiTheme ui, ILog log, string logCategory, float fadeOutSeconds)
    {
        _ui = ui;
        _log = log;
        _logCategory = logCategory;
        _fadeOutSeconds = fadeOutSeconds;
        _scope = new AssetScope($"{logCategory}Backdrop");
    }

    /// <summary>True once <see cref="BeginFadeOut"/> has fully darkened the screen.</summary>
    public bool IsFadeComplete => _fade >= 1f;
    public bool IsFading => _fade >= 0f;

    /// <summary>Exit fade in [0, 1]; 0 before it starts.</summary>
    public float FadeProgress => Math.Clamp(_fade, 0f, 1f);

    public void BeginFadeOut()
    {
        if (_fade < 0f)
            _fade = 0f;
    }

    public void AdvanceFade(float dt)
    {
        if (_fade >= 0f)
            _fade = MathF.Min(1f, _fade + dt / _fadeOutSeconds);
    }

    /// <summary>Runs <paramref name="load"/>; a missing or malformed asset logs once and yields null (procedural fallback).</summary>
    public T? TryLoad<T>(Func<T?> load) where T : class
    {
        try
        {
            return load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or JsonException or KeyNotFoundException)
        {
            _log.Warn(_logCategory, $"{_logCategory} backdrop asset unavailable, using fallback: {ex.Message}");
            return null;
        }
    }

    /// <summary>Premultiplied texture owned (and path-cached) by this backdrop's scope; null if the file is missing.</summary>
    public Texture2D? TryLoadTexture(GraphicsDevice device, string path) =>
        File.Exists(path) ? TryLoad(() => TextureLoader.LoadPremultiplied(device, path, _scope)) : null;

    public T Track<T>(T resource) where T : IDisposable => _scope.Track(resource);

    public static T LoadConfig<T>(string path) where T : class =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path))
        ?? throw new InvalidDataException($"Invalid backdrop config: {path}");

    public void DrawGlow(SpriteBatch sb, Vector2 center, Vector2 size, Color color) =>
        sb.Draw(_ui.Glow, new Rectangle((int)(center.X - size.X * 0.5f), (int)(center.Y - size.Y * 0.5f), (int)size.X, (int)size.Y), color);

    /// <summary>Black exit-fade overlay at <paramref name="alpha"/>; draw last, inside an AlphaBlend batch.</summary>
    public void DrawBlackOverlay(SpriteBatch sb, float w, float h, float alpha)
    {
        if (alpha > 0f)
            sb.Draw(_ui.Pixel, new Rectangle(0, 0, (int)w + 1, (int)h + 1), Color.Black * Math.Clamp(alpha, 0f, 1f));
    }

    /// <summary>
    /// Colour for the additive passes: scales RGB only and keeps alpha opaque. BlendState.Additive multiplies by
    /// source alpha, so scaling the whole colour would apply the intensity twice; the glow texture's alpha still
    /// provides the soft falloff.
    /// </summary>
    public static Color Light(Color color, float intensity)
    {
        float k = Math.Clamp(intensity, 0f, 1f);
        return new Color((int)(color.R * k), (int)(color.G * k), (int)(color.B * k), 255);
    }

    /// <summary>
    /// Premultiplied tint for a translucent veil (mist bands, caption shade) drawn with BlendState.AlphaBlend.
    /// The glow texture is premultiplied, so these passes used to run NonPremultiplied by mistake, which applied the
    /// strength twice to the colour. The approved look was tuned that way: a veil of strength k darkens by k and adds
    /// only k² of its colour. This tint reproduces exactly that with the correct blend state (within one colour level).
    /// </summary>
    public static Color Veil(Color color, float strength)
    {
        float k = Math.Clamp(strength, 0f, 1f);
        float colorWeight = k * k;
        return new Color(
            (int)MathF.Round(color.R * colorWeight),
            (int)MathF.Round(color.G * colorWeight),
            (int)MathF.Round(color.B * colorWeight),
            (int)(color.A * k)); // truncated like the Color * k it replaces, so the darkening is unchanged
    }

    public void Dispose() => _scope.Dispose();
}
