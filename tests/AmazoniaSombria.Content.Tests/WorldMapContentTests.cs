using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Terrain;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Data.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The Tiled world (Content/World) against the content database and the asset catalog:
/// I-15 (every id in the maps exists), I-20 (regions tile the world) and the GDD geography rules.
/// </summary>
public sealed class WorldMapContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    private static WorldLayout ReadWorld(HeightfieldData? terrain = null) =>
        ContentTestSupport.ReadWorldWithoutWarnings(Root, terrain);

    private static HashSet<string> Ids(SqliteConnection db, string table)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT id FROM {table}";
        using var reader = cmd.ExecuteReader();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read())
            ids.Add(reader.GetString(0));
        return ids;
    }

    [Fact]
    public void Regions_tile_the_world_and_match_the_zones_table()
    {
        var world = ReadWorld();
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);

        Assert.Equal(Ids(db, "zones"), world.Regions.Select(r => r.ZoneId).ToHashSet());
        Assert.Equal(world.Regions.Count, world.Regions.Select(r => r.ZoneId).Distinct().Count());
        Assert.Equal(world.Width * world.Depth, world.Regions.Sum(r => r.Bounds.Width * r.Bounds.Depth), 1); // I-20
        foreach (var a in world.Regions)
        {
            foreach (var b in world.Regions.Where(b => !ReferenceEquals(a, b)))
            {
                bool overlap = a.Bounds.X < b.Bounds.MaxX && b.Bounds.X < a.Bounds.MaxX
                               && a.Bounds.Z < b.Bounds.MaxZ && b.Bounds.Z < a.Bounds.MaxZ;
                Assert.False(overlap, $"{a.ZoneId} overlaps {b.ZoneId}");
            }
        }
    }

    [Fact]
    public void Every_id_in_the_maps_exists_in_the_database_or_catalog()
    {
        var world = ReadWorld();
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);
        var catalog = ContentTestSupport.LoadCatalog(Root);
        var zones = Ids(db, "zones");

        Assert.All(world.Npcs, n => Assert.Contains(n.NpcId, Ids(db, "npcs")));
        Assert.All(world.Spawners, s => Assert.Contains(s.EnemyId, Ids(db, "enemies")));
        Assert.All(world.Spawners.Where(s => s.FromMissionId is not null),
            s => Assert.Contains(s.FromMissionId!, Ids(db, "missions")));
        Assert.All(world.Campfires, c => Assert.Contains(c.CampfireId, Ids(db, "campfires")));
        Assert.All(world.Shops, s => Assert.Contains(s.ShopId, Ids(db, "shops")));
        Assert.All(world.ObjectiveMarkers, m => Assert.Contains(m.ObjectiveId, Ids(db, "mission_objectives")));
        Assert.All(world.RootSeals, s => Assert.Contains(s.ZoneId, zones));
        Assert.All(world.Props, p => Assert.True(catalog.ContainsKey(p.AssetId), $"prop '{p.Name}': unknown asset '{p.AssetId}'"));
        Assert.All(world.ScatterAreas.SelectMany(a => a.AssetIds), id => Assert.True(catalog.ContainsKey(id), $"unknown scatter asset '{id}'"));
    }

    /// <summary>
    /// Q-17: the Isca de voz (V70) needs an Eco-Faminto that has not seen the player, so the open map carries night
    /// spawners of it in the Igapó, kept empty until M6 (the roteiro introduces the Eco there).
    /// </summary>
    [Fact]
    public void Igapo_has_night_echo_spawners_gated_by_m6()
    {
        var echoes = ReadWorld().Spawners.Where(s => s.EnemyId == "hungry_echo").ToArray();

        Assert.NotEmpty(echoes);
        Assert.All(echoes, s =>
        {
            Assert.Equal("season_igapo", s.ZoneId);
            Assert.True(s.NightOnly, s.Name);
            Assert.Equal("m6_dark_night", s.FromMissionId);
        });
    }

    [Fact]
    public void Journey_anchors_are_placed_once()
    {
        var world = ReadWorld();
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);

        Assert.Single(world.PlayerStarts);
        Assert.Equal(Ids(db, "campfires").Order(), world.Campfires.Select(c => c.CampfireId).Order());
        Assert.Equal(Ids(db, "shops").Order(), world.Shops.Select(s => s.ShopId).Order());
        Assert.Equal(Ids(db, "mission_objectives").Order(), world.ObjectiveMarkers.Select(m => m.ObjectiveId).Order());
        // The Clareira is open from the start (zones.is_unlocked_initially): no seal may lock it.
        Assert.DoesNotContain(world.RootSeals, s => s.ZoneId == "master_clearing");

        var regions = new RegionMap(world.Regions);
        Assert.Equal("master_clearing", regions.ZoneAt(world.PlayerStarts[0].Position.X, world.PlayerStarts[0].Position.Y));
        // GDD Bloco 1: the Fogueira do Igapó sits on the Clareira border (M6).
        var igapoFire = world.Campfires.Single(c => c.CampfireId == "campfire_season_igapo");
        Assert.Equal("season_igapo", regions.ZoneAt(igapoFire.Position.X, igapoFire.Position.Y));
        Assert.True(igapoFire.Position.X - world.Regions.Single(r => r.ZoneId == "season_igapo").Bounds.X < 20f);
    }

    [Fact]
    public void Journey_anchors_stand_on_dry_walkable_ground()
    {
        string r16 = Path.Combine(Root, "Content", "World", "terrain_height.r16");
        string meta = Path.Combine(Root, "Content", "World", "terrain_height.json");
        if (!File.Exists(r16) || !File.Exists(meta))
            return; // Generated by tools/build_heightmap.py (gitignored); nothing to check on a fresh clone.

        var terrain = HeightfieldReader.Read(r16, meta);
        var world = ReadWorld(terrain);
        var water = WaterSurfaceGrid.Build((int)world.Width, (int)world.Depth, world.WaterBodies, world.Rivers);
        using var db = ContentTestSupport.OpenSeededContentDatabase(Root);
        var constants = new Dictionary<string, BalanceConstantDefinition>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT id, value, unit, description FROM balance_constants";
            using var r = cmd.ExecuteReader();
            while (r.Read())
                constants[r.GetString(0)] = new BalanceConstantDefinition(r.GetString(0), r.GetFloat(1), r.GetString(2), r.GetString(3));
        }
        var wading = WaterWadingRules.FromBalance(constants);
        Assert.NotNull(wading);

        var anchors = world.PlayerStarts.Select(p => ("start " + p.SpawnId, p.Position))
            .Concat(world.Campfires.Select(c => (c.CampfireId, c.Position)))
            .Concat(world.Npcs.Select(n => (n.NpcId, n.Position)))
            .Concat(world.Shops.Select(s => (s.ShopId, s.Position)));
        foreach (var (name, p) in anchors)
        {
            float depth = water.SurfaceAt(p.X, p.Y) is { } surface ? MathF.Max(0f, surface - terrain.Heights.GetHeight(p.X, p.Y)) : 0f;
            Assert.False(wading.Blocks(depth), $"{name} stands in deep water ({depth:0.00} m)");
            Assert.True(SlopeRules.IsWalkable(terrain.Heights.GetNormal(p.X, p.Y)), $"{name} stands on an unwalkable slope");
        }
    }

    [Fact]
    public void Bridges_are_traversable_along_both_edges_and_free_of_scattered_vegetation()
    {
        string r16 = Path.Combine(Root, "Content", "World", "terrain_height.r16");
        string meta = Path.Combine(Root, "Content", "World", "terrain_height.json");
        if (!File.Exists(r16) || !File.Exists(meta))
            return;

        var terrainData = HeightfieldReader.Read(r16, meta);
        var world = ReadWorld(terrainData);
        var field = new TerrainField(world);
        var wading = new WaterWadingRules(0.9f);
        var spatial = new SpatialHashGrid();

        Assert.NotEmpty(field.Bridges);

        foreach (var deck in field.Bridges)
        {
            var along = Vector2.Normalize(deck.End - deck.Start);
            var side = new Vector2(-along.Y, along.X);

            // Walk across the full deck while intentionally leaning into left, centre, and right railings.
            foreach (float lateralBias in new[] { -0.45f, 0f, 0.45f })
            {
                var startPt = deck.Start + along * 1.0f;
                var walker = new KinematicController(field, spatial, new Vector3(startPt.X, 0f, startPt.Y)) { Wading = wading };
                var intent = Vector2.Normalize(along + side * lateralBias);

                for (int step = 0; step < 360; step++)
                {
                    walker.Step(1f / 60f, intent, sprint: false, baseSpeedMps: 6f);
                    var p = new Vector2(walker.Position.X, walker.Position.Z);
                    if (Vector2.Dot(p - deck.Start, along) > deck.Length + 1.0f)
                        break;
                }

                var final = new Vector2(walker.Position.X, walker.Position.Z);
                float progressed = Vector2.Dot(final - deck.Start, along);
                Assert.True(progressed > deck.Length,
                    $"Walker got stuck on bridge (bias={lateralBias:+0.00}): progressed {progressed:F1} m / {deck.Length:F1} m, pos=({final.X:F1}, {final.Y:F1}).");
                Assert.False(walker.IsOnSteepSlope);
            }

            // Also verify walking straight from before Start all the way past End and back.
            var entryStart = deck.Start - along * 2.0f;
            var crosser = new KinematicController(field, spatial, new Vector3(entryStart.X, 0f, entryStart.Y)) { Wading = wading };
            for (int step = 0; step < 360; step++)
            {
                crosser.Step(1f / 60f, along, sprint: false, baseSpeedMps: 6f);
                if (Vector2.Dot(new Vector2(crosser.Position.X, crosser.Position.Z) - deck.Start, along) > deck.Length + 2.0f)
                    break;
            }
            Assert.True(Vector2.Dot(new Vector2(crosser.Position.X, crosser.Position.Z) - deck.Start, along) > deck.Length + 1.5f);

            for (int step = 0; step < 360; step++)
            {
                crosser.Step(1f / 60f, -along, sprint: false, baseSpeedMps: 6f);
                if (Vector2.Dot(new Vector2(crosser.Position.X, crosser.Position.Z) - deck.Start, along) < -1.5f)
                    break;
            }
            Assert.True(Vector2.Dot(new Vector2(crosser.Position.X, crosser.Position.Z) - deck.Start, along) < -1.0f);
        }

        // No scattered plant (tree/rock) may grow on or across a bridge deck and its entrances.
        var scatter = VegetationScatter.Generate(world, field);
        foreach (var deck in field.Bridges)
        {
            Assert.DoesNotContain(scatter, p => p.Layer != ScatterLayer.Floating && deck.IsNear(p.Position.X, p.Position.Y, 2.4f));
        }
    }

    [Fact]
    public void Lake_shore_never_traps_the_player_between_entering_and_exiting()
    {
        string r16 = Path.Combine(Root, "Content", "World", "terrain_height.r16");
        string meta = Path.Combine(Root, "Content", "World", "terrain_height.json");
        if (!File.Exists(r16) || !File.Exists(meta))
            return;

        var terrainData = HeightfieldReader.Read(r16, meta);
        var world = ReadWorld(terrainData);
        var field = new TerrainField(world);
        var wading = new WaterWadingRules(0.9f);
        var spatial = new SpatialHashGrid();

        // Walk into creek_pool from 24 directions around its perimeter, then turn around and walk back out.
        var center = new Vector2(266f, 264f);
        for (int i = 0; i < 24; i++)
        {
            float angle = i * MathHelper.TwoPi / 24f;
            var outward = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var start = center + outward * 19f;
            if (wading.Blocks(field.GetBlockingWaterDepth(start.X, start.Y)))
                continue;

            var walker = new KinematicController(field, spatial, new Vector3(start.X, 0f, start.Y)) { Wading = wading };
            for (int step = 0; step < 150; step++)
                walker.Step(1f / 60f, -outward, sprint: false, baseSpeedMps: 6f);

            var atEdge = new Vector2(walker.Position.X, walker.Position.Z);

            for (int step = 0; step < 150; step++)
                walker.Step(1f / 60f, outward, sprint: false, baseSpeedMps: 6f);

            var escaped = new Vector2(walker.Position.X, walker.Position.Z);
            float retreated = Vector2.Dot(escaped - atEdge, outward);
            Assert.True(retreated > 3.0f,
                $"Trapped at creek_pool angle {MathHelper.ToDegrees(angle):F0} deg: edge=({atEdge.X:F1},{atEdge.Y:F1}), after exit=({escaped.X:F1},{escaped.Y:F1}), retreated={retreated:F2} m.");
        }
    }

    [Fact]
    public void Player_can_wade_into_creek_pool_and_experience_water()
    {
        string r16 = Path.Combine(Root, "Content", "World", "terrain_height.r16");
        string meta = Path.Combine(Root, "Content", "World", "terrain_height.json");
        if (!File.Exists(r16) || !File.Exists(meta))
            return;

        var terrainData = HeightfieldReader.Read(r16, meta);
        var world = ReadWorld(terrainData);
        var field = new TerrainField(world);
        var wading = new WaterWadingRules(0.9f);
        var spatial = new SpatialHashGrid();

        // From dry bank into the creek pool
        var bankPoint = new Vector3(282f, 0f, 266f);
        var walker = new KinematicController(field, spatial, bankPoint) { Wading = wading };
        var inward = new Vector2(-1f, 0f);

        bool enteredWater = false;
        float maxDepthEncountered = 0f;

        for (int step = 0; step < 120; step++)
        {
            walker.Step(1f / 60f, inward, sprint: false, baseSpeedMps: 4.5f);
            float depth = field.GetWaterDepth(walker.Position.X, walker.Position.Z);
            maxDepthEncountered = MathF.Max(maxDepthEncountered, depth);
            if (depth > 0.10f)
                enteredWater = true;
        }

        Assert.True(enteredWater, $"Walker failed to enter water from bank; max depth reached was {maxDepthEncountered:F2} m.");
        Assert.True(maxDepthEncountered >= 0.40f, $"Walker did not advance into wading depth; reached {maxDepthEncountered:F2} m.");
    }

    [Fact]
    public void World_map_layout_geometry_and_travel_button_are_valid()
    {
        var world = ReadWorld();
        var chart = AmazoniaSombria.Client.UI.Screens.WorldMapScreenLayout.Chart(world.Width, world.Depth);
        var area = AmazoniaSombria.Client.UI.Screens.WorldMapScreenLayout.ChartArea;
        Assert.True(chart.Area.Width > 0 && chart.Area.Height > 0);
        Assert.True(area.Contains(chart.Area), "The chart must fit inside its area.");
        // Never stretched: the chart keeps the world's own aspect ratio (within one pixel of rounding).
        Assert.Equal(world.Width / world.Depth, chart.Area.Width / (float)chart.Area.Height, 2);

        var btnRect = AmazoniaSombria.Client.UI.Screens.WorldMapScreenLayout.TravelButton;
        Assert.True(btnRect.Width > 0 && btnRect.Height > 0);
        Assert.True(AmazoniaSombria.Client.UI.Screens.WorldMapScreenLayout.RegionCard.Contains(btnRect), "Travel button belongs to the region card.");
        Assert.False(btnRect.Intersects(chart.Area), "Travel button must not cover the chart.");
    }
}
