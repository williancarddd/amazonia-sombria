using System.Globalization;
using System.Text.Json;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Navigation;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgSessionController
{
    // Forced mission periods (V03): derived from mission progress each step, see ConsumePendingForcedTimeOfDay.
    private readonly MissionClock _missionClock;

    /// <summary>Reports the player's position to a current reach objective; Core decides arrival (§8.17).</summary>
    private void CheckReachObjectives(Vector3 playerPosition)
    {
        if (CurrentObjectiveOfType("reach") is not { } obj)
            return;
        Missions.NotifyTrigger(new MissionTrigger("reach", obj.TargetId, 1, playerPosition));
    }

    /// <summary>
    /// Reports the player's position and whether an enemy is engaged with them to a current stealth objective; Core
    /// decides whether that passes (§8.17). Here only the feedback: a toast when the goal is reached under alarm.
    /// </summary>
    private void CheckStealthObjectives(Vector3 playerPosition)
    {
        if (CurrentObjectiveOfType("stealth") is not { } obj || !Missions.Goals.IsWithinGoal(obj, playerPosition))
            return;

        bool alarmRaised = IsAnyEnemyEngaged();
        if (Missions.NotifyTrigger(new MissionTrigger("stealth", obj.TargetId, 1, playerPosition, alarmRaised)))
        {
            ShowToast(_text.Get("ui.toast.stealth_passed"), 3.6f);
            _events.Publish(new UiFeedback(UiSound.Confirm));
        }
        else if (alarmRaised && _stealthSpottedToastCooldown <= 0f)
        {
            _stealthSpottedToastCooldown = 4.0f;
            ShowToast(_text.Get("ui.toast.stealth_spotted"), 3.6f);
        }
    }

    private MissionObjectiveDefinition? CurrentObjectiveOfType(string objectiveType)
    {
        var active = Missions.GetActiveMission();
        var obj = active is null ? null : Missions.GetCurrentObjective(active.Id);
        return obj is not null && string.Equals(obj.ObjectiveType, objectiveType, StringComparison.OrdinalIgnoreCase)
            ? obj
            : null;
    }

    /// <summary>The alarm the stealth rule reads: a simulated, living enemy is chasing or attacking right now.</summary>
    private bool IsAnyEnemyEngaged()
    {
        for (int i = 0; i < Enemies.Count; i++)
        {
            var e = Enemies[i];
            if (_activity.IsActive(e.Actor.Id) && e.Actor.Health is { IsAlive: true } &&
                e.Brain.CurrentStateId is EnemyStateId.Chase or EnemyStateId.Attack)
                return true;
        }
        return false;
    }

    /// <summary>True while the player is alive and at least one active living enemy is attacking the player.</summary>
    public bool IsPlayerUnderAttack
    {
        get
        {
            if (IsPlayerDying || PlayerActor.Health is not { IsAlive: true })
                return false;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (_activity.IsActive(e.Actor.Id) && e.Actor.Health is { IsAlive: true } &&
                    e.Brain.CurrentStateId == EnemyStateId.Attack && e.Brain.Context.TargetIsPlayer)
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Plays the guidance an objective owes on becoming current (data: <c>reminder_on_start</c>, decided by
    /// <see cref="MissionRunner.TryTakeDueGuidance"/>) once nothing else holds the screen: right after the Totem in
    /// M1, or after the talk that completed a path step chosen out of order.
    /// </summary>
    private bool TryStartDueGuidance()
    {
        if (ActiveModal != RpgModalKind.None || IsPlayerDying || Dialogue.IsActive ||
            !Missions.TryTakeDueGuidance(out string dialogueId) || !Dialogue.TryStart(dialogueId, _data, _events))
            return false;

        ActiveModal = RpgModalKind.Dialogue;
        return true;
    }

    private void SyncDynamicMissionContent()
    {
        TryStartPendingBossDialogue();
        TryStartDueGuidance();

        var active = Missions.GetActiveMission();
        var currentObj = active is not null ? Missions.GetCurrentObjective(active.Id) : null;

        string? currentObjId = currentObj?.Id;
        bool objectiveChanged = !string.Equals(currentObjId, _lastDynamicObjectiveId, StringComparison.Ordinal);
        _lastDynamicObjectiveId = currentObjId;
        SyncMarkerDialogue(active, currentObj);
        if (active is not null && currentObj is not null &&
            _missionWorld.Get(currentObj.Id) is not EliminationWorldBinding &&
            Missions.GetObjectiveProgress(active.Id, currentObj.Id) is { } currentProgress)
        {
            var replenishments = Spawns.CollectReplenishmentsForObjective(
                active, currentObj, currentProgress, IsActorAlive, RootSeals.IsZoneUnlocked, objectiveChanged);
            for (int i = 0; i < replenishments.Count; i++)
            {
                var item = replenishments[i];
                if (item.PreviousDeadActorId is { } oldId)
                    RemoveEnemyByActorId(oldId);
                if (_data.Enemies.TryGetValue(item.Slot.Spawner.EnemyId, out var enemyDef))
                {
                    var unit = SpawnEnemy(enemyDef,
                        PlaceOnGround(item.Slot.PositionXZ.X, item.Slot.PositionXZ.Y),
                        item.Slot.PatrolRadiusMeters);
                    Spawns.BindActor(item.Slot.SlotIndex, unit.Actor.Id);
                }
            }
        }

        if (objectiveChanged)
        {
            Interactables.RemoveAll(i => i.Kind == "seal_stone");
            ResetDefenseWave();
            _markerEncounterSpawned = false;
            _markerEncounterUnits.Clear();
            if (ActiveEscort is { IsRescued: false } escort)
            {
                Actors.Remove(escort.Actor.Id);
                Interactables.RemoveAll(i => i.Kind == "escort");
                ActiveEscort = null;
                _escortBinding = null;
                _escortHunters.Clear();
            }
        }

        if (currentObj is null)
            return;

        switch (_missionWorld.Get(currentObj.Id))
        {
            case EscortWorldBinding escortBinding when ActiveEscort is null ||
                (ActiveEscort.IsRescued && ActiveEscort.EscortId != currentObj.TargetId):
                SpawnEscort(currentObj, escortBinding);
                break;
            case PuzzleWorldBinding puzzle when objectiveChanged:
                foreach (var prop in puzzle.Props)
                {
                    string key = MissionWorldBindings.PropKey(prop);
                    if (!_alignedSealStones.Contains(key))
                        Interactables.Add(new WorldInteractable(key, "seal_stone", _text.Get("ui.interact.seal_stone"),
                            PlaceOnGround(prop.Position.X, prop.Position.Y), new Color(112, 224, 242),
                            RadiusMeters: Missions.Goals.PuzzleAlignRadiusMeters));
                }
                break;
            case EliminationWorldBinding encounter:
                UpdateMarkerEncounter(currentObj, encounter, active!);
                break;
            case DefenseWorldBinding defense:
                UpdateDefense(currentObj, defense, active!);
                break;
            // A boss scene (defeat dialogue of the previous form) plays before the next boss takes over the arena.
            case BossWorldBinding boss when _spawnedBossObjectiveId != currentObj.Id && !IsBossSceneHeld:
                _spawnedBossObjectiveId = currentObj.Id;
                var position = PlaceOnGround(boss.Position.X, boss.Position.Y);
                var unit = SpawnEnemy(boss.Enemy, position, patrolRadiusMeters: 6.0f);
                // The boss enters once per objective: spawned fresh after a player death (V13) it returns silently,
                // without its intro burst and toast a second time.
                if (_announcedBossObjectiveId == currentObj.Id)
                    break;
                _announcedBossObjectiveId = currentObj.Id;
                var phase = unit.BossPhases!.CurrentPhase;
                _events.Publish(new BossPhaseChanged(boss.Enemy.Id, phase.PhaseIndex, phase.Name, position));
                var bossEncounter = _bossEncounters[boss.Enemy.Id];
                if (bossEncounter.SpawnToastKey is { } toastKey)
                    ShowToast(_text.Get(toastKey), 4.6f);
                QueueBossDialogue(bossEncounter.IntroDialogueId);
                break;
        }
    }

    /// <summary>The boss objective whose entrance (phase burst and toast) was already shown this session.</summary>
    private string? _announcedBossObjectiveId;

    // Boss scenes (<c>boss_phase</c> dialogues named by a boss's behavior_json, §8.13): queued once, played when nothing
    // else holds the screen. Not saved: a scene with a journal clue is not queued again once the clue is in the Diário.
    private readonly HashSet<string> _queuedBossDialogueIds = new(StringComparer.Ordinal);
    private string? _pendingBossDialogueId;

    /// <summary>True while a boss scene waits to play or is on screen, so the next boss does not take over under it.</summary>
    private bool IsBossSceneHeld =>
        _pendingBossDialogueId is not null ||
        (ActiveModal == RpgModalKind.Dialogue && Dialogue.ActiveDialogue is { IsBossPhase: true });

    /// <summary>Queues a boss scene to play once per session; a scene whose clue the Diário already holds never returns.</summary>
    private void QueueBossDialogue(string? dialogueId)
    {
        if (dialogueId is null || Dialogue.DiscoveredClueDialogueIds.Contains(dialogueId) ||
            !_queuedBossDialogueIds.Add(dialogueId))
            return;

        _pendingBossDialogueId = dialogueId;
    }

    private void TryStartPendingBossDialogue()
    {
        if (_pendingBossDialogueId is not { } dialogueId || ActiveModal != RpgModalKind.None || IsPlayerDying ||
            Dialogue.IsActive || PlayerActor.Health is not { IsAlive: true })
            return;

        _pendingBossDialogueId = null;
        if (!Dialogue.TryStart(dialogueId, _data, _events))
            return;

        ActiveModal = RpgModalKind.Dialogue;
        _events.Publish(new UiFeedback(UiSound.Select));
    }

    private string? _markerDialogueObjectiveId;
    private readonly List<ActorId> _defenseWave = new();

    private void SyncMarkerDialogue(MissionDefinition? active, MissionObjectiveDefinition? objective)
    {
        if (active is null)
        {
            foreach (var candidate in Missions.GetAvailableMissions())
            {
                var first = candidate.Objectives.OrderBy(step => step.StepOrder).FirstOrDefault();
                if (first is not null && _missionWorld.Get(first.Id) is DialogueWorldBinding)
                {
                    objective = first;
                    break;
                }
            }
        }

        var binding = _missionWorld.Get(objective?.Id) as DialogueWorldBinding;
        string? id = binding is null ? null : objective!.Id;
        if (id == _markerDialogueObjectiveId)
            return;

        _markerDialogueObjectiveId = id;
        Interactables.RemoveAll(item => item.Kind == "marker_dialogue");
        if (binding is not null && id is not null)
            Interactables.Add(new WorldInteractable(id, "marker_dialogue", binding.SpeakerName,
                PlaceOnGround(binding.Position.X, binding.Position.Y), new Color(145, 118, 86)));
    }

    /// <summary>Returns the speaker NPC id for a <c>marker_dialogue</c> interactable (objective id), or null.</summary>
    public string? ResolveMarkerDialogueNpcId(string objectiveId) =>
        (_missionWorld.Get(objectiveId) as DialogueWorldBinding)?.SpeakerNpcId;

    private bool TryStartMarkerDialogue(string objectiveId)
    {
        if (_missionWorld.Get(objectiveId) is not DialogueWorldBinding binding)
            return false;

        var mission = Missions.GetActiveMission();
        if (mission is null)
        {
            var available = Missions.GetAvailableMissions().FirstOrDefault(candidate =>
                candidate.Objectives.OrderBy(step => step.StepOrder).FirstOrDefault()?.Id == objectiveId);
            if (available is null || !RootSeals.IsZoneUnlocked(available.ZoneId) || !Missions.TryStartMission(available.Id))
                return false;
            mission = available;
        }

        if (Missions.GetCurrentObjective(mission.Id)?.Id != objectiveId ||
            !RootSeals.IsZoneUnlocked(mission.ZoneId) || !Dialogue.TryStart(binding.DialogueId, _data, _events))
            return false;

        ActiveModal = RpgModalKind.Dialogue;
        _events.Publish(new UiFeedback(UiSound.Select));
        return true;
    }

    private bool _markerEncounterSpawned;
    private readonly List<ActorId> _markerEncounterUnits = new();

    private void UpdateMarkerEncounter(MissionObjectiveDefinition objective, EliminationWorldBinding encounter, MissionDefinition mission)
    {
        if (_markerEncounterSpawned || CurrentZoneId != mission.ZoneId || IsPlayerDying ||
            PlayerActor.Health is not { IsAlive: true })
            return;

        // Core decides when the encounter is raised (activation radius around its marker, ObjectiveGoals).
        if (!Missions.Goals.IsWithinActivation(objective, PlayerActor.Position) ||
            Missions.GetObjectiveProgress(mission.Id, objective.Id) is not { } progress)
            return;

        var center = PlaceOnGround(encounter.Position.X, encounter.Position.Y);
        int remaining = progress.RequiredCount - progress.CurrentCount;
        float radius = _data.GetConstant(BalanceKeys.ObjectiveEncounterSpawnRadiusMeters);
        for (int i = 0; i < remaining; i++)
        {
            float angle = MathHelper.TwoPi * i / remaining;
            var unit = SpawnEnemy(encounter.Enemy, FindEncounterArrival(center, mission.ZoneId, radius, angle));
            unit.Brain.Provoke(PlayerActor.Position, _enemyProvokedMemorySeconds);
            _markerEncounterUnits.Add(unit.Actor.Id);
        }
        _markerEncounterSpawned = true;
    }

    /// <summary>
    /// The defense waves (M6). The scene owns the wave's actors; Core decides when the next wave is raised
    /// (<see cref="ObjectiveGoals.IsWithinActivation"/>) and what a beaten wave is worth (DefenseObjectiveHandler):
    /// the wave is reported once, when its last member has fallen.
    /// </summary>
    private void UpdateDefense(MissionObjectiveDefinition objective, DefenseWorldBinding binding, MissionDefinition mission)
    {
        if (IsPlayerDying || PlayerActor.Health is not { IsAlive: true })
            return;

        if (_defenseWave.Count > 0)
        {
            if (_defenseWave.Any(IsActorAlive))
                return;

            _defenseWave.Clear();
            var marker = PlaceOnGround(binding.Position.X, binding.Position.Y);
            if (Missions.NotifyTrigger(new MissionTrigger(objective.ObjectiveType, objective.TargetId, 1, marker)))
            {
                // The last wave's time_on_complete (dawn) reaches the clock through MissionClock.
                var progress = Missions.GetObjectiveProgress(mission.Id, objective.Id);
                if (progress is { RequiredCount: > 1 }) // a single-wave ambush (M7) has no wave count to announce
                    ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.toast.defense_wave_complete"),
                        progress.CurrentCount, progress.RequiredCount));
            }
            return;
        }

        if (CurrentZoneId != mission.ZoneId || !Missions.Goals.IsWithinActivation(objective, PlayerActor.Position))
            return;

        var center = PlaceOnGround(binding.Position.X, binding.Position.Y);
        int completedWaves = Missions.GetObjectiveProgress(mission.Id, objective.Id)?.CurrentCount ?? 0;
        float spawnRadius = _data.GetConstant(BalanceKeys.ObjectiveEncounterSpawnRadiusMeters);
        for (int i = 0; i < binding.Enemies.Count; i++)
        {
            var enemy = binding.Enemies[i];
            float angle = MathHelper.TwoPi * (i / (float)binding.Enemies.Count + completedWaves / (float)objective.RequiredCount);
            var position = FindEncounterArrival(center, mission.ZoneId, spawnRadius, angle);
            var unit = SpawnEnemy(enemy, position);
            if (!binding.UnprovokedEnemyIds.Contains(enemy.Id))
                unit.Brain.Provoke(PlayerActor.Position, _enemyProvokedMemorySeconds);
            _defenseWave.Add(unit.Actor.Id);
        }
    }

    private Vector3 FindEncounterArrival(Vector3 center, string zoneId, float radius, float preferredAngle)
    {
        const int directions = 12;
        const float bodyRadius = 0.45f;
        for (int ring = 3; ring >= 1; ring--)
        for (int i = 0; i < directions; i++)
        {
            float angle = preferredAngle + i * (MathHelper.TwoPi / directions);
            var requested = center + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (radius * ring / 3f);
            var candidate = PlaceOnGround(requested.X, requested.Z);
            if (_regions.ZoneAt(candidate.X, candidate.Z) != zoneId ||
                _wading?.Blocks(_terrain.GetBlockingWaterDepth(candidate.X, candidate.Z)) == true)
                continue;

            // A wave must be able to reach the defended clearing by the same rules used by its actors.
            var arrival = KinematicController.ResolveGroundMovement(candidate, center, bodyRadius, _terrain, _spatial, _wading);
            if (HorizontalDistance(arrival, center) <= 2f)
                return candidate;
        }

        return center;
    }

    private void ResetDefenseWave()
    {
        foreach (var id in _defenseWave)
            RemoveEnemyByActorId(id);
        _defenseWave.Clear();
    }

    private void SpawnEscort(MissionObjectiveDefinition objective, EscortWorldBinding binding)
    {
        if (ActiveEscort is { } previous)
            Actors.Remove(previous.Actor.Id);

        Vector3 spawn = PlaceOnGround(binding.Start.X, binding.Start.Y);
        Vector3 destination = PlaceOnGround(binding.Destination.X, binding.Destination.Y);
        string targetId = objective.TargetId!;
        var actor = Actors.Register(new Actor(targetId, Faction.Player, spawn, radiusMeters: 0.45f)
        {
            Health = new HealthComponent(_escortMaxHealth),
        });
        ActiveEscort = new EscortUnit(targetId, actor, spawn, destination)
        {
            WaveSpawnRemaining = _escortWaveIntervalSeconds,
        };
        _escortBinding = binding;
        _escortHunters.Clear();
        AddEscortInteractable(ActiveEscort);
    }

    private void AddEscortInteractable(EscortUnit escort) =>
        Interactables.Add(new WorldInteractable(escort.EscortId, "escort", _text.Get("ui.interact.escort"),
            escort.SpawnPosition, new Color(112, 228, 138), RadiusMeters: 2.8f));

    private EscortWorldBinding? _escortBinding;
    private readonly List<ActorId> _escortHunters = new();

    /// <summary>
    /// Player death during the escort (V02): the collector stops following and its hunters leave at once, so it cannot
    /// be killed while the player lies dead (only the collector's own death restarts M3, GDD_ROTEIRO_MISSOES).
    /// </summary>
    private void StopEscortForPlayerDeath()
    {
        if (ActiveEscort is not { IsRescued: false } escort)
            return;

        escort.IsFollowing = false;
        escort.Route = Array.Empty<Vector3>();
        escort.WaveSpawnRemaining = _escortWaveIntervalSeconds;
        foreach (var id in _escortHunters)
        {
            if (IsActorAlive(id))
                RemoveEnemyByActorId(id);
        }
        _escortHunters.Clear();
        Projectiles.RemoveAll(p => p.TargetId == escort.Actor.Id);
    }

    /// <summary>At the respawn the collector waits again at its start point, unhurt, to be led anew (V02).</summary>
    private void ResetEscortAfterPlayerDeath()
    {
        if (ActiveEscort is not { IsRescued: false } escort || escort.Actor.Health is { IsAlive: false })
            return;

        escort.IsFollowing = false;
        escort.Actor.Position = escort.SpawnPosition;
        escort.Actor.Health?.ResetFull();
        escort.Route = Array.Empty<Vector3>();
        escort.RouteIndex = 0;
        escort.RouteRetrySeconds = 0f;
        escort.HurtAnimationRemaining = 0f;
        escort.WaveSpawnRemaining = _escortWaveIntervalSeconds;
        Interactables.RemoveAll(i => i.Kind == "escort");
        AddEscortInteractable(escort);
    }

    /// <summary>
    /// A lost fight is forgotten at the respawn (V13), as the defense wave already restarts: living bosses return at
    /// full health in their first phase (the objective boss is spawned fresh at its marker by
    /// <see cref="SyncDynamicMissionContent"/>, a map-placed boss where it stood) and a marker encounter regroups at
    /// full health when the player comes back. Kills already counted stay counted.
    /// </summary>
    private void ResetEncountersAfterPlayerDeath()
    {
        var active = Missions.GetActiveMission();
        var current = active is null ? null : Missions.GetCurrentObjective(active.Id);
        string? objectiveBossId = (_missionWorld.Get(current?.Id) as BossWorldBinding)?.Enemy.Id;

        for (int i = Enemies.Count - 1; i >= 0; i--)
        {
            var unit = Enemies[i];
            if (!unit.Definition.IsBoss || unit.Actor.Health is not { IsAlive: true })
                continue;

            var home = unit.Brain.Context.HomePosition;
            // An arena raises its own boss again (V102).
            bool freeBoss = _bossArenas.IsFreeBoss(unit.Actor.Id);
            RemoveEnemyByActorId(unit.Actor.Id);
            if (!freeBoss && !string.Equals(unit.Definition.Id, objectiveBossId, StringComparison.Ordinal))
                SpawnEnemy(unit.Definition, home);
        }
        _spawnedBossObjectiveId = null;

        foreach (var id in _markerEncounterUnits)
        {
            if (IsActorAlive(id))
                RemoveEnemyByActorId(id);
        }
        _markerEncounterUnits.Clear();
        _markerEncounterSpawned = false;
    }

    /// <summary>
    /// The player turns a seal stone. Core decides whether it counts (PuzzleObjectiveHandler: a stone of the current
    /// puzzle, aligned from beside it, once); the scene keeps which stones stand aligned (saved in the profile).
    /// </summary>
    private bool TryAlignSealStone(WorldInteractable stone)
    {
        var active = Missions.GetActiveMission();
        var objective = active is null ? null : Missions.GetCurrentObjective(active.Id);
        if (active is null || objective is null || _alignedSealStones.Contains(stone.Id) ||
            Missions.GetObjectiveProgress(active.Id, objective.Id) is not { } progress ||
            !Missions.NotifyTrigger(new MissionTrigger("puzzle", stone.Id, 1, PlayerActor.Position)))
            return false;

        _alignedSealStones.Add(stone.Id);
        Interactables.RemoveAll(i => i.Key == stone.Key);
        _events.Publish(new SealStoneAligned(stone.Id, progress.CurrentCount, progress.RequiredCount, stone.Position));
        _events.Publish(new UiFeedback(UiSound.Confirm));
        ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.toast.seal_stone_aligned"),
            progress.CurrentCount, progress.RequiredCount));
        return true;
    }

    private void RestorePuzzleProps(IReadOnlyList<string>? savedKeys)
    {
        var saved = new HashSet<string>(savedKeys ?? [], StringComparer.Ordinal);
        _alignedSealStones.Clear();
        foreach (var mission in _data.Missions.Values)
        foreach (var objective in mission.Objectives)
        {
            if (_missionWorld.Get(objective.Id) is not PuzzleWorldBinding puzzle)
                continue;

            var progress = Missions.GetObjectiveProgress(mission.Id, objective.Id);
            bool completed = Missions.GetStatus(mission.Id) == MissionStatus.Completed || progress?.IsCompleted == true;
            var aligned = new List<string>(puzzle.Props.Count);
            foreach (var prop in puzzle.Props)
            {
                var key = MissionWorldBindings.PropKey(prop);
                if (completed || saved.Contains(key))
                {
                    _alignedSealStones.Add(key);
                    aligned.Add(key);
                }
            }
            Missions.RestoreObjectiveKeys(mission.Id, objective.Id, aligned);
        }
    }

    private void MoveEscort(EscortUnit escort, float dt)
    {
        var actor = escort.Actor;
        float playerDistance = HorizontalDistance(actor.Position, PlayerActor.Position);
        if (playerDistance <= 2.2f)
        {
            escort.Route = Array.Empty<Vector3>();
            return;
        }

        escort.RouteRetrySeconds -= dt;
        while (escort.RouteIndex < escort.Route.Count &&
               HorizontalDistance(actor.Position, escort.Route[escort.RouteIndex]) < 0.4f)
            escort.RouteIndex++;

        Vector3 destination = escort.RouteIndex < escort.Route.Count
            ? escort.Route[escort.RouteIndex] : PlayerActor.Position;
        var direction = destination - actor.Position;
        direction.Y = 0f;
        if (direction.LengthSquared() <= 1e-4f)
            return;

        direction.Normalize();
        float speed = playerDistance > 9f ? _escortFollowSpeedMps * 1.35f : _escortFollowSpeedMps;
        Vector3 from = actor.Position;
        Vector3 next = ResolveNpcMovement(actor, from + direction * speed * dt);
        actor.Position = next;
        actor.YawRadians = MathF.Atan2(direction.X, direction.Z);

        if (escort.RouteRetrySeconds <= 0f && Vector3.Dot(next - from, direction) < speed * dt * 0.5f)
        {
            escort.Route = FindGroundRoute(next, PlayerActor.Position, actor.RadiusMeters);
            escort.RouteIndex = escort.Route.Count > 1 ? 1 : 0;
            escort.RouteRetrySeconds = 0.8f;
        }
    }

    private void UpdateEscort(float dt)
    {
        if (ActiveEscort is null || ActiveEscort.IsRescued)
            return;

        if (ActiveEscort.Actor.Health is { IsAlive: false })
        {
            if (ActiveEscort.DeathAnimationRemaining < 0f)
            {
                ActiveEscort.DeathAnimationRemaining = _escortDeathAnimationSeconds;
                ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.toast.escort_fallen"),
                    MissionGiverName(Missions.GetActiveMission())), 4.2f);
            }
            else if ((ActiveEscort.DeathAnimationRemaining -= dt) <= 0f)
            {
                Interactables.RemoveAll(i => i.Kind == "escort");
                Actors.Remove(ActiveEscort.Actor.Id);
                ActiveEscort = null;
                _escortBinding = null;
                _escortHunters.Clear();
                // V97: the player stays where they are and walks back; the mission waits, marked as failed.
                if (Missions.GetActiveMission() is { } activeMission)
                    Missions.FailMission(activeMission.Id);
            }
            return;
        }

        ActiveEscort.HurtAnimationRemaining = MathF.Max(0f, ActiveEscort.HurtAnimationRemaining - dt);

        // The pressure happens only during the escort itself (GDD_ROTEIRO_MISSOES M3): no hunter spawns while the
        // collector waits to be found or after the player's death stopped it (R4-03).
        if (!ActiveEscort.IsFollowing)
            return;

        ActiveEscort.WaveSpawnRemaining -= dt;
        if (ActiveEscort.WaveSpawnRemaining <= 0f)
        {
            SpawnEscortHunter(ActiveEscort);
            ActiveEscort.WaveSpawnRemaining = _escortWaveIntervalSeconds;
        }

        MoveEscort(ActiveEscort, dt);

        // Core decides arrival (escort goal radius around the destination); the scene only reports where the ally is.
        if (Missions.NotifyTrigger(new MissionTrigger("escort", ActiveEscort.EscortId, 1, ActiveEscort.Actor.Position)))
        {
            ActiveEscort.IsFollowing = false;
            ActiveEscort.IsRescued = true;
            _escortHunters.Clear();
            ShowToast(_text.Get("ui.toast.escort_rescued"), 4.2f);
            _events.Publish(new UiFeedback(UiSound.Confirm));
        }
    }

    /// <summary>One hunter from the escort roster (`world_behavior_json.enemies`), while fewer than the cap hunt it.</summary>
    private void SpawnEscortHunter(EscortUnit escort)
    {
        _escortHunters.RemoveAll(id => !IsActorAlive(id));
        if (_escortHunters.Count >= _escortWaveMaxAlive || _escortBinding is not { Hunters.Count: > 0 } binding)
            return;

        var enemyDef = binding.Hunters[_rng.Next(binding.Hunters.Count)];
        float angle = (float)_rng.NextDouble() * MathHelper.TwoPi;
        float radius = MathHelper.Lerp(_escortWaveMinRadius, _escortWaveMaxRadius, (float)_rng.NextDouble());
        float x = escort.Actor.Position.X + MathF.Cos(angle) * radius;
        float z = escort.Actor.Position.Z + MathF.Sin(angle) * radius;
        var hunter = SpawnEnemy(enemyDef, PlaceOnGround(x, z));
        hunter.Brain.Context.Target = escort.Actor;
        _escortHunters.Add(hunter.Actor.Id);
    }

    /// <summary>
    /// Keeps the pickup and Fear Trace interactables in step with <see cref="Collectibles"/>: only what is on the
    /// ground and investigable right now can be targeted, shown on the minimap or prompted.
    /// </summary>
    private void SyncCollectibleInteractables()
    {
        if (_collectiblesSyncedVersion == Collectibles.Version && _syncedMissionStamp == _missionStamp)
            return;
        _collectiblesSyncedVersion = Collectibles.Version;
        _syncedMissionStamp = _missionStamp;

        Interactables.RemoveAll(i => i.Kind is "pickup" or "clue");
        foreach (var pickup in Collectibles.Pickups)
        {
            if (!Collectibles.IsAvailable(pickup, MissionStatusOf))
                continue;
            string name = _data.Items.TryGetValue(pickup.ItemId, out var item) ? item.DisplayName : pickup.ItemId;
            Interactables.Add(new WorldInteractable(pickup.Key, "pickup", name,
                PlaceOnGround(pickup.Position.X, pickup.Position.Y), new Color(224, 176, 64), RadiusMeters: 1.6f));
        }
        foreach (var clue in Collectibles.Clues)
        {
            string? missionId = _data.Dialogues.TryGetValue(clue.DialogueId, out var dlg) ? dlg.MissionId : null;
            if (!CollectibleSet.IsInvestigable(missionId, MissionStatusOf))
                continue;
            Interactables.Add(new WorldInteractable(clue.DialogueId, "clue", _text.Get("ui.interact.clue"),
                PlaceOnGround(clue.Position.X, clue.Position.Y), new Color(196, 48, 64),
                RadiusMeters: clue.RadiusMeters > 0f ? clue.RadiusMeters : 2.5f));
        }
    }

    /// <summary>
    /// Whether a Fear Trace still asks for attention (V96): not investigated yet, or the very thing the current
    /// objective asks for (investigating it before its turn does not count, so it must be found again).
    /// </summary>
    public bool IsClueHighlighted(string dialogueId)
    {
        if (!Dialogue.DiscoveredClueDialogueIds.Contains(dialogueId))
            return true;
        return Missions.GetActiveMission() is { } active &&
               Missions.GetCurrentObjective(active.Id) is { ObjectiveType: "talk" } objective &&
               string.Equals(objective.TargetId, dialogueId, StringComparison.Ordinal);
    }

    private bool TryTakePickup(string key)
    {
        if (PickupChannel.IsActive && string.Equals(PickupChannel.PickupKey, key, StringComparison.Ordinal))
            return true;

        var pickup = Collectibles.Pickups.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal));
        if (pickup is null || !_data.Items.TryGetValue(pickup.ItemId, out var item))
            return false;
        if (!Collectibles.IsAvailable(pickup, MissionStatusOf))
            return false;
        if (!Bag.CanAdd(item, pickup.Quantity))
        {
            ShowToast(_text.Get("ui.toast.bag_full"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return false;
        }

        float minSeconds = _data.GetConstant(BalanceKeys.PickupCollectMinSeconds);
        float maxSeconds = _data.GetConstant(BalanceKeys.PickupCollectMaxSeconds);
        PickupChannel.Start(
            pickup.Key,
            item.Id,
            item.DisplayName,
            pickup.Quantity,
            PlayerActor.Position,
            minSeconds,
            maxSeconds,
            _rng.NextDouble());
        _events.Publish(new UiFeedback(UiSound.Select));
        return true;
    }

    private void StepPickupChannel(float dt)
    {
        if (!PickupChannel.IsActive)
            return;

        if (IsPlayerDying || PlayerActor.Health is not { IsAlive: true }
            || ActiveModal != RpgModalKind.None
            || PickupChannel.HasMovedOutOfPosition(PlayerActor.Position))
        {
            PickupChannel.Cancel();
            return;
        }

        if (!PickupChannel.Tick(dt))
            return;

        string? key = PickupChannel.PickupKey;
        PickupChannel.Cancel();
        if (string.IsNullOrEmpty(key))
            return;

        var pickup = Collectibles.Pickups.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal));
        if (pickup is null || !_data.Items.TryGetValue(pickup.ItemId, out var item))
            return;
        if (!Collectibles.IsAvailable(pickup, MissionStatusOf))
            return;
        if (!Bag.TryAdd(item, pickup.Quantity))
        {
            ShowToast(_text.Get("ui.toast.bag_full"));
            _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        Collectibles.TryCollect(pickup, MissionStatusOf);
        _events.Publish(new ItemCollected(item.Id, pickup.Quantity));
        _events.Publish(new UiFeedback(UiSound.Confirm));
        ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.toast.pickup"), item.DisplayName, pickup.Quantity));
    }

    private void CancelPickupChannel(bool notifyInterrupted = false)
    {
        if (!PickupChannel.IsActive)
            return;

        PickupChannel.Cancel();
        if (notifyInterrupted)
        {
            ShowToast(_text.Get("ui.toast.pickup_cancelled"));
            _events.Publish(new UiFeedback(UiSound.Error));
        }
    }

    private bool TryStartShopMissionDialogue(string shopId)
    {
        if (!_data.Shops.TryGetValue(shopId, out var shop))
            return false;

        string? dialogueId = TryFindNpcMissionDialogueId(shop.NpcId);
        if (dialogueId is null || !Dialogue.TryStart(dialogueId, _data, _events))
            return false;

        ActiveModal = RpgModalKind.Dialogue;
        _events.Publish(new UiFeedback(UiSound.Select));
        return true;
    }

    private string? TryFindNpcMissionDialogueId(string npcId)
    {
        // 1. Active mission whose current objective is a talk step with this NPC.
        var active = Missions.GetActiveMission();
        if (active is not null)
        {
            var currentObj = Missions.GetCurrentObjective(active.Id);
            if (currentObj is not null && _missionWorld.Get(currentObj.Id) is not DialogueWorldBinding &&
                string.Equals(currentObj.ObjectiveType, "talk", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(currentObj.TargetId) &&
                DoesDialogueBelongToNpc(currentObj.TargetId, npcId, active.GiverNpcId))
            {
                return currentObj.TargetId;
            }
        }

        // 2. Available mission handed out by this NPC: start it and play its opening dialogue.
        foreach (var available in Missions.GetAvailableMissions())
        {
            var firstObj = available.Objectives.OrderBy(o => o.StepOrder).FirstOrDefault();
            bool matchesNpc = string.Equals(available.GiverNpcId, npcId, StringComparison.Ordinal) ||
                (firstObj is not null && _missionWorld.Get(firstObj.Id) is not DialogueWorldBinding &&
                 string.Equals(firstObj.ObjectiveType, "talk", StringComparison.OrdinalIgnoreCase) &&
                 !string.IsNullOrEmpty(firstObj.TargetId) &&
                 DoesDialogueBelongToNpc(firstObj.TargetId, npcId, available.GiverNpcId));

            if (!matchesNpc)
                continue;

            if (Missions.TryStartMission(available.Id))
            {
                var startedObj = Missions.GetCurrentObjective(available.Id);
                if (startedObj is not null && _missionWorld.Get(startedObj.Id) is not DialogueWorldBinding &&
                    string.Equals(startedObj.ObjectiveType, "talk", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(startedObj.TargetId) &&
                    DoesDialogueBelongToNpc(startedObj.TargetId, npcId, available.GiverNpcId))
                {
                    return startedObj.TargetId;
                }
                return null;
            }
        }

        return null;
    }

    private bool StartNpcDialogue(string npcId)
    {
        string? dialogueId = TryFindNpcMissionDialogueId(npcId);
        var active = Missions.GetActiveMission();

        // 3. Contextual step reminder: if the player asks this NPC again mid-mission, explain the current pending step
        // rather than replaying an already-finished opening dialogue (the objective's reminder_dialogue, in data).
        if (dialogueId is null && active is not null &&
            Missions.Guidance.ReminderOf(Missions.GetCurrentObjective(active.Id)?.Id) is { } reminderId &&
            DoesDialogueBelongToNpc(reminderId, npcId, active.GiverNpcId))
        {
            dialogueId = reminderId;
        }

        // 4. Fallback replay: if no step-specific reminder exists, let the player hear the mission intro again.
        if (dialogueId is null && active is not null)
        {
            var introObj = active.Objectives.OrderBy(o => o.StepOrder).FirstOrDefault();
            if (introObj is not null && _missionWorld.Get(introObj.Id) is not DialogueWorldBinding &&
                string.Equals(introObj.ObjectiveType, "talk", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(introObj.TargetId) &&
                DoesDialogueBelongToNpc(introObj.TargetId, npcId, active.GiverNpcId))
            {
                dialogueId = introObj.TargetId;
            }
        }

        // 5. Regional conversation when no mission-specific dialogue applies to this resident.
        // These ungated lines let the player hear local concerns during or after missions.
        if (dialogueId is null)
        {
            dialogueId = _data.Dialogues.Values
                .Where(dialogue => dialogue.TriggerType == "npc_ambient" && dialogue.MissionId is null)
                .Where(dialogue => dialogue.Lines.Any(line =>
                    string.Equals(line.SpeakerNpcId, npcId, StringComparison.Ordinal)))
                .OrderBy(dialogue => dialogue.Id, StringComparer.Ordinal)
                .Select(dialogue => dialogue.Id)
                .FirstOrDefault();
        }

        if (dialogueId is not null && Dialogue.TryStart(dialogueId, _data, _events))
        {
            ActiveModal = RpgModalKind.Dialogue;
            _events.Publish(new UiFeedback(UiSound.Select));
            return true;
        }

        return false;
    }

    private bool DoesDialogueBelongToNpc(string dialogueId, string npcId, string fallbackNpcId)
    {
        if (_data.Dialogues.TryGetValue(dialogueId, out var dlg) && dlg.Lines.Count > 0)
        {
            var firstLine = dlg.Lines.OrderBy(l => l.LineOrder).First();
            if (!string.IsNullOrEmpty(firstLine.SpeakerNpcId))
                return string.Equals(firstLine.SpeakerNpcId, npcId, StringComparison.Ordinal);
        }
        return string.Equals(fallbackNpcId, npcId, StringComparison.Ordinal);
    }

    private string MissionGiverName(MissionDefinition? mission) =>
        mission is not null && _data.Npcs.TryGetValue(mission.GiverNpcId, out var giver) ? giver.DisplayName : string.Empty;

    /// <summary>The retry of a lost mission is when the world is set up again (V97), with the player back at the giver.</summary>
    private void OnMissionRetried(MissionRetried evt)
    {
        if (_hasCompletedInitialSpawn)
            RespawnWorldEnemies();
    }

    private void OnMissionStarted(MissionStarted evt)
    {
        // The mission's forced period reaches the clock through MissionClock (held until released, V03).
        // A restart after a failure respawns nothing yet: enemies would appear around the player (V97).
        if (_hasCompletedInitialSpawn && !Missions.IsFailed(evt.MissionId))
            RespawnWorldEnemies();
    }

    /// <summary>
    /// Provocation stimulus (§8.13): any hit by the player makes the struck enemy aware and send it after the
    /// player, even from behind its vision cone, beyond its detection radius or before its awareness meter fills.
    /// </summary>
    private void OnDamageApplied(DamageApplied evt)
    {
        if (evt.Target == PlayerActor.Id && evt.Amount > 0f && PickupChannel.IsActive)
            CancelPickupChannel(notifyInterrupted: true);

        if (ActiveEscort is { } escort && evt.Target == escort.Actor.Id)
            escort.HurtAnimationRemaining = _escortHurtAnimationSeconds;
        RevealFromCover(evt.Source);
        RevealFromCover(evt.Target);

        if (evt.Source != PlayerActor.Id)
            return;

        for (int i = 0; i < Enemies.Count; i++)
        {
            var unit = Enemies[i];
            if (unit.Actor.Id != evt.Target)
                continue;

            if (unit.Actor.Health is { IsAlive: true })
            {
                unit.Awareness.Alarm();
                unit.Brain.Provoke(PlayerActor.Position, _enemyProvokedMemorySeconds);
            }
            return;
        }
    }

    private void OnActorKilled(ActorKilled evt)
    {
        if (string.IsNullOrEmpty(evt.DefinitionId) || !_data.Enemies.TryGetValue(evt.DefinitionId, out var def))
            return;

        EnemyUnit? fallenBoss = def.IsBoss
            ? Enemies.FirstOrDefault(u => u.Actor.Id.Index == evt.ActorId && u.Definition.Id == def.Id &&
                u.Actor.Health is { IsAlive: false })
            : null;
        if (fallenBoss is not null && OnBossKilled(fallenBoss))
            return;

        if (def.IsBoss && _bossEncounters.TryGetValue(def.Id, out var defeated))
            QueueBossDialogue(defeated.DefeatDialogueId);

        LevelingService.AddXp(Progression, def.XpReward, Difficulty, _data, _events);
        int amber = _rng.Next(def.AmberMin, Math.Max(def.AmberMin, def.AmberMax) + 1);
        Wallet.Add((int)MathF.Round(amber * Difficulty.AmberDropMult));

        if (def.LootTable is not null)
        {
            List<LootStack>? overflowLoot = null;
            for (int i = 0; i < def.LootTable.Count; i++)
            {
                var entry = def.LootTable[i];
                if (_rng.NextDouble() <= entry.DropChance && _data.Items.TryGetValue(entry.ItemId, out var item))
                {
                    int qty = _rng.Next(entry.MinQuantity, Math.Max(entry.MinQuantity, entry.MaxQuantity) + 1);
                    if (Bag.TryAdd(item, qty))
                    {
                        _events.Publish(new ItemCollected(item.Id, qty));
                        if (def.IsBoss && string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase))
                            ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.toast.reward_delivered"), item.DisplayName), 4.8f);
                    }
                    else if (fallenBoss is not null && string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase))
                    {
                        (overflowLoot ??= new List<LootStack>()).Add(new LootStack(item.Id, qty));
                    }
                }
            }

            if (overflowLoot is { Count: > 0 } && fallenBoss is not null)
            {
                var bodyId = fallenBoss.Actor.Id;
                _bossLoot[bodyId] = overflowLoot;
                Interactables.Add(new WorldInteractable(LootId(bodyId), LootInteractableKind, _text.Get("ui.interact.loot"),
                    fallenBoss.Actor.Position, new Color(236, 196, 92), RadiusMeters: 3.0f));
                ShowToast(_text.Get("ui.toast.reward_waiting"), 4.8f);
            }
        }
    }

    private bool _rewardNoticePending;

    private void DeliverPendingMissionRewards()
    {
        if (_rewardNoticePending)
        {
            _rewardNoticePending = false;
            ShowToast(_text.Get("ui.toast.reward_waiting"));
        }

        for (int i = _pendingMissionRewards.Count - 1; i >= 0; i--)
        {
            var mission = _data.Missions[_pendingMissionRewards[i]];
            if (mission.RewardItemId is not { } itemId || !_data.Items.TryGetValue(itemId, out var item))
                continue;
            if (!Bag.TryAdd(item, 1))
                continue;

            _pendingMissionRewards.RemoveAt(i);
            ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get("ui.toast.reward_delivered"), item.DisplayName));
        }
    }

    private string? _finalMissionId;

    /// <summary>The mission that ends the campaign, from the data (<see cref="CampaignStart.FinalMission"/>); resolved once.</summary>
    public string? FinalMissionId => _finalMissionId ??= CampaignStart.FinalMission(_data)?.Id;

    /// <summary>Seconds left before the epilogue opens after the final mission was won; negative when none is due.</summary>
    private float _epilogueDelayRemaining = -1f;

    /// <summary>
    /// Counts the epilogue's lead-in down (the world plays on with the victory toast first). True exactly once, on the
    /// call that finds it due; the caller then opens the epilogue. Never due for a save loaded after the campaign ended or
    /// for a boss rematch: only winning the final mission sets it.
    /// </summary>
    public bool TickEpilogueDue(float realDeltaSeconds)
    {
        if (_epilogueDelayRemaining < 0f)
            return false;

        _epilogueDelayRemaining -= realDeltaSeconds;
        if (_epilogueDelayRemaining > 0f)
            return false;

        _epilogueDelayRemaining = -1f;
        return true;
    }

    private void OnMissionCompleted(MissionCompleted evt)
    {
        if (string.Equals(FinalMissionId, evt.MissionId, StringComparison.Ordinal))
            _epilogueDelayRemaining = _data.GetConstant(BalanceKeys.EpilogueDelaySeconds);

        LevelingService.AddXp(Progression, evt.RewardXp, Difficulty, _data, _events);
        Wallet.Add(evt.RewardAmber);

        if (_data.Missions.TryGetValue(evt.MissionId, out var def))
        {
            if (!string.IsNullOrEmpty(def.RewardItemId) &&
                _data.Items.TryGetValue(def.RewardItemId, out var rewardItem))
            {
                if (string.Equals(rewardItem.ItemType, "tool", StringComparison.OrdinalIgnoreCase))
                {
                    Tools.Add(rewardItem.Id);
                    _events.Publish(new ToolGranted(rewardItem.Id));
                }
                else if (!Bag.TryAdd(rewardItem, 1))
                {
                    _pendingMissionRewards.Add(def.Id);
                    _rewardNoticePending = true;
                }
            }

            // R-8: grant cross-element Village Gift or same-element Mastery (+1 skill point) via the village guardian.
            if (!string.IsNullOrEmpty(def.RewardSkillId) &&
                !string.IsNullOrEmpty(Progression.ClassId) &&
                _data.Classes.TryGetValue(Progression.ClassId, out var playerClass) &&
                PlayerActor.Abilities is not null)
            {
                var guardian = _data.Npcs.Values.FirstOrDefault(n =>
                    string.Equals(n.GiftSkillId, def.RewardSkillId, StringComparison.Ordinal))
                    ?? _data.Npcs.Values.FirstOrDefault(n =>
                        string.Equals(n.ZoneId, def.ZoneId, StringComparison.Ordinal) &&
                        string.Equals(n.Role, "village_guardian", StringComparison.OrdinalIgnoreCase));

                if (guardian is not null &&
                    VillageGiftService.TryGrantGift(
                        Progression,
                        PlayerActor.Abilities,
                        playerClass,
                        guardian,
                        _events,
                        out string? grantedSkillId,
                        out bool grantedMastery) &&
                    grantedSkillId is not null)
                {
                    if (!grantedMastery)
                    {
                        for (int slot = 0; slot < AbilitySetComponent.HotbarSize; slot++)
                        {
                            if (PlayerActor.Abilities.Hotbar[slot] is null)
                            {
                                PlayerActor.Abilities.EquipToSlot(slot, grantedSkillId);
                                break;
                            }
                        }
                    }

                    string skillName = _data.Skills.TryGetValue(grantedSkillId, out var sk) ? sk.DisplayName : grantedSkillId;
                    string toastKey = grantedMastery ? "ui.toast.village_mastery" : "ui.toast.village_gift";
                    ShowToast(string.Format(CultureInfo.InvariantCulture, _text.Get(toastKey), skillName), 4.2f);
                    return;
                }
            }
        }

        ShowToast(_text.Get("ui.toast.mission_done"));
    }
}
