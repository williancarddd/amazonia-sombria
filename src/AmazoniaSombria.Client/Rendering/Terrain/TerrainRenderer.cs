using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Terrain;

/// <summary>
/// Draws the terrain chunks and the lit solid meshes (bridge decks, procedural Root Seal walls) built by
/// <see cref="WorldBuilder"/> (R7-12). The terrain uses the dual-scale anti-tiling shader (D45) and falls back to a
/// <see cref="BasicEffect"/> lit the same way when the shader is missing. Both paths take their light from the frame's
/// <see cref="LightingState"/>: the shader with the direction towards the light, the effect with its negation, so flat
/// ground receives the sun (R7-01). The forest floor also reads a normal + roughness map (the shader path only).
/// </summary>
internal sealed class TerrainRenderer : IDisposable
{
    /// <summary>How strongly the normal map tilts the ground normal (1 = as authored).</summary>
    private const float NormalStrength = 1.0f;
    private const float SpecularStrength = 0.15f;

    private readonly GraphicsDevice _device;
    private readonly Texture2D _groundTexture;
    private readonly Texture2D _igapoMudTexture;
    private readonly Texture2D _quarryStoneTexture;
    private readonly Texture2D _craterAshTexture;
    private readonly Texture2D? _forestNormalRoughness;
    private readonly BasicEffect _basicEffect;
    private readonly Effect? _surfaceEffect;
    private readonly EffectParameter? _world, _viewProj, _cameraPos, _fogParams, _ambient, _sun, _lightDir, _fogColor, _texture, _mudTexture, _quarryTexture, _ashTexture;
    private readonly EffectParameter? _normalRoughTexture, _pbrParams;

    /// <summary>Turns the forest floor normal and roughness maps off, to compare cost and look.</summary>
    public bool NormalMapsEnabled { get; set; } = true;

    public TerrainRenderer(GraphicsDevice device, string contentRoot, Texture2D groundTexture,
        Texture2D igapoMudTexture, Texture2D quarryStoneTexture, Texture2D craterAshTexture,
        Texture2D? forestNormalRoughness, ILog? log)
    {
        _device = device;
        _groundTexture = groundTexture;
        _igapoMudTexture = igapoMudTexture;
        _quarryStoneTexture = quarryStoneTexture;
        _craterAshTexture = craterAshTexture;
        _forestNormalRoughness = forestNormalRoughness;

        _basicEffect = new BasicEffect(device)
        {
            VertexColorEnabled = true,
            TextureEnabled = true,
            Texture = groundTexture,
            LightingEnabled = true,
            PreferPerPixelLighting = true,
            FogEnabled = true,
        };
        _basicEffect.DirectionalLight0.Enabled = true;

        _surfaceEffect = ShaderLoader.TryLoad(device, contentRoot, "terrain_surface", log);
        if (_surfaceEffect is null)
            return;

        _world = _surfaceEffect.Parameters["World"];
        _viewProj = _surfaceEffect.Parameters["ViewProj"];
        _cameraPos = _surfaceEffect.Parameters["CameraPos"];
        _fogParams = _surfaceEffect.Parameters["FogParams"];
        _ambient = _surfaceEffect.Parameters["Ambient"];
        _sun = _surfaceEffect.Parameters["Sun"];
        _lightDir = _surfaceEffect.Parameters["LightDir"];
        _fogColor = _surfaceEffect.Parameters["FogColor"];
        _texture = _surfaceEffect.Parameters["Texture"];
        _mudTexture = _surfaceEffect.Parameters["MudTexture"];
        _quarryTexture = _surfaceEffect.Parameters["QuarryTexture"];
        _ashTexture = _surfaceEffect.Parameters["AshTexture"];
        _normalRoughTexture = _surfaceEffect.Parameters["NormalRoughTexture"];
        _pbrParams = _surfaceEffect.Parameters["PbrParams"];
    }

    /// <summary>Textures <c>terrain_surface</c> samples: ground, igapó mud, quarry stone, forest normal/roughness, crater ash.</summary>
    public const int SurfaceSamplerCount = 5;

    /// <summary>The light direction actually sent to the terrain shader this frame (for tests: N·L must be positive on flat ground at noon).</summary>
    public static Vector3 ShaderLightDirection(in LightingState lighting) => lighting.ShaderLightDirection;

    public void Draw(TopDownCamera cam, in LightingState lighting, IReadOnlyList<TerrainChunk> chunks, IReadOnlyList<SolidMesh> solids)
    {
        ApplyBasicLighting(_basicEffect, cam, lighting);
        if (_surfaceEffect is not null)
        {
            _world?.SetValue(Matrix.Identity);
            _viewProj?.SetValue(cam.View * cam.Projection);
            _cameraPos?.SetValue(new Vector4(cam.Position, 0f));
            _fogParams?.SetValue(new Vector4(lighting.FogStart, lighting.FogEnd, 0f, 0f));
            _ambient?.SetValue(new Vector4(lighting.Ambient, 1f));
            _sun?.SetValue(new Vector4(lighting.Sun, 0f));
            _lightDir?.SetValue(new Vector4(ShaderLightDirection(lighting), 0f));
            _fogColor?.SetValue(new Vector4(lighting.FogColor, 0f));
            _texture?.SetValue(_groundTexture);
            _mudTexture?.SetValue(_igapoMudTexture);
            _quarryTexture?.SetValue(_quarryStoneTexture);
            _ashTexture?.SetValue(_craterAshTexture);
            // Without the map the slot still needs a texture; a zero strength keeps the shader from reading it.
            _normalRoughTexture?.SetValue(_forestNormalRoughness ?? _groundTexture);
            _pbrParams?.SetValue(NormalMapsEnabled && _forestNormalRoughness is not null
                ? new Vector4(NormalStrength, SpecularStrength, 0f, 0f)
                : Vector4.Zero);
        }

        _device.BlendState = BlendState.Opaque;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        // Every ground texture tiles in world space, so every sampler of the surface shader must wrap: one left with a
        // previous pass's clamp state shows its material as a single flat colour (the quarry did).
        for (int slot = 0; slot < SurfaceSamplerCount; slot++)
            _device.SamplerStates[slot] = SamplerState.AnisotropicWrap;

        var chunkEffect = _surfaceEffect ?? (Effect)_basicEffect;
        for (int c = 0; c < chunks.Count; c++)
        {
            var chunk = chunks[c];
            if (cam.Frustum.Contains(chunk.Bounds) == ContainmentType.Disjoint)
                continue;

            _device.SetVertexBuffer(chunk.Vb);
            _device.Indices = chunk.Ib;
            foreach (var pass in chunkEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, chunk.PrimitiveCount);
            }
        }

        _device.RasterizerState = RasterizerState.CullNone;
        for (int s = 0; s < solids.Count; s++)
        {
            var solid = solids[s];
            if (!solid.Visible || cam.Frustum.Contains(solid.Bounds) == ContainmentType.Disjoint)
                continue;
            _device.SetVertexBuffer(solid.Vb);
            _device.Indices = solid.Ib;
            foreach (var pass in _basicEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, solid.PrimitiveCount);
            }
        }
    }

    /// <summary>Lights a <see cref="BasicEffect"/> from the frame's lighting (ambient, one directional light, fog).</summary>
    public static void ApplyBasicLighting(BasicEffect fx, TopDownCamera cam, in LightingState lighting)
    {
        fx.World = Matrix.Identity;
        fx.View = cam.View;
        fx.Projection = cam.Projection;
        fx.AmbientLightColor = lighting.Ambient;
        fx.DirectionalLight0.Direction = lighting.BasicEffectLightDirection;
        fx.DirectionalLight0.DiffuseColor = lighting.Sun;
        fx.DirectionalLight0.SpecularColor = Vector3.Zero;
        fx.FogColor = lighting.FogColor;
        fx.FogStart = lighting.FogStart;
        fx.FogEnd = lighting.FogEnd;
    }

    public void Dispose()
    {
        _surfaceEffect?.Dispose();
        _basicEffect.Dispose();
    }
}
