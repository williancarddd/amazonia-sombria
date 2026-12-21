using AmazoniaSombria.Client.Rendering.Water;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Builds the water meshes (§8.20.6) from the terrain's <c>WaterSurfaceGrid</c>: one mesh per 32 m block holding the
/// quads where water can appear at the season's peak, with the river flow, the rapids and the edge fade per vertex.
/// <see cref="WaterRenderer"/> draws them in the Water pass (R7-12). It also keeps the smoothed water-level grid the
/// terrain colour samples for wet banks and submerged beds (<see cref="TrySampleSmoothed"/>).
/// </summary>
internal sealed class WaterMeshBuilder : IDisposable
{
    private readonly GraphicsDevice _device;
    private readonly WorldLayout _layout;
    private readonly TerrainField _terrain;
    private readonly List<WaterMeshData> _meshes = new();
    private float[] _smoothedCorners = [];
    private int _cornerStride;

    public WaterMeshBuilder(GraphicsDevice device, WorldLayout layout, TerrainField terrain)
    {
        _device = device;
        _layout = layout;
        _terrain = terrain;
    }

    /// <summary>The meshes built by <see cref="Build"/>.</summary>
    public IReadOnlyList<WaterMeshData> Meshes => _meshes;

    /// <summary>Samples, dilates and smooths the water level at every 1 m corner, then meshes it block by block.</summary>
    public void Build()
    {
        int width = (int)_layout.Width;
        int depth = (int)_layout.Depth;
        int stride = width + 1;
        int cornerCount = stride * (depth + 1);
        var waterY = new float[cornerCount];
        Array.Fill(waterY, float.NaN);

        // 1. Sample water elevation at each 1 m vertex corner from the 4 touching WaterSurfaceGrid cells.
        for (int vz = 0; vz <= depth; vz++)
        for (int vx = 0; vx <= width; vx++)
        {
            float sum = 0f;
            int cnt = 0;
            for (int dz = -1; dz <= 0; dz++)
            for (int dx = -1; dx <= 0; dx++)
            {
                if (_terrain.GetWaterSurface(vx + dx + 0.5f, vz + dz + 0.5f) is { } s)
                {
                    sum += s;
                    cnt++;
                }
            }
            if (cnt > 0)
                waterY[vz * stride + vx] = sum / cnt;
        }

        // 2. Dilate 2 vertices outward into dry banks so the water sheet cleanly tucks beneath the rising
        //    terrain triangles and crosses depth == 0 smoothly inside a quad (no jagged 1 m boundary gaps).
        var scratch = new float[cornerCount];
        for (int pass = 0; pass < 2; pass++)
        {
            Array.Copy(waterY, scratch, cornerCount);
            for (int vz = 0; vz <= depth; vz++)
            for (int vx = 0; vx <= width; vx++)
            {
                int idx = vz * stride + vx;
                if (!float.IsNaN(waterY[idx]))
                    continue;
                float sum = 0f;
                int cnt = 0;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = vx + dx, nz = vz + dz;
                    if (nx < 0 || nz < 0 || nx > width || nz > depth) continue;
                    float nv = waterY[nz * stride + nx];
                    if (!float.IsNaN(nv))
                    {
                        sum += nv;
                        cnt++;
                    }
                }
                if (cnt > 0)
                    scratch[idx] = sum / cnt;
            }
            (waterY, scratch) = (scratch, waterY);
        }

        // 3. Smooth river-to-pool junctions (3 passes of weighted 3x3 smoothing over valid water corners).
        for (int pass = 0; pass < 3; pass++)
        {
            Array.Copy(waterY, scratch, cornerCount);
            for (int vz = 1; vz < depth; vz++)
            for (int vx = 1; vx < width; vx++)
            {
                int idx = vz * stride + vx;
                float center = waterY[idx];
                if (float.IsNaN(center))
                    continue;
                float sum = center * 4f;
                float wsum = 4f;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    float nv = waterY[(vz + dz) * stride + (vx + dx)];
                    if (float.IsNaN(nv)) continue;
                    float w = (dx == 0 || dz == 0) ? 2f : 1f;
                    sum += nv * w;
                    wsum += w;
                }
                scratch[idx] = sum / wsum;
            }
            (waterY, scratch) = (scratch, waterY);
        }

        _smoothedCorners = waterY;
        _cornerStride = stride;

        // Precompute river segment bounding boxes for fast flow queries at water corners.
        var riverSegs = new List<(Vector2 A, Vector2 B, Vector2 Flow, float HalfW, float MinX, float MaxX, float MinZ, float MaxZ)>();
        foreach (var river in _layout.Rivers)
        {
            var pts = river.Points;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var a = pts[i].Position;
                var b = pts[i + 1].Position;
                var ab = b - a;
                float len = ab.Length();
                if (len < 1e-4f) continue;
                float halfW = MathF.Max(pts[i].WidthMeters, pts[i + 1].WidthMeters) * 0.65f + 3f;
                riverSegs.Add((a, b, ab / len, halfW,
                    MathF.Min(a.X, b.X) - halfW, MathF.Max(a.X, b.X) + halfW,
                    MathF.Min(a.Y, b.Y) - halfW, MathF.Max(a.Y, b.Y) + halfW));
            }
        }

        float swing = _terrain.MaxSeasonWaterOffset;
        int chunksX = (int)MathF.Ceiling(_layout.Width / TerrainMeshBuilder.ChunkSizeMeters);
        int chunksZ = (int)MathF.Ceiling(_layout.Depth / TerrainMeshBuilder.ChunkSizeMeters);
        var verts = new List<WaterVertex>(1089);
        var indices = new List<short>(6144);
        var remap = new int[(TerrainMeshBuilder.ChunkQuads + 1) * (TerrainMeshBuilder.ChunkQuads + 1)];

        for (int cz = 0; cz < chunksZ; cz++)
        for (int cx = 0; cx < chunksX; cx++)
        {
            int x0 = cx * TerrainMeshBuilder.ChunkQuads;
            int z0 = cz * TerrainMeshBuilder.ChunkQuads;
            int xMax = Math.Min(x0 + TerrainMeshBuilder.ChunkQuads, width);
            int zMax = Math.Min(z0 + TerrainMeshBuilder.ChunkQuads, depth);
            int localW = xMax - x0 + 1;

            verts.Clear();
            indices.Clear();
            Array.Fill(remap, -1);

            for (int vz = z0; vz < zMax; vz++)
            for (int vx = x0; vx < xMax; vx++)
            {
                float y00 = waterY[vz * stride + vx];
                float y10 = waterY[vz * stride + (vx + 1)];
                float y01 = waterY[(vz + 1) * stride + vx];
                float y11 = waterY[(vz + 1) * stride + (vx + 1)];
                if (float.IsNaN(y00) || float.IsNaN(y10) || float.IsNaN(y01) || float.IsNaN(y11))
                    continue;

                // Keep any quad where water can appear at peak Cheia (skip completely dry high-bank quads).
                float g00 = _terrain.GetGroundHeight(vx, vz);
                float g10 = _terrain.GetGroundHeight(vx + 1, vz);
                float g01 = _terrain.GetGroundHeight(vx, vz + 1);
                float g11 = _terrain.GetGroundHeight(vx + 1, vz + 1);
                float maxDepth = MathF.Max(
                    MathF.Max(y00 - g00, y10 - g10),
                    MathF.Max(y01 - g01, y11 - g11)) + swing;
                if (maxDepth < -0.15f)
                    continue;

                short tl = GetOrAddWaterCorner(vx, vz, x0, z0, localW, y00, g00);
                short tr = GetOrAddWaterCorner(vx + 1, vz, x0, z0, localW, y10, g10);
                short bl = GetOrAddWaterCorner(vx, vz + 1, x0, z0, localW, y01, g01);
                short br = GetOrAddWaterCorner(vx + 1, vz + 1, x0, z0, localW, y11, g11);

                // Exact same diagonal split as TerrainMeshBuilder.Build() so depth interpolation matches the terrain 1:1.
                indices.Add(tl); indices.Add(tr); indices.Add(bl);
                indices.Add(tr); indices.Add(br); indices.Add(bl);
            }

            if (indices.Count > 0)
                AddWaterMesh(verts, indices);
        }

        short GetOrAddWaterCorner(int vx, int vz, int x0, int z0, int localW, float wy, float gy)
        {
            int localIdx = (vz - z0) * localW + (vx - x0);
            int existing = remap[localIdx];
            if (existing >= 0)
                return (short)existing;

            // Steep water-surface slope indicates rapids / waterfalls.
            float yL = vx > 0 && !float.IsNaN(waterY[vz * stride + (vx - 1)]) ? waterY[vz * stride + (vx - 1)] : wy;
            float yR = vx < width && !float.IsNaN(waterY[vz * stride + (vx + 1)]) ? waterY[vz * stride + (vx + 1)] : wy;
            float yD = vz > 0 && !float.IsNaN(waterY[(vz - 1) * stride + vx]) ? waterY[(vz - 1) * stride + vx] : wy;
            float yU = vz < depth && !float.IsNaN(waterY[(vz + 1) * stride + vx]) ? waterY[(vz + 1) * stride + vx] : wy;
            float slope = MathF.Sqrt((yR - yL) * (yR - yL) + (yU - yD) * (yU - yD)) * 0.5f;
            float falls = Math.Clamp((slope - 0.14f) / 0.34f, 0f, 1f);

            var flow = Vector2.Zero;
            float bestDistSq = float.MaxValue;
            var p = new Vector2(vx, vz);
            for (int s = 0; s < riverSegs.Count; s++)
            {
                var seg = riverSegs[s];
                if (vx < seg.MinX || vx > seg.MaxX || vz < seg.MinZ || vz > seg.MaxZ) continue;
                var ab = seg.B - seg.A;
                float t = Math.Clamp(Vector2.Dot(p - seg.A, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
                float d2 = Vector2.DistanceSquared(p, seg.A + ab * t);
                if (d2 <= seg.HalfW * seg.HalfW && d2 < bestDistSq)
                {
                    bestDistSq = d2;
                    float falloff = 1f - MathF.Sqrt(d2) / seg.HalfW;
                    flow = seg.Flow * Math.Clamp(falloff * 1.6f, 0f, 1f);
                }
            }

            // Edge fade (1 in interior water, 0 on the outermost dilated boundary) so water never ends abruptly in mid-air on flat terrain.
            int validNeighbors = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = vx + dx, nz = vz + dz;
                if (nx >= 0 && nz >= 0 && nx <= width && nz <= depth && !float.IsNaN(waterY[nz * stride + nx]))
                    validNeighbors++;
            }
            float meshEdgeFade = Math.Clamp((validNeighbors - 3f) / 6f, 0f, 1f);

            short newIdx = (short)verts.Count;
            verts.Add(new WaterVertex(
                new Vector3(vx, wy, vz),
                new Vector4(flow.X, flow.Y, 0f, falls),
                new Vector4(gy, 0f, flow.LengthSquared() > 0.01f ? 1f : 0f, meshEdgeFade)));
            remap[localIdx] = newIdx;
            return newIdx;
        }
    }

    private void AddWaterMesh(List<WaterVertex> verts, List<short> idx)
    {
        if (idx.Count == 0)
            return;
        var baseVerts = verts.ToArray();
        float swing = _terrain.MaxSeasonWaterOffset;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var v in baseVerts)
        {
            min = Vector3.Min(min, v.Position);
            max = Vector3.Max(max, v.Position);
        }
        var vb = new VertexBuffer(_device, WaterVertex.Declaration, baseVerts.Length, BufferUsage.WriteOnly);
        vb.SetData(baseVerts);
        var ib = new IndexBuffer(_device, IndexElementSize.SixteenBits, idx.Count, BufferUsage.WriteOnly);
        ib.SetData(idx.ToArray());
        _meshes.Add(new WaterMeshData
        {
            Vb = vb,
            Ib = ib,
            Bounds = new BoundingBox(min - new Vector3(0.5f, 0.5f + swing, 0.5f), max + new Vector3(0.5f, 0.5f + swing, 0.5f)),
            PrimitiveCount = idx.Count / 3,
        });
    }

    public bool TrySampleSmoothed(float x, float z, out float waterY, out float coverage)
    {
        waterY = float.NaN;
        coverage = 0f;
        if (_smoothedCorners.Length == 0)
            return false;

        int maxX = _cornerStride - 1;
        int maxZ = (_smoothedCorners.Length / _cornerStride) - 1;
        int cx = Math.Clamp((int)MathF.Round(x), 0, maxX);
        int cz = Math.Clamp((int)MathF.Round(z), 0, maxZ);

        float sum = 0f;
        float wsum = 0f;
        float totalW = 0f;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            float w = (dx == 0 ? 2f : 1f) * (dz == 0 ? 2f : 1f);
            totalW += w;
            int nx = Math.Clamp(cx + dx, 0, maxX);
            int nz = Math.Clamp(cz + dz, 0, maxZ);
            float v = _smoothedCorners[nz * _cornerStride + nx];
            if (!float.IsNaN(v))
            {
                sum += v * w;
                wsum += w;
            }
        }

        if (wsum <= 0f)
            return false;
        waterY = sum / wsum;
        coverage = wsum / totalW;
        return true;
    }

    public void Dispose()
    {
        foreach (var mesh in _meshes)
            mesh.Dispose();
        _meshes.Clear();
    }
}
