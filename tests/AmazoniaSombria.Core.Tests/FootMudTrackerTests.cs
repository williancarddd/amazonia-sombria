using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.World;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class FootMudTrackerTests
{
    private static SurfaceState NewGround() =>
        new(32f, new SurfaceDecayProfile(0f, 0f, 0f, 0f));

    private static FootMudTracker NewTracker() => new(FootMudProfile.Default);

    [Fact]
    public void FeetStartClean()
    {
        var tracker = NewTracker();

        Assert.Equal(0f, tracker.Load);
        Assert.False(tracker.IsDirty);
    }

    [Fact]
    public void SteppingInMudLoadsTheBootUpAndNeverPastFull()
    {
        var tracker = NewTracker();
        var ground = NewGround();

        var first = tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);
        Assert.Equal(FootMudProfile.DefaultPickupPerStep, first.LoadAfter, precision: 4);
        Assert.True(first.LeavesPrint, "A step in mud always presses a print.");
        Assert.Equal(0f, first.DepositedToGround);

        float previous = first.LoadAfter;
        for (int i = 0; i < 50; i++)
        {
            var mark = tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);
            Assert.True(mark.LoadAfter >= previous, "Pickup must never reduce the load.");
            Assert.True(mark.LoadAfter <= 1f, $"Load ran past full: {mark.LoadAfter:F4}.");
            previous = mark.LoadAfter;
        }

        Assert.True(previous > 0.99f, $"Fifty steps in mud should saturate the boot, got {previous:F4}.");
    }

    [Fact]
    public void WaterLoadsTheBootTheSameWayMudDoes()
    {
        var tracker = NewTracker();

        var mark = tracker.Step(SurfaceMaterial.Water, 0f, 0f, NewGround());

        Assert.Equal(FootMudProfile.DefaultPickupPerStep, mark.LoadAfter, precision: 4);
    }

    [Fact]
    public void WalkingOutOfTheCreekLeavesATrackThatThinsOutAndRunsDry()
    {
        var tracker = NewTracker();
        var ground = NewGround();

        for (int i = 0; i < 6; i++)
            tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);

        float loaded = tracker.Load;
        Assert.True(loaded > 0.9f);

        var deposits = new List<float>();
        int steps = 0;
        while (tracker.IsDirty && steps < 200)
        {
            float x = 2f + steps * 0.5f;
            var mark = tracker.Step(SurfaceMaterial.ForestFloor, x, 0f, ground);
            deposits.Add(mark.DepositedToGround);
            steps++;
        }

        Assert.True(steps is >= 12 and <= 30, $"Expected roughly twenty steps to walk it off, took {steps}.");
        Assert.Equal(0f, tracker.Load);

        // Each step leaves less than the one before: the track fades without a step counter.
        for (int i = 1; i < deposits.Count; i++)
            Assert.True(deposits[i] <= deposits[i - 1], $"Deposit {i} grew: {deposits[i - 1]:F4} -> {deposits[i]:F4}.");

        // Nothing is created out of thin air.
        Assert.True(deposits.Sum() <= loaded + 1e-4f, $"Deposited {deposits.Sum():F4} from a load of {loaded:F4}.");
    }

    [Fact]
    public void TheMudLandsInTheGroundWhereTheStepWasTaken()
    {
        var tracker = NewTracker();
        var ground = NewGround();
        tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);

        Assert.Equal(0f, ground.Sample(SurfaceChannel.MudLoad, 9f, -3f), precision: 4);

        var mark = tracker.Step(SurfaceMaterial.ForestFloor, 9f, -3f, ground);

        Assert.True(mark.DepositedToGround > 0f);
        Assert.True(ground.Sample(SurfaceChannel.MudLoad, 9f, -3f) > 0f, "The step must write mud at its own position.");
        Assert.Equal(0f, ground.Sample(SurfaceChannel.MudLoad, 20f, 20f), precision: 4);
    }

    [Fact]
    public void CleanFeetOnDryGroundChangeNothing()
    {
        var tracker = NewTracker();
        var ground = NewGround();

        var mark = tracker.Step(SurfaceMaterial.ForestFloor, 4f, 4f, ground);

        Assert.Equal(0f, mark.DepositedToGround);
        Assert.False(mark.LeavesPrint);
        Assert.Equal(0, ground.ActiveCellCount);
    }

    [Fact]
    public void OtherChannelsAreLeftAlone()
    {
        var tracker = NewTracker();
        var ground = NewGround();
        tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);
        tracker.Step(SurfaceMaterial.ForestFloor, 5f, 0f, ground);

        Assert.Equal(0f, ground.Sample(SurfaceChannel.Wetness, 5f, 0f), precision: 4);
        Assert.Equal(0f, ground.Sample(SurfaceChannel.Trample, 5f, 0f), precision: 4);
        Assert.Equal(0f, ground.Sample(SurfaceChannel.Scar, 5f, 0f), precision: 4);
    }

    [Fact]
    public void ResetWipesTheFeetClean()
    {
        var tracker = NewTracker();
        var ground = NewGround();
        tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);
        Assert.True(tracker.IsDirty);

        tracker.Reset();

        Assert.Equal(0f, tracker.Load);
        Assert.False(tracker.IsDirty);
    }

    [Fact]
    public void ADirtyBootStillPrintsOnStoneEvenThoughStoneTakesNoImpression()
    {
        var tracker = NewTracker();
        var ground = NewGround();
        tracker.Step(SurfaceMaterial.Mud, 0f, 0f, ground);

        var mark = tracker.Step(SurfaceMaterial.Stone, 3f, 0f, ground);

        Assert.True(mark.LeavesPrint);
        Assert.True(mark.DepositedToGround > 0f);
    }

    [Fact]
    public void ConstructorRejectsAMissingProfile() =>
        Assert.Throws<ArgumentNullException>(() => new FootMudTracker(null!));
}
