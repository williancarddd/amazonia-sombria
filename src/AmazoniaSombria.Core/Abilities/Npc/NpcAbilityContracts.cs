using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities.Npc;

/// <summary>Typed parameters of one NPC ability entry, parsed and validated once at load (§8.5).</summary>
public interface INpcAbilityParameters
{
}

/// <summary>
/// Data-driven enemy ability archetype (Strategy + Registry, V51), selected by the <c>id</c> of an entry of
/// <c>enemies.behavior_json.abilities</c>, e.g. <c>{"id":"knockback_immunity","interval_s":15,"duration_s":5}</c>.
/// </summary>
public interface INpcAbilityArchetype
{
    /// <summary>Value of <c>abilities[].id</c> that selects this archetype.</summary>
    string Id { get; }

    /// <summary>
    /// Reads this archetype's keys from one ability entry and validates them. Throws
    /// <see cref="ContentValidationException"/>; the caller rejects any key left unread.
    /// </summary>
    INpcAbilityParameters Parse(EnemyDefinition enemy, EffectJsonReader json);

    /// <summary>The live state of the ability on one enemy.</summary>
    INpcAbility CreateInstance(INpcAbilityParameters parameters);
}

/// <summary>
/// One ability running on one enemy. Ticked every fixed step while that enemy is alive; the ability reads the
/// <see cref="NpcAbilityContext.Situation"/> to decide whether its clock runs (engaged, unaware, in the Breu…).
/// </summary>
public interface INpcAbility
{
    string Id { get; }

    /// <summary>Advances the ability by <paramref name="dt"/> seconds; returns what the session must apply now.</summary>
    NpcAbilitySignals Tick(float dt, in NpcAbilityContext context);

    /// <summary>
    /// Back to the state of a fresh encounter (timers at zero, nothing active); an effect that was running on
    /// <paramref name="self"/> says on <paramref name="events"/> that it ended.
    /// </summary>
    void Reset(Actor self, IEventBus events);
}

/// <summary>
/// What an ability asks of the session in a step, beyond the status effects it puts on its own actor (V70).
/// </summary>
[Flags]
public enum NpcAbilitySignals
{
    None = 0,

    /// <summary>
    /// The enemy notices its prey at once, as a hit would make it (full awareness, provocation from the prey's spot):
    /// a sprung voice lure.
    /// </summary>
    RevealsPrey = 1 << 0,
}

/// <summary>
/// What the enemy knows in this step, as its abilities see it (V51, V70): its brain state, whether it knows a target
/// (sees it or was provoked by it), whether the clock is in the Breu, and the player when the enemy could perceive them
/// (alive and not invisible); <paramref name="Prey"/> is null otherwise.
/// </summary>
public readonly record struct NpcAbilitySituation(EnemyStateId State, bool TargetKnown, bool IsBreu, Actor? Prey)
{
    /// <summary>Chasing, striking or recovering from a strike (<see cref="NpcAbilityDirector.IsEngaged"/>).</summary>
    public bool IsEngaged => NpcAbilityDirector.IsEngaged(State);

    /// <summary>
    /// Idle or patrolling, with no target in sight or in memory: an enemy that has not found anyone (V70). An alerted
    /// enemy (only entered after a chase) or one walking home has already met its prey, so it is not unaware.
    /// </summary>
    public bool IsUnaware =>
        !TargetKnown && State is EnemyStateId.Idle or EnemyStateId.Patrol;
}

/// <summary>
/// The world questions an ability may ask (V70), answered by the session from its navigation grid and terrain. Null in
/// tests without a world: the ability then uses the straight line on the enemy's own height.
/// </summary>
public interface INpcAbilityWorld
{
    /// <summary>
    /// The furthest point from <paramref name="from"/> toward <paramref name="to"/> that stays on walkable ground in a
    /// straight line, on the ground height there (<paramref name="from"/> itself when the first step is blocked).
    /// </summary>
    Vector3 FurthestWalkablePoint(Vector3 from, Vector3 to);

    /// <summary>
    /// True when someone standing at <paramref name="targetFeet"/> could have walked to <paramref name="point"/>: a
    /// clear walkable line between them (no wall or blocker in between) and a height gap between the feet and the
    /// ground under the point no larger than an enemy's melee height reach (not on a bridge or ledge above it).
    /// </summary>
    bool IsWithinReach(Vector3 point, Vector3 targetFeet);
}

/// <summary>
/// What an ability may act on during its tick: the enemy that owns it, the event bus, what the enemy knows this step and
/// the world probe (null without a world).
/// </summary>
public readonly record struct NpcAbilityContext(Actor Self, IEventBus Events, NpcAbilitySituation Situation, INpcAbilityWorld? World);

