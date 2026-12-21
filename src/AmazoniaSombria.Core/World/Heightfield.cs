using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Global terrain heights sampled every <see cref="ResolutionMeters"/> from the world origin (§8.20.7).
/// Heights between samples are bilinear; normals use central differences.
/// </summary>
public sealed class Heightfield
{
    private readonly float[] _heights;

    public Heightfield(int widthSamples, int depthSamples, float resolutionMeters, float[] heights)
    {
        if (widthSamples < 2 || depthSamples < 2)
            throw new ArgumentOutOfRangeException(nameof(widthSamples), "A heightfield needs at least 2 x 2 samples.");
        if (heights.Length != widthSamples * depthSamples)
            throw new ArgumentException($"Expected {widthSamples * depthSamples} samples, got {heights.Length}.", nameof(heights));
        WidthSamples = widthSamples;
        DepthSamples = depthSamples;
        ResolutionMeters = resolutionMeters;
        _heights = heights;
    }

    public int WidthSamples { get; }
    public int DepthSamples { get; }
    public float ResolutionMeters { get; }
    public float WidthMeters => (WidthSamples - 1) * ResolutionMeters;
    public float DepthMeters => (DepthSamples - 1) * ResolutionMeters;

    public float SampleAt(int ix, int iz) =>
        _heights[Math.Clamp(iz, 0, DepthSamples - 1) * WidthSamples + Math.Clamp(ix, 0, WidthSamples - 1)];

    public float GetHeight(float x, float z)
    {
        float u = Math.Clamp(x / ResolutionMeters, 0f, WidthSamples - 1.001f);
        float v = Math.Clamp(z / ResolutionMeters, 0f, DepthSamples - 1.001f);
        int ix = (int)u;
        int iz = (int)v;
        float fx = u - ix;
        float fz = v - iz;
        int k = iz * WidthSamples + ix;
        float top = _heights[k] + (_heights[k + 1] - _heights[k]) * fx;
        float bottom = _heights[k + WidthSamples] + (_heights[k + WidthSamples + 1] - _heights[k + WidthSamples]) * fx;
        return top + (bottom - top) * fz;
    }

    /// <summary>n = normalize(−∂H/∂x, 1, −∂H/∂z) by central differences (§8.20.7).</summary>
    public Vector3 GetNormal(float x, float z)
    {
        float e = ResolutionMeters;
        float dx = (GetHeight(x + e, z) - GetHeight(x - e, z)) / (2f * e);
        float dz = (GetHeight(x, z + e) - GetHeight(x, z - e)) / (2f * e);
        return Vector3.Normalize(new Vector3(-dx, 1f, -dz));
    }
}
