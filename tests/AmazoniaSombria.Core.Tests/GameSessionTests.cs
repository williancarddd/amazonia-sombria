using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Session;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class GameSessionTests
{
    private static readonly DifficultyPresetDefinition Normal = new("normal", "Normal", 1f, 1f, 1f, 1f, 0.1f);
    private static readonly Vector3 Spawn = new(1f, 2f, 3f);

    private static GameSession NewSession(int slot = 2) => new(slot, Normal, "zone_start", "fire_start", Spawn);

    [Theory]
    [InlineData(-4, GameSession.MinSlotIndex)]
    [InlineData(0, GameSession.MinSlotIndex)]
    [InlineData(2, 2)]
    [InlineData(99, GameSession.MaxSlotIndex)]
    public void SlotIndex_IsClampedIntoTheValidRange(int requested, int expected) =>
        Assert.Equal(expected, NewSession(requested).SlotIndex);

    [Fact]
    public void NewSession_StartsAtTheStartingZoneAndFireWithTheSpawnAsRespawnPoint()
    {
        var session = NewSession();

        Assert.Equal("zone_start", session.CurrentZoneId);
        Assert.Equal("fire_start", session.ActiveCampfireId);
        Assert.Equal(Spawn, session.InitialPlayerPosition);
        Assert.Equal(Spawn, session.RespawnPosition);
        Assert.Equal(0, session.DeathCount);
        Assert.False(session.IsDying);
        Assert.Empty(session.DiscoveredCampfireIds);
        Assert.Null(session.LastAshRiteSaveSeconds);
        Assert.Same(Normal, session.Difficulty);
    }

    [Fact]
    public void AdvanceTime_AccumulatesPlayedAndSimulatedSeconds()
    {
        var session = NewSession();

        for (int i = 0; i < 60; i++)
            session.AdvanceTime(1f / 60f);

        Assert.Equal(1.0, session.PlayedSeconds, 4);
        Assert.Equal(1.0, session.SimulatedSeconds, 4);
    }

    [Fact]
    public void EnterZone_KeepsTheCurrentZoneWhenThePointIsInNoRegion()
    {
        var session = NewSession();

        session.EnterZone("zone_river");
        Assert.Equal("zone_river", session.CurrentZoneId);

        session.EnterZone(null);
        Assert.Equal("zone_river", session.CurrentZoneId);
    }

    [Fact]
    public void RestAtCampfire_MakesItTheRespawnFireAndRemembersItOnce()
    {
        var session = NewSession();
        var beside = new Vector3(10f, 0f, 12f);

        session.RestAtCampfire("fire_river", beside);
        session.RestAtCampfire("fire_river", beside);

        Assert.Equal("fire_river", session.ActiveCampfireId);
        Assert.Equal(beside, session.RespawnPosition);
        Assert.Equal(["fire_river"], session.DiscoveredCampfireIds);
        Assert.Equal(Spawn, session.InitialPlayerPosition);
    }

    [Fact]
    public void CompleteAshRite_MovesTheRespawnFireAndZoneAndStartsTheCooldownWithoutMarkingTheFireVisited()
    {
        var session = NewSession();
        session.AdvanceTime(125.9f);
        var arrival = new Vector3(40f, 1f, 41f);

        session.CompleteAshRite("fire_village", "zone_village", arrival);

        Assert.Equal("fire_village", session.ActiveCampfireId);
        Assert.Equal("zone_village", session.CurrentZoneId);
        Assert.Equal(arrival, session.RespawnPosition);
        Assert.Equal(session.PlayedSeconds, session.LastAshRitePlayedSeconds);
        Assert.Equal(125, session.LastAshRiteSaveSeconds);
        Assert.Empty(session.DiscoveredCampfireIds);
    }

    [Fact]
    public void DeathSequence_CountsDownByFixedStepsAndEndsOnce()
    {
        var session = NewSession();
        session.BeginDeathSequence(0.05f);
        Assert.True(session.IsDying);

        Assert.False(session.TickDeathSequence(0.02f));
        Assert.False(session.TickDeathSequence(0.02f));
        Assert.True(session.TickDeathSequence(0.02f));

        session.RecordDeath();
        session.EndDeathSequence();
        Assert.False(session.IsDying);
        Assert.Equal(1, session.DeathCount);
    }

    [Fact]
    public void RestoreFrom_ReplacesWhatTheSaveCarriesAndKeepsSlotAndDifficulty()
    {
        var session = NewSession(slot: 3);
        session.RestAtCampfire("fire_other", Spawn);

        session.RestoreFrom(Snapshot(lastRite: 90));

        Assert.Equal("Tainã", session.ProfileName);
        Assert.Equal("zone_saved", session.CurrentZoneId);
        Assert.Equal("fire_saved", session.ActiveCampfireId);
        Assert.Equal(1234.0, session.PlayedSeconds);
        Assert.Equal(7, session.DeathCount);
        Assert.Equal(["fire_a", "fire_saved"], session.DiscoveredCampfireIds.Order(StringComparer.Ordinal));
        Assert.Equal(90.0, session.LastAshRitePlayedSeconds);
        Assert.Equal(90, session.LastAshRiteSaveSeconds);
        Assert.Equal(3, session.SlotIndex);
        Assert.Same(Normal, session.Difficulty);
    }

    [Fact]
    public void RestoreFrom_WithoutARiteInTheSaveLeavesTheCooldownOver()
    {
        var session = NewSession();
        session.CompleteAshRite("fire_village", "zone_village", Spawn);

        session.RestoreFrom(Snapshot(lastRite: null));

        Assert.True(double.IsNegativeInfinity(session.LastAshRitePlayedSeconds));
        Assert.Null(session.LastAshRiteSaveSeconds);
    }

    [Fact]
    public void SetPlayerPositions_SetsTheResumePointAndTheRespawnPointSeparately()
    {
        var session = NewSession();
        var resume = new Vector3(5f, 0f, 6f);
        var respawn = new Vector3(7f, 0f, 8f);

        session.SetPlayerPositions(resume, respawn);

        Assert.Equal(resume, session.InitialPlayerPosition);
        Assert.Equal(respawn, session.RespawnPosition);
    }

    private static SessionSnapshot Snapshot(int? lastRite) => new(
        SlotIndex: 1, ProfileName: "Tainã", ClassId: "stone_warden", DifficultyId: "normal",
        Level: 2, CurrentXp: 10, UnspentAttributePts: 0, UnspentSkillPts: 0, CurrentHealth: 100f, CurrentSap: 60f,
        AmberBalance: 5, CurrentZoneId: "zone_saved", LastCampfireId: "fire_saved",
        WorldX: 10f, WorldY: 0f, WorldZ: 20f, TimeOfDayHours: 18f, PlayedSeconds: 1234, LastRespecPlayedSec: 0,
        DeathCount: 7, GameVersion: "0.1.0", Attributes: new AttributeBlock(5, 5, 5, 5),
        Inventory: [], Equipment: [], UnlockedZones: [], DiscoveredCampfires: ["fire_saved", "fire_a"],
        LastAshRitePlayedSec: lastRite);
}
