using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Tuning of the global flood pulse.
/// </summary>
/// <remarks>
/// <para>The real Amazon swings about 10 m a year in the central basin (16 m west, 6 m east). The Phase 0
/// procedural basin is only ~2.4 m deep, so the amplitude here is scaled down to keep the creek from
/// either vanishing or overflowing its bowl; the authored relief of Phase 1 has the 40 m range the
/// dramatic version needs.</para>
///
/// <para>Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded.</para>
/// </remarks>
public sealed record SeasonProfile(
    float SeasonLengthSeconds,
    float WaterAmplitudeMetres,
    float RainWetnessPerSecond)
{
    /// <summary>Fifteen minutes a season, one hour for the whole year.</summary>
    public const float DefaultSeasonLengthSeconds = 900f;

    /// <summary>Peak-to-trough is twice this, so 1.1 m across the year (floods low banks without overflowing dry clearings).</summary>
    public const float DefaultWaterAmplitudeMetres = 0.55f;

    /// <summary>Wetness written into the ground per second at full downpour.</summary>
    public const float DefaultRainWetnessPerSecond = 0.05f;

    /// <summary>Fallback profile used when no content database is available.</summary>
    public static SeasonProfile Default { get; } = new(
        DefaultSeasonLengthSeconds,
        DefaultWaterAmplitudeMetres,
        DefaultRainWetnessPerSecond);

    /// <summary>Reads the authoritative values from <c>balance_constants</c>.</summary>
    public static SeasonProfile FromBalance(GameDataSet data) => new(
        data.GetConstant("season_length_s"),
        data.GetConstant("season_water_amplitude_m"),
        data.GetConstant("season_rain_wetness_per_s"));

    /// <summary>Seconds in a full four-season year.</summary>
    public float YearLengthSeconds => SeasonLengthSeconds * 4f;
}
