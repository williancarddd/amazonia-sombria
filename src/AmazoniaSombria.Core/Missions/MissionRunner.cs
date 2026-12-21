using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Missions;

public enum MissionStatus
{
    Locked,
    Available,
    Active,
    Completed,
}

public sealed class ObjectiveProgress
{
    private HashSet<string>? _countedKeys;

    public string ObjectiveId { get; }
    public int RequiredCount { get; }
    public int CurrentCount { get; private set; }
    public bool IsCompleted => CurrentCount >= RequiredCount;

    public ObjectiveProgress(string objectiveId, int requiredCount)
    {
        ObjectiveId = objectiveId;
        RequiredCount = Math.Max(1, requiredCount);
    }

    public bool Advance(int delta)
    {
        if (delta <= 0 || IsCompleted)
            return false;

        int next = Math.Min(RequiredCount, CurrentCount + delta);
        if (next == CurrentCount)
            return false;

        CurrentCount = next;
        return true;
    }

    /// <summary>Counts <paramref name="key"/> once: reporting the same thing again (a stone already turned) changes nothing.</summary>
    public bool AdvanceOnce(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        if (IsCompleted)
            return false;
        _countedKeys ??= new HashSet<string>(StringComparer.Ordinal);
        return _countedKeys.Add(key) && Advance(1);
    }

    public void RestoreCount(int count) => CurrentCount = Math.Clamp(count, 0, RequiredCount);

    /// <summary>Restores the distinct things already counted (from the save); the count follows them.</summary>
    public void RestoreKeys(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        _countedKeys = new HashSet<string>(keys, StringComparer.Ordinal);
        RestoreCount(_countedKeys.Count);
    }
}

/// <summary>
/// Something that happened in the world, offered to the current objective of every active mission.
/// <see cref="WorldPosition"/> is where it happened (the player for <c>reach</c>/<c>stealth</c>/<c>puzzle</c>, the
/// escorted ally for <c>escort</c>). <see cref="TargetId"/> names what it happened to; for <c>puzzle</c> it is the
/// aligned stone's prop key (<see cref="MissionWorldBindings.PropKey"/>). <see cref="AlarmRaised"/> reports that an
/// enemy is engaged with the player right now, which a <c>stealth</c> goal does not accept.
/// </summary>
public readonly record struct MissionTrigger(
    string ObjectiveType,
    string? TargetId = null,
    int Count = 1,
    Vector3 WorldPosition = default,
    bool AlarmRaised = false);

/// <summary>
/// Data-driven sequential mission state machine (I-12: zero hardcoded mission IDs; R-10: unlocks zones on completion).
/// </summary>
public sealed class MissionRunner
{
    private readonly GameDataSet _data;
    private readonly IEventBus _events;
    private readonly RootSealSet _rootSeals;
    private readonly ObjectiveHandlerRegistry _handlers;
    private readonly IObjectiveStateProbe? _stateProbe;
    private readonly MissionDefinition[] _orderedMissions;
    private readonly Dictionary<string, MissionObjectiveDefinition[]> _orderedObjectives = new(StringComparer.Ordinal);
    private IReadOnlyList<MissionDefinition>? _availableMissions;
    private readonly Dictionary<string, MissionStatus> _statuses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, ObjectiveProgress>> _progress = new(StringComparer.Ordinal);
    private readonly HashSet<string> _completedMissions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failedMissions = new(StringComparer.Ordinal);
    private (string MissionId, string ObjectiveId)? _dueGuidance;

    public IReadOnlySet<string> CompletedMissions => _completedMissions;

    /// <summary>Goal points and radii of the positional objectives (reach, stealth, escort, defense, puzzle).</summary>
    public ObjectiveGoals Goals { get; }

    /// <summary>The NPC reminder of each objective and whether it plays when the objective becomes current.</summary>
    public ObjectiveGuidance Guidance { get; }

    /// <param name="goals">Positional goals; defaults to the objectives' own marker columns (no world map).</param>
    /// <param name="stateProbe">
    /// Session state that may already satisfy an objective when it becomes current (class chosen, items in the
    /// Bornal). Without it, objectives advance on triggers only.
    /// </param>
    /// <param name="handlers">Objective rules; defaults to <see cref="ObjectiveHandlerRegistry.CreateDefault"/>.</param>
    public MissionRunner(
        GameDataSet data,
        IEventBus events,
        RootSealSet rootSeals,
        ObjectiveGoals? goals = null,
        IObjectiveStateProbe? stateProbe = null,
        ObjectiveHandlerRegistry? handlers = null)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _rootSeals = rootSeals ?? throw new ArgumentNullException(nameof(rootSeals));
        Goals = goals ?? new ObjectiveGoals(data);
        Guidance = new ObjectiveGuidance(data);
        _handlers = handlers ?? ObjectiveHandlerRegistry.CreateDefault(Goals);
        _stateProbe = stateProbe;

        _orderedMissions = _data.Missions.Values.OrderBy(m => m.SequenceOrder).ToArray();
        foreach (var mission in _orderedMissions)
        {
            _orderedObjectives[mission.Id] = mission.Objectives.OrderBy(o => o.StepOrder).ToArray();
            _statuses[mission.Id] = string.IsNullOrEmpty(mission.PrerequisiteMissionId)
                ? MissionStatus.Available
                : MissionStatus.Locked;
        }
    }

    public MissionStatus GetStatus(string missionId) =>
        _statuses.TryGetValue(missionId, out var status) ? status : MissionStatus.Locked;

    public MissionDefinition? GetActiveMission()
    {
        foreach (var mission in _orderedMissions)
        {
            if (GetStatus(mission.Id) == MissionStatus.Active)
                return mission;
        }
        return null;
    }

    public IReadOnlyList<MissionDefinition> GetAvailableMissions() =>
        _availableMissions ??= Array.AsReadOnly(
            _orderedMissions.Where(m => GetStatus(m.Id) == MissionStatus.Available).ToArray());

    private void SetStatus(string missionId, MissionStatus status)
    {
        _statuses[missionId] = status;
        _availableMissions = null;
    }

    public MissionObjectiveDefinition? GetCurrentObjective(string missionId)
    {
        if (GetStatus(missionId) != MissionStatus.Active ||
            !_orderedObjectives.TryGetValue(missionId, out var objectives) ||
            !_progress.TryGetValue(missionId, out var map))
            return null;

        foreach (var obj in objectives)
        {
            if (map.TryGetValue(obj.Id, out var prog) && !prog.IsCompleted)
                return obj;
        }
        return null;
    }

    public ObjectiveProgress? GetObjectiveProgress(string missionId, string objectiveId) =>
        _progress.TryGetValue(missionId, out var map) && map.TryGetValue(objectiveId, out var prog)
            ? prog
            : null;

    public void RestoreState(
        IEnumerable<(string MissionId, MissionStatus Status)> missions,
        IEnumerable<(string ObjectiveId, int CurrentCount)> objectives,
        IEnumerable<string>? failedMissionIds = null)
    {
        _completedMissions.Clear();
        _failedMissions.Clear();
        _progress.Clear();
        _dueGuidance = null;

        foreach (var (missionId, status) in missions)
        {
            if (!_data.Missions.TryGetValue(missionId, out var def))
                continue;

            SetStatus(missionId, status);
            if (status == MissionStatus.Completed)
                _completedMissions.Add(missionId);
            else if (status == MissionStatus.Active)
            {
                var map = new Dictionary<string, ObjectiveProgress>(StringComparer.Ordinal);
                foreach (var obj in def.Objectives)
                    map[obj.Id] = new ObjectiveProgress(obj.Id, obj.RequiredCount);
                _progress[missionId] = map;
            }
        }

        foreach (var (objId, count) in objectives)
        {
            foreach (var map in _progress.Values)
            {
                if (map.TryGetValue(objId, out var prog))
                    prog.RestoreCount(count);
            }
        }

        foreach (var missionId in failedMissionIds ?? [])
        {
            if (GetStatus(missionId) == MissionStatus.Active)
                _failedMissions.Add(missionId);
        }

        // Ensure story progression never stalls on loaded saves: any Locked mission whose prerequisite
        // is absent or already completed must be Available.
        foreach (var mission in _data.Missions.Values)
        {
            if (GetStatus(mission.Id) == MissionStatus.Locked &&
                (string.IsNullOrEmpty(mission.PrerequisiteMissionId) || _completedMissions.Contains(mission.PrerequisiteMissionId)))
            {
                SetStatus(mission.Id, MissionStatus.Available);
            }
        }
    }

    /// <summary>
    /// Reconciles an objective with the distinct world actions persisted in the profile (the seal stones already
    /// aligned): they count once each, so aligning one of them again cannot advance the objective twice.
    /// </summary>
    public void RestoreObjectiveKeys(string missionId, string objectiveId, IEnumerable<string> keys)
    {
        GetObjectiveProgress(missionId, objectiveId)?.RestoreKeys(keys);
    }

    /// <summary>
    /// The reminder dialogue an objective owes right now (data: <c>reminder_on_start</c>, see
    /// <see cref="ObjectiveGuidance"/>), taken once: it is owed when the objective became current because the previous
    /// one completed, by its trigger or by a reconcile of an action done out of order, so both paths play the same
    /// guidance. Nothing is owed once the mission has moved past that objective.
    /// </summary>
    public bool TryTakeDueGuidance(out string dialogueId)
    {
        dialogueId = string.Empty;
        if (_dueGuidance is not { } due)
            return false;

        _dueGuidance = null;
        if (GetCurrentObjective(due.MissionId)?.Id != due.ObjectiveId || Guidance.ReminderOf(due.ObjectiveId) is not { } id)
            return false;

        dialogueId = id;
        return true;
    }

    /// <summary>Forgets an owed guidance without playing it (throwaway or debug path choices).</summary>
    public void DiscardDueGuidance() => _dueGuidance = null;

    /// <summary>The latest completion decides: the objective now current owes its guidance, or nothing is owed.</summary>
    private void NoteObjectiveBecameCurrent(string missionId)
    {
        var current = GetCurrentObjective(missionId);
        _dueGuidance = current is not null && Guidance.PlaysOnStart(current.Id) ? (missionId, current.Id) : null;
    }

    public bool TryStartMission(string missionId)
    {
        if (!_data.Missions.TryGetValue(missionId, out var mission))
            return false;

        if (GetStatus(missionId) != MissionStatus.Available)
            return false;

        SetStatus(missionId, MissionStatus.Active);
        var map = new Dictionary<string, ObjectiveProgress>(StringComparer.Ordinal);
        foreach (var obj in mission.Objectives)
            map[obj.Id] = new ObjectiveProgress(obj.Id, obj.RequiredCount);
        _progress[missionId] = map;

        _events.Publish(new MissionStarted(missionId));
        ReconcileMission(missionId);
        return true;
    }

    /// <summary>
    /// Re-checks the current objective of every active mission against the session state (see
    /// <see cref="IObjectiveStateProbe"/>). Call once after a save is fully restored, so a profile saved while an
    /// objective was already satisfied out of order resumes instead of staying stuck.
    /// </summary>
    public void ReconcileActiveMissions()
    {
        foreach (var mission in _orderedMissions)
        {
            if (GetStatus(mission.Id) == MissionStatus.Active)
                ReconcileMission(mission.Id);
        }
    }

    /// <summary>
    /// Advances the current objective of <paramref name="missionId"/> to what the session already satisfies, then
    /// repeats for the next objective while each one completes. Each pass completes an objective or stops, so the
    /// loop ends after at most one pass per objective. Triggers only reach the current objective, so this is what
    /// keeps an action done out of order (path chosen before the talk step, belongings picked up early) from being
    /// lost (R2-01, R2-02).
    /// </summary>
    private void ReconcileMission(string missionId)
    {
        if (_stateProbe is null)
            return;

        while (GetStatus(missionId) == MissionStatus.Active && GetCurrentObjective(missionId) is { } objective)
        {
            var prog = _progress[missionId][objective.Id];
            if (_stateProbe.GetSatisfiedCount(objective) is not int satisfied || satisfied <= prog.CurrentCount)
                return;

            prog.RestoreCount(satisfied);
            _events.Publish(new ObjectiveUpdated(
                missionId,
                objective.Id,
                prog.CurrentCount,
                prog.RequiredCount,
                prog.IsCompleted));

            if (!prog.IsCompleted)
                return;

            if (GetCurrentObjective(missionId) is null)
            {
                CompleteMission(missionId);
                return;
            }

            // Completed out of order: the next objective is current now, exactly as if its trigger had completed it.
            NoteObjectiveBecameCurrent(missionId);
        }
    }

    public bool RestartActiveMission(string missionId)
    {
        if (GetStatus(missionId) != MissionStatus.Active || !_data.Missions.ContainsKey(missionId))
            return false;

        SetStatus(missionId, MissionStatus.Available);
        _progress.Remove(missionId);
        return TryStartMission(missionId);
    }

    /// <summary>True while a lost mission waits to be taken again (V97): restarted, its first objective still open.</summary>
    public bool IsFailed(string missionId) => _failedMissions.Contains(missionId);

    /// <summary>
    /// The mission was lost (the escorted ally fell): it restarts from its first objective and stays marked as failed
    /// until the player completes an objective of it again, which publishes <see cref="MissionRetried"/>.
    /// </summary>
    public bool FailMission(string missionId)
    {
        if (GetStatus(missionId) != MissionStatus.Active)
            return false;

        // Marked first, so whoever hears MissionStarted from the restart can tell it from a new mission.
        _failedMissions.Add(missionId);
        if (RestartActiveMission(missionId))
            return true;
        _failedMissions.Remove(missionId);
        return false;
    }

    /// <summary>
    /// Routes a gameplay trigger to the current active objective of every active mission. Cheap enough to call every
    /// step (no allocation): positional objectives receive the player's or the ally's position continuously.
    /// </summary>
    public bool NotifyTrigger(in MissionTrigger trigger)
    {
        bool anyChanged = false;

        // The ordered array, not the status map: completing a mission writes statuses during the loop.
        foreach (var mission in _orderedMissions)
        {
            string missionId = mission.Id;
            if (GetStatus(missionId) != MissionStatus.Active)
                continue;

            var currentObjective = GetCurrentObjective(missionId);
            if (currentObjective is null)
                continue;

            var handler = _handlers.Get(currentObjective.ObjectiveType);
            if (handler is null)
                continue;

            var prog = _progress[missionId][currentObjective.Id];
            if (!handler.TryApply(currentObjective, prog, in trigger))
                continue;

            anyChanged = true;
            _events.Publish(new ObjectiveUpdated(
                missionId,
                currentObjective.Id,
                prog.CurrentCount,
                prog.RequiredCount,
                prog.IsCompleted));

            if (prog.IsCompleted && _failedMissions.Remove(missionId))
                _events.Publish(new MissionRetried(missionId));

            if (prog.IsCompleted && GetCurrentObjective(missionId) is null)
                CompleteMission(missionId);
            else if (prog.IsCompleted)
            {
                NoteObjectiveBecameCurrent(missionId);
                ReconcileMission(missionId);
            }
        }

        return anyChanged;
    }

    /// <summary>
    /// Subscribes to standard EventBus gameplay events so kills, pickups, and dialogues advance objectives automatically.
    /// </summary>
    public IDisposable AttachToEventBus()
    {
        var subs = new List<IDisposable>
        {
            _events.Subscribe<ActorKilled>(e =>
            {
                if (string.IsNullOrEmpty(e.DefinitionId))
                    return;

                bool isBoss = _data.Enemies.TryGetValue(e.DefinitionId, out var enemy) && enemy.IsBoss;
                NotifyTrigger(new MissionTrigger(isBoss ? "boss" : "eliminate", e.DefinitionId, 1, e.Position));
            }),
            _events.Subscribe<ItemCollected>(e =>
                NotifyTrigger(new MissionTrigger("collect", e.ItemId, e.Quantity))),
            _events.Subscribe<DialogueFinished>(e =>
                NotifyTrigger(new MissionTrigger("talk", e.DialogueId, 1))),
        };

        return new CompositeSubscription(subs);
    }

    /// <summary>
    /// Completion effects (§8.17): the zone's Root Seals open where they stand (<see cref="RootSealSet"/>), then
    /// <see cref="MissionCompleted"/> carries the rewards to the session, the single place that grants them.
    /// </summary>
    private void CompleteMission(string missionId)
    {
        var mission = _data.Missions[missionId];
        SetStatus(missionId, MissionStatus.Completed);
        _completedMissions.Add(missionId);

        if (!string.IsNullOrEmpty(mission.UnlocksZoneId))
            _rootSeals.UnlockZone(mission.UnlocksZoneId, _events);

        _events.Publish(new MissionCompleted(
            mission.Id,
            mission.RewardXp,
            mission.RewardAmber,
            mission.UnlocksZoneId));

        // Unlock downstream missions whose prerequisite was just satisfied
        foreach (var candidate in _data.Missions.Values)
        {
            if (_statuses[candidate.Id] == MissionStatus.Locked &&
                string.Equals(candidate.PrerequisiteMissionId, missionId, StringComparison.Ordinal))
            {
                SetStatus(candidate.Id, MissionStatus.Available);
            }
        }
    }

    private sealed class CompositeSubscription(List<IDisposable> items) : IDisposable
    {
        public void Dispose()
        {
            for (int i = 0; i < items.Count; i++)
                items[i].Dispose();
            items.Clear();
        }
    }
}
