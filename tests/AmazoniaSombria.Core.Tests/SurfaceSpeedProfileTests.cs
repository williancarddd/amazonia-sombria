using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.World;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class SurfaceSpeedProfileTests
{
    /// <summary>
    /// Distinct sentinels, none of them 1.0, so a material that slipped through the switch default
    /// (which returns 1.0) shows up as both a duplicate and a 1.0.
    /// </summary>
    private static readonly SurfaceSpeedProfile Sentinels =
        new(11f, 12f, 13f, 14f, 15f, 16f, 17f, 18f, 19f, 20f);

    [Fact]
    public void EveryMaterialMapsToItsOwnFootingValue()
    {
        var materials = Enum.GetValues<SurfaceMaterial>();
        var values = materials.Select(Sentinels.MultiplierFor).ToList();

        Assert.DoesNotContain(1f, values); // 1.0 means the switch default swallowed a material
        Assert.Equal(values.Count, values.Distinct().Count());
        Assert.Equal(10, materials.Length); // guards the §8.20.5 material set against silent drift
    }

    [Fact]
    public void MudDragsWaterIsNeutralAndPackedTrailIsFastest()
    {
        var p = SurfaceSpeedProfile.Default;

        Assert.True(p.Mud < p.ForestFloor, "Mud must be slower than loose litter.");
        Assert.Equal(1f, p.Water);
        Assert.Equal(1f, p.ShallowWater);
        Assert.True(p.Dirt > p.ForestFloor, "A worn trail is the reward for wearing it in.");

        // Nothing should be fast enough to feel like a different game.
        foreach (var m in Enum.GetValues<SurfaceMaterial>())
        {
            float v = p.MultiplierFor(m);
            Assert.InRange(v, 0.4f, 1.15f);
        }
    }

    [Fact]
    public void AnUnknownMaterialFallsBackToNeutralFooting() =>
        Assert.Equal(1f, SurfaceSpeedProfile.Default.MultiplierFor((SurfaceMaterial)999));
}
