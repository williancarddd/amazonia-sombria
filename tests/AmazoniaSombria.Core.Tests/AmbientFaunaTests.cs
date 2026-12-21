using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>V110: the ambient fauna is raised near the player in its season, reacts to the player and never lingers.</summary>
public sealed class AmbientFaunaTests
{
    private static readonly AmbientFaunaTuning Tuning = new(
        SpawnIntervalSeconds: 10f, FlyoverAltitudeMeters: 14f, FlyoverSpeedMps: 7f, GroundSpawnRadiusMeters: 22f,
        DespawnRadiusMeters: 48f, JaguarFleeRadiusMeters: 11f, JaguarFleeSpeedMps: 5.5f, OwlWatchRadiusMeters: 10f,
        OwlFlyAwayRadiusMeters: 5f);

    private static AmbientFaunaSimulation Create(Func<float, float, bool>? ground = null) =>
        new(Tuning, seed: 1, ground ?? ((_, _) => true));

    private static void Run(AmbientFaunaSimulation sim, Vector2 player, float night, float seconds, bool quiet = false)
    {
        for (float t = 0f; t < seconds; t += 0.1f)
            sim.Update(0.1f, player, night, quiet);
    }

    private static HashSet<FaunaSpecies> Seen(AmbientFaunaSimulation sim, float night, float seconds)
    {
        var seen = new HashSet<FaunaSpecies>();
        for (float t = 0f; t < seconds; t += 0.1f)
        {
            sim.Update(0.1f, Vector2.Zero, night, quiet: false);
            foreach (var animal in sim.Animals)
                seen.Add(animal.Species);
        }
        return seen;
    }

    [Fact]
    public void By_day_the_flyers_and_the_jaguar_appear_but_the_owl_does_not()
    {
        var seen = Seen(Create(), night: 0f, seconds: 120f);

        Assert.Contains(FaunaSpecies.HarpyEagle, seen);
        Assert.Contains(FaunaSpecies.KingVulture, seen);
        Assert.Contains(FaunaSpecies.Jaguar, seen);
        Assert.DoesNotContain(FaunaSpecies.BarnOwl, seen);
    }

    [Fact]
    public void At_night_only_the_owl_appears()
    {
        var seen = Seen(Create(), night: 1f, seconds: 120f);

        Assert.Equal([FaunaSpecies.BarnOwl], seen.ToArray());
    }

    [Fact]
    public void Nothing_is_raised_while_quiet()
    {
        var sim = Create();
        Run(sim, Vector2.Zero, night: 0f, seconds: 120f, quiet: true);
        Assert.Empty(sim.Animals);
    }

    [Fact]
    public void There_is_at_most_one_animal_of_each_species()
    {
        var sim = Create();
        Run(sim, Vector2.Zero, night: 0f, seconds: 200f);
        Assert.All(sim.Animals.GroupBy(a => a.Species), group => Assert.Single(group));
    }

    [Fact]
    public void No_ground_animal_is_raised_where_there_is_no_open_ground()
    {
        var sim = Create(ground: (_, _) => false);
        Run(sim, Vector2.Zero, night: 0f, seconds: 120f);
        Assert.DoesNotContain(sim.Animals, a => a.Species == FaunaSpecies.Jaguar);
    }

    [Fact]
    public void The_jaguar_watches_then_bounds_away_when_the_player_comes_close_and_is_removed_far_away()
    {
        var sim = Create();
        var player = Vector2.Zero;
        Run(sim, player, night: 0f, seconds: 60f);
        var jaguar = sim.Animals.Single(a => a.Species == FaunaSpecies.Jaguar);
        Assert.Equal("idle", jaguar.Clip);
        Assert.Equal(0f, jaguar.Altitude);

        // The player walks up to the jaguar.
        var approach = jaguar.Position;
        Run(sim, approach * 0.97f, night: 0f, seconds: 0.5f);
        Assert.Equal("flee", jaguar.Clip);
        float before = Vector2.Distance(jaguar.Position, approach);
        Run(sim, approach * 0.97f, night: 0f, seconds: 1f);
        Assert.True(Vector2.Distance(jaguar.Position, approach) > before);

        Run(sim, approach * 0.97f, night: 0f, seconds: 20f);
        Assert.DoesNotContain(sim.Animals, a => a.Species == FaunaSpecies.Jaguar && a.Id == jaguar.Id);
    }

    [Fact]
    public void The_owl_turns_its_head_then_flies_off_and_is_removed()
    {
        var sim = Create();
        Run(sim, Vector2.Zero, night: 1f, seconds: 40f);
        var owl = sim.Animals.Single(a => a.Species == FaunaSpecies.BarnOwl);
        Assert.Equal("idle", owl.Clip);

        var near = owl.Position * 0.55f;       // inside the watch radius
        Run(sim, near, night: 1f, seconds: 0.3f);
        Assert.Equal("head_turn", owl.Clip);

        Run(sim, owl.Position * 0.9f, night: 1f, seconds: 0.3f); // inside the fly-away radius
        Assert.Equal("fly_away", owl.Clip);
        float altitude = owl.Altitude;
        Run(sim, owl.Position, night: 1f, seconds: 1f);
        Assert.True(owl.Altitude > altitude);

        Run(sim, owl.Position, night: 1f, seconds: 6f);
        Assert.DoesNotContain(sim.Animals, a => a.Id == owl.Id);
    }

    [Fact]
    public void The_harpy_crosses_at_altitude_and_leaves_the_activity_radius()
    {
        var sim = Create();
        FaunaAnimal? harpy = null;
        for (float t = 0f; t < 20f && harpy is null; t += 0.1f)
        {
            sim.Update(0.1f, Vector2.Zero, 0f, quiet: false);
            harpy = sim.Animals.FirstOrDefault(a => a.Species == FaunaSpecies.HarpyEagle);
        }
        Assert.NotNull(harpy);
        Assert.Equal(Tuning.FlyoverAltitudeMeters, harpy.Altitude);
        Assert.True(harpy.Clip is "glide" or "flap");

        int id = harpy.Id;
        Run(sim, Vector2.Zero, night: 0f, seconds: 20f);
        Assert.DoesNotContain(sim.Animals, a => a.Id == id);
    }

    [Fact]
    public void The_vulture_circles_around_a_fixed_point()
    {
        var sim = Create();
        Run(sim, Vector2.Zero, night: 0f, seconds: 30f);
        var vulture = sim.Animals.Single(a => a.Species == FaunaSpecies.KingVulture);
        var centre = vulture.Anchor;
        for (int i = 0; i < 20; i++)
        {
            sim.Update(0.5f, Vector2.Zero, 0f, quiet: false);
            Assert.InRange(Vector2.Distance(vulture.Position, centre), 6.9f, 7.1f);
        }
        Assert.Equal("circle", vulture.Clip);
    }
}
