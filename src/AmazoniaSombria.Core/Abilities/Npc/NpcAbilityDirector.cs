using System.Runtime.CompilerServices;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;

namespace AmazoniaSombria.Core.Abilities.Npc;

/// <summary>
/// Single owner of the enemy abilities at run time (§4.4, V51): it keeps one live ability set per enemy actor, built from
/// the <see cref="NpcAbilityCatalog"/> the first time that enemy is ticked, and ticks it once per fixed step while the
/// enemy is alive, handing every ability what the enemy knows (<see cref="NpcAbilitySituation"/>). Each archetype decides
/// when its clock runs: <c>knockback_immunity</c> only while engaged, <c>voice_lure</c> only while unaware in the Breu.
/// What an ability does lands on the actor itself (status effects) or on the bus, so the rules that read it (the combat
/// resolver's knockback step, the strike multiplier below) and the presentation need nothing else from here; the one
/// thing the session applies is the returned <see cref="NpcAbilitySignals"/>.
/// </summary>
/// <remarks>
/// The sets hang off the actors weakly: a despawned or retired enemy takes its state with it, and a respawned one (a
/// new actor) starts a fresh encounter.
/// </remarks>
public sealed class NpcAbilityDirector
{
    private readonly NpcAbilityCatalog _catalog;
    private readonly IEventBus _events;
    private readonly INpcAbilityWorld? _world;
    private readonly ConditionalWeakTable<Actor, INpcAbility[]> _live = new();

    /// <param name="world">Ground questions (walkable points) answered by the session; null without a world (tests).</param>
    public NpcAbilityDirector(NpcAbilityCatalog catalog, IEventBus events, INpcAbilityWorld? world = null)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _world = world;
    }

    /// <summary>
    /// The enemy is fighting: chasing, striking, or recovering from a strike. The recovery is the tail of the attack
    /// cycle, so the timers do not stall between two swings.
    /// </summary>
    public static bool IsEngaged(EnemyStateId state) =>
        state is EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover;

    /// <summary>
    /// One fixed step for <paramref name="actor"/>, an instance of <paramref name="enemy"/>, in
    /// <paramref name="situation"/>. Returns what the session must apply now (none for a dead enemy).
    /// </summary>
    public NpcAbilitySignals Tick(Actor actor, EnemyDefinition enemy, in NpcAbilitySituation situation, float dt)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(enemy);
        if (dt <= 0f || actor.Health is not { IsAlive: true })
            return NpcAbilitySignals.None;

        var abilities = Resolve(actor, enemy);
        if (abilities.Length == 0)
            return NpcAbilitySignals.None;

        var context = new NpcAbilityContext(actor, _events, situation, _world);
        var signals = NpcAbilitySignals.None;
        for (int i = 0; i < abilities.Length; i++)
            signals |= abilities[i].Tick(dt, in context);
        return signals;
    }

    /// <summary>
    /// The damage multiplier of the strike <paramref name="attacker"/> throws now at <paramref name="target"/> (V70):
    /// an ambush armed by <c>voice_lure</c> (<see cref="StatusEffectKind.Ambush"/>) multiplies this one strike and is
    /// spent by it, hit or miss, and <see cref="AmbushStruck"/> is published; 1 otherwise. The caller scales the strike's
    /// base damage by it, as a boss pulse scales its own by <c>damage_mult</c>, so the combat resolver applies it once and
    /// the multiplied amount shows in <see cref="DamageApplied"/>.
    /// </summary>
    public float SpendStrikeMultiplier(Actor attacker, ActorId target)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        if (!attacker.StatusEffects.TryConsume(StatusEffectKind.Ambush, out float multiplier))
            return 1f;

        _events.Publish(new AmbushStruck(attacker.Id, target, multiplier, attacker.Position));
        return multiplier;
    }

    /// <summary>
    /// Restarts every ability timer of <paramref name="actor"/>: an encounter reset, or an enemy waking from dormancy
    /// (it was not simulated meanwhile, so nothing it had running, such as a voice lure, may carry on). Effects that were
    /// running publish their end.
    /// </summary>
    public void Reset(Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!_live.TryGetValue(actor, out var abilities))
            return;
        for (int i = 0; i < abilities.Length; i++)
            abilities[i].Reset(actor, _events);
    }

    /// <summary>True when <paramref name="enemyId"/> has the named ability in its catalog definition.</summary>
    public bool HasAbility(string enemyId, string abilityId)
    {
        var defs = _catalog.For(enemyId);
        for (int i = 0; i < defs.Count; i++)
        {
            if (string.Equals(defs[i].Archetype.Id, abilityId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private INpcAbility[] Resolve(Actor actor, EnemyDefinition enemy)
    {
        if (_live.TryGetValue(actor, out var abilities))
            return abilities;

        var definitions = _catalog.For(enemy.Id);
        abilities = definitions.Count == 0 ? [] : new INpcAbility[definitions.Count];
        for (int i = 0; i < definitions.Count; i++)
            abilities[i] = definitions[i].Archetype.CreateInstance(definitions[i].Parameters);
        _live.Add(actor, abilities);
        return abilities;
    }
}
