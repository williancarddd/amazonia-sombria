using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>§6.1 interpolation: actors remember where each fixed step started, and views draw between the two.</summary>
public sealed class ActorInterpolationTests
{
    [Fact]
    public void A_new_actor_draws_at_its_spawn_whatever_the_alpha()
    {
        var actor = new Actor("enemy", Faction.Hostile, new Vector3(3f, 0f, 4f));
        Assert.Equal(actor.Position, actor.PreviousPosition);
        Assert.Equal(actor.Position, actor.GetInterpolatedPosition(0f));
        Assert.Equal(actor.Position, actor.GetInterpolatedPosition(0.7f));
        Assert.False(actor.MovedLastStep());
    }

    [Fact]
    public void A_moving_actor_draws_between_the_previous_and_the_current_step()
    {
        var actor = new Actor("enemy", Faction.Hostile, Vector3.Zero);
        actor.BeginFixedStep();
        actor.Position = new Vector3(0.06f, 0f, 0f); // one step at 3.6 m/s

        Assert.Equal(Vector3.Zero, actor.GetInterpolatedPosition(0f));
        Assert.Equal(0.03f, actor.GetInterpolatedPosition(0.5f).X, 5);
        Assert.Equal(actor.Position, actor.GetInterpolatedPosition(1f));
        Assert.Equal(actor.Position, actor.GetInterpolatedPosition(3f)); // alpha is clamped
        Assert.True(actor.MovedLastStep());

        // A frame that runs no step keeps both ends, so the walk state does not flicker between frames.
        Assert.True(actor.MovedLastStep());

        // The next step that does not move it reports standing.
        actor.BeginFixedStep();
        Assert.False(actor.MovedLastStep());
        Assert.Equal(actor.Position, actor.GetInterpolatedPosition(0.25f));
    }

    [Fact]
    public void A_teleport_inside_one_step_snaps_instead_of_sliding()
    {
        var actor = new Actor("player", Faction.Player, Vector3.Zero);
        actor.BeginFixedStep();
        actor.Position = new Vector3(Actor.InterpolationSnapDistanceMeters + 1f, 0f, 0f);
        Assert.Equal(actor.Position, actor.GetInterpolatedPosition(0.1f));
    }

    [Fact]
    public void The_registry_starts_a_step_for_every_actor()
    {
        var registry = new ActorRegistry();
        var a = registry.Register(new Actor("a", Faction.Hostile, Vector3.Zero));
        var b = registry.Register(new Actor("b", Faction.Neutral, Vector3.One));
        a.Position = new Vector3(1f, 0f, 0f);
        b.Position = new Vector3(2f, 1f, 1f);

        registry.BeginFixedStep();

        Assert.Equal(a.Position, a.PreviousPosition);
        Assert.Equal(b.Position, b.PreviousPosition);
    }
}
