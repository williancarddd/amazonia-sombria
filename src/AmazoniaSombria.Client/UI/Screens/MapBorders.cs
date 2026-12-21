using AmazoniaSombria.Core.World;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>Kind of border line on the world chart.</summary>
public enum MapBorderKind
{
    /// <summary>Edge between two regions.</summary>
    Shared,

    /// <summary>Edge of the world (a region on one side only).</summary>
    Outer,
}

/// <summary>Axis-aligned border run in world metres; <see cref="Vertical"/> runs along z at x = <see cref="Fixed"/>.</summary>
public readonly record struct MapBorderSegment(bool Vertical, float Fixed, float Start, float End, MapBorderKind Kind)
{
    public float Length => End - Start;
}

/// <summary>
/// Turns the region rectangles of the <see cref="WorldLayout"/> into the set of border lines to draw, each stretch
/// exactly once: two regions sharing an edge produce one line, not two overlapping ones, and every run is split where
/// the regions on either side change. Drawing these with one stroke gives the same border everywhere on the chart.
/// </summary>
public static class MapBorders
{
    private const float Epsilon = 0.01f;

    public static IReadOnlyList<MapBorderSegment> Compute(IReadOnlyList<RegionLayout> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        var result = new List<MapBorderSegment>();
        CollectAxis(regions, vertical: true, result);
        CollectAxis(regions, vertical: false, result);
        return result;
    }

    private static void CollectAxis(IReadOnlyList<RegionLayout> regions, bool vertical, List<MapBorderSegment> result)
    {
        // Every distinct line position (x for vertical edges, z for horizontal ones).
        var lines = new List<float>();
        foreach (var region in regions)
        {
            AddDistinct(lines, vertical ? region.Bounds.X : region.Bounds.Z);
            AddDistinct(lines, vertical ? region.Bounds.MaxX : region.Bounds.MaxZ);
        }
        lines.Sort();

        var cuts = new List<float>();
        foreach (float line in lines)
        {
            // Break points along this line: every start/end of a region edge lying on it.
            cuts.Clear();
            foreach (var region in regions)
            {
                if (!LiesOn(region.Bounds, vertical, line))
                    continue;
                AddDistinct(cuts, vertical ? region.Bounds.Z : region.Bounds.X);
                AddDistinct(cuts, vertical ? region.Bounds.MaxZ : region.Bounds.MaxX);
            }
            cuts.Sort();

            MapBorderSegment? open = null;
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                float a = cuts[i];
                float b = cuts[i + 1];
                float mid = (a + b) * 0.5f;
                // A stretch is a border only where some region actually has an edge on it: a line through the
                // middle of a region that spans it (cut points borrowed from other regions) is not.
                MapBorderKind? kind = null;
                if (HasEdgeCovering(regions, vertical, line, mid))
                {
                    bool before = HasRegion(regions, vertical, line, mid, side: -1);
                    bool after = HasRegion(regions, vertical, line, mid, side: +1);
                    kind = before && after ? MapBorderKind.Shared : MapBorderKind.Outer;
                }

                if (open is { } current && (kind != current.Kind || MathF.Abs(current.End - a) > Epsilon))
                {
                    result.Add(current);
                    open = null;
                }

                if (kind is { } k)
                    open = open is { } run ? run with { End = b } : new MapBorderSegment(vertical, line, a, b, k);
            }

            if (open is { } last)
                result.Add(last);
        }
    }

    /// <summary>True when one of the region's edges along the axis lies on <paramref name="line"/>.</summary>
    private static bool LiesOn(WorldRect bounds, bool vertical, float line) => vertical
        ? MathF.Abs(bounds.X - line) < Epsilon || MathF.Abs(bounds.MaxX - line) < Epsilon
        : MathF.Abs(bounds.Z - line) < Epsilon || MathF.Abs(bounds.MaxZ - line) < Epsilon;

    /// <summary>Whether some region has an edge on <paramref name="line"/> that covers <paramref name="along"/>.</summary>
    private static bool HasEdgeCovering(IReadOnlyList<RegionLayout> regions, bool vertical, float line, float along)
    {
        foreach (var region in regions)
        {
            var b = region.Bounds;
            if (!LiesOn(b, vertical, line))
                continue;
            bool covers = vertical ? along > b.Z && along < b.MaxZ : along > b.X && along < b.MaxX;
            if (covers)
                return true;
        }
        return false;
    }

    /// <summary>Whether a region covers the point just before (−1) or just after (+1) <paramref name="line"/> at <paramref name="along"/>.</summary>
    private static bool HasRegion(IReadOnlyList<RegionLayout> regions, bool vertical, float line, float along, int side)
    {
        float probe = line + side * 0.5f;
        foreach (var region in regions)
        {
            bool inside = vertical
                ? region.Bounds.Contains(probe, along)
                : region.Bounds.Contains(along, probe);
            if (inside)
                return true;
        }
        return false;
    }

    private static void AddDistinct(List<float> values, float value)
    {
        foreach (float existing in values)
        {
            if (MathF.Abs(existing - value) < Epsilon)
                return;
        }
        values.Add(value);
    }
}
