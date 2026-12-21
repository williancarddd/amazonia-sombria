using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;

namespace AmazoniaSombria.Core.Abilities.Npc;

/// <summary>Parameters of <c>knockback_immunity</c>: a window of <paramref name="DurationSeconds"/> every <paramref name="IntervalSeconds"/>.</summary>
public sealed record KnockbackImmunityParameters(float IntervalSeconds, float DurationSeconds) : INpcAbilityParameters;

/// <summary>
/// <c>knockback_immunity</c> (V51): every <c>interval_s</c> seconds of engagement (chasing, striking or recovering;
/// <see cref="NpcAbilitySituation.IsEngaged"/>) the enemy roots itself and hits stop
/// pushing it for <c>duration_s</c> seconds (<see cref="StatusEffectKind.KnockbackImmune"/>, checked by the combat
/// resolver's knockback step). Outside the window it is pushed like anyone else. The interval runs from one window's
/// start to the next, so <c>duration_s</c> must be shorter than <c>interval_s</c>, or the immunity would never end.
/// </summary>
public sealed class KnockbackImmunityAbility : INpcAbilityArchetype
{
    public const string AbilityId = "knockback_immunity";

    public string Id => AbilityId;

    public INpcAbilityParameters Parse(EnemyDefinition enemy, EffectJsonReader json)
    {
        ArgumentNullException.ThrowIfNull(json);
        float interval = json.RequireFloat("interval_s", min: 0.1f);
        float duration = json.RequireFloat("duration_s", min: 0.1f);
        if (duration >= interval)
            throw json.Error("knockback_immunity needs duration_s shorter than interval_s.");
        return new KnockbackImmunityParameters(interval, duration);
    }

    public INpcAbility CreateInstance(INpcAbilityParameters parameters) =>
        new Instance((KnockbackImmunityParameters)parameters);

    private sealed class Instance : INpcAbility
    {
        private readonly KnockbackImmunityParameters _p;
        private float _engagedSeconds;

        public Instance(KnockbackImmunityParameters p) => _p = p;

        public string Id => AbilityId;

        public NpcAbilitySignals Tick(float dt, in NpcAbilityContext context)
        {
            // Only engaged time counts: a patrolling, alerted or returning enemy keeps its clock where it is.
            if (!context.Situation.IsEngaged)
                return NpcAbilitySignals.None;

            _engagedSeconds += dt;
            if (_engagedSeconds < _p.IntervalSeconds)
                return NpcAbilitySignals.None;

            _engagedSeconds -= _p.IntervalSeconds;
            context.Self.StatusEffects.RefreshOrAdd(
                new ActiveStatusEffect(StatusEffectKind.KnockbackImmune, _p.DurationSeconds, 1f, AbilityId));
            return NpcAbilitySignals.None;
        }

        public void Reset(Actor self, IEventBus events) => _engagedSeconds = 0f;
    }
}
