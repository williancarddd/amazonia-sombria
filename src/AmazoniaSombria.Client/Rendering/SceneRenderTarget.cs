using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering;

/// <summary>
/// The offscreen colour + Depth24 target the 3D frame is drawn into, owned by <see cref="RenderPipeline"/> (R7-12):
/// the pipeline binds it before the first pass and resolves it to the backbuffer before <see cref="RenderPass.PostProcess"/>,
/// so screen-space post effects always draw on the final frame without depending on registration order. A pass that needs
/// to sample what has been drawn so far (the water refraction) asks for <see cref="CopyForSampling"/>.
/// </summary>
public sealed class SceneRenderTarget : IDisposable
{
    private readonly GraphicsDevice _device;
    private RenderTarget2D? _scene;
    private RenderTarget2D? _copy;
    private int _width;
    private int _height;
    private bool _copiedThisFrame;

    public SceneRenderTarget(GraphicsDevice device) => _device = device;

    /// <summary>When false the frame is drawn straight into the backbuffer and nothing can be sampled back.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>True between <see cref="Begin"/> and <see cref="ResolveToBackbuffer"/> while drawing offscreen.</summary>
    public bool IsCapturing { get; private set; }

    /// <summary>Binds the offscreen target (or the backbuffer when disabled) and clears colour and depth.</summary>
    public void Begin(Color clearColor)
    {
        _copiedThisFrame = false;
        if (!Enabled)
        {
            // Disabled really means no offscreen frame: its two screen-sized targets are released (W8 review N4).
            ReleaseTargets();
            IsCapturing = false;
            _device.SetRenderTarget(null);
            _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, clearColor, 1f, 0);
            return;
        }

        EnsureTargets();
        IsCapturing = true;
        _device.SetRenderTarget(_scene);
        _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, clearColor, 1f, 0);
    }

    /// <summary>
    /// Copies the colour drawn so far into a second texture and rebinds the scene target (PreserveContents keeps colour
    /// and Depth24), so a pass can sample the scene while still depth-testing against it. Null when not capturing.
    /// </summary>
    public Texture2D? CopyForSampling(SpriteBatch spriteBatch)
    {
        if (!IsCapturing || _scene is null || _copy is null)
            return null;
        if (_copiedThisFrame)
            return _copy;

        _device.SetRenderTarget(_copy);
        spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp,
            DepthStencilState.None, RasterizerState.CullNone);
        spriteBatch.Draw(_scene, new Rectangle(0, 0, _width, _height), Color.White);
        spriteBatch.End();
        _device.SetRenderTarget(_scene);
        _copiedThisFrame = true;
        return _copy;
    }

    /// <summary>Draws the offscreen frame onto the backbuffer; afterwards everything draws on the backbuffer.</summary>
    public void ResolveToBackbuffer(SpriteBatch spriteBatch)
    {
        if (!IsCapturing || _scene is null)
            return;

        IsCapturing = false;
        _device.SetRenderTarget(null);
        spriteBatch.Begin(SpriteSortMode.Immediate, BlendState.Opaque, SamplerState.PointClamp,
            DepthStencilState.None, RasterizerState.CullNone);
        spriteBatch.Draw(_scene, new Rectangle(0, 0, _device.Viewport.Width, _device.Viewport.Height), Color.White);
        spriteBatch.End();
    }

    private void EnsureTargets()
    {
        int w = Math.Max(1, _device.PresentationParameters.BackBufferWidth);
        int h = Math.Max(1, _device.PresentationParameters.BackBufferHeight);
        if (_scene is not null && _copy is not null && _width == w && _height == h)
            return;

        _scene?.Dispose();
        _copy?.Dispose();
        _width = w;
        _height = h;
        _scene = new RenderTarget2D(_device, w, h, mipMap: false, SurfaceFormat.Color, DepthFormat.Depth24,
            preferredMultiSampleCount: 0, RenderTargetUsage.PreserveContents);
        _copy = new RenderTarget2D(_device, w, h, mipMap: false, SurfaceFormat.Color, DepthFormat.None,
            preferredMultiSampleCount: 0, RenderTargetUsage.DiscardContents);
    }

    private void ReleaseTargets()
    {
        _scene?.Dispose();
        _copy?.Dispose();
        _scene = null;
        _copy = null;
    }

    public void Dispose() => ReleaseTargets();
}
