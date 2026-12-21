using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary>
/// <c>dash_strike</c>: dash toward the aim through the movement owner, then strike the targets around the landing point
/// that are in its line of sight, pushing them away from it.
/// </summary>
internal sealed class DashStrikeBehavior : IAbilityBehavior
{
    public string Key => "dash_strike";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.RangeMeters <= 0f || skill.AreaRadiusMeters <= 0f)
            throw json.Error("dash_strike needs range_meters > 0 and area_radius_meters > 0.");

        return new DashStrikeParameters(
            AbilityTimeline.Read(json),
            json.RequireFloat("knockback_m", min: 0f),
            json.OptionalFlag("guaranteed_crit_when_undetected"));
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(in context, (DashStrikeParameters)parameters);

    private sealed class Instance : PhasedAbilityInstance
    {
        private readonly DashStrikeParameters _p;
        private readonly Vector3 _dir;
        private readonly float _dashDistance;

        public Instance(in AbilityCastContext context, DashStrikeParameters p)
            : base(context.Caster.Id, context.Skill.Id, p.Timeline)
        {
            _p = p;
            _dir = FlatDirection(context.Direction);
            float maxDist = context.Skill.RangeMeters * context.Passives.RangeMult + context.Passives.BonusDashRangeMeters;
            _dashDistance = AbilityTargeting.ResolveRelativeRange(context.Origin, context.TargetPoint, context.Tuning.MinDashDistanceMeters, maxDist);
        }

        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            Vector3 origin = ctx.Caster.Position;
            ctx.Caster.Position = ctx.Owner.MoveActor(ctx.Caster, _dir * _dashDistance);
            var landing = ctx.Caster.Position;
            var hitPoints = new List<Vector3>();

            float hitRadius = ctx.Skill.AreaRadiusMeters * ctx.Passives.AreaMult;
            var targets = ctx.Owner.RentTargetSnapshot(ctx.Caster.Id, ctx.Caster.Faction, ctx.Actors);
            try
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (!IsInsideDisc(target, landing, hitRadius) || !ctx.Owner.CanStrike(landing, target.Position))
                        continue;

                    var req = new DamageRequest(ctx.Caster.Id, target.Id, ctx.Skill.Id, ctx.Skill.BaseDamage,
                        target.Position, PushAwayFromLanding(target.Position, landing) * _p.KnockbackMeters,
                        GuaranteedCritWhenUndetected: _p.GuaranteedCritWhenUndetected,
                        CritMultiplierOverride: StealthCritOverride(in ctx, _p.GuaranteedCritWhenUndetected, target),
                        SkillDamageMultiplier: ctx.Passives.DamageMult);
                    var result = Strike(in ctx, target, in req);
                    if (result.Applied)
                        hitPoints.Add(req.HitPoint);
                }
            }
            finally
            {
                ctx.Owner.ReturnTargetSnapshot(targets);
            }

            ctx.Events.Publish(new AbilityDashStruck(
                ctx.Caster.Id,
                ctx.Skill.Id,
                ctx.Skill.ElementId,
                origin,
                landing,
                _dir,
                hitRadius,
                hitPoints.ToArray()));
        }

        /// <summary>
        /// The caster stands at the landing point, so every struck target is pushed straight away from it: a target
        /// the dash went past is thrown back along the path, never forward into the caster (W3 review). One standing on
        /// the landing point itself is pushed sideways, off the dash line.
        /// </summary>
        private Vector3 PushAwayFromLanding(Vector3 targetPosition, Vector3 landing)
        {
            var away = new Vector3(targetPosition.X - landing.X, 0f, targetPosition.Z - landing.Z);
            return away.LengthSquared() > 1e-4f
                ? Vector3.Normalize(away)
                : new Vector3(-_dir.Z, 0f, _dir.X);
        }
    }
}
