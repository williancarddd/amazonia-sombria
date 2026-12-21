using AmazoniaSombria.Core.World;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class FloraRegistryTests
{
    private static readonly FloraProfile Fast =
        new(ScarredAtHealthFraction: 0.6f,
            ScarHealSeconds: 10f,
            BrokenToSproutSeconds: 20f,
            SproutToSaplingSeconds: 15f,
            SaplingToIntactSeconds: 25f);

    private static void Advance(FloraRegistry registry, float seconds)
    {
        for (float t = 0f; t < seconds; t += 0.5f)
            registry.Update(0.5f);
    }

    [Fact]
    public void FloraStartsWholeAndCostsNothingUntilSomethingHitsIt()
    {
        var registry = new FloraRegistry(Fast);
        var tree = registry.Register(maxHealth: 100f, destructible: true);

        Assert.Equal(FloraStage.Intact, registry.StageOf(tree));
        Assert.Equal(1f, registry.HealthFractionOf(tree), precision: 4);
        Assert.Equal(0, registry.DamagedCount);

        Advance(registry, 1000f);

        Assert.Equal(FloraStage.Intact, registry.StageOf(tree));
        Assert.Empty(registry.DrainChanged());
    }

    [Fact]
    public void ADentWoundsTheTrunkAndAFinishedJobFellsIt()
    {
        var registry = new FloraRegistry(Fast);
        var tree = registry.Register(100f, destructible: true);

        // Still above the scar threshold.
        var light = registry.ApplyDamage(tree, 30f);
        Assert.True(light.Accepted);
        Assert.False(light.StageChanged);
        Assert.Equal(FloraStage.Intact, light.Stage);

        var wound = registry.ApplyDamage(tree, 20f);
        Assert.True(wound.StageChanged);
        Assert.Equal(FloraStage.Scarred, wound.Stage);
        Assert.Equal(1, registry.DamagedCount);

        var felled = registry.ApplyDamage(tree, 100f);
        Assert.True(felled.StageChanged);
        Assert.Equal(FloraStage.Broken, felled.Stage);
        Assert.Equal(0f, felled.HealthFraction, precision: 4);
    }

    [Fact]
    public void AFelledTrunkGrowsBackThroughSproutAndSaplingToWhole()
    {
        var registry = new FloraRegistry(Fast);
        var tree = registry.Register(100f, destructible: true);
        registry.ApplyDamage(tree, 200f);
        Assert.Equal(FloraStage.Broken, registry.StageOf(tree));

        Advance(registry, 20f);
        Assert.Equal(FloraStage.Sprout, registry.StageOf(tree));

        Advance(registry, 15f);
        Assert.Equal(FloraStage.Sapling, registry.StageOf(tree));

        Advance(registry, 25f);
        Assert.Equal(FloraStage.Intact, registry.StageOf(tree));

        // Whole again means it can be felled again.
        Assert.Equal(1f, registry.HealthFractionOf(tree), precision: 4);
        Assert.Equal(0, registry.DamagedCount);
        Assert.Equal(FloraStage.Broken, registry.ApplyDamage(tree, 200f).Stage);
    }

    [Fact]
    public void AWoundNobodyFinishesClosesOverOnItsOwn()
    {
        var registry = new FloraRegistry(Fast);
        var tree = registry.Register(100f, destructible: true);
        registry.ApplyDamage(tree, 50f);
        Assert.Equal(FloraStage.Scarred, registry.StageOf(tree));

        Advance(registry, 10f);

        Assert.Equal(FloraStage.Intact, registry.StageOf(tree));
        Assert.Equal(1f, registry.HealthFractionOf(tree), precision: 4);
    }

    [Fact]
    public void HackingAtAStumpDoesNotResetItsRegrowth()
    {
        var registry = new FloraRegistry(Fast);
        var tree = registry.Register(100f, destructible: true);
        registry.ApplyDamage(tree, 200f);

        Advance(registry, 15f); // most of the way to sprouting

        var ignored = registry.ApplyDamage(tree, 500f);
        Assert.False(ignored.Accepted);
        Assert.Equal(FloraStage.Broken, ignored.Stage);

        Advance(registry, 5.5f);
        Assert.Equal(FloraStage.Sprout, registry.StageOf(tree));
    }

    [Fact]
    public void ALandmarkThatIsNotDestructibleNeverChanges()
    {
        var registry = new FloraRegistry(Fast);
        var samauma = registry.Register(100f, destructible: false);

        var result = registry.ApplyDamage(samauma, 10_000f);

        Assert.False(result.Accepted);
        Assert.False(result.StageChanged);
        Assert.Equal(FloraStage.Intact, registry.StageOf(samauma));
        Assert.Equal(1f, registry.HealthFractionOf(samauma), precision: 4);
    }

    [Fact]
    public void OnlyThePlantsThatMovedAreReported()
    {
        var registry = new FloraRegistry(Fast);
        var a = registry.Register(100f, true);
        _ = registry.Register(100f, true);
        var c = registry.Register(100f, true);

        registry.ApplyDamage(a, 200f);
        registry.ApplyDamage(c, 50f);

        var changed = registry.DrainChanged().ToList();
        Assert.Equal(2, changed.Count);
        Assert.Contains(a, changed);
        Assert.Contains(c, changed);

        registry.ClearChanged();
        Assert.Empty(registry.DrainChanged());
    }

    [Fact]
    public void AStumpStopsBlockingWhileASaplingBlocksAgain()
    {
        Assert.True(FloraProfile.BlocksMovement(FloraStage.Intact));
        Assert.True(FloraProfile.BlocksMovement(FloraStage.Scarred));
        Assert.False(FloraProfile.BlocksMovement(FloraStage.Broken));
        Assert.False(FloraProfile.BlocksMovement(FloraStage.Sprout));
        Assert.True(FloraProfile.BlocksMovement(FloraStage.Sapling));

        // Scale has to shrink monotonically down the damage path and grow back up.
        Assert.True(FloraProfile.ScaleFor(FloraStage.Broken) < FloraProfile.ScaleFor(FloraStage.Sapling));
        Assert.True(FloraProfile.ScaleFor(FloraStage.Sapling) < FloraProfile.ScaleFor(FloraStage.Intact));
    }

    [Fact]
    public void RestoreAllPutsTheForestBackForALoadedSave()
    {
        var registry = new FloraRegistry(Fast);
        var a = registry.Register(100f, true);
        var b = registry.Register(100f, true);
        registry.ApplyDamage(a, 200f);
        registry.ApplyDamage(b, 50f);
        registry.ClearChanged();

        registry.RestoreAll();

        Assert.Equal(FloraStage.Intact, registry.StageOf(a));
        Assert.Equal(FloraStage.Intact, registry.StageOf(b));
        Assert.Equal(0, registry.DamagedCount);
        Assert.Equal(2, registry.DrainChanged().Count);
    }

    [Fact]
    public void ADamagedSaplingStaysASaplingUntilItIsFelled()
    {
        // R2-06: the sapling's 55 % health is already below the 60 % scar threshold; a hit must not snap it to a
        // full-size scarred tree (and skip the regrowth).
        var profile = Fast with { SaplingHealthFraction = 0.55f, SproutHealthFraction = 0.2f };
        var registry = new FloraRegistry(profile);
        var tree = registry.Register(100f, destructible: true);
        registry.ApplyDamage(tree, 200f);
        Advance(registry, 20f + 15f);
        Assert.Equal(FloraStage.Sapling, registry.StageOf(tree));
        Assert.Equal(0.55f, registry.HealthFractionOf(tree), precision: 4);

        var hit = registry.ApplyDamage(tree, 10f);
        Assert.True(hit.Accepted);
        Assert.False(hit.StageChanged);
        Assert.Equal(FloraStage.Sapling, registry.StageOf(tree));
        Assert.Equal(0.55f, FloraProfile.ScaleFor(registry.StageOf(tree)));

        Assert.Equal(FloraStage.Broken, registry.ApplyDamage(tree, 100f).Stage);
    }

    [Fact]
    public void RegrowthHealthFractionsComeFromTheProfile()
    {
        var registry = new FloraRegistry(Fast with { SaplingHealthFraction = 0.4f, SproutHealthFraction = 0.1f });
        var tree = registry.Register(100f, destructible: true);
        registry.ApplyDamage(tree, 200f);

        Advance(registry, 20f);
        Assert.Equal(0.1f, registry.HealthFractionOf(tree), precision: 4);
        Advance(registry, 15f);
        Assert.Equal(0.4f, registry.HealthFractionOf(tree), precision: 4);
    }

    [Fact]
    public void BadInputIsRejected()
    {
        var registry = new FloraRegistry(Fast);
        Assert.Throws<ArgumentNullException>(() => new FloraRegistry(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => registry.Register(0f, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => registry.StageOf(new FloraId(5)));
        Assert.Throws<ArgumentOutOfRangeException>(() => registry.StageOf(FloraId.None));
    }
}
