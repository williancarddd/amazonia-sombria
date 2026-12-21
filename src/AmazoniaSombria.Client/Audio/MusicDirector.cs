using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// Sole owner of music playback (V44, §8.24): plays the cue the scenes ask for (<see cref="Scenes.SceneStack.MusicCue"/>)
/// and crossfades to the next one when it changes. A cue whose file is missing or cannot be decoded plays silence and
/// is logged once; the game never fails for lack of music.
/// </summary>
public sealed class MusicDirector : IDisposable
{
    /// <summary>Seconds a cue takes to fade in, and the previous one to fade out.</summary>
    public const float CrossfadeSeconds = 2.5f;

    private readonly Func<string, IMusicVoice?> _open;
    private readonly Func<float> _busGain;
    private readonly List<(IMusicVoice Voice, float Fade)> _fadingOut = new();

    private string? _cue;
    private IMusicVoice? _current;
    private float _currentFade;

    /// <param name="open">Opens the voice of a music asset id, or null when it cannot play (missing file, no audio).</param>
    /// <param name="busGain">Master × music bus volume, read every frame so Configurações apply at once.</param>
    public MusicDirector(Func<string, IMusicVoice?> open, Func<float> busGain)
    {
        _open = open ?? throw new ArgumentNullException(nameof(open));
        _busGain = busGain ?? throw new ArgumentNullException(nameof(busGain));
    }

    /// <summary>The cue now playing or fading in (null: silence).</summary>
    public string? CurrentCue => _cue;

    public int FadingOutCount => _fadingOut.Count;

    public void Update(float realDt, string? requestedCue)
    {
        if (!string.Equals(requestedCue, _cue, StringComparison.Ordinal))
        {
            if (_current is not null)
                _fadingOut.Add((_current, _currentFade));
            _cue = requestedCue;
            _current = requestedCue is null ? null : _open(requestedCue);
            _currentFade = 0f;
        }

        float step = realDt / CrossfadeSeconds;
        float bus = _busGain();
        if (_current is not null)
        {
            _currentFade = MathF.Min(1f, _currentFade + step);
            _current.Gain = bus * _currentFade;
            _current.Update();
        }

        for (int i = _fadingOut.Count - 1; i >= 0; i--)
        {
            var (voice, fade) = _fadingOut[i];
            fade -= step;
            if (fade <= 0f)
            {
                voice.Dispose();
                _fadingOut.RemoveAt(i);
                continue;
            }
            voice.Gain = bus * fade;
            voice.Update();
            _fadingOut[i] = (voice, fade);
        }
    }

    public void Dispose()
    {
        _current?.Dispose();
        _current = null;
        foreach (var (voice, _) in _fadingOut)
            voice.Dispose();
        _fadingOut.Clear();
        _cue = null;
    }

    /// <summary>
    /// The production opener: resolves the asset id to its file and streams it with <see cref="OggMusicVoice"/>. A
    /// missing or broken file is logged once per cue and plays nothing.
    /// </summary>
    public static Func<string, IMusicVoice?> FileOpener(Func<string, string> resolvePath, ILog log)
    {
        var reported = new HashSet<string>(StringComparer.Ordinal);
        return cue =>
        {
            try
            {
                string path = resolvePath(cue);
                if (File.Exists(path))
                {
                    var voice = new OggMusicVoice(path);
                    log.Info("Music", $"Playing '{cue}'.");
                    return voice;
                }
                if (reported.Add(cue))
                    log.Info("Music", $"Music '{cue}' has no file yet ({path}); playing silence.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or KeyNotFoundException
                                           or Microsoft.Xna.Framework.Audio.NoAudioHardwareException
                                           or InvalidOperationException or ArgumentException)
            {
                if (reported.Add(cue))
                    log.Warn("Music", $"Music '{cue}' cannot play: {ex.Message}");
            }
            return null;
        };
    }
}
