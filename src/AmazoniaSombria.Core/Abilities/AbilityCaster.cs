using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>
/// Single owner of Sap cost, Sap regeneration, cooldowns, cast validation (R-2), and active ability lifecycle
/// (§4.4, §8.11). Also owns the hit-shape services every archetype shares: the target snapshot, line of
/// sight against static blockers and the persistent ground zones.
/// </summary>
public sealed class AbilityCaster
{
    /// <summary>Keeps an impact point clamped by a blocker on the caster's side of it.</summary>
    private const float ImpactBlockerBackoffMeters = 0.35f;

    private readonly SkillEffectCatalog _catalog;
    private readonly Func<Actor, Vector3, Vector3>? _moveActor;
    private readonly StrikeRaycast? _raycast;
    private readonly EventBus _events;
    private readonly List<IAbilityInstance> _activeInstances = new();
    private readonly List<ActiveGroundZone> _activeZones = new();
    private readonly Stack<List<Actor>> _snapshotPool = new();
    private int _nextZoneId = 1;

    /// <param name="moveActor">Movement owner for displacement skills (dash); returns the collision-resolved position.</param>
    /// <param name="raycast">Line of sight against static blockers; null treats every strike as clear (tests).</param>
    /// <param name="validationMode">How invalid <c>effect_json</c> is handled; defaults to <see cref="SkillEffectCatalog.DefaultMode"/>.</param>
    public AbilityCaster(GameDataSet data, AbilityRegistry registry, EventBus events,
        Func<Actor, Vector3, Vector3>? moveActor = null,
        StrikeRaycast? raycast = null,
        ILog? log = null,
        ContentValidationMode? validationMode = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(registry);
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _moveActor = moveActor;
        _raycast = raycast;
        Tuning = AbilityTuning.FromData(data);
        Stats = DerivedStats.FromData(data);
        CanStrikeQuery = CanStrike;
        _catalog = SkillEffectCatalog.Build(data, registry, validationMode ?? SkillEffectCatalog.DefaultMode, log);
    }

    public IReadOnlyList<IAbilityInstance> ActiveInstances => _activeInstances;
    public IReadOnlyList<ActiveGroundZone> ActiveZones => _activeZones;
    public AbilityTuning Tuning { get; }
    public DerivedStats Stats { get; }

    /// <summary>Typed skill effects parsed at load; client previews read parameters from here, never from JSON.</summary>
    public SkillEffectCatalog Catalog => _catalog;

    public bool TryGetCastDefinition(string skillId, out AbilityCastDefinition definition) =>
        _catalog.TryGetActive(skillId, out definition);

    /// <summary>
    /// Modifiers of <paramref name="actor"/>'s unlocked skills that apply to <paramref name="skillId"/>: every passive
    /// plus the modifiers that target that skill (V61). Casting and the client aim preview both use it.
    /// </summary>
    public PassiveModifiers GetPassives(Actor actor, string skillId) => PassiveModifiers.Compute(actor, _catalog, skillId);

    /// <summary>
    /// Sap the next cast of <paramref name="skillId"/> costs <paramref name="caster"/> after passives and its modifiers
    /// (the same number <see cref="CanCast"/> checks), so the HUD never shows a slot ready that the caster refuses.
    /// </summary>
    public float GetEffectiveSapCost(Actor caster, string skillId)
    {
        ArgumentNullException.ThrowIfNull(caster);
        if (!_catalog.TryGetActive(skillId, out var definition))
            return 0f;
        return MathF.Max(0f, definition.Skill.SapCost * GetPassives(caster, skillId).SapCostMult);
    }

    /// <summary>True when no static blocker cuts the segment between two ground points.</summary>
    public bool CanStrike(Vector3 from, Vector3 to) => _raycast is null || !_raycast(from, to, out _);

    /// <summary><see cref="CanStrike"/> as a cached delegate, so per-frame callers (aim previews) allocate nothing.</summary>
    public Func<Vector3, Vector3, bool> CanStrikeQuery { get; }

    /// <summary>
    /// Ground point an aimed area skill lands on: the aim clamped to <paramref name="maxRangeMeters"/>, then pulled back
    /// to the caster's side of the first blocker so an area can never be cast over a wall (R1-01).
    /// </summary>
    public Vector3 ResolveImpactPoint(Vector3 origin, Vector3? aimPoint, float maxRangeMeters, Func<float, float, float>? sampleTerrainHeight = null)
    {
        var point = AbilityTargeting.ResolveTargetPoint(origin, aimPoint, maxRangeMeters, sampleTerrainHeight);
        if (_raycast is null)
            return point;

        var flat = new Vector2(point.X - origin.X, point.Z - origin.Z);
        float length = flat.Length();
        if (length <= 1e-4f || !_raycast(origin, point, out float hitFraction))
            return point;

        float clear = MathF.Max(0f, Math.Clamp(hitFraction, 0f, 1f) * length - ImpactBlockerBackoffMeters);
        float cx = origin.X + flat.X / length * clear;
        float cz = origin.Z + flat.Y / length * clear;
        float cy = sampleTerrainHeight is not null
            ? sampleTerrainHeight(cx, cz)
            : MathHelper.Lerp(origin.Y, point.Y, clear / length);
        return new Vector3(cx, cy, cz);
    }

    /// <summary>Length of a straight strike from <paramref name="origin"/> along <paramref name="direction"/>, stopped by the first blocker.</summary>
    public float ResolveStrikeReach(Vector3 origin, Vector3 direction, float rangeMeters)
    {
        if (_raycast is null || rangeMeters <= 1e-4f)
            return rangeMeters;

        var flat = new Vector3(direction.X, 0f, direction.Z);
        if (flat.LengthSquared() <= 1e-8f)
            return rangeMeters;
        flat.Normalize();

        var end = origin + flat * rangeMeters;
        return _raycast(origin, end, out float hitFraction)
            ? Math.Clamp(hitFraction, 0f, 1f) * rangeMeters
            : rangeMeters;
    }

    public bool IsActorBusy(ActorId actorId)
    {
        for (int i = 0; i < _activeInstances.Count; i++)
        {
            var inst = _activeInstances[i];
            if (inst.CasterId == actorId && inst.Phase is AbilityPhase.Windup or AbilityPhase.Active && !inst.IsCancelable)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Checks R-2 cast readiness without consuming Sap or starting cooldowns, used by hold-to-aim previews.
    /// </summary>
    public bool CanCast(Actor caster, string skillId)
    {
        if (caster.Abilities is null || caster.Sap is null)
            return false;

        if (!_catalog.TryGetActive(skillId, out var definition))
            return false;

        if (!caster.Abilities.IsUnlocked(skillId) || !caster.Abilities.IsEquipped(skillId))
            return false;

        if (caster.Abilities.GetCooldownRemaining(skillId) > 0f)
            return false;

        var passives = GetPassives(caster, skillId);
        float effectiveSapCost = MathF.Max(0f, definition.Skill.SapCost * passives.SapCostMult);
        if (!caster.Sap.CanSpend(effectiveSapCost))
            return false;

        return !caster.StatusEffects.Has(StatusEffectKind.Stun) && !IsActorBusy(caster.Id);
    }

    /// <summary>
    /// Enforces R-2: unlocked AND equipped AND cooldown == 0 AND Sap >= cost AND not stunned AND not busy.
    /// </summary>
    public bool TryCast(
        Actor caster,
        string skillId,
        Vector3 direction,
        ActorRegistry actors,
        CombatResolver combat,
        DifficultyPresetDefinition difficulty,
        double simulatedSeconds,
        float casterEquipAttackPower = 0f,
        Func<Actor, float>? getTargetEquipDefense = null,
        Vector3? aimWorldPoint = null,
        Func<float, float, float>? sampleTerrainHeight = null)
    {
        if (!CanCast(caster, skillId) || !_catalog.TryGetActive(skillId, out var definition))
            return false;

        var skill = definition.Skill;
        var passives = GetPassives(caster, skillId);
        float effectiveSapCost = MathF.Max(0f, skill.SapCost * passives.SapCostMult);
        float effectiveCooldown = MathF.Max(0f, skill.CooldownSeconds * passives.CooldownMult);

        var dirNorm = direction.LengthSquared() > 1e-5f ? Vector3.Normalize(direction) : caster.Forward;
        var ctx = new AbilityCastContext(
            caster, skill, caster.Position, dirNorm, actors, combat, difficulty, simulatedSeconds,
            casterEquipAttackPower, getTargetEquipDefense ?? (_ => 0f), passives, this, _events,
            TargetPoint: aimWorldPoint,
            SampleTerrainHeight: sampleTerrainHeight);

        if (!caster.Sap!.TrySpend(effectiveSapCost, Tuning.SapRegenDelaySeconds))
            return false;

        var instance = definition.Behavior.CreateInstance(in ctx, definition.Parameters);
        caster.Abilities!.StartCooldown(skillId, effectiveCooldown);
        _activeInstances.Add(instance);
        Vector3? castTarget = aimWorldPoint.HasValue && skill.RangeMeters > 0f
            ? ResolveImpactPoint(caster.Position, aimWorldPoint, skill.RangeMeters * passives.RangeMult, sampleTerrainHeight)
            : null;
        _events.Publish(new AbilityCast(caster.Id, skillId, caster.Position, dirNorm, castTarget));
        return true;
    }

    /// <summary>
    /// One fixed step: ticks every actor's cooldowns and Sap regeneration (D11), the ground zones and the live
    /// ability instances.
    /// </summary>
    public void Tick(
        float dt,
        ActorRegistry actors,
        CombatResolver combat,
        DifficultyPresetDefinition difficulty,
        double simulatedSeconds,
        Func<Actor, float>? getAttackerEquipAtk = null,
        Func<Actor, float>? getTargetEquipDef = null)
    {
        TickResources(dt, actors);

        for (int i = _activeZones.Count - 1; i >= 0; i--)
        {
            var zone = _activeZones[i];
            if (zone.Tick(dt, this, actors))
            {
                _activeZones.RemoveAt(i);
                _events.Publish(new AbilityZoneExpired(zone.ZoneId, zone.SkillId, zone.Center, zone.RadiusMeters));
            }
        }

        for (int i = _activeInstances.Count - 1; i >= 0; i--)
        {
            var inst = _activeInstances[i];
            var caster = actors.TryGet(inst.CasterId);
            if (caster is null || caster.Health is { IsAlive: false } || caster.StatusEffects.Has(StatusEffectKind.Stun))
            {
                if (inst.Phase == AbilityPhase.Windup)
                {
                    inst.Interrupt();
                    _events.Publish(new AbilityPhaseChanged(inst.CasterId, inst.SkillId, inst.Phase.ToString()));
                }
                _activeInstances.RemoveAt(i);
                continue;
            }

            if (!_catalog.TryGetActive(inst.SkillId, out var definition))
            {
                _activeInstances.RemoveAt(i);
                continue;
            }

            var prevPhase = inst.Phase;
            var ctx = new AbilityCastContext(
                caster, definition.Skill, caster.Position, caster.Forward, actors, combat, difficulty, simulatedSeconds,
                getAttackerEquipAtk?.Invoke(caster) ?? 0f,
                getTargetEquipDef ?? (_ => 0f),
                GetPassives(caster, inst.SkillId),
                this,
                _events);

            inst.Tick(dt, in ctx);

            if (inst.Phase != prevPhase)
                _events.Publish(new AbilityPhaseChanged(inst.CasterId, inst.SkillId, inst.Phase.ToString()));

            if (inst.Phase is AbilityPhase.Completed or AbilityPhase.Interrupted)
                _activeInstances.RemoveAt(i);
        }
    }

    internal Vector3 MoveActor(Actor actor, Vector3 displacement) =>
        _moveActor?.Invoke(actor, displacement) ?? actor.Position + displacement;

    /// <summary>
    /// Snapshot of what a caster's damage shapes can strike (R1-08/R1-09): the valid hostiles and the neutral
    /// destructible props (<see cref="AbilityTargeting.IsValidStrikeTarget"/>). Hit resolution iterates this copy, so
    /// damage events that register or remove actors cannot break the loop. Return it with
    /// <see cref="ReturnTargetSnapshot"/>.
    /// </summary>
    internal List<Actor> RentTargetSnapshot(ActorId casterId, Faction casterFaction, ActorRegistry actors)
    {
        var snapshot = _snapshotPool.Count > 0 ? _snapshotPool.Pop() : new List<Actor>(16);
        var all = actors.All;
        for (int i = 0; i < all.Count; i++)
        {
            if (AbilityTargeting.IsValidStrikeTarget(casterId, casterFaction, all[i]))
                snapshot.Add(all[i]);
        }
        return snapshot;
    }

    internal void ReturnTargetSnapshot(List<Actor> snapshot)
    {
        snapshot.Clear();
        _snapshotPool.Push(snapshot);
    }

    internal ActiveGroundZone SpawnGroundZone(
        Actor caster,
        SkillDefinition skill,
        string zoneTag,
        Vector3 center,
        float radiusMeters,
        float durationSeconds,
        float slowRatio)
    {
        var zone = new ActiveGroundZone(
            _nextZoneId++,
            caster.Id,
            caster.Faction,
            skill.Id,
            skill.ElementId,
            zoneTag,
            center,
            radiusMeters,
            durationSeconds,
            slowRatio);
        _activeZones.Add(zone);
        _events.Publish(new AbilityZoneSpawned(
            zone.ZoneId,
            caster.Id,
            skill.Id,
            skill.ElementId,
            zone.Center,
            zone.RadiusMeters,
            zone.TotalDurationSeconds,
            zone.ZoneTag));
        return zone;
    }

    private void TickResources(float dt, ActorRegistry actors)
    {
        var all = actors.All;
        for (int i = 0; i < all.Count; i++)
        {
            var actor = all[i];
            actor.Abilities?.TickCooldowns(dt);
            actor.Sap?.TickRegen(dt, Stats.SapRegenPerSecond(actor.Attributes));
        }
    }
}
