using System.Buffers.Binary;
using Microsoft.Xna.Framework.Audio;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// Minimal 16-bit PCM RIFF/WAVE reader used to load spatial cues as a single channel.
/// Panning and 3D position only work on mono buffers (OpenAL ignores source position on multi-channel
/// buffers), so every spatial cue is downmixed here instead of shipping a second copy of the file.
/// </summary>
internal static class PcmWaveFile
{
    private const ushort FormatPcm = 1;

    /// <summary>
    /// Loads <paramref name="path"/> as a mono <see cref="SoundEffect"/>, averaging the channels when needed.
    /// Returns null when the file is not 16-bit PCM, so the caller can fall back to the stock loader.
    /// </summary>
    public static SoundEffect? TryLoadMono(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        if (file.Length < 44 ||
            !file.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !file.AsSpan(8, 4).SequenceEqual("WAVE"u8))
            return null;

        int channels = 0;
        int sampleRate = 0;
        int bitsPerSample = 0;
        int dataOffset = -1;
        int dataLength = 0;

        int cursor = 12;
        while (cursor + 8 <= file.Length)
        {
            var id = file.AsSpan(cursor, 4);
            int size = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(cursor + 4, 4));
            int body = cursor + 8;
            if (size < 0 || body + size > file.Length)
                break;

            if (id.SequenceEqual("fmt "u8) && size >= 16)
            {
                if (BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(body, 2)) != FormatPcm)
                    return null;
                channels = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(body + 2, 2));
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(body + 4, 4));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(body + 14, 2));
            }
            else if (id.SequenceEqual("data"u8))
            {
                dataOffset = body;
                dataLength = size;
            }

            cursor = body + size + (size & 1); // chunks are word aligned
        }

        if (bitsPerSample != 16 || channels < 1 || sampleRate <= 0 || dataOffset < 0 || dataLength <= 0)
            return null;

        byte[] mono = channels == 1
            ? file.AsSpan(dataOffset, dataLength).ToArray()
            : Downmix(file.AsSpan(dataOffset, dataLength), channels);

        return new SoundEffect(mono, sampleRate, AudioChannels.Mono);
    }

    /// <summary>Averages all channels of each frame, which preserves loudness without ever clipping.</summary>
    private static byte[] Downmix(ReadOnlySpan<byte> pcm, int channels)
    {
        int frameBytes = channels * 2;
        int frames = pcm.Length / frameBytes;
        var mono = new byte[frames * 2];

        for (int frame = 0; frame < frames; frame++)
        {
            int sum = 0;
            int frameStart = frame * frameBytes;
            for (int channel = 0; channel < channels; channel++)
                sum += BinaryPrimitives.ReadInt16LittleEndian(pcm.Slice(frameStart + channel * 2, 2));

            short sample = (short)Math.Clamp(sum / channels, short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(mono.AsSpan(frame * 2, 2), sample);
        }

        return mono;
    }
}
