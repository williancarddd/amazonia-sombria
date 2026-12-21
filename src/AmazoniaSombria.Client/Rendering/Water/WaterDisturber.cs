namespace AmazoniaSombria.Client.Rendering.Water;

/// <summary>
/// Single interactive impulse submitted to the GPU water simulation (character wading, dodge burst,
/// enemy movement, splash impact or raindrop).
/// </summary>
public readonly record struct WaterDisturber(
    float WorldX,
    float WorldZ,
    float VelX,
    float VelZ,
    float RadiusMeters,
    float WaveStrength,
    float FoamStrength,
    float SedimentStrength,
    float AccentStrength = 0f);
