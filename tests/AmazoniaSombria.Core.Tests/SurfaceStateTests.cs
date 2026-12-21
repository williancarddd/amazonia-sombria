using AmazoniaSombria.Core.World;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class SurfaceStateTests
{
    private const float HalfSize = 16f;

    private static SurfaceState Build(
        float wetness = 0f,
        float mud = 0f,
        float trample = 0f,
        float scar = 0f,
        float cellSize = SurfaceState.DefaultCellSizeMetres) =>
        new(HalfSize, new SurfaceDecayProfile(wetness, mud, trample, scar), cellSize);

    [Fact]
    public void Deposit_RaisesTheSampleAtTheCentreAndFallsOffToZeroAtTheRim()
    {
        var state = Build();

        state.Deposit(SurfaceChannel.Trample, 0f, 0f, amount: 1f, radiusMetres: 2f);

        float centre = state.Sample(SurfaceChannel.Trample, 0f, 0f);
        float middle = state.Sample(SurfaceChannel.Trample, 1f, 0f);
        float rim = state.Sample(SurfaceChannel.Trample, 2f, 0f);
        float beyond = state.Sample(SurfaceChannel.Trample, 3f, 0f);

        // The nearest cell centres sit half a cell diagonally off the deposit point (0.354 m at a 0.5 m
        // cell), which the linear falloff over a 2 m radius discounts by about 18%. That softening is
        // what keeps a stamp from showing hard cell edges.
        Assert.True(centre > 0.78f, $"Centre should be close to saturated, was {centre:F3}.");
        Assert.True(middle < centre && middle > 0f, $"Falloff should be monotonic, centre {centre:F3} vs middle {middle:F3}.");

        // At the rim the bilinear filter still reaches cells just inside the disc, so the stamp fades
        // out over one more cell rather than ending on a hard edge.
        Assert.True(rim < 0.1f, $"Rim should be nearly gone, was {rim:F3}.");
        Assert.Equal(0f, beyond, precision: 3);
    }

    [Fact]
    public void Deposit_SaturatesAtOneInsteadOfWrappingAround()
    {
        var state = Build();

        for (int i = 0; i < 40; i++)
            state.DepositPoint(SurfaceChannel.MudLoad, 3f, -4f, amount: 0.5f);

        Assert.Equal(1f, state.SampleCell(SurfaceChannel.MudLoad, 3f, -4f), precision: 3);
    }

    [Fact]
    public void Channels_AreIndependentOfEachOther()
    {
        var state = Build();

        state.DepositPoint(SurfaceChannel.Wetness, 0f, 0f, 0.8f);

        Assert.True(state.SampleCell(SurfaceChannel.Wetness, 0f, 0f) > 0.7f);
        Assert.Equal(0f, state.SampleCell(SurfaceChannel.MudLoad, 0f, 0f), precision: 3);
        Assert.Equal(0f, state.SampleCell(SurfaceChannel.Trample, 0f, 0f), precision: 3);
        Assert.Equal(0f, state.SampleCell(SurfaceChannel.Scar, 0f, 0f), precision: 3);
    }

    [Fact]
    public void OutsideTheGrid_SamplesAsZeroAndDepositsAreDropped()
    {
        var state = Build();

        state.Deposit(SurfaceChannel.Wetness, HalfSize + 50f, 0f, 1f, 2f);
        state.DepositPoint(SurfaceChannel.Wetness, 0f, -HalfSize - 50f, 1f);

        Assert.Equal(0, state.ActiveCellCount);
        Assert.Equal(0f, state.Sample(SurfaceChannel.Wetness, HalfSize + 50f, 0f), precision: 3);
    }

    [Fact]
    public void OnlyWrittenCellsAreTracked_AndTheyAreReleasedOnceFullyDecayed()
    {
        var state = Build(trample: 0.5f);
        Assert.Equal(0, state.ActiveCellCount);

        state.Deposit(SurfaceChannel.Trample, 0f, 0f, 1f, 1f);
        int painted = state.ActiveCellCount;
        Assert.True(painted > 0, "A deposit must mark cells active.");

        // 0.5 per second empties a saturated channel in two seconds; three is comfortably past that.
        for (int i = 0; i < 180; i++)
            state.Update(1f / 60f);

        Assert.Equal(0, state.ActiveCellCount);
        Assert.Equal(0f, state.Sample(SurfaceChannel.Trample, 0f, 0f), precision: 3);
    }

    [Fact]
    public void AVerySlowRate_StillDecays_BecauseTheFractionalStepIsCarriedAsDebt()
    {
        // 0.0025/s over a 1/60 s frame is 0.0425 of a byte: subtracting it per frame as an integer
        // would truncate to zero and the channel would never fade at all.
        var state = Build(trample: SurfaceDecayProfile.DefaultTramplePerSecond);
        state.DepositPoint(SurfaceChannel.Trample, 0f, 0f, 1f);
        float before = state.SampleCell(SurfaceChannel.Trample, 0f, 0f);

        for (int i = 0; i < 600; i++) // 10 s
            state.Update(1f / 60f);

        float after = state.SampleCell(SurfaceChannel.Trample, 0f, 0f);
        Assert.True(after < before, $"Channel never decayed: {before:F4} -> {after:F4}.");
        Assert.True(after > 0.9f, $"Decay ran far too fast for 10 s: {after:F4}.");
    }

    [Fact]
    public void AZeroRateChannel_KeepsItsValueForTheWholeSession()
    {
        var state = Build(wetness: 0.5f, scar: SurfaceDecayProfile.DefaultScarPerSecond);
        state.DepositPoint(SurfaceChannel.Scar, 2f, 2f, 1f);
        state.DepositPoint(SurfaceChannel.Wetness, 2f, 2f, 1f);

        for (int i = 0; i < 1200; i++) // 20 s
            state.Update(1f / 60f);

        Assert.Equal(1f, state.SampleCell(SurfaceChannel.Scar, 2f, 2f), precision: 3);
        Assert.Equal(0f, state.SampleCell(SurfaceChannel.Wetness, 2f, 2f), precision: 3);
        Assert.True(state.ActiveCellCount > 0, "A permanent scar must keep its cell alive.");
    }

    [Fact]
    public void Update_IsANoOpWithoutElapsedTimeOrWrittenCells()
    {
        var state = Build(trample: 0.5f);
        state.Update(1f / 60f); // nothing painted yet

        state.DepositPoint(SurfaceChannel.Trample, 0f, 0f, 1f);
        state.Update(0f);
        state.Update(-1f);

        Assert.Equal(1f, state.SampleCell(SurfaceChannel.Trample, 0f, 0f), precision: 3);
    }

    [Theory]
    [InlineData(0.35f)]  // a footprint: smaller than the 0.354 m between diagonal cell centres
    [InlineData(0.1f)]   // far smaller than a cell
    [InlineData(0.01f)]
    public void ADiscTooSmallToCoverACellCentreStillLandsSomewhere(float radius)
    {
        var state = Build();

        // Offset so the point sits near a cell corner, the worst case for covering any centre.
        state.Deposit(SurfaceChannel.MudLoad, 9f, -3f, amount: 0.5f, radiusMetres: radius);

        Assert.True(state.ActiveCellCount > 0, $"A {radius:F2} m stamp wrote nothing at all.");
        Assert.True(
            state.SampleCell(SurfaceChannel.MudLoad, 9f, -3f) > 0f,
            $"A {radius:F2} m stamp missed the cell holding its own centre.");
    }

    [Fact]
    public void Clear_EmptiesEveryChannelAndReleasesEveryCell()
    {
        var state = Build();
        state.Deposit(SurfaceChannel.MudLoad, 0f, 0f, 1f, 3f);
        state.Deposit(SurfaceChannel.Scar, -5f, 5f, 1f, 2f);

        state.Clear();

        Assert.Equal(0, state.ActiveCellCount);
        Assert.Equal(0f, state.Sample(SurfaceChannel.MudLoad, 0f, 0f), precision: 3);
        Assert.Equal(0f, state.Sample(SurfaceChannel.Scar, -5f, 5f), precision: 3);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void TheGridCoversTheWholeRegionAndMapsWorldMetresToCells(float cellSize)
    {
        var state = Build(cellSize: cellSize);

        Assert.Equal((int)(HalfSize * 2f / cellSize), state.Resolution);

        // Two points inside the same cell share a value; a point a cell away does not.
        state.DepositPoint(SurfaceChannel.Trample, 0f, 0f, 1f);
        Assert.Equal(1f, state.SampleCell(SurfaceChannel.Trample, cellSize * 0.4f, 0f), precision: 3);
        Assert.Equal(0f, state.SampleCell(SurfaceChannel.Trample, cellSize * 1.6f, 0f), precision: 3);
    }

    [Fact]
    public void TheSameWritesProduceTheSameGrid_SoAReplayedSessionMatches()
    {
        var a = Build(wetness: 0.1f, mud: 0.05f, trample: 0.02f);
        var b = Build(wetness: 0.1f, mud: 0.05f, trample: 0.02f);

        foreach (var state in new[] { a, b })
        {
            for (int step = 0; step < 50; step++)
            {
                float x = -8f + step * 0.3f;
                state.Deposit(SurfaceChannel.Trample, x, x * 0.2f, 0.14f, 0.45f);
                state.Deposit(SurfaceChannel.Wetness, x, x * 0.2f, 0.3f, 0.55f);
                state.Update(1f / 60f);
            }
        }

        Assert.Equal(a.ActiveCellCount, b.ActiveCellCount);
        for (int step = 0; step < 50; step++)
        {
            float x = -8f + step * 0.3f;
            Assert.Equal(
                a.Sample(SurfaceChannel.Trample, x, x * 0.2f),
                b.Sample(SurfaceChannel.Trample, x, x * 0.2f),
                precision: 6);
        }
    }

    [Fact]
    public void ConstructorRejectsADegenerateGrid()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceState(0f, SurfaceDecayProfile.Default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SurfaceState(HalfSize, SurfaceDecayProfile.Default, 0f));
        Assert.Throws<ArgumentNullException>(() => new SurfaceState(HalfSize, null!));
    }
}
