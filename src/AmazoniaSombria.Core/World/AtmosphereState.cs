using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Local modulation of the day/night lighting (§8.20.11): multipliers applied by <see cref="TimeOfDay"/> on top of
/// its own cycle, so a biome tints and thickens the fog without owning dawn and dusk. <see cref="Neutral"/> leaves the
/// cycle exactly as it is.
/// </summary>
public readonly record struct AtmosphereState(Vector3 FogTint, Vector3 SunTint, Vector3 AmbientTint, float FogDistanceMult)
{
    public static AtmosphereState Neutral { get; } = new(Vector3.One, Vector3.One, Vector3.One, 1f);

    public static AtmosphereState Lerp(AtmosphereState a, AtmosphereState b, float t) => new(
        Vector3.Lerp(a.FogTint, b.FogTint, t),
        Vector3.Lerp(a.SunTint, b.SunTint, t),
        Vector3.Lerp(a.AmbientTint, b.AmbientTint, t),
        MathHelper.Lerp(a.FogDistanceMult, b.FogDistanceMult, t));
}
