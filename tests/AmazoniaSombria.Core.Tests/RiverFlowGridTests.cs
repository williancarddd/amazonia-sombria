using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class RiverFlowGridTests
{
    [Fact]
    public void Cells_in_the_river_band_carry_the_downstream_direction_and_dry_land_none()
    {
        // A river running east along z = 20, 4 m wide: band = 4 * 0.65 + 2.5 = 5.1 m either side of the axis.
        var river = new RiverLayout("r", [new RiverPoint(new Vector2(0, 20), 1f, 4f), new RiverPoint(new Vector2(40, 20), 0.5f, 4f)]);
        var grid = RiverFlowGrid.Build(50, 50, [river]);

        var onAxis = grid.FlowAt(20.5f, 20.5f);
        Assert.Equal(1f, onAxis.X, 2);
        Assert.Equal(0f, onAxis.Y, 2);
        Assert.Equal(1f, grid.FlowAt(20.5f, 24.5f).X, 2); // inside the band, outside the water itself
        Assert.Equal(Vector2.Zero, grid.FlowAt(20.5f, 30.5f)); // dry land
        Assert.Equal(Vector2.Zero, grid.FlowAt(-3f, 20f)); // outside the world
    }

    [Fact]
    public void The_nearest_segment_wins_where_two_bands_overlap()
    {
        // An L-shaped river: east along z = 10, then south along x = 30.
        var river = new RiverLayout("l", [
            new RiverPoint(new Vector2(0, 10), 1f, 4f), new RiverPoint(new Vector2(30, 10), 1f, 4f), new RiverPoint(new Vector2(30, 40), 1f, 4f)]);
        var grid = RiverFlowGrid.Build(50, 50, [river]);

        Assert.Equal(1f, grid.FlowAt(20.5f, 10.5f).X, 2);  // on the eastward leg
        Assert.Equal(1f, grid.FlowAt(30.5f, 30.5f).Y, 2);  // on the southward leg
    }
}
