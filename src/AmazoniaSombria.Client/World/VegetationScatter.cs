using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

public enum ScatterLayer
{
    /// <summary>Canopy trees (trunks block movement).</summary>
    Tree,

    /// <summary>Rocks, bushes, ferns and flowers between the trees.</summary>
    Undergrowth,

    /// <summary>Floating plants (water lilies) on water surfaces, from `on_water` areas.</summary>
    Floating,
}

/// <summary>One generated plant: the catalog asset it comes from, where it stands and its random traits.</summary>
public readonly record struct ScatterPoint(string AssetId, ScatterLayer Layer, Vector2 Position, float Scale, float Yaw, float Shade, int VariantRoll);

/// <summary>
/// Deterministic vegetation (§8.20.8): Poisson-disk sampling (Bridson, 2007) inside each ScatterArea with seed
/// = region seed ⊕ hash(area name), plus a thicket along the region-border blockers so a zone edge reads as dense
/// forest. Nothing grows on clear paths, trail or grass ground, riverbeds, in water, on slopes steeper than the prop limit, or near
/// gameplay anchors.
/// </summary>
public static class VegetationScatter
{
    private const int CandidatesPerPoint = 20;
    private const float UndergrowthSpacingMeters = 2.2f;
    private const float ThicketSpacingMeters = 3.2f;
    // Border thicket trees sit a little above the regions' forest scale (the Tiled ScatterAreas of the region maps),
    // so the edge of a region still reads as closed forest.
    private const float ThicketScaleMin = 0.85f;
    private const float ThicketScaleMax = 1.3f;
    private const float AnchorClearanceMeters = 4.5f;
    private const float BridgeClearanceMeters = 2.5f;
    private const float FloatingMinDepthMeters = 0.3f;

    /// <summary>The reusable nature pack also brings the undergrowth mix (rocks, bushes, ferns, flowers).</summary>
    public const string ReusableNaturePack = "nat_reusable_base_pack";

    public static List<ScatterPoint> Generate(WorldLayout layout, TerrainField terrain)
    {
        var anchors = Anchors(layout);
        var points = new List<ScatterPoint>(4096);

        foreach (var area in layout.ScatterAreas)
        {
            if (area.DensityPerSquareMeter <= 0f || area.AssetIds.Count == 0)
                continue;
            var rng = new Random(area.Seed);
            float areaM2 = PolygonArea(area.Shape.Outline);
            int target = (int)(areaM2 * area.DensityPerSquareMeter);
            var layer = area.OnWater ? ScatterLayer.Floating : ScatterLayer.Tree;
            Func<Vector2, bool> valid = area.OnWater
                ? p => CanFloat(p, terrain, anchors)
                : p => CanGrow(p, terrain, anchors, layout.ClearPaths);

            foreach (var p in Poisson(area.Shape, MathF.Max(1f, area.MinSpacingMeters), target, rng, valid))
            {
                if (!KeepNearEdge(area, p))
                    continue;
                points.Add(new ScatterPoint(area.AssetIds[rng.Next(area.AssetIds.Count)], layer, p,
                    Lerp(area.ScaleMin, area.ScaleMax, rng.NextSingle()), rng.NextSingle() * MathHelper.TwoPi,
                    0.82f + rng.NextSingle() * 0.26f, rng.Next()));
            }

            // Areas with the reusable pack also get as many undergrowth plants as trees, packed tighter.
            if (area.OnWater || !area.AssetIds.Contains(ReusableNaturePack))
                continue;
            foreach (var p in Poisson(area.Shape, UndergrowthSpacingMeters, target, rng, valid))
            {
                if (!KeepNearEdge(area, p))
                    continue;
                points.Add(new ScatterPoint(ReusableNaturePack, ScatterLayer.Undergrowth, p, 0.8f + rng.NextSingle() * 0.7f,
                    rng.NextSingle() * MathHelper.TwoPi, 0.82f + rng.NextSingle() * 0.24f, rng.Next()));
            }
        }

        // Border thickets: trees along each blocker strip, so the edge of a region is visibly closed forest.
        var thicketRng = new Random(unchecked((int)0x7A1C_E7E5));
        foreach (var blocker in layout.Blockers)
        {
            var b = blocker.Bounds;
            bool horizontal = b.Width >= b.Depth;
            float length = horizontal ? b.Width : b.Depth;
            for (float s = ThicketSpacingMeters * 0.5f; s < length; s += ThicketSpacingMeters)
            {
                float jitterAlong = (thicketRng.NextSingle() - 0.5f) * 1.4f;
                float across = thicketRng.NextSingle();
                var p = horizontal
                    ? new Vector2(b.X + s + jitterAlong, b.Z + across * b.Depth)
                    : new Vector2(b.X + across * b.Width, b.Z + s + jitterAlong);
                if (!CanGrow(p, terrain, anchors, layout.ClearPaths))
                    continue;
                string asset = AreaAssetAt(layout, p) ?? ReusableNaturePack;
                points.Add(new ScatterPoint(asset, ScatterLayer.Tree, p, Lerp(ThicketScaleMin, ThicketScaleMax, thicketRng.NextSingle()),
                    thicketRng.NextSingle() * MathHelper.TwoPi, 0.78f + thicketRng.NextSingle() * 0.24f, thicketRng.Next()));
            }
        }

        return points;
    }

    /// <summary>
    /// Soft edge (D28, §8.20.8): within <see cref="ScatterAreaLayout.EdgeFalloffMeters"/> of the outline a plant survives
    /// with probability smoothstep(distance / falloff), drawn from a hash of its position and the area seed. Order
    /// independent, so the forest stays deterministic; neighbouring areas overlap in that band and interleave.
    /// </summary>
    private static bool KeepNearEdge(ScatterAreaLayout area, Vector2 p)
    {
        float falloff = area.EdgeFalloffMeters;
        if (falloff <= 0f)
            return true;
        float d = DistanceToOutline(area.Shape.Outline, p);
        if (d >= falloff)
            return true;
        return Hash01(p, area.Seed) < MathHelper.SmoothStep(0f, 1f, d / falloff);
    }

    private static float DistanceToOutline(IReadOnlyList<Vector2> outline, Vector2 p)
    {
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

    private static float Hash01(Vector2 p, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 2654435761u;
            h ^= (uint)(int)MathF.Floor(p.X * 16f) * 2246822519u;
            h ^= (uint)(int)MathF.Floor(p.Y * 16f) * 3266489917u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (h & 0xFFFFFF) / (float)0x1000000;
        }
    }

    /// <summary>
    /// Bridson Poisson-disk sampling over the whole shape (minimum spacing <paramref name="radius"/>), then a seeded
    /// random subset of <paramref name="target"/> valid points: uniform density across the area. (Stopping the
    /// growth at the target instead would fill one patch around the first sample and leave the rest empty.)
    /// </summary>
    private static List<Vector2> Poisson(WorldShape shape, float radius, int target, Random rng, Func<Vector2, bool> valid)
    {
        var result = new List<Vector2>();
        if (target <= 0)
            return result;

        var bounds = shape.Bounds;
        float cell = radius / MathF.Sqrt(2f);
        int gw = Math.Max(1, (int)MathF.Ceiling(bounds.Width / cell));
        int gh = Math.Max(1, (int)MathF.Ceiling(bounds.Depth / cell));
        var grid = new int[gw * gh];
        Array.Fill(grid, -1);
        var samples = new List<Vector2>();
        var active = new List<int>();

        bool Fits(Vector2 p)
        {
            int gx = (int)((p.X - bounds.X) / cell);
            int gz = (int)((p.Y - bounds.Z) / cell);
            for (int z = Math.Max(0, gz - 2); z <= Math.Min(gh - 1, gz + 2); z++)
            for (int x = Math.Max(0, gx - 2); x <= Math.Min(gw - 1, gx + 2); x++)
            {
                int k = grid[z * gw + x];
                if (k >= 0 && Vector2.DistanceSquared(samples[k], p) < radius * radius)
                    return false;
            }
            return true;
        }

        void Insert(Vector2 p)
        {
            samples.Add(p);
            grid[(int)((p.Y - bounds.Z) / cell) * gw + (int)((p.X - bounds.X) / cell)] = samples.Count - 1;
            active.Add(samples.Count - 1);
            // Invalid ground still occupies its disk, so plants keep their spacing around trails and water.
            if (valid(p))
                result.Add(p);
        }

        for (int tries = 0; tries < 200 && samples.Count == 0; tries++)
        {
            var p = new Vector2(bounds.X + rng.NextSingle() * bounds.Width, bounds.Z + rng.NextSingle() * bounds.Depth);
            if (shape.Contains(p.X, p.Y))
                Insert(p);
        }

        while (active.Count > 0)
        {
            int ai = rng.Next(active.Count);
            var origin = samples[active[ai]];
            bool found = false;
            for (int c = 0; c < CandidatesPerPoint; c++)
            {
                float angle = rng.NextSingle() * MathHelper.TwoPi;
                float dist = radius * (1f + rng.NextSingle());
                var p = origin + PortableUnitVector(angle) * dist;
                if (p.X < bounds.X || p.Y < bounds.Z || p.X >= bounds.MaxX || p.Y >= bounds.MaxZ)
                    continue;
                if (!shape.Contains(p.X, p.Y) || !Fits(p))
                    continue;
                Insert(p);
                found = true;
            }
            if (!found)
                active.RemoveAt(ai);
        }

        // Seeded partial Fisher-Yates: the first `target` entries are a uniform random subset.
        int take = Math.Min(target, result.Count);
        for (int i = 0; i < take; i++)
        {
            int k = i + rng.Next(result.Count - i);
            (result[i], result[k]) = (result[k], result[i]);
        }
        result.RemoveRange(take, result.Count - take);
        return result;
    }

    private static bool OnClearPath(Vector2 p, IReadOnlyList<ClearPathLayout> paths)
    {
        foreach (var path in paths)
        {
            float half = path.WidthMeters * 0.5f;
            for (int i = 1; i < path.Points.Count; i++)
            {
                var a = path.Points[i - 1];
                var ab = path.Points[i] - a;
                float t = Math.Clamp(Vector2.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-6f), 0f, 1f);
                if (Vector2.DistanceSquared(p, a + ab * t) < half * half)
                    return true;
            }
        }
        return false;
    }

    private static bool CanGrow(Vector2 p, TerrainField terrain, List<(Vector2 Center, float Radius)> anchors,
        IReadOnlyList<ClearPathLayout> clearPaths)
    {
        if (OnClearPath(p, clearPaths))
            return false;
        var material = terrain.GetGroundMaterial(p.X, p.Y);
        if (material is GroundMaterial.TrailDirt or GroundMaterial.Grass or GroundMaterial.Riverbed)
            return false;
        if (terrain.GetWaterSurface(p.X, p.Y) is not null)
            return false;
        foreach (var bridge in terrain.Bridges)
        {
            if (bridge.IsNear(p.X, p.Y, BridgeClearanceMeters))
                return false;
        }
        if (!SlopeRules.IsPropGround(terrain.GetGroundNormal(p.X, p.Y)))
            return false;
        foreach (var (center, r) in anchors)
        {
            if (Vector2.DistanceSquared(center, p) < r * r)
                return false;
        }
        return true;
    }

    private static bool CanFloat(Vector2 p, TerrainField terrain, List<(Vector2 Center, float Radius)> anchors)
    {
        if (terrain.GetWaterDepth(p.X, p.Y) < FloatingMinDepthMeters)
            return false;
        foreach (var (center, r) in anchors)
        {
            if (Vector2.DistanceSquared(center, p) < r * r)
                return false;
        }
        return true;
    }

    private static List<(Vector2, float)> Anchors(WorldLayout layout)
    {
        var anchors = new List<(Vector2, float)>();
        anchors.AddRange(layout.PlayerStarts.Select(a => (a.Position, AnchorClearanceMeters)));
        anchors.AddRange(layout.Campfires.Select(a => (a.Position, AnchorClearanceMeters)));
        anchors.AddRange(layout.Npcs.Select(a => (a.Position, AnchorClearanceMeters)));
        anchors.AddRange(layout.Shops.Select(a => (a.Position, AnchorClearanceMeters + 2f)));
        anchors.AddRange(layout.Spawners.Select(a => (a.Position, MathF.Max(AnchorClearanceMeters, a.PatrolRadiusMeters + 2f))));
        anchors.AddRange(layout.Props.Select(a => (a.Position, AnchorClearanceMeters)));
        anchors.AddRange(layout.ObjectiveMarkers.Select(a => (a.Position, 2.5f)));
        foreach (var seal in layout.RootSeals)
        {
            var c = new Vector2(seal.Bounds.X + seal.Bounds.Width / 2f, seal.Bounds.Z + seal.Bounds.Depth / 2f);
            anchors.Add((c, 12f));
        }
        return anchors;
    }

    private static string? AreaAssetAt(WorldLayout layout, Vector2 p)
    {
        foreach (var area in layout.ScatterAreas)
        {
            if (!area.OnWater && area.AssetIds.Count > 0 && area.Shape.Contains(p.X, p.Y))
                return area.AssetIds[0];
        }
        return null;
    }

    private static float PolygonArea(IReadOnlyList<Vector2> pts)
    {
        float sum = 0f;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
            sum += (pts[j].X * pts[i].Y) - (pts[i].X * pts[j].Y);
        return MathF.Abs(sum) * 0.5f;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>
    /// (cos, sin) of <paramref name="angle"/> from additions and multiplications only. MathF.Cos/Sin come from the C
    /// runtime, whose last bit differs between glibc and the Windows CRT for ~1% of inputs; the Poisson sampler is
    /// chaotic, so one such bit would grow a different forest per OS (W8 review B2). IEEE +/× are the same everywhere,
    /// so this is too: quadrant reduction, then Taylor series to x^13 on [-π/4, π/4] (error below 1e-11) in double.
    /// </summary>
    internal static Vector2 PortableUnitVector(float angle)
    {
        const double HalfPi = Math.PI / 2.0;
        double x = angle;
        double quadrant = Math.Round(x / HalfPi, MidpointRounding.ToEven);
        double r = x - quadrant * HalfPi;
        double r2 = r * r;
        double sin = r * (1.0 - r2 / 6.0 * (1.0 - r2 / 20.0 * (1.0 - r2 / 42.0 * (1.0 - r2 / 72.0 * (1.0 - r2 / 110.0 * (1.0 - r2 / 156.0))))));
        double cos = 1.0 - r2 / 2.0 * (1.0 - r2 / 12.0 * (1.0 - r2 / 30.0 * (1.0 - r2 / 56.0 * (1.0 - r2 / 90.0 * (1.0 - r2 / 132.0)))));
        int q = (int)(((long)quadrant % 4 + 4) % 4);
        return q switch
        {
            0 => new Vector2((float)cos, (float)sin),
            1 => new Vector2((float)-sin, (float)cos),
            2 => new Vector2((float)-cos, (float)-sin),
            _ => new Vector2((float)sin, (float)-cos),
        };
    }
}
