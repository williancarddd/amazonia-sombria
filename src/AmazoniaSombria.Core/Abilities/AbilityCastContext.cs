using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>Everything an archetype instance needs for one cast or tick; built only by <see cref="AbilityCaster"/>.</summary>
public readonly record struct AbilityCastContext(
    Actor Caster,
    SkillDefinition Skill,
    Vector3 Origin,
    Vector3 Direction,
    ActorRegistry Actors,
    CombatResolver Combat,
    DifficultyPresetDefinition Difficulty,
    double SimulatedSeconds,
    float CasterEquipAttackPower,
    Func<Actor, float> GetTargetEquipDefense,
    PassiveModifiers Passives,
    AbilityCaster Owner,
    EventBus Events,
    Vector3? TargetPoint = null,
    Func<float, float, float>? SampleTerrainHeight = null)
{
    public AbilityTuning Tuning => Owner.Tuning;
}
