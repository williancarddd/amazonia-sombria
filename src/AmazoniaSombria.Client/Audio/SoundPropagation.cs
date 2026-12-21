using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Audio;

/// <summary>How the amplitude of a source falls with distance.</summary>
public enum DistanceRolloff
{
    /// <summary>Straight line from full gain at <c>MinDistance</c> to silence at <c>MaxDistance</c>. Stylized, predictable.</summary>
    Linear,

    /// <summary>Physical 1/r pressure law (default): halving the distance doubles the amplitude.</summary>
    InverseDistance,

    /// <summary>1/r² — energy law. Very tight sources (small crackles, drips) that die off fast.</summary>
    InverseSquare,
}

/// <summary>Where the ears are this frame: position, world-space right vector and velocity (for Doppler).</summary>
public readonly record struct ListenerFrame(Vector3 Position, Vector3 Right, Vector3 Velocity)
{
    public static readonly ListenerFrame Default = new(Vector3.Zero, Vector3.Right, Vector3.Zero);
}

/// <summary>A single sound in the world, as the propagation model sees it.</summary>
public readonly record struct SoundEmission(
    Vector3 Position,
    float MinDistance,
    float MaxDistance,
    DistanceRolloff Rolloff = DistanceRolloff.InverseDistance,
    float AirAbsorptionDbPerMeter = SoundPropagation.DefaultAirAbsorptionDbPerMeter,
    float Occlusion = 0f,
    float OcclusionStrength = SoundPropagation.DefaultOcclusionStrength,
    float DopplerScale = 0f,
    Vector3 Velocity = default);

/// <summary>What the listener actually receives from a <see cref="SoundEmission"/>.</summary>
public readonly record struct SoundField(float Gain, float Pan, float PitchOctaves, float Distance)
{
    public bool Audible => Gain > SoundPropagation.AudibleGainFloor;
}

/// <summary>
/// The propagation model shared by every positioned sound — one-shot SFX (<see cref="AudioService.Play"/>)
/// and looping ambience emitters (<see cref="AmbientSoundField"/>) — so a bird, a footstep and a river all
/// obey the same physics (§8.24.1). Pure math: no MonoGame audio objects, no state, no allocations.
///
/// gain(d) = spreading(d) · horizon(d) · airAbsorption(d) · occlusion
///   spreading    1/r pressure law (or linear / 1/r²), flat inside MinDistance so a source "at your feet" never clips;
///   horizon      smooth fade to exactly zero at MaxDistance, so a far source costs no voice;
///   air          high-frequency loss of humid forest air, approximated as dB per metre;
///   occlusion    fraction of the straight path blocked by static geometry (trunks, rocks, structures).
/// pan(d)   = (direction · listenerRight) · maxPan · nearField(d) · diffuse(d)
/// pitch(d) = log2 Doppler ratio, in octaves (MonoGame's pitch unit), scaled per cue.
/// </summary>
public static class SoundPropagation
{
    /// <summary>Speed of sound in warm humid air (m/s), used by the Doppler term.</summary>
    public const float SpeedOfSoundMps = 343f;

    /// <summary>Humid forest air swallows the high end; ~0.02 dB/m is audible over tens of metres without muffling close sources.</summary>
    public const float DefaultAirAbsorptionDbPerMeter = 0.02f;

    /// <summary>A fully blocked path keeps this much of its gain (trunks and rocks muffle, they do not mute).</summary>
    public const float DefaultOcclusionStrength = 0.7f;

    /// <summary>Below this gain a sound is not worth a hardware voice.</summary>
    public const float AudibleGainFloor = 0.008f;

    /// <summary>Hard stereo limit: never fully collapse a world sound into one ear.</summary>
    public const float MaxPan = 0.85f;

    /// <summary>Doppler is a flavour, not a siren: clamp the shift to a third of an octave.</summary>
    public const float MaxDopplerOctaves = 0.33f;

    public static SoundField Compute(in ListenerFrame listener, in SoundEmission emission)
    {
        var toSource = emission.Position - listener.Position;
        float distance = toSource.Length();

        float min = MathF.Max(0.1f, emission.MinDistance);
        float max = MathF.Max(min + 0.1f, emission.MaxDistance);

        float gain = Spreading(distance, min, max, emission.Rolloff)
                     * Horizon(distance, max)
                     * AirAbsorption(distance, emission.AirAbsorptionDbPerMeter)
                     * OcclusionGain(emission.Occlusion, emission.OcclusionStrength);
        gain = MathHelper.Clamp(gain, 0f, 1f);

        if (gain <= AudibleGainFloor)
            return new SoundField(0f, 0f, 0f, distance);

        return new SoundField(
            gain,
            Pan(in listener, toSource, distance, min, max),
            DopplerOctaves(in listener, in emission, toSource, distance),
            distance);
    }

    /// <summary>Geometric spreading of the wavefront, flat inside the reference radius <paramref name="min"/>.</summary>
    public static float Spreading(float distance, float min, float max, DistanceRolloff rolloff)
    {
        if (distance <= min)
            return 1f;
        if (distance >= max)
            return 0f;

        return rolloff switch
        {
            DistanceRolloff.Linear => 1f - (distance - min) / (max - min),
            DistanceRolloff.InverseSquare => (min / distance) * (min / distance),
            _ => min / distance,
        };
    }

    /// <summary>Where the audible horizon starts, as a share of MaxDistance.</summary>
    private const float HorizonStart = 0.8f;

    /// <summary>
    /// Audible horizon: the 1/r laws never reach zero, so the last fifth of the range is faded out.
    /// Guarantees gain(MaxDistance) = 0 — an emitter outside its range costs nothing.
    /// </summary>
    public static float Horizon(float distance, float max) =>
        1f - MathHelper.SmoothStep(0f, 1f,
            MathHelper.Clamp((distance - max * HorizonStart) / (max * (1f - HorizonStart)), 0f, 1f));

    /// <summary>Air absorption as a gain factor: 10^(−dB/20), with dB = dBPerMetre · distance.</summary>
    public static float AirAbsorption(float distance, float dbPerMeter)
    {
        if (dbPerMeter <= 0f)
            return 1f;
        return MathF.Pow(10f, -(dbPerMeter * distance) / 20f);
    }

    /// <summary>Muffling by static geometry: <paramref name="occlusion"/> is the blocked fraction of the path.</summary>
    public static float OcclusionGain(float occlusion, float strength) =>
        1f - MathHelper.Clamp(strength, 0f, 1f) * MathHelper.Clamp(occlusion, 0f, 1f);

    /// <summary>
    /// Stereo placement. Two physical corrections on the raw left/right projection:
    /// a source on top of the listener has no direction (near field), and a very distant source arrives
    /// diffuse, scattered by the canopy, so its image widens back toward the centre.
    /// </summary>
    public static float Pan(in ListenerFrame listener, Vector3 toSource, float distance, float min, float max)
    {
        var flat = new Vector3(toSource.X, 0f, toSource.Z);
        float flatLength = flat.Length();
        if (flatLength <= 1e-3f)
            return 0f;

        var right = listener.Right;
        right.Y = 0f;
        right = right.LengthSquared() > 1e-4f ? Vector3.Normalize(right) : Vector3.Right;

        float nearField = MathHelper.Clamp(flatLength / MathF.Max(1f, min * 0.6f), 0f, 1f);
        float farness = MathHelper.Clamp((distance - min) / MathF.Max(0.1f, max - min), 0f, 1f);
        float diffuse = MathHelper.Lerp(1f, 0.55f, farness);

        float projection = Vector3.Dot(flat / flatLength, right);
        return MathHelper.Clamp(projection * MaxPan * nearField * diffuse, -1f, 1f);
    }

    /// <summary>
    /// Doppler shift in octaves (MonoGame's <c>Pitch</c> unit), OpenAL convention:
    /// f' = f · (c − v_listener·n) / (c − v_source·n), with n the unit vector source → listener.
    /// </summary>
    public static float DopplerOctaves(in ListenerFrame listener, in SoundEmission emission, Vector3 toSource, float distance)
    {
        if (emission.DopplerScale <= 0f || distance <= 0.05f)
            return 0f;

        var sourceToListener = -toSource / distance;
        float listenerAlong = Vector3.Dot(listener.Velocity, sourceToListener);
        float sourceAlong = Vector3.Dot(emission.Velocity, sourceToListener);

        // Keep both ends well below Mach 1 so the ratio stays finite and musical.
        const float limit = SpeedOfSoundMps * 0.5f;
        listenerAlong = MathHelper.Clamp(listenerAlong, -limit, limit);
        sourceAlong = MathHelper.Clamp(sourceAlong, -limit, limit);

        float ratio = (SpeedOfSoundMps - listenerAlong) / (SpeedOfSoundMps - sourceAlong);
        float octaves = MathF.Log2(MathF.Max(0.01f, ratio)) * emission.DopplerScale;
        return MathHelper.Clamp(octaves, -MaxDopplerOctaves, MaxDopplerOctaves);
    }
}
