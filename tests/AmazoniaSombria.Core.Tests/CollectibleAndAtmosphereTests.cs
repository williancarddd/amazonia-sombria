using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>Map pickups and Fear Traces (§8.20.12) and the atmosphere modulation of the day cycle (§8.20.11).</summary>
public sealed class CollectibleAndAtmosphereTests
{
    private static readonly PickupPlacement Belongings =
        new("jaguar_village:7", "jaguar_village", "hunter_tracks_bundle", 1, "m2_riverbank", Respawn: false, "torn_basket", new Vector2(10, 10));

    private static readonly PickupPlacement Herb =
        new("thorn_village:9", "thorn_village", "guarana_broth", 1, MissionId: null, Respawn: true, "guarana", new Vector2(20, 20));

    private static Func<string, MissionStatus> Status(MissionStatus status) => _ => status;

    [Fact]
    public void A_mission_pickup_lies_on_the_ground_only_while_its_mission_is_active()
    {
        var set = new CollectibleSet([Belongings], [], respawnSeconds: 600f);
        Assert.False(set.IsAvailable(Belongings, Status(MissionStatus.Available)));
        Assert.True(set.IsAvailable(Belongings, Status(MissionStatus.Active)));
        Assert.False(set.IsAvailable(Belongings, Status(MissionStatus.Completed)));
    }

    [Fact]
    public void A_pickup_taken_for_good_is_saved_and_never_returns()
    {
        var set = new CollectibleSet([Belongings], [], respawnSeconds: 600f);
        int before = set.Version;
        Assert.True(set.TryCollect(Belongings, Status(MissionStatus.Active)));
        Assert.False(set.TryCollect(Belongings, Status(MissionStatus.Active)));
        Assert.Equal(["jaguar_village:7"], set.CollectedKeys);
        Assert.True(set.Version > before);

        set.Update(10_000f);
        Assert.False(set.IsAvailable(Belongings, Status(MissionStatus.Active)));

        var reloaded = new CollectibleSet([Belongings], [], respawnSeconds: 600f);
        reloaded.Restore(set.CollectedKeys);
        Assert.False(reloaded.IsAvailable(Belongings, Status(MissionStatus.Active)));
    }

    [Fact]
    public void A_herb_regrows_after_the_respawn_time_and_is_not_saved()
    {
        var set = new CollectibleSet([Herb], [], respawnSeconds: 600f);
        Assert.True(set.TryCollect(Herb, Status(MissionStatus.Locked)));
        Assert.Empty(set.CollectedKeys);
        Assert.False(set.IsAvailable(Herb, Status(MissionStatus.Locked)));

        set.Update(599f);
        Assert.False(set.IsAvailable(Herb, Status(MissionStatus.Locked)));
        int version = set.Version;
        set.Update(2f);
        Assert.True(set.IsAvailable(Herb, Status(MissionStatus.Locked)));
        Assert.True(set.Version > version);
    }

    [Fact]
    public void A_fear_trace_waits_for_the_context_of_its_mission()
    {
        Assert.False(CollectibleSet.IsInvestigable("m3_thorns", Status(MissionStatus.Locked)));
        Assert.False(CollectibleSet.IsInvestigable("m3_thorns", Status(MissionStatus.Available)));
        Assert.True(CollectibleSet.IsInvestigable("m3_thorns", Status(MissionStatus.Active)));
        Assert.True(CollectibleSet.IsInvestigable("m3_thorns", Status(MissionStatus.Completed)));
        Assert.True(CollectibleSet.IsInvestigable(null, Status(MissionStatus.Locked)));
    }

    [Fact]
    public void The_neutral_atmosphere_leaves_the_day_cycle_untouched()
    {
        var plain = new TimeOfDay(startHour: 21f);
        var tinted = new TimeOfDay(startHour: 21f) { Atmosphere = AtmosphereState.Neutral };
        Assert.Equal(plain.FogColor, tinted.FogColor);
        Assert.Equal(plain.FogEnd, tinted.FogEnd);
        Assert.Equal(plain.AmbientColor, tinted.AmbientColor);
    }

    [Fact]
    public void An_atmosphere_tints_light_and_fog_but_not_the_night()
    {
        var plain = new TimeOfDay(startHour: 21f);
        var misty = new TimeOfDay(startHour: 21f)
        {
            Atmosphere = new AtmosphereState(new Vector3(0.8f, 1f, 0.9f), new Vector3(0.5f), new Vector3(0.9f), 0.6f),
        };
        Assert.Equal(plain.NightFactor, misty.NightFactor);
        Assert.Equal(plain.FogEnd * 0.6f, misty.FogEnd, 3);
        Assert.Equal(plain.SunLightColor.X * 0.5f, misty.SunLightColor.X, 4);
        Assert.Equal(plain.FogColor.X * 0.8f, misty.FogColor.X, 4);
    }
}
