using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Navigation;

/// <summary>
/// One agent's steering toward a goal (§8.9): straight at it while the grid line is clear, otherwise along an A*
/// route from <see cref="NavigationService"/>, replanned every <see cref="ReplanIntervalSeconds"/> (spec: 0.25–0.5 s)
/// or at once when the goal jumps (a new state, a new target).
/// </summary>
/// <remarks>
/// Agents spawned together would replan on the same step forever, so each follower shifts its cadence by its own
/// phase offset. A search that finds no route starts a backoff during which a goal jump never forces another search,
/// and its goal cell is remembered for a while: chasing a target that stays unreachable (an island, a sealed zone)
/// costs one failed search per backoff, not one per jump.
/// </remarks>
public sealed class PathFollower
{
    /// <summary>
    /// A goal moving further than this since the last plan forces an immediate replan: a new goal (another state or
    /// target), not a target drifting at run speed between two spaced replans.
    /// </summary>
    public const float GoalJumpReplanMeters = 4f;

    /// <summary>After a search finds no route the next one waits this many intervals (unreachable target, no thrash).</summary>
    public const float FailedPlanBackoff = 4f;

    /// <summary>How long a goal cell whose search failed is remembered, in replan intervals.</summary>
    public const float FailedGoalMemoryIntervals = 10f;

    /// <summary>A goal within this many cells (Chebyshev) of a remembered failed goal is not searched again.</summary>
    public const int FailedGoalMatchCells = 2;

    private const int FailedGoalCapacity = 8;

    private readonly NavigationService _navigation;
    private readonly List<Vector3> _path = new(16);
    private readonly NavCell[] _failedCells = new NavCell[FailedGoalCapacity];
    private readonly float[] _failedUntil = new float[FailedGoalCapacity];
    private int _failedNext;
    private float _clockSeconds;
    private int _index;
    private float _replanRemaining;
    private float _backoffRemaining;
    private Vector3 _plannedGoal;
    private bool _hasPlan;
    private bool _direct = true;

    /// <param name="phaseOffsetSeconds">
    /// Extra delay, in [0, interval), before the first periodic replan after a fresh plan, so agents spawned on the
    /// same step spread their searches over the interval (callers derive it from the agent's id).
    /// </param>
    public PathFollower(
        NavigationService navigation, float replanIntervalSeconds, float waypointReachMeters, float phaseOffsetSeconds = 0f)
    {
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(replanIntervalSeconds, 0f);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(waypointReachMeters, 0f);
        ArgumentOutOfRangeException.ThrowIfNegative(phaseOffsetSeconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(phaseOffsetSeconds, replanIntervalSeconds);
        ReplanIntervalSeconds = replanIntervalSeconds;
        WaypointReachMeters = waypointReachMeters;
        PhaseOffsetSeconds = phaseOffsetSeconds;
    }

    public float ReplanIntervalSeconds { get; }
    public float WaypointReachMeters { get; }
    public float PhaseOffsetSeconds { get; }

    /// <summary>The current route (start cell first), empty while moving straight.</summary>
    public IReadOnlyList<Vector3> Path => _path;

    /// <summary>True while steering along an A* route rather than straight at the goal.</summary>
    public bool IsFollowingRoute => !_direct && _index < _path.Count;

    /// <summary>Plans run so far (diagnostics and tests).</summary>
    public int PlanCount { get; private set; }

    /// <summary>A* searches run so far, failed ones included (diagnostics and tests).</summary>
    public int SearchCount { get; private set; }

    /// <summary>
    /// A* phase offset of an agent: a well-spread fraction of the interval from its id (golden-ratio hashing), so
    /// agents spawned on the same step replan on different steps.
    /// </summary>
    public static float PhaseOffsetFor(int agentKey, float replanIntervalSeconds)
    {
        uint hash = unchecked((uint)agentKey * 2654435761u);
        float offset = (hash >> 8) / 16777216f * replanIntervalSeconds;
        return MathF.Min(offset, MathF.BitDecrement(replanIntervalSeconds));
    }

    /// <summary>Horizontal unit direction to walk this step, or zero at the goal.</summary>
    public Vector3 Steer(Vector3 position, Vector3 goal, float deltaSeconds)
    {
        _clockSeconds += deltaSeconds;
        _replanRemaining -= deltaSeconds;
        _backoffRemaining -= deltaSeconds;
        bool goalJumped = HorizontalDistance(goal, _plannedGoal) > GoalJumpReplanMeters;
        if (!_hasPlan || _replanRemaining <= 0f || (goalJumped && _backoffRemaining <= 0f))
            Replan(position, goal);

        if (_direct)
            return HorizontalDirection(position, goal);

        while (_index < _path.Count && HorizontalDistance(position, _path[_index]) <= WaypointReachMeters)
            _index++;

        return _index < _path.Count
            ? HorizontalDirection(position, _path[_index])
            : HorizontalDirection(position, goal);
    }

    /// <summary>Forgets the route and the failed goals (teleport, respawn, state reset).</summary>
    public void Reset()
    {
        _hasPlan = false;
        _direct = true;
        _path.Clear();
        _index = 0;
        _backoffRemaining = 0f;
        Array.Clear(_failedUntil);
    }

    private void Replan(Vector3 position, Vector3 goal)
    {
        bool fresh = !_hasPlan;
        _hasPlan = true;
        _plannedGoal = goal;
        _replanRemaining = ReplanIntervalSeconds + (fresh ? PhaseOffsetSeconds : 0f);
        PlanCount++;

        if (_navigation.IsDirectlyWalkable(position, goal))
        {
            _direct = true;
            _path.Clear();
            return;
        }

        // No route at all (goal sealed off, out of the search window): keep pressing straight, as before A*,
        // and wait longer before searching again. A goal next to one that already failed is not searched again
        // until that failure expires: only a search that actually ran is remembered, so a still goal is retried
        // (the failure may have come from where the agent stood, or a blocker may have gone).
        var goalCell = _navigation.Grid.WorldToCell(goal);
        bool remembered = IsRememberedFailure(goalCell);
        bool found = !remembered && Search(position, goal);
        _direct = !found || _path.Count < 2;
        _index = 1;
        if (found)
            return;

        _path.Clear();
        _replanRemaining = ReplanIntervalSeconds * FailedPlanBackoff;
        _backoffRemaining = _replanRemaining;
        if (!remembered)
            RememberFailure(goalCell);
    }

    private bool Search(Vector3 position, Vector3 goal)
    {
        SearchCount++;
        return _navigation.TryFindPath(position, goal, _path);
    }

    private bool IsRememberedFailure(NavCell cell)
    {
        for (int i = 0; i < FailedGoalCapacity; i++)
        {
            if (_failedUntil[i] <= _clockSeconds)
                continue;
            var failed = _failedCells[i];
            if (Math.Max(Math.Abs(failed.X - cell.X), Math.Abs(failed.Z - cell.Z)) <= FailedGoalMatchCells)
                return true;
        }
        return false;
    }

    private void RememberFailure(NavCell cell)
    {
        _failedCells[_failedNext] = cell;
        _failedUntil[_failedNext] = _clockSeconds + ReplanIntervalSeconds * FailedGoalMemoryIntervals;
        _failedNext = (_failedNext + 1) % FailedGoalCapacity;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private static Vector3 HorizontalDirection(Vector3 from, Vector3 to)
    {
        var delta = new Vector3(to.X - from.X, 0f, to.Z - from.Z);
        float lenSq = delta.LengthSquared();
        return lenSq > 0.0001f ? delta / MathF.Sqrt(lenSq) : Vector3.Zero;
    }
}
