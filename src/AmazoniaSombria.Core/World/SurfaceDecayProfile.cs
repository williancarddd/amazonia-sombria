using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// How fast each <see cref="SurfaceChannel"/> fades, in normalised units per second
/// (1.0 means a full channel empties in one second). Decay is linear, not exponential, so the
/// whole active cell set can be stepped in lockstep by a single subtraction per channel.
/// </summary>
/// <remarks>
/// Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded,
/// following the same pattern as <c>KinematicController.DefaultMoveSpeedMps</c>.
/// </remarks>
public sealed record SurfaceDecayProfile(
    float WetnessPerSecond,
    float MudLoadPerSecond,
    float TramplePerSecond,
    float ScarPerSecond)
{
    /// <summary>Full wetness dries in about 83 s: the forest floor stays damp for a long while.</summary>
    public const float DefaultWetnessPerSecond = 0.012f;

    /// <summary>A full mud track weathers away in about 4 min, outlasting the wetness that created it.</summary>
    public const float DefaultMudLoadPerSecond = 0.004f;

    /// <summary>Flattened ground cover springs back in about 6.5 min.</summary>
    public const float DefaultTramplePerSecond = 0.0025f;

    /// <summary>Zero: burns and dug ground persist for the whole session.</summary>
    public const float DefaultScarPerSecond = 0f;

    /// <summary>Fallback profile used when no content database is available.</summary>
    public static SurfaceDecayProfile Default { get; } = new(
        DefaultWetnessPerSecond,
        DefaultMudLoadPerSecond,
        DefaultTramplePerSecond,
        DefaultScarPerSecond);

    /// <summary>Reads the authoritative rates from <c>balance_constants</c>.</summary>
    public static SurfaceDecayProfile FromBalance(GameDataSet data) => new(
        data.GetConstant("surface_wetness_decay_per_s"),
        data.GetConstant("surface_mud_decay_per_s"),
        data.GetConstant("surface_trample_decay_per_s"),
        data.GetConstant("surface_scar_decay_per_s"));

    /// <summary>Decay rate of a single channel, in normalised units per second.</summary>
    public float PerSecond(SurfaceChannel channel) => channel switch
    {
        SurfaceChannel.Wetness => WetnessPerSecond,
        SurfaceChannel.MudLoad => MudLoadPerSecond,
        SurfaceChannel.Trample => TramplePerSecond,
        SurfaceChannel.Scar => ScarPerSecond,
        _ => 0f,
    };
}
