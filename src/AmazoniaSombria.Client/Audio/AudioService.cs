using System.Text.RegularExpressions;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// Audio facade owning all SoundEffect playback, spatialization, voice stealing, and bus volumes.
/// Every positioned sound — one-shot or loop — goes through the same propagation model
/// (<see cref="SoundPropagation"/>), so distance, direction and occlusion behave identically everywhere.
/// Gracefully degrades to silence when no audio hardware is available.
/// </summary>
public sealed partial class AudioService : IDisposable
{
    private const int MaxSimultaneousVoices = 28;

    private readonly ILog _log;
    private readonly Dictionary<string, SoundCue> _cues = new();
    private readonly List<SoundEffect> _loaded = new();
    private readonly List<Voice> _voices = new(MaxSimultaneousVoices);
    private readonly List<LoopVoice> _loops = new();
    private readonly Dictionary<AudioBus, float> _busVolume = new()
    {
        [AudioBus.Sfx] = 1f,
        [AudioBus.Ui] = 1f,
        [AudioBus.Ambience] = 1f,
        [AudioBus.Music] = 1f,
    };
    private readonly Random _rng = new();

    private float _clock;
    private bool _paused;

    public bool Enabled { get; private set; }
    public float MasterVolume { get; set; } = 1f;
    public int ActiveVoiceCount => _voices.Count;
    public int ActiveLoopCount => _loops.Count;
    public int LoadedCueCount => _cues.Count;

    /// <summary>Where the ears are, as last set by the scene that owns the camera and the player.</summary>
    public ListenerFrame Listener { get; private set; } = ListenerFrame.Default;

    /// <summary>
    /// Static geometry between the ears and a source, set by the scene that owns the world.
    /// Null means open air: nothing muffles anything.
    /// </summary>
    public ISoundOcclusionProbe? OcclusionProbe { get; set; }

    private readonly record struct Voice(SoundEffectInstance Instance, SoundCue Cue);

    /// <param name="sfxDirectory">Where the effect cues are scanned (<see cref="Assets.ContentFiles.SfxDirectory"/>).</param>
    /// <param name="voicesDirectory">Where the voice cues are scanned (<see cref="Assets.ContentFiles.VoicesDirectory"/>).</param>
    /// <param name="ambienceDirectory">Where the ambience loops are scanned (<see cref="Assets.ContentFiles.AmbienceDirectory"/>).</param>
    public AudioService(string sfxDirectory, string voicesDirectory, string ambienceDirectory, ILog log)
    {
        _log = log;
        try
        {
            LoadCues(sfxDirectory, SoundCatalog.Sfx);
            LoadCues(voicesDirectory, SoundCatalog.Voices);
            LoadCues(ambienceDirectory, SoundCatalog.Ambience);
            Enabled = _cues.Count > 0;
            _log.Info("Audio", $"Loaded {_cues.Count} cues ({_loaded.Count} wav files).");
        }
        catch (NoAudioHardwareException)
        {
            _log.Warn("Audio", "No audio hardware detected; continuing silently.");
            Enabled = false;
        }
    }

    /// <summary>Master × music bus volume, for the streamed music outside the cue pool (<see cref="MusicDirector"/>).</summary>
    public float MusicGain => MasterVolume * _busVolume[AudioBus.Music];
    public void SetBusVolume(AudioBus bus, float volume) => _busVolume[bus] = MathHelper.Clamp(volume, 0f, 1f);

    /// <summary>
    /// Updates the listener for this frame. <paramref name="velocity"/> only feeds the Doppler term and is
    /// safe to leave at zero.
    /// </summary>
    public void SetListener(Vector3 position, Vector3 right, Vector3 velocity = default)
    {
        right.Y = 0f;
        Listener = new ListenerFrame(
            position,
            right.LengthSquared() > 1e-4f ? Vector3.Normalize(right) : Vector3.Right,
            velocity);
    }

    /// <summary>The catalog entry of a loaded cue, or false when the cue has no audio file shipped yet.</summary>
    public bool TryGetCueDefinition(string cueId, out CueDefinition definition)
    {
        if (_cues.TryGetValue(cueId, out var cue))
        {
            definition = cue.Definition;
            return true;
        }

        definition = null!;
        return false;
    }

    /// <summary>Blocked fraction of the path from the ears to <paramref name="source"/>, in [0,1].</summary>
    public float SampleOcclusion(Vector3 listener, Vector3 source) =>
        OcclusionProbe?.Sample(listener, source) ?? 0f;

    public bool Paused
    {
        get => _paused;
        set
        {
            if (_paused == value) return;
            _paused = value;
            foreach (var v in _voices)
            {
                if (v.Cue.Definition.Bus == AudioBus.Ui) continue;
                if (value) v.Instance.Pause(); else v.Instance.Resume();
            }
            foreach (var l in _loops) l.SetPaused(value);
        }
    }

    /// <summary>
    /// Plays a one-shot cue. With a <paramref name="position"/> the cue is run through the propagation
    /// model; <paramref name="sourceVelocity"/> only matters for cues whose definition enables Doppler.
    /// </summary>
    public bool Play(string cueId, Vector3? position = null, float volume = 1f, float pitch = 0f, Vector3 sourceVelocity = default)
    {
        if (!Enabled || !_cues.TryGetValue(cueId, out var cue)) return false;
        var def = cue.Definition;
        if (_paused && def.Bus != AudioBus.Ui) return false;

        if (_clock - cue.LastPlayTime < def.Cooldown) return false;
        var field = new SoundField(1f, 0f, 0f, 0f);
        if (def.Spatial && position is { } pos)
        {
            // Cheap rejection first: out of range costs no occlusion query.
            if (Vector3.DistanceSquared(Listener.Position, pos) >= def.MaxDistance * def.MaxDistance)
                return false;

            field = SoundPropagation.Compute(Listener, new SoundEmission(
                pos,
                def.MinDistance,
                def.MaxDistance,
                def.Rolloff,
                def.AirAbsorptionDbPerMeter,
                Occlusion: def.OcclusionStrength > 0f ? SampleOcclusion(Listener.Position, pos) : 0f,
                def.OcclusionStrength,
                def.DopplerScale,
                sourceVelocity));

            if (!field.Audible) return false;
        }

        float vol = def.Volume * volume * field.Gain * BusGain(def.Bus)
                    * (1f + Jitter(def.VolumeJitter));
        if (vol <= 0.001f) return false;

        if (cue.ActiveVoices >= def.MaxVoices && !StealOldestVoice(cue)) return false;
        if (_voices.Count >= MaxSimultaneousVoices && !StealOldestVoice(null)) return false;

        var instance = cue.PickVariation(_rng).CreateInstance();
        instance.Volume = MathHelper.Clamp(vol, 0f, 1f);
        instance.Pitch = MathHelper.Clamp(pitch + field.PitchOctaves + Jitter(def.PitchJitter), -1f, 1f);
        instance.Pan = field.Pan;
        instance.Play();

        _voices.Add(new Voice(instance, cue));
        cue.ActiveVoices++;
        cue.LastPlayTime = _clock;
        return true;
    }

    public LoopVoice? CreateLoop(string cueId, float fadeSeconds = 1.5f)
    {
        if (!Enabled || !_cues.TryGetValue(cueId, out var cue)) return null;
        var loop = new LoopVoice(cue.PickVariation(_rng).CreateInstance(), cue.Definition, fadeSeconds);
        _loops.Add(loop);
        return loop;
    }

    /// <summary>Stops and disposes a loop created by <see cref="CreateLoop"/> (scene-owned ambience on scene exit).</summary>
    public void ReleaseLoop(LoopVoice loop)
    {
        if (_loops.Remove(loop))
            loop.Dispose();
    }

    public void Update(float dt)
    {
        if (!Enabled) return;
        _clock += dt;

        for (int i = _voices.Count - 1; i >= 0; i--)
        {
            if (_voices[i].Instance.State == SoundState.Stopped)
                Release(i);
        }

        if (_paused) return;
        foreach (var loop in _loops)
            loop.Update(dt, BusGain(loop.Definition.Bus));
    }

    public void StopAll()
    {
        for (int i = _voices.Count - 1; i >= 0; i--)
        {
            _voices[i].Instance.Stop();
            Release(i);
        }
        foreach (var l in _loops) l.Silence();
    }

    public void Dispose()
    {
        StopAll();
        foreach (var l in _loops) l.Dispose();
        _loops.Clear();
        foreach (var s in _loaded) s.Dispose();
        _loaded.Clear();
        _cues.Clear();
        Enabled = false;
    }

    private float BusGain(AudioBus bus) => MasterVolume * _busVolume[bus];

    private float Jitter(float amount) => amount <= 0f ? 0f : ((float)_rng.NextDouble() * 2f - 1f) * amount;

    private bool StealOldestVoice(SoundCue? sameCue)
    {
        for (int i = 0; i < _voices.Count; i++)
        {
            if (sameCue is not null && _voices[i].Cue != sameCue) continue;
            _voices[i].Instance.Stop();
            Release(i);
            return true;
        }
        return false;
    }

    private void Release(int index)
    {
        var v = _voices[index];
        v.Cue.ActiveVoices = Math.Max(0, v.Cue.ActiveVoices - 1);
        v.Instance.Dispose();
        _voices.RemoveAt(index);
    }

    private void LoadCues(string dir, IEnumerable<CueDefinition> definitions)
    {
        if (!Directory.Exists(dir))
        {
            _log.Warn("Audio", $"Audio directory not found: {dir}");
            return;
        }

        var files = Directory.GetFiles(dir, "*.wav", SearchOption.AllDirectories);
        var cache = new Dictionary<string, SoundEffect>(StringComparer.OrdinalIgnoreCase);

        foreach (var def in definitions)
        {
            var matches = files
                .Where(f => MatchesPrefix(Path.GetFileNameWithoutExtension(f), def.FilePrefix))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToArray();

            if (matches.Length == 0)
            {
                _log.Warn("Audio", $"No WAV files found for cue '{def.Id}' (prefix '{def.FilePrefix}').");
                continue;
            }

            var effects = matches.Select(f => LoadEffect(f, def.Spatial, cache)).ToArray();

            _cues[def.Id] = new SoundCue(def, effects);
        }
    }

    /// <summary>
    /// Loads one wav, keeping a single copy per (file, channel layout). Spatial cues are downmixed to mono
    /// because OpenAL ignores panning and source position on multi-channel buffers — a stereo cue would
    /// change volume with distance but never move between the ears.
    /// </summary>
    private SoundEffect LoadEffect(string file, bool spatial, Dictionary<string, SoundEffect> cache)
    {
        string key = spatial ? file + "|mono" : file;
        if (cache.TryGetValue(key, out var cached))
            return cached;

        SoundEffect? effect = null;
        if (spatial)
        {
            effect = PcmWaveFile.TryLoadMono(file);
            if (effect is null)
                _log.Warn("Audio", $"'{Path.GetFileName(file)}' is not 16-bit PCM; spatial panning will be ignored.");
        }

        effect ??= SoundEffect.FromFile(file);
        cache[key] = effect;
        _loaded.Add(effect);
        return effect;
    }

    private static bool MatchesPrefix(string fileName, string prefix) =>
        fileName.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
        (fileName.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase) &&
         VariationSuffix().IsMatch(fileName.AsSpan(prefix.Length + 1)));

    [GeneratedRegex(@"^\d+$")]
    private static partial Regex VariationSuffix();
}
