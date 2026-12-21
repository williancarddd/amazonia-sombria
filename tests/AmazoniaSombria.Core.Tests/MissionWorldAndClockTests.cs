using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Core.Tests.MissionTestData;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// Map bindings of objectives (R2-10, R2-20), Root Seal announcements (R2-11), the mission clock hold (V03, R2-08,
/// R4-04) and the activity radius (R2-20).
/// </summary>
public sealed class MissionWorldAndClockTests
{
    private static WorldLayout Layout(
        IReadOnlyList<ObjectiveMarkerPlacement>? markers = null,
        IReadOnlyList<PropPlacement>? props = null,
        IReadOnlyList<RootSealPlacement>? seals = null) => new()
    {
        Width = 200f,
        Depth = 200f,
        Regions = [],
        Ground = new GroundMaterialGrid(10, 10, new GroundMaterial[100]),
        Blockers = [],
        Cover = [],
        WaterBodies = [],
        Rivers = [],
        ScatterAreas = [],
        Props = props ?? [],
        PlayerStarts = [],
        Campfires = [],
        Npcs = [new NpcPlacement("anciao_terra", new Vector2(5f, 5f))],
        Shops = [],
        Spawners = [],
        RootSeals = seals ?? [],
        ObjectiveMarkers = markers ?? [],
        Triggers = [],
    };

    private static MissionWorldBindings Bind(GameDataSet data, WorldLayout layout) =>
        new(data, layout, enemyId => data.Enemies[enemyId].IsBoss);

    private static GameDataSet OneMission(params MissionObjectiveDefinition[] objectives) =>
        With([Mission("m_world", 1, null, null, null, objectives)]);

    [Fact]
    public void Bindings_ResolveEscortRosterAndPositionalGoalsFromTheMap()
    {
        var data = OneMission(
            Objective("m_world", "w_sneak", 1, "stealth", "ravine"),
            Objective("m_world", "w_lead", 2, "escort", "collector", worldBehaviorJson: """{"enemies":["rastreador"]}"""),
            Objective("m_world", "w_reach", 3, "reach", "altar", markerX: 999f, markerZ: 999f),
            Objective("m_world", "w_waves", 4, "defend", "camp_wave", 2,
                worldBehaviorJson: """{"enemies":["rastreador","voice_echo"],"unprovoked_enemies":["rastreador"],"time_on_complete":"dawn"}"""));
        var layout = Layout(
        [
            new ObjectiveMarkerPlacement("w_sneak", new Vector2(40f, 40f)),
            new ObjectiveMarkerPlacement("w_lead", new Vector2(60f, 10f)),
            new ObjectiveMarkerPlacement("w_reach", new Vector2(80f, 20f)),
            new ObjectiveMarkerPlacement("w_waves", new Vector2(30f, 70f)),
        ]);

        var bindings = Bind(data, layout);

        var escort = Assert.IsType<EscortWorldBinding>(bindings.Get("w_lead"));
        Assert.Equal(new Vector2(60f, 10f), escort.Start);
        Assert.Equal(new Vector2(5f, 5f), escort.Destination); // the mission giver
        Assert.Equal(["rastreador"], escort.Hunters.Select(e => e.Id));
        Assert.Equal(new Vector2(40f, 40f), Assert.IsType<GoalWorldBinding>(bindings.Get("w_sneak")).Position);
        var waves = Assert.IsType<DefenseWorldBinding>(bindings.Get("w_waves"));
        Assert.Equal(["rastreador", "voice_echo"], waves.Enemies.Select(e => e.Id));
        Assert.Equal(["rastreador"], waves.UnprovokedEnemyIds);

        // The map marker is the goal, not the duplicated SQL columns (D16); the escort's goal is its destination.
        var goals = new ObjectiveGoals(data, bindings);
        var objectives = data.Missions["m_world"].Objectives;
        Assert.Equal(new Vector2(80f, 20f), goals.GoalOf(objectives[2]));
        Assert.Equal(new Vector2(5f, 5f), goals.GoalOf(objectives[1]));
        Assert.True(goals.IsWithinGoal(objectives[1], new Vector3(5f + goals.EscortArrivalRadiusMeters - 0.5f, 0f, 5f)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"enemies":[]}""")]
    [InlineData("""{"enemies":["ghost"]}""")]
    public void Bindings_RejectAnEscortWithoutAValidHunterRoster(string? json)
    {
        var data = OneMission(Objective("m_world", "w_lead", 1, "escort", "collector", worldBehaviorJson: json));
        var layout = Layout([new ObjectiveMarkerPlacement("w_lead", new Vector2(60f, 10f))]);

        Assert.Throws<InvalidDataException>(() => Bind(data, layout));
    }

    [Theory]
    [InlineData("""{"enemies":["rastreador"],"unprovoked_enemies":["voice_echo"]}""")]
    [InlineData("""{"enemies":["rastreador"],"unprovoked_enemies":"rastreador"}""")]
    public void Bindings_RejectUnprovokedDefendersOutsideTheRoster(string json)
    {
        var data = OneMission(Objective("m_world", "w_waves", 1, "defend", "camp_wave", 2, worldBehaviorJson: json));
        var layout = Layout([new ObjectiveMarkerPlacement("w_waves", new Vector2(30f, 70f))]);

        Assert.Throws<InvalidDataException>(() => Bind(data, layout));
    }

    [Theory]
    [InlineData("reach")]
    [InlineData("stealth")]
    public void Bindings_RequireAMapMarkerForPositionalGoals(string type)
    {
        var data = OneMission(Objective("m_world", "w_goal", 1, type, "somewhere", markerX: 1f, markerZ: 1f));

        Assert.Throws<InvalidDataException>(() => Bind(data, Layout()));
    }

    [Fact]
    public void Bindings_PuzzleNeedsExactlyItsCountOfUniqueStones()
    {
        var data = OneMission(Objective("m_world", "w_stones", 1, "puzzle", "prop_stone", 3));
        PropPlacement Stone(string name) => new("zona_vila", name, "prop_stone", Vector2.Zero, 0f, 1f, true, false, 0f);

        Assert.Throws<InvalidDataException>(() => Bind(data, Layout(props: [Stone("a"), Stone("b")])));

        var bindings = Bind(data, Layout(props: [Stone("a"), Stone("b"), Stone("c")]));
        var puzzle = Assert.IsType<PuzzleWorldBinding>(bindings.Get("w_stones"));
        Assert.Equal(3, puzzle.Props.Count);
        Assert.True(bindings.IsAligned(puzzle.Props[1], new HashSet<string> { MissionWorldBindings.PropKey(puzzle.Props[1]) }));
        Assert.False(bindings.IsAligned(puzzle.Props[0], new HashSet<string>()));
    }

    [Fact]
    public void Bindings_MarkerEncounterAndObjectiveBoss_SpawnAtTheirMarkers()
    {
        var data = OneMission(
            Objective("m_world", "w_ambush", 1, "eliminate", "rastreador", 3, worldBehaviorJson: """{"spawn_at_marker":true}"""),
            Objective("m_world", "w_boss", 2, "boss", "voice_echo"));
        var layout = Layout(
        [
            new ObjectiveMarkerPlacement("w_ambush", new Vector2(12f, 13f)),
            new ObjectiveMarkerPlacement("w_boss", new Vector2(90f, 91f)),
        ]);

        var bindings = Bind(data, layout);

        Assert.Equal("rastreador", Assert.IsType<EliminationWorldBinding>(bindings.Get("w_ambush")).Enemy.Id);
        Assert.Equal(new Vector2(90f, 91f), Assert.IsType<BossWorldBinding>(bindings.Get("w_boss")).Position);
        Assert.Null(bindings.Get("w_missing"));
        Assert.Null(bindings.Get(null));
    }

    [Fact]
    public void RootSeal_UnlockAnnouncesEveryBarrierOfTheZoneAtItsCentre()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var opened = new List<RootSealOpened>();
        using var sub = events.Subscribe<RootSealOpened>(opened.Add);
        var seals = new RootSealSet(data,
        [
            new RootSealPlacement("zona_mata_densa", new WorldRect(0f, 100f, 4f, 14f)),
            new RootSealPlacement("zona_mata_densa", new WorldRect(50f, 0f, 14f, 4f)),
            new RootSealPlacement("zona_vila", new WorldRect(9f, 9f, 2f, 2f)),
        ], groundHeight: (x, z) => x < 10f ? 0.5f : 2.5f);

        Assert.True(seals.UnlockZone("zona_mata_densa", events));
        Assert.False(seals.UnlockZone("zona_mata_densa", events));

        Assert.Equal(
            [new Vector3(2f, 0.5f, 107f), new Vector3(57f, 2.5f, 2f)],
            opened.Select(e => e.Position));
        Assert.All(opened, e => Assert.Equal("zona_mata_densa", e.ZoneId));

        // A zone with no barrier on the map unlocks without announcing a wall that is not there.
        var bare = new RootSealSet(data);
        Assert.True(bare.UnlockZone("zona_mata_densa", events));
        Assert.Equal(2, opened.Count);
        Assert.True(bare.IsZoneUnlocked("zona_mata_densa"));
    }

    private static (MissionRunner Missions, MissionClock Clock, GameDataSet Data) NightSession(
        params (string Objective, int Count)[] restoredNight)
    {
        var data = Story();
        var missions = new MissionRunner(data, new EventBus(), new RootSealSet(data));
        missions.RestoreState(
            [
                (CallMission, MissionStatus.Completed),
                (TracesMission, MissionStatus.Completed),
                (NightMission, restoredNight.Length > 0 ? MissionStatus.Active : MissionStatus.Available),
            ],
            restoredNight);
        return (missions, new MissionClock(data), data);
    }

    [Fact]
    public void MissionClock_ImposesTheForcedPeriodUntilTheTimeOnCompleteObjective_ThenPassesThroughItToTheWorld()
    {
        var (missions, clock, _) = NightSession();
        Assert.Null(clock.Update(missions));

        Assert.True(missions.TryStartMission(NightMission));
        Assert.Equal(TimeOfDayRequest.LocalAt(23f), clock.Update(missions));
        Assert.Null(clock.Update(missions));

        missions.NotifyTrigger(new MissionTrigger("talk", "dlg_night_intro"));
        missions.NotifyTrigger(new MissionTrigger("defend", "camp_wave"));
        missions.NotifyTrigger(new MissionTrigger("defend", "camp_wave"));
        Assert.Null(clock.Update(missions)); // still the Breu during the waves

        missions.NotifyTrigger(new MissionTrigger("defend", "camp_wave"));
        Assert.Equal(TimeOfDayRequest.LocalThenWorld(6f), clock.Update(missions)); // dawn, then the view rejoins the world clock
        Assert.Null(clock.Update(missions));

        missions.NotifyTrigger(new MissionTrigger("talk", "dlg_night_outro"));
        Assert.Equal(MissionStatus.Completed, missions.GetStatus(NightMission));
        Assert.Null(clock.Update(missions));
    }

    [Fact]
    public void MissionClock_KeepsAPeriodWithoutReleaseObjectiveUntilTheMissionEnds()
    {
        var data = Story();
        var missions = new MissionRunner(data, new EventBus(), new RootSealSet(data));
        missions.RestoreState(
        [
            (CallMission, MissionStatus.Completed), (TracesMission, MissionStatus.Completed),
            (NightMission, MissionStatus.Completed), (DuskMission, MissionStatus.Available),
        ], []);
        var clock = new MissionClock(data);

        missions.TryStartMission(DuskMission);
        Assert.Equal(TimeOfDayRequest.LocalAt(19.5f), clock.Update(missions));
        missions.NotifyTrigger(new MissionTrigger("talk", "dlg_dusk_intro"));
        Assert.Null(clock.Update(missions));

        missions.NotifyTrigger(new MissionTrigger("talk", "dlg_dusk_outro"));
        Assert.Equal(TimeOfDayRequest.FollowWorld, clock.Update(missions));
    }

    [Fact]
    public void MissionClock_ReappliesThePeriodAfterARespawnAndAfterLoadingASave()
    {
        var (missions, clock, _) = NightSession();
        missions.TryStartMission(NightMission);
        Assert.NotNull(clock.Update(missions));

        clock.RequestReapply(); // respawn
        Assert.Equal(TimeOfDayRequest.LocalAt(23f), clock.Update(missions));
        Assert.Null(clock.Update(missions));

        // A save taken during the waves imposes the Breu again; one taken after the last wave does not.
        var (midWaves, midClock, _) = NightSession(("night_talk", 1), ("night_waves", 2));
        Assert.Equal(TimeOfDayRequest.LocalAt(23f), midClock.Update(midWaves));
        var (afterWaves, afterClock, _) = NightSession(("night_talk", 1), ("night_waves", 3));
        Assert.Null(afterClock.Update(afterWaves));
        afterClock.RequestReapply();
        Assert.Null(afterClock.Update(afterWaves));
    }

    [Theory]
    [InlineData("noon", null)]
    [InlineData("night", """{"time_on_complete":"sunrise"}""")]
    public void MissionClock_RejectsUnknownPeriods(string forced, string? json)
    {
        var data = With(
        [
            Mission("m_bad", 1, null, forced, null,
                Objective("m_bad", "bad_talk", 1, "talk", "dlg_bad", worldBehaviorJson: json)),
        ]);

        Assert.Throws<InvalidDataException>(() => new MissionClock(data));
    }

    private const float OneClockHour = TimeOfDay.DayLengthSeconds / 24f;

    [Fact]
    public void TimeOfDay_ALocalPeriodNeverHoldsTheWorldClock()
    {
        var clock = new TimeOfDay(startHour: 12f) { LocalBlendHoursPerSecond = 1000f };

        clock.Apply(TimeOfDayRequest.LocalAt(23f));
        Assert.Equal(23f, clock.GameplayHours, 3); // the encounter rules read the period at once
        Assert.True(clock.HasLocalPeriod);

        clock.Update(OneClockHour * 3f);
        Assert.Equal(15f, clock.WorldHours, 3); // the world went on while the mission was in the Breu
        Assert.Equal(23f, clock.Hours, 3);      // this player's view stays in the period
        Assert.Equal(DayPhase.DeepNight, clock.CurrentPhase);
    }

    [Fact]
    public void TimeOfDay_TheViewTravelsForwardToALocalPeriod_AtTheConfiguredSpeed()
    {
        var clock = new TimeOfDay(startHour: 12f) { LocalBlendHoursPerSecond = 4f };
        clock.Apply(TimeOfDayRequest.LocalAt(23f));

        clock.Update(1f); // 4 clock hours of the 11 to go
        Assert.Equal(16f, clock.Hours, 2);
        clock.Update(1f);
        clock.Update(1f); // arrives and stops, never overshoots
        Assert.Equal(23f, clock.Hours, 2);
        clock.Update(1f);
        Assert.Equal(23f, clock.Hours, 2);
    }

    [Fact]
    public void TimeOfDay_PassingThroughDawn_RejoinsTheWorldClock()
    {
        var clock = new TimeOfDay(startHour: 12f) { LocalBlendHoursPerSecond = 1000f };
        clock.Apply(TimeOfDayRequest.LocalAt(23f));
        clock.Update(OneClockHour);

        clock.Apply(TimeOfDayRequest.LocalThenWorld(6f));
        Assert.Equal(6f, clock.GameplayHours, 3); // the Breu rules end with the last wave
        clock.Update(OneClockHour);              // the view reaches dawn: the local period ends
        Assert.False(clock.HasLocalPeriod);
        Assert.Equal(6f, clock.Hours, 2);
        Assert.Equal(clock.WorldHours, clock.GameplayHours, 3);

        clock.Update(OneClockHour);              // and the view follows the world clock again
        Assert.Equal(clock.WorldHours, clock.Hours, 2);
    }

    [Fact]
    public void TimeOfDay_FollowWorldEndsAPeriodWithoutMovingTheWorldClock()
    {
        var clock = new TimeOfDay(startHour: 12f) { LocalBlendHoursPerSecond = 1000f };
        clock.Apply(TimeOfDayRequest.LocalAt(19.5f));
        clock.Update(OneClockHour);
        float world = clock.WorldHours;

        clock.Apply(TimeOfDayRequest.FollowWorld);
        Assert.Equal(world, clock.WorldHours, 3);
        clock.Update(OneClockHour);
        Assert.False(clock.HasLocalPeriod);
        Assert.Equal(clock.WorldHours, clock.Hours, 2);
    }

    [Theory]
    [InlineData("day", DayPhase.ClearDay)]
    [InlineData("dawn", DayPhase.ClearDay)]
    [InlineData("dusk", DayPhase.Dusk)]
    [InlineData("night", DayPhase.DeepNight)]
    [InlineData("mist", DayPhase.ClearDay)]
    [InlineData("storm", DayPhase.ClearDay)]
    public void ForcedPeriods_LandInTheirDayPhase(string period, DayPhase expected)
    {
        var periods = TimeOfDayPeriods.FromBalance(TestGameDataFactory.CreateDefault());

        Assert.Equal(expected, new TimeOfDay(periods.HourOf(period)).CurrentPhase);
        Assert.Throws<InvalidDataException>(() => periods.HourOf("noon"));
    }

    [Fact]
    public void ActivitySet_LeavesOnlyBeyondTheHysteresisBand_AndHonoursAlwaysActive()
    {
        var registry = new ActorRegistry();
        var actor = registry.Register(new Actor("rastreador", Faction.Hostile, new Vector3(50f, 0f, 0f)));
        var activity = new ActivitySet(radiusMeters: 40f, hysteresisMeters: 10f);

        Assert.False(activity.Update(actor, Vector3.Zero));
        Assert.False(actor.IsActive);

        actor.Position = new Vector3(39f, 0f, 0f);
        Assert.True(activity.Update(actor, Vector3.Zero));
        Assert.True(activity.IsActive(actor.Id));

        actor.Position = new Vector3(0f, 0f, 49f); // outside the radius, inside the exit band
        Assert.True(activity.Update(actor, Vector3.Zero));

        actor.Position = new Vector3(0f, 0f, 51f);
        Assert.False(activity.Update(actor, Vector3.Zero));
        Assert.False(activity.IsActive(actor.Id));

        Assert.True(activity.Update(actor, Vector3.Zero, alwaysActive: true));
        activity.MarkInactive(actor);
        Assert.False(actor.IsActive);
        Assert.False(activity.IsActive(actor.Id));
    }
}
