using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>Cover reveal (R2-04), eye/chest line of sight (R2-05), m_luz/m_postura (V11), shared barriers (R2-03).</summary>
public sealed class PerceptionAndMovementTests
{
    private static readonly WaterWadingRules Wading = new(MaxWadeDepthMeters: 0.9f);

    private static WorldShape Square(string name, float minX, float minZ, float maxX, float maxZ) =>
        new(name, [new Vector2(minX, minZ), new Vector2(maxX, minZ), new Vector2(maxX, maxZ), new Vector2(minX, maxZ)]);

    [Fact]
    public void Observer_just_outside_the_bush_sees_the_player_hiding_in_it()
    {
        var bush = Square("bush", 10f, 10f, 14f, 14f);
        var occlusion = new WorldOcclusionQuery([], [bush], coverRevealDistanceMeters: 2.4f);
        var observer = new Actor("enemy", Faction.Hostile, new Vector3(12f, 0f, 9f)) { YawRadians = 0f }; // faces +Z
        var target = new Actor("player", Faction.Player, new Vector3(12f, 0f, 10.5f));
        var vision = new VisionParameters(BaseRangeMeters: 20f, FieldOfViewDegrees: 180f);

        Assert.True(VisionCone.CanSee(observer, target, in vision, occlusion));

        observer.Position = new Vector3(12f, 0f, 7.9f); // 2.6 m: beyond the reveal distance
        Assert.False(VisionCone.CanSee(observer, target, in vision, occlusion));
    }

    [Fact]
    public void Another_bush_between_still_hides_a_target_inside_the_reveal_distance()
    {
        var hiding = Square("hiding", 10f, 10f, 14f, 14f);
        var between = Square("between", 11f, 9.4f, 13f, 9.7f);
        var occlusion = new WorldOcclusionQuery([], [hiding, between], coverRevealDistanceMeters: 2.4f);

        Assert.True(occlusion.IsLineOfSightBlocked(new Vector3(12f, 0f, 9f), new Vector3(12f, 0f, 10.5f)));
    }

    [Fact]
    public void Line_of_sight_runs_from_the_eye_to_the_chest_for_every_observer()
    {
        var spatial = new SpatialHashGrid();
        spatial.AddStaticBlocker(new BoundingBox(new Vector3(4f, 0f, -1f), new Vector3(5f, 0.8f, 1f))); // knee-high log
        var occlusion = new DelegateOcclusionQuery((a, b) => GridRaycaster.TryGetFirstHit(spatial, a, b, out _));
        var observer = new Actor("enemy", Faction.Hostile, Vector3.Zero) { YawRadians = MathF.PI * 0.5f };
        var target = new Actor("player", Faction.Player, new Vector3(9f, 0f, 0f));

        var feet = new VisionParameters(BaseRangeMeters: 20f, FieldOfViewDegrees: 150f);
        Assert.False(VisionCone.CanSee(observer, target, in feet, occlusion));

        var tuning = AiTestKit.Perception;
        var eyes = feet with { EyeHeightMeters = tuning.EyeHeightMeters, ChestHeightMeters = tuning.ChestHeightMeters };
        Assert.True(VisionCone.CanSee(observer, target, in eyes, occlusion));
    }

    [Fact]
    public void Breu_light_shortens_sight_except_on_a_target_in_the_lantern_light()
    {
        var tuning = AiTestKit.Perception with { BreuLightMultiplier = 0.5f };
        Assert.Equal(1f, tuning.LightMultiplier(isBreu: false, targetLit: false));
        Assert.Equal(0.5f, tuning.LightMultiplier(isBreu: true, targetLit: false));
        Assert.Equal(1f, tuning.LightMultiplier(isBreu: true, targetLit: true));
        Assert.Equal(0.3f, tuning.LightMultiplier(isBreu: true, targetLit: false, enemyOverride: 0.3f));

        var observer = new Actor("enemy", Faction.Hostile, Vector3.Zero) { YawRadians = MathF.PI * 0.5f };
        var target = new Actor("player", Faction.Player, new Vector3(7f, 0f, 0f));
        var night = new VisionParameters(10f, 150f, tuning.LightMultiplier(true, false), tuning.PostureMultiplier(PerceptionPosture.Standing));
        Assert.False(VisionCone.CanSee(observer, target, in night));
        var lit = night with { LightMultiplier = tuning.LightMultiplier(true, true) };
        Assert.True(VisionCone.CanSee(observer, target, in lit));
    }

    [Fact]
    public void V59_the_lantern_lights_its_bearer_so_the_breu_never_hides_them()
    {
        var tuning = AiTestKit.Perception;
        Assert.Equal(0.6f, tuning.BreuLightMultiplier, 3); // seed value decided by the owner (V59)

        var observer = new Actor("enemy", Faction.Hostile, Vector3.Zero) { YawRadians = MathF.PI * 0.5f };
        var target = new Actor("player", Faction.Player, new Vector3(8f, 0f, 0f));
        var dark = tuning.ForObserver(10f, 150f, null, isBreu: true, zoneNightDangerMult: 1f, targetLit: false, PerceptionPosture.Standing);
        var lantern = tuning.ForObserver(10f, 150f, null, isBreu: true, zoneNightDangerMult: 1f, targetLit: true, PerceptionPosture.Standing);
        Assert.False(VisionCone.CanSee(observer, target, in dark), "Outside every light the Breu shortens sight to 6 m.");
        Assert.True(VisionCone.CanSee(observer, target, in lantern), "A lantern bearer is seen at full range.");
    }

    [Fact]
    public void V54_night_danger_widens_detection_in_the_breu_and_only_there()
    {
        var tuning = AiTestKit.Perception;
        Assert.Equal(1f, PerceptionTuning.NightDangerRangeMultiplier(isBreu: false, zoneNightDangerMult: 2.2f));
        Assert.Equal(2.2f, PerceptionTuning.NightDangerRangeMultiplier(isBreu: true, zoneNightDangerMult: 2.2f));
        Assert.Throws<InvalidDataException>(() => PerceptionTuning.NightDangerRangeMultiplier(true, 0f));

        var day = tuning.ForObserver(10f, 150f, null, isBreu: false, zoneNightDangerMult: 2f, targetLit: false, PerceptionPosture.Standing);
        var night = tuning.ForObserver(10f, 150f, null, isBreu: true, zoneNightDangerMult: 2f, targetLit: true, PerceptionPosture.Standing);
        Assert.Equal(10f, day.BaseRangeMeters);
        Assert.Equal(20f, night.BaseRangeMeters);

        var observer = new Actor("enemy", Faction.Hostile, Vector3.Zero) { YawRadians = MathF.PI * 0.5f };
        var target = new Actor("player", Faction.Player, new Vector3(15f, 0f, 0f));
        Assert.False(VisionCone.CanSee(observer, target, in day));
        Assert.True(VisionCone.CanSee(observer, target, in night), "The lantern bearer in a dangerous zone is seen from afar.");

        // Unlit in the same zone: R·m_noite·m_luz = 10 × 2 × 0.6 = 12 m.
        var unlit = night with { LightMultiplier = tuning.LightMultiplier(true, false) };
        Assert.False(VisionCone.CanSee(observer, target, in unlit));
        target.Position = new Vector3(11.5f, 0f, 0f);
        Assert.True(VisionCone.CanSee(observer, target, in unlit));
    }

    [Fact]
    public void Perception_tuning_fails_on_out_of_range_values_instead_of_clamping()
    {
        Assert.Throws<InvalidDataException>(() => PerceptionTuning.FromBalance(
            TestGameDataFactory.WithConstants((PerceptionTuning.BreuLightKey, 1.5f))));
        Assert.Throws<InvalidDataException>(() => PerceptionTuning.FromBalance(
            TestGameDataFactory.WithConstants((PerceptionTuning.CrouchKey, 0f))));
        Assert.Throws<InvalidDataException>(() => PerceptionTuning.FromBalance(
            TestGameDataFactory.WithConstants((PerceptionTuning.EyeHeightKey, -1f))));
    }

    [Fact]
    public void Phase_at_hour_is_the_clock_phase_without_touching_a_clock()
    {
        for (float hour = 0f; hour < 24f; hour += 0.25f)
            Assert.Equal(new TimeOfDay(hour).CurrentPhase, TimeOfDay.PhaseAtHour(hour));
        Assert.Equal(DayPhase.DeepNight, TimeOfDay.PhaseAtHour(TestGameDataFactory.Constant("time_of_day_night_hour")));
        Assert.Equal(TimeOfDay.PhaseAtHour(1f), TimeOfDay.PhaseAtHour(25f));
    }

    [Fact]
    public void Movement_fallback_tuning_equals_the_seed()
    {
        // KinematicTuning.Default serves tests and tools without a database; it must never drift from the seed.
        var seed = KinematicTuning.FromBalance(TestGameDataFactory.CreateDefault().BalanceConstants);
        Assert.Equal(seed, KinematicTuning.Default);
        Assert.Equal(KinematicController.DefaultMoveSpeedMps, TestGameDataFactory.Constant(BalanceKeys.PlayerMoveSpeedMps));
    }

    [Fact]
    public void Posture_multipliers_come_from_the_tuning()
    {
        var tuning = AiTestKit.Perception;
        Assert.Equal(0.65f, tuning.PostureMultiplier(PerceptionPosture.Crouching));
        Assert.Equal(1.35f, tuning.PostureMultiplier(PerceptionPosture.Sprinting));
        Assert.Equal(1f, tuning.PostureMultiplier(PerceptionPosture.Standing));
        Assert.Throws<KeyNotFoundException>(() => PerceptionTuning.FromBalance(
            TestGameDataFactory.WithoutConstants("perception_crouch_range_mult")));
    }

    [Fact]
    public void Scripted_movement_stops_at_a_deck_railing_like_the_player_does()
    {
        // R2-03: the deck (y = 4) for x < 6 with a railing reported by the terrain.
        var terrain = new RailedDeckTerrain();
        var spatial = new SpatialHashGrid();
        var start = new Vector3(5f, 4f, 0f);

        var npc = KinematicController.ResolveGroundMovement(start, new Vector3(8f, 4f, 0f), 0.45f, terrain, spatial, Wading);
        Assert.True(npc.X <= 6f, $"NPC walked through the railing to x={npc.X:F2}.");
        Assert.Equal(4f, npc.Y);

        var player = new KinematicController(terrain, spatial, start) { Wading = Wading };
        for (int i = 0; i < 60; i++)
            player.Step(1f / 60f, new Vector2(1f, 0f), sprint: false, baseSpeedMps: 3f);
        Assert.True(player.Position.X <= 6f);

        // Walking along the deck past the railing slides instead of stopping dead.
        var along = KinematicController.ResolveGroundMovement(start, new Vector3(7f, 4f, 3f), 0.45f, terrain, spatial, Wading);
        Assert.True(along.Z > 2.5f && along.X <= 6f);
    }

    [Fact]
    public void Scripted_movement_cannot_climb_onto_a_deck_from_below_or_leave_the_world()
    {
        var terrain = new RailedDeckTerrain();
        var spatial = new SpatialHashGrid();

        var below = KinematicController.ResolveGroundMovement(new Vector3(8f, 0f, 0f), new Vector3(4f, 0f, 0f), 0.45f, terrain, spatial, Wading);
        Assert.True(below.X >= 6f, $"NPC popped up onto the deck at x={below.X:F2}.");

        var edge = KinematicController.ResolveGroundMovement(new Vector3(95f, 0f, 0f), new Vector3(110f, 0f, 0f), 0.45f, terrain, spatial, Wading);
        Assert.True(edge.X <= 100f - KinematicController.WorldMarginMeters + 1e-3f);
    }

    [Fact]
    public void Movement_tuning_comes_from_the_database_and_fails_fast()
    {
        var full = new Dictionary<string, BalanceConstantDefinition>();
        void Add(string key, float value) => full[key] = new BalanceConstantDefinition(key, value, "", "");
        Add("dodge_distance_m", 4f); Add("dodge_duration_s", 0.3f); Add("dodge_iframes_s", 0.2f); Add("dodge_cooldown_s", 0.8f);
        Add("jump_distance_m", 3.5f); Add("jump_height_m", 1.65f); Add("jump_duration_s", 0.48f); Add("jump_cooldown_s", 1f);
        Add(KinematicTuning.SprintMultiplierKey, 2f); Add(KinematicTuning.SteepSlideSpeedKey, 4.5f); Add(KinematicTuning.UphillMinSpeedKey, 0.35f);

        var tuning = KinematicTuning.FromBalance(full);
        Assert.Equal(2f, tuning.SprintMultiplier);

        var terrain = new RailedDeckTerrain();
        var runner = new KinematicController(terrain, new SpatialHashGrid(), new Vector3(20f, 0f, 0f), tuning: tuning);
        runner.Step(0.5f, new Vector2(1f, 0f), sprint: true, baseSpeedMps: 3f);
        Assert.Equal(23f, runner.Position.X, 3);

        full.Remove(KinematicTuning.SprintMultiplierKey);
        Assert.Throws<KeyNotFoundException>(() => KinematicTuning.FromBalance(full));
    }

    [Fact]
    public void Uphill_slowdown_floor_is_a_parameter()
    {
        var deg44 = Vector3.Normalize(new Vector3(-MathF.Sin(MathHelper.ToRadians(44.9f)), MathF.Cos(MathHelper.ToRadians(44.9f)), 0f));
        Assert.Equal(0.5f, SlopeRules.UphillSpeedMultiplier(deg44, new Vector2(1f, 0f), minMultiplier: 0.5f), 1);
        Assert.Equal(1f, SlopeRules.UphillSpeedMultiplier(deg44, new Vector2(-1f, 0f), minMultiplier: 0.5f));
    }

    /// <summary>Deck at y = 4 for x &lt; 6 with a railing along x = 6; ground at y = 0 elsewhere.</summary>
    private sealed class RailedDeckTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => x < 6f && x > -6f ? 4f : 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public bool BlocksHorizontalTransition(float fromX, float fromZ, float toX, float toZ) =>
            (fromX < 6f) != (toX < 6f) && (fromX > -6f) == (toX > -6f);
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.Stone;
    }
}
