using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Spatial;

/// <summary>A static blocker stored in <see cref="SpatialHashGrid"/>, optionally walkable on top (e.g. flat/stepped rocks).</summary>
public readonly record struct StaticBlocker(BoundingBox Bounds, bool WalkableTop);

public interface ISpatialQuery
{
    IReadOnlyList<BoundingBox> QueryStaticBlockersNear(float x, float z, float radiusMeters);
    IReadOnlyList<StaticBlocker> QueryStaticBlockerEntriesNear(float x, float z, float radiusMeters);
}

/// <summary>
/// Uniform 2D spatial hash grid for fast O(1) static blocker queries with zero per-frame allocations.
/// </summary>
/// <remarks>
/// <para>Cells hold blocker <b>handles</b>, not copies of the boxes, and a query de-duplicates by handle.
/// That makes a blocker spanning several cells return exactly once while two blockers that happen to share
/// the same bounds both stay visible to collision — de-duplicating by <c>BoundingBox.GetHashCode()</c>
/// silently dropped one of an identical pair, and could drop an unrelated box on a hash collision.</para>
///
/// <para>A handle also lets a blocker be switched off or resized after placement, which is what a felled
/// tree needs: the trunk stops blocking while its stump keeps a smaller box, and regrowth restores it.</para>
/// </remarks>
public sealed class SpatialHashGrid : ISpatialQuery
{
    private readonly float _cellSize;
    private readonly Dictionary<(int X, int Z), List<int>> _cells = new();
    private readonly List<BoundingBox> _queryBuffer = new(32);
    private readonly List<StaticBlocker> _entryBuffer = new(32);
    private readonly HashSet<int> _seenHandles = new();
    private readonly List<BoundingBox> _blockers = new();
    private readonly List<bool> _walkableTop = new();
    private readonly List<bool> _enabled = new();
    private readonly List<Action<BoundingBox>> _changeListeners = new();

    /// <summary>Blockers currently in effect. Disabled ones are excluded.</summary>
    public int BlockerCount { get; private set; }

    public SpatialHashGrid(float cellSizeMeters = 4f)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(cellSizeMeters, 0f);
        _cellSize = cellSizeMeters;
    }

    public void Clear()
    {
        _cells.Clear();
        _blockers.Clear();
        _walkableTop.Clear();
        _enabled.Clear();
        BlockerCount = 0;
    }

    /// <summary>Places a blocker and returns its handle, for later <see cref="SetBlockerEnabled"/> or <see cref="ReplaceBlocker"/>.</summary>
    public int AddStaticBlocker(BoundingBox box, bool walkableTop = false)
    {
        int handle = _blockers.Count;
        _blockers.Add(box);
        _walkableTop.Add(walkableTop);
        _enabled.Add(true);
        BlockerCount++;
        InsertIntoCells(handle, box);
        NotifyChanged(box);
        return handle;
    }

    /// <summary>
    /// Calls <paramref name="onChanged"/> with the affected bounds whenever a blocker is placed, switched or resized
    /// (a resize reports the old and the new bounds), so caches built from the blockers, such as the navigation grid
    /// (§8.9), can refresh. Dispose the result to stop listening.
    /// </summary>
    public IDisposable SubscribeBlockerChanges(Action<BoundingBox> onChanged)
    {
        ArgumentNullException.ThrowIfNull(onChanged);
        _changeListeners.Add(onChanged);
        return new ChangeSubscription(this, onChanged);
    }

    /// <summary>
    /// Switches a blocker on or off without moving it. A disabled blocker keeps its cell membership, so
    /// toggling it back on costs nothing.
    /// </summary>
    public void SetBlockerEnabled(int handle, bool enabled)
    {
        ValidateHandle(handle);
        if (_enabled[handle] == enabled)
            return;

        _enabled[handle] = enabled;
        BlockerCount += enabled ? 1 : -1;
        NotifyChanged(_blockers[handle]);
    }

    /// <summary>
    /// Resizes or moves a blocker, re-indexing it into the cells its new bounds touch. Used when a felled
    /// trunk shrinks to a stump and when regrowth restores it.
    /// </summary>
    public void ReplaceBlocker(int handle, BoundingBox box)
    {
        ValidateHandle(handle);
        var previous = _blockers[handle];
        RemoveFromCells(handle, previous);
        _blockers[handle] = box;
        InsertIntoCells(handle, box);
        if (_enabled[handle] && previous != box)
        {
            NotifyChanged(previous);
            NotifyChanged(box);
        }
    }

    public IReadOnlyList<BoundingBox> QueryStaticBlockersNear(float x, float z, float radiusMeters)
    {
        _queryBuffer.Clear();
        _seenHandles.Clear();

        int minCx = CellIndex(x - radiusMeters);
        int maxCx = CellIndex(x + radiusMeters);
        int minCz = CellIndex(z - radiusMeters);
        int maxCz = CellIndex(z + radiusMeters);

        for (int cx = minCx; cx <= maxCx; cx++)
        for (int cz = minCz; cz <= maxCz; cz++)
        {
            if (!_cells.TryGetValue((cx, cz), out var list))
                continue;

            for (int i = 0; i < list.Count; i++)
            {
                int handle = list[i];
                if (!_enabled[handle])
                    continue;

                if (_seenHandles.Add(handle))
                    _queryBuffer.Add(_blockers[handle]);
            }
        }

        return _queryBuffer;
    }

    public IReadOnlyList<StaticBlocker> QueryStaticBlockerEntriesNear(float x, float z, float radiusMeters)
    {
        _entryBuffer.Clear();
        _seenHandles.Clear();

        int minCx = CellIndex(x - radiusMeters);
        int maxCx = CellIndex(x + radiusMeters);
        int minCz = CellIndex(z - radiusMeters);
        int maxCz = CellIndex(z + radiusMeters);

        for (int cx = minCx; cx <= maxCx; cx++)
        for (int cz = minCz; cz <= maxCz; cz++)
        {
            if (!_cells.TryGetValue((cx, cz), out var list))
                continue;

            for (int i = 0; i < list.Count; i++)
            {
                int handle = list[i];
                if (!_enabled[handle])
                    continue;

                if (_seenHandles.Add(handle))
                    _entryBuffer.Add(new StaticBlocker(_blockers[handle], _walkableTop[handle]));
            }
        }

        return _entryBuffer;
    }

    private void InsertIntoCells(int handle, BoundingBox box)
    {
        int minCx = CellIndex(box.Min.X);
        int maxCx = CellIndex(box.Max.X);
        int minCz = CellIndex(box.Min.Z);
        int maxCz = CellIndex(box.Max.Z);

        for (int cx = minCx; cx <= maxCx; cx++)
        for (int cz = minCz; cz <= maxCz; cz++)
        {
            var key = (cx, cz);
            if (!_cells.TryGetValue(key, out var list))
            {
                list = new List<int>(4);
                _cells[key] = list;
            }
            list.Add(handle);
        }
    }

    private void RemoveFromCells(int handle, BoundingBox box)
    {
        int minCx = CellIndex(box.Min.X);
        int maxCx = CellIndex(box.Max.X);
        int minCz = CellIndex(box.Min.Z);
        int maxCz = CellIndex(box.Max.Z);

        for (int cx = minCx; cx <= maxCx; cx++)
        for (int cz = minCz; cz <= maxCz; cz++)
        {
            if (_cells.TryGetValue((cx, cz), out var list))
                list.Remove(handle);
        }
    }

    private void NotifyChanged(BoundingBox box)
    {
        for (int i = 0; i < _changeListeners.Count; i++)
            _changeListeners[i](box);
    }

    private sealed class ChangeSubscription(SpatialHashGrid owner, Action<BoundingBox> handler) : IDisposable
    {
        public void Dispose() => owner._changeListeners.Remove(handler);
    }

    private void ValidateHandle(int handle)
    {
        if ((uint)handle >= (uint)_blockers.Count)
            throw new ArgumentOutOfRangeException(nameof(handle), handle, $"No blocker with handle {handle}.");
    }

    private int CellIndex(float coord) => (int)MathF.Floor(coord / _cellSize);
}
