using AmazoniaSombria.Core.World;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class SeasonCycleTests
{
    private static readonly SeasonProfile Profile =
        new(SeasonLengthSeconds: 100f, WaterAmplitudeMetres: 1.4f, RainWetnessPerSecond: 0.05f);

    private static SeasonCycle New(Season start = Season.Cheia) => new(Profile, start);

    [Fact]
    public void TheYearRunsCheiaVazanteEstioTormenta()
    {
        var cycle = New();
        var seen = new List<Season>();

        // One full year in ten-second steps, recording each season as it is entered.
        for (int i = 0; i < 40; i++)
        {
            if (seen.Count == 0 || seen[^1] != cycle.Current)
                seen.Add(cycle.Current);
            cycle.Update(10f);
        }

        Assert.Equal(
            [Season.Cheia, Season.Vazante, Season.Estio, Season.Tormenta, Season.Cheia],
            seen);
    }

    [Fact]
    public void ItStartsInTheMiddleOfTheSeasonAskedFor()
    {
        foreach (var season in Enum.GetValues<Season>())
        {
            var cycle = New(season);
            Assert.Equal(season, cycle.Current);
            Assert.Equal(0.5f, cycle.SeasonProgress, precision: 3);
        }
    }

    [Fact]
    public void TheWaterPeaksInCheiaAndBottomsOutInEstio()
    {
        var atCheia = New(Season.Cheia);
        var atEstio = New(Season.Estio);

        Assert.Equal(Profile.WaterAmplitudeMetres, atCheia.WaterLevelOffsetMetres, precision: 3);
        Assert.Equal(-Profile.WaterAmplitudeMetres, atEstio.WaterLevelOffsetMetres, precision: 3);

        // The shoulder seasons sit between the two extremes, not at them.
        foreach (var shoulder in new[] { Season.Vazante, Season.Tormenta })
        {
            float offset = New(shoulder).WaterLevelOffsetMetres;
            Assert.InRange(offset, -0.3f, 0.3f);
        }
    }

    [Fact]
    public void TheLevelNeverStepsAtASeasonBoundary()
    {
        var cycle = New();
        float previous = cycle.WaterLevelOffsetMetres;
        float biggestJump = 0f;

        // A year at half-second resolution: the level must move smoothly the whole way round.
        for (int i = 0; i < 800; i++)
        {
            cycle.Update(0.5f);
            biggestJump = MathF.Max(biggestJump, MathF.Abs(cycle.WaterLevelOffsetMetres - previous));
            previous = cycle.WaterLevelOffsetMetres;
        }

        // 0.5 s of a 400 s year moves the cosine by at most ~0.011 m at the steepest point.
        Assert.True(biggestJump < 0.02f, $"Water level stepped by {biggestJump:F4} m in half a second.");
    }

    [Fact]
    public void TheWaterFallsThroughVazanteAndClimbsThroughTormenta()
    {
        Assert.False(New(Season.Vazante).WaterIsRising, "Vazante means the water is pulling back.");
        Assert.True(New(Season.Tormenta).WaterIsRising, "Tormenta means the water is coming back up.");
    }

    [Fact]
    public void RainFallsInTormentaAndNotInEstio()
    {
        Assert.True(New(Season.Tormenta).RainIntensity > 0.9f, "Tormenta is the downpour.");
        Assert.Equal(0f, New(Season.Estio).RainIntensity, precision: 3);
        Assert.InRange(New(Season.Cheia).RainIntensity, 0f, 0.5f); // the wet season still gets some
        Assert.Equal(0f, New(Season.Vazante).RainIntensity, precision: 3);
    }

    [Fact]
    public void RainIntensityStaysNormalised()
    {
        var cycle = New();
        for (int i = 0; i < 800; i++)
        {
            cycle.Update(0.5f);
            Assert.InRange(cycle.RainIntensity, 0f, 1f);
            Assert.InRange(cycle.WaterLevelOffsetMetres, -Profile.WaterAmplitudeMetres - 1e-3f, Profile.WaterAmplitudeMetres + 1e-3f);
        }
    }

    [Fact]
    public void TheYearWrapsWithoutDrifting()
    {
        var cycle = New();
        float startOffset = cycle.WaterLevelOffsetMetres;

        for (int i = 0; i < 10; i++)
            cycle.Update(Profile.YearLengthSeconds);

        Assert.Equal(Season.Cheia, cycle.Current);
        Assert.Equal(startOffset, cycle.WaterLevelOffsetMetres, precision: 3);
        Assert.InRange(cycle.NormalizedYear, 0f, 1f);
    }

    [Fact]
    public void APositionInTheYearCanBeRestoredExactly()
    {
        var cycle = New();
        cycle.Update(137f);
        float year = cycle.NormalizedYear;
        float offset = cycle.WaterLevelOffsetMetres;
        var season = cycle.Current;

        var restored = New(Season.Estio);
        restored.SetNormalizedYear(year);

        Assert.Equal(season, restored.Current);
        Assert.Equal(offset, restored.WaterLevelOffsetMetres, precision: 4);
    }

    [Fact]
    public void TimeScaleAndBadInputAreHandled()
    {
        var cycle = New();
        float before = cycle.NormalizedYear;
        cycle.Update(0f);
        cycle.Update(-5f);
        Assert.Equal(before, cycle.NormalizedYear, precision: 5);

        cycle.TimeScale = 4f;
        cycle.Update(10f);
        Assert.True(cycle.NormalizedYear > before);

        Assert.Throws<ArgumentNullException>(() => new SeasonCycle(null!));
    }
}
