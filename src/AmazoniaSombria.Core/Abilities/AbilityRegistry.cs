using AmazoniaSombria.Core.Abilities.Behaviors;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>Archetypes by <c>effect_json.behavior</c> key (§8.11). Content tests validate every skill against it.</summary>
public sealed class AbilityRegistry
{
    private readonly Dictionary<string, IAbilityBehavior> _behaviors = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Keys => _behaviors.Keys;

    /// <summary>Adds an archetype; a second one with the same key is a wiring error, not an override.</summary>
    /// <exception cref="ArgumentException">An archetype with <see cref="IAbilityBehavior.Key"/> is already registered.</exception>
    public void Register(IAbilityBehavior behavior)
    {
        ArgumentNullException.ThrowIfNull(behavior);
        if (!_behaviors.TryAdd(behavior.Key, behavior))
            throw new ArgumentException($"An ability behavior with key '{behavior.Key}' is already registered.", nameof(behavior));
    }

    public bool TryGet(string key, out IAbilityBehavior behavior) => _behaviors.TryGetValue(key, out behavior!);

    public static AbilityRegistry CreateDefault()
    {
        var reg = new AbilityRegistry();
        reg.Register(new AreaSlamBehavior());
        reg.Register(new LineFissureBehavior());
        reg.Register(new SelfShieldBehavior());
        reg.Register(new ProjectileBehavior());
        reg.Register(new DashStrikeBehavior());
        reg.Register(new StealthVeilBehavior());
        reg.Register(new GroundZoneBehavior());
        reg.Register(new MarkTargetBehavior());
        return reg;
    }
}
