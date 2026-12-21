using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Downstream direction of the nearest river per 1 m cell, rasterized once from the layout's rivers. Turns the
/// "which way does the water run here" query into an array read instead of a scan over every river segment of the
/// world (the water mask asks it for tens of thousands of texels at a time).
/// </summary>
/// <remarks>
/// A cell carries the direction of the closest segment whose band (<c>width × <see cref="BandWidthFactor"/> +
/// <see cref="BandMarginMeters"/></c>) covers it, and zero elsewhere. Directions are stored as two signed bytes per
/// cell (≈ 0.6 MB for the 640 × 480 m world), plenty for a flow hint.
/// </remarks>
public sealed class RiverFlowGrid
{
    public const float BandWidthFactor = 0.65f;
    public const float BandMarginMeters = 2.5f;

    private readonly sbyte[] _flow; // x, z interleaved, scaled by 127

    private RiverFlowGrid(int width, int depth, sbyte[] flow)
    {
        Width = width;
        Depth = depth;
        _flow = flow;
    }

    public int Width { get; }
    public int Depth { get; }

    public static RiverFlowGrid Build(int width, int depth, IReadOnlyList<RiverLayout> rivers)
    {
        var flow = new sbyte[width * depth * 2];
        var best = new float[width * depth];
        Array.Fill(best, float.MaxValue);

        foreach (var river in rivers)
        {
            for (int s = 0; s + 1 < river.Points.Count; s++)
            {
                var a = river.Points[s];
                var c = river.Points[s + 1];
                var ab = c.Position - a.Position;
                float lenSq = ab.LengthSquared();
                if (lenSq < 1e-6f)
                    continue;
                var dir = ab / MathF.Sqrt(lenSq);
                sbyte dx = (sbyte)MathF.Round(dir.X * 127f);
                sbyte dz = (sbyte)MathF.Round(dir.Y * 127f);

                float reach = MathF.Max(a.WidthMeters, c.WidthMeters) * BandWidthFactor + BandMarginMeters;
                int x0 = Math.Max(0, (int)(MathF.Min(a.Position.X, c.Position.X) - reach));
                int x1 = Math.Min(width - 1, (int)(MathF.Max(a.Position.X, c.Position.X) + reach) + 1);
                int z0 = Math.Max(0, (int)(MathF.Min(a.Position.Y, c.Position.Y) - reach));
                int z1 = Math.Min(depth - 1, (int)(MathF.Max(a.Position.Y, c.Position.Y) + reach) + 1);
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(x + 0.5f, z + 0.5f);
                        float t = Math.Clamp(Vector2.Dot(p - a.Position, ab) / lenSq, 0f, 1f);
                        float distSq = Vector2.DistanceSquared(p, a.Position + ab * t);
                        float band = MathHelper.Lerp(a.WidthMeters, c.WidthMeters, t) * BandWidthFactor + BandMarginMeters;
                        int k = z * width + x;
                        if (distSq <= band * band && distSq < best[k])
                        {
                            best[k] = distSq;
                            flow[k * 2] = dx;
                            flow[k * 2 + 1] = dz;
                        }
                    }
                }
            }
        }
        return new RiverFlowGrid(width, depth, flow);
    }

    /// <summary>Unit downstream direction at a point (Vector2.Y is world Z), or zero away from rivers.</summary>
    public Vector2 FlowAt(float x, float z)
    {
        int ix = (int)MathF.Floor(x);
        int iz = (int)MathF.Floor(z);
        if (ix < 0 || iz < 0 || ix >= Width || iz >= Depth)
            return Vector2.Zero;
        int k = (iz * Width + ix) * 2;
        return new Vector2(_flow[k] / 127f, _flow[k + 1] / 127f);
    }
}
