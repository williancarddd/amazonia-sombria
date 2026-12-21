using System.Text.Json;
using Xunit;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Named-NPC spritesheets (docs/prompts/02_npcs.md) meet the §8.22 contract: each NPC whose
/// npcs.sprite_asset_id points to a catalogued, finished asset has a .png + .json sheet (a folder entry
/// holds '&lt;npcs.id&gt;_sheet.png') with 128 px cells, 4 directions, the camera pitch and idle/talk clips.
/// </summary>
public sealed class NpcSpriteContentTests
{
    private static readonly string[] Rows = ["s", "e", "n"];
    private static readonly string[] Animations = ["idle", "talk"];

    [Fact]
    public void FinishedNpcSpritesheets_MeetSection822Contract()
    {
        string root = FindRepoRoot();
        var catalog = LoadCatalog(root);
        using var cam = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Content", "Rendering", "camera.json")));
        double cameraPitch = cam.RootElement.GetProperty("pitch_deg").GetDouble();

        using var conn = OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, sprite_asset_id FROM npcs WHERE sprite_asset_id IS NOT NULL ORDER BY id;";
        using var r = cmd.ExecuteReader();

        int checkedSheets = 0;
        while (r.Read())
        {
            string npcId = r.GetString(0), assetId = r.GetString(1);
            Assert.True(catalog.TryGetValue(assetId, out var entry), $"npcs.{npcId}: '{assetId}' is not in GDD_ASSETS.json.");
            if (entry.Status != "done")
                continue;

            string rel = Path.HasExtension(entry.Path) ? entry.Path : Path.Combine(entry.Path, $"{npcId}_sheet.png");
            string png = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            string json = Path.ChangeExtension(png, ".json");
            Assert.True(File.Exists(png) && File.Exists(json), $"npcs.{npcId}: missing {rel} (+ .json).");

            var (w, h) = ReadPngSize(png);
            using var meta = JsonDocument.Parse(File.ReadAllText(json));
            var m = meta.RootElement;
            int cw = m.GetProperty("cell_width").GetInt32(), ch = m.GetProperty("cell_height").GetInt32();
            Assert.Equal(128, cw);
            Assert.Equal(128, ch);
            Assert.Equal(4, m.GetProperty("directions").GetInt32());
            Assert.True(Math.Abs(m.GetProperty("view_pitch_deg").GetDouble() - cameraPitch) <= 5.0, $"{npcId}: view_pitch_deg differs from the camera.");
            Assert.True(m.GetProperty("world_height_m").GetDouble() is >= 1.5 and <= 2.0, $"{npcId}: world_height_m out of the cast range.");
            Assert.True(w <= 4096 && h <= 4096 && w % cw == 0 && h % ch == 0, $"{npcId}: bad atlas size {w}x{h}.");

            var clips = m.GetProperty("animations").EnumerateArray()
                .ToDictionary(a => a.GetProperty("name").GetString()!, a => a.Clone(), StringComparer.Ordinal);
            foreach (string anim in Animations)
            {
                foreach (string row in Rows)
                {
                    string name = $"{anim}_{row}";
                    Assert.True(clips.TryGetValue(name, out var clip), $"{npcId}: missing clip '{name}'.");
                    int rowIdx = clip.GetProperty("row").GetInt32();
                    int frames = clip.GetProperty("frames").GetInt32();
                    Assert.True(frames >= 1 && frames * cw <= w && (rowIdx + 1) * ch <= h, $"{npcId}: clip '{name}' is outside the atlas.");
                }
            }
            checkedSheets++;
        }

        Assert.True(checkedSheets > 0, "No finished NPC spritesheet was checked.");
    }

    [Fact]
    public void NpcPortraits_ExistAs256SquaresInThePortraitFolder()
    {
        string root = FindRepoRoot();
        var catalog = LoadCatalog(root);

        using var conn = OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, portrait_asset_id FROM npcs WHERE portrait_asset_id IS NOT NULL ORDER BY id;";
        using var r = cmd.ExecuteReader();

        int checkedPortraits = 0;
        while (r.Read())
        {
            string npcId = r.GetString(0), assetId = r.GetString(1);
            Assert.True(catalog.TryGetValue(assetId, out var entry), $"npcs.{npcId}: '{assetId}' is not in GDD_ASSETS.json.");
            Assert.False(Path.HasExtension(entry.Path), $"npcs.{npcId}: '{assetId}' must be a portrait folder entry.");

            string png = Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar), $"portrait_{npcId}.png");
            Assert.True(File.Exists(png), $"npcs.{npcId}: missing default portrait {png}.");
            Assert.Equal((256, 256), ReadPngSize(png));
            checkedPortraits++;
        }

        Assert.True(checkedPortraits > 0, "No NPC portrait reference found.");
    }
}
