using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Navigation;

public readonly record struct NavCell(int X, int Z);

/// <summary>
/// Rasterizes the static walkability of one block of cells the first time navigation touches it (§8.9): slope,
/// deep water, lateral barriers and inflated static blockers. Root Seals are a dynamic overlay, never part of it.
/// </summary>
public interface INavGridSource
{
    /// <summary>Marks every statically blocked cell of the block [x0, x1) × [z0, z1) with <see cref="NavGrid.SetBlocked"/>.</summary>
    void Fill(NavGrid grid, int x0, int z0, int x1, int z1);
}

/// <summary>
/// Uniform navigation grid (default 0.5 m cells, §8.9) of static obstacles plus the Root Seal overlay (R-10).
/// </summary>
/// <remarks>
/// <para>Compact: one bit per cell for the static layer and one for the seal overlay, so the 640 × 480 m world at
/// 0.5 m (≈1.2 M cells) costs about 300 KB.</para>
/// <para>With an <see cref="INavGridSource"/> the static layer is materialised per <see cref="ChunkCells"/> block on
/// first use, so loading the world never pays for regions no agent walks; <see cref="FillAround"/> rasterizes the
/// area around the player at once (load, teleport), <see cref="WarmUp"/> fills the blocks beyond it a few per step
/// before agents need them, <see cref="InvalidateArea"/> re-rasterizes blocks whose static blockers changed, and
/// <see cref="FillAll"/> forces the whole grid (reachability checks, I-17).</para>
/// </remarks>
public sealed class NavGrid
{
    /// <summary>
    /// Side of a lazily rasterized block, in cells (8 m at the default 0.5 m cell). Measured on the real terrain with a
    /// dense trunk field: about 0.04 ms per block in Release once warm, but about 0.5 ms in Debug or on the first,
    /// cold fill (JIT, terrain caches), which is why the area around the player is filled before play.
    /// </summary>
    public const int ChunkCells = 16;

    private readonly ulong[] _staticBits;
    private readonly ulong[] _sealBits;
    private readonly Dictionary<int, int> _sealCoverCount = new();
    private readonly Dictionary<string, int[]> _rootSeals = new(StringComparer.Ordinal);
    private readonly INavGridSource? _source;
    private readonly bool[]? _chunkFilled;
    private readonly int _chunksX;
    private readonly int _chunksZ;
    private int _fillDepth;
    private bool _allFilled;
    private int _warmCenterChunk = -1;
    private int _warmRing;

    public float OriginX { get; }
    public float OriginZ { get; }
    public int Width { get; }
    public int Height { get; }
    public float CellSizeMeters { get; }

    /// <summary>Static blocks rasterized so far (diagnostics and tests).</summary>
    public int FilledChunkCount { get; private set; }

    public NavGrid(
        int width,
        int height,
        float cellSizeMeters = 0.5f,
        float originX = 0f,
        float originZ = 0f,
        INavGridSource? staticSource = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(cellSizeMeters, 0f);

        Width = width;
        Height = height;
        CellSizeMeters = cellSizeMeters;
        OriginX = originX;
        OriginZ = originZ;

        int words = (int)(((long)width * height + 63) >> 6);
        _staticBits = new ulong[words];
        _sealBits = new ulong[words];

        if (staticSource is not null)
        {
            _source = staticSource;
            _chunksX = (width + ChunkCells - 1) / ChunkCells;
            _chunksZ = (height + ChunkCells - 1) / ChunkCells;
            _chunkFilled = new bool[_chunksX * _chunksZ];
        }
    }

    public bool InBounds(int x, int z) => x >= 0 && x < Width && z >= 0 && z < Height;

    public bool InBounds(NavCell cell) => InBounds(cell.X, cell.Z);

    public bool IsWalkable(int x, int z)
    {
        if (!InBounds(x, z))
            return false;

        EnsureFilled(x, z);
        int idx = ToIndex(x, z);
        return !GetBit(_staticBits, idx) && !GetBit(_sealBits, idx);
    }

    public bool IsWalkable(NavCell cell) => IsWalkable(cell.X, cell.Z);

    /// <summary>True when a closed Root Seal covers the cell.</summary>
    public bool IsSealed(NavCell cell) => InBounds(cell.X, cell.Z) && GetBit(_sealBits, ToIndex(cell.X, cell.Z));

    public void SetBlocked(int x, int z, bool blocked)
    {
        if (!InBounds(x, z))
            return;
        // Outside a fill, rasterize the block first so a later lazy fill can never overwrite a manual edit.
        if (_fillDepth == 0)
            EnsureFilled(x, z);
        SetBit(_staticBits, ToIndex(x, z), blocked);
    }

    /// <summary>Rasterizes every block of the static layer now (I-17 reachability, eager callers).</summary>
    public void FillAll()
    {
        if (_chunkFilled is null || _allFilled)
            return;
        for (int cz = 0; cz < _chunksZ; cz++)
        for (int cx = 0; cx < _chunksX; cx++)
            EnsureFilled(cx * ChunkCells, cz * ChunkCells);
    }

    /// <summary>
    /// Rasterizes now every not-yet-filled block that overlaps the disc of <paramref name="radiusMeters"/> around
    /// <paramref name="center"/>, so the agents near the player never fill a block on the step they first plan
    /// through it (load and teleport; a 40 m disc is about 120 blocks). Returns the blocks filled.
    /// </summary>
    public int FillAround(Vector3 center, float radiusMeters)
    {
        if (_chunkFilled is null || _allFilled || radiusMeters < 0f)
            return 0;

        float chunkMeters = ChunkCells * CellSizeMeters;
        float localX = center.X - OriginX, localZ = center.Z - OriginZ;
        int cx0 = Math.Max(0, (int)MathF.Floor((localX - radiusMeters) / chunkMeters));
        int cz0 = Math.Max(0, (int)MathF.Floor((localZ - radiusMeters) / chunkMeters));
        int cx1 = Math.Min(_chunksX - 1, (int)MathF.Floor((localX + radiusMeters) / chunkMeters));
        int cz1 = Math.Min(_chunksZ - 1, (int)MathF.Floor((localZ + radiusMeters) / chunkMeters));
        float radiusSq = radiusMeters * radiusMeters;
        int filled = 0;
        for (int cz = cz0; cz <= cz1; cz++)
        for (int cx = cx0; cx <= cx1; cx++)
        {
            if (_chunkFilled[cz * _chunksX + cx])
                continue;
            float dx = localX - Math.Clamp(localX, cx * chunkMeters, (cx + 1) * chunkMeters);
            float dz = localZ - Math.Clamp(localZ, cz * chunkMeters, (cz + 1) * chunkMeters);
            if (dx * dx + dz * dz > radiusSq)
                continue;
            EnsureFilled(cx * ChunkCells, cz * ChunkCells);
            filled++;
        }
        return filled;
    }

    /// <summary>
    /// Forgets the static layer of every block overlapping the world rectangle, so the next query re-rasterizes it
    /// from the source: a static blocker appeared, vanished or changed size there (a felled or regrown tree). Manual
    /// <see cref="SetBlocked"/> edits inside those blocks are discarded too. Root Seals are an overlay and stay as
    /// they are. Returns the blocks invalidated (0 for a grid without a source).
    /// </summary>
    public int InvalidateArea(float minX, float minZ, float maxX, float maxZ)
    {
        if (_chunkFilled is null)
            return 0;

        var first = WorldToCell(new Vector3(MathF.Min(minX, maxX), 0f, MathF.Min(minZ, maxZ)));
        var last = WorldToCell(new Vector3(MathF.Max(minX, maxX), 0f, MathF.Max(minZ, maxZ)));
        if (last.X < 0 || last.Z < 0 || first.X >= Width || first.Z >= Height)
            return 0;
        int cx0 = Math.Max(0, first.X) / ChunkCells, cz0 = Math.Max(0, first.Z) / ChunkCells;
        int cx1 = Math.Min(Width - 1, last.X) / ChunkCells, cz1 = Math.Min(Height - 1, last.Z) / ChunkCells;

        int invalidated = 0;
        for (int cz = cz0; cz <= cz1; cz++)
        for (int cx = cx0; cx <= cx1; cx++)
        {
            int chunk = cz * _chunksX + cx;
            if (!_chunkFilled[chunk])
                continue;

            int x0 = cx * ChunkCells, z0 = cz * ChunkCells;
            int x1 = Math.Min(Width, x0 + ChunkCells), z1 = Math.Min(Height, z0 + ChunkCells);
            for (int z = z0; z < z1; z++)
            for (int x = x0; x < x1; x++)
                SetBit(_staticBits, ToIndex(x, z), false);

            _chunkFilled[chunk] = false;
            FilledChunkCount--;
            invalidated++;
        }

        if (invalidated > 0)
        {
            _allFilled = false;
            _warmCenterChunk = -1; // the warm-up revisits its rings and refills the forgotten blocks
        }
        return invalidated;
    }

    /// <summary>
    /// Rasterizes up to <paramref name="maxBlocks"/> not-yet-filled blocks nearest to <paramref name="center"/>
    /// (rings outward to <paramref name="radiusMeters"/>), so agents near the player rarely pay for a block on the
    /// frame they first plan through it. Returns the blocks filled.
    /// </summary>
    public int WarmUp(Vector3 center, float radiusMeters, int maxBlocks)
    {
        if (_chunkFilled is null || _allFilled || maxBlocks <= 0)
            return 0;

        var cell = WorldToCell(center);
        int ccx = Math.Clamp(cell.X, 0, Width - 1) / ChunkCells;
        int ccz = Math.Clamp(cell.Z, 0, Height - 1) / ChunkCells;
        int centerChunk = ccz * _chunksX + ccx;
        if (centerChunk != _warmCenterChunk)
        {
            _warmCenterChunk = centerChunk;
            _warmRing = 0;
        }

        int maxRing = (int)MathF.Ceiling(radiusMeters / (ChunkCells * CellSizeMeters));
        int filled = 0;
        while (_warmRing <= maxRing)
        {
            int r = _warmRing;
            for (int dz = -r; dz <= r && filled < maxBlocks; dz++)
            for (int dx = -r; dx <= r && filled < maxBlocks; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r)
                    continue;
                int cx = ccx + dx, cz = ccz + dz;
                if (cx < 0 || cz < 0 || cx >= _chunksX || cz >= _chunksZ || _chunkFilled[cz * _chunksX + cx])
                    continue;
                EnsureFilled(cx * ChunkCells, cz * ChunkCells);
                filled++;
            }

            // Out of budget: the ring may be unfinished, so the next call looks at it again.
            if (filled >= maxBlocks)
                break;
            _warmRing++;
        }
        return filled;
    }

    /// <summary>
    /// Closes <paramref name="cells"/> until <see cref="OpenRootSeal"/> (R-10). A zone sealed at several passages
    /// registers each of them; they all open together.
    /// </summary>
    public void RegisterRootSeal(string zoneId, IEnumerable<NavCell> cells)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zoneId);
        ArgumentNullException.ThrowIfNull(cells);

        var existing = _rootSeals.TryGetValue(zoneId, out var previous) ? previous : Array.Empty<int>();
        var known = new HashSet<int>(existing);
        var added = cells.Where(c => InBounds(c.X, c.Z)).Select(c => ToIndex(c.X, c.Z)).Where(known.Add).ToArray();
        _rootSeals[zoneId] = existing.Length == 0 ? added : [.. existing, .. added];
        for (int i = 0; i < added.Length; i++)
        {
            int idx = added[i];
            _sealCoverCount[idx] = _sealCoverCount.GetValueOrDefault(idx) + 1;
            SetBit(_sealBits, idx, true);
        }
    }

    /// <summary>
    /// Closes every cell whose centre lies within <paramref name="inflateMeters"/> of the world rectangle, the same
    /// clearance the static layer gives a blocker, so an agent never plans through a closed seal's edge.
    /// </summary>
    public void RegisterRootSeal(string zoneId, float minX, float minZ, float maxX, float maxZ, float inflateMeters)
    {
        var cells = new List<NavCell>();
        var first = WorldToCell(new Vector3(minX - inflateMeters, 0f, minZ - inflateMeters));
        var last = WorldToCell(new Vector3(maxX + inflateMeters, 0f, maxZ + inflateMeters));
        float inflateSq = inflateMeters * inflateMeters;
        for (int z = Math.Max(0, first.Z); z <= Math.Min(Height - 1, last.Z); z++)
        for (int x = Math.Max(0, first.X); x <= Math.Min(Width - 1, last.X); x++)
        {
            var c = CellToWorld(new NavCell(x, z));
            float dx = c.X - Math.Clamp(c.X, minX, maxX);
            float dz = c.Z - Math.Clamp(c.Z, minZ, maxZ);
            if (dx * dx + dz * dz <= inflateSq)
                cells.Add(new NavCell(x, z));
        }
        RegisterRootSeal(zoneId, cells);
    }

    public bool OpenRootSeal(string zoneId)
    {
        if (!_rootSeals.Remove(zoneId, out var indices))
            return false;

        for (int i = 0; i < indices.Length; i++)
        {
            int idx = indices[i];
            int remaining = _sealCoverCount.GetValueOrDefault(idx) - 1;
            if (remaining > 0)
            {
                _sealCoverCount[idx] = remaining;
                continue;
            }
            _sealCoverCount.Remove(idx);
            SetBit(_sealBits, idx, false);
        }
        return true;
    }

    /// <summary>Zones whose seals still block cells.</summary>
    public IReadOnlyCollection<string> ClosedRootSeals => _rootSeals.Keys;

    public NavCell WorldToCell(Vector3 worldPosition)
    {
        int x = (int)MathF.Floor((worldPosition.X - OriginX) / CellSizeMeters);
        int z = (int)MathF.Floor((worldPosition.Z - OriginZ) / CellSizeMeters);
        return new NavCell(x, z);
    }

    public Vector3 CellToWorld(NavCell cell, float y = 0f) =>
        new(
            OriginX + (cell.X + 0.5f) * CellSizeMeters,
            y,
            OriginZ + (cell.Z + 0.5f) * CellSizeMeters);

    /// <summary>
    /// Nearest walkable cell to <paramref name="from"/> within <paramref name="maxRadiusCells"/> (Chebyshev rings,
    /// closest centre first). Lets a start or goal that sits inside a blocker's clearance still plan (R2-07).
    /// </summary>
    public bool TryFindNearestWalkable(NavCell from, int maxRadiusCells, out NavCell cell)
    {
        if (IsWalkable(from))
        {
            cell = from;
            return true;
        }

        for (int r = 1; r <= maxRadiusCells; r++)
        {
            bool found = false;
            int bestDistSq = int.MaxValue;
            var best = default(NavCell);
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r)
                    continue;
                int x = from.X + dx, z = from.Z + dz;
                int distSq = dx * dx + dz * dz;
                if (distSq >= bestDistSq || !IsWalkable(x, z))
                    continue;
                best = new NavCell(x, z);
                bestDistSq = distSq;
                found = true;
            }
            if (found)
            {
                cell = best;
                return true;
            }
        }

        cell = from;
        return false;
    }

    /// <summary>
    /// Supercover grid line-of-sight check used by path smoothing and grid-based occlusion.
    /// </summary>
    public bool HasLineOfSight(NavCell from, NavCell to)
    {
        if (!IsWalkable(from) || !IsWalkable(to))
            return false;

        int x0 = from.X;
        int z0 = from.Z;
        int x1 = to.X;
        int z1 = to.Z;

        int dx = Math.Abs(x1 - x0);
        int dz = Math.Abs(z1 - z0);
        int sx = x0 < x1 ? 1 : -1;
        int sz = z0 < z1 ? 1 : -1;
        int err = dx - dz;

        while (true)
        {
            if (!IsWalkable(x0, z0))
                return false;

            if (x0 == x1 && z0 == z1)
                return true;

            int e2 = 2 * err;
            int nextX = x0;
            int nextZ = z0;
            if (e2 > -dz)
            {
                err -= dz;
                nextX += sx;
            }
            if (e2 < dx)
            {
                err += dx;
                nextZ += sz;
            }

            // Prevent squeezing diagonally between two blocked corners
            if (nextX != x0 && nextZ != z0 && (!IsWalkable(nextX, z0) || !IsWalkable(x0, nextZ)))
                return false;

            x0 = nextX;
            z0 = nextZ;
        }
    }

    /// <summary>
    /// Every cell reachable from <paramref name="start"/> with the same 8-neighbour, no-corner-cutting moves as A*.
    /// Used by the I-17 check (every objective marker and campfire reachable once its zone is open).
    /// </summary>
    public NavReachability FloodFill(NavCell start)
    {
        var reached = new ulong[_staticBits.Length];
        if (!IsWalkable(start))
            return new NavReachability(this, reached);

        // One pass over the whole grid: rasterize it, then walk a combined blocked mask without per-cell checks.
        FillAll();
        var blocked = new ulong[_staticBits.Length];
        for (int i = 0; i < blocked.Length; i++)
            blocked[i] = _staticBits[i] | _sealBits[i];

        int width = Width, height = Height;
        bool Open(int x, int z) => (uint)x < (uint)width && (uint)z < (uint)height && !GetBit(blocked, z * width + x);

        // Every cell enters the queue at most once, so a flat array is the whole queue.
        var queue = new int[width * height];
        int head = 0, tail = 0;
        int startIdx = ToIndex(start.X, start.Z);
        SetBit(reached, startIdx, true);
        queue[tail++] = startIdx;
        var neighbours = AStarPathfinder.Neighbours;
        while (head < tail)
        {
            int idx = queue[head++];
            int cz = idx / width;
            int cx = idx - cz * width;
            for (int i = 0; i < neighbours.Length; i++)
            {
                var (dx, dz, _) = neighbours[i];
                int nx = cx + dx, nz = cz + dz;
                if (!Open(nx, nz))
                    continue;
                if (dx != 0 && dz != 0 && (!Open(cx + dx, cz) || !Open(cx, cz + dz)))
                    continue;
                int nIdx = nz * width + nx;
                if (GetBit(reached, nIdx))
                    continue;
                SetBit(reached, nIdx, true);
                queue[tail++] = nIdx;
            }
        }
        return new NavReachability(this, reached);
    }

    internal int ToIndex(int x, int z) => z * Width + x;

    internal static bool GetBit(ulong[] bits, int idx) => (bits[idx >> 6] & (1UL << (idx & 63))) != 0;

    private static void SetBit(ulong[] bits, int idx, bool value)
    {
        if (value)
            bits[idx >> 6] |= 1UL << (idx & 63);
        else
            bits[idx >> 6] &= ~(1UL << (idx & 63));
    }

    private void EnsureFilled(int x, int z)
    {
        if (_chunkFilled is null || _allFilled)
            return;

        int cx = x / ChunkCells, cz = z / ChunkCells;
        int chunk = cz * _chunksX + cx;
        if (_chunkFilled[chunk])
            return;

        _chunkFilled[chunk] = true;
        FilledChunkCount++;
        _allFilled = FilledChunkCount == _chunkFilled.Length;
        int x0 = cx * ChunkCells, z0 = cz * ChunkCells;
        _fillDepth++;
        try
        {
            _source!.Fill(this, x0, z0, Math.Min(Width, x0 + ChunkCells), Math.Min(Height, z0 + ChunkCells));
        }
        finally
        {
            _fillDepth--;
        }
    }
}

/// <summary>The cells a flood fill reached (<see cref="NavGrid.FloodFill"/>).</summary>
public sealed class NavReachability
{
    private readonly NavGrid _grid;
    private readonly ulong[] _bits;

    internal NavReachability(NavGrid grid, ulong[] bits)
    {
        _grid = grid;
        _bits = bits;
    }

    public bool Contains(NavCell cell) =>
        _grid.InBounds(cell.X, cell.Z) && NavGrid.GetBit(_bits, _grid.ToIndex(cell.X, cell.Z));

    /// <summary>True when a reached cell lies within <paramref name="radiusCells"/> (Chebyshev) of <paramref name="cell"/>.</summary>
    public bool ContainsNear(NavCell cell, int radiusCells)
    {
        for (int dz = -radiusCells; dz <= radiusCells; dz++)
        for (int dx = -radiusCells; dx <= radiusCells; dx++)
        {
            if (Contains(new NavCell(cell.X + dx, cell.Z + dz)))
                return true;
        }
        return false;
    }
}

/// <summary>
/// Reusable A* buffers over a bounded window of the grid, so a search never allocates per node and the global
/// 1.2 M-cell grid is searched like a small local one.
/// </summary>
public sealed class NavSearchWorkspace
{
    /// <summary>Largest window side searched, in cells (96 m at 0.5 m cells).</summary>
    public const int DefaultMaxWindowCells = 192;

    /// <summary>Detour room kept around the start/goal box, in cells (12 m at 0.5 m cells).</summary>
    public const int DefaultMarginCells = 24;

    internal float[] G = Array.Empty<float>();
    internal int[] Parent = Array.Empty<int>();
    internal int[] SeenStamp = Array.Empty<int>();
    internal int[] ClosedStamp = Array.Empty<int>();
    internal int Stamp;
    internal readonly PriorityQueue<int, float> Open = new();

    public NavSearchWorkspace(int maxWindowCells = DefaultMaxWindowCells, int marginCells = DefaultMarginCells)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWindowCells, 2);
        ArgumentOutOfRangeException.ThrowIfNegative(marginCells);
        MaxWindowCells = maxWindowCells;
        MarginCells = marginCells;
    }

    public int MaxWindowCells { get; }
    public int MarginCells { get; }

    internal void Begin(int cellCount)
    {
        if (G.Length < cellCount)
        {
            G = new float[cellCount];
            Parent = new int[cellCount];
            SeenStamp = new int[cellCount];
            ClosedStamp = new int[cellCount];
            Stamp = 0;
        }

        if (Stamp == int.MaxValue)
        {
            Array.Clear(SeenStamp);
            Array.Clear(ClosedStamp);
            Stamp = 0;
        }
        Stamp++;
        Open.Clear();
    }
}

/// <summary>
/// 8-directional A* pathfinder with octile heuristic and corner-cutting prevention (§8.9).
/// </summary>
public static class AStarPathfinder
{
    private const float DiagonalCost = 1.41421356f;

    internal static readonly (int Dx, int Dz, float Cost)[] Neighbours =
    [
        ( 1,  0, 1f),
        (-1,  0, 1f),
        ( 0,  1, 1f),
        ( 0, -1, 1f),
        ( 1,  1, DiagonalCost),
        ( 1, -1, DiagonalCost),
        (-1,  1, DiagonalCost),
        (-1, -1, DiagonalCost),
    ];

    public static IReadOnlyList<NavCell> FindCellPath(
        NavGrid grid,
        NavCell start,
        NavCell goal,
        int maxExpandedNodes = 4096,
        NavSearchWorkspace? workspace = null)
    {
        ArgumentNullException.ThrowIfNull(grid);

        if (!grid.IsWalkable(start) || !grid.IsWalkable(goal))
            return Array.Empty<NavCell>();

        if (start == goal)
            return [start];

        var ws = workspace ?? new NavSearchWorkspace();

        // Search a window around start and goal; when the window runs out of cells (a detour longer than the
        // margin) widen it, up to the workspace's largest window. Hitting the node budget ends the search.
        int margin = ws.MarginCells;
        while (true)
        {
            if (!TryGetWindow(grid, start, goal, ws, margin, out int wx0, out int wz0, out int ww, out int wh, out bool atLargest))
                return Array.Empty<NavCell>();

            var path = SearchWindow(grid, start, goal, maxExpandedNodes, ws, wx0, wz0, ww, wh, out bool windowExhausted);
            if (path is not null)
                return path;
            if (!windowExhausted || atLargest)
                return Array.Empty<NavCell>();
            margin = Math.Max(margin * 2, margin + 1);
        }
    }

    private static List<NavCell>? SearchWindow(
        NavGrid grid, NavCell start, NavCell goal, int maxExpandedNodes, NavSearchWorkspace ws,
        int wx0, int wz0, int ww, int wh, out bool windowExhausted)
    {
        windowExhausted = false;
        ws.Begin(ww * wh);
        int stamp = ws.Stamp;
        int startLocal = (start.Z - wz0) * ww + (start.X - wx0);
        int goalLocal = (goal.Z - wz0) * ww + (goal.X - wx0);

        ws.G[startLocal] = 0f;
        ws.Parent[startLocal] = -1;
        ws.SeenStamp[startLocal] = stamp;
        ws.Open.Enqueue(startLocal, OctileHeuristic(start.X, start.Z, goal));
        int expanded = 0;

        while (expanded < maxExpandedNodes && ws.Open.TryDequeue(out int current, out _))
        {
            if (ws.ClosedStamp[current] == stamp)
                continue;
            ws.ClosedStamp[current] = stamp;

            if (current == goalLocal)
                return Reconstruct(ws, current, wx0, wz0, ww);

            expanded++;
            int cx = wx0 + current % ww;
            int cz = wz0 + current / ww;
            float currentG = ws.G[current];

            for (int i = 0; i < Neighbours.Length; i++)
            {
                var (dx, dz, stepCost) = Neighbours[i];
                int nx = cx + dx;
                int nz = cz + dz;
                if (nx < wx0 || nx >= wx0 + ww || nz < wz0 || nz >= wz0 + wh)
                    continue;
                if (!grid.IsWalkable(nx, nz))
                    continue;

                // Disallow cutting corners diagonally past blocked cardinal neighbors
                if (dx != 0 && dz != 0 &&
                    (!grid.IsWalkable(cx + dx, cz) || !grid.IsWalkable(cx, cz + dz)))
                    continue;

                int neighbour = (nz - wz0) * ww + (nx - wx0);
                if (ws.ClosedStamp[neighbour] == stamp)
                    continue;

                float tentativeG = currentG + stepCost;
                if (ws.SeenStamp[neighbour] != stamp || tentativeG < ws.G[neighbour])
                {
                    ws.SeenStamp[neighbour] = stamp;
                    ws.G[neighbour] = tentativeG;
                    ws.Parent[neighbour] = current;
                    ws.Open.Enqueue(neighbour, tentativeG + OctileHeuristic(nx, nz, goal));
                }
            }
        }

        windowExhausted = ws.Open.Count == 0;
        return null;
    }

    public static IReadOnlyList<Vector3> FindWorldPath(
        NavGrid grid,
        Vector3 start,
        Vector3 goal,
        bool smooth = true,
        int maxExpandedNodes = 4096,
        NavSearchWorkspace? workspace = null)
    {
        ArgumentNullException.ThrowIfNull(grid);

        var startCell = grid.WorldToCell(start);
        var goalCell = grid.WorldToCell(goal);
        var cells = FindCellPath(grid, startCell, goalCell, maxExpandedNodes, workspace);
        if (cells.Count == 0)
            return Array.Empty<Vector3>();

        if (smooth)
            cells = PathSmoother.Smooth(grid, cells);

        var result = new Vector3[cells.Count];
        for (int i = 0; i < cells.Count; i++)
            result[i] = grid.CellToWorld(cells[i], start.Y);

        return result;
    }

    private static bool TryGetWindow(
        NavGrid grid, NavCell start, NavCell goal, NavSearchWorkspace ws, int margin,
        out int x0, out int z0, out int width, out int height, out bool atLargest)
    {
        int minX = Math.Min(start.X, goal.X), maxX = Math.Max(start.X, goal.X);
        int minZ = Math.Min(start.Z, goal.Z), maxZ = Math.Max(start.Z, goal.Z);
        int spanX = maxX - minX + 1, spanZ = maxZ - minZ + 1;
        if (spanX > ws.MaxWindowCells || spanZ > ws.MaxWindowCells)
        {
            x0 = z0 = width = height = 0;
            atLargest = true;
            return false;
        }

        int limitX = (ws.MaxWindowCells - spanX) / 2, limitZ = (ws.MaxWindowCells - spanZ) / 2;
        int marginX = Math.Min(margin, limitX);
        int marginZ = Math.Min(margin, limitZ);
        x0 = Math.Max(0, minX - marginX);
        z0 = Math.Max(0, minZ - marginZ);
        int x1 = Math.Min(grid.Width - 1, maxX + marginX);
        int z1 = Math.Min(grid.Height - 1, maxZ + marginZ);
        width = x1 - x0 + 1;
        height = z1 - z0 + 1;
        bool coversGrid = x0 == 0 && z0 == 0 && x1 == grid.Width - 1 && z1 == grid.Height - 1;
        atLargest = coversGrid || (marginX >= limitX && marginZ >= limitZ);
        return true;
    }

    private static float OctileHeuristic(int x, int z, NavCell goal)
    {
        int dx = Math.Abs(x - goal.X);
        int dz = Math.Abs(z - goal.Z);
        int min = Math.Min(dx, dz);
        int max = Math.Max(dx, dz);
        return (max - min) + DiagonalCost * min;
    }

    private static List<NavCell> Reconstruct(NavSearchWorkspace ws, int current, int wx0, int wz0, int ww)
    {
        var path = new List<NavCell>();
        while (current >= 0)
        {
            path.Add(new NavCell(wx0 + current % ww, wz0 + current / ww));
            current = ws.Parent[current];
        }
        path.Reverse();
        return path;
    }
}

/// <summary>
/// String-pulling path smoother reducing grid stair-stepping to minimal line-of-sight waypoints (§8.9).
/// </summary>
public static class PathSmoother
{
    public static IReadOnlyList<NavCell> Smooth(NavGrid grid, IReadOnlyList<NavCell> rawPath)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(rawPath);

        if (rawPath.Count <= 2)
            return rawPath;

        var smoothed = new List<NavCell> { rawPath[0] };
        int anchor = 0;

        while (anchor < rawPath.Count - 1)
        {
            int furthest = anchor + 1;
            for (int candidate = rawPath.Count - 1; candidate > anchor + 1; candidate--)
            {
                if (grid.HasLineOfSight(rawPath[anchor], rawPath[candidate]))
                {
                    furthest = candidate;
                    break;
                }
            }

            smoothed.Add(rawPath[furthest]);
            anchor = furthest;
        }

        return smoothed;
    }
}
