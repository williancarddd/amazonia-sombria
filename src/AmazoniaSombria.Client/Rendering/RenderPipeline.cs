using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering;

/// <summary>
/// Fixed rendering pass order (I-8, §6.3). There is no sky pass: under the fixed D15 camera no ray of the frustum
/// reaches above the horizon, so the clear colour (the fog colour) is the whole visible sky (R7-09, V40).
/// </summary>
public enum RenderPass
{
    OpaqueStatic = 2,
    GroundDecals = 3,
    SpritesCutout = 4,
    Water = 5,
    TransparentSorted = 6,
    CustomEffects = 7,
    Additive = 8,
    PostProcess = 9,
    Ui = 10,
}

public sealed class RenderContext
{
    public required GraphicsDevice Device { get; init; }
    public required SpriteBatch SpriteBatch { get; init; }
    public required DisplayService Display { get; init; }
    public TopDownCamera? Camera { get; set; }
    public TimeOfDay? TimeOfDay { get; set; }
    public float InterpolationAlpha { get; set; }

    /// <summary>This frame's lighting, computed once from <see cref="TimeOfDay"/> by the scene (§8.21).</summary>
    public LightingState Lighting { get; set; }

    /// <summary>Colour the scene target is cleared to (the fog colour: the only "sky" the fixed camera sees).</summary>
    public Color ClearColor { get; set; } = Color.Black;

    /// <summary>The offscreen frame of the pipeline running this context, for passes that sample the scene.</summary>
    public SceneRenderTarget? SceneTarget { get; set; }
}

public interface IRenderable
{
    RenderPass Pass { get; }
    void Draw(RenderContext context);
}

/// <summary>
/// Single owner of draw ordering (§4.4, §6.3) and of the frame's scene render target (R7-12): it binds the offscreen
/// target before the first pass and resolves it to the backbuffer right before <see cref="RenderPass.PostProcess"/>.
/// Renderers register by pass and never draw each other directly.
/// </summary>
public sealed class RenderPipeline : IDisposable
{
    private readonly Dictionary<RenderPass, List<IRenderable>> _buckets = new();
    private static readonly RenderPass[] OrderedPasses = Enum.GetValues<RenderPass>();
    private SceneRenderTarget? _sceneTarget;

    public RenderPipeline()
    {
        foreach (var pass in OrderedPasses)
            _buckets[pass] = new List<IRenderable>(4);
    }

    /// <summary>When false the world draws straight into the backbuffer (no pass can sample the scene).</summary>
    public bool OffscreenSceneEnabled { get; set; } = true;

    public void Register(IRenderable renderable) => _buckets[renderable.Pass].Add(renderable);

    public void Clear()
    {
        foreach (var list in _buckets.Values)
            list.Clear();
    }

    public void Execute(RenderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _sceneTarget ??= new SceneRenderTarget(context.Device);
        _sceneTarget.Enabled = OffscreenSceneEnabled;
        context.SceneTarget = _sceneTarget;
        _sceneTarget.Begin(context.ClearColor);

        foreach (var pass in OrderedPasses)
        {
            if (pass == RenderPass.PostProcess)
                _sceneTarget.ResolveToBackbuffer(context.SpriteBatch);

            var list = _buckets[pass];
            for (int i = 0; i < list.Count; i++)
                list[i].Draw(context);
        }

        // Nothing registered past the resolve point still leaves the frame on the backbuffer.
        _sceneTarget.ResolveToBackbuffer(context.SpriteBatch);
    }

    public void Dispose()
    {
        _sceneTarget?.Dispose();
        _sceneTarget = null;
    }
}
