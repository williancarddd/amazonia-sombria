using System.Text.Json;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

public sealed class NatureLoreContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    [Fact]
    public void Every_NatureEntry_HasNonEmptyPtBrLocalizationKeys()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));
        var root = doc.RootElement;

        foreach (var entry in NatureLoreCatalog.All)
        {
            AssertNonEmpty(root, entry.NameKey);
            AssertNonEmpty(root, entry.SubtitleKey);
            AssertNonEmpty(root, entry.CategoryKey);
            AssertNonEmpty(root, entry.SummaryKey);
            AssertNonEmpty(root, entry.RoleKey);
            AssertNonEmpty(root, entry.SourceKey);
        }
    }

    [Fact]
    public void RealWorld_SelectsCuratedSpecimensAcrossRegions_WithoutClutterOrGameplayOverlap()
    {
        var world = ContentTestSupport.ReadWorldWithoutWarnings(Root);
        var terrain = new TerrainField(world);
        var scatter = VegetationScatter.Generate(world, terrain);
        var candidates = scatter
            .Select(p => new NatureScatterCandidate(p.AssetId, p.Layer == ScatterLayer.Tree, p.Position, p.VariantRoll))
            .ToArray();

        var selected = NatureSpecimenSelector.Select(world, candidates, terrain.GetGroundHeight, terrain.GetWaterSurface);

        Assert.InRange(selected.Count, 16, 119);

        // At most 1 per (RegionId, NatureId).
        Assert.Equal(selected.Count, selected.Select(s => (s.RegionId, s.NatureId)).Distinct().Count());

        // Minimum 6 m from all gameplay interactables.
        var gameplayPoints = world.Npcs.Select(n => n.Position)
            .Concat(world.Campfires.Select(c => c.Position))
            .Concat(world.Shops.Select(s => s.Position))
            .Concat(world.Pickups.Select(p => p.Position))
            .Concat(world.Clues.Select(c => c.Position))
            .Concat(world.PlayerStarts.Select(p => p.Position))
            .ToArray();

        foreach (var s in selected)
        {
            var xz = new Vector2(s.Position.X, s.Position.Z);
            foreach (var gp in gameplayPoints)
                Assert.True(Vector2.Distance(xz, gp) >= NatureSpecimenSelector.GameplayExclusionRadiusMeters - 0.01f);
        }
    }

    private static void AssertNonEmpty(JsonElement root, string key)
    {
        Assert.True(root.TryGetProperty(key, out var val), $"Missing pt-BR.json key '{key}'.");
        Assert.False(string.IsNullOrWhiteSpace(val.GetString()), $"Empty pt-BR.json key '{key}'.");
    }
}
