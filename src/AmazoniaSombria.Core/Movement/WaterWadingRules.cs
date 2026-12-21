using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Movement;

/// <summary>
/// Deep-water barrier rule (GDD_ESQUELETO Bloco 1 "Água"): shallow water is traversed at full speed, while water at
/// least <see cref="MaxWadeDepthMeters"/> deep blocks like a wall, so deep rivers are crossed only by bridges or passages.
/// Numbers come from balance_constants.
/// </summary>
public sealed record WaterWadingRules(float MaxWadeDepthMeters)
{
    public const string MaxDepthKey = "water_wade_max_depth_m";

    public bool Blocks(float depthMeters) => depthMeters >= MaxWadeDepthMeters;

    /// <summary>The rules from the content database, or null when the constant is missing.</summary>
    public static WaterWadingRules? FromBalance(IReadOnlyDictionary<string, BalanceConstantDefinition> constants) =>
        constants.TryGetValue(MaxDepthKey, out var depth)
            ? new WaterWadingRules(depth.Value)
            : null;
}
