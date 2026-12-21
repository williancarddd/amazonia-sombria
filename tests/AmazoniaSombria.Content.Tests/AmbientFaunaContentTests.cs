using System.Text.Json;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>The four fauna sheets (V110) exist, fit the texture limit and carry every clip the simulation requests.</summary>
public sealed class AmbientFaunaContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    public static TheoryData<string, int, string[]> Sheets => new()
    {
        { "fauna_jaguar_sheet", 8, ["idle_s", "idle_e", "idle_n", "idle_se", "idle_ne", "flee_s", "flee_e", "flee_n", "walk_e"] },
        { "fauna_harpy_eagle_sheet", 1, ["glide", "flap"] },
        { "fauna_king_vulture_sheet", 1, ["circle", "perched_feed", "takeoff"] },
        { "fauna_barn_owl_sheet", 1, ["idle", "head_turn", "fly_away"] },
    };

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Sheet_exists_and_has_the_clips_the_simulation_plays(string stem, int directions, string[] clips)
    {
        string png = Path.Combine(Root, "Content", "Sprites", "Fauna", stem + ".png");
        Assert.True(File.Exists(png), $"missing {stem}.png");
        var (width, height) = ContentTestSupport.ReadPngSize(png);
        Assert.True(width <= 4096 && height <= 4096, $"{stem}.png is {width}x{height}");

        using var json = JsonDocument.Parse(File.ReadAllText(Path.ChangeExtension(png, ".json")));
        Assert.Equal(directions, json.RootElement.GetProperty("directions").GetInt32());
        var names = json.RootElement.GetProperty("animations").EnumerateArray()
            .Select(a => a.GetProperty("name").GetString()!).ToHashSet(StringComparer.Ordinal);
        foreach (string clip in clips)
            Assert.Contains(clip, names);
    }

    [Fact]
    public void The_catalog_marks_the_fauna_done()
    {
        var entry = ContentTestSupport.LoadCatalog(Root)["fauna_amazon_ambient"];
        Assert.Equal("done", entry.Status);
    }
}
