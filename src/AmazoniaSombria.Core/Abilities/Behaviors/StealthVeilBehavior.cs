using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary><c>stealth_veil</c>: the caster turns Invisible for <c>duration_seconds</c>.</summary>
internal sealed class StealthVeilBehavior : IAbilityBehavior
{
    public string Key => "stealth_veil";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.DurationSeconds <= 0f)
            throw json.Error("stealth_veil needs duration_seconds > 0.");

        return new StealthVeilParameters(AbilityTimeline.Read(json));
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(context.Caster.Id, context.Skill.Id, (StealthVeilParameters)parameters);

    private sealed class Instance(ActorId casterId, string skillId, StealthVeilParameters p)
        : PhasedAbilityInstance(casterId, skillId, p.Timeline)
    {
        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            float duration = ctx.Skill.DurationSeconds * ctx.Passives.DurationMult;
            ctx.Caster.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Invisible, duration, 1f, ctx.Skill.Id));
        }
    }
}
