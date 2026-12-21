using AmazoniaSombria.Core.Spatial;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// Answers "how much of the path from the ears to this sound is blocked?", in [0,1].
/// Injected into <see cref="AudioService"/> by whoever owns the world geometry of the current scene.
/// </summary>
public interface ISoundOcclusionProbe
{
    float Sample(Vector3 listenerPosition, Vector3 sourcePosition);
}

/// <summary>
/// Occlusion measured against the scene's static blockers (trunks, rocks, structures) through
/// <see cref="GridRaycaster"/>. The listener end of the segment is lifted to ear height so the blocker
/// boxes sitting on the ground do not muffle everything around them.
///
/// Thickness, not hit count: the metres of solid matter on the path go through a Beer–Lambert law,
/// occlusion = 1 − e^(−L/λ). One trunk (λ ≈ 1.5 m) muffles noticeably, a rock wall nearly seals.
/// </summary>
public sealed class StaticGeometryOcclusionProbe : ISoundOcclusionProbe
{
    /// <summary>Thickness of solid matter that halves the sound roughly twice over. Tuned for trunks and boulders.</summary>
    public const float AbsorptionLengthMeters = 1.5f;

    private readonly ISpatialQuery _spatial;
    private readonly float _earHeightMeters;

    public StaticGeometryOcclusionProbe(ISpatialQuery spatial, float earHeightMeters = 1.5f)
    {
        _spatial = spatial;
        _earHeightMeters = earHeightMeters;
    }

    public float Sample(Vector3 listenerPosition, Vector3 sourcePosition)
    {
        float blockedMeters = GridRaycaster.BlockedLength(
            _spatial,
            listenerPosition + Vector3.Up * _earHeightMeters,
            sourcePosition);

        if (blockedMeters <= 0f)
            return 0f;

        return 1f - MathF.Exp(-blockedMeters / AbsorptionLengthMeters);
    }
}
