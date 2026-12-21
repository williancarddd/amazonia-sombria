using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Water surface height per 1 m cell, rasterized once from the layout's water bodies and rivers.
/// Water depth at a point = surface − terrain height (0 when dry). Used by wading (GDD Bloco 1 "Água") and footsteps.
/// </summary>
public sealed class WaterSurfaceGrid
{
    private readonly float[] _surface; // NaN = no water in the cell

    private WaterSurfaceGrid(int width, int depth, float[] surface)
    {
        Width = width;
        Depth = depth;
        _surface = surface;
    }

    public int Width { get; }
    public int Depth { get; }

    /// <param name="reachMeters">
    /// Extra band around every water body and river that also carries its surface, so a seasonal flood can spread
    /// past the authored outline. Depth there is still surface − ground, i.e. 0 wherever the bank is higher.
    /// </param>
    public static WaterSurfaceGrid Build(int width, int depth, IReadOnlyList<WaterBodyLayout> bodies, IReadOnlyList<RiverLayout> rivers,
        float reachMeters = 0f)
    {
        var surface = new float[width * depth];
        var reach = new float[width * depth]; // flood band: only fills cells no water body or river covers
        Array.Fill(surface, float.NaN);
        Array.Fill(reach, float.NaN);

        foreach (var body in bodies)
        {
            var b = body.Shape.Bounds;
            for (int z = Math.Max(0, (int)(b.Z - reachMeters)); z <= Math.Min(depth - 1, (int)(b.MaxZ + reachMeters)); z++)
            {
                for (int x = Math.Max(0, (int)(b.X - reachMeters)); x <= Math.Min(width - 1, (int)(b.MaxX + reachMeters)); x++)
                {
                    float px = x + 0.5f, pz = z + 0.5f;
                    if (body.Shape.Contains(px, pz))
                        Raise(surface, z * width + x, body.SurfaceY);
                    else if (reachMeters > 0f && DistanceToOutline(body.Shape.Outline, px, pz) <= reachMeters)
                        Raise(reach, z * width + x, body.SurfaceY);
                }
            }
        }

        foreach (var river in rivers)
        {
            for (int s = 0; s + 1 < river.Points.Count; s++)
            {
                var a = river.Points[s];
                var c = river.Points[s + 1];
                float half = MathF.Max(a.WidthMeters, c.WidthMeters) / 2f + reachMeters;
                int x0 = Math.Max(0, (int)(MathF.Min(a.Position.X, c.Position.X) - half));
                int x1 = Math.Min(width - 1, (int)(MathF.Max(a.Position.X, c.Position.X) + half) + 1);
                int z0 = Math.Max(0, (int)(MathF.Min(a.Position.Y, c.Position.Y) - half));
                int z1 = Math.Min(depth - 1, (int)(MathF.Max(a.Position.Y, c.Position.Y) + half) + 1);
                var ab = c.Position - a.Position;
                float len2 = MathF.Max(ab.LengthSquared(), 1e-6f);
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, z + 0.5f);
                        float t = Math.Clamp(Vector2.Dot(p - a.Position, ab) / len2, 0f, 1f);
                        float halfWidth = MathHelper.Lerp(a.WidthMeters, c.WidthMeters, t) / 2f;
                        float dist = Vector2.Distance(p, a.Position + ab * t);
                        float level = MathHelper.Lerp(a.SurfaceY, c.SurfaceY, t);
                        if (dist <= halfWidth)
                            Raise(surface, z * width + x, level);
                        else if (dist <= halfWidth + reachMeters)
                            Raise(reach, z * width + x, level);
                    }
                }
            }
        }

        for (int k = 0; k < surface.Length; k++)
        {
            if (float.IsNaN(surface[k]))
                surface[k] = reach[k];
        }
        return new WaterSurfaceGrid(width, depth, surface);
    }

    /// <summary>Water surface height at a point, or null when the cell has no water.</summary>
    public float? SurfaceAt(float x, float z)
    {
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        if (ix < 0 || iz < 0 || ix >= Width || iz >= Depth)
            return null;
        float s = _surface[iz * Width + ix];
        return float.IsNaN(s) ? null : s;
    }

    private static float DistanceToOutline(IReadOnlyList<Vector2> outline, float x, float z)
    {
        var p = new Vector2(x, z);
        float best = float.MaxValue;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            var a = outline[j];
            var ab = outline[i] - a;
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
            best = MathF.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }

    // Where two water shapes overlap (river mouth into a pool), the higher surface wins: no hidden holes.
    private static void Raise(float[] surface, int k, float value)
    {
        if (float.IsNaN(surface[k]) || value > surface[k])
            surface[k] = value;
    }
}
