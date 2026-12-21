using System.Text.Json;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.World;

namespace AmazoniaSombria.Core.Missions;

/// <summary>The period an active mission currently imposes on the clock.</summary>
public readonly record struct MissionClockHold(string MissionId, string Period);

/// <summary>
/// Mission periods as a <b>local</b> clock (§8.17, decisions V03 and V103). An active mission with a
/// <c>forced_time_of_day</c> imposes that period on the player's own view and encounter rules from the moment it
/// starts until its objective whose <c>world_behavior_json</c> carries <c>"time_on_complete"</c> completes; the view
/// then passes through that period and rejoins the world clock (M6: Breu until the last wave, then dawn). A mission
/// with no such objective keeps its period until it ends. The world clock is never held or moved, so the same rule
/// serves a single player today and an online world where every player shares one time of day. The period is derived
/// from mission progress alone, so it returns by itself after a death or a loaded save and needs no save field.
/// </summary>
public sealed class MissionClock
{
    private readonly TimeOfDayPeriods _periods;
    private readonly Dictionary<string, (string ObjectiveId, string Period)> _releases = new(StringComparer.Ordinal);
    private MissionClockHold? _applied;
    private bool _reapply;

    public MissionClock(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _periods = TimeOfDayPeriods.FromBalance(data);

        foreach (var mission in data.Missions.Values)
        {
            if (mission.ForcedTimeOfDay is { } forced && !_periods.IsKnown(forced))
                throw new InvalidDataException($"Mission '{mission.Id}' forces unknown period '{forced}'.");

            foreach (var objective in mission.Objectives)
            {
                if (ReadTimeOnComplete(objective) is not { } period)
                    continue;
                if (!_periods.IsKnown(period))
                    throw new InvalidDataException($"Objective '{objective.Id}' restores unknown period '{period}'.");
                if (!_releases.TryAdd(mission.Id, (objective.Id, period)))
                    throw new InvalidDataException($"Mission '{mission.Id}' has more than one objective with time_on_complete.");
            }
        }
    }

    /// <summary>The hour a period stands for (balance_constants).</summary>
    public float HourOf(string period) => _periods.HourOf(period);

    /// <summary>The local period the mission imposes right now, or null when the view follows the world clock.</summary>
    public MissionClockHold? ResolveHold(MissionRunner missions)
    {
        ArgumentNullException.ThrowIfNull(missions);
        if (missions.GetActiveMission() is not { ForcedTimeOfDay: { } period } mission)
            return null;

        if (_releases.TryGetValue(mission.Id, out var release) &&
            missions.GetObjectiveProgress(mission.Id, release.ObjectiveId)?.IsCompleted == true)
            return null;

        return new MissionClockHold(mission.Id, period);
    }

    /// <summary>Re-sends the current period on the next <see cref="Update"/> (after a respawn or a new clock).</summary>
    public void RequestReapply() => _reapply = true;

    /// <summary>
    /// The change the local clock needs since the last call, or null when none: impose a newly started period, pass
    /// through the <c>time_on_complete</c> period when the objective that carries it releases it, or simply follow the
    /// world clock when a mission with a period ends.
    /// </summary>
    public TimeOfDayRequest? Update(MissionRunner missions)
    {
        var desired = ResolveHold(missions);
        bool reapply = _reapply;
        _reapply = false;
        if (desired == _applied && !(reapply && desired is not null))
            return null;

        var previous = _applied;
        _applied = desired;
        if (desired is { } hold)
            return TimeOfDayRequest.LocalAt(_periods.HourOf(hold.Period));

        if (previous is { } released &&
            _releases.TryGetValue(released.MissionId, out var release) &&
            IsReleaseReached(missions, released.MissionId, release.ObjectiveId))
            return TimeOfDayRequest.LocalThenWorld(_periods.HourOf(release.Period));

        return TimeOfDayRequest.FollowWorld;
    }

    private static bool IsReleaseReached(MissionRunner missions, string missionId, string objectiveId) =>
        missions.GetStatus(missionId) == MissionStatus.Completed ||
        missions.GetObjectiveProgress(missionId, objectiveId)?.IsCompleted == true;

    private static string? ReadTimeOnComplete(MissionObjectiveDefinition objective)
    {
        if (string.IsNullOrWhiteSpace(objective.WorldBehaviorJson))
            return null;

        using var document = JsonDocument.Parse(objective.WorldBehaviorJson);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"Objective '{objective.Id}': expected a world behavior object.");
        return document.RootElement.TryGetProperty("time_on_complete", out var value)
            ? value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : throw new InvalidDataException($"Objective '{objective.Id}': time_on_complete must be a period id.")
            : null;
    }
}
