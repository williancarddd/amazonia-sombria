using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Client.Rendering.Terrain;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Vegetation;

/// <summary>
/// Draws the static 3D scenery built by <see cref="WorldBuilder"/> (trees, rocks, undergrowth, structures)
/// in the <see cref="RenderPass.OpaqueStatic"/> pass (R7-12). Tree trunks and branches stay rigid; only canopy
/// foliage (<c>CutoutParts</c>) bends through <c>vegetation_wind.mgfx</c> (D42) — without it, the crown leans as a
/// whole by matrix with the same <see cref="WindField"/> numbers. Bushes rock with the wind's heading and strength
/// (R7-11). Everything else never moves.
/// </summary>
internal sealed class VegetationRenderer : IDisposable
{
    /// <summary>Alpha reference of cutout foliage (AlphaTestEffect and the wind shader agree).</summary>
    private const int FoliageAlphaReference = 128;

    private static readonly BlendState OpaqueRgbOnly = new()
    {
        ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue,
    };

    private readonly GraphicsDevice _device;
    private readonly BasicEffect _barkEffect;
    private readonly AlphaTestEffect _leafEffect;
    private readonly Effect? _windEffect;
    private readonly EffectParameter? _windWorld, _windViewProj, _windWind, _windSway, _windShape,
                                      _windFogParams, _windDiffuse, _windAmbient, _windSun, _windLightDir,
                                      _windFogColor, _windTexture;

    public VegetationRenderer(GraphicsDevice device, string contentRoot, ILog? log)
    {
        _device = device;
        _barkEffect = new BasicEffect(device)
        {
            VertexColorEnabled = false,
            TextureEnabled = true,
            LightingEnabled = true,
            PreferPerPixelLighting = true,
            FogEnabled = true,
        };
        _barkEffect.DirectionalLight0.Enabled = true;

        _leafEffect = new AlphaTestEffect(device)
        {
            VertexColorEnabled = true,
            FogEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = FoliageAlphaReference,
        };

        // D42: the per-vertex wind shader. Missing file is not fatal — the canopy then leans as a whole.
        _windEffect = ShaderLoader.TryLoad(device, contentRoot, "vegetation_wind", log);
        if (_windEffect is null)
            return;

        _windWorld = _windEffect.Parameters["World"];
        _windViewProj = _windEffect.Parameters["ViewProj"];
        _windWind = _windEffect.Parameters["Wind"];
        _windSway = _windEffect.Parameters["Sway"];
        _windShape = _windEffect.Parameters["Shape"];
        _windFogParams = _windEffect.Parameters["FogParams"];
        _windDiffuse = _windEffect.Parameters["Diffuse"];
        _windAmbient = _windEffect.Parameters["Ambient"];
        _windSun = _windEffect.Parameters["Sun"];
        _windLightDir = _windEffect.Parameters["LightDir"];
        _windFogColor = _windEffect.Parameters["FogColor"];
        _windTexture = _windEffect.Parameters["Texture"];
    }

    public void Draw(TopDownCamera cam, in LightingState lighting, WindField wind, IReadOnlyList<SceneryBatch> batches)
    {
        Cull(cam, lighting, wind, batches);
        bool windShader = _windEffect is not null;

        TerrainRenderer.ApplyBasicLighting(_barkEffect, cam, lighting);
        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.LinearWrap;
        var barkPass = _barkEffect.CurrentTechnique.Passes[0];

        for (int b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];
            var vis = batch.Visible;
            if (vis.Count == 0)
                continue; // Trunks and branches always stay rigid under BasicEffect.
            for (int p = 0; p < batch.Model.OpaqueParts.Count; p++)
            {
                var part = batch.Model.OpaqueParts[p];
                _device.SetVertexBuffer(part.Vb);
                _device.Indices = part.Ib;
                _barkEffect.Texture = part.Texture;
                foreach (var inst in vis)
                {
                    _barkEffect.World = inst.World;
                    _barkEffect.DiffuseColor = inst.BarkTint;
                    barkPass.Apply();
                    _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.PrimitiveCount);
                }
            }
        }

        _leafEffect.View = cam.View;
        _leafEffect.Projection = cam.Projection;
        _leafEffect.FogColor = lighting.FogColor;
        _leafEffect.FogStart = lighting.FogStart;
        _leafEffect.FogEnd = lighting.FogEnd;
        var leafLight = lighting.LeafLight;

        _device.BlendState = OpaqueRgbOnly;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        var leafPass = _leafEffect.CurrentTechnique.Passes[0];

        for (int b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];
            var vis = batch.Visible;
            if (vis.Count == 0 || (windShader && batch.Class.Motion == SceneryMotion.Canopy))
                continue;
            for (int p = 0; p < batch.Model.CutoutParts.Count; p++)
            {
                var part = batch.Model.CutoutParts[p];
                _device.SetVertexBuffer(part.Vb);
                _device.Indices = part.Ib;
                _leafEffect.Texture = part.Texture;
                foreach (var inst in vis)
                {
                    _leafEffect.World = inst.LeafWorld;
                    _leafEffect.DiffuseColor = part.Tintable ? inst.LeafTint * leafLight : leafLight;
                    leafPass.Apply();
                    _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.PrimitiveCount);
                }
            }
        }

        if (windShader) DrawWindParts(cam, lighting, wind, batches);
    }

    /// <summary>
    /// Frustum and distance culling against the wind-grown bounds (R7-07), and the whole-plant motion for bushes and
    /// (without the shader) canopies.
    /// </summary>
    private void Cull(TopDownCamera cam, in LightingState lighting, WindField wind, IReadOnlyList<SceneryBatch> batches)
    {
        var camPos = cam.Position;
        bool windShader = _windEffect is not null;
        var dir = wind.Direction;

        for (int b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];
            var vis = batch.Visible;
            vis.Clear();
            float maxD = MathF.Min(lighting.MaxDrawDistance, batch.Model.MaxDrawDistance);
            float maxDistSq = maxD * maxD;
            var motion = batch.Class.Motion;

            foreach (var inst in batch.Instances)
            {
                if (!inst.Visible) continue;
                var center = (inst.Bounds.Min + inst.Bounds.Max) * 0.5f;
                if (Vector3.DistanceSquared(center, camPos) > maxDistSq) continue;
                if (cam.Frustum.Contains(inst.CullBounds) == ContainmentType.Disjoint) continue;

                Matrix world = inst.World;
                Matrix leafWorld = world;
                var origin = inst.World.Translation;
                if (motion == SceneryMotion.Bush)
                {
                    // The whole bush rocks about its base along the wind heading, as far as the gust allows.
                    float lean = wind.SwayAt(origin, WindField.BushSwaySpeedRadPerS) * WindField.BushLeanRadians;
                    world = Lean(world, new Vector3(origin.X, inst.Bounds.Min.Y, origin.Z), dir, lean);
                    leafWorld = world;
                }
                else if (motion == SceneryMotion.Canopy && !windShader)
                {
                    // D42 fallback: trunk planted, crown leans about where it starts, as the shader would at its pivot.
                    float height = inst.Bounds.Max.Y - inst.Bounds.Min.Y;
                    var pivot = new Vector3(origin.X, inst.Bounds.Min.Y + height * WindField.CanopyPivotFraction, origin.Z);
                    float lean = wind.SwayAt(origin) * WindField.CanopyLeanRadians;
                    leafWorld = Lean(world, pivot, dir, lean);
                }

                vis.Add(new VisibleProp(world, leafWorld, inst.BarkTint, inst.LeafTint));
            }
        }
    }

    /// <summary>Tilts <paramref name="world"/> about <paramref name="pivot"/> by <paramref name="lean"/> radians towards <paramref name="dir"/>.</summary>
    private static Matrix Lean(Matrix world, Vector3 pivot, Vector3 dir, float lean) =>
        world *
        Matrix.CreateTranslation(-pivot) *
        Matrix.CreateRotationX(lean * dir.Z) *
        Matrix.CreateRotationZ(-lean * dir.X) *
        Matrix.CreateTranslation(pivot);

    /// <summary>
    /// Draws canopy foliage (<see cref="StaticObjModel.CutoutParts"/>) through the per-vertex wind shader (D42).
    /// Trunks and branches are drawn rigid above; foliage arrives pre-lit in its tint, as
    /// <see cref="AlphaTestEffect"/> expects.
    /// </summary>
    private void DrawWindParts(TopDownCamera cam, in LightingState lighting, WindField wind, IReadOnlyList<SceneryBatch> batches)
    {
        if (_windEffect is null) return;

        _windViewProj?.SetValue(cam.View * cam.Projection);
        _windFogParams?.SetValue(new Vector4(lighting.FogStart, lighting.FogEnd, 0f, 0f));
        var dir = wind.Direction;
        _windWind?.SetValue(new Vector4(dir.X, dir.Z, wind.Strength, wind.Time));
        _windShape?.SetValue(new Vector4(WindField.CanopyFlutterMetres, WindField.SwaySpeedRadPerS,
            WindField.PhasePerMetreX, WindField.PhasePerMetreZ));
        _windFogColor?.SetValue(new Vector4(lighting.FogColor, 0f));

        _windAmbient?.SetValue(Vector4.Zero);   // lightingEnabled = 0: the tint already carries the light
        _windSun?.SetValue(Vector4.Zero);
        _windLightDir?.SetValue(new Vector4(0f, 1f, 0f, 0f));

        var leafLight = lighting.LeafLight;
        var pass = _windEffect.CurrentTechnique.Passes[0];

        for (int b = 0; b < batches.Count; b++)
        {
            var batch = batches[b];
            var vis = batch.Visible;
            if (vis.Count == 0 || batch.Class.Motion != SceneryMotion.Canopy) continue;

            var crown = batch.CrownShape;
            _windSway?.SetValue(new Vector4(crown.X, crown.Y, crown.Z, WindField.CanopyLeanRadians));

            for (int p = 0; p < batch.Model.CutoutParts.Count; p++)
            {
                var part = batch.Model.CutoutParts[p];
                _device.SetVertexBuffer(part.Vb);
                _device.Indices = part.Ib;
                _windTexture?.SetValue(part.Texture);
                foreach (var inst in vis)
                {
                    _windWorld?.SetValue(inst.World);
                    var tint = part.Tintable ? inst.LeafTint * leafLight : leafLight;
                    _windDiffuse?.SetValue(new Vector4(tint, FoliageAlphaReference / 255f));
                    pass.Apply();
                    _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, part.PrimitiveCount);
                }
            }
        }
    }

    public void Dispose()
    {
        _windEffect?.Dispose();
        _barkEffect.Dispose();
        _leafEffect.Dispose();
    }
}
