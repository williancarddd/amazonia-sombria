using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// How much one footstep writes into the live ground layer: ground cover flattens a little under every
/// step, and a step taken in water or mud leaves the ground behind it wet.
/// </summary>
/// <remarks>
/// Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded.
/// </remarks>
public sealed record SurfaceFootstepDeposit(
    float TrampleGain,
    float TrampleRadiusMetres,
    float WetnessGain,
    float WetnessRadiusMetres)
{
    /// <summary>About seven steps over the same spot wear it down to a bare trail.</summary>
    public const float DefaultTrampleGain = 0.14f;

    /// <summary>
    /// Spans at least one 0.5 m cell, so repeated passes along a line accumulate coherently instead of
    /// depending on where inside a cell each foot happened to land.
    /// </summary>
    public const float DefaultTrampleRadiusMetres = 0.60f;

    /// <summary>A step in water or mud leaves the ground distinctly damp.</summary>
    public const float DefaultWetnessGain = 0.30f;

    /// <summary>Slightly wider than the trample disc: water spreads further than a boot print.</summary>
    public const float DefaultWetnessRadiusMetres = 0.55f;

    /// <summary>Fallback deposit used when no content database is available.</summary>
    public static SurfaceFootstepDeposit Default { get; } = new(
        DefaultTrampleGain,
        DefaultTrampleRadiusMetres,
        DefaultWetnessGain,
        DefaultWetnessRadiusMetres);

    /// <summary>Reads the authoritative deposit amounts from <c>balance_constants</c>.</summary>
    public static SurfaceFootstepDeposit FromBalance(GameDataSet data) => new(
        data.GetConstant("surface_step_trample_gain"),
        data.GetConstant("surface_step_trample_radius_m"),
        data.GetConstant("surface_step_wetness_gain"),
        data.GetConstant("surface_step_wetness_radius_m"));
}
