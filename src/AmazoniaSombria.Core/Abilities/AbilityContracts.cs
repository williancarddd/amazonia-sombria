using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities;

public enum AbilityPhase
{
    Windup,
    Active,
    Recovery,
    Interrupted,
    Completed,
}

/// <summary>Typed parameter record of one archetype, parsed and validated once at load (§8.5, §8.11).</summary>
public interface IAbilityParameters
{
    AbilityTimeline Timeline { get; }
}

public interface IAbilityInstance
{
    ActorId CasterId { get; }
    string SkillId { get; }
    AbilityPhase Phase { get; }
    bool IsCancelable { get; }
    void Tick(float dt, in AbilityCastContext context);
    void Interrupt();
}

/// <summary>Data-driven ability archetype (Strategy + Registry, §8.11).</summary>
public interface IAbilityBehavior
{
    /// <summary>Value of <c>effect_json.behavior</c> that selects this archetype.</summary>
    string Key { get; }

    /// <summary>
    /// Reads this archetype's keys from <paramref name="json"/> and validates them together with the skill's columns.
    /// Throws <see cref="ContentValidationException"/>; the caller rejects any key left unread.
    /// </summary>
    IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json);

    IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters);
}

/// <summary>
/// Static line-of-sight query between two ground points: returns true when a blocker cuts the segment, with
/// <paramref name="hitFraction"/> in [0, 1] along it (the Client binds it to <c>GridRaycaster</c>).
/// </summary>
public delegate bool StrikeRaycast(Vector3 from, Vector3 to, out float hitFraction);
