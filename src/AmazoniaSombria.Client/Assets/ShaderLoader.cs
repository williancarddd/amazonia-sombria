using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Assets;

/// <summary>
/// Loads the compiled MGFX shaders of <c>Content/Shaders</c> (§5: <c>Assets/ShaderLoader</c>). Each shader is catalogued
/// in <c>GDD_ASSETS.json</c> (category <c>shader</c>, V47); this stays the one place that turns a shader name into a file
/// path (§4.4).
/// A missing, corrupt or uncompilable shader never crashes a scene: <see cref="TryLoad"/> logs and returns null, and each
/// renderer keeps a fallback. MonoGame's OpenGL backend compiles the GLSL lazily at the first draw, so every load also
/// draws one probe triangle per pass into a 1x1 target: a shader the driver rejects fails here, inside the guard, and not
/// mid-frame later. <see cref="ValidateAll"/> runs once at boot so a broken build is reported before gameplay (§8.21, RISK-3).
/// Never call any load method during Draw: the probe binds its own render target and states, and although it restores
/// them, a pass in progress (an open SpriteBatch, a bound effect) would be broken. Load from constructors and loading stages.
/// </summary>
public static class ShaderLoader
{
    private const string ShaderFolder = "Shaders";
    private const string ShaderExtension = ".mgfx";

    /// <summary>Every shader the game loads at runtime; each must read and compile on the boot device.</summary>
    public static readonly IReadOnlyList<string> RuntimeShaders =
    [
        "terrain_surface",
        "vegetation_wind",
        "water_surface",
        "water_fluid_splat",
        "water_fluid_advect",
        "water_fluid_curl",
        "water_fluid_vorticity",
        "water_fluid_divergence",
        "water_fluid_pressure",
        "water_fluid_gradsub",
        "water_height_step",
        "skill_vfx_surface",
    ];

    private static readonly VertexPositionTexture[] ProbeTriangle =
    [
        new(new Vector3(-1f, -1f, 0f), Vector2.Zero),
        new(new Vector3(-1f, 1f, 0f), Vector2.UnitY),
        new(new Vector3(1f, -1f, 0f), Vector2.UnitX),
    ];

    /// <summary>Path of a compiled shader by name (no extension).</summary>
    public static string PathFor(string contentRoot, string shaderName) =>
        Path.Combine(contentRoot, ShaderFolder, shaderName + ShaderExtension);

    /// <summary>
    /// The effect, or null (logged) when the file is missing, unreadable, not valid MGFX or does not compile. Never call
    /// during Draw (the compile probe draws into its own target).
    /// </summary>
    public static Effect? TryLoad(GraphicsDevice device, string contentRoot, string shaderName, ILog? log) =>
        TryLoadFile(device, PathFor(contentRoot, shaderName), shaderName, log);

    /// <summary>
    /// Same as <see cref="TryLoad"/> for a shader file given by path (callers handed a path by their owner). Never call
    /// during Draw.
    /// </summary>
    public static Effect? TryLoadFile(GraphicsDevice device, string path, string shaderName, ILog? log)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (!File.Exists(path))
        {
            log?.Warn("Shaders", $"Shader '{shaderName}' not found at '{path}'; its renderer falls back.");
            return null;
        }

        Effect? effect = null;
        try
        {
            // MonoGame 3.8 throws plain Exception for a wrong MGFX signature, version or platform, and
            // InvalidOperationException when the driver rejects the GLSL: every non-fatal error means "fall back".
            effect = new Effect(device, File.ReadAllBytes(path));
            CompileOnDevice(device, effect);
            return effect;
        }
        catch (Exception ex) when (!IsFatal(ex))
        {
            effect?.Dispose();
            log?.Warn("Shaders", $"Shader '{shaderName}' failed to load ({ex.GetType().Name}: {ex.Message}); its renderer falls back.");
            return null;
        }
    }

    /// <summary>
    /// Loads and disposes every runtime shader once, logging each failure as an error. Returns the names that failed,
    /// empty when the build is sound. Never throws for a broken shader: the boot goes on and the renderers fall back.
    /// </summary>
    public static IReadOnlyList<string> ValidateAll(GraphicsDevice device, string contentRoot, ILog? log)
    {
        var failed = new List<string>();
        foreach (string name in RuntimeShaders)
        {
            using var effect = TryLoad(device, contentRoot, name, log);
            if (effect is null)
                failed.Add(name);
        }

        if (failed.Count == 0)
            log?.Info("Shaders", $"Validated {RuntimeShaders.Count} shaders (read and compiled).");
        else
            log?.Error("Shaders", $"Invalid or missing shaders: {string.Join(", ", failed)} (renderers will fall back).");
        return failed;
    }

    /// <summary>
    /// Forces the driver to compile and link every pass now: one probe triangle per pass into a 1x1 target, with the
    /// device's render targets, states, viewport and scissor rectangle restored afterwards (binding a target resets the
    /// viewport and the scissor, so they are restored after the targets).
    /// </summary>
    private static void CompileOnDevice(GraphicsDevice device, Effect effect)
    {
        var previousTargets = device.GetRenderTargets();
        var previousBlend = device.BlendState;
        var previousDepth = device.DepthStencilState;
        var previousRaster = device.RasterizerState;
        var previousViewport = device.Viewport;
        var previousScissor = device.ScissorRectangle;
        var previousTechnique = effect.CurrentTechnique;
        using var target = new RenderTarget2D(device, 1, 1, false, SurfaceFormat.Color, DepthFormat.None);
        try
        {
            device.SetRenderTarget(target);
            device.BlendState = BlendState.Opaque;
            device.DepthStencilState = DepthStencilState.None;
            device.RasterizerState = RasterizerState.CullNone;
            foreach (var technique in effect.Techniques)
            {
                effect.CurrentTechnique = technique;
                foreach (var pass in technique.Passes)
                {
                    pass.Apply();
                    device.DrawUserPrimitives(PrimitiveType.TriangleList, ProbeTriangle, 0, 1);
                }
            }
        }
        finally
        {
            effect.CurrentTechnique = previousTechnique;
            device.SetRenderTargets(previousTargets);
            device.BlendState = previousBlend;
            device.DepthStencilState = previousDepth;
            device.RasterizerState = previousRaster;
            device.Viewport = previousViewport;
            device.ScissorRectangle = previousScissor;
        }
    }

    /// <summary>Errors that are not a broken shader: the process itself is failing, so they still propagate.</summary>
    private static bool IsFatal(Exception ex) =>
        ex is OutOfMemoryException or InsufficientExecutionStackException or AccessViolationException;
}
