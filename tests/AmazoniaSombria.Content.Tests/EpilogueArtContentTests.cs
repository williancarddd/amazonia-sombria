using AmazoniaSombria.Client.Scenes.Epilogue;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>The epilogue's painted cards: catalogued as done, present in their folder, and the size the backdrop's maths expects.</summary>
public sealed class EpilogueArtContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    [Fact]
    public void The_epilogue_illustrations_are_catalogued_done_and_present_at_the_expected_size()
    {
        var catalog = ContentTestSupport.LoadCatalog(Root);

        Assert.True(catalog.TryGetValue(EpilogueBackdrop.AssetId, out var entry), $"Catalog has no '{EpilogueBackdrop.AssetId}'.");
        Assert.Equal("done", entry.Status);
        string folder = Path.Combine(Root, entry.Path.Replace('/', Path.DirectorySeparatorChar));
        Assert.Equal(3, EpilogueBackdrop.CardFiles.Count);
        foreach (string file in EpilogueBackdrop.CardFiles)
        {
            string png = Path.Combine(folder, file);
            Assert.True(File.Exists(png), $"Missing epilogue illustration {png}.");
            Assert.Equal(((int)EpilogueBackdrop.ImageWidth, (int)EpilogueBackdrop.ImageHeight), ContentTestSupport.ReadPngSize(png));
        }
    }

    [Fact]
    public void The_spark_point_lies_inside_the_illustration_and_the_push_only_zooms_in()
    {
        Assert.InRange(EpilogueBackdrop.SparkImageX, 0f, 1f);
        Assert.InRange(EpilogueBackdrop.SparkImageY, 0f, 1f);
        Assert.InRange(EpilogueBackdrop.ZoomStart, 1f, EpilogueBackdrop.ZoomEnd);
        Assert.True(EpilogueBackdrop.ZoomEnd <= 1.1f); // a very slow push, never a visible zoom
    }
}
