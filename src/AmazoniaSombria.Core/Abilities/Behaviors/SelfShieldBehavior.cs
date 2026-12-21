using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Abilities.Behaviors;

/// <summary><c>self_shield</c>: the caster absorbs <c>shield_amount</c> damage for <c>duration_seconds</c>.</summary>
internal sealed class SelfShieldBehavior : IAbilityBehavior
{
    public string Key => "self_shield";

    public IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json)
    {
        if (skill.DurationSeconds <= 0f)
            throw json.Error("self_shield needs duration_seconds > 0.");

        return new SelfShieldParameters(AbilityTimeline.Read(json), json.RequireFloat("shield_amount", min: 0.01f));
    }

    public IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters) =>
        new Instance(context.Caster.Id, context.Skill.Id, (SelfShieldParameters)parameters);

    private sealed class Instance(ActorId casterId, string skillId, SelfShieldParameters p)
        : PhasedAbilityInstance(casterId, skillId, p.Timeline)
    {
        protected override void OnEnterActive(in AbilityCastContext ctx)
        {
            float duration = ctx.Skill.DurationSeconds * ctx.Passives.DurationMult;
            float shield = ctx.Owner.Stats.ShieldAmount(p.ShieldAmount, ctx.Caster.Attributes, ctx.Passives.ShieldMult);
            ctx.Caster.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Shield, duration, shield, ctx.Skill.Id));
        }
    }
}
