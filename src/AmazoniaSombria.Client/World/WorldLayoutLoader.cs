using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Terrain;
using AmazoniaSombria.Infrastructure.Tiled;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Loads the shipped world (<see cref="ContentFiles.WorldDirectory"/>, §8.20.2): the Tiled maps through <see cref="TiledWorldReader"/> and the
/// generated heightfield through <see cref="HeightfieldReader"/>. Without the heightfield (tools/build_heightmap.py
/// not run) the world still loads, flat and without water, and a warning says how to fix it.
/// </summary>
public static class WorldLayoutLoader
{
    public static WorldLayout Load(string contentRoot, ILog log)
    {
        string dir = ContentFiles.WorldDirectory(contentRoot);
        var reader = new TiledWorldReader(
            Path.Combine(dir, "amazonia.tiled-project"),
            tilesetFallbackDirectory: Path.Combine(dir, "Tilesets"),
            log);

        string r16 = Path.Combine(dir, "terrain_height.r16");
        string meta = Path.Combine(dir, "terrain_height.json");
        HeightfieldData? terrain = null;
        if (File.Exists(r16) && File.Exists(meta))
            terrain = HeightfieldReader.Read(r16, meta);
        else
            log.Warn("World", "terrain_height.r16 not found: run `python3 tools/build_heightmap.py`. Loading a flat world.");

        var layout = reader.Read(Path.Combine(dir, "amazonia.world"), terrain);
        log.Info("World", $"Loaded {layout.Regions.Count} regions ({layout.Width} x {layout.Depth} m), " +
                          $"{layout.Props.Count} props, {layout.ScatterAreas.Count} scatter areas, {layout.RootSeals.Count} root seals.");
        return layout;
    }
}
