using AmazoniaSombria.Core.Missions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Sole owner of the map's pickups and Fear Traces (§4.4, §8.20.12): which ones are available right now, which pickups
/// were taken for good (saved) and which herbs are regrowing (not saved). The scene only draws them and forwards the
/// interaction; it never decides on its own whether a map item shows up.
/// </summary>
public sealed class CollectibleSet
{
    private readonly HashSet<string> _collected = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _regrowing = new(StringComparer.Ordinal);
    private readonly List<string> _regrown = new(); // reused key snapshot for Update
    private readonly float _respawnSeconds;

    /// <param name="respawnSeconds">`pickup_respawn_s` from balance_constants: time before a regrowing pickup is back.</param>
    public CollectibleSet(IReadOnlyList<PickupPlacement> pickups, IReadOnlyList<CluePlacement> clues, float respawnSeconds)
    {
        Pickups = pickups;
        Clues = clues;
        _respawnSeconds = MathF.Max(0f, respawnSeconds);
    }

    public IReadOnlyList<PickupPlacement> Pickups { get; }

    public IReadOnlyList<CluePlacement> Clues { get; }

    /// <summary>Non-respawning pickups taken for good, for the save (`player_collected_pickups`).</summary>
    public IReadOnlyCollection<string> CollectedKeys => _collected;

    /// <summary>Bumped whenever availability may have changed (pickup taken, herb regrown, save restored).</summary>
    public int Version { get; private set; }

    /// <summary>Restores the pickups taken for good from a save.</summary>
    public void Restore(IEnumerable<string>? collectedKeys)
    {
        _collected.Clear();
        _regrowing.Clear();
        if (collectedKeys is not null)
            _collected.UnionWith(collectedKeys);
        Version++;
    }

    /// <summary>
    /// A pickup is on the ground when it has not been taken (or has regrown) and, if it belongs to a mission, that
    /// mission is active: the M2 hunters' belongings exist only while the M2 asks for them.
    /// </summary>
    public bool IsAvailable(PickupPlacement pickup, Func<string, MissionStatus> missionStatus)
    {
        if (_collected.Contains(pickup.Key) || _regrowing.ContainsKey(pickup.Key))
            return false;
        return pickup.MissionId is null || missionStatus(pickup.MissionId) == MissionStatus.Active;
    }

    /// <summary>
    /// A Fear Trace can be investigated once the mission of its dialogue is active or done; before that it is only
    /// scenery, so no trace shows up ahead of the context the script gives it (GDD_ROTEIRO_MISSOES).
    /// </summary>
    public static bool IsInvestigable(string? dialogueMissionId, Func<string, MissionStatus> missionStatus)
    {
        if (dialogueMissionId is null)
            return true;
        var status = missionStatus(dialogueMissionId);
        return status is MissionStatus.Active or MissionStatus.Completed;
    }

    /// <summary>
    /// Marks the pickup as taken: for good (saved) unless it regrows, in which case it comes back after
    /// <c>pickup_respawn_s</c>. Returns false when it was not available.
    /// </summary>
    public bool TryCollect(PickupPlacement pickup, Func<string, MissionStatus> missionStatus)
    {
        if (!IsAvailable(pickup, missionStatus))
            return false;
        if (pickup.Respawn)
            _regrowing[pickup.Key] = _respawnSeconds;
        else
            _collected.Add(pickup.Key);
        Version++;
        return true;
    }

    /// <summary>Advances the regrowth timers.</summary>
    public void Update(float dt)
    {
        if (_regrowing.Count == 0)
            return;
        _regrown.Clear();
        _regrown.AddRange(_regrowing.Keys); // snapshot: the dictionary is written below
        bool anyBack = false;
        foreach (var key in _regrown)
        {
            float left = _regrowing[key] - dt;
            if (left <= 0f)
            {
                _regrowing.Remove(key);
                anyBack = true;
            }
            else
            {
                _regrowing[key] = left;
            }
        }
        if (anyBack)
            Version++;
    }
}
