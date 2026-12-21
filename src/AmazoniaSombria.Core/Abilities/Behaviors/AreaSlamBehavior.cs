using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary><c>area_slam</c>: radial burst at the aimed ground point (clamped before blockers).</summary>
internal sealed class AreaSlamBehavior : IAbilityBehavior
{
    public string Key => "area_slam";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.AreaRadiusMeters <= 0f)
            throw json.Error("area_slam needs area_radius_meters > 0.");
        if (skill.RangeMeters < 0f)
            throw json.Error("area_slam needs range_meters >= 0 (0 = centered on the caster).");

        return new AreaSlamParameters(
            AbilityTimeline.Read(json),
            json.RequireFloat("knockback_m", min: 0f),
            json.RequireBool("ignore_frontal_armor"),
            json.OptionalFloat("stagger_s", 0f, min: 0f));
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(in context, (AreaSlamParameters)parameters);

    private sealed class Instance : PhasedAbilityInstance
    {
        private readonly AreaSlamParameters _p;
        private readonly Vector3 _center;

        public Instance(in AbilityCastContext context, AreaSlamParameters p)
            : base(context.Caster.Id, context.Skill.Id, p.Timeline)
        {
            _p = p;
            float maxRange = context.Skill.RangeMeters * context.Passives.RangeMult;
            float radius = context.Skill.AreaRadiusMeters * context.Passives.AreaMult;
            _center = context.Owner.ResolveImpactPoint(context.Origin, context.TargetPoint, maxRange, context.SampleTerrainHeight);

            context.Events.Publish(new AbilityTelegraphStarted(
                context.Caster.Id,
                context.Skill.Id,
                context.Skill.ElementId,
                context.Origin,
                _center,
                context.Direction,
                RadiusMeters: radius,
                RangeMeters: maxRange,
                HalfWidthMeters: 0f,
                WindupSeconds: p.Timeline.WindupSeconds));
        }

        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            float radius = ctx.Skill.AreaRadiusMeters * ctx.Passives.AreaMult;
            var targets = ctx.Owner.RentTargetSnapshot(ctx.Caster.Id, ctx.Caster.Faction, ctx.Actors);
            try
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (!IsInsideDisc(target, _center, radius) || !ctx.Owner.CanStrike(_center, target.Position))
                        continue;

                    var delta = target.Position - _center;
                    delta.Y = 0f;
                    var pushDir = delta.LengthSquared() > 1e-4f ? Vector3.Normalize(delta) : ctx.Direction;
                    var req = new DamageRequest(ctx.Caster.Id, target.Id, ctx.Skill.Id, ctx.Skill.BaseDamage,
                        target.Position, pushDir * _p.KnockbackMeters, IgnoreFrontalArmor: _p.IgnoreFrontalArmor,
                        SkillDamageMultiplier: ctx.Passives.DamageMult);
                    var result = Strike(in ctx, target, in req);

                    if (result.Applied && _p.StaggerSeconds > 0f && target.Health is { IsAlive: true } &&
                        AbilityTargeting.CanReceiveStatus(target))
                    {
                        bool isBoss = target.EnemyDef?.IsBoss == true;
                        if (!isBoss || !target.StatusEffects.Has(StatusEffectKind.KnockbackImmune))
                        {
                            float stunSec = isBoss ? _p.StaggerSeconds * ctx.Tuning.BossStunDurationMult : _p.StaggerSeconds;
                            if (stunSec > 0.01f)
                                target.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Stun, stunSec, 1f, ctx.Skill.Id));
                        }
                    }
                }
            }
            finally
            {
                ctx.Owner.ReturnTargetSnapshot(targets);
            }
        }
    }
}
