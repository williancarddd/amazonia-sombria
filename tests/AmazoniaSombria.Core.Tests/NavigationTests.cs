using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Navigation;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>Global NavGrid, A*, snapping, Root Seals and enemy path steering (§8.9, V09).</summary>
public sealed class NavigationTests
{
    private static readonly WaterWadingRules Wading = new(MaxWadeDepthMeters: 0.9f);

    /// <summary>A rock wall from z = 0 to z = 30 at x ∈ [20, 21], 4 m tall.</summary>
    private static SpatialHashGrid WallAcross()
    {
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(20f, -1f, 0f), new Vector3(21f, 4f, 30f)));
        return spatial;
    }

    private static NavigationService WorldNavigation(ITerrainQuery terrain, ISpatialQuery spatial,
        IReadOnlyList<RootSealPlacement>? seals = null, Func<string, bool>? unlocked = null) =>
        NavigationService.CreateForWorld(terrain, spatial, Wading, seals ?? Array.Empty<RootSealPlacement>(),
            unlocked ?? (_ => false), agentRadiusMeters: 0.45f);

    [Fact]
    public void World_grid_is_compact_and_rasterizes_only_the_blocks_an_agent_touches()
    {
        var terrain = new FlatTerrain(halfSize: 320f); // 640 × 640 m → 1280 × 1280 cells at 0.5 m
        var nav = WorldNavigation(terrain, WallAcross());

        Assert.Equal(1280, nav.Grid.Width);
        Assert.Equal(0, nav.Grid.FilledChunkCount);

        var path = new List<Vector3>();
        Assert.True(nav.TryFindPath(new Vector3(10f, 0f, 10f), new Vector3(14f, 0f, 12f), path));
        Assert.InRange(nav.Grid.FilledChunkCount, 1, 12);
    }

    [Fact]
    public void Warm_up_fills_the_blocks_nearest_the_player_first_within_its_budget()
    {
        var nav = WorldNavigation(new FlatTerrain(halfSize: 320f), new SpatialHashGrid());
        var grid = nav.Grid;
        var player = new Vector3(100f, 0f, 100f);

        Assert.Equal(2, grid.WarmUp(player, radiusMeters: 20f, maxBlocks: 2));
        Assert.Equal(2, grid.FilledChunkCount);

        // Keep warming until the 20 m disc (rings of 8 m blocks) is done, then nothing more is filled.
        int total = 2;
        for (int i = 0; i < 100; i++)
            total += grid.WarmUp(player, 20f, 2);
        Assert.Equal(49, total); // rings 0..3 around the centre block: 7 × 7
        Assert.Equal(0, grid.WarmUp(player, 20f, 2));
    }

    [Fact]
    public void Fill_around_rasterizes_the_whole_disc_at_once()
    {
        var nav = WorldNavigation(new FlatTerrain(halfSize: 320f), new SpatialHashGrid());
        var grid = nav.Grid;
        var player = new Vector3(100f, 0f, 100f);

        int filled = grid.FillAround(player, radiusMeters: 40f);
        Assert.InRange(filled, 80, 121); // the 8 m blocks overlapping a 40 m disc
        Assert.Equal(filled, grid.FilledChunkCount);
        Assert.Equal(0, grid.FillAround(player, 40f));

        // Planning anywhere inside the disc needs no further block.
        var path = new List<Vector3>();
        Assert.True(nav.TryFindPath(player + new Vector3(-30f, 0f, 0f), player + new Vector3(25f, 0f, 20f), path));
        Assert.Equal(filled, grid.FilledChunkCount);
    }

    [Fact]
    public void A_changed_static_blocker_rerasterizes_the_blocks_it_touches()
    {
        // W4 review: a felled tree must open its cells, a regrown one close them again.
        var spatial = new SpatialHashGrid();
        var trunk = new BoundingBox(new Vector3(29.5f, 0f, 29.5f), new Vector3(30.5f, 4f, 30.5f));
        int handle = spatial.AddStaticBlocker(trunk);
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), spatial);
        using var subscription = spatial.SubscribeBlockerChanges(box => nav.InvalidateStaticBlocker(box));
        var centre = nav.Grid.WorldToCell(new Vector3(30f, 0f, 30f));
        var edge = nav.Grid.WorldToCell(new Vector3(30.75f, 0f, 30f)); // inside the 0.45 m clearance of the full trunk

        Assert.False(nav.Grid.IsWalkable(centre));
        Assert.False(nav.Grid.IsWalkable(edge));

        spatial.SetBlockerEnabled(handle, false); // felled
        Assert.True(nav.Grid.IsWalkable(centre));

        spatial.SetBlockerEnabled(handle, true); // regrown as a sapling, then resized
        Assert.False(nav.Grid.IsWalkable(centre));
        spatial.ReplaceBlocker(handle, new BoundingBox(new Vector3(29.9f, 0f, 29.9f), new Vector3(30.1f, 1f, 30.1f)));
        Assert.False(nav.Grid.IsWalkable(centre));
        Assert.True(nav.Grid.IsWalkable(edge));

        // A grid without a source has nothing to re-rasterize from.
        Assert.Equal(0, new NavGrid(10, 10).InvalidateArea(0f, 0f, 5f, 5f));
    }

    [Fact]
    public void A_boss_plans_on_its_own_clearance_and_never_through_a_gap_it_cannot_pass()
    {
        // Two rocks 1.4 m apart: a 0.45 m enemy fits through, a 0.95 m boss does not (W4 review).
        var terrain = new FlatTerrain(halfSize: 60f);
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(20f, -1f, 0f), new Vector3(21f, 4f, 29.3f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(20f, -1f, 30.7f), new Vector3(21f, 4f, 60f)));
        var enemyNav = WorldNavigation(terrain, spatial);
        var bossNav = NavigationService.CreateForWorld(terrain, spatial, Wading, Array.Empty<RootSealPlacement>(), _ => false,
            agentRadiusMeters: 0.95f);
        var from = new Vector3(15f, 0f, 30f);
        var to = new Vector3(26f, 0f, 30f);

        Assert.True(enemyNav.IsDirectlyWalkable(from, to));
        Assert.False(bossNav.IsDirectlyWalkable(from, to));
        Assert.False(bossNav.TryFindPath(from, to, new List<Vector3>()));
        Assert.Equal(0.95f, bossNav.AgentRadiusMeters);
    }

    [Fact]
    public void Path_followers_spawned_together_spread_their_replans_over_the_interval()
    {
        const float interval = 0.4f;
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), WallAcross());
        var followers = Enumerable.Range(0, 8)
            .Select(i => new PathFollower(nav, interval, 0.4f, PathFollower.PhaseOffsetFor(i, interval)))
            .ToArray();
        Assert.All(followers, f => Assert.InRange(f.PhaseOffsetSeconds, 0f, interval - 1e-6f));

        // Everyone plans on the first step; the second plans must land on different steps.
        var secondPlanStep = new int[followers.Length];
        for (int step = 0; step < 60; step++)
        {
            for (int i = 0; i < followers.Length; i++)
            {
                followers[i].Steer(new Vector3(15f, 0f, 10f), new Vector3(26f, 0f, 10f), 1f / 60f);
                if (followers[i].PlanCount == 2 && secondPlanStep[i] == 0)
                    secondPlanStep[i] = step;
            }
        }
        Assert.All(secondPlanStep, step => Assert.True(step > 0));
        Assert.True(secondPlanStep.Distinct().Count() >= 6, string.Join(",", secondPlanStep));
    }

    [Fact]
    public void A_goal_jump_inside_the_failure_backoff_never_searches_again()
    {
        // W4 review: a target running about an unreachable pocket used to force a failing search on every 4 m jump.
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 28f), new Vector3(40f, 4f, 29f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 39f), new Vector3(40f, 4f, 40f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 28f), new Vector3(29f, 4f, 40f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(39f, -1f, 28f), new Vector3(40f, 4f, 40f)));
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), spatial);
        var follower = new PathFollower(nav, replanIntervalSeconds: 0.4f, waypointReachMeters: 0.4f);
        var pos = new Vector3(10f, 0f, 34f);

        follower.Steer(pos, new Vector3(31f, 0f, 31f), 0.01f);
        Assert.Equal(1, follower.SearchCount);

        // The target moves 6 m inside the pocket during the backoff: no new plan at all.
        follower.Steer(pos, new Vector3(37f, 0f, 31f), 0.1f);
        follower.Steer(pos, new Vector3(37f, 0f, 37f), 0.1f);
        Assert.Equal(1, follower.PlanCount);

        // Backoff over: the goal is next to a failed one is not searched again; a new goal far away is.
        follower.Steer(pos, new Vector3(31.5f, 0f, 31.5f), 1.5f);
        Assert.Equal(2, follower.PlanCount);
        Assert.Equal(1, follower.SearchCount);
        follower.Steer(pos, new Vector3(37f, 0f, 37f), 1.7f);
        Assert.Equal(3, follower.PlanCount);
        Assert.Equal(2, follower.SearchCount);

        // Reset (teleport, respawn) forgets the failures.
        follower.Reset();
        follower.Steer(pos, new Vector3(31f, 0f, 31f), 0.01f);
        Assert.Equal(3, follower.SearchCount);
    }

    [Fact]
    public void A_still_goal_that_failed_once_is_searched_again_once_the_failure_expires()
    {
        // R2-B review S1: a skipped search used to renew the memory, so a still goal (home, a standing player) that
        // failed once was never searched again.
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 28f), new Vector3(40f, 4f, 29f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 39f), new Vector3(40f, 4f, 40f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 28f), new Vector3(29f, 4f, 40f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(39f, -1f, 28f), new Vector3(40f, 4f, 40f)));
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), spatial);
        const float interval = 0.4f;
        var follower = new PathFollower(nav, replanIntervalSeconds: interval, waypointReachMeters: 0.4f);
        var pos = new Vector3(10f, 0f, 34f);
        var goal = new Vector3(34f, 0f, 34f);

        follower.Steer(pos, goal, 0.01f);
        Assert.Equal(1, follower.SearchCount);

        // Steer at the same still goal for longer than the memory lasts: exactly one more search, once it expires.
        float memory = interval * PathFollower.FailedGoalMemoryIntervals;
        for (float t = 0f; t < memory + interval * PathFollower.FailedPlanBackoff * 1.5f; t += 0.05f)
            follower.Steer(pos, goal, 0.05f);
        Assert.Equal(2, follower.SearchCount);
    }

    [Fact]
    public void A_star_routes_around_a_wall_and_reuses_its_workspace()
    {
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), WallAcross());
        var start = new Vector3(15f, 0f, 10f);
        var goal = new Vector3(26f, 0f, 10f);

        Assert.False(nav.IsDirectlyWalkable(start, goal));
        var first = new List<Vector3>();
        Assert.True(nav.TryFindPath(start, goal, first));
        Assert.True(first.Count >= 3);
        Assert.Contains(first, p => p.Z > 30f); // the only way is past the wall's end

        var second = new List<Vector3>();
        Assert.True(nav.TryFindPath(start, goal, second));
        Assert.Equal(first, second);
    }

    [Fact]
    public void A_goal_flush_against_a_blocker_still_gets_a_route()
    {
        // R2-07: the goal 0.42 m from the wall face lies inside the inflated clearance.
        var terrain = new FlatTerrain(halfSize: 60f);
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(10f, -1f, 0f), new Vector3(11f, 4f, 6f)));
        var start = new Vector3(4f, 0f, 3f);

        for (int i = 0; i < 12; i++)
        {
            var goal = new Vector3(11.42f, 0f, 2.5f + i * 0.27f);
            var route = GroundRoutePlanner.Find(start, goal, 0.45f, terrain, spatial, Wading);
            Assert.NotEmpty(route);
        }
    }

    [Fact]
    public void Closed_root_seal_blocks_the_passage_until_it_opens()
    {
        var terrain = new FlatTerrain(halfSize: 40f);
        var spatial = new SpatialHashGrid();
        // Two walls leave a 4 m gap at z ∈ [18, 22]; the seal closes the gap and is also a spatial blocker.
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(20f, -1f, -1f), new Vector3(21f, 4f, 18f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(20f, -1f, 22f), new Vector3(21f, 4f, 81f)));
        var sealRect = new WorldRect(20f, 18f, 1f, 4f);
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(20f, -60f, 18f), new Vector3(21f, 60f, 22f)));
        var seals = new[] { new RootSealPlacement("thorn_village", sealRect) };
        var nav = WorldNavigation(terrain, spatial, seals);

        var start = new Vector3(10f, 0f, 20f);
        var goal = new Vector3(30f, 0f, 20f);
        var path = new List<Vector3>();
        Assert.False(nav.TryFindPath(start, goal, path));
        Assert.Contains("thorn_village", nav.Grid.ClosedRootSeals);

        // The static layer never baked the seal box in, so opening the overlay opens the passage.
        Assert.True(nav.OpenRootSeal("thorn_village"));
        Assert.True(nav.TryFindPath(start, goal, path));
        Assert.True(nav.IsDirectlyWalkable(start, goal));
    }

    [Fact]
    public void Already_open_zones_register_no_seal()
    {
        var seals = new[] { new RootSealPlacement("thorn_village", new WorldRect(20f, 18f, 1f, 4f)) };
        var nav = WorldNavigation(new FlatTerrain(halfSize: 40f), new SpatialHashGrid(), seals, unlocked: _ => true);
        Assert.Empty(nav.Grid.ClosedRootSeals);
    }

    [Fact]
    public void A_zone_sealed_at_two_passages_keeps_both_closed_and_opens_both()
    {
        var seals = new[]
        {
            new RootSealPlacement("water_quarry", new WorldRect(10f, 10f, 4f, 1f)),
            new RootSealPlacement("water_quarry", new WorldRect(30f, 30f, 1f, 4f)),
        };
        var nav = WorldNavigation(new FlatTerrain(halfSize: 40f), new SpatialHashGrid(), seals);
        var grid = nav.Grid;
        Assert.True(grid.IsSealed(grid.WorldToCell(new Vector3(12f, 0f, 10.5f))));
        Assert.True(grid.IsSealed(grid.WorldToCell(new Vector3(30.5f, 0f, 32f))));

        Assert.True(nav.OpenRootSeal("water_quarry"));
        Assert.False(grid.IsSealed(grid.WorldToCell(new Vector3(12f, 0f, 10.5f))));
        Assert.False(grid.IsSealed(grid.WorldToCell(new Vector3(30.5f, 0f, 32f))));
    }

    [Fact]
    public void Overlapping_seals_keep_shared_cells_closed_until_both_open()
    {
        var grid = new NavGrid(10, 10, cellSizeMeters: 1f);
        grid.RegisterRootSeal("a", [new NavCell(4, 4), new NavCell(5, 4)]);
        grid.RegisterRootSeal("b", [new NavCell(5, 4)]);

        Assert.True(grid.OpenRootSeal("a"));
        Assert.True(grid.IsWalkable(new NavCell(4, 4)));
        Assert.False(grid.IsWalkable(new NavCell(5, 4)));
        Assert.True(grid.OpenRootSeal("b"));
        Assert.True(grid.IsWalkable(new NavCell(5, 4)));
        Assert.False(grid.OpenRootSeal("b"));
    }

    [Fact]
    public void Walkability_rule_blocks_deep_water_cliffs_railings_and_the_world_margin()
    {
        var terrain = new RuleTerrain();
        var nav = NavigationService.CreateForWorld(terrain, new SpatialHashGrid(), Wading,
            Array.Empty<RootSealPlacement>(), _ => false, agentRadiusMeters: 0.45f);
        var grid = nav.Grid;

        bool Walkable(float x, float z) => grid.IsWalkable(grid.WorldToCell(new Vector3(x, 0f, z)));

        Assert.True(Walkable(10f, 10f));
        Assert.False(Walkable(30f, 10f));   // deep water (x ≥ 28)
        Assert.True(Walkable(26f, 10f));    // shallow water wades
        Assert.False(Walkable(10f, 30f));   // 60 degree cliff (z ≥ 28)
        Assert.False(Walkable(40.25f, 10f)); // beside the railing at x = 40
        Assert.False(Walkable(1f, 10f));    // inside the 2 m world margin
    }

    [Fact]
    public void Flood_fill_reaches_the_far_side_only_through_open_passages()
    {
        var grid = new NavGrid(12, 12, cellSizeMeters: 1f);
        for (int z = 0; z < 12; z++)
            grid.SetBlocked(5, z, true);
        Assert.False(grid.FloodFill(new NavCell(1, 6)).Contains(new NavCell(9, 6)));

        grid.SetBlocked(5, 6, false);
        var reach = grid.FloodFill(new NavCell(1, 6));
        Assert.True(reach.Contains(new NavCell(9, 6)));
        Assert.True(reach.ContainsNear(new NavCell(5, 0), radiusCells: 1));
    }

    [Fact]
    public void Path_follower_walks_straight_when_clear_and_routes_when_blocked()
    {
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), WallAcross());
        var follower = new PathFollower(nav, replanIntervalSeconds: 0.4f, waypointReachMeters: 0.4f);

        var clear = follower.Steer(new Vector3(5f, 0f, 10f), new Vector3(15f, 0f, 10f), 0.016f);
        Assert.False(follower.IsFollowingRoute);
        Assert.True(clear.X > 0.99f);

        follower.Reset();
        var around = follower.Steer(new Vector3(15f, 0f, 10f), new Vector3(26f, 0f, 10f), 0.016f);
        Assert.True(follower.IsFollowingRoute);
        Assert.True(around.Z > 0.5f, $"Expected to head for the wall's end (+Z), got {around}.");
    }

    [Fact]
    public void Path_follower_replans_on_its_interval_and_when_the_goal_jumps()
    {
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), WallAcross());
        var follower = new PathFollower(nav, replanIntervalSeconds: 0.4f, waypointReachMeters: 0.4f);
        var pos = new Vector3(5f, 0f, 10f);

        follower.Steer(pos, new Vector3(10f, 0f, 10f), 0.1f);
        follower.Steer(pos, new Vector3(10.5f, 0f, 10f), 0.1f);
        Assert.Equal(1, follower.PlanCount);
        follower.Steer(pos, new Vector3(10.5f, 0f, 10f), 0.35f);
        Assert.Equal(2, follower.PlanCount);
        follower.Steer(pos, new Vector3(10.5f, 0f, 20f), 0.01f);
        Assert.Equal(3, follower.PlanCount);
    }

    [Fact]
    public void Path_follower_backs_off_after_a_failed_search()
    {
        // The goal sits in a closed pocket: no route exists, so the follower must not search again every interval.
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 28f), new Vector3(40f, 4f, 29f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 39f), new Vector3(40f, 4f, 40f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(28f, -1f, 28f), new Vector3(29f, 4f, 40f)));
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(39f, -1f, 28f), new Vector3(40f, 4f, 40f)));
        var nav = WorldNavigation(new FlatTerrain(halfSize: 60f), spatial);
        var follower = new PathFollower(nav, replanIntervalSeconds: 0.4f, waypointReachMeters: 0.4f);
        var pos = new Vector3(10f, 0f, 34f);
        var goal = new Vector3(34f, 0f, 34f);

        follower.Steer(pos, goal, 0.01f);
        Assert.Equal(1, follower.PlanCount);
        Assert.False(follower.IsFollowingRoute);
        follower.Steer(pos, goal, 0.5f);
        follower.Steer(pos, goal, 0.5f);
        Assert.Equal(1, follower.PlanCount);
        follower.Steer(pos, goal, 0.7f);
        Assert.Equal(2, follower.PlanCount);
    }

    [Fact]
    public void Provoked_enemy_behind_a_wall_walks_around_it_instead_of_pushing_into_it()
    {
        var terrain = new FlatTerrain(halfSize: 60f);
        var spatial = WallAcross();
        var player = new Actor("player", Faction.Player, new Vector3(26f, 0f, 10f)) { Health = new HealthComponent(100f) };

        float RunChase(bool withNavigation)
        {
            var self = new Actor("touched_shade", Faction.Hostile, new Vector3(15f, 0f, 10f), radiusMeters: 0.45f)
            {
                Health = new HealthComponent(60f),
            };
            var ctx = new EnemyBrainContext(self, self.Position, AiTestKit.Melee, AiTestKit.Tuning)
            {
                Target = player,
                AttackRangeMeters = 1.8f,
                LeashRadiusMeters = 60f,
                Navigator = withNavigation ? new PathFollower(WorldNavigation(terrain, spatial), 0.4f, 0.4f) : null,
            };
            var fsm = new EnemyStateMachine(ctx);
            for (int i = 0; i < 1800 && fsm.CurrentStateId != EnemyStateId.Attack; i++)
            {
                fsm.Provoke(player.Position, memorySeconds: 4f); // hit again and again from across the wall
                fsm.Update(1f / 60f);
                var dir = ctx.DesiredMoveDirection;
                self.Position = KinematicController.ResolveGroundMovement(
                    self.Position, self.Position + dir * 3.8f / 60f, self.RadiusMeters, terrain, spatial, Wading);
            }
            return Vector3.Distance(self.Position, player.Position);
        }

        Assert.True(RunChase(withNavigation: false) > 5f, "Without navigation the enemy should stay stuck at the wall.");
        Assert.True(RunChase(withNavigation: true) <= 2.5f, "With A* the enemy reaches the player around the wall.");
    }

    private sealed class FlatTerrain(float halfSize) : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => halfSize;
        public Vector2 WorldMin => Vector2.Zero;
        public Vector2 WorldMax => new(halfSize * 2f, halfSize * 2f);
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }

    /// <summary>Shallow water x ∈ [24, 28), deep beyond; a 60° cliff from z = 28; a railing along x = 40.</summary>
    private sealed class RuleTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 30f;
        public Vector2 WorldMin => Vector2.Zero;
        public Vector2 WorldMax => new(60f, 60f);
        public float GetHeight(float x, float z) => z >= 28f ? (z - 28f) * 1.732f : 0f;
        public Vector3 GetNormal(float x, float z) =>
            z >= 28f ? Vector3.Normalize(new Vector3(0f, 1f, -1.732f)) : Vector3.Up;
        public float GetWaterDepth(float x, float z) => GetBlockingWaterDepth(x, z);
        public float GetBlockingWaterDepth(float x, float z) => x is >= 24f and < 28f ? 0.4f : x is >= 28f and < 36f ? 2f : 0f;
        public bool BlocksHorizontalTransition(float fromX, float fromZ, float toX, float toZ) =>
            (fromX < 40f) != (toX < 40f);
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }
}
