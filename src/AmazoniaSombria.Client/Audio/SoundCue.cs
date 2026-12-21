using Microsoft.Xna.Framework.Audio;

namespace AmazoniaSombria.Client.Audio;

public enum AudioBus
{
    Sfx,
    Ui,
    Ambience,
    /// <summary>Region music streamed by <see cref="MusicDirector"/> (OGG, V44).</summary>
    Music,
}

/// <summary>
/// One cue of the catalog. The propagation fields (<see cref="Rolloff"/> onward) are the per-cue
/// parameters of the shared physics in <see cref="SoundPropagation"/>; they only matter when
/// <see cref="Spatial"/> is true.
/// </summary>
/// <param name="MinDistance">Metres within which the cue plays at full volume.</param>
/// <param name="MaxDistance">Metres at which the cue is inaudible and costs nothing.</param>
/// <param name="Rolloff">How the amplitude falls between those two radii.</param>
/// <param name="AirAbsorptionDbPerMeter">High-frequency loss of the air, as plain attenuation per metre.</param>
/// <param name="OcclusionStrength">How much a fully blocked path muffles the cue, in [0,1].</param>
/// <param name="DopplerScale">0 disables Doppler (the default; ambience must not wobble in pitch).</param>
public sealed record CueDefinition(
    string Id,
    string FilePrefix,
    AudioBus Bus = AudioBus.Sfx,
    float Volume = 1f,
    float PitchJitter = 0.06f,
    float VolumeJitter = 0.08f,
    float Cooldown = 0.03f,
    int MaxVoices = 4,
    bool Spatial = true,
    float MinDistance = 3f,
    float MaxDistance = 40f,
    DistanceRolloff Rolloff = DistanceRolloff.InverseDistance,
    float AirAbsorptionDbPerMeter = SoundPropagation.DefaultAirAbsorptionDbPerMeter,
    float OcclusionStrength = SoundPropagation.DefaultOcclusionStrength,
    float DopplerScale = 0f);

public sealed class SoundCue
{
    private readonly SoundEffect[] _variations;
    private int _lastIndex = -1;

    public CueDefinition Definition { get; }
    public float LastPlayTime { get; set; } = float.NegativeInfinity;
    public int ActiveVoices { get; set; }

    public SoundCue(CueDefinition definition, SoundEffect[] variations)
    {
        if (variations.Length == 0)
            throw new ArgumentException($"Cue '{definition.Id}' has no audio files.", nameof(variations));
        Definition = definition;
        _variations = variations;
    }

    public SoundEffect PickVariation(Random rng)
    {
        if (_variations.Length == 1) return _variations[0];
        int i = rng.Next(_variations.Length - 1);
        if (i >= _lastIndex) i++;
        _lastIndex = i;
        return _variations[i];
    }
}
