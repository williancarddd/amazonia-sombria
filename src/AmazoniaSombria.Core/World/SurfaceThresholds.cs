using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Normalised cut-off points where the live ground state overrides the terrain's base material.
/// </summary>
/// <remarks>
/// Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded.
/// </remarks>
public sealed record SurfaceThresholds(float MudWetness, float TrailWear)
{
    /// <summary>Combined wetness/mud level at which dry ground starts reading as mud.</summary>
    public const float DefaultMudWetness = 0.45f;

    /// <summary>
    /// Trail wear at which ground cover reads as bare dirt. Matches the cut-off the hand-authored
    /// trail mask already used, so an empty live layer classifies exactly as before.
    /// </summary>
    public const float DefaultTrailWear = 0.45f;

    /// <summary>Fallback thresholds used when no content database is available.</summary>
    public static SurfaceThresholds Default { get; } = new(DefaultMudWetness, DefaultTrailWear);

    /// <summary>Reads the authoritative thresholds from <c>balance_constants</c>.</summary>
    public static SurfaceThresholds FromBalance(GameDataSet data) => new(
        data.GetConstant("surface_mud_wetness_threshold"),
        data.GetConstant("surface_trail_wear_threshold"));
}
