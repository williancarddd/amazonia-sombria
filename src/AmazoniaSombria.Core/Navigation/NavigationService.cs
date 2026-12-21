using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Navigation;

/// <summary>
/// The single walkability rule of the navigation grid (§8.9): a cell is walkable if and only if its slope is at most
/// 45° (<see cref="SlopeRules"/>), its water is shallower than the wading limit, no lateral barrier
/// (<see cref="KinematicController.IsTerrainBarrier(ITerrainQuery, WaterWadingRules?, Vector3, float, float)"/>:
/// railings, deck edges) separates it from a neighbour, it is inside the world margin, and no static blocker
/// inflated by the agent radius overlaps the agent's body there.
/// </summary>
public sealed class TerrainNavGridSource : INavGridSource
{
    private readonly ITerrainQuery _terrain;
    private readonly ISpatialQuery _spatial;
    private readonly WaterWadingRules? _wading;
    private readonly float _agentRadius;
    private readonly WorldRect[] _excludedFootprints;
    private float[] _heights = Array.Empty<float>();

    /// <param name="excludedFootprints">
    /// Blocker footprints owned by a dynamic overlay (closed Root Seals): they are skipped here so the static layer
    /// never keeps a seal closed after it opens.
    /// </param>
    public TerrainNavGridSource(
        ITerrainQuery terrain,
        ISpatialQuery spatial,
        WaterWadingRules? wading,
        float agentRadiusMeters,
        IReadOnlyList<WorldRect>? excludedFootprints = null)
    {
        _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
        _spatial = spatial ?? throw new ArgumentNullException(nameof(spatial));
        _wading = wading;
        _agentRadius = MathF.Max(0f, agentRadiusMeters);
        _excludedFootprints = excludedFootprints?.ToArray() ?? Array.Empty<WorldRect>();
    }

    public void Fill(NavGrid grid, int x0, int z0, int x1, int z1)
    {
        float cell = grid.CellSizeMeters;
        var worldMin = _terrain.WorldMin;
        var worldMax = _terrain.WorldMax;
        float margin = KinematicController.WorldMarginMeters;

        // Walkable heights of the block plus a one-cell border, sampled once for the step half of the barrier rule.
        int hw = x1 - x0 + 2, hh = z1 - z0 + 2;
        int needed = hw * hh;
        if (_heights.Length < needed)
            _heights = new float[needed];
        for (int z = 0; z < hh; z++)
        for (int x = 0; x < hw; x++)
            _heights[z * hw + x] = _terrain.GetHeight(
                grid.OriginX + (x0 + x - 1 + 0.5f) * cell, grid.OriginZ + (z0 + z - 1 + 0.5f) * cell);
        float H(int x, int z) => _heights[(z - z0 + 1) * hw + (x - x0 + 1)];

        for (int z = z0; z < z1; z++)
        for (int x = x0; x < x1; x++)
        {
            float wx = grid.OriginX + (x + 0.5f) * cell;
            float wz = grid.OriginZ + (z + 0.5f) * cell;
            if (wx < worldMin.X + margin || wx > worldMax.X - margin ||
                wz < worldMin.Y + margin || wz > worldMax.Y - margin ||
                _wading?.Blocks(_terrain.GetBlockingWaterDepth(wx, wz)) == true ||
                !SlopeRules.IsWalkable(_terrain.GetNormal(wx, wz)))
            {
                grid.SetBlocked(x, z, true);
            }

            // A lateral barrier (railing, deck edge) closes both cells it separates. Each cell tests its east and
            // north neighbours; cells on the block's border also test outward, since a neighbouring block's cells
            // only mark themselves across the border.
            float h = H(x, z);
            if (IsBarrier(wx, wz, h, wx + cell, wz, H(x + 1, z), cell))
            {
                grid.SetBlocked(x, z, true);
                if (x + 1 < x1)
                    grid.SetBlocked(x + 1, z, true);
            }
            if (IsBarrier(wx, wz, h, wx, wz + cell, H(x, z + 1), cell))
            {
                grid.SetBlocked(x, z, true);
                if (z + 1 < z1)
                    grid.SetBlocked(x, z + 1, true);
            }
            if ((x == x0 && IsBarrier(wx, wz, h, wx - cell, wz, H(x - 1, z), cell)) ||
                (z == z0 && IsBarrier(wx, wz, h, wx, wz - cell, H(x, z - 1), cell)))
            {
                grid.SetBlocked(x, z, true);
            }
        }

        float minX = grid.OriginX + x0 * cell, maxX = grid.OriginX + x1 * cell;
        float minZ = grid.OriginZ + z0 * cell, maxZ = grid.OriginZ + z1 * cell;
        float halfSpan = MathF.Max(maxX - minX, maxZ - minZ) * 0.5f;
        var blockers = _spatial.QueryStaticBlockersNear(
            (minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f, halfSpan * 1.4143f + _agentRadius);

        float radiusSquared = _agentRadius * _agentRadius;
        for (int i = 0; i < blockers.Count; i++)
        {
            var box = blockers[i];
            if (IsExcluded(box))
                continue;

            var first = grid.WorldToCell(box.Min - new Vector3(_agentRadius, 0f, _agentRadius));
            var last = grid.WorldToCell(box.Max + new Vector3(_agentRadius, 0f, _agentRadius));
            for (int z = Math.Max(z0, first.Z); z <= Math.Min(z1 - 1, last.Z); z++)
            for (int x = Math.Max(x0, first.X); x <= Math.Min(x1 - 1, last.X); x++)
            {
                float wx = grid.OriginX + (x + 0.5f) * cell;
                float wz = grid.OriginZ + (z + 0.5f) * cell;
                float dx = wx - Math.Clamp(wx, box.Min.X, box.Max.X);
                float dz = wz - Math.Clamp(wz, box.Min.Z, box.Max.Z);
                if (dx * dx + dz * dz >= radiusSquared && (dx != 0f || dz != 0f))
                    continue;
                float y = _terrain.GetHeight(wx, wz);
                if (y < box.Max.Y && y + KinematicController.DefaultHeightMeters > box.Min.Y)
                    grid.SetBlocked(x, z, true);
            }
        }
    }

    /// <summary>
    /// Railings and sheer steps between two neighbouring cell centres: the barrier rule of
    /// <see cref="KinematicController.IsTerrainBarrier(ITerrainQuery, WaterWadingRules?, Vector3, float, float)"/> with
    /// cached heights (water is a per-cell rule here).
    /// </summary>
    private bool IsBarrier(float fromX, float fromZ, float fromHeight, float toX, float toZ, float toHeight, float distance) =>
        KinematicController.IsSheerStep(fromHeight, toHeight, distance) ||
        _terrain.BlocksHorizontalTransition(fromX, fromZ, toX, toZ);

    private bool IsExcluded(BoundingBox box)
    {
        const float Tolerance = 0.01f;
        for (int i = 0; i < _excludedFootprints.Length; i++)
        {
            var r = _excludedFootprints[i];
            // A seal wall registers exactly its layout rectangle as a blocker (SceneryPlacement.ApplyRootSeals).
            if (MathF.Abs(box.Min.X - r.X) <= Tolerance && MathF.Abs(box.Max.X - r.MaxX) <= Tolerance &&
                MathF.Abs(box.Min.Z - r.Z) <= Tolerance && MathF.Abs(box.Max.Z - r.MaxZ) <= Tolerance)
                return true;
        }
        return false;
    }
}

/// <summary>
/// Paths for every agent (§4.4 "Caminhos", §8.9): the global <see cref="NavGrid"/> of the world, A* with the
/// start and goal snapped out of blocker clearance, string pulling, and the Root Seal overlay.
/// </summary>
public sealed class NavigationService
{
    public const float DefaultCellSizeMeters = 0.5f;
    public const int DefaultMaxExpandedNodes = 4096;

    /// <summary>Cells searched around a start or goal that falls inside a blocker's clearance (R2-07).</summary>
    public const int SnapRadiusCells = 4;

    private readonly NavSearchWorkspace _workspace;

    /// <param name="agentRadiusMeters">Clearance the grid keeps from static blockers (used to invalidate blocks).</param>
    public NavigationService(
        NavGrid grid,
        int maxExpandedNodes = DefaultMaxExpandedNodes,
        NavSearchWorkspace? workspace = null,
        float agentRadiusMeters = 0f)
    {
        Grid = grid ?? throw new ArgumentNullException(nameof(grid));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxExpandedNodes, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(agentRadiusMeters);
        MaxExpandedNodes = maxExpandedNodes;
        AgentRadiusMeters = agentRadiusMeters;
        _workspace = workspace ?? new NavSearchWorkspace();
    }

    public NavGrid Grid { get; }
    public int MaxExpandedNodes { get; }

    /// <summary>Clearance from static blockers this grid was rasterized with (the agent radius).</summary>
    public float AgentRadiusMeters { get; }

    /// <summary>
    /// The global grid of the loaded world: static layer rasterized on demand from the live terrain and blockers,
    /// every Root Seal of a still-locked zone closing its cells until <see cref="OpenRootSeal"/>.
    /// </summary>
    public static NavigationService CreateForWorld(
        ITerrainQuery terrain,
        ISpatialQuery spatial,
        WaterWadingRules? wading,
        IReadOnlyList<RootSealPlacement> rootSeals,
        Func<string, bool> isZoneUnlocked,
        float agentRadiusMeters,
        float cellSizeMeters = DefaultCellSizeMeters)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(rootSeals);
        ArgumentNullException.ThrowIfNull(isZoneUnlocked);

        var min = terrain.WorldMin;
        var max = terrain.WorldMax;
        int width = Math.Max(1, (int)MathF.Ceiling((max.X - min.X) / cellSizeMeters));
        int height = Math.Max(1, (int)MathF.Ceiling((max.Y - min.Y) / cellSizeMeters));
        var source = new TerrainNavGridSource(terrain, spatial, wading, agentRadiusMeters,
            rootSeals.Select(s => s.Bounds).ToArray());
        var grid = new NavGrid(width, height, cellSizeMeters, min.X, min.Y, source);

        foreach (var seal in rootSeals)
        {
            if (!isZoneUnlocked(seal.ZoneId))
                grid.RegisterRootSeal(seal.ZoneId, seal.Bounds.X, seal.Bounds.Z, seal.Bounds.MaxX, seal.Bounds.MaxZ, agentRadiusMeters);
        }

        return new NavigationService(grid, agentRadiusMeters: agentRadiusMeters);
    }

    /// <summary>
    /// A static blocker appeared, vanished or changed size inside <paramref name="bounds"/> (a felled or regrown
    /// tree): the blocks it touches, widened by the clearance, are re-rasterized on their next use. Pass the old and
    /// the new bounds of a resized blocker.
    /// </summary>
    public int InvalidateStaticBlocker(BoundingBox bounds)
    {
        float pad = AgentRadiusMeters + Grid.CellSizeMeters;
        return Grid.InvalidateArea(bounds.Min.X - pad, bounds.Min.Z - pad, bounds.Max.X + pad, bounds.Max.Z + pad);
    }

    /// <summary>
    /// A* from <paramref name="start"/> to <paramref name="goal"/>, both snapped to the nearest walkable cell, then
    /// string-pulled. <paramref name="waypoints"/> receives the route starting at the start cell; false when no route.
    /// </summary>
    public bool TryFindPath(Vector3 start, Vector3 goal, List<Vector3> waypoints)
    {
        ArgumentNullException.ThrowIfNull(waypoints);
        waypoints.Clear();

        if (!TrySnap(start, out var startCell) || !TrySnap(goal, out var goalCell))
            return false;

        var cells = AStarPathfinder.FindCellPath(Grid, startCell, goalCell, MaxExpandedNodes, _workspace);
        if (cells.Count == 0)
            return false;

        cells = PathSmoother.Smooth(Grid, cells);
        for (int i = 0; i < cells.Count; i++)
            waypoints.Add(Grid.CellToWorld(cells[i], start.Y));
        return true;
    }

    /// <summary>True when an agent can walk straight from <paramref name="from"/> to <paramref name="to"/> on the grid.</summary>
    public bool IsDirectlyWalkable(Vector3 from, Vector3 to)
    {
        if (!TrySnap(from, out var a) || !TrySnap(to, out var b))
            return false;
        return Grid.HasLineOfSight(a, b);
    }

    /// <summary>Opens the cells of a zone's Root Seals (R-10). False when the zone had no closed seal.</summary>
    public bool OpenRootSeal(string zoneId) => Grid.OpenRootSeal(zoneId);

    private bool TrySnap(Vector3 position, out NavCell cell) =>
        Grid.TryFindNearestWalkable(Grid.WorldToCell(position), SnapRadiusCells, out cell);
}
