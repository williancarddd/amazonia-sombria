using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// How standing flora takes damage and grows back, in seconds and normalised fractions.
/// </summary>
/// <remarks>
/// Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded.
/// </remarks>
public sealed record FloraProfile(
    float ScarredAtHealthFraction,
    float ScarHealSeconds,
    float BrokenToSproutSeconds,
    float SproutToSaplingSeconds,
    float SaplingToIntactSeconds,
    float TreeHealth = FloraProfile.DefaultTreeHealth,
    float UndergrowthHealth = FloraProfile.DefaultUndergrowthHealth,
    float SaplingHealthFraction = FloraProfile.DefaultSaplingHealthFraction,
    float SproutHealthFraction = FloraProfile.DefaultSproutHealthFraction)
{
    /// <summary>Share of full health a plant regrows with on reaching the sapling stage.</summary>
    public const float DefaultSaplingHealthFraction = 0.55f;

    /// <summary>Share of full health a plant regrows with on reaching the sprout stage.</summary>
    public const float DefaultSproutHealthFraction = 0.2f;

    /// <summary>Health of a scale-1 forest tree before it comes down; each tree scales it by its size.</summary>
    public const float DefaultTreeHealth = 220f;

    /// <summary>Health of a bush or fern: a couple of swings.</summary>
    public const float DefaultUndergrowthHealth = 28f;

    /// <summary>Below this share of health the trunk reads as wounded.</summary>
    public const float DefaultScarredAtHealthFraction = 0.6f;

    /// <summary>A wound that never got finished closes over in two minutes.</summary>
    public const float DefaultScarHealSeconds = 120f;

    /// <summary>A felled trunk lies as a stump for four minutes before the first shoot.</summary>
    public const float DefaultBrokenToSproutSeconds = 240f;

    public const float DefaultSproutToSaplingSeconds = 180f;
    public const float DefaultSaplingToIntactSeconds = 300f;

    /// <summary>Fallback profile used when no content database is available.</summary>
    public static FloraProfile Default { get; } = new(
        DefaultScarredAtHealthFraction,
        DefaultScarHealSeconds,
        DefaultBrokenToSproutSeconds,
        DefaultSproutToSaplingSeconds,
        DefaultSaplingToIntactSeconds,
        DefaultTreeHealth,
        DefaultUndergrowthHealth,
        DefaultSaplingHealthFraction,
        DefaultSproutHealthFraction);

    /// <summary>Reads the authoritative values from <c>balance_constants</c>.</summary>
    public static FloraProfile FromBalance(GameDataSet data) => new(
        data.GetConstant("flora_scarred_at_health_fraction"),
        data.GetConstant("flora_scar_heal_s"),
        data.GetConstant("flora_broken_to_sprout_s"),
        data.GetConstant("flora_sprout_to_sapling_s"),
        data.GetConstant("flora_sapling_to_intact_s"),
        data.GetConstant("flora_tree_health"),
        data.GetConstant("flora_undergrowth_health"),
        data.GetConstant("flora_sapling_health_fraction"),
        data.GetConstant("flora_sprout_health_fraction"));

    /// <summary>Seconds a stage waits before advancing on its own, or zero when it never does.</summary>
    public float DwellSeconds(FloraStage stage) => stage switch
    {
        FloraStage.Scarred => ScarHealSeconds,
        FloraStage.Broken => BrokenToSproutSeconds,
        FloraStage.Sprout => SproutToSaplingSeconds,
        FloraStage.Sapling => SaplingToIntactSeconds,
        _ => 0f,
    };

    /// <summary>
    /// Visual scale of a stage relative to the flora's full size. Also drives the blocker, so a stump
    /// stops being a wall you cannot walk past.
    /// </summary>
    public static float ScaleFor(FloraStage stage) => stage switch
    {
        FloraStage.Intact or FloraStage.Scarred => 1f,
        FloraStage.Broken => 0.18f,
        FloraStage.Sprout => 0.22f,
        FloraStage.Sapling => 0.55f,
        _ => 1f,
    };

    /// <summary>Whether a stage still stops an actor walking through it.</summary>
    public static bool BlocksMovement(FloraStage stage) =>
        stage is FloraStage.Intact or FloraStage.Scarred or FloraStage.Sapling;
}
