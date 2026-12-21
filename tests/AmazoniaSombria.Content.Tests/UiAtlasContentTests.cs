using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Contract of the generated UI atlases (tools/pack_ui_art.py) consumed by AmazoniaUiTheme:
/// files catalogued in GDD_ASSETS.json, regions inside the texture, unique ids, the HUD pieces the
/// theme draws, and an emblem for every element in the database.
/// </summary>
public sealed class UiAtlasContentTests
{
    private static readonly string[] IconAtlasIds =
    [
        "ico_consumables_economy", "ico_tools", "ico_equipment",
        "ico_quest_clues", "ico_element_emblems", "ico_skill_tree",
    ];

    private static readonly string[] RequiredHudPieces =
    [
        "panel_large", "dialogue_box", "tooltip", "slot_empty", "slot_selected",
        "button_normal", "button_hover", "node_locked", "node_available", "node_chosen",
    ];

    private static readonly string[] NineSlicePieces =
    [
        "panel_large", "dialogue_box", "tooltip", "slot_empty", "slot_selected", "button_normal", "button_hover",
    ];

    [Fact]
    public void IconAtlases_AreCataloguedAndRegionsFitTheTexture()
    {
        var allIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (string assetId in IconAtlasIds)
        {
            var (png, json) = ResolveAtlas(assetId);
            var (w, h) = ReadPngSize(png);
            using var doc = JsonDocument.Parse(File.ReadAllText(json));
            int cw = doc.RootElement.GetProperty("cell_width").GetInt32();
            int ch = doc.RootElement.GetProperty("cell_height").GetInt32();
            Assert.True(w % cw == 0 && h % ch == 0, $"{assetId}: {w}x{h} is not a multiple of the {cw}x{ch} cell.");

            foreach (var icon in doc.RootElement.GetProperty("icons").EnumerateArray())
            {
                string id = icon.GetProperty("id").GetString()!;
                int col = icon.GetProperty("col").GetInt32();
                int row = icon.GetProperty("row").GetInt32();
                Assert.True((col + 1) * cw <= w && (row + 1) * ch <= h, $"{assetId}: icon '{id}' cell is outside the texture.");
                Assert.True(allIds.Add(id), $"Icon id '{id}' is defined in more than one icon atlas.");
            }
        }

        Assert.Contains("amber", allIds);
        foreach (string element in LoadSeedIds("001_elements.sql"))
            Assert.True(allIds.Contains(element), $"Element '{element}' has no emblem icon.");
    }

    [Fact]
    public void CursorSet_HasEveryStateWithAHotspotAtEverySize()
    {
        string root = FindRepoRoot();
        var catalog = LoadCatalog(root);
        Assert.True(catalog.TryGetValue("ui_cursors", out var entry), "ui_cursors is not in GDD_ASSETS.json.");
        string folder = Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar));
        string[] states = ["default", "hover", "pressed", "blocked", "interact", "attack"];

        foreach (int size in new[] { 32, 48, 64, 96 })
        {
            string png = Path.Combine(folder, $"cursors_{size}.png");
            Assert.True(File.Exists(png), $"Missing {png}.");
            Assert.Equal((size * states.Length, size), ReadPngSize(png));
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var icon in doc.RootElement.GetProperty("icons").EnumerateArray())
            {
                ids.Add(icon.GetProperty("id").GetString()!);
                var hotspot = icon.GetProperty("hotspot");
                Assert.True(hotspot[0].GetDouble() is >= 0 and <= 1 && hotspot[1].GetDouble() is >= 0 and <= 1,
                    $"cursors_{size}: hotspot of '{icon.GetProperty("id").GetString()}' is outside the cell.");
            }
            Assert.Subset(ids, states.ToHashSet(StringComparer.Ordinal));
        }

        string burst = Path.Combine(folder, "click_burst.png");
        Assert.True(File.Exists(burst) && File.Exists(Path.ChangeExtension(burst, ".json")), "Missing click_burst.png (+ .json).");
    }

    [Fact]
    public void DatabaseIconReferences_PointToCataloguedSheetsWithAMatchingCell()
    {
        string root = FindRepoRoot();
        using var conn = OpenSeededContentDatabase(root);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT 'items', id, icon_asset_id FROM items WHERE icon_asset_id IS NOT NULL
            UNION ALL SELECT 'skills', id, icon_asset_id FROM skills WHERE icon_asset_id IS NOT NULL
            UNION ALL SELECT 'elements', id, emblem_asset_id FROM elements WHERE emblem_asset_id IS NOT NULL;
            """;

        var sheets = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int checkedRefs = 0;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            string table = r.GetString(0), rowId = r.GetString(1), sheetId = r.GetString(2);
            if (!sheets.TryGetValue(sheetId, out var cells))
            {
                var (_, json) = ResolveAtlas(sheetId);
                using var doc = JsonDocument.Parse(File.ReadAllText(json));
                Assert.True(doc.RootElement.TryGetProperty("icons", out var icons), $"{table}.{rowId}: '{sheetId}' is not an icon sheet.");
                cells = icons.EnumerateArray().Select(i => i.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);
                sheets[sheetId] = cells;
            }
            Assert.True(cells.Contains(rowId), $"{table}.{rowId}: icon sheet '{sheetId}' has no cell '{rowId}'.");
            checkedRefs++;
        }
        Assert.True(checkedRefs > 0, "No icon references found in the content database.");
    }

    [Fact]
    public void AllEquipmentItems_HaveNormalAndBrokenIconsInEquipmentSheet()
    {
        string root = FindRepoRoot();
        var (_, json) = ResolveAtlas("ico_equipment");
        using var doc = JsonDocument.Parse(File.ReadAllText(json));
        var cells = doc.RootElement.GetProperty("icons").EnumerateArray()
            .Select(i => i.GetProperty("id").GetString()!)
            .ToHashSet(StringComparer.Ordinal);

        using var conn = OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, icon_asset_id FROM items WHERE item_type = 'equipment';";
        int count = 0;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            string id = r.GetString(0);
            string? iconAssetId = r.IsDBNull(1) ? null : r.GetString(1);
            Assert.Equal("ico_equipment", iconAssetId);
            Assert.True(cells.Contains(id), $"equipment_sheet.json is missing normal icon '{id}'.");
            Assert.True(cells.Contains($"{id}_broken"), $"equipment_sheet.json is missing broken icon '{id}_broken'.");
            count++;
        }
        Assert.True(count > 0, "No equipment items found in the content database.");
    }

    [Fact]
    public void AllItems_HaveNonNullIconAssetId()
    {
        using var conn = OpenSeededContentDatabase(FindRepoRoot());
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id FROM items WHERE icon_asset_id IS NULL OR icon_asset_id = '';";
        var missing = new List<string>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            missing.Add(r.GetString(0));
        Assert.Empty(missing);
    }

    [Fact]
    public void SpriteAssetIds_ReferenceCatalogEntries()
    {
        string root = FindRepoRoot();
        using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        var catalogIds = catalog.RootElement.GetProperty("assets").EnumerateArray()
            .Select(a => a.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);

        using var conn = OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT 'npcs', id, sprite_asset_id FROM npcs WHERE sprite_asset_id IS NOT NULL
            UNION ALL SELECT 'enemies', id, sprite_asset_id FROM enemies WHERE sprite_asset_id IS NOT NULL;
            """;
        int checkedRefs = 0;
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            Assert.True(catalogIds.Contains(r.GetString(2)),
                $"{r.GetString(0)}.{r.GetString(1)}: sprite_asset_id '{r.GetString(2)}' is not in GDD_ASSETS.json.");
            checkedRefs++;
        }
        Assert.True(checkedRefs > 0, "No sprite references found in the content database.");
    }

    [Fact]
    public void HudAtlas_HasThePiecesTheThemeDraws()
    {
        var (png, json) = ResolveAtlas("ui_hud_frames");
        var (w, h) = ReadPngSize(png);
        using var doc = JsonDocument.Parse(File.ReadAllText(json));
        var pieces = doc.RootElement.GetProperty("pieces").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetString()!, p => p.Clone(), StringComparer.Ordinal);

        foreach (var (id, p) in pieces)
        {
            int x = p.GetProperty("x").GetInt32(), y = p.GetProperty("y").GetInt32();
            int pw = p.GetProperty("w").GetInt32(), ph = p.GetProperty("h").GetInt32();
            Assert.True(x >= 0 && y >= 0 && pw > 0 && ph > 0 && x + pw <= w && y + ph <= h, $"HUD piece '{id}' is outside the {w}x{h} atlas.");
        }

        foreach (string id in RequiredHudPieces)
            Assert.True(pieces.ContainsKey(id), $"HUD atlas is missing piece '{id}'.");

        foreach (string id in NineSlicePieces)
        {
            Assert.True(pieces[id].TryGetProperty("slice", out var s) && s.GetArrayLength() == 4, $"HUD piece '{id}' has no 9-slice insets.");
            int pw = pieces[id].GetProperty("w").GetInt32(), ph = pieces[id].GetProperty("h").GetInt32();
            Assert.True(s[0].GetInt32() + s[2].GetInt32() < pw && s[1].GetInt32() + s[3].GetInt32() < ph,
                $"HUD piece '{id}': 9-slice insets leave no centre.");
        }
    }

    private static (string Png, string Json) ResolveAtlas(string assetId)
    {
        string root = FindRepoRoot();
        using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        var entry = catalog.RootElement.GetProperty("assets").EnumerateArray()
            .FirstOrDefault(a => a.GetProperty("id").GetString() == assetId);
        Assert.True(entry.ValueKind == JsonValueKind.Object, $"Asset '{assetId}' is not in GDD_ASSETS.json.");

        string png = Path.Combine(root, entry.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar));
        string json = Path.ChangeExtension(png, ".json");
        Assert.True(File.Exists(png), $"{assetId}: missing {png}");
        Assert.True(File.Exists(json), $"{assetId}: missing {json}");
        return (png, json);
    }

    private static List<string> LoadSeedIds(string seedFile)
    {
        string sql = File.ReadAllText(Path.Combine(FindRepoRoot(), "data", "seed", seedFile));
        var ids = Regex.Matches(sql, @"^\('([a-z_]+)'", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(ids);
        return ids;
    }
}
