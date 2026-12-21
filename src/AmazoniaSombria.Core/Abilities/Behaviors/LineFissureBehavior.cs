using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary>
/// <c>line_fissure</c>: a lane along the aim that stops at the first blocker. With <c>conducts_zone_tag</c> it also
/// electrifies every matching ground zone the lane crosses (storm conduction, V07).
/// </summary>
internal sealed class LineFissureBehavior : IAbilityBehavior
{
    public string Key => "line_fissure";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.RangeMeters <= 0f)
            throw json.Error("line_fissure needs range_meters > 0.");

        float slowRatio = json.OptionalFloat("slow_ratio", 0f, min: 0f, max: 0.99f);
        if (slowRatio > 0f && skill.DurationSeconds <= 0f)
            throw json.Error("line_fissure with slow_ratio needs duration_seconds > 0.");

        return new LineFissureParameters(
            AbilityTimeline.Read(json),
            json.RequireFloat("half_width_m", min: 0.05f),
            json.RequireFloat("knockback_m", min: 0f),
            json.RequireBool("ignore_frontal_armor"),
            json.OptionalFloat("shock_s", 0f, min: 0f),
            json.OptionalString("conducts_zone_tag"), slowRatio);
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(in context, (LineFissureParameters)parameters);

    private sealed class Instance : PhasedAbilityInstance
    {
        private readonly LineFissureParameters _p;
        private readonly Vector3 _origin;
        private readonly Vector3 _dir;
        private readonly float _reachMeters;

        public Instance(in AbilityCastContext context, LineFissureParameters p)
            : base(context.Caster.Id, context.Skill.Id, p.Timeline)
        {
            _p = p;
            _origin = context.Origin;
            _dir = FlatDirection(context.Direction);

            float maxRange = context.Skill.RangeMeters * context.Passives.RangeMult;
            float aimedRange = AbilityTargeting.ResolveRelativeRange(_origin, context.TargetPoint, context.Tuning.MinLineRangeMeters, maxRange);
            _reachMeters = context.Owner.ResolveStrikeReach(_origin, _dir, aimedRange);
            float halfWidth = p.HalfWidthMeters * context.Passives.AreaMult;

            context.Events.Publish(new AbilityTelegraphStarted(
                context.Caster.Id,
                context.Skill.Id,
                context.Skill.ElementId,
                _origin,
                _origin + _dir * _reachMeters,
                _dir,
                RadiusMeters: 0f,
                RangeMeters: _reachMeters,
                HalfWidthMeters: halfWidth,
                WindupSeconds: p.Timeline.WindupSeconds));
        }

        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            float halfWidth = _p.HalfWidthMeters * ctx.Passives.AreaMult;
            var fwd = new Vector2(_dir.X, _dir.Z);

            var targets = ctx.Owner.RentTargetSnapshot(ctx.Caster.Id, ctx.Caster.Faction, ctx.Actors);
            try
            {
                var hitPoints = new List<Vector3>();
                bool laneStruck = false;
                float strongestLaneHit = 0f;
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    var rel = new Vector2(target.Position.X - _origin.X, target.Position.Z - _origin.Z);
                    float along = Vector2.Dot(rel, fwd);
                    if (along < 0f || along > _reachMeters)
                        continue;

                    float perp = MathF.Abs(rel.X * fwd.Y - rel.Y * fwd.X);
                    if (perp > halfWidth + target.RadiusMeters || !ctx.Owner.CanStrike(_origin, target.Position))
                        continue;

                    var req = new DamageRequest(ctx.Caster.Id, target.Id, ctx.Skill.Id, ctx.Skill.BaseDamage,
                        target.Position, _dir * _p.KnockbackMeters, IgnoreFrontalArmor: _p.IgnoreFrontalArmor,
                        SkillDamageMultiplier: ctx.Passives.DamageMult);
                    var result = Strike(in ctx, target, in req);
                    if (!result.Applied)
                        continue;

                    laneStruck = true;
                    strongestLaneHit = MathF.Max(strongestLaneHit, result.DamageBeforeGate);
                    hitPoints.Add(target.Position);
                    if (target.Health is not { IsAlive: true } || !AbilityTargeting.CanReceiveStatus(target))
                        continue;

                    if (_p.SlowRatio > 0f)
                    {
                        float ratio = target.EnemyDef?.IsBoss == true
                            ? MathF.Min(_p.SlowRatio, ctx.Tuning.BossSlowMaxRatio)
                            : _p.SlowRatio;
                        target.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(
                            StatusEffectKind.Slow, ctx.Skill.DurationSeconds * ctx.Passives.DurationMult, ratio, ctx.Skill.Id));
                    }
                    if (_p.ShockSeconds > 0f)
                    {
                        target.StatusEffects.RefreshOrAdd(
                            new ActiveStatusEffect(StatusEffectKind.Shocked, _p.ShockSeconds, 1f, ctx.Skill.Id));
                    }
                }

                ctx.Events.Publish(new AbilityLineStruck(
                    ctx.Caster.Id,
                    ctx.Skill.Id,
                    ctx.Skill.ElementId,
                    _origin,
                    _dir,
                    _reachMeters,
                    halfWidth,
                    hitPoints.ToArray()));

                if (_p.ConductsZoneTag is { } zoneTag)
                {
                    // V66: the share of the final damage the lane dealt (its strongest hit, after crit, Marked, armor,
                    // defense and shield; a boss's V62 health gate does not shrink it, since the gate is a form rule,
                    // not a weaker strike). A lane that struck nobody still electrifies the water: then the share is of
                    // its offense-scaled damage, the hit before any target-side step.
                    float laneHit = laneStruck
                        ? strongestLaneHit
                        : ctx.Combat.ComputeOutgoingDamage(ctx.Caster, ctx.Skill.BaseDamage, ctx.Difficulty, ctx.CasterEquipAttackPower, ctx.Passives.DamageMult);
                    Conduct(in ctx, zoneTag, halfWidth, laneHit * ctx.Tuning.ConductDamageMult, targets);
                }
            }
            finally
            {
                ctx.Owner.ReturnTargetSnapshot(targets);
            }
        }

        /// <summary>
        /// V07: every crossed zone with the tag electrifies the hostiles inside it, once per target per cast (actors
        /// already struck by the lane are skipped) and through the largest zone when zones overlap. V66: each conducted
        /// hit deals <paramref name="conductedDamage"/> (<c>storm_conduct_damage_mult</c> of the lane's final hit) as a
        /// final amount: no crit of its own and no Weakened, Marked, armor or defense again (the caster's Weakened came
        /// in once, through the lane hit). The conducted target's shields still absorb it and a boss's health gate
        /// still holds (<see cref="DamageRequest.AlreadyFinal"/>).
        /// </summary>
        private void Conduct(in AbilityCastContext ctx, string zoneTag, float halfWidth, float conductedDamage, List<Actor> targets)
        {
            var crossed = new List<(ActiveGroundZone Zone, Vector3 Entry)>();
            var segStart = new Vector2(_origin.X, _origin.Z);
            var fwd = new Vector2(_dir.X, _dir.Z);
            var zones = ctx.Owner.ActiveZones;
            for (int zi = 0; zi < zones.Count; zi++)
            {
                var zone = zones[zi];
                if (!string.Equals(zone.ZoneTag, zoneTag, StringComparison.Ordinal))
                    continue;

                var zoneCenter2 = new Vector2(zone.Center.X, zone.Center.Z);
                float t = Math.Clamp(Vector2.Dot(zoneCenter2 - segStart, fwd), 0f, _reachMeters);
                var closest2 = segStart + fwd * t;
                float combinedRadius = zone.RadiusMeters + halfWidth;
                if (Vector2.DistanceSquared(closest2, zoneCenter2) > combinedRadius * combinedRadius)
                    continue;

                crossed.Add((zone, new Vector3(closest2.X, zone.Center.Y, closest2.Y)));
            }

            if (crossed.Count == 0)
                return;

            // Largest zone first: a target standing in overlapping puddles is conducted through the biggest one.
            crossed.Sort((a, b) => b.Zone.RadiusMeters.CompareTo(a.Zone.RadiusMeters));

            for (int zi = 0; zi < crossed.Count; zi++)
            {
                var (zone, entryPoint) = crossed[zi];
                var conductedPositions = new List<Vector3>();
                for (int i = 0; i < targets.Count; i++)
                {
                    var target = targets[i];
                    if (HitTargets.Contains(target.Id) || target.Health is not { IsAlive: true } ||
                        !zone.Contains(target) || !ctx.Owner.CanStrike(zone.Center, target.Position))
                        continue;

                    var req = new DamageRequest(ctx.Caster.Id, target.Id, ctx.Skill.Id, conductedDamage,
                        target.Position, Vector3.Zero, AlreadyFinal: true);
                    var res = Strike(in ctx, target, in req);
                    if (!res.Applied)
                        continue;

                    conductedPositions.Add(target.Position);
                    if (target.Health.IsAlive && AbilityTargeting.CanReceiveStatus(target))
                    {
                        if (ctx.Tuning.ConductShockSeconds > 0f)
                        {
                            target.StatusEffects.RefreshOrAdd(
                                new ActiveStatusEffect(StatusEffectKind.Shocked, ctx.Tuning.ConductShockSeconds, 1f, ctx.Skill.Id));
                        }
                        if (ctx.Tuning.ConductStunSeconds > 0f)
                        {
                            bool isBoss = target.EnemyDef?.IsBoss == true;
                            if (!isBoss || !target.StatusEffects.Has(StatusEffectKind.KnockbackImmune))
                            {
                                float stunSec = isBoss
                                    ? ctx.Tuning.ConductStunSeconds * ctx.Tuning.BossStunDurationMult
                                    : ctx.Tuning.ConductStunSeconds;
                                if (stunSec > 0.01f)
                                {
                                    target.StatusEffects.RefreshOrAdd(
                                        new ActiveStatusEffect(StatusEffectKind.Stun, stunSec, 1f, ctx.Skill.Id));
                                }
                            }
                        }
                    }
                }

                zone.ConductedCount++;
                ctx.Events.Publish(new AbilityZoneConducted(
                    zone.ZoneId,
                    ctx.Caster.Id,
                    ctx.Skill.Id,
                    zone.SkillId,
                    zone.Center,
                    zone.RadiusMeters,
                    entryPoint,
                    conductedPositions.ToArray()));
            }
        }
    }
}
