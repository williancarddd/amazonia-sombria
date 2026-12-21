namespace AmazoniaSombria.Core.World;

/// <summary>
/// Life stage of one piece of standing flora. Damage walks it down and time walks it back up, which is
/// what lets the forest take damage without being permanently stripped.
/// </summary>
public enum FloraStage
{
    /// <summary>Whole and full size.</summary>
    Intact,

    /// <summary>Bark chipped and sap running, but still standing and still blocking.</summary>
    Scarred,

    /// <summary>Felled: a stump with a much smaller blocker, waiting to come back.</summary>
    Broken,

    /// <summary>First shoot out of the stump: no blocker at all.</summary>
    Sprout,

    /// <summary>Half-grown, blocks again but at reduced size.</summary>
    Sapling,
}

/// <summary>Handle to one registered piece of flora. Stable for the registry's life.</summary>
public readonly record struct FloraId(int Value)
{
    public static readonly FloraId None = new(-1);

    public bool IsValid => Value >= 0;
}

/// <summary>What one call to <see cref="FloraRegistry.ApplyDamage"/> did.</summary>
/// <param name="Accepted">False when the flora is not destructible or is already felled.</param>
/// <param name="StageChanged">True when the stage moved, so the presentation has to catch up.</param>
/// <param name="Stage">Stage after the damage.</param>
/// <param name="HealthFraction">Remaining health in [0, 1].</param>
public readonly record struct FloraDamageResult(
    bool Accepted,
    bool StageChanged,
    FloraStage Stage,
    float HealthFraction);
