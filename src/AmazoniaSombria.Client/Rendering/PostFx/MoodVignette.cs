using AmazoniaSombria.Client.Rendering.Procedural;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.PostFx;

/// <summary>
/// Screen-space vignette on the <see cref="RenderPass.PostProcess"/> pass (§6.3, D44): the frame falls off to a cold
/// near-black at the corners, so the mata closes in around the player instead of ending at a bright screen edge.
/// </summary>
/// <remarks>
/// <see cref="RenderPipeline"/> resolves the offscreen scene to the backbuffer before the PostProcess pass, which is
/// what lets it work on the final frame without a render target of its own. Independent of the <em>Breu</em> mask (§8.21), which is a gameplay radius centred on
/// the player; this one is a fixed frame treatment and never changes what the player can see of the world geometry.
/// </remarks>
public sealed class MoodVignette : IRenderable, IDisposable
{
    private const int MaskSize = 192;

    /// <summary>Normalised radii (corner = 1.41) where the darkening starts and reaches full strength.</summary>
    private const float InnerRadius = 0.58f;
    private const float OuterRadius = 1.34f;

    /// <summary>Opacity at the corners by day and at deep night; the night sky needs a tighter frame.</summary>
    private const float DayStrength = 0.22f;
    private const float NightStrength = 0.32f;
    public const float MaxDamageStrength = 0.36f;

    private static readonly Color EdgeColour = new(6, 10, 12);
    private static readonly Color DamageEdgeColour = new(150, 18, 22);

    private readonly Texture2D _mask;
    private float _damageIntensity;

    public MoodVignette(GraphicsDevice device)
    {
        _mask = BuildMask(device);
    }

    /// <summary>Normalised [0, 1] strength of the subtle red under-attack vignette.</summary>
    public float DamageIntensity
    {
        get => _damageIntensity;
        set => _damageIntensity = Math.Clamp(value, 0f, 1f);
    }

    public RenderPass Pass => RenderPass.PostProcess;

    public void Draw(RenderContext context)
    {
        float night = context.TimeOfDay?.NightFactor ?? 0f;
        float strength = MathHelper.Lerp(DayStrength, NightStrength, night);
        float damageStrength = _damageIntensity * MaxDamageStrength;
        var viewport = context.Device.Viewport;
        var bounds = new Rectangle(0, 0, viewport.Width, viewport.Height);

        context.SpriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp,
            DepthStencilState.None, RasterizerState.CullNone);
        context.SpriteBatch.Draw(_mask, bounds, EdgeColour * strength);
        if (damageStrength > 0.001f)
            context.SpriteBatch.Draw(_mask, bounds, DamageEdgeColour * damageStrength);
        context.SpriteBatch.End();
    }

    /// <summary>
    /// Radial falloff mask with premultiplied alpha (white premultiplied by the coverage), so the tint colour passed to
    /// <c>SpriteBatch.Draw</c> scales both colour and coverage and the blend becomes a plain lerp toward
    /// <see cref="EdgeColour"/>. Stretching this square mask over the viewport is what makes the vignette elliptical.
    /// </summary>
    private static Texture2D BuildMask(GraphicsDevice device)
    {
        var pixels = new Color[MaskSize * MaskSize];
        for (int y = 0; y < MaskSize; y++)
        for (int x = 0; x < MaskSize; x++)
        {
            float nx = (x + 0.5f) / MaskSize * 2f - 1f;
            float ny = (y + 0.5f) / MaskSize * 2f - 1f;
            float coverage = ProceduralTextures.SmoothStep(InnerRadius, OuterRadius, MathF.Sqrt(nx * nx + ny * ny));
            pixels[y * MaskSize + x] = new Color(coverage, coverage, coverage, coverage);
        }

        var texture = new Texture2D(device, MaskSize, MaskSize, false, SurfaceFormat.Color);
        texture.SetData(pixels);
        return texture;
    }

    public void Dispose() => _mask.Dispose();
}
