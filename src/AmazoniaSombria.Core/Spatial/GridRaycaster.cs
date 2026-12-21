using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Spatial;

/// <summary>
/// Segment queries against the static blockers stored in an <see cref="ISpatialQuery"/> (§4.4: the single
/// owner of "what stands between these two points?"). Audio occlusion today, perception line-of-sight
/// later; neither walks blocker lists on its own.
///
/// Exact slab intersection, not point sampling: a 0.7 m trunk is never stepped over, which point sampling
/// along a 30 m segment does almost every time.
/// </summary>
public static class GridRaycaster
{
    /// <summary>Finds the first intersection with a Tiled outline in the XZ plane.</summary>
    public static bool TryHitOutline(Vector2 a, Vector2 b, WorldShape shape, out float hitT, bool includeBoundary = true)
    {
        hitT = float.PositiveInfinity;
        var bounds = shape.Bounds;
        if (MathF.Max(a.X, b.X) < bounds.X || MathF.Min(a.X, b.X) > bounds.MaxX ||
            MathF.Max(a.Y, b.Y) < bounds.Z || MathF.Min(a.Y, b.Y) > bounds.MaxZ)
            return false;

        var points = shape.Outline;
        if (points.Count < 3)
            return false;

        if (includeBoundary && shape.Contains(a.X, a.Y))
        {
            hitT = 0f;
            return true;
        }

        Vector2 direction = b - a;
        for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
        {
            Vector2 edge = points[i] - points[j];
            Vector2 offset = points[j] - a;
            float cross = Cross(direction, edge);
            if (cross == 0f)
            {
                if (includeBoundary && Cross(offset, direction) == 0f)
                {
                    float lengthSquared = direction.LengthSquared();
                    if (lengthSquared > 0f)
                    {
                        float start = Vector2.Dot(offset, direction) / lengthSquared;
                        float end = Vector2.Dot(points[i] - a, direction) / lengthSquared;
                        if (MathF.Max(start, end) >= 0f && MathF.Min(start, end) <= 1f)
                            hitT = MathF.Min(hitT, MathF.Max(0f, MathF.Min(start, end)));
                    }
                }
                continue;
            }

            float t = Cross(offset, edge) / cross;
            float u = Cross(offset, direction) / cross;
            bool crosses = includeBoundary
                ? t >= 0f && t <= 1f && u >= 0f && u <= 1f
                : t > 0f && t < 1f && u > 0f && u < 1f;
            if (crosses)
            {
                hitT = MathF.Min(hitT, t);
                if (!includeBoundary)
                    return true;
            }
        }
        return hitT <= 1f;
    }

    private static float Cross(Vector2 u, Vector2 v) => u.X * v.Y - u.Y * v.X;

    /// <summary>Overlapping intervals considered per query. Past this the segment is obstructed enough for any caller.</summary>
    private const int MaxIntervals = 48;

    /// <summary>
    /// Metres of the segment <paramref name="from"/> → <paramref name="to"/> that run inside static
    /// blockers. Overlapping boxes are merged, so a cluster of props never counts the same metre twice.
    /// </summary>
    public static float BlockedLength(ISpatialQuery spatial, Vector3 from, Vector3 to)
    {
        ArgumentNullException.ThrowIfNull(spatial);

        var direction = to - from;
        float length = direction.Length();
        if (length <= 1e-3f)
            return 0f;

        var mid = (from + to) * 0.5f;
        var blockers = spatial.QueryStaticBlockersNear(mid.X, mid.Z, length * 0.5f + 1f);
        if (blockers.Count == 0)
            return 0f;

        Span<float> entry = stackalloc float[MaxIntervals];
        Span<float> exit = stackalloc float[MaxIntervals];
        int count = 0;

        for (int i = 0; i < blockers.Count && count < MaxIntervals; i++)
        {
            if (!Overlap(from, direction, blockers[i], out float enterT, out float exitT))
                continue;

            // Keep the list sorted by entry point while inserting: at most a few dozen short intervals.
            int slot = count;
            while (slot > 0 && entry[slot - 1] > enterT)
            {
                entry[slot] = entry[slot - 1];
                exit[slot] = exit[slot - 1];
                slot--;
            }
            entry[slot] = enterT;
            exit[slot] = exitT;
            count++;
        }

        if (count == 0)
            return 0f;

        float covered = 0f;
        float runStart = entry[0];
        float runEnd = exit[0];
        for (int i = 1; i < count; i++)
        {
            if (entry[i] <= runEnd)
            {
                runEnd = MathF.Max(runEnd, exit[i]);
                continue;
            }

            covered += runEnd - runStart;
            runStart = entry[i];
            runEnd = exit[i];
        }
        covered += runEnd - runStart;

        return covered * length;
    }

    /// <summary>Returns the first contact with the live world blockers along a segment.</summary>
    public static bool TryGetFirstHit(ISpatialQuery spatial, Vector3 from, Vector3 to, out float hitT)
    {
        var direction = to - from;
        var mid = (from + to) * 0.5f;
        var blockers = spatial.QueryStaticBlockersNear(mid.X, mid.Z, direction.Length() * 0.5f);
        hitT = float.PositiveInfinity;
        for (int i = 0; i < blockers.Count; i++)
        {
            if (Overlap(from, direction, blockers[i], out float enter, out _, includeTouch: true))
                hitT = MathF.Min(hitT, enter);
        }
        return hitT <= 1f;
    }

    /// <summary>Share of the segment that runs inside static blockers, in [0,1].</summary>
    public static float BlockedFraction(ISpatialQuery spatial, Vector3 from, Vector3 to)
    {
        float length = Vector3.Distance(from, to);
        return length <= 1e-3f ? 0f : MathHelper.Clamp(BlockedLength(spatial, from, to) / length, 0f, 1f);
    }

    /// <summary>True when any blocker stands on the straight line between the two points.</summary>
    public static bool IsSegmentBlocked(ISpatialQuery spatial, Vector3 from, Vector3 to) =>
        BlockedLength(spatial, from, to) > 0f;

    /// <summary>
    /// Slab method: the parametric interval [0,1] of the segment that lies inside <paramref name="box"/>.
    /// </summary>
    private static bool Overlap(Vector3 origin, Vector3 direction, BoundingBox box, out float enterT, out float exitT, bool includeTouch = false)
    {
        enterT = 0f;
        exitT = 1f;

        return Slab(origin.X, direction.X, box.Min.X, box.Max.X, ref enterT, ref exitT)
            && Slab(origin.Y, direction.Y, box.Min.Y, box.Max.Y, ref enterT, ref exitT)
            && Slab(origin.Z, direction.Z, box.Min.Z, box.Max.Z, ref enterT, ref exitT)
            && (includeTouch || exitT > enterT);
    }

    private static bool Slab(float origin, float direction, float min, float max, ref float enterT, ref float exitT)
    {
        if (MathF.Abs(direction) < 1e-6f)
            return origin >= min && origin <= max; // parallel to the slab: either always inside it or never

        float near = (min - origin) / direction;
        float far = (max - origin) / direction;
        if (near > far)
            (near, far) = (far, near);

        enterT = MathF.Max(enterT, near);
        exitT = MathF.Min(exitT, far);
        return exitT >= enterT;
    }
}
