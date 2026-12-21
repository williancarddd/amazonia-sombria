using System.Text.Json.Nodes;
using AmazoniaSombria.Client.Scenes.Loading;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Infrastructure.Sqlite;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// V64: a bad enemy row in Release shows the recoverable loading error, like any failed loading stage. The session (and
/// with it <see cref="EnemyBehaviorCatalog"/>) is built in <c>GameplayScene.InitializeRpgAndHudStage</c>, a stage the
/// <see cref="LoadingScene"/> runs under its <c>IsFatal</c> filter; these tests pin what reaches that filter.
/// </summary>
public sealed class LoadingFailureTests
{
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(TestPaths.RepoRoot, "Content", "Data", "game_data.db")).Load());

    [Theory]
    [InlineData("touched_shade", "leash_radius_m")]
    [InlineData("void_anhanga", "phases")]
    public void A_missing_required_key_in_release_is_a_content_error_the_loading_screen_recovers_from(string enemyId, string key)
    {
        var broken = WithoutBehaviorKey(Data.Value, enemyId, key);

        // Lenient (Release) only ignores unknown keys: a missing required value still fails the build, as content.
        var error = Assert.Throws<ContentValidationException>(() => EnemyBehaviorCatalog.Build(broken, ContentValidationMode.Lenient));
        Assert.Equal(enemyId, error.ContentId);
        Assert.Contains(key, error.Message, StringComparison.Ordinal);
        Assert.False(LoadingScene.IsFatal(error));
    }

    [Fact]
    public void Only_process_level_failures_bypass_the_loading_error_screen()
    {
#pragma warning disable CA2201 // the runtime-reserved type is built only to feed the filter, never thrown
        Assert.True(LoadingScene.IsFatal(new OutOfMemoryException()));
#pragma warning restore CA2201
        Assert.True(LoadingScene.IsFatal(new InsufficientExecutionStackException()));
        Assert.False(LoadingScene.IsFatal(new KeyNotFoundException()));
        Assert.False(LoadingScene.IsFatal(new InvalidOperationException()));
    }

    private static GameDataSet WithoutBehaviorKey(GameDataSet data, string enemyId, string key)
    {
        var behavior = JsonNode.Parse(data.Enemies[enemyId].BehaviorJson)!.AsObject();
        Assert.True(behavior.Remove(key), $"{enemyId} has no '{key}' to remove.");
        var broken = data.Enemies[enemyId] with { BehaviorJson = behavior.ToJsonString() };
        return new GameDataSet(
            data.Elements.Values, data.Classes.Values, data.Zones.Values, data.Campfires.Values, data.DifficultyPresets.Values,
            data.LevelProgression.Values, data.BalanceConstants.Values, data.Items.Values, data.Skills.Values,
            data.SkillTreeNodes.Values, data.Npcs.Values, data.Missions.Values, data.Dialogues.Values, data.Shops.Values,
            data.Enemies.Values.Select(e => e.Id == enemyId ? broken : e));
    }
}
