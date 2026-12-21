using System.Text.Json;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Events;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The boss scenes (<c>boss_phase</c> dialogues, §8.13/§8.18) and the epilogue's text, against the real content: each
/// scene is named by exactly one boss key and belongs to the mission that fights that boss; a bad reference fails the
/// strict catalog build; the epilogue strings exist.
/// </summary>
public sealed class BossSceneContentTests
{
    private static readonly GameDataSet Data = ContentTestSupport.LoadSeededGameData();

    private static IEnumerable<(string BossId, string Key, string DialogueId)> SceneReferences() =>
        Data.Enemies.Values.Where(e => e.IsBoss).SelectMany(e =>
        {
            var boss = BossEncounterProfile.From(e);
            var refs = new List<(string, string, string)>();
            if (boss.IntroDialogueId is { } intro)
                refs.Add((e.Id, "intro_dialogue_id", intro));
            if (boss.DefeatDialogueId is { } defeat)
                refs.Add((e.Id, "defeat_dialogue_id", defeat));
            return refs;
        });

    [Fact]
    public void Every_boss_phase_dialogue_is_named_by_exactly_one_boss_key()
    {
        var references = SceneReferences().ToList();
        var scenes = Data.Dialogues.Values.Where(d => d.IsBossPhase).ToList();

        Assert.NotEmpty(scenes);
        foreach (var scene in scenes)
        {
            Assert.True(references.Count(r => r.DialogueId == scene.Id) == 1,
                $"boss_phase dialogue '{scene.Id}' must be named by exactly one boss behavior_json key.");
            Assert.NotEmpty(scene.Lines);
        }
        Assert.All(references, r => Assert.True(Data.Dialogues[r.DialogueId].IsBossPhase, $"{r.BossId}.{r.Key} -> {r.DialogueId} is not boss_phase."));
    }

    [Fact]
    public void Every_boss_scene_belongs_to_the_mission_that_fights_its_boss()
    {
        foreach (var (bossId, key, dialogueId) in SceneReferences())
        {
            var scene = Data.Dialogues[dialogueId];
            var mission = Data.Missions[scene.MissionId!];
            Assert.True(mission.Objectives.Any(o => o.ObjectiveType == "boss" && o.TargetId == bossId),
                $"{bossId}.{key}: '{dialogueId}' is not a dialogue of a mission with a boss objective for {bossId}.");
        }
    }

    [Fact]
    public void The_two_scripted_scenes_are_bound_where_the_roteiro_plays_them()
    {
        var voiceEcho = BossEncounterProfile.From(Data.Enemies["voice_echo"]);
        var kaue = BossEncounterProfile.From(Data.Enemies["master_kaue"]);

        Assert.Equal("dlg_m4_echo", voiceEcho.IntroDialogueId);
        Assert.Null(voiceEcho.DefeatDialogueId);
        Assert.Equal("dlg_m8_fall", kaue.DefeatDialogueId);
        Assert.Null(kaue.IntroDialogueId);
        Assert.Null(BossEncounterProfile.From(Data.Enemies["void_anhanga"]).DefeatDialogueId);

        // The echo scene leaves a clue in the Diario; the fall of Kaue does not, and ends on a narrator line.
        Assert.False(string.IsNullOrWhiteSpace(Data.Dialogues["dlg_m4_echo"].JournalEntryText));
        Assert.Null(Data.Dialogues["dlg_m8_fall"].JournalEntryText);
        Assert.Null(Data.Dialogues["dlg_m8_fall"].Lines.OrderBy(l => l.LineOrder).Last().SpeakerNpcId);
    }

    private static GameDataSet WithBehavior(string enemyId, Func<string, string> edit) =>
        new(Data.Elements.Values, Data.Classes.Values, Data.Zones.Values, Data.Campfires.Values, Data.DifficultyPresets.Values,
            Data.LevelProgression.Values, Data.BalanceConstants.Values, Data.Items.Values, Data.Skills.Values,
            Data.SkillTreeNodes.Values, Data.Npcs.Values, Data.Missions.Values, Data.Dialogues.Values, Data.Shops.Values,
            Data.Enemies.Values.Select(e => e.Id == enemyId ? e with { BehaviorJson = edit(e.BehaviorJson) } : e));

    [Theory]
    [InlineData("dlg_does_not_exist", "does not exist")]
    [InlineData("dlg_m4_intro", "not 'boss_phase'")]
    [InlineData("dlg_m8_fall", "not a dialogue of the mission")]
    public void A_bad_boss_scene_reference_fails_the_strict_catalog_build(string dialogueId, string reason)
    {
        var broken = WithBehavior("voice_echo", json => json.Replace("\"dlg_m4_echo\"", $"\"{dialogueId}\"", StringComparison.Ordinal));

        var error = Assert.Throws<ContentValidationException>(() => EnemyBehaviorCatalog.Build(broken, ContentValidationMode.Strict));

        Assert.Equal("voice_echo", error.ContentId);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Closing_the_echo_scene_early_still_puts_its_clue_in_the_diario()
    {
        var events = new EventBus();
        var finished = new List<DialogueFinished>();
        events.Subscribe<DialogueFinished>(finished.Add);
        var runner = new DialogueRunner();
        Assert.True(runner.TryStart("dlg_m4_echo", Data, events));

        runner.Dismiss(events);

        Assert.Equal([Data.Dialogues["dlg_m4_echo"].JournalEntryText!], runner.JournalEntries);
        Assert.Single(finished);
    }

    [Fact]
    public void The_epilogue_text_and_lead_in_exist()
    {
        var text = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(ContentTestSupport.FindRepoRoot(), "Content", "Localization", "pt-BR.json")))!;

        foreach (string key in new[] { "ui.epilogue.title", "ui.epilogue.slide1", "ui.epilogue.slide2", "ui.epilogue.hint" })
            Assert.False(string.IsNullOrWhiteSpace(text.GetValueOrDefault(key)), $"Missing pt-BR key '{key}'.");
        Assert.True(Data.GetConstant(BalanceKeys.EpilogueDelaySeconds) > 0f);
    }

    [Fact]
    public void The_epilogue_follows_the_last_main_story_mission_of_the_data()
    {
        var final = CampaignStart.FinalMission(Data);

        Assert.NotNull(final);
        Assert.True(final.IsMainStory);
        Assert.Equal(Data.Missions.Values.Where(m => m.IsMainStory).Max(m => m.SequenceOrder), final.SequenceOrder);
        Assert.Null(final.UnlocksZoneId); // the ending opens no further zone
        Assert.DoesNotContain(Data.Missions.Values, m => m.PrerequisiteMissionId == final.Id);
    }
}
