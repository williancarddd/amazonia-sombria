using System.Buffers.Binary;
using AmazoniaSombria.Infrastructure.Terrain;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

public sealed class HeightfieldReaderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("heightfield-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Reads_r16_samples_with_offset_and_scale_plus_water_metadata()
    {
        // 3 x 2 samples; y = -10 + v / 65535 * 40.
        ushort[] values = [0, 32768, 65535, 16384, 49152, 0];
        var bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), values[i]);
        string r16 = Path.Combine(_dir, "t.r16");
        string meta = Path.Combine(_dir, "t.json");
        File.WriteAllBytes(r16, bytes);
        File.WriteAllText(meta, """
            {"format": "r16", "width_samples": 3, "depth_samples": 2, "resolution_m": 1.0, "origin_m": [0, 0],
             "height_offset_m": -10.0, "height_scale_m": 40.0,
             "rivers": [{"objects": [{"zone_id": "z", "object_id": 7, "name": "creek"}],
                         "points_m": [[0, 0], [2, 1]], "surface_m": [1.5, 1.0], "width_per_point_m": [5, 6]}],
             "water_bodies": [{"zone_id": "z", "object_id": 3, "name": "pool", "surface_m": -0.96, "depth_m": 2.4}]}
            """);

        var data = HeightfieldReader.Read(r16, meta);

        Assert.Equal(-10f, data.Heights.SampleAt(0, 0), 3);
        Assert.Equal(30f, data.Heights.SampleAt(2, 0), 3);
        Assert.Equal(2f, data.Heights.WidthMeters);
        var river = Assert.Single(data.Rivers);
        Assert.Equal("creek", river.Name);
        Assert.Equal(6f, river.Points[1].WidthMeters);
        Assert.Equal(1.0f, river.Points[1].SurfaceY);
        var pool = Assert.Single(data.WaterBodies);
        Assert.Equal(("z", 3, -0.96f), (pool.ZoneId, pool.ObjectId, pool.SurfaceY));
    }

    [Fact]
    public void Rejects_a_file_whose_size_does_not_match_the_metadata()
    {
        string r16 = Path.Combine(_dir, "bad.r16");
        string meta = Path.Combine(_dir, "bad.json");
        File.WriteAllBytes(r16, new byte[10]);
        File.WriteAllText(meta, """{"format": "r16", "width_samples": 3, "depth_samples": 3, "resolution_m": 1, "height_offset_m": 0, "height_scale_m": 1}""");
        Assert.Throws<InvalidDataException>(() => HeightfieldReader.Read(r16, meta));
    }
}
