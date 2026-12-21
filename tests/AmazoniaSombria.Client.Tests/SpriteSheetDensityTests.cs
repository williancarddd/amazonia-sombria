using AmazoniaSombria.Client.Animation;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>V85: a sheet may declare its own pixel density; its world size stays the same.</summary>
public sealed class SpriteSheetDensityTests
{
    private const string Clip = """{"name":"idle_s","row":0,"col":2,"frames":4,"fps":5}""";

    [Fact]
    public void Sheets_without_a_density_keep_64_px_per_metre()
    {
        var sheet = SpriteSheetLoader.ParseMetadataJson(
            $$"""{"cell_width":128,"cell_height":128,"world_height_m":1.85,"directions":8,"animations":[{{Clip}}]}""");
        Assert.Equal(SpriteSheet.PixelsPerMeter, sheet.SheetPixelsPerMeter);
        Assert.Equal(2f, sheet.CellWorldHeight);
    }

    [Fact]
    public void A_96_px_per_metre_sheet_keeps_its_world_size()
    {
        var sheet = SpriteSheetLoader.ParseMetadataJson(
            $$"""{"cell_width":340,"cell_height":300,"world_height_m":2.4,"directions":8,"pixels_per_m":96,"animations":[{{Clip}}]}""");
        Assert.Equal(96f, sheet.SheetPixelsPerMeter);
        Assert.Equal(300f / 96f, sheet.CellWorldHeight, 4);
        Assert.Equal(340f / 96f, sheet.CellWorldWidth, 4);
        Assert.Equal(2, sheet.GetClip("idle_s").Column);
    }

    [Fact]
    public void The_packed_deep_bark_sheet_fits_one_atlas_and_declares_its_density()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "AmazoniaSombria.sln")))
            root = Path.GetDirectoryName(root)!;
        string json = Path.Combine(root, "Content", "Sprites", "Enemies", "deep_bark_sheet.json");
        var sheet = SpriteSheetLoader.LoadMetadataOnly(json);
        Assert.Equal(96f, sheet.SheetPixelsPerMeter);
        foreach (var clip in sheet.Clips.Values)
        {
            Assert.True((clip.Column + clip.FrameCount) * sheet.CellWidth <= 4096, clip.Name);
            Assert.True((clip.Row + 1) * sheet.CellHeight <= 4096, clip.Name);
        }
        foreach (string name in new[] { "idle", "patrol", "alert", "attack", "hurt", "death" })
        foreach (string dir in new[] { "s", "se", "e", "ne", "n" })
            Assert.True(sheet.HasClip($"{name}_{dir}"), $"{name}_{dir}");
    }
}
