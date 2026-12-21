using AmazoniaSombria.Core.Spatial;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public class GridRaycasterTests
{
    /// <summary>A 1 m thick, 5 m tall wall crossing the X axis at <paramref name="x"/>.</summary>
    private static SpatialHashGrid GridWithWallAt(float x)
    {
        var grid = new SpatialHashGrid(cellSizeMeters: 4f);
        grid.AddStaticBlocker(new BoundingBox(new Vector3(x - 0.5f, 0f, -6f), new Vector3(x + 0.5f, 5f, 6f)));
        return grid;
    }

    [Fact]
    public void OpenAirIsNeverBlocked()
    {
        var grid = GridWithWallAt(50f);

        Assert.Equal(0f, GridRaycaster.BlockedLength(grid, new Vector3(0f, 1.5f, 0f), new Vector3(0f, 1.5f, 20f)));
        Assert.False(GridRaycaster.IsSegmentBlocked(grid, new Vector3(0f, 1.5f, 0f), new Vector3(0f, 1.5f, 20f)));
    }

    [Fact]
    public void ThinWallIsMeasuredNotSteppedOver()
    {
        var grid = GridWithWallAt(10f);

        float blocked = GridRaycaster.BlockedLength(grid, new Vector3(0f, 1.5f, 0f), new Vector3(20f, 1.5f, 0f));

        Assert.Equal(1f, blocked, 0.01f);
        Assert.True(GridRaycaster.IsSegmentBlocked(grid, new Vector3(0f, 1.5f, 0f), new Vector3(20f, 1.5f, 0f)));
    }

    [Fact]
    public void OverlappingBlockersAreCountedOnce()
    {
        var grid = new SpatialHashGrid(cellSizeMeters: 4f);
        grid.AddStaticBlocker(new BoundingBox(new Vector3(9f, 0f, -2f), new Vector3(11f, 4f, 2f)));
        grid.AddStaticBlocker(new BoundingBox(new Vector3(10f, 0f, -2f), new Vector3(12f, 4f, 2f)));

        float blocked = GridRaycaster.BlockedLength(grid, new Vector3(0f, 1f, 0f), new Vector3(20f, 1f, 0f));

        Assert.Equal(3f, blocked, 0.01f); // 9 → 12, not 2 m + 2 m
    }

    [Fact]
    public void SeparateBlockersAccumulate()
    {
        var grid = new SpatialHashGrid(cellSizeMeters: 4f);
        grid.AddStaticBlocker(new BoundingBox(new Vector3(4f, 0f, -2f), new Vector3(5f, 4f, 2f)));
        grid.AddStaticBlocker(new BoundingBox(new Vector3(12f, 0f, -2f), new Vector3(13f, 4f, 2f)));

        Assert.Equal(2f, GridRaycaster.BlockedLength(grid, new Vector3(0f, 1f, 0f), new Vector3(20f, 1f, 0f)), 0.01f);
    }

    [Fact]
    public void SegmentFullyInsideABlockerIsFullyBlocked()
    {
        var grid = new SpatialHashGrid(cellSizeMeters: 4f);
        grid.AddStaticBlocker(new BoundingBox(new Vector3(-10f, -10f, -10f), new Vector3(10f, 10f, 10f)));

        var from = new Vector3(-5f, 0f, -5f);
        var to = new Vector3(5f, 0f, 5f);

        Assert.Equal(Vector3.Distance(from, to), GridRaycaster.BlockedLength(grid, from, to), 0.01f);
        Assert.Equal(1f, GridRaycaster.BlockedFraction(grid, from, to), 0.001f);
    }

    [Fact]
    public void PathAboveTheBlockerIsClear()
    {
        var grid = GridWithWallAt(10f); // 5 m tall

        Assert.Equal(0f, GridRaycaster.BlockedLength(grid, new Vector3(0f, 9f, 0f), new Vector3(20f, 9f, 0f)));
    }

    [Fact]
    public void BlockerBehindTheListenerDoesNotCount()
    {
        var grid = GridWithWallAt(-5f);

        Assert.Equal(0f, GridRaycaster.BlockedLength(grid, new Vector3(0f, 1.5f, 0f), new Vector3(20f, 1.5f, 0f)));
    }

    [Fact]
    public void DegenerateSegmentIsClear()
    {
        var grid = new SpatialHashGrid(cellSizeMeters: 4f);
        grid.AddStaticBlocker(new BoundingBox(new Vector3(-1f, -1f, -1f), new Vector3(1f, 1f, 1f)));

        Assert.Equal(0f, GridRaycaster.BlockedLength(grid, Vector3.Zero, Vector3.Zero));
        Assert.Equal(0f, GridRaycaster.BlockedFraction(grid, Vector3.Zero, Vector3.Zero));
    }
}
