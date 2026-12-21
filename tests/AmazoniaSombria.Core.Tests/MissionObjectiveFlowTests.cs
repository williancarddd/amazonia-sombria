using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Progression;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Core.Tests.MissionTestData;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// Objective progression when the player acts out of order (R2-01, R2-02, R2-20) and the positional completion rules
/// that moved from the scene into Core (R2-09, R4-08).
/// </summary>
public sealed class MissionObjectiveFlowTests
{
    private sealed class Session
    {
        public Session(GameDataSet? data = null)
        {
            Data = data ?? Story();
            Seals = new RootSealSet(Data);
            Missions = new MissionRunner(Data, Events, Seals, stateProbe: new SessionObjectiveStateProbe(Progression, Bag));
            Subscription = Missions.AttachToEventBus();
        }

        public GameDataSet Data { get; }
        public EventBus Events { get; } = new();
        public RootSealSet Seals { get; }
        public PlayerProgressionState Progression { get; } = new();
        public Bag Bag { get; } = new(Bag.DefaultCapacity);
        public MissionRunner Missions { get; }
        public IDisposable Subscription { get; }

        public string? Current(string missionId) => Missions.GetCurrentObjective(missionId)?.Id;

        public void FinishDialogue(string dialogueId) => Events.Publish(new DialogueFinished(dialogueId, null));

        public void PickUp(int quantity)
        {
            Assert.True(Bag.TryAdd(Data.Items[BelongingsItem], quantity));
            Events.Publish(new ItemCollected(BelongingsItem, quantity));
        }
    }

    [Fact]
    public void PathChosenAtTheTotemBeforeTheTalkStep_AdvancesTheCallWhenTheTalkEnds()
    {
        var s = new Session();
        Assert.True(s.Missions.TryStartMission(CallMission));

        // R2-01: the Totem is reachable during the opening talk. The class is set, the trigger is not for this step.
        Assert.True(s.Progression.TryAssignClass("stone_warden", s.Data));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("choose_class", "stone_warden")));
        Assert.Equal("call_talk", s.Current(CallMission));

        s.FinishDialogue("dlg_call_intro");

        Assert.True(s.Missions.GetObjectiveProgress(CallMission, "call_path")!.IsCompleted);
        Assert.Equal("call_hunt", s.Current(CallMission));
    }

    [Fact]
    public void BelongingsTakenDuringTheTalkStep_CountTowardTheCollectStep()
    {
        var s = new Session();
        s.Missions.RestoreState([(CallMission, MissionStatus.Completed), (TracesMission, MissionStatus.Available)], []);
        Assert.True(s.Missions.TryStartMission(TracesMission));

        // R2-02: two of the three belongings are picked up while the giver's talk is still the current step.
        s.PickUp(2);
        Assert.Equal(0, s.Missions.GetObjectiveProgress(TracesMission, "traces_collect")!.CurrentCount);

        s.FinishDialogue("dlg_traces_intro");
        Assert.Equal("traces_collect", s.Current(TracesMission));
        Assert.Equal(2, s.Missions.GetObjectiveProgress(TracesMission, "traces_collect")!.CurrentCount);

        s.PickUp(1);
        Assert.Equal("traces_outro", s.Current(TracesMission));
    }

    [Fact]
    public void SaveStuckOnAStepAlreadySatisfied_ResumesWhenRestored()
    {
        var s = new Session();
        // A profile saved by the old build: the path is chosen, yet the path step and the collect step wait forever.
        s.Progression.RestoreFromSnapshot("stone_warden", level: 2, xp: 120, unspentAttrPts: 0, unspentSkillPts: 0, lastRespecPlayedSec: 0, []);
        Assert.True(s.Bag.TryAdd(s.Data.Items[BelongingsItem], 3));
        s.Missions.RestoreState(
            [(CallMission, MissionStatus.Active)],
            [("call_talk", 1), ("call_path", 0)]);
        Assert.Equal("call_path", s.Current(CallMission));

        s.Missions.ReconcileActiveMissions();

        Assert.Equal("call_hunt", s.Current(CallMission));
    }

    [Fact]
    public void ReconcileCanFinishAMission_AndPublishesItsCompletion()
    {
        var data = With(
        [
            Mission("m_gather", 1, null, null, "zona_mata_densa",
                Objective("m_gather", "gather_talk", 1, "talk", "dlg_gather_intro"),
                Objective("m_gather", "gather_items", 2, "collect", BelongingsItem, 2)),
        ]);
        var s = new Session(data);
        var completed = new List<MissionCompleted>();
        using var sub = s.Events.Subscribe<MissionCompleted>(completed.Add);
        s.Bag.TryAdd(data.Items[BelongingsItem], 2);
        s.Missions.RestoreState([("m_gather", MissionStatus.Active)], [("gather_talk", 1)]);

        s.Missions.ReconcileActiveMissions();

        Assert.Equal(MissionStatus.Completed, s.Missions.GetStatus("m_gather"));
        Assert.Equal("m_gather", Assert.Single(completed).MissionId);
        Assert.True(s.Seals.IsZoneUnlocked("zona_mata_densa"));
    }

    [Fact]
    public void TriggersForALaterStep_AreIgnoredUntilThatStepIsCurrent()
    {
        var s = new Session();
        s.Missions.TryStartMission(CallMission);

        // Kills during the talk step do not pre-pay the hunt (they have no lasting state to reconcile).
        s.Events.Publish(new ActorKilled(1, Vector3.Zero, "rastreador"));
        s.Events.Publish(new ActorKilled(2, Vector3.Zero, "rastreador"));
        Assert.Equal(0, s.Missions.GetObjectiveProgress(CallMission, "call_hunt")!.CurrentCount);

        // A talk for another dialogue, or a kill of another enemy, does not move the current step either.
        s.FinishDialogue("dlg_call_outro");
        Assert.Equal("call_talk", s.Current(CallMission));
        s.FinishDialogue("dlg_call_intro");
        s.Progression.TryAssignClass("stone_warden", s.Data);
        Assert.True(s.Missions.NotifyTrigger(new MissionTrigger("choose_class", "stone_warden")));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("eliminate", "voice_echo")));
        Assert.Equal(0, s.Missions.GetObjectiveProgress(CallMission, "call_hunt")!.CurrentCount);

        s.Events.Publish(new ActorKilled(3, Vector3.Zero, "rastreador"));
        Assert.Equal(1, s.Missions.GetObjectiveProgress(CallMission, "call_hunt")!.CurrentCount);
    }

    [Fact]
    public void Reach_CompletesWithinTheSingleReachRadiusOfTheMarker()
    {
        var data = With(
        [
            Mission("m_reach", 1, null, null, null,
                Objective("m_reach", "reach_altar", 1, "reach", "altar", markerX: 10f, markerZ: 10f)),
        ]);
        var s = new Session(data);
        s.Missions.TryStartMission("m_reach");
        float radius = s.Missions.Goals.ReachRadiusMeters;
        Assert.Equal(3.2f, radius);

        // The target id alone no longer completes it: the position decides (one rule, R4-08).
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("reach", "altar", 1, new Vector3(10f + radius + 0.1f, 0f, 10f))));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("reach", "another_place", 1, new Vector3(10f, 0f, 10f))));
        Assert.True(s.Missions.NotifyTrigger(new MissionTrigger("reach", "altar", 1, new Vector3(10f + radius - 0.1f, 5f, 10f))));
        Assert.Equal(MissionStatus.Completed, s.Missions.GetStatus("m_reach"));
    }

    [Fact]
    public void Stealth_PassesAtTheGoalOnlyWithoutAnAlarm()
    {
        var data = With(
        [
            Mission("m_sneak", 1, null, null, null,
                Objective("m_sneak", "sneak_ravine", 1, "stealth", "ravine", markerX: 0f, markerZ: 0f)),
        ]);
        var s = new Session(data);
        s.Missions.TryStartMission("m_sneak");
        var atGoal = new Vector3(s.Missions.Goals.StealthGoalRadiusMeters - 0.5f, 0f, 0f);

        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("stealth", "ravine", 1, atGoal, AlarmRaised: true)));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("stealth", "ravine", 1, atGoal * 3f)));
        Assert.True(s.Missions.Goals.IsWithinGoal(data.Missions["m_sneak"].Objectives[0], atGoal));
        Assert.True(s.Missions.NotifyTrigger(new MissionTrigger("stealth", "ravine", 1, atGoal)));
    }

    [Fact]
    public void Escort_WithoutTheMap_HasNoGoal_SoItsStartMarkerNeverCompletesIt()
    {
        // The marker columns name where the collector waits; the goal is the giver's map placement, which only the
        // world bindings know (completion with the map: MissionGuidanceAndHandlerTests).
        var data = With(
        [
            Mission("m_lead", 1, null, null, null,
                Objective("m_lead", "lead_collector", 1, "escort", "collector", markerX: 100f, markerZ: 0f)),
        ]);
        var s = new Session(data);
        s.Missions.TryStartMission("m_lead");

        Assert.Null(s.Missions.Goals.GoalOf(data.Missions["m_lead"].Objectives[0]));
        Assert.False(s.Missions.NotifyTrigger(new MissionTrigger("escort", "collector", 1, new Vector3(100f, 0f, 0f))));
        Assert.Equal("lead_collector", s.Current("m_lead"));
    }

    [Fact]
    public void RestoredJournal_ListsEntriesInStoryOrderNotIdOrder()
    {
        var data = With(
            [
                Mission("m_first", 1, null, null, null,
                    Objective("m_first", "first_talk", 1, "talk", "dlg_first_intro"),
                    Objective("m_first", "first_outro", 2, "talk", "zz_first_outro")),
                Mission("m_second", 2, "m_first", null, null,
                    Objective("m_second", "second_talk", 1, "talk", "dlg_second_intro"),
                    Objective("m_second", "second_outro", 2, "talk", "a_second_outro")),
            ],
            extraDialogues:
            [
                new DialogueDefinition("clue_second", "m_second", "fear_clue", "Rastro do segundo.",
                    [new DialogueLineDefinition(1, null, "fear", "Rastro.", null)]),
                new DialogueDefinition("clue_first", "m_first", "fear_clue", "Rastro do primeiro.",
                    [new DialogueLineDefinition(1, null, "fear", "Rastro.", null)]),
            ]);
        // The generated outros have no journal text; give them one through dialogues with the same ids.
        data = WithJournal(data, ("zz_first_outro", "Fim do primeiro."), ("a_second_outro", "Fim do segundo."));
        var runner = new DialogueRunner();

        // The save returns ids sorted by id (`ORDER BY dialogue_id`).
        runner.RestoreClues(["a_second_outro", "clue_first", "clue_second", "zz_first_outro"], data);

        Assert.Equal(
            ["Rastro do primeiro.", "Fim do primeiro.", "Rastro do segundo.", "Fim do segundo."],
            runner.JournalEntries);
    }

    private static GameDataSet WithJournal(GameDataSet data, params (string Id, string Text)[] entries)
    {
        var texts = entries.ToDictionary(e => e.Id, e => e.Text, StringComparer.Ordinal);
        var dialogues = data.Dialogues.Values
            .Select(d => texts.TryGetValue(d.Id, out var text) ? d with { JournalEntryText = text } : d)
            .ToList();
        return new GameDataSet(
            data.Elements.Values, data.Classes.Values, data.Zones.Values, data.Campfires.Values,
            data.DifficultyPresets.Values, data.LevelProgression.Values, data.BalanceConstants.Values,
            data.Items.Values, data.Skills.Values, data.SkillTreeNodes.Values, data.Npcs.Values,
            data.Missions.Values, dialogues, data.Shops.Values, data.Enemies.Values);
    }
}
