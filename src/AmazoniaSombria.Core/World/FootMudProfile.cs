using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// How mud sticks to an actor's feet and comes off again, in normalised units.
/// </summary>
/// <remarks>
/// Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded.
/// </remarks>
public sealed record FootMudProfile(
    float PickupPerStep,
    float DepositFraction,
    float DepositRadiusMetres,
    float MinVisibleLoad)
{
    /// <summary>Asymptotic pickup: two or three steps in the creek are enough to be properly filthy.</summary>
    public const float DefaultPickupPerStep = 0.45f;

    /// <summary>
    /// Share of the remaining load left behind per step on dry ground. At 0.18 the load decays
    /// geometrically and roughly twenty steps clean a boot off.
    /// </summary>
    public const float DefaultDepositFraction = 0.18f;

    /// <summary>
    /// Mud smears wider than the sole that dropped it, and the stamp has to span more than one cell or a
    /// bilinear read of the grid averages it away to nothing.
    /// </summary>
    public const float DefaultDepositRadiusMetres = 0.80f;

    /// <summary>Below this the boot counts as clean: no deposit and no print.</summary>
    public const float DefaultMinVisibleLoad = 0.05f;

    /// <summary>Fallback profile used when no content database is available.</summary>
    public static FootMudProfile Default { get; } = new(
        DefaultPickupPerStep,
        DefaultDepositFraction,
        DefaultDepositRadiusMetres,
        DefaultMinVisibleLoad);

    /// <summary>Reads the authoritative values from <c>balance_constants</c>.</summary>
    public static FootMudProfile FromBalance(GameDataSet data) => new(
        data.GetConstant("foot_mud_pickup_per_step"),
        data.GetConstant("foot_mud_deposit_fraction"),
        data.GetConstant("foot_mud_deposit_radius_m"),
        data.GetConstant("foot_mud_min_visible"));
}
