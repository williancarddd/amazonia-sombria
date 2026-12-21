using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary>
/// <c>ground_zone</c>: lands a persistent zone at the aimed point (clamped before blockers); the landing hits and
/// slows hostiles in its line of sight, then the zone keeps slowing whoever stands in it.
/// </summary>
internal sealed class GroundZoneBehavior : IAbilityBehavior
{
    public string Key => "ground_zone";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.AreaRadiusMeters <= 0f || skill.DurationSeconds <= 0f)
            throw json.Error("ground_zone needs area_radius_meters > 0 and duration_seconds > 0.");
        if (skill.RangeMeters < 0f)
            throw json.Error("ground_zone needs range_meters >= 0.");

        return new GroundZoneParameters(
            AbilityTimeline.Read(json),
            json.RequireFloat("slow_ratio", min: 0f, max: 0.99f),
            json.OptionalString("zone_tag"));
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(in context, (GroundZoneParameters)parameters);

    private sealed class Instance : PhasedAbilityInstance
    {
        private readonly GroundZoneParameters _p;
        private readonly Vector3 _center;

        public Instance(in AbilityCastContext context, GroundZoneParameters p)
            : base(context.Caster.Id, context.Skill.Id, p.Timeline)
        {
            _p = p;
            float radius = context.Skill.AreaRadiusMeters * context.Passives.AreaMult;
            float maxRange = context.Skill.RangeMeters * context.Passives.RangeMult;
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
            float duration = ctx.Skill.DurationSeconds * ctx.Passives.DurationMult;

            ctx.Owner.SpawnGroundZone(ctx.Caster, ctx.Skill, _p.ZoneTag ?? string.Empty, _center, radius, duration, _p.SlowRatio);

            var targets = ctx.Owner.RentTargetSnapshot(ctx.Caster.Id, ctx.Caster.Faction, ctx.Actors);
            try
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (!IsInsideDisc(target, _center, radius) || !ctx.Owner.CanStrike(_center, target.Position))
                        continue;

                    if (_p.SlowRatio > 0f && AbilityTargeting.CanReceiveStatus(target))
                    {
                        float slowRatio = target.EnemyDef?.IsBoss == true
                            ? MathF.Min(_p.SlowRatio, ctx.Tuning.BossSlowMaxRatio)
                            : _p.SlowRatio;
                        target.StatusEffects.RefreshOrAdd(
                            new ActiveStatusEffect(StatusEffectKind.Slow, ctx.Tuning.ZoneInitialSlowSeconds, slowRatio, ctx.Skill.Id));
                    }
                    if (ctx.Skill.BaseDamage > 0f)
                    {
                        var req = new DamageRequest(ctx.Caster.Id, target.Id, ctx.Skill.Id, ctx.Skill.BaseDamage, target.Position, Vector3.Zero,
                            SkillDamageMultiplier: ctx.Passives.DamageMult);
                        Strike(in ctx, target, in req);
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
