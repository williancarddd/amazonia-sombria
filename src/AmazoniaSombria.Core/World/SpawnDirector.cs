using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Missions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// One deterministic enemy spawn slot derived from a map <see cref="SpawnerPlacement"/>.
/// </summary>
public readonly record struct SpawnSlot(
    int SlotIndex,
    SpawnerPlacement Spawner,
    Vector2 PositionXZ,
    float PatrolRadiusMeters);

/// <summary>
/// Replenishment instruction returned by <see cref="SpawnDirector"/>: <see cref="PreviousDeadActorId"/> (when set)
/// lets the caller remove the previous corpse before spawning a fresh actor into <see cref="Slot"/>.
/// </summary>
public readonly record struct SpawnSlotReplenishment(
    SpawnSlot Slot,
    ActorId? PreviousDeadActorId);

/// <summary>
/// Sole owner of world enemy spawner slots and mission-driven replenishment (§4.4, R-14 / P39).
/// Ensures every active <c>eliminate</c> objective remains completable even if its target enemies were killed
/// before that objective step became active, without duplicating living enemies or popping replacements mid-fight.
/// </summary>
public sealed class SpawnDirector
{
    private readonly SpawnSlot[] _slots;
    private readonly ActorId?[] _occupants;

    public SpawnDirector(IReadOnlyList<SpawnerPlacement> spawners)
    {
        ArgumentNullException.ThrowIfNull(spawners);

        var slots = new List<SpawnSlot>();
        for (int s = 0; s < spawners.Count; s++)
        {
            var spawner = spawners[s];
            int count = Math.Max(1, spawner.Count);
            for (int i = 0; i < count; i++)
            {
                float angle = i * MathHelper.TwoPi / count;
                float radius = count > 1 ? MathF.Min(2.2f, spawner.PatrolRadiusMeters) : 0f;
                var pos = new Vector2(
                    spawner.Position.X + MathF.Cos(angle) * radius,
                    spawner.Position.Y + MathF.Sin(angle) * radius);
                slots.Add(new SpawnSlot(slots.Count, spawner, pos, spawner.PatrolRadiusMeters));
            }
        }

        _slots = slots.ToArray();
        _occupants = new ActorId?[_slots.Length];
    }

    public IReadOnlyList<SpawnSlot> Slots => _slots;

    /// <summary>
    /// Night rule of a slot (§8.13 <c>night_stalker</c>, GDD "só surge à noite"): a <c>night_only</c> spawner, or one
    /// placing an enemy flagged <c>is_night_only</c>, may hold an enemy only in the Breu.
    /// </summary>
    public static bool IsNightOnlySlot(SpawnSlot slot, Func<string, bool> isEnemyNightOnly)
    {
        ArgumentNullException.ThrowIfNull(isEnemyNightOnly);
        return slot.Spawner.NightOnly || isEnemyNightOnly(slot.Spawner.EnemyId);
    }

    /// <summary>True when the slot may be populated right now.</summary>
    public static bool IsSlotAllowed(SpawnSlot slot, bool isBreu, Func<string, bool> isEnemyNightOnly) =>
        isBreu || !IsNightOnlySlot(slot, isEnemyNightOnly);

    private bool _isBreu = true;
    private Func<string, bool>? _isEnemyNightOnly;

    /// <summary>
    /// The time of day seen by <see cref="CollectReplenishmentsForObjective"/>: outside the Breu it never refills a
    /// night-only slot. Until called, every slot counts (no time-of-day source).
    /// </summary>
    public void SetTimeOfDay(bool isBreu, Func<string, bool> isEnemyNightOnly)
    {
        _isBreu = isBreu;
        _isEnemyNightOnly = isEnemyNightOnly ?? throw new ArgumentNullException(nameof(isEnemyNightOnly));
    }

    private Func<string, bool>? _hasMissionStarted;

    /// <summary>
    /// The mission gate of the spawners (<see cref="SpawnerPlacement.FromMissionId"/>, Q-17): a slot whose spawner names
    /// a mission stays empty until <paramref name="hasMissionStarted"/> says that mission is active or completed. Until
    /// called, a gated slot stays empty.
    /// </summary>
    public void SetMissionGate(Func<string, bool> hasMissionStarted) =>
        _hasMissionStarted = hasMissionStarted ?? throw new ArgumentNullException(nameof(hasMissionStarted));

    private bool IsMissionGateOpen(SpawnSlot slot) =>
        slot.Spawner.FromMissionId is not { } missionId || _hasMissionStarted?.Invoke(missionId) == true;

    /// <summary>True when the slot may be populated right now: its mission gate is open and, if night-only, it is the Breu.</summary>
    public bool IsSlotActive(int slotIndex) => IsSlotAllowedNow(slotIndex);

    private bool IsSlotAllowedNow(int slotIndex) =>
        IsMissionGateOpen(_slots[slotIndex]) &&
        (_isEnemyNightOnly is null || IsSlotAllowed(_slots[slotIndex], _isBreu, _isEnemyNightOnly));

    /// <summary>
    /// The Breu just began: the night-only slots that hold nothing yet. A slot whose enemy was killed this night
    /// stays bound to the corpse, so it refills on the next night, not at once.
    /// </summary>
    public IReadOnlyList<SpawnSlot> CollectNightSlotsToPopulate(Func<string, bool> isEnemyNightOnly)
    {
        var result = new List<SpawnSlot>();
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_occupants[i] is null && IsNightOnlySlot(_slots[i], isEnemyNightOnly) && IsMissionGateOpen(_slots[i]))
                result.Add(_slots[i]);
        }
        return result;
    }

    /// <summary>
    /// Mission-gated slots (<see cref="SpawnerPlacement.FromMissionId"/>) that are empty and active now, e.g. after a
    /// loaded save opened their gate once the initial spawn had already run.
    /// </summary>
    public IReadOnlyList<SpawnSlot> CollectGatedSlotsToPopulate()
    {
        var result = new List<SpawnSlot>();
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_occupants[i] is null && _slots[i].Spawner.FromMissionId is not null && IsSlotAllowedNow(i))
                result.Add(_slots[i]);
        }
        return result;
    }

    /// <summary>
    /// The Breu has ended: unbinds the night-only slots whose occupant may leave now and returns those actors, which
    /// the caller removes from the world. An occupant <paramref name="canLeave"/> refuses (still fighting, a body still
    /// falling) keeps its slot and leaves on a later call: a night enemy finishes the fight it was in at dawn instead
    /// of vanishing mid-swing. <paramref name="remaining"/> counts the night-only slots still bound.
    /// </summary>
    public IReadOnlyList<ActorId> ReleaseNightSlots(
        Func<string, bool> isEnemyNightOnly, Func<ActorId, bool> canLeave, out int remaining)
    {
        ArgumentNullException.ThrowIfNull(isEnemyNightOnly);
        ArgumentNullException.ThrowIfNull(canLeave);
        var released = new List<ActorId>();
        remaining = 0;
        for (int i = 0; i < _slots.Length; i++)
        {
            if (_occupants[i] is not { } id || !IsNightOnlySlot(_slots[i], isEnemyNightOnly))
                continue;
            if (!canLeave(id))
            {
                remaining++;
                continue;
            }
            released.Add(id);
            _occupants[i] = null;
        }
        return released;
    }

    /// <summary>The Breu just ended and every night-only occupant leaves at once (alive or not).</summary>
    public IReadOnlyList<ActorId> ReleaseNightSlots(Func<string, bool> isEnemyNightOnly) =>
        ReleaseNightSlots(isEnemyNightOnly, static _ => true, out _);

    /// <summary>Clears all actor bindings before a full world spawn or R-14 mission-start respawn.</summary>
    public void ClearBindings() => Array.Clear(_occupants);

    /// <summary>Associates the spawned actor with <paramref name="slotIndex"/>.</summary>
    public void BindActor(int slotIndex, ActorId actorId)
    {
        if ((uint)slotIndex >= (uint)_occupants.Length)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        _occupants[slotIndex] = actorId;
    }

    /// <summary>
    /// Computes which vacant spawner slots must be replenished for an active <c>eliminate</c> objective.
    /// When <paramref name="objectiveJustActivated"/> is true, tops up vacant slots up to the remaining kill count;
    /// on steady-state frames, only replenishes if zero reachable targets remain alive while kills are still needed.
    /// </summary>
    public IReadOnlyList<SpawnSlotReplenishment> CollectReplenishmentsForObjective(
        MissionDefinition mission,
        MissionObjectiveDefinition objective,
        ObjectiveProgress progress,
        Func<ActorId, bool> isActorAlive,
        Func<string, bool> isZoneUnlocked,
        bool objectiveJustActivated)
    {
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(objective);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(isActorAlive);
        ArgumentNullException.ThrowIfNull(isZoneUnlocked);

        if (!string.Equals(objective.ObjectiveType, "eliminate", StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(objective.TargetId) ||
            progress.IsCompleted)
        {
            return Array.Empty<SpawnSlotReplenishment>();
        }

        int remaining = Math.Max(0, progress.RequiredCount - progress.CurrentCount);
        if (remaining == 0)
            return Array.Empty<SpawnSlotReplenishment>();

        // Zero-allocation first pass: count local (mission zone) and fallback (other unlocked zones) slots.
        int missionZoneTotal = 0;
        int missionZoneAlive = 0;
        int otherUnlockedTotal = 0;
        int otherUnlockedAlive = 0;

        for (int i = 0; i < _slots.Length; i++)
        {
            var spawner = _slots[i].Spawner;
            if (!string.Equals(spawner.EnemyId, objective.TargetId, StringComparison.Ordinal) || !IsSlotAllowedNow(i))
                continue;

            bool alive = _occupants[i] is { } id && isActorAlive(id);
            if (string.Equals(spawner.ZoneId, mission.ZoneId, StringComparison.Ordinal))
            {
                missionZoneTotal++;
                if (alive)
                    missionZoneAlive++;
            }
            else if (isZoneUnlocked(spawner.ZoneId))
            {
                otherUnlockedTotal++;
                if (alive)
                    otherUnlockedAlive++;
            }
        }

        // Prefer the mission's own zone whenever it has enough capacity (or no other unlocked spawners exist),
        // so Dev Mode (all zones open) still replenishes the local encounter rather than counting distant regions.
        bool missionZoneOnly = missionZoneTotal >= remaining || otherUnlockedTotal == 0;
        int totalCandidates = missionZoneOnly ? missionZoneTotal : missionZoneTotal + otherUnlockedTotal;
        int aliveCount = missionZoneOnly ? missionZoneAlive : missionZoneAlive + otherUnlockedAlive;
        int vacantCount = totalCandidates - aliveCount;

        if (totalCandidates == 0 || aliveCount >= remaining || vacantCount <= 0)
            return Array.Empty<SpawnSlotReplenishment>();

        // Mid-step: do not pop enemies back while reachable targets are still alive; only replenish if the
        // player has zero reachable targets left (e.g., an objective requiring more kills than spawner capacity).
        if (!objectiveJustActivated && aliveCount > 0)
            return Array.Empty<SpawnSlotReplenishment>();

        int toSpawn = Math.Min(remaining - aliveCount, vacantCount);
        var result = new List<SpawnSlotReplenishment>(toSpawn);

        // Fill vacant slots in the mission's own zone first, then other unlocked zones if still short.
        AppendVacantSlots(result, toSpawn, objective.TargetId, mission.ZoneId, matchMissionZone: true, isActorAlive, isZoneUnlocked);
        if (!missionZoneOnly && result.Count < toSpawn)
            AppendVacantSlots(result, toSpawn, objective.TargetId, mission.ZoneId, matchMissionZone: false, isActorAlive, isZoneUnlocked);

        return result;
    }

    private void AppendVacantSlots(
        List<SpawnSlotReplenishment> destination,
        int limit,
        string targetEnemyId,
        string missionZoneId,
        bool matchMissionZone,
        Func<ActorId, bool> isActorAlive,
        Func<string, bool> isZoneUnlocked)
    {
        for (int i = 0; i < _slots.Length && destination.Count < limit; i++)
        {
            var spawner = _slots[i].Spawner;
            if (!string.Equals(spawner.EnemyId, targetEnemyId, StringComparison.Ordinal) || !IsSlotAllowedNow(i))
                continue;

            bool inMissionZone = string.Equals(spawner.ZoneId, missionZoneId, StringComparison.Ordinal);
            if (matchMissionZone)
            {
                if (!inMissionZone)
                    continue;
            }
            else if (inMissionZone || !isZoneUnlocked(spawner.ZoneId))
            {
                continue;
            }

            if (_occupants[i] is { } id && isActorAlive(id))
                continue;

            destination.Add(new SpawnSlotReplenishment(_slots[i], _occupants[i]));
        }
    }
}
