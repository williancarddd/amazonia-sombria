using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Audio;

/// <param name="Beds">Bed weights of the atmosphere around the player (§8.20.11); null = the classic forest bed.</param>
public readonly record struct AudioSnapshot(
    float NightFactor,
    float WaterProximity,
    float AltitudeFactor,
    float SilenceDuck,
    BedWeights? Beds = null)
{
    public BedWeights BedMix => Beds ?? BedWeights.Classic;
}

public delegate float LoopRule(in AudioSnapshot snapshot);

/// <summary>
/// Time-of-day weights shared by the global beds (<see cref="LoopMixer"/>) and the positional emitters
/// (<see cref="AmbientSoundField"/>), so a flock and the forest bed agree on when dawn is.
/// </summary>
public static class Schedules
{
    /// <summary>Night blend with a soft shoulder, 0 at day, 1 deep into the night.</summary>
    public static float Night(in AudioSnapshot s) =>
        MathHelper.SmoothStep(0f, 1f, MathHelper.Clamp((s.NightFactor - 0.25f) / 0.5f, 0f, 1f));

    /// <summary>Attenuation applied when the game asks for silence (cutscene, death, dialogue beat).</summary>
    public static float Duck(in AudioSnapshot s) => 1f - 0.75f * MathHelper.Clamp(s.SilenceDuck, 0f, 1f);

    public static readonly LoopRule AlwaysAudible = static (in AudioSnapshot s) => Duck(in s);
    public static readonly LoopRule Daylight = static (in AudioSnapshot s) => (1f - Night(in s)) * Duck(in s);
    public static readonly LoopRule Nightfall = static (in AudioSnapshot s) => Night(in s) * Duck(in s);
}

/// <summary>
/// State-driven layered ambient audio mixer with smooth crossfades. Owns only the beds that have no
/// direction — the ones that sound the same wherever the player stands. Anything with a place in the
/// world belongs to <see cref="AmbientSoundField"/>.
/// </summary>
public sealed class LoopMixer(AudioService audio) : IDisposable
{
    private readonly List<(LoopVoice Voice, LoopRule Rule)> _layers = new();

    public LoopMixer Add(string cueId, LoopRule rule, float fadeSeconds = 2f)
    {
        var voice = audio.CreateLoop(cueId, fadeSeconds);
        if (voice is not null)
            _layers.Add((voice, rule));
        return this;
    }

    public void Dispose()
    {
        foreach (var (voice, _) in _layers)
            audio.ReleaseLoop(voice);
        _layers.Clear();
    }

    public void Update(in AudioSnapshot snapshot)
    {
        for (int i = 0; i < _layers.Count; i++)
        {
            var (voice, rule) = _layers[i];
            voice.Target = rule(in snapshot);
        }
    }

    /// <summary>
    /// The non-directional bed of the Amazonian forest: leaf litter and insects everywhere, wind in the
    /// canopy, and a thin distant cricket blanket at night. Birds, the river bank and the dense cricket
    /// patches are positional (<see cref="AmbientSoundField.CreateForWorld"/>) and are not duplicated here.
    /// Which bed leads comes from the atmosphere around the player (<see cref="AudioSnapshot.Beds"/>, §8.20.11):
    /// open quarry and ash fields swap the forest's daytime bed for wind; the classic mix is forest by day,
    /// crickets by night, with a constant breath of wind.
    /// </summary>
    public static LoopMixer CreateAmazonForest(AudioService audio) => new LoopMixer(audio)
        .Add(Cues.AmbCrickets, static (in AudioSnapshot s) =>
            0.4f * Bed(in s, Cues.AmbCrickets), fadeSeconds: 4f)
        .Add(Cues.AmbJungleStorm, static (in AudioSnapshot s) =>
            Bed(in s, Cues.AmbJungleStorm), fadeSeconds: 4f)
        .Add(Cues.AmbCraterDrone, static (in AudioSnapshot s) =>
            Bed(in s, Cues.AmbCraterDrone), fadeSeconds: 4f)
        // AmbForestDay folds into the single AmbWind voice while amb.forest shares amb_wind.wav,
        // avoiding two identical wind loops phasing over each other.
        .Add(Cues.AmbWind, static (in AudioSnapshot s) =>
            MathHelper.Clamp((0.35f + 0.25f * s.NightFactor + 0.4f * s.AltitudeFactor) * Schedules.Duck(in s)
                + 0.45f * Bed(in s, Cues.AmbWind)
                + 0.25f * Bed(in s, Cues.AmbForestDay), 0f, 1f), fadeSeconds: 3f);

    /// <summary>Weight of one bed cue right now: its day weight while the sun is up, its night weight after dusk.</summary>
    private static float Bed(in AudioSnapshot s, string cueId) =>
        MathHelper.Clamp(
            s.BedMix.Day(cueId) * Schedules.Daylight(in s) + s.BedMix.Night(cueId) * Schedules.Nightfall(in s),
            0f, 1f);
}
