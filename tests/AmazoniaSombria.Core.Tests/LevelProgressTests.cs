using AmazoniaSombria.Core.Progression;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>The XP bar shows progress inside the current level, not total XP over the next level's total (R5-03).</summary>
public sealed class LevelProgressTests
{
    [Fact]
    public void Progress_starts_empty_after_each_level_up_and_fills_within_the_level()
    {
        // Test curve: level n starts at (n - 1)² × 100 total XP (L2 = 100, L3 = 400, L4 = 900).
        var data = TestGameDataFactory.CreateDefault();
        var state = new PlayerProgressionState();

        Assert.Equal(0f, LevelingService.GetLevelProgress(state, data), 3);

        LevelingService.AddXp(state, 50, TestGameDataFactory.StandardDifficulty, data);
        Assert.Equal(1, state.Level);
        Assert.Equal(0.5f, LevelingService.GetLevelProgress(state, data), 3);

        LevelingService.AddXp(state, 350, TestGameDataFactory.StandardDifficulty, data);
        Assert.Equal(3, state.Level);
        Assert.Equal(400, state.Xp);
        Assert.Equal(0f, LevelingService.GetLevelProgress(state, data), 3);

        LevelingService.AddXp(state, 250, TestGameDataFactory.StandardDifficulty, data);
        Assert.Equal(3, state.Level);
        Assert.Equal(0.5f, LevelingService.GetLevelProgress(state, data), 3);
    }

    [Fact]
    public void Progress_is_full_at_the_last_level()
    {
        var data = TestGameDataFactory.CreateDefault();
        var state = new PlayerProgressionState();

        LevelingService.AddXp(state, 9_999_999, TestGameDataFactory.StandardDifficulty, data);

        Assert.Equal(LevelingService.MaxLevel, state.Level);
        Assert.Equal(1f, LevelingService.GetLevelProgress(state, data), 3);
    }
}
