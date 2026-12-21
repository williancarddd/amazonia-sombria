using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary><c>mark_target</c>: Marks the best hostile in range and in sight for <c>duration_seconds</c>.</summary>
internal sealed class MarkTargetBehavior : IAbilityBehavior
{
    public string Key => "mark_target";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.RangeMeters <= 0f || skill.DurationSeconds <= 0f)
            throw json.Error("mark_target needs range_meters > 0 and duration_seconds > 0.");

        return new MarkTargetParameters(AbilityTimeline.Read(json));
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(context.Caster.Id, context.Skill.Id, context.TargetPoint, (MarkTargetParameters)parameters);

    private sealed class Instance(ActorId casterId, string skillId, Vector3? targetPoint, MarkTargetParameters p)
        : PhasedAbilityInstance(casterId, skillId, p.Timeline)
    {
        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            float range = ctx.Skill.RangeMeters * ctx.Passives.RangeMult;
            float duration = ctx.Skill.DurationSeconds * ctx.Passives.DurationMult;
            var best = AbilityTargeting.FindBestMarkTarget(ctx.Caster, ctx.Actors, range, targetPoint, ctx.Owner.CanStrikeQuery);
            best?.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Marked, duration, 1f, ctx.Skill.Id));
        }
    }
}
