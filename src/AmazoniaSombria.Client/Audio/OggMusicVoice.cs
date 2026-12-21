using Microsoft.Xna.Framework.Audio;
using NVorbis;

namespace AmazoniaSombria.Client.Audio;

/// <summary>One looping music track: plays at a gain the <see cref="MusicDirector"/> sets each frame.</summary>
public interface IMusicVoice : IDisposable
{
    /// <summary>Linear gain, 0..1 (bus × crossfade).</summary>
    float Gain { get; set; }

    /// <summary>Keeps the stream fed; called once per frame on the main thread.</summary>
    void Update();
}

/// <summary>
/// Streams an OGG Vorbis file (NVorbis, MIT) into a <see cref="DynamicSoundEffectInstance"/>, looping at the end of
/// the file (V44). Decoding is pulled on the main thread in small blocks, so no audio thread touches game state and
/// a 3-minute track never sits in memory as PCM.
/// </summary>
public sealed class OggMusicVoice : IMusicVoice
{
    private const int FramesPerBlock = 4096; // ~93 ms at 44.1 kHz
    private const int QueuedBlocks = 3;

    private readonly VorbisReader _reader;
    private readonly DynamicSoundEffectInstance _instance;
    private readonly float[] _samples;
    private readonly byte[] _pcm;
    private bool _disposed;

    public OggMusicVoice(string path)
    {
        _reader = new VorbisReader(path);
        try
        {
            if (_reader.Channels is not (1 or 2))
                throw new InvalidDataException($"Music '{path}' has {_reader.Channels} channels; only mono or stereo play.");
            _instance = new DynamicSoundEffectInstance(_reader.SampleRate,
                _reader.Channels == 1 ? AudioChannels.Mono : AudioChannels.Stereo);
        }
        catch
        {
            _reader.Dispose();
            throw;
        }

        _samples = new float[FramesPerBlock * _reader.Channels];
        _pcm = new byte[_samples.Length * sizeof(short)];
        _instance.Volume = 0f;
        Update();
        _instance.Play();
    }

    public float Gain
    {
        get => _instance.Volume;
        set => _instance.Volume = Math.Clamp(value, 0f, 1f);
    }

    public void Update()
    {
        if (_disposed)
            return;
        while (_instance.PendingBufferCount < QueuedBlocks)
        {
            int count = FillBlock();
            if (count == 0)
                return; // an empty file: nothing to loop
            _instance.SubmitBuffer(_pcm, 0, count * sizeof(short));
        }
    }

    /// <summary>Decodes one block of interleaved samples into <see cref="_pcm"/>, rewinding at the end of the file.</summary>
    private int FillBlock()
    {
        int read = _reader.ReadSamples(_samples, 0, _samples.Length);
        if (read < _samples.Length)
        {
            _reader.SamplePosition = 0;
            if (read == 0)
                read = _reader.ReadSamples(_samples, 0, _samples.Length);
        }

        // Whole frames only, so a block never splits a stereo pair.
        read -= read % _reader.Channels;
        for (int i = 0; i < read; i++)
        {
            short value = (short)(Math.Clamp(_samples[i], -1f, 1f) * short.MaxValue);
            _pcm[i * 2] = (byte)value;
            _pcm[i * 2 + 1] = (byte)(value >> 8);
        }
        return read;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _instance.Stop();
        _instance.Dispose();
        _reader.Dispose();
    }
}
