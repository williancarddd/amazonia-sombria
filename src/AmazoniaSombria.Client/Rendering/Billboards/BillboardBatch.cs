using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Billboards;

/// <summary>
/// HD-2D billboard batcher supporting:
/// - Tilted actor sprites (D15) rendered with AlphaTestEffect depth-write in SpritesCutout pass;
/// - Spherical billboards, ribbons and ground decals rendered in TransparentSorted / Additive passes.
/// </summary>
public sealed class BillboardBatch : IBillboardSink, IDisposable
{
    /// <summary>
    /// Sprite sheets carry mipmaps (R7-14, V23): minified with linear filtering between mip levels (no crawling while
    /// actors animate or the camera moves) and magnified with linear filtering too: the sheets are ~73 px/m while the
    /// screen shows 85+ px/m, a non-integer magnification that point sampling turns into uneven blocky pixels. The negative LOD
    /// bias keeps the full-resolution level dominant at the usual ~1.2–1.8x minification, so the pixel art does not go
    /// soft; only stronger minification blends into the smaller levels.
    /// </summary>
    private static readonly SamplerState SpriteSampler = new()
    {
        Filter = TextureFilter.Linear,
        AddressU = TextureAddressMode.Clamp,
        AddressV = TextureAddressMode.Clamp,
        AddressW = TextureAddressMode.Clamp,
        MipMapLevelOfDetailBias = SpriteMipBias,
    };

    /// <summary>Mip level bias of sprite sampling, in mip levels (negative = sharper).</summary>
    private const float SpriteMipBias = -0.65f;

    private readonly GraphicsDevice _device;
    private readonly ILog? _log;
    private bool _reportedLeftover;
    private readonly BasicEffect _alphaEffect;
    private readonly AlphaTestEffect _cutoutEffect;
    private readonly List<QuadItem> _cutoutQuads = new(256);
    private readonly List<QuadItem> _alphaQuads = new(512);
    private readonly List<QuadItem> _addQuads = new(512);
    private readonly List<QuadItem> _addOverlayQuads = new(64);

    private VertexPositionColorTexture[] _verts = new VertexPositionColorTexture[4096];
    private static readonly short[] QuadIndices = CreateQuadIndices();

    private struct QuadItem
    {
        public Texture2D Texture;
        public Vector3 P0, P1, P2, P3; // TL, TR, BR, BL
        public Vector2 Uv0, Uv1, Uv2, Uv3;
        public Color Color;
        public float DistSq;

        /// <summary>A sprite-sheet frame: sampled with <see cref="SpriteSampler"/> in every queue, not the decal filter.</summary>
        public bool Sprite;
    }

    /// <param name="log">Where a queue left unflushed is reported (once per session).</param>
    public BillboardBatch(GraphicsDevice device, ILog? log = null)
    {
        _device = device;
        _log = log;
        _alphaEffect = new BasicEffect(device)
        {
            TextureEnabled = true,
            VertexColorEnabled = true,
            LightingEnabled = false,
            FogEnabled = true,
        };
        _cutoutEffect = new AlphaTestEffect(device)
        {
            VertexColorEnabled = true,
            FogEnabled = true,
            AlphaFunction = CompareFunction.GreaterEqual,
            ReferenceAlpha = 128,
        };
    }

    /// <summary>Quads queued but not flushed yet, across every list (cutout, alpha, additive, overlay).</summary>
    public int PendingQuadCount => _cutoutQuads.Count + _alphaQuads.Count + _addQuads.Count + _addOverlayQuads.Count;

    /// <summary>Starts a frame: clears the queues and takes the camera and the frame's fog (§8.21 <see cref="LightingState"/>).</summary>
    public void BeginFrame(TopDownCamera cam, in LightingState lighting)
    {
        // Whatever is still queued here was dropped unseen last frame: a renderer queued into a list that no later
        // pass flushes (R8-01, R8-08). Each pass flushes what it queues, so a leftover is a wiring bug; it is logged
        // once (it would repeat every frame) instead of stopping the game.
        if (PendingQuadCount != 0 && !_reportedLeftover)
        {
            _reportedLeftover = true;
            _log?.Warn("Render",
                $"BillboardBatch: {_cutoutQuads.Count} cutout, {_alphaQuads.Count} alpha, {_addQuads.Count} additive and {_addOverlayQuads.Count} overlay quads were queued last frame but never flushed.");
        }
        _cutoutQuads.Clear();
        _alphaQuads.Clear();
        _addQuads.Clear();
        _addOverlayQuads.Clear();

        _alphaEffect.World = Matrix.Identity;
        _alphaEffect.View = cam.View;
        _alphaEffect.Projection = cam.Projection;
        _alphaEffect.FogColor = lighting.FogColor;
        _alphaEffect.FogStart = lighting.FogStart;
        _alphaEffect.FogEnd = lighting.FogEnd;

        _cutoutEffect.World = Matrix.Identity;
        _cutoutEffect.View = cam.View;
        _cutoutEffect.Projection = cam.Projection;
        _cutoutEffect.FogColor = lighting.FogColor;
        _cutoutEffect.FogStart = lighting.FogStart;
        _cutoutEffect.FogEnd = lighting.FogEnd;
    }

    /// <summary>
    /// Radial depth step toward the camera per stacked paper-doll layer (ADR 0001 §6.3):
    /// large enough to eliminate z-fighting in the 24-bit depth buffer and guarantee layer order even when
    /// FlushCutout sorts by texture, while radial scaling toward cam.Position keeps screen projection identical.
    /// </summary>
    private const float LayerDepthStepMeters = 0.008f;

    /// <summary>
    /// Adds an HD-2D actor sprite anchored at feet with tilted vertical axis (D15, §8.22).
    /// Pass increasing <paramref name="layerIndex"/> (0 = body, 1 = outfit, 2 = talisman, 3 = weapon) to stack
    /// paper-doll layers without z-fighting in SpritesCutout and in exact back-to-front order in TransparentSorted.
    /// </summary>
    public void AddTiltedActorSprite(
        Texture2D tex,
        Rectangle? src,
        Vector3 feetWorldPos,
        float widthMeters,
        float heightMeters,
        Color tint,
        TopDownCamera cam,
        bool flipX = false,
        bool translucent = false,
        int layerIndex = 0)
    {
        var right = cam.BillboardRight * (widthMeters * 0.5f);
        var up = cam.BillboardTiltedUp * heightMeters;

        var bl = feetWorldPos - right;
        var br = feetWorldPos + right;
        var tl = bl + up;
        var tr = br + up;

        var mid = feetWorldPos + up * 0.5f;
        if (layerIndex > 0)
        {
            float dist = Vector3.Distance(mid, cam.Position);
            if (dist > 0.5f)
            {
                // Shrink every corner along its view ray toward cam.Position so screen pixels align identically
                // while depth strictly decreases per layer (zero z-fighting in cutout, back-to-front in alpha).
                float k = MathF.Max(0.5f, 1f - (layerIndex * LayerDepthStepMeters) / dist);
                tl = cam.Position + (tl - cam.Position) * k;
                tr = cam.Position + (tr - cam.Position) * k;
                br = cam.Position + (br - cam.Position) * k;
                bl = cam.Position + (bl - cam.Position) * k;
                mid = cam.Position + (mid - cam.Position) * k;
            }
        }

        GetUvs(tex, src, flipX, out float u0, out float v0, out float u1, out float v1);
        var item = new QuadItem
        {
            Texture = tex,
            P0 = tl, P1 = tr, P2 = br, P3 = bl,
            Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v0),
            Uv2 = new Vector2(u1, v1), Uv3 = new Vector2(u0, v1),
            Color = tint,
            DistSq = Vector3.DistanceSquared(mid, cam.Position),
            Sprite = true,
        };

        if (translucent) _alphaQuads.Add(item);
        else _cutoutQuads.Add(item);
    }

    public void AddBillboard(
        Texture2D tex,
        Rectangle? src,
        Vector3 center,
        float width,
        float height,
        Color color,
        TopDownCamera cam,
        float rotation = 0f,
        bool flipX = false,
        bool additive = false,
        bool throughGeometry = false)
    {
        float cos = MathF.Cos(rotation), sin = MathF.Sin(rotation);
        var rx = (cam.Right * cos + cam.Up * sin) * (width * 0.5f);
        var uy = (-cam.Right * sin + cam.Up * cos) * (height * 0.5f);

        var tl = center - rx + uy;
        var tr = center + rx + uy;
        var br = center + rx - uy;
        var bl = center - rx - uy;

        GetUvs(tex, src, flipX, out float u0, out float v0, out float u1, out float v1);
        var item = new QuadItem
        {
            Texture = tex,
            P0 = tl, P1 = tr, P2 = br, P3 = bl,
            Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v0),
            Uv2 = new Vector2(u1, v1), Uv3 = new Vector2(u0, v1),
            Color = color,
            DistSq = Vector3.DistanceSquared(center, cam.Position),
        };

        // Additive glow that must read through foliage (e.g. quest item beacons) skips the depth test.
        if (additive && throughGeometry) _addOverlayQuads.Add(item);
        else if (additive) _addQuads.Add(item);
        else _alphaQuads.Add(item);
    }

    public void AddGroundDecal(
        Texture2D tex,
        Vector3 center,
        float radiusX,
        float radiusZ,
        Color color,
        TopDownCamera cam,
        float rotation = 0f,
        bool additive = false,
        Rectangle? src = null)
    {
        float cos = MathF.Cos(rotation), sin = MathF.Sin(rotation);
        var rx = new Vector3(cos, 0f, sin) * radiusX;
        var rz = new Vector3(-sin, 0f, cos) * radiusZ;

        var tl = center - rx - rz;
        var tr = center + rx - rz;
        var br = center + rx + rz;
        var bl = center - rx + rz;

        // A decal cut from a spritesheet cell (e.g. the Fear Trace ground marks) samples only that cell.
        GetUvs(tex, src, false, out float u0, out float v0, out float u1, out float v1);
        var item = new QuadItem
        {
            Texture = tex,
            P0 = tl, P1 = tr, P2 = br, P3 = bl,
            Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v0),
            Uv2 = new Vector2(u1, v1), Uv3 = new Vector2(u0, v1),
            Color = color,
            DistSq = Vector3.DistanceSquared(center, cam.Position),
        };

        if (additive) _addQuads.Add(item);
        else _alphaQuads.Add(item);
    }

    /// <summary>
    /// Adds a terrain-conforming subdivided ground decal whose vertices sample <paramref name="sampleHeight"/>
    /// across the entire footprint, preventing sloped hills or depressions from slicing large rings/lanes in half.
    /// Zero per-call heap allocation (NFR-3).
    /// </summary>
    public void AddTerrainGroundDecal(
        Texture2D tex,
        Vector3 center,
        float radiusX,
        float radiusZ,
        Color color,
        TopDownCamera cam,
        Func<float, float, float> sampleHeight,
        float liftY = 0.12f,
        float rotation = 0f,
        int gridCols = 10,
        int gridRows = 10,
        bool additive = false,
        Rectangle? src = null)
    {
        int cols = Math.Clamp(gridCols, 1, 16);
        int rows = Math.Clamp(gridRows, 1, 16);
        float cos = MathF.Cos(rotation), sin = MathF.Sin(rotation);
        var rx = new Vector3(cos, 0f, sin) * radiusX;
        var rz = new Vector3(-sin, 0f, cos) * radiusZ;

        GetUvs(tex, src, false, out float baseU0, out float baseV0, out float baseU1, out float baseV1);
        float distSq = Vector3.DistanceSquared(center, cam.Position);
        var list = additive ? _addQuads : _alphaQuads;

        for (int r = 0; r < rows; r++)
        {
            float ty0 = r / (float)rows;
            float ty1 = (r + 1) / (float)rows;
            float nz0 = ty0 * 2f - 1f;
            float nz1 = ty1 * 2f - 1f;
            float v0 = MathHelper.Lerp(baseV0, baseV1, ty0);
            float v1 = MathHelper.Lerp(baseV0, baseV1, ty1);

            for (int c = 0; c < cols; c++)
            {
                float tx0 = c / (float)cols;
                float tx1 = (c + 1) / (float)cols;
                float nx0 = tx0 * 2f - 1f;
                float nx1 = tx1 * 2f - 1f;
                float u0 = MathHelper.Lerp(baseU0, baseU1, tx0);
                float u1 = MathHelper.Lerp(baseU0, baseU1, tx1);

                var p0 = center + rx * nx0 + rz * nz0;
                var p1 = center + rx * nx1 + rz * nz0;
                var p2 = center + rx * nx1 + rz * nz1;
                var p3 = center + rx * nx0 + rz * nz1;
                p0.Y = sampleHeight(p0.X, p0.Z) + liftY;
                p1.Y = sampleHeight(p1.X, p1.Z) + liftY;
                p2.Y = sampleHeight(p2.X, p2.Z) + liftY;
                p3.Y = sampleHeight(p3.X, p3.Z) + liftY;

                list.Add(new QuadItem
                {
                    Texture = tex,
                    P0 = p0, P1 = p1, P2 = p2, P3 = p3,
                    Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v0),
                    Uv2 = new Vector2(u1, v1), Uv3 = new Vector2(u0, v1),
                    Color = color,
                    DistSq = distSq,
                });
            }
        }
    }

    /// <summary>
    /// Adds a world-space quad centered at <paramref name="center"/> spanned by explicit 3D half-axes
    /// (<paramref name="halfRight"/>, <paramref name="halfUp"/>). Ideal for tilted 3D weapon slash planes,
    /// diagonal claw marks, thrust beams, and oriented projectiles.
    /// </summary>
    public void AddOrientedQuad(
        Texture2D tex,
        Vector3 center,
        Vector3 halfRight,
        Vector3 halfUp,
        Color color,
        TopDownCamera cam,
        bool additive = false,
        bool flipX = false,
        bool flipY = false,
        Rectangle? src = null,
        bool throughGeometry = false)
    {
        var tl = center - halfRight + halfUp;
        var tr = center + halfRight + halfUp;
        var br = center + halfRight - halfUp;
        var bl = center - halfRight - halfUp;

        GetUvs(tex, src, flipX, out float u0, out float v0, out float u1, out float v1);
        if (flipY) (v0, v1) = (v1, v0);

        var item = new QuadItem
        {
            Texture = tex,
            P0 = tl, P1 = tr, P2 = br, P3 = bl,
            Uv0 = new Vector2(u0, v0), Uv1 = new Vector2(u1, v0),
            Uv2 = new Vector2(u1, v1), Uv3 = new Vector2(u0, v1),
            Color = color,
            DistSq = Vector3.DistanceSquared(center, cam.Position),
        };

        if (additive && throughGeometry) _addOverlayQuads.Add(item);
        else if (additive) _addQuads.Add(item);
        else _alphaQuads.Add(item);
    }

    /// <summary>
    /// Adds an arbitrary 3D quad with explicit corner positions and UVs, used for tapered projectile ribbon trails.
    /// </summary>
    public void AddQuad3D(
        Texture2D tex,
        Vector3 p0,
        Vector3 p1,
        Vector3 p2,
        Vector3 p3,
        Vector2 uv0,
        Vector2 uv1,
        Vector2 uv2,
        Vector2 uv3,
        Color color,
        TopDownCamera cam,
        bool additive = false)
    {
        Vector3 center = (p0 + p1 + p2 + p3) * 0.25f;
        var item = new QuadItem
        {
            Texture = tex,
            P0 = p0, P1 = p1, P2 = p2, P3 = p3,
            Uv0 = uv0, Uv1 = uv1, Uv2 = uv2, Uv3 = uv3,
            Color = color,
            DistSq = Vector3.DistanceSquared(center, cam.Position),
        };

        if (additive) _addQuads.Add(item);
        else _alphaQuads.Add(item);
    }

    public void FlushCutout()
    {
        if (_cutoutQuads.Count == 0) return;
        // Group by texture to minimize state switches while writing depth buffer.
        _cutoutQuads.Sort(static (a, b) => a.Texture.GetHashCode().CompareTo(b.Texture.GetHashCode()));

        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.Default;
        _device.RasterizerState = RasterizerState.CullNone;
        _device.SamplerStates[0] = SpriteSampler;

        int i = 0;
        while (i < _cutoutQuads.Count)
        {
            var tex = _cutoutQuads[i].Texture;
            int start = i;
            while (i < _cutoutQuads.Count && _cutoutQuads[i].Texture == tex && (i - start) < 1024)
                i++;

            int count = i - start;
            FillBatchBuffers(_cutoutQuads, start, count);
            _cutoutEffect.Texture = tex;
            foreach (var pass in _cutoutEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _verts, 0, count * 4, QuadIndices, 0, count * 2);
            }
        }
        _cutoutQuads.Clear();
    }

    public void FlushAlpha(bool ignoreFog = false)
    {
        if (_alphaQuads.Count == 0) return;
        _alphaQuads.Sort(static (a, b) => b.DistSq.CompareTo(a.DistSq));
        bool prevFog = _alphaEffect.FogEnabled;
        if (ignoreFog) _alphaEffect.FogEnabled = false;
        FlushBasicList(_alphaQuads, BlendState.AlphaBlend, DepthStencilState.DepthRead);
        _alphaEffect.FogEnabled = prevFog;
        _alphaQuads.Clear();
    }

    public void FlushAdditive(bool ignoreFog = false)
    {
        if (_addQuads.Count == 0 && _addOverlayQuads.Count == 0) return;
        bool prevFog = _alphaEffect.FogEnabled;
        if (ignoreFog) _alphaEffect.FogEnabled = false;
        if (_addQuads.Count > 0)
            FlushBasicList(_addQuads, BlendState.Additive, DepthStencilState.DepthRead);
        if (_addOverlayQuads.Count > 0)
            FlushBasicList(_addOverlayQuads, BlendState.Additive, DepthStencilState.None);
        _alphaEffect.FogEnabled = prevFog;
        _addQuads.Clear();
        _addOverlayQuads.Clear();
    }

    private void FlushBasicList(List<QuadItem> list, BlendState blend, DepthStencilState depth)
    {
        _device.BlendState = blend;
        _device.DepthStencilState = depth;
        _device.RasterizerState = RasterizerState.CullNone;

        int i = 0;
        while (i < list.Count)
        {
            var tex = list[i].Texture;
            bool sprite = list[i].Sprite;
            int start = i;
            while (i < list.Count && list[i].Texture == tex && list[i].Sprite == sprite && (i - start) < 1024)
                i++;

            int count = i - start;
            FillBatchBuffers(list, start, count);
            // Translucent sprite frames (stealth, corpse fade) keep the crisp mipmapped sprite filter (W8 review S3);
            // glows, decals and particles keep the soft linear one.
            _device.SamplerStates[0] = sprite ? SpriteSampler : SamplerState.LinearClamp;
            _alphaEffect.Texture = tex;
            foreach (var pass in _alphaEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _verts, 0, count * 4, QuadIndices, 0, count * 2);
            }
        }
    }

    private static short[] CreateQuadIndices()
    {
        var indices = new short[1024 * 6];
        for (int q = 0; q < 1024; q++)
        {
            int vertex = q * 4;
            int first = q * 6;
            indices[first] = (short)vertex;
            indices[first + 1] = (short)(vertex + 1);
            indices[first + 2] = (short)(vertex + 2);
            indices[first + 3] = (short)vertex;
            indices[first + 4] = (short)(vertex + 2);
            indices[first + 5] = (short)(vertex + 3);
        }
        return indices;
    }

    private void FillBatchBuffers(List<QuadItem> list, int start, int count)
    {
        int needV = count * 4;
        if (_verts.Length < needV) _verts = new VertexPositionColorTexture[needV];


        for (int q = 0; q < count; q++)
        {
            var item = list[start + q];
            int vb = q * 4;

            _verts[vb + 0] = new VertexPositionColorTexture(item.P0, item.Color, item.Uv0);
            _verts[vb + 1] = new VertexPositionColorTexture(item.P1, item.Color, item.Uv1);
            _verts[vb + 2] = new VertexPositionColorTexture(item.P2, item.Color, item.Uv2);
            _verts[vb + 3] = new VertexPositionColorTexture(item.P3, item.Color, item.Uv3);

        }
    }

    private static void GetUvs(Texture2D tex, Rectangle? src, bool flipX,
        out float u0, out float v0, out float u1, out float v1)
    {
        if (src is { } r)
        {
            float iw = 1f / tex.Width, ih = 1f / tex.Height;
            u0 = r.X * iw;
            v0 = r.Y * ih;
            u1 = r.Right * iw;
            v1 = r.Bottom * ih;
        }
        else
        {
            u0 = 0f; v0 = 0f; u1 = 1f; v1 = 1f;
        }
        if (flipX) (u0, u1) = (u1, u0);
    }

    public void Dispose()
    {
        _alphaEffect.Dispose();
        _cutoutEffect.Dispose();
    }
}
