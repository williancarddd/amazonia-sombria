using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// GPU surface renderer for animated elemental skill VFX (<c>Content/Shaders/skill_vfx_surface.mgfx</c>):
/// draws zero-allocation ground discs, oriented ground strips, and 3D VFX meshes with dual-layer scrolling
/// noise, organic dissolve, emissive rim glow, and clean GPU state restoration.
/// </summary>
public sealed class SkillVfxSurfaceRenderer : IDisposable
{
    public struct SurfaceDrawParams
    {
        public Texture2D MaskTexture { get; set; }
        public Texture2D? NoiseTexture { get; set; }
        public Vector4 MaskUvRect { get; set; }
        public float Time { get; set; }
        public float Dissolve { get; set; }
        public float EdgeSoftness { get; set; }
        public float GlowBoost { get; set; }
        public Vector4 ScrollParams { get; set; }
        public float DistortStrength { get; set; }
        public float NoiseScale { get; set; }
        public float RimWidth { get; set; }
        public bool Additive { get; set; }
        public Vector4 ColorDark { get; set; }
        public Vector4 ColorMid { get; set; }
        public Vector4 ColorHot { get; set; }
    }

    private const int DiscGridSteps = 12;
    private const int DiscVertexCount = (DiscGridSteps + 1) * (DiscGridSteps + 1);
    private const int DiscIndexCount = DiscGridSteps * DiscGridSteps * 6;
    private const int StripStepsX = 12;
    private const int StripStepsZ = 4;
    private const int StripVertexCount = (StripStepsX + 1) * (StripStepsZ + 1);
    private const int StripIndexCount = StripStepsX * StripStepsZ * 6;

    private readonly GraphicsDevice _device;
    private readonly Func<float, float, float>? _sampleGroundHeight;
    private readonly Effect? _effect;
    private readonly EffectParameter? _pWorldViewProj;
    private readonly EffectParameter? _pTimeParams;
    private readonly EffectParameter? _pScrollParams;
    private readonly EffectParameter? _pMaskUvRect;
    private readonly EffectParameter? _pDistortParams;
    private readonly EffectParameter? _pColorDark;
    private readonly EffectParameter? _pColorMid;
    private readonly EffectParameter? _pColorHot;
    private readonly EffectParameter? _pMaskTex;
    private readonly EffectParameter? _pNoiseTex;

    private readonly VertexBuffer _discVb;
    private readonly VertexBuffer _stripVb;
    private readonly IndexBuffer _quadIb;
    private readonly Texture2D _fallbackNoise;

    // Pre-allocated terrain-conforming ground mesh buffers (zero per-frame heap allocation, NFR-3).
    private readonly VertexPositionColorTexture[] _discGridVerts = new VertexPositionColorTexture[DiscVertexCount];
    private readonly short[] _discGridIndices = new short[DiscIndexCount];
    private readonly VertexPositionColorTexture[] _stripGridVerts = new VertexPositionColorTexture[StripVertexCount];
    private readonly short[] _stripGridIndices = new short[StripIndexCount];

    public bool IsAvailable => _effect is not null;

    public SkillVfxSurfaceRenderer(
        GraphicsDevice device,
        string? shaderPath,
        Func<float, float, float>? sampleGroundHeight = null,
        ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        _sampleGroundHeight = sampleGroundHeight;

        if (string.IsNullOrWhiteSpace(shaderPath) || !File.Exists(shaderPath))
        {
            VfxAssetGuard.Report(log, $"Skill VFX shader '{shaderPath ?? "skill_vfx_surface.mgfx"}' is missing; ground zones, telegraphs and strike meshes fall back to the plain area markers.");
        }
        else if ((_effect = ShaderLoader.TryLoadFile(device, shaderPath, Path.GetFileNameWithoutExtension(shaderPath), log)) is null)
        {
            VfxAssetGuard.Report(log, $"Skill VFX shader '{shaderPath}' did not load or compile; ground zones, telegraphs and strike meshes fall back to the plain area markers.");
        }
        else
        {
            var tech = _effect.Techniques["SkillVfxSurface"];
            if (tech is not null)
                _effect.CurrentTechnique = tech;
            else
                VfxAssetGuard.Report(log, $"Skill VFX shader '{shaderPath}' has no 'SkillVfxSurface' technique; drawing its default one.");

            _pWorldViewProj = _effect.Parameters["WorldViewProj"];
            _pTimeParams = _effect.Parameters["TimeParams"];
            _pScrollParams = _effect.Parameters["ScrollParams"];
            _pMaskUvRect = _effect.Parameters["MaskUvRect"];
            _pDistortParams = _effect.Parameters["DistortParams"];
            _pColorDark = _effect.Parameters["ColorDark"];
            _pColorMid = _effect.Parameters["ColorMid"];
            _pColorHot = _effect.Parameters["ColorHot"];
            _pMaskTex = _effect.Parameters["MaskTex"];
            _pNoiseTex = _effect.Parameters["NoiseTex"];
        }

        // Reusable unit ground disc quad: [-1..1] in XZ, Y=0, UVs [0..1].
        var discVerts = new VertexPositionColorTexture[]
        {
            new(new Vector3(-1f, 0f, -1f), Color.White, new Vector2(0f, 0f)),
            new(new Vector3( 1f, 0f, -1f), Color.White, new Vector2(1f, 0f)),
            new(new Vector3( 1f, 0f,  1f), Color.White, new Vector2(1f, 1f)),
            new(new Vector3(-1f, 0f,  1f), Color.White, new Vector2(0f, 1f)),
        };
        _discVb = new VertexBuffer(device, VertexPositionColorTexture.VertexDeclaration, 4, BufferUsage.WriteOnly);
        _discVb.SetData(discVerts);

        // Reusable unit oriented strip quad: [0..1] along +X length, [-1..1] along Z width, UVs [0..1].
        var stripVerts = new VertexPositionColorTexture[]
        {
            new(new Vector3(0f, 0f, -1f), Color.White, new Vector2(0f, 0f)),
            new(new Vector3(1f, 0f, -1f), Color.White, new Vector2(1f, 0f)),
            new(new Vector3(1f, 0f,  1f), Color.White, new Vector2(1f, 1f)),
            new(new Vector3(0f, 0f,  1f), Color.White, new Vector2(0f, 1f)),
        };
        _stripVb = new VertexBuffer(device, VertexPositionColorTexture.VertexDeclaration, 4, BufferUsage.WriteOnly);
        _stripVb.SetData(stripVerts);

        short[] quadIndices = [0, 1, 2, 0, 2, 3];
        _quadIb = new IndexBuffer(device, IndexElementSize.SixteenBits, quadIndices.Length, BufferUsage.WriteOnly);
        _quadIb.SetData(quadIndices);

        _fallbackNoise = new Texture2D(device, 1, 1, false, SurfaceFormat.Color);
        _fallbackNoise.SetData([new Color(128, 128, 128, 255)]);

        BuildGridIndices(_discGridIndices, DiscGridSteps, DiscGridSteps);
        BuildGridIndices(_stripGridIndices, StripStepsX, StripStepsZ);
    }

    private static void BuildGridIndices(short[] indices, int cols, int rows)
    {
        int stride = cols + 1;
        int idx = 0;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                short v00 = (short)(r * stride + c);
                short v10 = (short)(v00 + 1);
                short v01 = (short)((r + 1) * stride + c);
                short v11 = (short)(v01 + 1);
                indices[idx++] = v00;
                indices[idx++] = v10;
                indices[idx++] = v11;
                indices[idx++] = v00;
                indices[idx++] = v11;
                indices[idx++] = v01;
            }
        }
    }

    public void DrawGroundDisc(
        TopDownCamera cam,
        Vector3 center,
        float radiusMeters,
        float yawRadians,
        in SurfaceDrawParams p)
    {
        if (_effect is null || p.MaskTexture is null || radiusMeters <= 1e-4f)
            return;

        if (_sampleGroundHeight is not null)
        {
            float liftY = Math.Clamp(center.Y - _sampleGroundHeight(center.X, center.Z), 0.11f, 0.40f);
            float cos = MathF.Cos(yawRadians);
            float sin = MathF.Sin(yawRadians);
            int vi = 0;
            for (int iz = 0; iz <= DiscGridSteps; iz++)
            {
                float v = (float)iz / DiscGridSteps;
                float lz = (v * 2f - 1f) * radiusMeters;
                for (int ix = 0; ix <= DiscGridSteps; ix++)
                {
                    float u = (float)ix / DiscGridSteps;
                    float lx = (u * 2f - 1f) * radiusMeters;
                    float wx = center.X + lx * cos + lz * sin;
                    float wz = center.Z - lx * sin + lz * cos;
                    float wy = _sampleGroundHeight(wx, wz) + liftY;
                    _discGridVerts[vi++] = new VertexPositionColorTexture(new Vector3(wx, wy, wz), Color.White, new Vector2(u, v));
                }
            }

            DrawUserGeometry(cam, _discGridVerts, DiscVertexCount, _discGridIndices, DiscIndexCount / 3, in p);
            return;
        }

        Matrix world =
            Matrix.CreateScale(radiusMeters, 1f, radiusMeters) *
            Matrix.CreateRotationY(yawRadians) *
            Matrix.CreateTranslation(center);

        DrawGeometry(cam, world, _discVb, _quadIb, 4, 2, in p);
    }

    public void DrawGroundStrip(
        TopDownCamera cam,
        Vector3 origin,
        Vector3 direction,
        float lengthMeters,
        float halfWidthMeters,
        in SurfaceDrawParams p)
    {
        if (_effect is null || p.MaskTexture is null || lengthMeters <= 1e-4f || halfWidthMeters <= 1e-4f)
            return;

        float dx = direction.X;
        float dz = direction.Z;
        float lenSq = dx * dx + dz * dz;
        if (lenSq > 1e-6f)
        {
            float invLen = 1f / MathF.Sqrt(lenSq);
            dx *= invLen;
            dz *= invLen;
        }
        else
        {
            dx = 1f;
            dz = 0f;
        }

        if (_sampleGroundHeight is not null)
        {
            float liftY = Math.Clamp(origin.Y - _sampleGroundHeight(origin.X, origin.Z), 0.11f, 0.40f);
            float px = -dz;
            float pz = dx;
            int vi = 0;
            for (int iz = 0; iz <= StripStepsZ; iz++)
            {
                float v = (float)iz / StripStepsZ;
                float lat = (v * 2f - 1f) * halfWidthMeters;
                for (int ix = 0; ix <= StripStepsX; ix++)
                {
                    float u = (float)ix / StripStepsX;
                    float along = u * lengthMeters;
                    float wx = origin.X + dx * along + px * lat;
                    float wz = origin.Z + dz * along + pz * lat;
                    float wy = _sampleGroundHeight(wx, wz) + liftY;
                    _stripGridVerts[vi++] = new VertexPositionColorTexture(new Vector3(wx, wy, wz), Color.White, new Vector2(u, v));
                }
            }

            DrawUserGeometry(cam, _stripGridVerts, StripVertexCount, _stripGridIndices, StripIndexCount / 3, in p);
            return;
        }

        // Map local +X [0..1] along (dx, 0, dz) * lengthMeters and local +Z [-1..1] along (-dz, 0, dx) * halfWidthMeters.
        Matrix world = new(
            dx * lengthMeters,      0f, dz * lengthMeters,      0f,
            0f,                     1f, 0f,                     0f,
            -dz * halfWidthMeters,  0f, dx * halfWidthMeters,   0f,
            origin.X,               origin.Y, origin.Z,         1f);

        DrawGeometry(cam, world, _stripVb, _quadIb, 4, 2, in p);
    }

    private void DrawUserGeometry(
        TopDownCamera cam,
        VertexPositionColorTexture[] vertices,
        int vertexCount,
        short[] indices,
        int primitiveCount,
        in SurfaceDrawParams p)
    {
        if (_effect is null)
            return;

        var prevBlend = _device.BlendState;
        var prevDepth = _device.DepthStencilState;
        var prevRaster = _device.RasterizerState;
        var prevSampler0 = _device.SamplerStates[0];
        var prevSampler1 = _device.SamplerStates[1];

        _device.BlendState = p.Additive ? BlendState.Additive : BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearWrap;

        _pWorldViewProj?.SetValue(cam.View * cam.Projection);
        _pTimeParams?.SetValue(new Vector4(p.Time, p.Dissolve, p.EdgeSoftness, p.GlowBoost));
        _pScrollParams?.SetValue(p.ScrollParams);
        _pMaskUvRect?.SetValue(p.MaskUvRect);
        _pDistortParams?.SetValue(new Vector4(p.DistortStrength, p.NoiseScale, p.RimWidth, p.Additive ? 1f : 0f));
        _pColorDark?.SetValue(p.ColorDark);
        _pColorMid?.SetValue(p.ColorMid);
        _pColorHot?.SetValue(p.ColorHot);
        _pMaskTex?.SetValue(p.MaskTexture);
        _pNoiseTex?.SetValue(p.NoiseTexture ?? _fallbackNoise);

        var passes = _effect.CurrentTechnique.Passes;
        for (int i = 0; i < passes.Count; i++)
        {
            passes[i].Apply();
            _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, vertices, 0, vertexCount, indices, 0, primitiveCount);
        }

        _device.BlendState = prevBlend;
        _device.DepthStencilState = prevDepth;
        _device.RasterizerState = prevRaster;
        _device.SamplerStates[0] = prevSampler0;
        _device.SamplerStates[1] = prevSampler1;
    }

    public void DrawMesh(
        TopDownCamera cam,
        UnlitObjMesh mesh,
        Matrix world,
        in SurfaceDrawParams p)
    {
        if (_effect is null || p.MaskTexture is null || mesh is null)
            return;

        DrawGeometry(cam, world, mesh.Vb, mesh.Ib, mesh.VertexCount, mesh.PrimitiveCount, in p);
    }

    private void DrawGeometry(
        TopDownCamera cam,
        Matrix world,
        VertexBuffer vb,
        IndexBuffer ib,
        int vertexCount,
        int primitiveCount,
        in SurfaceDrawParams p)
    {
        if (_effect is null)
            return;

        var prevBlend = _device.BlendState;
        var prevDepth = _device.DepthStencilState;
        var prevRaster = _device.RasterizerState;
        var prevSampler0 = _device.SamplerStates[0];
        var prevSampler1 = _device.SamplerStates[1];

        _device.BlendState = p.Additive ? BlendState.Additive : BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.LinearWrap;

        Matrix wvp = world * cam.View * cam.Projection;
        _pWorldViewProj?.SetValue(wvp);
        _pTimeParams?.SetValue(new Vector4(p.Time, p.Dissolve, p.EdgeSoftness, p.GlowBoost));
        _pScrollParams?.SetValue(p.ScrollParams);
        _pMaskUvRect?.SetValue(p.MaskUvRect);
        _pDistortParams?.SetValue(new Vector4(p.DistortStrength, p.NoiseScale, p.RimWidth, p.Additive ? 1f : 0f));
        _pColorDark?.SetValue(p.ColorDark);
        _pColorMid?.SetValue(p.ColorMid);
        _pColorHot?.SetValue(p.ColorHot);
        _pMaskTex?.SetValue(p.MaskTexture);
        _pNoiseTex?.SetValue(p.NoiseTexture ?? _fallbackNoise);

        _device.SetVertexBuffer(vb);
        _device.Indices = ib;

        var passes = _effect.CurrentTechnique.Passes;
        for (int i = 0; i < passes.Count; i++)
        {
            passes[i].Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
        }

        _device.BlendState = prevBlend;
        _device.DepthStencilState = prevDepth;
        _device.RasterizerState = prevRaster;
        _device.SamplerStates[0] = prevSampler0;
        _device.SamplerStates[1] = prevSampler1;

        // Silence unused parameter warning while keeping method signature symmetric for future diagnostics.
        _ = vertexCount;
    }

    public void Dispose()
    {
        _fallbackNoise.Dispose();
        _quadIb.Dispose();
        _stripVb.Dispose();
        _discVb.Dispose();
        _effect?.Dispose();
    }
}
