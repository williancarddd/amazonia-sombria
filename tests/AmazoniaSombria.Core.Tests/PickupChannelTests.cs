using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class PickupChannelTests
{
    [Theory]
    [InlineData(0.0, 3.0f)]
    [InlineData(0.5, 4.5f)]
    [InlineData(1.0, 6.0f)]
    public void Start_RollsDurationBetweenMinAndMaxSeconds(double roll, float expectedDuration)
    {
        var channel = new PickupChannelState();
        channel.Start("zone:1", "dragonblood_extract", "Extrato de Sangue-de-Dragão", 1, new Vector3(4f, 0f, 5f), 3.0f, 6.0f, roll);

        Assert.True(channel.IsActive);
        Assert.Equal("zone:1", channel.PickupKey);
        Assert.Equal(expectedDuration, channel.DurationSeconds, 3);
        Assert.Equal(0f, channel.Progress, 3);
        Assert.Equal(expectedDuration, channel.RemainingSeconds, 3);
    }

    [Fact]
    public void Tick_AdvancesProgressAndCompletesAtDuration()
    {
        var channel = new PickupChannelState();
        channel.Start("zone:2", "guarana_broth", "Caldo de Guaraná", 2, Vector3.Zero, 3.0f, 6.0f, 0.5);

        Assert.False(channel.Tick(2.25f));
        Assert.Equal(0.5f, channel.Progress, 3);
        Assert.Equal(2.25f, channel.RemainingSeconds, 3);

        Assert.True(channel.Tick(2.25f));
        Assert.Equal(1.0f, channel.Progress, 3);
        Assert.Equal(0f, channel.RemainingSeconds, 3);
    }

    [Fact]
    public void HasMovedOutOfPosition_DetectsHorizontalDriftBeyondThreshold()
    {
        var start = new Vector3(10f, 2f, 10f);
        var channel = new PickupChannelState();
        channel.Start("zone:3", "resin_shard", "Estilhaço de Resina", 1, start, 3.0f, 6.0f, 0.25);

        Assert.False(channel.HasMovedOutOfPosition(new Vector3(10.2f, 2.5f, 10.1f)));
        Assert.True(channel.HasMovedOutOfPosition(new Vector3(10.5f, 2f, 10f)));

        channel.Cancel();
        Assert.False(channel.IsActive);
        Assert.False(channel.HasMovedOutOfPosition(new Vector3(50f, 0f, 50f)));
    }
}
