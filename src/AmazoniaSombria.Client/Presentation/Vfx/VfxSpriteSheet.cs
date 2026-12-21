using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Grid metadata of a VFX atlas (<c>&lt;sheet&gt;.json</c> next to the PNG): cell size, the sprites by id and, for the
/// skill atlas, its noise tile and mesh files. Pure CPU, so content tests read the same metadata the game does.
/// </summary>
public sealed class VfxSpriteSheet
{
    private readonly Dictionary<string, Rectangle> _cells;

    public int CellWidth { get; }
    public int CellHeight { get; }
    public int Columns { get; }
    public int Rows { get; }

    /// <summary>Noise tile path relative to the sheet folder, when the sheet declares one.</summary>
    public string? NoiseTile { get; }

    /// <summary>Mesh paths relative to the sheet folder, in the order the sheet lists them.</summary>
    public IReadOnlyList<string> Meshes { get; }

    private VfxSpriteSheet(int cellWidth, int cellHeight, int columns, int rows, string? noiseTile,
        IReadOnlyList<string> meshes, Dictionary<string, Rectangle> cells)
    {
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        Columns = columns;
        Rows = rows;
        NoiseTile = noiseTile;
        Meshes = meshes;
        _cells = cells;
    }

    /// <summary>Source rectangle of a sprite, or false when the sheet does not declare it.</summary>
    public bool TryGetCell(string spriteId, out Rectangle cell) => _cells.TryGetValue(spriteId, out cell);

    /// <summary>Reads the metadata file. Throws <see cref="InvalidDataException"/> on a missing or malformed file.</summary>
    public static VfxSpriteSheet Load(string jsonPath)
    {
        if (!File.Exists(jsonPath))
            throw new InvalidDataException($"VFX sheet metadata '{jsonPath}' is missing.");

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            return Parse(doc.RootElement, jsonPath);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"VFX sheet metadata '{jsonPath}' is not valid JSON: {ex.Message}", ex);
        }
    }

    private static VfxSpriteSheet Parse(JsonElement root, string source)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"VFX sheet metadata '{source}' must be a JSON object.");

        int cellW = RequirePositiveInt(root, "cell_width", source);
        int cellH = RequirePositiveInt(root, "cell_height", source);
        int cols = root.TryGetProperty("columns", out var c) && c.TryGetInt32(out int cv) && cv > 0 ? cv : 0;
        int rows = root.TryGetProperty("rows", out var r) && r.TryGetInt32(out int rv) && rv > 0 ? rv : 0;
        string? noise = root.TryGetProperty("noise_tile", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;

        var meshes = new List<string>();
        if (root.TryGetProperty("meshes", out var m) && m.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in m.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                    throw new InvalidDataException($"VFX sheet metadata '{source}' lists a mesh that is not a path.");
                meshes.Add(item.GetString()!);
            }
        }

        if (!root.TryGetProperty("sprites", out var sprites) || sprites.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException($"VFX sheet metadata '{source}' has no 'sprites' array.");

        var cells = new Dictionary<string, Rectangle>(StringComparer.Ordinal);
        foreach (var entry in sprites.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object ||
                !entry.TryGetProperty("id", out var idProp) || idProp.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(idProp.GetString()))
            {
                throw new InvalidDataException($"VFX sheet metadata '{source}' has a sprite without an id.");
            }

            string id = idProp.GetString()!;
            int col = RequireNonNegativeInt(entry, "col", source, id);
            int row = RequireNonNegativeInt(entry, "row", source, id);
            if (!cells.TryAdd(id, new Rectangle(col * cellW, row * cellH, cellW, cellH)))
                throw new InvalidDataException($"VFX sheet metadata '{source}' declares sprite '{id}' twice.");
        }

        return new VfxSpriteSheet(cellW, cellH, cols, rows, noise, meshes, cells);
    }

    private static int RequirePositiveInt(JsonElement root, string name, string source) =>
        root.TryGetProperty(name, out var p) && p.TryGetInt32(out int v) && v > 0
            ? v
            : throw new InvalidDataException($"VFX sheet metadata '{source}' needs a positive '{name}'.");

    private static int RequireNonNegativeInt(JsonElement entry, string name, string source, string id) =>
        entry.TryGetProperty(name, out var p) && p.TryGetInt32(out int v) && v >= 0
            ? v
            : throw new InvalidDataException($"VFX sheet metadata '{source}': sprite '{id}' needs a '{name}'.");
}

/// <summary>
/// Reports a missing or broken VFX asset (§11.2): fails fast in DEBUG so the problem is fixed at the source, and in a
/// release build logs a warning and lets the caller fall back, so a player never loses the game to a missing glow.
/// </summary>
public static class VfxAssetGuard
{
    public static void Report(ILog? log, string message)
    {
        log?.Warn("Vfx", message);
#if DEBUG
        throw new InvalidDataException(message);
#endif
    }
}
