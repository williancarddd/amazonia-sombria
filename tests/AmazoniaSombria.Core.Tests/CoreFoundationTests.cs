using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.Time;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class CoreFoundationTests
{
    [Fact]
    public void ActorSeparation_PushesOverlappingEnemiesApartSymmetrically()
    {
        var a = new Actor("a", Faction.Hostile, new Vector3(0f, 0f, 0f), 0.45f);
        var b = new Actor("b", Faction.Hostile, new Vector3(0.3f, 0f, 0f), 0.45f);

        ActorSeparation.Resolve([a, b], fixedBody: null, padding: 0.1f);

        float dist = Vector2.Distance(new Vector2(a.Position.X, a.Position.Z), new Vector2(b.Position.X, b.Position.Z));
        Assert.True(dist >= 0.45f + 0.45f + 0.1f - 1e-3f, $"Still overlapping: {dist:F3} m.");
        Assert.Equal(0.15f, (a.Position.X + b.Position.X) * 0.5f, precision: 3); // pushed apart around their midpoint
    }

    [Fact]
    public void ActorSeparation_SeparatesCoincidentEnemiesAndNeverMovesTheFixedBody()
    {
        var player = new Actor("player", Faction.Player, new Vector3(5f, 0f, 5f), 0.42f);
        var a = new Actor("a", Faction.Hostile, new Vector3(5f, 0f, 5f), 0.45f);
        var b = new Actor("b", Faction.Hostile, new Vector3(5f, 0f, 5f), 0.45f);

        ActorSeparation.Resolve([a, b], player, padding: 0.12f, iterations: 6);

        Assert.Equal(new Vector3(5f, 0f, 5f), player.Position);
        foreach (var enemy in new[] { a, b })
        {
            float toPlayer = Vector2.Distance(new Vector2(enemy.Position.X, enemy.Position.Z), new Vector2(5f, 5f));
            Assert.True(toPlayer >= 0.42f + 0.45f + 0.12f - 0.02f, $"{enemy.DefinitionId} stands inside the player ({toPlayer:F3} m).");
        }
        float between = Vector2.Distance(new Vector2(a.Position.X, a.Position.Z), new Vector2(b.Position.X, b.Position.Z));
        Assert.True(between >= 0.45f + 0.45f + 0.12f - 0.05f, $"Enemies still stacked ({between:F3} m).");
    }

    private readonly record struct PingEvent(int Value);

    [Fact]
    public void GameClock_AdvancesExpectedFixedSteps()
    {
        var clock = new GameClock();

        Assert.Equal(0, clock.Advance(0.007f));
        Assert.Equal(1, clock.Advance(0.016f)); // 23ms -> 1 step (16.67ms), 6.33ms left
        Assert.Equal(2, clock.Advance(0.040f)); // 46.33ms -> 2 steps, 13ms left
        Assert.InRange(clock.InterpolationAlpha, 0f, 1f);
        Assert.Equal(3 * GameClock.FixedDeltaSeconds, clock.SimulatedSeconds, precision: 5);
    }

    [Fact]
    public void GameClock_ClampsToMaxStepsPerFrame()
    {
        var clock = new GameClock();
        int steps = clock.Advance(0.5f); // Clamped to 0.25s -> capped at 5 steps
        Assert.Equal(GameClock.MaxStepsPerFrame, steps);
        Assert.InRange(clock.InterpolationAlpha, 0f, 1f);
    }

    [Fact]
    public void GameClock_HitStopFreezesSimulationForRealTime()
    {
        var clock = new GameClock();
        clock.Advance(0.02f);
        double before = clock.SimulatedSeconds;

        clock.HitStop(0.05f);
        clock.HitStop(0.03f); // Shorter overlap must not shorten remaining duration.

        Assert.Equal(0, clock.Advance(0.03f));
        Assert.Equal(before, clock.SimulatedSeconds);
        Assert.True(clock.IsHitStopped);

        Assert.Equal(0, clock.Advance(0.02f)); // Finishes hit-stop exactly at 0.05s.
        Assert.False(clock.IsHitStopped);

        Assert.True(clock.Advance(0.02f) >= 1);
        Assert.True(clock.SimulatedSeconds > before);
    }

    [Fact]
    public void EventBus_UnsubscribeDuringDispatchDoesNotSkipNextHandler()
    {
        var bus = new EventBus();
        var calls = new List<int>();
        IDisposable? sub1 = null;

        sub1 = bus.Subscribe<PingEvent>(_ =>
        {
            calls.Add(1);
            sub1!.Dispose();
        });
        using var sub2 = bus.Subscribe<PingEvent>(_ => calls.Add(2));
        using var sub3 = bus.Subscribe<PingEvent>(_ => calls.Add(3));

        bus.Publish(new PingEvent(42));
        Assert.Equal([1, 2, 3], calls);

        calls.Clear();
        bus.Publish(new PingEvent(43));
        Assert.Equal([2, 3], calls);
    }

    [Fact]
    public void EventBus_SubscribeDuringDispatchAppliesOnNextPublish()
    {
        var bus = new EventBus();
        var calls = new List<int>();
        IDisposable? lateSub = null;

        using var sub1 = bus.Subscribe<PingEvent>(_ =>
        {
            calls.Add(1);
            lateSub ??= bus.Subscribe<PingEvent>(_ => calls.Add(2));
        });

        bus.Publish(new PingEvent(1));
        Assert.Equal([1], calls);

        calls.Clear();
        bus.Publish(new PingEvent(2));
        Assert.Equal([1, 2], calls);
        lateSub?.Dispose();
    }

    [Fact]
    public void SlopeRules_RespectThresholdsAndHysteresis()
    {
        var flat = Vector3.Up;
        var deg40 = Vector3.Normalize(new Vector3(MathF.Sin(MathHelper.ToRadians(40f)), MathF.Cos(MathHelper.ToRadians(40f)), 0f));
        var deg44 = Vector3.Normalize(new Vector3(MathF.Sin(MathHelper.ToRadians(44f)), MathF.Cos(MathHelper.ToRadians(44f)), 0f));
        var deg50 = Vector3.Normalize(new Vector3(MathF.Sin(MathHelper.ToRadians(50f)), MathF.Cos(MathHelper.ToRadians(50f)), 0f));

        Assert.True(SlopeRules.IsWalkable(flat));
        Assert.True(SlopeRules.IsWalkable(deg44));
        Assert.False(SlopeRules.IsWalkable(deg50));

        // 44 deg is walkable, but cannot regain footing once already sliding (hysteresis at 42 deg).
        Assert.False(SlopeRules.CanRegainFooting(deg44));
        Assert.True(SlopeRules.CanRegainFooting(deg40));

        float minShare = TestGameDataFactory.Constant(KinematicTuning.UphillMinSpeedKey);
        float slow = SlopeRules.UphillSpeedMultiplier(deg40, new Vector2(-1f, 0f), minShare);
        Assert.InRange(slow, minShare, 0.99f);
        Assert.Equal(1f, SlopeRules.UphillSpeedMultiplier(deg40, new Vector2(1f, 0f), minShare));
    }

    [Fact]
    public void SlopeRules_PropSlopeLiteral_IsTheNearestFloatToCos28Degrees()
    {
        // The literal keeps the vegetation scatter bit-identical across OSes; it must still be cos(28 deg), correctly
        // rounded (computed in double precision, then rounded once to float).
        float correctlyRounded = (float)Math.Cos(28.0 * Math.PI / 180.0);
        Assert.Equal(SlopeRules.PropSlopeCos, correctlyRounded);
        Assert.Equal(0x3F6208DA, BitConverter.SingleToInt32Bits(SlopeRules.PropSlopeCos));
    }

    [Fact]
    public void SpatialHashGrid_MatchesBruteForceQueries()
    {
        var grid = new SpatialHashGrid(cellSizeMeters: 4f);
        var boxes = new List<BoundingBox>();
        var rng = new Random(42);

        for (int i = 0; i < 120; i++)
        {
            float cx = (float)(rng.NextDouble() * 80 - 40);
            float cz = (float)(rng.NextDouble() * 80 - 40);
            float r = 0.5f + (float)rng.NextDouble() * 2.5f;
            var box = new BoundingBox(new Vector3(cx - r, 0f, cz - r), new Vector3(cx + r, 3f, cz + r));
            boxes.Add(box);
            grid.AddStaticBlocker(box);
        }

        for (int q = 0; q < 200; q++)
        {
            float qx = (float)(rng.NextDouble() * 80 - 40);
            float qz = (float)(rng.NextDouble() * 80 - 40);
            float rad = 2f;

            var gridResult = grid.QueryStaticBlockersNear(qx, qz, rad).ToHashSet();
            foreach (var box in boxes)
            {
                bool intersects = box.Max.X >= qx - rad && box.Min.X <= qx + rad &&
                                  box.Max.Z >= qz - rad && box.Min.Z <= qz + rad;
                if (intersects)
                    Assert.Contains(box, gridResult);
            }
        }
    }

    [Fact]
    public void KinematicController_CollidesWithBlockerAndSupportsDodgeIFrames()
    {
        var terrain = new FlatTerrain();
        var spatial = new SpatialHashGrid(4f);
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(2f, 0f, -2f), new Vector3(4f, 3f, 2f)));

        var controller = new KinematicController(terrain, spatial, new Vector3(0f, 0f, 0f));
        for (int i = 0; i < 60; i++)
            controller.Step(GameClock.FixedDeltaSeconds, new Vector2(1f, 0f), sprint: false);

        // Stopped before penetrating X = 2.0 (minus actor radius 0.42).
        Assert.True(controller.Position.X <= 2f - controller.RadiusMeters + 0.02f);

        Assert.True(controller.TryStartDodge(new Vector2(0f, 1f)));
        Assert.True(controller.IsDodging);
        Assert.True(controller.IsInvulnerable);
        Assert.False(controller.TryStartDodge(new Vector2(0f, 1f))); // Cooldown active.
    }

    [Fact]
    public void KinematicController_JumpExecutesParabolicArcRespectsCooldownAndBlockers()
    {
        var terrain = new FlatTerrain();
        var spatial = new SpatialHashGrid(4f);
        var controller = new KinematicController(terrain, spatial, new Vector3(0f, 0f, 0f));

        Assert.True(controller.TryStartJump(new Vector2(1f, 0f)));
        Assert.True(controller.IsJumping);
        Assert.False(controller.TryStartDodge(new Vector2(1f, 0f))); // Mutually exclusive with jump.
        Assert.False(controller.TryStartJump(new Vector2(1f, 0f)));  // Already jumping / on cooldown.

        float maxArcHeight = 0f;
        int landings = 0;
        for (int i = 0; i < 45; i++)
        {
            controller.Step(GameClock.FixedDeltaSeconds, Vector2.Zero, sprint: false);
            Assert.Equal(0f, controller.Position.Y, precision: 3); // Ground anchor stays on terrain.
            if (controller.JumpHeightMeters > maxArcHeight)
            {
                maxArcHeight = controller.JumpHeightMeters;
                Assert.Equal(controller.JumpHeightMeters, controller.GetInterpolatedVisualPosition(1f).Y, precision: 3);
            }
            if (controller.JustLanded)
                landings++;
        }

        Assert.Equal(1, landings);
        Assert.False(controller.IsJumping);
        Assert.Equal(0f, controller.JumpHeightMeters, precision: 3);
        Assert.InRange(maxArcHeight, KinematicController.DefaultJumpHeightMeters - 0.08f, KinematicController.DefaultJumpHeightMeters + 0.01f);
        Assert.InRange(controller.Position.X, KinematicController.DefaultJumpDistanceMeters - 0.25f, KinematicController.DefaultJumpDistanceMeters + 0.25f);
        Assert.False(controller.TryStartJump(new Vector2(1f, 0f))); // Jump cooldown still active.

        // Wait out remaining cooldown, then verify a leap cannot cross a static blocker (e.g. Root Seal / wall).
        for (int i = 0; i < 45; i++)
            controller.Step(GameClock.FixedDeltaSeconds, Vector2.Zero, sprint: false);

        spatial.AddStaticBlocker(new BoundingBox(new Vector3(5f, 0f, -2f), new Vector3(6f, 2f, 2f)));
        Assert.True(controller.TryStartJump(new Vector2(1f, 0f)));
        for (int i = 0; i < 40; i++)
            controller.Step(GameClock.FixedDeltaSeconds, Vector2.Zero, sprint: false);

        Assert.True(controller.Position.X <= 5f - controller.RadiusMeters + 0.02f);
    }

    [Fact]
    public void Walkable_top_rocks_allow_stepping_or_jumping_onto_while_solid_blockers_keep_actors_out()
    {
        var spatial = new SpatialHashGrid(4f);
        // Non-walkable solid blocker (e.g. quarry monolith / fallen log) at x in [3, 5].
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(3f, 0f, -1f), new Vector3(5f, 1.8f, 1f)), walkableTop: false);
        var solidCtrl = new KinematicController(new FlatTerrain(), spatial, new Vector3(1.5f, 0f, 0f));
        for (int i = 0; i < 40; i++)
            solidCtrl.Step(GameClock.FixedDeltaSeconds, new Vector2(1f, 0f), sprint: false);
        Assert.True(solidCtrl.Position.X <= 3f - solidCtrl.RadiusMeters + 0.02f);

        // Low walkable rock (Max.Y = 0.45 m) at x in [10, 14]: player walks straight onto it and steps down after.
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(10f, -0.1f, -2f), new Vector3(14f, 0.45f, 2f)), walkableTop: true);
        var lowCtrl = new KinematicController(new FlatTerrain(), spatial, new Vector3(9f, 0f, 0f));
        for (int i = 0; i < 45; i++)
            lowCtrl.Step(GameClock.FixedDeltaSeconds, new Vector2(1f, 0f), sprint: false);
        Assert.InRange(lowCtrl.Position.X, 10f, 14f);
        Assert.Equal(0.45f, lowCtrl.Position.Y, precision: 3);

        for (int i = 0; i < 45; i++)
            lowCtrl.Step(GameClock.FixedDeltaSeconds, new Vector2(1f, 0f), sprint: false);
        Assert.True(lowCtrl.Position.X > 14.5f);
        Assert.Equal(0f, lowCtrl.Position.Y, precision: 3);

        // Tall walkable rock (Max.Y = 1.05 m) at x in [22, 26]: blocks ground walking, but jump lands on top.
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(22f, -0.1f, -2f), new Vector3(26f, 1.05f, 2f)), walkableTop: true);
        var tallCtrl = new KinematicController(new FlatTerrain(), spatial, new Vector3(20.5f, 0f, 0f));
        for (int i = 0; i < 30; i++)
            tallCtrl.Step(GameClock.FixedDeltaSeconds, new Vector2(1f, 0f), sprint: false);
        Assert.True(tallCtrl.Position.X <= 22f - tallCtrl.RadiusMeters + 0.02f);
        Assert.Equal(0f, tallCtrl.Position.Y, precision: 3);

        Assert.True(tallCtrl.TryStartJump(new Vector2(1f, 0f)));
        for (int i = 0; i < 35; i++)
            tallCtrl.Step(GameClock.FixedDeltaSeconds, Vector2.Zero, sprint: false);
        Assert.InRange(tallCtrl.Position.X, 22f, 26f);
        Assert.Equal(1.05f, tallCtrl.Position.Y, precision: 3);

        for (int i = 0; i < 55; i++)
            tallCtrl.Step(GameClock.FixedDeltaSeconds, new Vector2(1f, 0f), sprint: false);
        Assert.True(tallCtrl.Position.X > 26.5f);
        Assert.Equal(0f, tallCtrl.Position.Y, precision: 3);
    }

    private sealed class FlatTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }
}
