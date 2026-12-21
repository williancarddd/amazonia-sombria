using System.Text.Json;
using Xunit;
using static AmazoniaSombria.Content.Tests.ContentTestSupport;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Finished world-item sheets (category sprite_item: props, collectibles, Fear Trace clues) are 1-direction
/// SpriteSheetLoader sheets with one in-bounds clip per piece; Fear Trace ground decals live in the
/// "decals" variant sheet drawn straight from above.
/// </summary>
public sealed class PropSpriteContentTests
{
    [Fact]
    public void FinishedItemSheets_AreSingleDirectionSheetsWithInBoundsClips()
    {
        string root = FindRepoRoot();
        using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        using var camera = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Content", "Rendering", "camera.json")));
        double cameraPitch = camera.RootElement.GetProperty("pitch_deg").GetDouble();

        int checkedSheets = 0;
        foreach (var asset in catalog.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("category").GetString() != "sprite_item" || asset.GetProperty("status").GetString() != "done")
                continue;

            string png = Path.Combine(root, asset.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar));
            CheckSheet(png, expectedPitch: cameraPitch, tolerance: 5);
            checkedSheets++;

            if (asset.GetProperty("id").GetString() == "str_fear_clue_props")
            {
                string decals = Path.Combine(Path.GetDirectoryName(png)!, "fear_clue_decals_sheet.png");
                CheckSheet(decals, expectedPitch: 90, tolerance: 0);
            }
        }

        Assert.True(checkedSheets > 0, "No finished sprite_item sheet was checked.");
    }

    private static void CheckSheet(string png, double expectedPitch, double tolerance)
    {
        string json = Path.ChangeExtension(png, ".json");
        Assert.True(File.Exists(png) && File.Exists(json), $"Missing {png} (+ .json).");

        var (w, h) = ReadPngSize(png);
        using var meta = JsonDocument.Parse(File.ReadAllText(json));
        var m = meta.RootElement;
        int cw = m.GetProperty("cell_width").GetInt32(), ch = m.GetProperty("cell_height").GetInt32();
        Assert.Equal(1, m.GetProperty("directions").GetInt32());
        Assert.True(Math.Abs(expectedPitch - m.GetProperty("view_pitch_deg").GetDouble()) <= tolerance,
            $"{png}: view_pitch_deg differs from expected pitch {expectedPitch} by more than {tolerance} degrees.");
        Assert.True(w % cw == 0 && h % ch == 0 && w <= 4096 && h <= 4096, $"{png}: bad atlas size {w}x{h}.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var clip in m.GetProperty("animations").EnumerateArray())
        {
            string name = clip.GetProperty("name").GetString()!;
            Assert.True(names.Add(name), $"{png}: duplicate clip '{name}'.");
            int row = clip.GetProperty("row").GetInt32(), frames = clip.GetProperty("frames").GetInt32();
            Assert.True(frames >= 1 && frames * cw <= w && (row + 1) * ch <= h, $"{png}: clip '{name}' is outside the atlas.");
        }
        Assert.NotEmpty(names);
    }
}
