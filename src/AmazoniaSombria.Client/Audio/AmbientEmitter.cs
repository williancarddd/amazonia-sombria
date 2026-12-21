using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// A looping ambience source that lives at a place in the world: a flock roosting in a canopy, a stretch
/// of river bank, a cricket patch in the undergrowth. Volume and stereo image come from
/// <see cref="SoundPropagation"/>, so walking away from it fades it out exactly like any other world sound.
/// </summary>
public sealed class AmbientEmitter
{
    private readonly float? _minOverride;
    private readonly float? _maxOverride;
    private CueDefinition _definition = null!;
    private LoopVoice? _voice;
    private float _occlusion;
    private float _occlusionAge = float.MaxValue; // forces a sample on the first evaluated frame
    private float _silentFor;

    /// <param name="minDistanceMeters">Overrides the cue's own radius; null keeps the catalog value.</param>
    /// <param name="maxDistanceMeters">Overrides the cue's own radius; null keeps the catalog value.</param>
    public AmbientEmitter(
        string cueId,
        Vector3 position,
        LoopRule? schedule = null,
        float gain = 1f,
        float? minDistanceMeters = null,
        float? maxDistanceMeters = null,
        float fadeSeconds = 2.5f)
    {
        CueId = cueId;
        Position = position;
        Schedule = schedule ?? Schedules.AlwaysAudible;
        Gain = gain;
        _minOverride = minDistanceMeters;
        _maxOverride = maxDistanceMeters;
        FadeSeconds = fadeSeconds;
    }

    public string CueId { get; }

    /// <summary>Where the sound comes from. Settable so an emitter can follow a flock, a boat or a boss.</summary>
    public Vector3 Position { get; set; }

    /// <summary>Metres within which the emitter plays at full gain.</summary>
    public float MinDistance { get; private set; }

    /// <summary>Metres at which the emitter becomes inaudible and gives its voice back.</summary>
    public float MaxDistance { get; private set; }

    /// <summary>Time-of-day weight (day/night, ducking), evaluated against the same snapshot as <see cref="LoopMixer"/>.</summary>
    public LoopRule Schedule { get; }

    /// <summary>Per-emitter trim, on top of the cue volume.</summary>
    public float Gain { get; set; }

    public float FadeSeconds { get; }

    /// <summary>Gain the listener received last frame — also the ranking key when voices are scarce.</summary>
    public float CurrentGain { get; private set; }

    /// <summary>Stereo placement computed last frame, in [-1,1].</summary>
    public float CurrentPan { get; private set; }

    public bool HasVoice => _voice is not null;

    /// <summary>
    /// Binds the emitter to its catalog entry: rolloff, air absorption and occlusion weight are the cue's,
    /// and the radii fall back to the cue's unless this emitter overrode them.
    /// </summary>
    internal void Bind(CueDefinition definition)
    {
        _definition = definition;
        MinDistance = _minOverride ?? definition.MinDistance;
        MaxDistance = _maxOverride ?? definition.MaxDistance;
    }

    /// <summary>Recomputes gain, pan and occlusion for this frame. Does not touch the hardware voice.</summary>
    internal void Evaluate(AudioService audio, in ListenerFrame listener, in AudioSnapshot snapshot, float dt)
    {
        float schedule = MathHelper.Clamp(Schedule(in snapshot), 0f, 1f) * MathHelper.Clamp(Gain, 0f, 1f);
        if (schedule <= 0.001f)
        {
            CurrentGain = 0f;
            return;
        }

        // Out of range: no geometry query, no propagation, no voice.
        if (Vector3.DistanceSquared(listener.Position, Position) >= MaxDistance * MaxDistance)
        {
            CurrentGain = 0f;
            return;
        }

        // Occlusion is a geometry query: refreshed a few times per second, not every frame.
        _occlusionAge += dt;
        if (_occlusionAge >= OcclusionRefreshSeconds && _definition.OcclusionStrength > 0f)
        {
            _occlusionAge = 0f;
            _occlusion = audio.SampleOcclusion(listener.Position, Position);
        }

        var field = SoundPropagation.Compute(in listener, new SoundEmission(
            Position,
            MinDistance,
            MaxDistance,
            _definition.Rolloff,
            _definition.AirAbsorptionDbPerMeter,
            _occlusion,
            _definition.OcclusionStrength));

        CurrentGain = field.Gain * schedule;
        CurrentPan = field.Pan;
    }

    /// <summary>Drives the hardware voice, creating it on demand and releasing it after a long silence.</summary>
    internal void Apply(AudioService audio, bool voiceAllowed, float dt)
    {
        if (CurrentGain > 0f && voiceAllowed)
        {
            _silentFor = 0f;
            _voice ??= audio.CreateLoop(CueId, FadeSeconds);
            if (_voice is not null)
            {
                _voice.Target = CurrentGain;
                _voice.Pan = CurrentPan;
            }
            return;
        }

        if (_voice is null)
            return;

        _voice.Target = 0f;
        _silentFor += dt;
        if (_silentFor >= ReleaseAfterSilentSeconds)
            Release(audio);
    }

    internal void Release(AudioService audio)
    {
        if (_voice is null)
            return;

        audio.ReleaseLoop(_voice);
        _voice = null;
        _silentFor = 0f;
        CurrentGain = 0f;
    }

    private const float OcclusionRefreshSeconds = 0.25f;
    private const float ReleaseAfterSilentSeconds = 3f;
}
