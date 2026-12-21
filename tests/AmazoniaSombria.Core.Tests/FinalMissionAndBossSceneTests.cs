using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Events;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// The campaign's last mission is derived from the data (it ends the story and opens the epilogue), and a one-shot boss
/// scene (<c>boss_phase</c> dialogue) keeps its journal clue when the player closes it early.
/// </summary>
public sealed class FinalMissionAndBossSceneTests
{
    [Fact]
    public void The_final_mission_is_the_main_story_mission_with_the_highest_sequence()
    {
        var data = MissionTestData.Story();

        var final = CampaignStart.FinalMission(data);

        Assert.NotNull(final);
        Assert.Equal(MissionTestData.DuskMission, final.Id);
        Assert.Equal(data.Missions.Values.Where(m => m.IsMainStory).Max(m => m.SequenceOrder), final.SequenceOrder);
    }

    [Fact]
    public void A_side_mission_after_the_story_never_ends_the_campaign()
    {
        var story = MissionTestData.Story().Missions.Values.ToList();
        var side = MissionTestData.Mission("m_side", 99, MissionTestData.DuskMission, null, null,
            MissionTestData.Objective("m_side", "side_talk", 1, "talk", "dlg_side_intro")) with { IsMainStory = false };
        story.Add(side);

        var final = CampaignStart.FinalMission(MissionTestData.With(story));

        Assert.Equal(MissionTestData.DuskMission, final!.Id);
    }

    [Fact]
    public void Equal_sequences_are_broken_by_id_and_no_story_means_no_final_mission()
    {
        var a = MissionTestData.Mission("m_b", 5, null, null, null, MissionTestData.Objective("m_b", "b1", 1, "talk", "dlg_b"));
        var b = MissionTestData.Mission("m_a", 5, null, null, null, MissionTestData.Objective("m_a", "a1", 1, "talk", "dlg_a"));

        Assert.Equal("m_a", CampaignStart.FinalMission(MissionTestData.With([a, b]))!.Id);
        Assert.Null(CampaignStart.FinalMission(MissionTestData.With([a with { IsMainStory = false }])));
    }

    private static (GameDataSet Data, EventBus Events, List<object> Seen) BossSceneData()
    {
        var mission = MissionTestData.Story().Missions[MissionTestData.CallMission];
        var scene = new DialogueDefinition("dlg_boss_scene", mission.Id, DialogueDefinition.BossPhaseTrigger, "Uma voz chamou do fundo da gruta.",
            [new DialogueLineDefinition(1, "anciao_terra", "echo", "Primeira fala.", null),
             new DialogueLineDefinition(2, null, "dark", "Segunda fala.", null)]);
        var ordinary = new DialogueDefinition("dlg_ordinary", mission.Id, "npc_ambient", "Uma pista comum.",
            [new DialogueLineDefinition(1, "anciao_terra", "neutral", "Fala comum.", null)]);
        var data = MissionTestData.With(MissionTestData.Story().Missions.Values.ToList(), [scene, ordinary]);
        var events = new EventBus();
        var seen = new List<object>();
        events.Subscribe<DialogueFinished>(e => seen.Add(e));
        events.Subscribe<ClueDiscovered>(e => seen.Add(e));
        return (data, events, seen);
    }

    [Fact]
    public void Closing_a_boss_scene_early_still_finishes_it_and_records_its_clue_once()
    {
        var (data, events, seen) = BossSceneData();
        var runner = new DialogueRunner();
        Assert.True(runner.TryStart("dlg_boss_scene", data, events));

        runner.Dismiss(events);

        Assert.False(runner.IsActive);
        Assert.Equal(["Uma voz chamou do fundo da gruta."], runner.JournalEntries);
        Assert.Contains(runner.DiscoveredClueDialogueIds, id => id == "dlg_boss_scene");
        Assert.Single(seen.OfType<DialogueFinished>());
        Assert.Single(seen.OfType<ClueDiscovered>());

        // Played again (it never is in the game), the clue is not duplicated.
        Assert.True(runner.TryStart("dlg_boss_scene", data, events));
        runner.Dismiss(events);
        Assert.Single(runner.JournalEntries);
    }

    [Fact]
    public void Closing_an_ordinary_dialogue_only_cancels_it()
    {
        var (data, events, seen) = BossSceneData();
        var runner = new DialogueRunner();
        Assert.True(runner.TryStart("dlg_ordinary", data, events));

        runner.Dismiss(events);

        Assert.False(runner.IsActive);
        Assert.Empty(runner.JournalEntries);
        Assert.Empty(seen);
    }

    [Fact]
    public void Advancing_a_boss_scene_line_by_line_ends_the_same_way()
    {
        var (data, events, seen) = BossSceneData();
        var runner = new DialogueRunner();
        Assert.True(runner.TryStart("dlg_boss_scene", data, events));

        Assert.True(runner.Advance(events));
        Assert.Null(runner.CurrentLine!.SpeakerNpcId); // the narrator line has no speaker
        Assert.False(runner.Advance(events));

        Assert.Single(runner.JournalEntries);
        Assert.Single(seen.OfType<DialogueFinished>());
    }
}
