using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Water;

/// <summary>
/// Renders realistic optical water surfaces (screen-space refraction, Beer-Lambert depth absorption,
/// subsurface scattering, Schlick Fresnel reflections, shallow caustics, and dynamic Navier-Stokes foam/sediment)
/// driven by <see cref="WaterFluidSimulation"/>. The refraction source is the pipeline's scene copy
/// (<see cref="SceneRenderTarget.CopyForSampling"/>); this renderer owns no frame buffer (R7-12).
/// </summary>
/// <remarks>
/// When <c>water_surface.mgfx</c> is missing or invalid, the water still reads as water: a flat, translucent colour
/// through a <see cref="BasicEffect"/>, without refraction or waves (R7-08).
/// </remarks>
public sealed class WaterRenderer : IDisposable
{
    /// <summary>Amplitude of the vertex swell, in metres.</summary>
    private const float SwellAmplitudeMetres = 0.022f;

    /// <summary>Flat colour and opacity of the fallback water (no shader).</summary>
    private static readonly Vector3 FallbackWaterColour = new(28 / 255f, 66 / 255f, 56 / 255f);
    private const float FallbackWaterAlpha = 0.82f;

    /// <summary>Share of the sun the fallback water colour picks up on top of the ambient light.</summary>
    private const float FallbackSunShare = 0.5f;

    private readonly GraphicsDevice _device;
    private readonly Effect? _surfaceEffect;
    private readonly BasicEffect _fallbackEffect;
    private readonly Texture2D _fallbackPixel;

    public WaterRenderer(GraphicsDevice device, string contentRoot, ILog? log = null)
    {
        _device = device;
        _surfaceEffect = ShaderLoader.TryLoad(device, contentRoot, "water_surface", log);
        _fallbackPixel = new Texture2D(device, 1, 1, false, SurfaceFormat.Color);
        _fallbackPixel.SetData([new Color(FallbackWaterColour.X, FallbackWaterColour.Y, FallbackWaterColour.Z, 1f)]);
        _fallbackEffect = new BasicEffect(device)
        {
            LightingEnabled = false,
            TextureEnabled = false,
            VertexColorEnabled = false,
            FogEnabled = true,
        };
    }

    /// <summary>
    /// When true the water samples the scene drawn so far for refraction (riverbed, submerged rocks, feet).
    /// </summary>
    public bool RefractionEnabled { get; set; } = true;

    /// <summary>True when any water mesh is inside the camera frustum (only then is the refraction copy worth making).</summary>
    public static bool AnyVisible(IReadOnlyList<WaterMeshData> meshes, TopDownCamera cam)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        ArgumentNullException.ThrowIfNull(cam);
        for (int i = 0; i < meshes.Count; i++)
        {
            if (cam.Frustum.Contains(meshes[i].Bounds) != ContainmentType.Disjoint)
                return true;
        }
        return false;
    }

    /// <summary>Draws all frustum-visible water meshes.</summary>
    /// <param name="refraction">Copy of the scene drawn so far, or null to refract a flat colour.</param>
    public void DrawWater(
        IReadOnlyList<WaterMeshData> meshes,
        TopDownCamera cam,
        in LightingState lighting,
        WaterFluidSimulation sim,
        Texture2D? refraction,
        float worldTime,
        float seasonWaterOffset,
        float maxSeasonWaterOffset,
        float rainIntensity)
    {
        if (meshes.Count == 0)
            return;

        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;

        Effect effect;
        if (_surfaceEffect is null)
        {
            effect = ConfigureFallback(cam, lighting, seasonWaterOffset);
        }
        else
        {
            ConfigureSurface(_surfaceEffect, cam, lighting, sim, RefractionEnabled ? refraction : null,
                worldTime, seasonWaterOffset, maxSeasonWaterOffset, rainIntensity);
            effect = _surfaceEffect;
        }

        for (int i = 0; i < meshes.Count; i++)
        {
            var mesh = meshes[i];
            if (cam.Frustum.Contains(mesh.Bounds) == ContainmentType.Disjoint)
                continue;

            _device.SetVertexBuffer(mesh.Vb);
            _device.Indices = mesh.Ib;
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, mesh.PrimitiveCount);
            }
        }
    }

    private void ConfigureSurface(Effect fx, TopDownCamera cam, in LightingState lighting, WaterFluidSimulation sim,
        Texture2D? refraction, float worldTime, float seasonWaterOffset, float maxSeasonWaterOffset, float rainIntensity)
    {
        float flood01 = maxSeasonWaterOffset > 0.01f
            ? Math.Clamp((seasonWaterOffset / maxSeasonWaterOffset) * 0.5f + 0.5f, 0f, 1f)
            : 0.5f;

        fx.Parameters["ViewProj"].SetValue(cam.View * cam.Projection);
        fx.Parameters["WaterAnim"].SetValue(new Vector4(worldTime, seasonWaterOffset, SwellAmplitudeMetres, 0f));
        fx.Parameters["VsCameraPos"].SetValue(new Vector4(cam.Position, 0f));

        fx.Parameters["SimWindow"].SetValue(new Vector4(
            sim.WindowOrigin.X, sim.WindowOrigin.Y, sim.InvWindowSize, sim.HeightTexelSize));
        fx.Parameters["TimeParams"].SetValue(new Vector4(
            worldTime, refraction is not null ? 1f : 0f, flood01, rainIntensity));
        fx.Parameters["CameraPos"].SetValue(new Vector4(cam.Position, 0f));
        fx.Parameters["LightDir"].SetValue(new Vector4(lighting.ShaderLightDirection, lighting.NightFactor));
        fx.Parameters["SunColor"].SetValue(new Vector4(lighting.RawSun, lighting.WaterSunStrength));
        fx.Parameters["AmbientCol"].SetValue(new Vector4(lighting.RawAmbient, lighting.FogEnd));
        fx.Parameters["SkyHorizon"].SetValue(new Vector4(lighting.SkyBottom, 0f));
        fx.Parameters["SkyZenith"].SetValue(new Vector4(lighting.SkyTop, 0f));
        fx.Parameters["FogParams"].SetValue(new Vector4(lighting.FogColor, lighting.FogStart));

        fx.Parameters["SceneRefractionTex"].SetValue(refraction ?? _fallbackPixel);
        fx.Parameters["HeightTex"].SetValue(sim.HeightTexture);
        fx.Parameters["DyeTex"].SetValue(sim.DyeTexture);
        fx.Parameters["MaskTex"].SetValue(sim.MaskTexture);

        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearClamp;
        _device.SamplerStates[2] = SamplerState.LinearClamp;
        _device.SamplerStates[3] = SamplerState.LinearClamp;
    }

    private BasicEffect ConfigureFallback(TopDownCamera cam, in LightingState lighting, float seasonWaterOffset)
    {
        _fallbackEffect.World = Matrix.CreateTranslation(0f, seasonWaterOffset, 0f);
        _fallbackEffect.View = cam.View;
        _fallbackEffect.Projection = cam.Projection;
        _fallbackEffect.DiffuseColor = FallbackWaterColour * (lighting.RawAmbient + lighting.RawSun * FallbackSunShare);
        _fallbackEffect.Alpha = FallbackWaterAlpha;
        _fallbackEffect.FogColor = lighting.FogColor;
        _fallbackEffect.FogStart = lighting.FogStart;
        _fallbackEffect.FogEnd = lighting.FogEnd;
        return _fallbackEffect;
    }

    public void Dispose()
    {
        _surfaceEffect?.Dispose();
        _fallbackEffect.Dispose();
        _fallbackPixel.Dispose();
    }
}
