using System.Text.Json;
using System.Text.Json.Serialization;

namespace AmazoniaSombria.Client.Assets;

public sealed record AssetCatalogEntry(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("license_or_source")] string LicenseOrSource);

/// <summary>
/// Resolves asset IDs from GDD_ASSETS.json to runtime file paths (I-19).
/// </summary>
public sealed class AssetCatalog
{
    private readonly Dictionary<string, AssetCatalogEntry> _entries;
    private readonly string _contentRoot;

    public IReadOnlyDictionary<string, AssetCatalogEntry> Entries => _entries;

    public AssetCatalog(string catalogJsonPath, string contentRoot)
    {
        _contentRoot = contentRoot;
        string json = File.ReadAllText(catalogJsonPath);
        var doc = JsonSerializer.Deserialize<CatalogDocument>(json)
                  ?? throw new InvalidDataException($"Invalid asset catalog JSON: {catalogJsonPath}");

        _entries = doc.Assets.ToDictionary(a => a.Id, StringComparer.Ordinal);
    }

    public string ResolvePath(string assetId)
    {
        if (!_entries.TryGetValue(assetId, out var entry))
            throw new KeyNotFoundException($"Asset ID '{assetId}' not found in GDD_ASSETS.json.");

        string relative = entry.Path.Replace('\\', '/');
        if (relative.StartsWith("Content/", StringComparison.OrdinalIgnoreCase))
            relative = relative["Content/".Length..];

        return Path.Combine(_contentRoot, relative.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// Resolves a per-variant sibling of a catalogued file, following the naming rule declared in the entry's
    /// "format" field: "&lt;stem&gt;_sheet.png" + variant "stone" → "&lt;stem&gt;_stone_sheet.png"
    /// (e.g. the protagonist's per-path attack/cast sheets, keyed by classes.element_id).
    /// </summary>
    public string ResolveVariantPath(string assetId, string variant)
    {
        const string SheetSuffix = "_sheet";
        string basePath = ResolvePath(assetId);
        string stem = Path.GetFileNameWithoutExtension(basePath);
        string variantStem = stem.EndsWith(SheetSuffix, StringComparison.Ordinal)
            ? $"{stem[..^SheetSuffix.Length]}_{variant}{SheetSuffix}"
            : $"{stem}_{variant}";

        return Path.Combine(Path.GetDirectoryName(basePath) ?? _contentRoot, variantStem + Path.GetExtension(basePath));
    }

    /// <summary>True when the entry's path is a folder (no file extension) holding one file per database row.</summary>
    public bool IsFolder(string assetId) =>
        _entries.TryGetValue(assetId, out var entry) && !Path.HasExtension(entry.Path.TrimEnd('/', '\\'));

    /// <summary>A named file inside a folder entry (e.g. ui_cursors → "cursors_32.png").</summary>
    public string ResolveInFolder(string assetId, string fileName) => Path.Combine(ResolvePath(assetId), fileName);

    /// <summary>
    /// A file inside one sub-folder of a pack entry whose path lists its sub-folders in braces, e.g.
    /// nat_reusable_base_pack = "Content/Nature/{Trees,Foliage,Rocks,Textures}/" with ("Trees", "CommonTree_1.obj").
    /// </summary>
    public string ResolvePackFile(string assetId, string subFolder, string fileName)
    {
        string folder = ResolvePath(assetId);
        int open = folder.IndexOf('{', StringComparison.Ordinal);
        int close = open < 0 ? -1 : folder.IndexOf('}', open);
        if (open < 0 || close < 0)
            throw new InvalidDataException($"Asset '{assetId}' is not a pack of sub-folders.");

        var members = folder[(open + 1)..close].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!members.Contains(subFolder, StringComparer.Ordinal))
            throw new KeyNotFoundException($"Asset '{assetId}' has no sub-folder '{subFolder}'.");

        return Path.Combine(folder[..open] + subFolder, fileName);
    }

    /// <summary>
    /// Spritesheet of a database row through its sprite_asset_id: a file entry is the sheet itself; a folder entry
    /// (e.g. char_village_npcs) holds "&lt;row id&gt;_sheet.png" (rule in docs/database_schema.sql).
    /// </summary>
    public string ResolveSpriteSheet(string spriteAssetId, string rowId) =>
        IsFolder(spriteAssetId)
            ? Path.Combine(ResolvePath(spriteAssetId), $"{rowId}_sheet.png")
            : ResolvePath(spriteAssetId);

    /// <summary>
    /// Dialogue portrait through npcs.portrait_asset_id (folder ui_dialogue_portraits): "portrait_&lt;npc id&gt;.png",
    /// or "portrait_&lt;npc id&gt;_&lt;variant&gt;.png" when a variant (dialogue_lines.portrait_mood) is given.
    /// </summary>
    public string ResolvePortrait(string portraitAssetId, string npcId, string? variant = null) =>
        Path.Combine(ResolvePath(portraitAssetId), variant is null ? $"portrait_{npcId}.png" : $"portrait_{npcId}_{variant}.png");

    /// <summary>
    /// Protagonist body layer sheet inside the protagonist folder entry (ADR 0001 §5.1, I-19):
    /// "body_&lt;variant&gt;_base.png" or "body_&lt;variant&gt;_action.png".
    /// </summary>
    public string ResolveProtagonistBody(string assetId, string variant, bool action) =>
        Path.Combine(ResolvePath(assetId), $"body_{variant}_{(action ? "action" : "base")}.png");

    /// <summary>
    /// Protagonist equipment layer sheet inside the protagonist folder entry (ADR 0001 §5.1, I-19):
    /// "item_&lt;item_id&gt;_base.png" or "item_&lt;item_id&gt;_action.png".
    /// </summary>
    public string ResolveProtagonistItem(string assetId, string itemId, bool action) =>
        Path.Combine(ResolvePath(assetId), $"item_{itemId}_{(action ? "action" : "base")}.png");

    private sealed record CatalogDocument(
        [property: JsonPropertyName("assets")] List<AssetCatalogEntry> Assets);
}
