namespace AmazoniaSombria.Core.Abilities.Npc;

/// <summary>NPC ability archetypes by <c>abilities[].id</c> (V51). Content tests validate every enemy against it.</summary>
public sealed class NpcAbilityRegistry
{
    private readonly Dictionary<string, INpcAbilityArchetype> _archetypes = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> Ids => _archetypes.Keys;

    /// <summary>Adds an archetype; a second one with the same id is a wiring error, not an override.</summary>
    /// <exception cref="ArgumentException">An archetype with <see cref="INpcAbilityArchetype.Id"/> is already registered.</exception>
    public void Register(INpcAbilityArchetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        if (!_archetypes.TryAdd(archetype.Id, archetype))
            throw new ArgumentException($"An NPC ability archetype with id '{archetype.Id}' is already registered.", nameof(archetype));
    }

    public bool TryGet(string id, out INpcAbilityArchetype archetype) => _archetypes.TryGetValue(id, out archetype!);

    public static NpcAbilityRegistry CreateDefault()
    {
        var registry = new NpcAbilityRegistry();
        registry.Register(new KnockbackImmunityAbility());
        registry.Register(new VoiceLureAbility());
        return registry;
    }
}
