using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary>
/// Shared Windup -> Active -> Recovery timeline base for data-driven ability archetypes (§8.11). Each instance keeps
/// the set of actors it already hit, enforcing one hit per target per instance (§8.12, V07).
/// </summary>
internal abstract class PhasedAbilityInstance : IAbilityInstance
{
    private readonly AbilityTimeline _timeline;
    private float _phaseElapsed;
    private bool _activeTriggered;

    public ActorId CasterId { get; }
    public string SkillId { get; }
    public AbilityPhase Phase { get; private set; } = AbilityPhase.Windup;
    public virtual bool IsCancelable => false;

    /// <summary>Targets already struck by this cast instance.</summary>
    protected HashSet<ActorId> HitTargets { get; } = new();

    protected PhasedAbilityInstance(ActorId casterId, string skillId, AbilityTimeline timeline)
    {
        CasterId = casterId;
        SkillId = skillId;
        _timeline = timeline;
    }

    public void Tick(float dt, in AbilityCastContext context)
    {
        if (Phase is AbilityPhase.Completed or AbilityPhase.Interrupted)
            return;

        _phaseElapsed += dt;

        if (Phase == AbilityPhase.Windup && _phaseElapsed >= _timeline.WindupSeconds)
        {
            _phaseElapsed -= _timeline.WindupSeconds;
            Phase = AbilityPhase.Active;
        }

        if (Phase == AbilityPhase.Active)
        {
            if (!_activeTriggered)
            {
                _activeTriggered = true;
                OnEnterActive(in context);
            }
            OnActiveTick(dt, in context);

            if (_phaseElapsed >= _timeline.ActiveSeconds)
            {
                _phaseElapsed -= _timeline.ActiveSeconds;
                Phase = AbilityPhase.Recovery;
            }
        }

        if (Phase == AbilityPhase.Recovery && _phaseElapsed >= _timeline.RecoverySeconds)
            Phase = AbilityPhase.Completed;
    }

    public void Interrupt() => Phase = AbilityPhase.Interrupted;

    protected abstract void OnEnterActive(in AbilityCastContext context);

    protected virtual void OnActiveTick(float dt, in AbilityCastContext context) { }

    /// <summary>Resolves one hit and records the target, so the same instance can never strike it twice.</summary>
    protected DamageResult Strike(in AbilityCastContext ctx, Actor target, in DamageRequest request)
    {
        if (!HitTargets.Add(target.Id))
            return default;
        return ctx.Combat.Resolve(in request, ctx.SimulatedSeconds, ctx.Difficulty,
            ctx.CasterEquipAttackPower, ctx.GetTargetEquipDefense(target));
    }

    /// <summary>Stealth crit multiplier override: the default crit multiplier plus the mastery bonus, when it applies.</summary>
    protected static float? StealthCritOverride(in AbilityCastContext ctx, bool guaranteedCrit, Actor target) =>
        guaranteedCrit && !target.HasDetectedPlayer && ctx.Passives.BonusStealthCritMult > 0f
            ? ctx.Combat.DefaultCritMultiplier + ctx.Passives.BonusStealthCritMult
            : null;

    protected static Vector3 FlatDirection(Vector3 direction)
    {
        var flat = new Vector3(direction.X, 0f, direction.Z);
        return flat.LengthSquared() > 1e-4f ? Vector3.Normalize(flat) : Vector3.UnitZ;
    }

    protected static bool IsInsideDisc(Actor target, Vector3 center, float radiusMeters)
    {
        float dx = target.Position.X - center.X;
        float dz = target.Position.Z - center.Z;
        float maxDist = radiusMeters + target.RadiusMeters;
        return dx * dx + dz * dz <= maxDist * maxDist;
    }
}
