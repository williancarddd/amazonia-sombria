using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Core.Tests.MissionTestData;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// Objective guidance from data instead of the <c>dlg_remind_</c> naming convention (R4-08), the same guidance after a
/// step completed out of order (R2-C item 3), the puzzle and defense rules decided in Core (R4-08 remainder), the
/// escort goal semantics (R2-C item 5) and a clock jump that keeps a mission hold (R2-C item 6).
/// </summary>
public sealed class MissionGuidanceAndHandlerTests
{
    private const string GuidedMission = "m_guided";

    private static readonly DialogueDefinition PathReminder = Reminder("dlg_remind_path", GuidedMission);
    private static readonly DialogueDefinition HuntReminder = Reminder("dlg_remind_hunt", GuidedMission);

    private static DialogueDefinition Reminder(string id, string? missionId) =>
        new(id, missionId, "npc_ambient", null, [new DialogueLineDefinition(1, "anciao_terra", "neutral", "Lembrete.", null)]);

    /// <summary>The M1 shape: talk, path (asked again: reminder), hunt (its reminder plays when it becomes current), talk.</summary>
    private static GameDataSet GuidedStory() => With(
        [
            Mission(GuidedMission, 1, null, null, null,
                Objective(GuidedMission, "g_talk", 1, "talk", "dlg_g_intro"),
                Objective(GuidedMission, "g_path", 2, "choose_class", null,
                    worldBehaviorJson: """{"reminder_dialogue":"dlg_remind_path"}"""),
                Objective(GuidedMission, "g_hunt", 3, "eliminate", "rastreador", 2,
                    worldBehaviorJson: """{"reminder_dialogue":"dlg_remind_hunt","reminder_on_start":true}"""),
                Objective(GuidedMission, "g_outro", 4, "talk", "dlg_g_outro")),
        ],
        extraDialogues: [PathReminder, HuntReminder]);

    private sealed class Session
    {
        public Session(GameDataSet data, ObjectiveGoals? goals = null)
        {
            Data = data;
            Missions = new MissionRunner(data, Events, new RootSealSet(data), goals,
                new SessionObjectiveStateProbe(Progression, new Bag(Bag.DefaultCapacity)));
            Subscription = Missions.AttachToEventBus();
        }

        public GameDataSet Data { get; }
        public EventBus Events { get; } = new();
        public PlayerProgressionState Progression { get; } = new();
        public MissionRunner Missions { get; }
        public IDisposable Subscription { get; }

        public string? Current(string missionId) => Missions.GetCurrentObjective(missionId)?.Id;

        public string? TakeGuidance() => Missions.TryTakeDueGuidance(out string id) ? id : null;

        public void ChoosePath()
        {
            Assert.True(Progression.TryAssignClass("stone_warden", Data));
            Missions.NotifyTrigger(new MissionTrigger("choose_class", "stone_warden"));
        }
    }

    [Fact]
    public void Guidance_ReadsTheReminderOfEachObjectiveFromData()
    {
        var s = new Session(GuidedStory());

        Assert.Equal("dlg_remind_path", s.Missions.Guidance.ReminderOf("g_path"));
        Assert.False(s.Missions.Guidance.PlaysOnStart("g_path"));
        Assert.Equal("dlg_remind_hunt", s.Missions.Guidance.ReminderOf("g_hunt"));
        Assert.True(s.Missions.Guidance.PlaysOnStart("g_hunt"));
        Assert.Null(s.Missions.Guidance.ReminderOf("g_talk"));
        Assert.Null(s.Missions.Guidance.ReminderOf(null));
    }

    [Theory]
    [InlineData("""{"reminder_dialogue":"dlg_missing"}""")]
    [InlineData("""{"reminder_dialogue":"dlg_elsewhere"}""")]
    [InlineData("""{"reminder_dialogue":42}""")]
    [InlineData("""{"reminder_on_start":true}""")]
    [InlineData("""{"reminder_dialogue":"dlg_remind_path","reminder_on_start":"yes"}""")]
    public void Guidance_RejectsAReminderThatIsMissingOrBelongsToAnotherMission(string json)
    {
        var data = With(
            [Mission(GuidedMission, 1, null, null, null, Objective(GuidedMission, "g_path", 1, "choose_class", null, worldBehaviorJson: json))],
            extraDialogues: [PathReminder, Reminder("dlg_elsewhere", "m_other")]);

        Assert.Throws<InvalidDataException>(() => new ObjectiveGuidance(data));
    }

    [Fact]
    public void Guidance_IsOwedWhenThePathStepCompletes_AndTakenOnce()
    {
        var s = new Session(GuidedStory());
        Assert.True(s.Missions.TryStartMission(GuidedMission));
        s.Events.Publish(new DialogueFinished("dlg_g_intro", GuidedMission));
        Assert.Equal("g_path", s.Current(GuidedMission));
        Assert.Null(s.TakeGuidance()); // the path step only has a reminder for when the NPC is asked again

        s.ChoosePath();

        Assert.Equal("g_hunt", s.Current(GuidedMission));
        Assert.Equal("dlg_remind_hunt", s.TakeGuidance());
        Assert.Null(s.TakeGuidance());
    }

    [Fact]
    public void Guidance_IsTheSameWhenThePathWasChosenOutOfOrder()
    {
        // The Totem is reachable during the opening talk: the path step completes by reconcile when the talk ends,
        // and the guidance the normal path plays right after the Totem is owed all the same.
        var s = new Session(GuidedStory());
        Assert.True(s.Missions.TryStartMission(GuidedMission));
        s.ChoosePath();
        Assert.Equal("g_talk", s.Current(GuidedMission));
        Assert.Null(s.TakeGuidance());

        s.Events.Publish(new DialogueFinished("dlg_g_intro", GuidedMission));

        Assert.Equal("g_hunt", s.Current(GuidedMission));
        Assert.Equal("dlg_remind_hunt", s.TakeGuidance());
    }

    [Fact]
    public void Guidance_IsNoLongerOwedOnceTheMissionMovedPastItsObjective()
    {
        var s = new Session(GuidedStory());
        Assert.True(s.Missions.TryStartMission(GuidedMission));
        s.Events.Publish(new DialogueFinished("dlg_g_intro", GuidedMission));
        s.ChoosePath();

        s.Missions.NotifyTrigger(new MissionTrigger("eliminate", "rastreador", 2));
        Assert.Equal("g_outro", s.Current(GuidedMission));
        Assert.Null(s.TakeGuidance());

        // Discarding (a throwaway path choice) forgets it too.
        var other = new Session(GuidedStory());
        other.Missions.TryStartMission(GuidedMission);
        other.Events.Publish(new DialogueFinished("dlg_g_intro", GuidedMission));
        other.ChoosePath();
        other.Missions.DiscardDueGuidance();
        Assert.Null(other.TakeGuidance());
    }

    // ── Puzzle, defense and escort with the map's bindings ──

    private const string WorldMission = "m_world";

    private static PropPlacement Stone(string name, float x) =>
        new("zona_vila", name, "prop_stone", new Vector2(x, 0f), 0f, 1f, true, false, 0f);

    private static readonly PropPlacement[] Stones = [Stone("a", 10f), Stone("b", 20f), Stone("c", 30f)];

    private static WorldLayout Layout(params ObjectiveMarkerPlacement[] markers) => new()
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
        Props = Stones,
        PlayerStarts = [],
        Campfires = [],
        Npcs = [new NpcPlacement("anciao_terra", new Vector2(5f, 5f))],
        Shops = [],
        Spawners = [],
        RootSeals = [],
        ObjectiveMarkers = markers,
        Triggers = [],
    };

    private static (Session Session, ObjectiveGoals Goals) WorldSession(params MissionObjectiveDefinition[] objectives)
    {
        var data = With([Mission(WorldMission, 1, null, null, null, objectives)]);
        var layout = Layout(
            new ObjectiveMarkerPlacement("w_lead", new Vector2(60f, 10f)),
            new ObjectiveMarkerPlacement("w_waves", new Vector2(30f, 70f)),
            new ObjectiveMarkerPlacement("w_ambush", new Vector2(80f, 80f)));
        var bindings = new MissionWorldBindings(data, layout, enemyId => data.Enemies[enemyId].IsBoss);
        var goals = new ObjectiveGoals(data, bindings);
        var session = new Session(data, goals);
        Assert.True(session.Missions.TryStartMission(WorldMission));
        return (session, goals);
    }

    private static MissionTrigger Align(PropPlacement stone, float offsetMeters = 0.5f) =>
        new("puzzle", MissionWorldBindings.PropKey(stone), 1, new Vector3(stone.Position.X + offsetMeters, 0f, stone.Position.Y));

    [Fact]
    public void Puzzle_CountsEachStoneOfThePuzzleOnce_FromBesideIt()
    {
        var (s, goals) = WorldSession(Objective(WorldMission, "w_stones", 1, "puzzle", "prop_stone", 3));
        var progress = s.Missions.GetObjectiveProgress(WorldMission, "w_stones")!;

        Assert.False(s.Missions.NotifyTrigger(Align(Stones[0], goals.PuzzleAlignRadiusMeters + 0.5f))); // out of reach
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("puzzle", "prop_stone", 1, new Vector3(10f, 0f, 0f)))); // asset id, not a stone
        Assert.True(s.Missions.NotifyTrigger(Align(Stones[0])));
        Assert.False(s.Missions.NotifyTrigger(Align(Stones[0]))); // the same stone again
        Assert.Equal(1, progress.CurrentCount);

        Assert.True(s.Missions.NotifyTrigger(Align(Stones[1])));
        Assert.True(s.Missions.NotifyTrigger(Align(Stones[2])));
        Assert.Equal(MissionStatus.Completed, s.Missions.GetStatus(WorldMission));
    }

    [Fact]
    public void Puzzle_StonesRestoredFromTheSave_DoNotCountTwice()
    {
        var (s, _) = WorldSession(Objective(WorldMission, "w_stones", 1, "puzzle", "prop_stone", 3));

        s.Missions.RestoreObjectiveKeys(WorldMission, "w_stones", [MissionWorldBindings.PropKey(Stones[1])]);

        var progress = s.Missions.GetObjectiveProgress(WorldMission, "w_stones")!;
        Assert.Equal(1, progress.CurrentCount);
        Assert.False(s.Missions.NotifyTrigger(Align(Stones[1])));
        Assert.True(s.Missions.NotifyTrigger(Align(Stones[0])));
        Assert.Equal(2, progress.CurrentCount);
    }

    [Fact]
    public void Defense_CountsOneWavePerReportOfItsOwnTrigger_AndRaisesWavesAtTheMarker()
    {
        var (s, goals) = WorldSession(
            Objective(WorldMission, "w_waves", 1, "defend", "camp_wave", 2, worldBehaviorJson: """{"enemies":["rastreador"]}"""));
        var objective = s.Data.Missions[WorldMission].Objectives[0];
        var progress = s.Missions.GetObjectiveProgress(WorldMission, "w_waves")!;

        Assert.True(goals.IsWithinActivation(objective, new Vector3(30f + goals.EncounterActivationRadiusMeters - 0.5f, 0f, 70f)));
        Assert.False(goals.IsWithinActivation(objective, new Vector3(30f + goals.EncounterActivationRadiusMeters + 0.5f, 0f, 70f)));

        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("defend", "another_wave")));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("defend")));
        Assert.True(s.Missions.NotifyTrigger(new MissionTrigger("defend", "camp_wave", Count: 5)));
        Assert.Equal(1, progress.CurrentCount); // one beaten wave, whatever the count says

        Assert.True(s.Missions.NotifyTrigger(new MissionTrigger("defend", "camp_wave")));
        Assert.Equal(MissionStatus.Completed, s.Missions.GetStatus(WorldMission));
    }

    [Fact]
    public void MarkerEncounter_IsRaisedWithinTheActivationRadiusOfItsMarker_OtherObjectivesNever()
    {
        var (s, goals) = WorldSession(
            Objective(WorldMission, "w_ambush", 1, "eliminate", "rastreador", 3, worldBehaviorJson: """{"spawn_at_marker":true}"""),
            Objective(WorldMission, "w_hunt", 2, "eliminate", "rastreador", 3));
        var objectives = s.Data.Missions[WorldMission].Objectives;

        Assert.True(goals.IsWithinActivation(objectives[0], new Vector3(80f, 0f, 80f + goals.EncounterActivationRadiusMeters - 0.5f)));
        Assert.False(goals.IsWithinActivation(objectives[0], new Vector3(80f, 0f, 80f + goals.EncounterActivationRadiusMeters + 0.5f)));
        Assert.False(goals.IsWithinActivation(objectives[1], new Vector3(80f, 0f, 80f)));
    }

    [Fact]
    public void Escort_CompletesWhenTheNamedAllyReachesTheGiver_NotItsStartMarker()
    {
        var (s, goals) = WorldSession(
            Objective(WorldMission, "w_lead", 1, "escort", "collector", markerX: 60f, markerZ: 10f,
                worldBehaviorJson: """{"enemies":["rastreador"]}"""));
        float radius = goals.EscortArrivalRadiusMeters;

        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("escort", "collector", 1, new Vector3(60f, 0f, 10f))));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("escort", "someone_else", 1, new Vector3(5f, 0f, 5f))));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("escort", "collector", 1, new Vector3(5f + radius + 1f, 0f, 5f))));
        Assert.True(s.Missions.NotifyTrigger(new MissionTrigger("escort", "collector", 1, new Vector3(5f + radius - 1f, 0f, 5f))));
    }

    [Fact]
    public void TimeOfDay_AJumpKeepsTheLocalPeriodAsItIs()
    {
        // A debug showcase moving the hour must not end a mission period MissionClock still believes in.
        var clock = new TimeOfDay(startHour: 12f) { LocalBlendHoursPerSecond = 1000f };
        clock.Apply(TimeOfDayRequest.LocalAt(19.5f));

        clock.SetHour(22f);
        clock.Update(TimeOfDay.DayLengthSeconds / 24f);

        Assert.True(clock.HasLocalPeriod);
        Assert.Equal(19.5f, clock.Hours, 2); // the view goes back to the period
        Assert.Equal(23f, clock.WorldHours, 2); // 22h plus one clock hour; the jump moved the world clock

        clock.Apply(TimeOfDayRequest.FollowWorld);
        clock.SetHour(6f);
        clock.Update(TimeOfDay.DayLengthSeconds / 24f);
        Assert.False(clock.HasLocalPeriod);
        Assert.Equal(7f, clock.Hours, 2);
    }
}
