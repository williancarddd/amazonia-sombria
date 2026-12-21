using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Client.Rendering.Procedural;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Decals;

/// <summary>A soft blob shadow on the ground under a tree, rock or structure, in world metres.</summary>
public readonly record struct ShadowBlob(Vector3 Centre, float RadiusX, float RadiusZ);

/// <summary>
/// Blob shadows of the static scenery (§8.21, <see cref="RenderPass.GroundDecals"/>), kept per 32 m cell (R7-03):
/// a cell is rebuilt from its casters when one of them changes (a tree felled or regrown, a Root Seal opened), so no
/// ghost shadow outlives its caster, and casters placed late (structures, Samaúmas) get theirs too. Each blob is a
/// grid that samples the terrain at every vertex, so it lies on slopes instead of being buried or floating (V7 N3).
/// The blobs sit a little down-light of their caster; when the sun or moon has turned enough, visible cells re-bake.
/// Re-bakes are budgeted (<see cref="MaxRebuildsPerFrame"/>, nearest the camera first) and a stale cell keeps drawing
/// its previous mesh meanwhile, so a sun turn or a load never bakes every visible cell in one frame (W8 review S2);
/// <see cref="BakeAll"/> builds everything up front during loading.
/// </summary>
internal sealed class GroundShadowRenderer : IDisposable
{
    public const float CellSizeMetres = 32f;

    /// <summary>Opacity of a blob at its centre (before the night fade of <see cref="LightingState.ShadowOpacity"/>).</summary>
    private const float BlobOpacity = 0.44f;

    /// <summary>Height above the ground, in metres, to stay clear of depth fighting.</summary>
    private const float LiftMetres = 0.035f;

    /// <summary>How far down-light the blob sits from its caster, in metres.</summary>
    private const float SunOffsetMetres = 0.35f;

    /// <summary>Re-bake a visible cell once the down-light offset has moved this far, in metres.</summary>
    private const float OffsetRebakeMetres = 0.08f;

    /// <summary>Blob grid spacing, in metres, and the most cells per side.</summary>
    private const float GridStepMetres = 1.0f;
    private const int MinGridCells = 2;
    private const int MaxGridCells = 8;

    /// <summary>Most cells re-baked in one frame.</summary>
    public const int MaxRebuildsPerFrame = 2;

    /// <summary>Ground sampling step for a cell's unbuilt culling box, and the slack added above and below it, in metres.</summary>
    private const float BoundsSampleStepMetres = 4f;
    private const float BoundsSlackMetres = 3f;

    private sealed class Cell
    {
        public VertexBuffer? Vb;
        public IndexBuffer? Ib;
        public int VertexCapacity;
        public int IndexCapacity;
        public int PrimitiveCount;
        public BoundingBox Bounds;

        /// <summary>The whole cell from the lowest to the highest ground under it: the culling box until a bake.</summary>
        public BoundingBox FullBounds;
        public bool Dirty;
        public bool Built;
        public Vector2 BakedOffset;
    }

    private readonly GraphicsDevice _device;
    private readonly Func<float, float, float> _groundHeight;
    private readonly Action<int, List<ShadowBlob>> _collectCasters;
    private readonly BasicEffect _effect;
    private readonly Texture2D _disc;
    private readonly Cell[] _cells;
    private readonly int _cellsX;
    private readonly int _cellsZ;
    private readonly List<ShadowBlob> _blobs = new(64);

    // Reused bake buffers (grown, never shrunk): a re-bake allocates nothing once they fit the densest cell.
    private VertexPositionColorTexture[] _verts = new VertexPositionColorTexture[1024];
    private short[] _indices = new short[4096];
    private int _vertCount;
    private int _indexCount;

    /// <param name="groundHeight">Ground height at (x, z), in metres.</param>
    /// <param name="collectCasters">Fills the list with the visible blobs of one cell (cleared before the call).</param>
    public GroundShadowRenderer(GraphicsDevice device, float worldWidth, float worldDepth,
        Func<float, float, float> groundHeight, Action<int, List<ShadowBlob>> collectCasters)
    {
        _device = device;
        _groundHeight = groundHeight;
        _collectCasters = collectCasters;
        _cellsX = Math.Max(1, (int)MathF.Ceiling(worldWidth / CellSizeMetres));
        _cellsZ = Math.Max(1, (int)MathF.Ceiling(worldDepth / CellSizeMetres));
        _cells = new Cell[_cellsX * _cellsZ];
        for (int i = 0; i < _cells.Length; i++)
        {
            int cx = i % _cellsX, cz = i / _cellsX;
            var full = GroundBounds(cx, cz);
            _cells[i] = new Cell { Bounds = full, FullBounds = full };
        }

        _disc = ProceduralTextures.SoftDisc(device, 64, 0.25f);
        _effect = new BasicEffect(device)
        {
            VertexColorEnabled = true,
            TextureEnabled = true,
            Texture = _disc,
            LightingEnabled = false,
            FogEnabled = true,
        };
    }

    public int CellCount => _cells.Length;

    /// <summary>The cell holding world point (x, z); points outside the world clamp to the border cells.</summary>
    public int CellOf(float x, float z)
    {
        int cx = Math.Clamp((int)MathF.Floor(x / CellSizeMetres), 0, _cellsX - 1);
        int cz = Math.Clamp((int)MathF.Floor(z / CellSizeMetres), 0, _cellsZ - 1);
        return cz * _cellsX + cx;
    }

    /// <summary>
    /// One of the cell's casters appeared, changed or vanished: rebuild it soon. The culling box widens back to the whole
    /// cell, so a caster added outside the old blobs is not culled away before the re-bake (W8 review N2).
    /// </summary>
    public void MarkDirty(int cell)
    {
        var c = _cells[cell];
        c.Dirty = true;
        c.Bounds = c.FullBounds;
    }

    /// <summary>Bakes every dirty cell now (loading screen), with the down-light offset of <paramref name="lighting"/>.</summary>
    public void BakeAll(in LightingState lighting)
    {
        var offset = OffsetFor(lighting);
        for (int i = 0; i < _cells.Length; i++)
        {
            if (_cells[i].Dirty || !_cells[i].Built)
                Rebuild(i, _cells[i], offset);
        }
    }

    /// <summary>Culling box of an unbuilt cell: its square from the lowest to the highest sampled ground, with slack.</summary>
    private BoundingBox GroundBounds(int cx, int cz)
    {
        float x0 = cx * CellSizeMetres, z0 = cz * CellSizeMetres;
        float lo = float.MaxValue, hi = float.MinValue;
        for (float z = z0; z <= z0 + CellSizeMetres + 0.01f; z += BoundsSampleStepMetres)
        for (float x = x0; x <= x0 + CellSizeMetres + 0.01f; x += BoundsSampleStepMetres)
        {
            float h = _groundHeight(x, z);
            lo = MathF.Min(lo, h);
            hi = MathF.Max(hi, h);
        }
        return new BoundingBox(
            new Vector3(x0, lo - BoundsSlackMetres, z0),
            new Vector3(x0 + CellSizeMetres, hi + BoundsSlackMetres, z0 + CellSizeMetres));
    }

    /// <summary>The down-light offset of a blob for this frame's light: <see cref="SunOffsetMetres"/> away from the light.</summary>
    public static Vector2 OffsetFor(in LightingState lighting)
    {
        var flat = new Vector2(lighting.LightDirection.X, lighting.LightDirection.Z);
        return flat.LengthSquared() > 1e-8f ? -Vector2.Normalize(flat) * SunOffsetMetres : Vector2.Zero;
    }

    public void Draw(TopDownCamera cam, in LightingState lighting)
    {
        var offset = OffsetFor(lighting);
        _effect.World = Matrix.Identity;
        _effect.View = cam.View;
        _effect.Projection = cam.Projection;
        _effect.FogColor = lighting.FogColor;
        _effect.FogStart = lighting.FogStart;
        _effect.FogEnd = lighting.FogEnd;
        _effect.Alpha = lighting.ShadowOpacity;

        _device.BlendState = BlendState.AlphaBlend;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.RasterizerState = RasterizerState.CullCounterClockwise;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        var pass = _effect.CurrentTechnique.Passes[0];

        RebuildNearestStale(cam, offset);

        for (int i = 0; i < _cells.Length; i++)
        {
            var cell = _cells[i];
            if (cell.PrimitiveCount == 0 || cam.Frustum.Contains(cell.Bounds) == ContainmentType.Disjoint)
                continue;

            _device.SetVertexBuffer(cell.Vb);
            _device.Indices = cell.Ib;
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, cell.PrimitiveCount);
        }
    }

    /// <summary>
    /// Re-bakes up to <see cref="MaxRebuildsPerFrame"/> visible cells that are dirty or baked for a light that has since
    /// turned, nearest the camera focus first; the others keep their previous mesh until their turn.
    /// </summary>
    private void RebuildNearestStale(TopDownCamera cam, Vector2 offset)
    {
        for (int budget = 0; budget < MaxRebuildsPerFrame; budget++)
        {
            int best = -1;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _cells.Length; i++)
            {
                var cell = _cells[i];
                bool stale = cell.Dirty || !cell.Built
                    || (cell.PrimitiveCount > 0 && Vector2.DistanceSquared(cell.BakedOffset, offset) > OffsetRebakeMetres * OffsetRebakeMetres);
                if (!stale || cam.Frustum.Contains(cell.Bounds) == ContainmentType.Disjoint)
                    continue;
                var centre = (cell.FullBounds.Min + cell.FullBounds.Max) * 0.5f;
                float dx = centre.X - cam.Target.X, dz = centre.Z - cam.Target.Z;
                float distSq = dx * dx + dz * dz;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = i;
                }
            }
            if (best < 0)
                return;
            Rebuild(best, _cells[best], offset);
        }
    }

    private void Rebuild(int index, Cell cell, Vector2 offset)
    {
        cell.Dirty = false;
        cell.Built = true;
        cell.BakedOffset = offset;
        _blobs.Clear();
        _collectCasters(index, _blobs);
        _vertCount = 0;
        _indexCount = 0;

        var colour = Color.Black * BlobOpacity;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (int b = 0; b < _blobs.Count; b++)
        {
            var blob = _blobs[b];
            int n = Math.Clamp((int)MathF.Ceiling(2f * MathF.Max(blob.RadiusX, blob.RadiusZ) / GridStepMetres), MinGridCells, MaxGridCells);
            int side = n + 1;
            if (_vertCount + side * side > short.MaxValue)
                break;
            EnsureCapacity(_vertCount + side * side, _indexCount + n * n * 6);

            int start = _vertCount;
            float x0 = blob.Centre.X + offset.X - blob.RadiusX;
            float z0 = blob.Centre.Z + offset.Y - blob.RadiusZ;
            for (int r = 0; r <= n; r++)
            for (int c = 0; c <= n; c++)
            {
                float u = c / (float)n, v = r / (float)n;
                float x = x0 + u * 2f * blob.RadiusX;
                float z = z0 + v * 2f * blob.RadiusZ;
                var p = new Vector3(x, _groundHeight(x, z) + LiftMetres, z);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                _verts[_vertCount++] = new VertexPositionColorTexture(p, colour, new Vector2(u, v));
            }

            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                short tl = (short)(start + r * side + c);
                short tr = (short)(tl + 1);
                short bl = (short)(tl + side);
                short br = (short)(bl + 1);
                _indices[_indexCount++] = tl; _indices[_indexCount++] = tr; _indices[_indexCount++] = br;
                _indices[_indexCount++] = tl; _indices[_indexCount++] = br; _indices[_indexCount++] = bl;
            }
        }

        cell.PrimitiveCount = _indexCount / 3;
        if (cell.PrimitiveCount == 0)
        {
            cell.Bounds = cell.FullBounds;
            return;
        }

        cell.Bounds = new BoundingBox(min, max);
        if (cell.Vb is null || cell.VertexCapacity < _vertCount)
        {
            cell.Vb?.Dispose();
            cell.VertexCapacity = _vertCount + _vertCount / 4;
            cell.Vb = new VertexBuffer(_device, VertexPositionColorTexture.VertexDeclaration, cell.VertexCapacity, BufferUsage.WriteOnly);
        }
        if (cell.Ib is null || cell.IndexCapacity < _indexCount)
        {
            cell.Ib?.Dispose();
            cell.IndexCapacity = _indexCount + _indexCount / 4;
            cell.Ib = new IndexBuffer(_device, IndexElementSize.SixteenBits, cell.IndexCapacity, BufferUsage.WriteOnly);
        }
        cell.Vb.SetData(_verts, 0, _vertCount);
        cell.Ib.SetData(_indices, 0, _indexCount);
    }

    private void EnsureCapacity(int vertices, int indices)
    {
        if (_verts.Length < vertices)
            Array.Resize(ref _verts, Math.Max(vertices, _verts.Length * 2));
        if (_indices.Length < indices)
            Array.Resize(ref _indices, Math.Max(indices, _indices.Length * 2));
    }

    public void Dispose()
    {
        foreach (var cell in _cells)
        {
            cell.Vb?.Dispose();
            cell.Ib?.Dispose();
        }
        _effect.Dispose();
        _disc.Dispose();
    }
}
