using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class WorldModelTests
{
    private static readonly WaterWadingRules Wading = new(MaxWadeDepthMeters: 0.9f);

    [Fact]
    public void Wading_blocks_only_at_the_depth_limit()
    {
        Assert.False(Wading.Blocks(0f));
        Assert.False(Wading.Blocks(0.89f));
        Assert.True(Wading.Blocks(0.9f));
    }

    [Fact]
    public void Wading_rules_come_from_balance_constants()
    {
        var constants = new Dictionary<string, BalanceConstantDefinition>
        {
            [WaterWadingRules.MaxDepthKey] = new(WaterWadingRules.MaxDepthKey, 0.9f, "meters", ""),
        };
        Assert.Equal(Wading, WaterWadingRules.FromBalance(constants));
        Assert.Null(WaterWadingRules.FromBalance(new Dictionary<string, BalanceConstantDefinition>()));
    }

    [Fact]
    public void Controller_keeps_full_speed_in_shallow_water_and_is_stopped_by_deep_water()
    {
        // Dry for x < 5, shallow (0.45 m) for 5 <= x < 10, deep (2 m) from x = 10.
        var terrain = new SteppedWaterTerrain();
        var dry = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(1f, 0f, 0f)) { Wading = Wading };
        var wet = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(6f, 0f, 0f)) { Wading = Wading };
        dry.Step(0.1f, new Vector2(0f, 1f), sprint: false, baseSpeedMps: 6f);
        wet.Step(0.1f, new Vector2(0f, 1f), sprint: false, baseSpeedMps: 6f);
        Assert.Equal(0.6f, dry.Position.Z, 3);
        Assert.Equal(0.6f, wet.Position.Z, 3);

        var walker = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(9.5f, 0f, 0f)) { Wading = Wading };
        for (int i = 0; i < 30; i++)
            walker.Step(1f / 60f, new Vector2(1f, 0.2f), sprint: false, baseSpeedMps: 6f);
        Assert.True(walker.Position.X < 10f, "deep water must block like a wall");
        Assert.True(walker.Position.Z > 0.1f, "the walker slides along the bank");
    }

    [Fact]
    public void Water_surface_grid_covers_pools_and_rivers()
    {
        var pool = new WaterBodyLayout("zone", new WorldShape("pool", [new(2, 2), new(6, 2), new(6, 6), new(2, 6)]), -1f, 0.5f);
        var river = new RiverLayout("river", [new RiverPoint(new Vector2(10, 0), 3f, 4f), new RiverPoint(new Vector2(10, 20), 1f, 4f)]);
        var grid = WaterSurfaceGrid.Build(20, 20, [pool], [river]);

        Assert.Equal(-1f, grid.SurfaceAt(4f, 4f));
        Assert.Null(grid.SurfaceAt(0.5f, 0.5f));
        Assert.Equal(2f, grid.SurfaceAt(10.2f, 10.5f)!.Value, 1); // surface interpolated along the river
        Assert.Null(grid.SurfaceAt(14.5f, 10.5f)); // outside the 4 m wide channel
    }

    [Fact]
    public void Heightfield_interpolates_between_samples()
    {
        var field = new Heightfield(2, 2, 1f, [0f, 2f, 4f, 6f]);
        Assert.Equal(3f, field.GetHeight(0.5f, 0.5f), 3);
        Assert.Equal(1f, field.WidthMeters);
        var n = field.GetNormal(0.5f, 0.5f);
        Assert.True(n.X < 0f && n.Z < 0f && n.Y > 0f); // rising towards +x and +z
    }

    [Fact]
    public void Region_map_finds_the_region_of_a_point()
    {
        var map = new RegionMap([
            new RegionLayout("master_clearing", 1, new WorldRect(160, 160, 160, 160)),
            new RegionLayout("jaguar_village", 2, new WorldRect(0, 320, 320, 160)),
        ]);
        Assert.Equal("master_clearing", map.ZoneAt(240, 240));
        Assert.Equal("jaguar_village", map.ZoneAt(10, 400));
        Assert.Null(map.ZoneAt(500, 10));
    }

    [Fact]
    public void Development_override_opens_every_zone_without_touching_the_saved_progression()
    {
        var seals = new AmazoniaSombria.Core.Missions.RootSealSet(TestGameDataFactory.CreateDefault());
        Assert.False(seals.IsZoneUnlocked("zona_mata_densa"));
        int saved = seals.UnlockedZones.Count;

        seals.AllZonesOpenForDevelopment = true;

        Assert.True(seals.IsZoneUnlocked("zona_mata_densa"));
        Assert.Equal(saved, seals.UnlockedZones.Count); // the save never records the override
    }

    [Fact]
    public void World_shape_contains_points_inside_its_outline()
    {
        var triangle = new WorldShape("t", [new(0, 0), new(10, 0), new(0, 10)]);
        Assert.True(triangle.Contains(2, 2));
        Assert.False(triangle.Contains(8, 8));
    }

    [Fact]
    public void Water_surface_does_not_slow_the_controller()
    {
        var terrain = new SteppedWaterTerrain { WaterIsSurface = true };
        var wet = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(6f, 0f, 0f), surfaceSpeed: SurfaceSpeedProfile.Default)
        {
            Wading = Wading,
        };
        wet.Step(0.1f, new Vector2(0f, 1f), sprint: false, baseSpeedMps: 6f);
        Assert.Equal(0.6f, wet.Position.Z, 3);
        Assert.Equal(1f, wet.SurfaceSpeedMultiplier, 3);
    }

    [Fact]
    public void A_flood_never_closes_a_route_because_blocking_ignores_the_season()
    {
        // Current depth 2 m everywhere past x = 5 (Cheia), base depth only 0.45 m: still wadeable.
        var terrain = new SteppedWaterTerrain { FloodedDepth = 2f };
        var walker = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(4.5f, 0f, 0f)) { Wading = Wading };
        for (int i = 0; i < 30; i++)
            walker.Step(1f / 60f, new Vector2(1f, 0f), sprint: false, baseSpeedMps: 6f);
        Assert.True(walker.Position.X > 5.5f, "the flood slows the walker but must not wall the route off");
    }

    [Fact]
    public void Flood_band_carries_the_surface_past_the_outline_without_overriding_authored_water()
    {
        var pool = new WaterBodyLayout("zone", new WorldShape("pool", [new(10, 10), new(20, 10), new(20, 20), new(10, 20)]), 1f, 0.5f);
        var river = new RiverLayout("river", [new RiverPoint(new Vector2(24, 0), 3f, 2f), new RiverPoint(new Vector2(24, 40), 3f, 2f)]);
        var plain = WaterSurfaceGrid.Build(40, 40, [pool], [river]);
        var flooding = WaterSurfaceGrid.Build(40, 40, [pool], [river], reachMeters: 5f);

        Assert.Null(plain.SurfaceAt(7.5f, 15.5f));
        Assert.Equal(1f, flooding.SurfaceAt(7.5f, 15.5f)); // 2.5 m west of the pool: inside its flood band
        Assert.Equal(1f, flooding.SurfaceAt(19.5f, 15.5f)); // inside the pool and the river band: the band never raises authored water
        Assert.Equal(3f, flooding.SurfaceAt(21.5f, 15.5f)); // between the two bands the higher surface wins
        Assert.Null(flooding.SurfaceAt(2.5f, 15.5f));
    }

    [Fact]
    public void Live_ground_layer_can_be_centred_on_a_world_that_starts_at_the_origin()
    {
        // The Tiled world spans 0..640 x 0..480: the grid is centred on it, not on (0, 0).
        var state = new SurfaceState(320f, SurfaceDecayProfile.Default, centreX: 320f, centreZ: 240f);
        state.Deposit(SurfaceChannel.Trample, 600f, 450f, 0.8f, 1f);
        Assert.True(state.Sample(SurfaceChannel.Trample, 600f, 450f) > 0.5f);
        Assert.Equal(0f, state.Sample(SurfaceChannel.Trample, -300f, -200f));
    }

    [Fact]
    public void Controller_can_enter_and_exit_steep_lake_shore_without_getting_trapped()
    {
        // Dry flat bank for x <= 10, steep 52-degree shore rim for 10 < x < 11.4, deep water (>= 0.9 m) for x >= 11.4.
        var terrain = new SteepLakeShoreTerrain();
        var walker = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(8.5f, 0f, 0f)) { Wading = Wading };

        // Walk into the lake until stopped by deep water.
        for (int i = 0; i < 60; i++)
            walker.Step(1f / 60f, new Vector2(1f, 0f), sprint: false, baseSpeedMps: 6f);

        Assert.True(walker.Position.X > 10.2f, $"Expected walker to reach the shallow rim, got X={walker.Position.X:F2}.");
        Assert.True(walker.Position.X < 11.5f, $"Deep water must still block entry, got X={walker.Position.X:F2}.");

        // Turn around and walk straight back onto the dry flat bank.
        for (int i = 0; i < 60; i++)
            walker.Step(1f / 60f, new Vector2(-1f, 0f), sprint: false, baseSpeedMps: 6f);

        Assert.True(walker.Position.X < 8.5f, $"Walker got stuck at the lake edge at X={walker.Position.X:F2}.");
        Assert.False(walker.IsOnSteepSlope);
    }

    [Fact]
    public void Controller_slides_smoothly_along_diagonal_deep_water_shore_and_elevated_bridge_railing()
    {
        // Diagonal shoreline: deep water where x + z >= 20. Walking pure +X must slide along (-1, +1) -> (+X, -Z).
        var diagShore = new DiagonalWaterTerrain();
        var walker = new KinematicController(diagShore, new SpatialHashGrid(), new Vector3(9.5f, 0f, 9.5f)) { Wading = Wading };
        for (int i = 0; i < 60; i++)
            walker.Step(1f / 60f, new Vector2(1f, 0f), sprint: false, baseSpeedMps: 6f);

        Assert.True(walker.Position.X + walker.Position.Z < 20.05f, "Must not enter deep diagonal water.");
        Assert.True(walker.Position.X > 11.5f && walker.Position.Z < 8.0f,
            $"Expected tangential slide along diagonal shore, ended at ({walker.Position.X:F2}, {walker.Position.Z:F2}).");

        // Elevated bridge deck over shallow ground: walking sideways off an elevated span must not clip through the railing.
        var bridgeTerrain = new ElevatedDeckTerrain();
        var onBridge = new KinematicController(bridgeTerrain, new SpatialHashGrid(), new Vector3(0f, 3f, 0f)) { Wading = Wading };
        for (int i = 0; i < 60; i++)
            onBridge.Step(1f / 60f, new Vector2(0.8f, 0.6f), sprint: false, baseSpeedMps: 6f);

        Assert.True(MathF.Abs(onBridge.Position.X) <= 1.6f + 1e-3f,
            $"Clipped sideways off elevated bridge deck to X={onBridge.Position.X:F2}.");
        Assert.True(onBridge.Position.Z > 2.0f,
            $"Expected forward slide along bridge railing, got Z={onBridge.Position.Z:F2}.");
    }

    [Fact]
    public void Steep_dry_cliff_remains_unclimbable()
    {
        var cliff = new DryCliffTerrain();
        var walker = new KinematicController(cliff, new SpatialHashGrid(), new Vector3(5f, 0f, 0f)) { Wading = Wading };
        for (int i = 0; i < 90; i++)
            walker.Step(1f / 60f, new Vector2(1f, 0f), sprint: false, baseSpeedMps: 6f);

        Assert.True(walker.Position.X < 10.5f, $"Actor climbed a 60-degree dry cliff to X={walker.Position.X:F2}.");
    }

    private sealed class SteppedWaterTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public bool WaterIsSurface { get; init; }
        public float? FloodedDepth { get; init; }
        public float GetWaterDepth(float x, float z) => FloodedDepth is { } flood && x >= 5f ? flood : GetBlockingWaterDepth(x, z);
        public float GetBlockingWaterDepth(float x, float z) => x >= 10f ? 2f : x >= 5f ? 0.45f : 0f;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) =>
            WaterIsSurface && GetWaterDepth(position.X, position.Z) > 0f ? SurfaceMaterial.Water : SurfaceMaterial.ForestFloor;
    }

    private sealed class SteepLakeShoreTerrain : ITerrainQuery
    {
        private const float SurfaceY = -0.3f;
        public float WaterLevelY => SurfaceY;
        public float WorldHalfSize => 100f;

        public float GetHeight(float x, float z) => x <= 10f ? 0f : -MathF.Min(2.4f, (x - 10f) * 1.28f); // ~52 deg slope

        public Vector3 GetNormal(float x, float z)
        {
            if (x <= 10f || x >= 11.875f)
                return Vector3.Up;
            return Vector3.Normalize(new Vector3(1.28f, 1f, 0f)); // downhill points +X into deep lake
        }

        public float GetWaterDepth(float x, float z) => MathF.Max(0f, SurfaceY - GetHeight(x, z));
        public float GetBlockingWaterDepth(float x, float z) => GetWaterDepth(x, z);
        public SurfaceMaterial GetSurfaceAt(Vector3 position) =>
            GetWaterDepth(position.X, position.Z) > 0.02f ? SurfaceMaterial.ShallowWater : SurfaceMaterial.ForestFloor;
    }

    private sealed class DiagonalWaterTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public float GetWaterDepth(float x, float z) => x + z >= 20f ? 2f : 0f;
        public float GetBlockingWaterDepth(float x, float z) => GetWaterDepth(x, z);
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }

    private sealed class ElevatedDeckTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => MathF.Abs(x) <= 1.6f ? 3f : 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public float GetWaterDepth(float x, float z) => 0f;
        public float GetBlockingWaterDepth(float x, float z) => 0f;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) =>
            MathF.Abs(x: position.X) <= 1.6f ? SurfaceMaterial.Wood : SurfaceMaterial.ForestFloor;
    }

    private sealed class DryCliffTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => x <= 10f ? 0f : (x - 10f) * 1.732f; // 60 deg climb
        public Vector3 GetNormal(float x, float z) =>
            x <= 10f ? Vector3.Up : Vector3.Normalize(new Vector3(-1.732f, 1f, 0f)); // downhill points -X
        public float GetWaterDepth(float x, float z) => 0f;
        public float GetBlockingWaterDepth(float x, float z) => 0f;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.Stone;
    }
}
