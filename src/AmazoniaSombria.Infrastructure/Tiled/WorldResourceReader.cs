using DotTiled.Serialization;

namespace AmazoniaSombria.Infrastructure.Tiled;

/// <summary>
/// File reader for DotTiled that falls back to a shipped tileset folder. Maps reference their authoring tilesets in
/// content-src/tiled/tilesets/ (§5.1), which is not part of a build; the build copies those .tsj files to
/// Content/World/Tilesets/, and this reader serves them from there when the authoring path does not exist.
/// </summary>
public sealed class WorldResourceReader : IResourceReader
{
    private readonly string? _tilesetFallbackDirectory;

    public WorldResourceReader(string? tilesetFallbackDirectory) => _tilesetFallbackDirectory = tilesetFallbackDirectory;

    public string Read(string resourcePath)
    {
        if (File.Exists(resourcePath))
            return File.ReadAllText(resourcePath);
        if (_tilesetFallbackDirectory is not null)
        {
            string fallback = Path.Combine(_tilesetFallbackDirectory, Path.GetFileName(resourcePath));
            if (File.Exists(fallback))
                return File.ReadAllText(fallback);
        }
        throw new FileNotFoundException($"Tiled resource not found: {resourcePath}", resourcePath);
    }
}
