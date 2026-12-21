using AmazoniaSombria.Core.Actors;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Which burst plays when an actor dies.</summary>
public enum DeathVfx : byte
{
    /// <summary>No burst: the protagonist and the escort have their own death and failure staging.</summary>
    None,

    /// <summary>A hostile's spirit dissolving into violet motes.</summary>
    Spirit,

    /// <summary>A spitter's toxic spray.</summary>
    Toxic,

    /// <summary>A wooden prop breaking into splinters (training posts are neutral, nothing living dies).</summary>
    Splinters,
}

/// <summary>
/// Picks the death burst from data (R8-17): the actor's <see cref="Faction"/> first, then, for hostiles, the
/// <c>enemies.archetype</c> tag. Archetype tags are checked against the seed by a content test.
/// </summary>
public static class DeathVfxStyles
{
    /// <summary>Hostile archetypes with their own burst; every other hostile dissolves as a spirit.</summary>
    public static IReadOnlyDictionary<string, DeathVfx> HostileByArchetype { get; } =
        new Dictionary<string, DeathVfx>(StringComparer.Ordinal)
        {
            ["ranged"] = DeathVfx.Toxic,
        };

    public static DeathVfx Resolve(Faction faction, string? archetype) => faction switch
    {
        Faction.Player => DeathVfx.None,
        Faction.Neutral => DeathVfx.Splinters,
        _ => archetype is not null && HostileByArchetype.TryGetValue(archetype, out var style) ? style : DeathVfx.Spirit,
    };
}
