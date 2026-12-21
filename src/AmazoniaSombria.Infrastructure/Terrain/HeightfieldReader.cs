using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Infrastructure.Terrain;

/// <summary>Water surface the relief tool computed for one `Water` object (zone + Tiled object id).</summary>
public sealed record WaterSurfaceInfo(string ZoneId, int ObjectId, float SurfaceY, float DepthMeters);

/// <summary>The generated heightfield plus the water surfaces computed alongside it (§8.20.7).</summary>
public sealed record HeightfieldData(
    Heightfield Heights,
    IReadOnlyList<WaterSurfaceInfo> WaterBodies,
    IReadOnlyList<RiverLayout> Rivers);

/// <summary>
/// Reads Content/World/terrain_height.r16 + .json written by tools/build_heightmap.py: unsigned 16-bit little-endian
/// samples, row by row, y = height_offset_m + (v / 65535) · height_scale_m.
/// </summary>
public static class HeightfieldReader
{
    public static HeightfieldData Read(string r16Path, string metaPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
        var root = doc.RootElement;
        if (root.GetProperty("format").GetString() != "r16")
            throw new InvalidDataException($"{metaPath}: unsupported heightfield format.");

        int width = root.GetProperty("width_samples").GetInt32();
        int depth = root.GetProperty("depth_samples").GetInt32();
        float resolution = root.GetProperty("resolution_m").GetSingle();
        float offset = root.GetProperty("height_offset_m").GetSingle();
        float scale = root.GetProperty("height_scale_m").GetSingle();

        if (width <= 0 || depth <= 0)
            throw new InvalidDataException($"{metaPath}: heightfield dimensions must be positive.");

        long expectedBytes = (long)width * depth * sizeof(ushort);
        byte[] raw = File.ReadAllBytes(r16Path);
        if (raw.LongLength != expectedBytes)
            throw new InvalidDataException($"{r16Path}: expected {expectedBytes} bytes, found {raw.LongLength}.");
        if (root.TryGetProperty("r16_sha256", out var digest)
            && !string.Equals(digest.GetString(), Convert.ToHexStringLower(SHA256.HashData(raw)),
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{r16Path}: sample data checksum differs from {metaPath}.");

        var heights = new float[raw.Length / sizeof(ushort)];
        for (int i = 0; i < heights.Length; i++)
            heights[i] = offset + BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(i * 2, 2)) / 65535f * scale;

        var waters = new List<WaterSurfaceInfo>();
        if (root.TryGetProperty("water_bodies", out var bodies))
        {
            foreach (var w in bodies.EnumerateArray())
            {
                waters.Add(new WaterSurfaceInfo(
                    w.GetProperty("zone_id").GetString()!,
                    w.GetProperty("object_id").GetInt32(),
                    w.GetProperty("surface_m").GetSingle(),
                    w.GetProperty("depth_m").GetSingle()));
            }
        }

        var rivers = new List<RiverLayout>();
        if (root.TryGetProperty("rivers", out var chains))
        {
            foreach (var chain in chains.EnumerateArray())
            {
                var points = chain.GetProperty("points_m").EnumerateArray().ToList();
                var surfaces = chain.GetProperty("surface_m").EnumerateArray().ToList();
                var widths = chain.GetProperty("width_per_point_m").EnumerateArray().ToList();
                var river = new RiverPoint[points.Count];
                for (int i = 0; i < points.Count; i++)
                {
                    river[i] = new RiverPoint(
                        new Vector2(points[i][0].GetSingle(), points[i][1].GetSingle()),
                        surfaces[i].GetSingle(),
                        widths[i].GetSingle());
                }
                string name = chain.GetProperty("objects")[0].GetProperty("name").GetString() ?? "river";
                rivers.Add(new RiverLayout(name, river));
            }
        }

        return new HeightfieldData(new Heightfield(width, depth, resolution, heights), waters, rivers);
    }
}
