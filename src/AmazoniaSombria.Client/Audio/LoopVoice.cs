using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// State-driven looping voice with exponential smoothing fade and automatic pause when silent.
/// Volume and pan are both smoothed: a positional emitter moves its stereo image every frame, and
/// stepping the pan straight to its new value zippers on headphones.
/// </summary>
public sealed class LoopVoice : IDisposable
{
    private readonly SoundEffectInstance _instance;
    private readonly float _fadeRate;
    private float _current;
    private float _currentPan;

    public CueDefinition Definition { get; }
    public float Target { get; set; }
    public float Pitch { get; set; }

    /// <summary>Stereo placement target, in [-1,1]. Only has an effect on mono cues (spatial ones).</summary>
    public float Pan { get; set; }

    internal LoopVoice(SoundEffectInstance instance, CueDefinition definition, float fadeSeconds)
    {
        _instance = instance;
        _instance.IsLooped = true;
        _instance.Volume = 0f;
        Definition = definition;
        _fadeRate = 1f / MathF.Max(0.01f, fadeSeconds);
    }

    internal void Update(float dt, float busGain)
    {
        float target = MathHelper.Clamp(Target, 0f, 1f);
        float blend = 1f - MathF.Exp(-_fadeRate * 2.5f * dt);
        _current += (target - _current) * blend;

        // Pan follows roughly three times faster than the volume fade: it must track the player walking
        // past a source without the audible stepping of a per-frame jump.
        float panBlend = 1f - MathF.Exp(-_fadeRate * 7.5f * dt);
        _currentPan += (MathHelper.Clamp(Pan, -1f, 1f) - _currentPan) * panBlend;

        float volume = MathHelper.Clamp(_current * Definition.Volume * busGain, 0f, 1f);
        if (volume <= 0.002f)
        {
            if (_instance.State == SoundState.Playing)
                _instance.Pause();
            return;
        }

        _instance.Volume = volume;
        _instance.Pitch = MathHelper.Clamp(Pitch, -1f, 1f);
        _instance.Pan = _currentPan;
        if (_instance.State == SoundState.Paused) _instance.Resume();
        else if (_instance.State == SoundState.Stopped) _instance.Play();
    }

    internal void SetPaused(bool paused)
    {
        if (paused && _instance.State == SoundState.Playing)
            _instance.Pause();
    }

    internal void Silence()
    {
        Target = 0f;
        _current = 0f;
        _currentPan = 0f;
        if (_instance.State == SoundState.Playing)
            _instance.Pause();
    }

    public void Dispose()
    {
        _instance.Stop();
        _instance.Dispose();
    }
}
