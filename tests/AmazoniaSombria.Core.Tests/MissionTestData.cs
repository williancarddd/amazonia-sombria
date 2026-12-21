using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// Story-shaped mission content for the mission tests, on top of <see cref="TestGameDataFactory"/>: the same objective
/// sequences as the real M1 (talk → path → hunt → talk), M2 (talk → collect → talk) and M6 (talk → defend with
/// time_on_complete → talk), with neutral test ids.
/// </summary>
internal static class MissionTestData
{
    public const string CallMission = "m_call";
    public const string TracesMission = "m_traces";
    public const string NightMission = "m_night";
    public const string DuskMission = "m_dusk";
    public const string BelongingsItem = "dragonblood_extract";

    public static MissionObjectiveDefinition Objective(
        string missionId, string id, int step, string type, string? target, int count = 1,
        float? markerX = null, float? markerZ = null, string? worldBehaviorJson = null) =>
        new(id, missionId, step, type, $"Objetivo {id}", target, count, markerX, markerZ, worldBehaviorJson);

    public static MissionDefinition Mission(
        string id, int sequence, string? prerequisite, string? forcedTimeOfDay, string? unlocksZone,
        params MissionObjectiveDefinition[] objectives) =>
        new(id, sequence, true, $"Missão {id}", "Resumo.", "zona_vila", "anciao_terra", 1, forcedTimeOfDay, 8,
            100, 10, null, null, unlocksZone, prerequisite, objectives);

    /// <summary>M1-, M2- and M6-shaped missions plus a dusk mission with no release objective.</summary>
    public static GameDataSet Story() => With(
        [
            Mission(CallMission, 1, null, "day", "zona_mata_densa",
                Objective(CallMission, "call_talk", 1, "talk", "dlg_call_intro"),
                Objective(CallMission, "call_path", 2, "choose_class", null),
                Objective(CallMission, "call_hunt", 3, "eliminate", "rastreador", 2),
                Objective(CallMission, "call_outro", 4, "talk", "dlg_call_outro")),
            Mission(TracesMission, 2, CallMission, "day", null,
                Objective(TracesMission, "traces_talk", 1, "talk", "dlg_traces_intro"),
                Objective(TracesMission, "traces_collect", 2, "collect", BelongingsItem, 3),
                Objective(TracesMission, "traces_outro", 3, "talk", "dlg_traces_outro")),
            Mission(NightMission, 3, TracesMission, "night", null,
                Objective(NightMission, "night_talk", 1, "talk", "dlg_night_intro"),
                Objective(NightMission, "night_waves", 2, "defend", "camp_wave", 3,
                    worldBehaviorJson: """{"enemies":["rastreador"],"time_on_complete":"dawn"}"""),
                Objective(NightMission, "night_outro", 3, "talk", "dlg_night_outro")),
            Mission(DuskMission, 4, NightMission, "dusk", null,
                Objective(DuskMission, "dusk_talk", 1, "talk", "dlg_dusk_intro"),
                Objective(DuskMission, "dusk_outro", 2, "talk", "dlg_dusk_outro")),
        ]);

    /// <summary>The default test content with <paramref name="missions"/> replacing its missions.</summary>
    public static GameDataSet With(
        IReadOnlyList<MissionDefinition> missions,
        IEnumerable<DialogueDefinition>? extraDialogues = null,
        IEnumerable<BalanceConstantDefinition>? constants = null)
    {
        var baseData = TestGameDataFactory.CreateDefault();
        var dialogues = missions
            .SelectMany(m => m.Objectives
                .Where(o => o.ObjectiveType == "talk" && o.TargetId is not null)
                .Select(o => new DialogueDefinition(o.TargetId!, m.Id,
                    o.StepOrder == 1 ? "mission_start" : "mission_end", null,
                    [new DialogueLineDefinition(1, "anciao_terra", "neutral", "Fala.", null)])))
            .Concat(extraDialogues ?? [])
            .ToList();

        return new GameDataSet(
            elements: baseData.Elements.Values,
            classes: baseData.Classes.Values,
            zones: baseData.Zones.Values,
            campfires: baseData.Campfires.Values,
            difficultyPresets: baseData.DifficultyPresets.Values,
            levelProgression: baseData.LevelProgression.Values,
            balanceConstants: constants ?? baseData.BalanceConstants.Values,
            items: baseData.Items.Values,
            skills: baseData.Skills.Values,
            skillTreeNodes: baseData.SkillTreeNodes.Values,
            npcs: baseData.Npcs.Values,
            missions: missions,
            dialogues: dialogues,
            shops: baseData.Shops.Values,
            enemies: baseData.Enemies.Values);
    }
}
