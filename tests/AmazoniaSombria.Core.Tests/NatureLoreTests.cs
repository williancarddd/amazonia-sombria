using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class NatureLoreTests
{
    [Fact]
    public void Catalog_HasAll17UniqueEntriesWithPositiveRadii()
    {
        Assert.Equal(17, NatureLoreCatalog.All.Count);
        Assert.Equal(NatureLoreCatalog.All.Count, NatureLoreCatalog.All.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (var entry in NatureLoreCatalog.All)
        {
            Assert.True(entry.InteractionRadiusMeters > 0f, $"{entry.Id} radius must be positive");
            Assert.True(NatureLoreCatalog.TryGet(entry.Id, out var found));
            Assert.Equal(entry, found);
        }
    }

    [Fact]
    public void ResolveNatureId_MapsDirectAndReusablePackAssets()
    {
        Assert.Equal("kapok_tree", NatureLoreCatalog.ResolveNatureId("nat_kapok_tree"));
        Assert.Equal("quarry_rock", NatureLoreCatalog.ResolveNatureId("nat_quarry_rocks"));
        Assert.Null(NatureLoreCatalog.ResolveNatureId("str_trade_hut"));

        Assert.Equal("canopy_tree", NatureLoreCatalog.ResolveNatureId(NatureLoreCatalog.ReusableNaturePack, isTreeLayer: true, variantRoll: 0));
        Assert.Equal("river_stone", NatureLoreCatalog.ResolveNatureId(NatureLoreCatalog.ReusableNaturePack, isTreeLayer: false, variantRoll: 0));
        Assert.Equal("undergrowth_bush", NatureLoreCatalog.ResolveNatureId(NatureLoreCatalog.ReusableNaturePack, isTreeLayer: false, variantRoll: (int)(0.40f * 65535f)));
        Assert.Equal("fern", NatureLoreCatalog.ResolveNatureId(NatureLoreCatalog.ReusableNaturePack, isTreeLayer: false, variantRoll: (int)(0.70f * 65535f)));
        Assert.Equal("wildflower", NatureLoreCatalog.ResolveNatureId(NatureLoreCatalog.ReusableNaturePack, isTreeLayer: false, variantRoll: 65000));
    }

    [Fact]
    public void Selector_IsDeterministic_EnforcesSpacingAndExclusions_AndPrefersProps()
    {
        var layout = new WorldLayout
        {
            Width = 200f,
            Depth = 200f,
            Regions = [new RegionLayout("zone_a", 1, new WorldRect(0f, 0f, 200f, 200f))],
            Ground = new GroundMaterialGrid(1, 1, [GroundMaterial.ForestFloor]),
            Blockers = [],
            Cover = [],
            WaterBodies = [],
            Rivers = [],
            ScatterAreas = [],
            Props =
            [
                new PropPlacement("zone_a", "prop_kapok", "nat_kapok_tree", new Vector2(50f, 50f), 0f, 1f, true, false, 0f),
                new PropPlacement("zone_a", "prop_near_npc", "nat_termite_mound", new Vector2(102f, 100f), 0f, 1f, false, false, 0f),
            ],
            PlayerStarts = [new PlayerStartPlacement("zone_a", new Vector2(10f, 10f))],
            Campfires = [],
            Npcs = [new NpcPlacement("npc_test", new Vector2(100f, 100f))],
            Shops = [],
            Spawners = [],
            RootSeals = [],
            ObjectiveMarkers = [],
            Triggers = [],
        };

        var scatter = new List<NatureScatterCandidate>
        {
            // Same species as prop_kapok in same region: prop must win.
            new("nat_kapok_tree", true, new Vector2(90f, 90f), 0),
            // Within 10 m of prop_kapok (50,50): must be skipped by AnySpecimenMinSpacingMeters.
            new("nat_fern_dummy", false, new Vector2(52f, 52f), 0),
            // Valid fern outside 10 m.
            new(NatureLoreCatalog.ReusableNaturePack, false, new Vector2(75f, 50f), (int)(0.70f * 65535f)),
            // Valid termite mound outside 6 m NPC exclusion.
            new("nat_termite_mound", false, new Vector2(120f, 120f), 0),
        };

        var first = NatureSpecimenSelector.Select(layout, scatter, (_, _) => 0f);
        var second = NatureSpecimenSelector.Select(layout, scatter, (_, _) => 0f);

        Assert.Equal(first, second);
        Assert.Contains(first, s => s.NatureId == "kapok_tree" && s.Position == new Vector3(50f, 0f, 50f));
        Assert.Contains(first, s => s.NatureId == "fern");
        Assert.Contains(first, s => s.NatureId == "termite_mound" && s.Position == new Vector3(120f, 0f, 120f));
    }
}
