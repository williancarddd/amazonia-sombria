using System.Text.Json;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Infrastructure.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Campaign integrity checks against the real <c>Content/Data/game_data.db</c>: linear M1..M8 mission chain with
/// handled objective types, enemy and boss-chain references, difficulty preset ordering, level progression curve,
/// and mission dialogue speaker/portrait resolution.
/// </summary>
public sealed class CampaignChainTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load());
    private static readonly Lazy<AssetCatalog> Assets = new(() =>
        new AssetCatalog(Path.Combine(Root, "docs", "GDD_ASSETS.json"), Path.Combine(Root, "Content")));

    private static readonly HashSet<string> ValidPortraitMoods = new(StringComparer.Ordinal)
    {
        "neutral", "tense", "fear", "dark", "echo", "revealed",
    };

    [Fact]
    public void R_MissionsM1ToM8_FormOneLinearAcyclicChainWithHandledObjectives()
    {
        var data = Data.Value;
        var ordered = data.Missions.Values.OrderBy(m => m.SequenceOrder).ToArray();

        Assert.Equal(8, ordered.Length);
        Assert.Equal(Enumerable.Range(1, 8), ordered.Select(m => m.SequenceOrder));
        for (int i = 0; i < ordered.Length; i++)
            Assert.StartsWith($"m{i + 1}_", ordered[i].Id, StringComparison.Ordinal);

        // Single root with no orphan missions: only M1 has no prerequisite.
        Assert.Null(ordered[0].PrerequisiteMissionId);
        Assert.Single(ordered, m => m.PrerequisiteMissionId is null);

        for (int i = 1; i < ordered.Length; i++)
        {
            string? prereq = ordered[i].PrerequisiteMissionId;
            Assert.False(string.IsNullOrWhiteSpace(prereq), $"Mission '{ordered[i].Id}' has no prerequisite.");
            Assert.True(data.Missions.ContainsKey(prereq!), $"Mission '{ordered[i].Id}' references missing prerequisite '{prereq}'.");
            Assert.Equal(ordered[i - 1].Id, prereq);
        }

        // Verify no cycles exist when walking prerequisites from every mission to the root.
        foreach (var mission in ordered)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var current = mission;
            while (current.PrerequisiteMissionId is { } prereqId)
            {
                Assert.True(visited.Add(current.Id), $"Cycle detected in mission prerequisites involving '{current.Id}'.");
                current = data.Missions[prereqId];
            }
            Assert.Equal(ordered[0].Id, current.Id);
        }

        // Every mission has at least one objective and every objective type is handled by ObjectiveHandlerRegistry.
        var registry = ObjectiveHandlerRegistry.CreateDefault(new ObjectiveGoals(data));
        foreach (var mission in ordered)
        {
            Assert.NotEmpty(mission.Objectives);
            var steps = mission.Objectives.OrderBy(o => o.StepOrder).ToArray();
            Assert.Equal(Enumerable.Range(1, steps.Length), steps.Select(o => o.StepOrder));

            foreach (var objective in steps)
            {
                Assert.NotNull(registry.Get(objective.ObjectiveType));
            }
        }
    }

    [Fact]
    public void R_BossAndEliminateObjectives_AndSucceededByChains_ReferenceExistingEnemies()
    {
        var data = Data.Value;

        foreach (var mission in data.Missions.Values)
        {
            foreach (var objective in mission.Objectives)
            {
                if (objective.ObjectiveType is not ("boss" or "eliminate"))
                    continue;

                Assert.False(string.IsNullOrWhiteSpace(objective.TargetId),
                    $"Objective '{objective.Id}' ({objective.ObjectiveType}) has no target_id.");
                Assert.True(data.Enemies.TryGetValue(objective.TargetId!, out var enemy),
                    $"Objective '{objective.Id}' references unknown enemy '{objective.TargetId}'.");

                if (objective.ObjectiveType == "boss")
                    Assert.True(enemy!.IsBoss, $"Boss objective '{objective.Id}' targets non-boss enemy '{enemy.Id}'.");
            }
        }

        // Every enemy with succeeded_by in behavior_json points to an existing distinct enemy.
        foreach (var enemy in data.Enemies.Values)
        {
            using var doc = JsonDocument.Parse(enemy.BehaviorJson);
            if (!doc.RootElement.TryGetProperty("succeeded_by", out var prop) || prop.ValueKind == JsonValueKind.Null)
                continue;

            Assert.Equal(JsonValueKind.String, prop.ValueKind);
            string? successorId = prop.GetString();
            Assert.False(string.IsNullOrWhiteSpace(successorId), $"Enemy '{enemy.Id}' has an empty succeeded_by.");
            Assert.NotEqual(enemy.Id, successorId);
            Assert.True(data.Enemies.ContainsKey(successorId!),
                $"Enemy '{enemy.Id}' has succeeded_by '{successorId}', which does not exist.");
        }

        // Final boss chain: master_kaue -> void_anhanga.
        Assert.True(data.Enemies.TryGetValue("master_kaue", out var kaue) && kaue.IsBoss);
        Assert.True(data.Enemies.TryGetValue("void_anhanga", out var anhanga) && anhanga.IsBoss);
        Assert.Equal("void_anhanga", BossEncounterProfile.From(kaue).SucceededById);
        Assert.Null(BossEncounterProfile.From(anhanga).SucceededById);

        var m8BossTargets = data.Missions["m8_dead_lights"].Objectives
            .Where(o => o.ObjectiveType == "boss")
            .OrderBy(o => o.StepOrder)
            .Select(o => o.TargetId ?? string.Empty)
            .ToArray();
        Assert.Equal(["master_kaue", "void_anhanga"], m8BossTargets);
    }

    [Fact]
    public void R_DifficultyPresets_ContainEasyNormalHard_WithPositiveMonotonicMultipliers()
    {
        var presets = Data.Value.DifficultyPresets;

        Assert.True(presets.TryGetValue("easy", out var easy), "Missing 'easy' difficulty preset.");
        Assert.True(presets.TryGetValue("normal", out var normal), "Missing 'normal' difficulty preset.");
        Assert.True(presets.TryGetValue("hard", out var hard), "Missing 'hard' difficulty preset.");

        foreach (var preset in presets.Values)
        {
            Assert.True(preset.EnemyHealthMult > 0f, $"Preset '{preset.Id}' has non-positive enemy_health_mult.");
            Assert.True(preset.EnemyDamageMult > 0f, $"Preset '{preset.Id}' has non-positive enemy_damage_mult.");
            Assert.True(preset.XpGainMult > 0f, $"Preset '{preset.Id}' has non-positive xp_gain_mult.");
            Assert.True(preset.AmberDropMult > 0f, $"Preset '{preset.Id}' has non-positive amber_drop_mult.");
            Assert.True(preset.DeathDurabilityLoss > 0f && preset.DeathDurabilityLoss <= 1f,
                $"Preset '{preset.Id}' has out-of-range death_durability_loss ({preset.DeathDurabilityLoss}).");
        }

        Assert.True(hard.EnemyHealthMult >= normal.EnemyHealthMult && normal.EnemyHealthMult >= easy.EnemyHealthMult,
            $"Expected enemy_health_mult hard ({hard.EnemyHealthMult}) >= normal ({normal.EnemyHealthMult}) >= easy ({easy.EnemyHealthMult}).");
        Assert.True(hard.EnemyDamageMult >= normal.EnemyDamageMult && normal.EnemyDamageMult >= easy.EnemyDamageMult,
            $"Expected enemy_damage_mult hard ({hard.EnemyDamageMult}) >= normal ({normal.EnemyDamageMult}) >= easy ({easy.EnemyDamageMult}).");
        Assert.True(hard.DeathDurabilityLoss >= normal.DeathDurabilityLoss && normal.DeathDurabilityLoss >= easy.DeathDurabilityLoss,
            $"Expected death_durability_loss hard ({hard.DeathDurabilityLoss}) >= normal ({normal.DeathDurabilityLoss}) >= easy ({easy.DeathDurabilityLoss}).");
    }

    [Fact]
    public void R_LevelProgression_CoversLevels1To15_WithStrictlyIncreasingCumulativeXp()
    {
        var progression = Data.Value.LevelProgression;

        Assert.Equal(15, progression.Count);
        for (int level = 1; level <= 15; level++)
            Assert.True(progression.ContainsKey(level), $"Missing level_progression row for level {level}.");

        Assert.Equal(0, progression[1].RequiredTotalXp);
        for (int level = 2; level <= 15; level++)
        {
            int previousXp = progression[level - 1].RequiredTotalXp;
            int currentXp = progression[level].RequiredTotalXp;
            Assert.True(currentXp > previousXp,
                $"Level {level} cumulative XP ({currentXp}) must be strictly greater than level {level - 1} ({previousXp}).");
        }
    }

    [Fact]
    public void R_MissionDialogues_ExistAndResolveAllSpeakersAndPortraits()
    {
        var data = Data.Value;
        var assets = Assets.Value;

        // Validates every reminder_dialogue declared in mission_objectives.world_behavior_json.
        _ = new ObjectiveGuidance(data);

        // Every talk objective references an existing non-empty dialogue.
        foreach (var mission in data.Missions.Values)
        {
            foreach (var objective in mission.Objectives.Where(o => o.ObjectiveType == "talk"))
            {
                Assert.False(string.IsNullOrWhiteSpace(objective.TargetId),
                    $"Talk objective '{objective.Id}' has no target_id.");
                Assert.True(data.Dialogues.TryGetValue(objective.TargetId!, out var dialogue),
                    $"Talk objective '{objective.Id}' references missing dialogue '{objective.TargetId}'.");
                Assert.NotEmpty(dialogue!.Lines);
            }
        }

        // Every dialogue has lines, valid mission reference, and resolvable speaker & portrait references.
        foreach (var dialogue in data.Dialogues.Values)
        {
            if (dialogue.MissionId is not null)
                Assert.True(data.Missions.ContainsKey(dialogue.MissionId),
                    $"Dialogue '{dialogue.Id}' references unknown mission '{dialogue.MissionId}'.");

            Assert.NotEmpty(dialogue.Lines);

            foreach (var line in dialogue.Lines)
            {
                Assert.False(string.IsNullOrWhiteSpace(line.Text),
                    $"Dialogue '{dialogue.Id}' line {line.LineOrder} has empty text.");
                Assert.Contains(line.PortraitMood, ValidPortraitMoods);

                if (line.SpeakerNpcId is null)
                    continue;

                Assert.True(data.Npcs.TryGetValue(line.SpeakerNpcId, out var npc),
                    $"Dialogue '{dialogue.Id}' line {line.LineOrder} references unknown speaker '{line.SpeakerNpcId}'.");
                Assert.False(string.IsNullOrWhiteSpace(npc!.PortraitAssetId),
                    $"Speaker NPC '{npc.Id}' (dialogue '{dialogue.Id}') has no portrait_asset_id.");
                Assert.True(assets.Entries.ContainsKey(npc.PortraitAssetId!),
                    $"Speaker NPC '{npc.Id}' references unknown portrait asset '{npc.PortraitAssetId}'.");

                // PortraitCache tries the mood variant first when non-neutral and falls back to the base portrait.
                string basePortraitPath = assets.ResolvePortrait(npc.PortraitAssetId!, npc.Id, variant: null);
                Assert.True(File.Exists(basePortraitPath),
                    $"Base portrait for speaker '{npc.Id}' not found at '{basePortraitPath}'.");
            }
        }
    }
}
