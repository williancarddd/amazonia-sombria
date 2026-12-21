using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary>
/// <c>projectile</c>: strikes the first hostile along the aim within range, and never past the first static blocker
/// (R1-01). <c>apply_marked</c> / <c>apply_weakened</c> afflict the struck target for <c>duration_seconds</c> (V06).
/// </summary>
internal sealed class ProjectileBehavior : IAbilityBehavior
{
    public string Key => "projectile";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.RangeMeters <= 0f)
            throw json.Error("projectile needs range_meters > 0.");

        var parameters = new ProjectileParameters(
            AbilityTimeline.Read(json),
            json.RequireFloat("knockback_m", min: 0f),
            json.OptionalFlag("guaranteed_crit_when_undetected"),
            json.OptionalFlag("apply_marked"),
            json.OptionalFlag("apply_weakened"));

        if ((parameters.AppliesMarked || parameters.AppliesWeakened) && skill.DurationSeconds <= 0f)
            throw json.Error("a projectile that marks or weakens needs duration_seconds > 0.");
        return parameters;
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(context.Caster.Id, context.Skill.Id, context.Origin, context.Direction, (ProjectileParameters)parameters);

    private sealed class Instance(ActorId casterId, string skillId, Vector3 origin, Vector3 direction, ProjectileParameters p)
        : PhasedAbilityInstance(casterId, skillId, p.Timeline)
    {
        private readonly Vector3 _dir = FlatDirection(direction);

        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            float range = ctx.Skill.RangeMeters * ctx.Passives.RangeMult;
            float reach = ctx.Owner.ResolveStrikeReach(origin, _dir, range);
            float hitRadius = ctx.Tuning.ProjectileHitRadiusMeters;
            var fwd = new Vector2(_dir.X, _dir.Z);

            Actor? closest = null;
            float bestAlong = float.MaxValue;
            var targets = ctx.Owner.RentTargetSnapshot(ctx.Caster.Id, ctx.Caster.Faction, ctx.Actors);
            try
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    var rel = new Vector2(target.Position.X - origin.X, target.Position.Z - origin.Z);
                    float along = Vector2.Dot(rel, fwd);
                    if (along < 0f || along > reach || along >= bestAlong)
                        continue;

                    float perp = MathF.Abs(rel.X * fwd.Y - rel.Y * fwd.X);
                    if (perp <= target.RadiusMeters + hitRadius && ctx.Owner.CanStrike(origin, target.Position))
                    {
                        bestAlong = along;
                        closest = target;
                    }
                }
            }
            finally
            {
                ctx.Owner.ReturnTargetSnapshot(targets);
            }

            if (closest is null)
                return;

            var req = new DamageRequest(ctx.Caster.Id, closest.Id, ctx.Skill.Id, ctx.Skill.BaseDamage,
                closest.Position, _dir * p.KnockbackMeters,
                GuaranteedCritWhenUndetected: p.GuaranteedCritWhenUndetected,
                CritMultiplierOverride: StealthCritOverride(in ctx, p.GuaranteedCritWhenUndetected, closest),
                SkillDamageMultiplier: ctx.Passives.DamageMult);
            var result = Strike(in ctx, closest, in req);
            if (!result.Applied || closest.Health is not { IsAlive: true } || !AbilityTargeting.CanReceiveStatus(closest))
                return;

            float duration = ctx.Skill.DurationSeconds * ctx.Passives.DurationMult;
            if (p.AppliesMarked)
                closest.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Marked, duration, 1f, ctx.Skill.Id));
            if (p.AppliesWeakened)
                closest.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Weakened, duration, 1f, ctx.Skill.Id));
        }
    }
}
