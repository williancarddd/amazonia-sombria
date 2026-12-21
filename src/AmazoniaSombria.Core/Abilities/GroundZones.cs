using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>
/// Persistent ground zone created by ground-zone abilities, periodically refreshing slow on hostile actors
/// inside its radius (and in its line of sight) and supporting data-driven elemental conduction combos.
/// Radius, duration and slow are validated at load (<see cref="SkillEffectCatalog"/>), so they are not clamped here.
/// </summary>
public sealed class ActiveGroundZone
{
    private float _refreshAccum;

    public int ZoneId { get; }
    public ActorId CasterId { get; }
    public Faction CasterFaction { get; }
    public string SkillId { get; }
    public string ElementId { get; }
    public string ZoneTag { get; }
    public Vector3 Center { get; }
    public float RadiusMeters { get; }
    public float TotalDurationSeconds { get; }
    public float RemainingSeconds { get; private set; }
    public float SlowRatio { get; }
    public int ConductedCount { get; internal set; }

    public ActiveGroundZone(
        int zoneId,
        ActorId casterId,
        Faction casterFaction,
        string skillId,
        string elementId,
        string zoneTag,
        Vector3 center,
        float radiusMeters,
        float durationSeconds,
        float slowRatio)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(radiusMeters);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationSeconds);
        if (slowRatio is < 0f or >= 1f)
            throw new ArgumentOutOfRangeException(nameof(slowRatio), slowRatio, "Slow ratio must be in [0, 1).");

        ZoneId = zoneId;
        CasterId = casterId;
        CasterFaction = casterFaction;
        SkillId = skillId;
        ElementId = elementId;
        ZoneTag = zoneTag;
        Center = center;
        RadiusMeters = radiusMeters;
        TotalDurationSeconds = durationSeconds;
        RemainingSeconds = durationSeconds;
        SlowRatio = slowRatio;
    }

    public bool Contains(Actor actor)
    {
        float dx = actor.Position.X - Center.X;
        float dz = actor.Position.Z - Center.Z;
        float maxDist = RadiusMeters + actor.RadiusMeters;
        return dx * dx + dz * dz <= maxDist * maxDist;
    }

    internal bool Tick(float dt, AbilityCaster owner, ActorRegistry actors)
    {
        RemainingSeconds -= dt;
        if (RemainingSeconds <= 0f)
            return true;

        float interval = owner.Tuning.ZoneRefreshIntervalSeconds;
        _refreshAccum += dt;
        if (_refreshAccum >= interval)
        {
            _refreshAccum %= interval;
            ApplySlowToHostilesInside(owner, actors, owner.Tuning.ZoneSlowLingerSeconds);
        }

        return false;
    }

    internal void ApplySlowToHostilesInside(AbilityCaster owner, ActorRegistry actors, float slowDurationSeconds)
    {
        if (SlowRatio <= 0f)
            return;

        // The zone outlives its cast, so it filters by the caster's id and faction rather than a live caster.
        var targets = owner.RentTargetSnapshot(CasterId, CasterFaction, actors);
        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                if (Contains(target) && AbilityTargeting.CanReceiveStatus(target) && owner.CanStrike(Center, target.Position))
                {
                    float slowRatio = target.EnemyDef?.IsBoss == true
                        ? MathF.Min(SlowRatio, owner.Tuning.BossSlowMaxRatio)
                        : SlowRatio;
                    target.StatusEffects.RefreshOrAdd(
                        new ActiveStatusEffect(StatusEffectKind.Slow, slowDurationSeconds, slowRatio, SkillId));
                }
            }
        }
        finally
        {
            owner.ReturnTargetSnapshot(targets);
        }
    }
}
