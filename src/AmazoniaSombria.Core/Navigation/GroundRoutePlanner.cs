using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Spatial;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Navigation;

/// <summary>
/// Local route for one agent when its direct movement stalls (M3 escort, §8.9): a grid around start and goal with
/// the same walkability rule as the global grid (<see cref="TerrainNavGridSource"/>), inflated by the agent's own
/// radius, searched by <see cref="NavigationService"/> (start and goal snapped out of blocker clearance, R2-07).
/// </summary>
public static class GroundRoutePlanner
{
    private const float CellMeters = NavigationService.DefaultCellSizeMeters;
    private const float SearchMarginMeters = 5f;
    private const float MaxSpanMeters = 48f;

    /// <summary>The route from <paramref name="start"/> (first waypoint) to <paramref name="goal"/>, or empty.</summary>
    public static IReadOnlyList<Vector3> Find(
        Vector3 start, Vector3 goal, float radius, ITerrainQuery terrain, ISpatialQuery spatial,
        WaterWadingRules? wading)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(spatial);

        float minX = MathF.Max(terrain.WorldMin.X, MathF.Min(start.X, goal.X) - SearchMarginMeters);
        float minZ = MathF.Max(terrain.WorldMin.Y, MathF.Min(start.Z, goal.Z) - SearchMarginMeters);
        float maxX = MathF.Min(terrain.WorldMax.X, MathF.Max(start.X, goal.X) + SearchMarginMeters);
        float maxZ = MathF.Min(terrain.WorldMax.Y, MathF.Max(start.Z, goal.Z) + SearchMarginMeters);
        float width = maxX - minX, depth = maxZ - minZ;
        if (width <= 0f || depth <= 0f || width > MaxSpanMeters || depth > MaxSpanMeters)
            return Array.Empty<Vector3>();

        var grid = new NavGrid((int)MathF.Ceiling(width / CellMeters), (int)MathF.Ceiling(depth / CellMeters),
            CellMeters, minX, minZ, new TerrainNavGridSource(terrain, spatial, wading, radius));
        var route = new List<Vector3>();
        return new NavigationService(grid).TryFindPath(start, goal, route) ? route : Array.Empty<Vector3>();
    }
}
