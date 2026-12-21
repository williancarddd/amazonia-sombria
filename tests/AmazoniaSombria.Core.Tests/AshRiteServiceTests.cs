using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class AshRiteServiceTests
{
    private static WorldLayout CreateTestLayout(params CampfirePlacement[] campfires) => new()
    {
        Width = 100f,
        Depth = 100f,
        Regions = [],
        Ground = new GroundMaterialGrid(10, 10, new GroundMaterial[100]),
        Blockers = [],
        Cover = [],
        WaterBodies = [],
        Rivers = [],
        ScatterAreas = [],
        Props = [],
        PlayerStarts = [],
        Campfires = campfires,
        Npcs = [],
        Shops = [],
        Spawners = [],
        RootSeals = [],
        ObjectiveMarkers = [],
        Triggers = [],
    };

    private static GameDataSet WithBossArenaAndAshRite(float cooldownSeconds)
    {
        var baseData = TestGameDataFactory.CreateDefault();
        var zones = baseData.Zones.Values.ToList();
        zones.Add(new ZoneDefinition(
            "zona_cratera", "Cratera Final", "Arena final.", null, 9, 5, 1.5f,
            IsBossArena: true, IsUnlockedInitially: true));

        var campfires = baseData.Campfires.Values.ToList();
        campfires.Add(new CampfireDefinition(
            "fogueira_cratera", "zona_cratera", "Marco da Cratera", 80f, 0f, 80f, AllowsRespec: false));

        var constants = baseData.BalanceConstants.Values
            .Where(c => c.Id != AshRiteService.CooldownConstantId && c.Id != AshRiteService.ChannelConstantId)
            .ToList();
        constants.Add(new BalanceConstantDefinition(
            AshRiteService.CooldownConstantId, cooldownSeconds, "seconds", "Test cooldown"));
        constants.Add(new BalanceConstantDefinition(
            AshRiteService.ChannelConstantId, 0f, "seconds", "Test channel"));

        return new GameDataSet(
            elements: baseData.Elements.Values,
            classes: baseData.Classes.Values,
            zones: zones,
            campfires: campfires,
            difficultyPresets: baseData.DifficultyPresets.Values,
            levelProgression: baseData.LevelProgression.Values,
            balanceConstants: constants,
            items: baseData.Items.Values,
            skills: baseData.Skills.Values,
            skillTreeNodes: baseData.SkillTreeNodes.Values,
            npcs: baseData.Npcs.Values,
            missions: baseData.Missions.Values,
            dialogues: baseData.Dialogues.Values,
            shops: baseData.Shops.Values,
            enemies: baseData.Enemies.Values);
    }

    [Fact]
    public void GetVillageBaseDestinations_ListsOnlyVillageBasesAndExcludesBossArenas()
    {
        var data = WithBossArenaAndAshRite(cooldownSeconds: 0f);
        var layout = CreateTestLayout(
            new CampfirePlacement("fogueira_vila", new Vector2(10f, 12f)),
            new CampfirePlacement("fogueira_trilha", new Vector2(45f, 30f)),
            new CampfirePlacement("fogueira_cratera", new Vector2(80f, 80f)));
        var seals = new RootSealSet(data);

        var destinations = AshRiteService.GetVillageBaseDestinations(data, layout, seals, "zona_vila");

        Assert.Equal(2, destinations.Count);
        Assert.Equal("zona_vila", destinations[0].ZoneId);
        Assert.True(destinations[0].IsUnlocked);
        Assert.True(destinations[0].IsCurrentZone);
        Assert.Equal(new Vector2(10f, 12f), destinations[0].CampfirePosition);

        Assert.Equal("zona_mata_densa", destinations[1].ZoneId);
        Assert.False(destinations[1].IsUnlocked);
        Assert.False(destinations[1].IsCurrentZone);
        Assert.DoesNotContain(destinations, d => d.ZoneId == "zona_cratera");
    }

    [Fact]
    public void CanTeleportToZone_AllowsUnlimitedInDevRejectsBossArenaSealedAndEnforcesCooldownWhenSet()
    {
        var devData = WithBossArenaAndAshRite(cooldownSeconds: 0f);
        var layout = CreateTestLayout(
            new CampfirePlacement("fogueira_vila", new Vector2(10f, 12f)),
            new CampfirePlacement("fogueira_trilha", new Vector2(45f, 30f)),
            new CampfirePlacement("fogueira_cratera", new Vector2(80f, 80f)));
        var seals = new RootSealSet(devData);

        // Unlocked village base succeeds even immediately after a previous use when cooldown == 0
        Assert.True(AshRiteService.CanTeleportToZone(
            "zona_vila", devData, layout, seals, playedSeconds: 10.0, lastAshRitePlayedSeconds: 9.9,
            out var dest, out var reason, out int rem));
        Assert.NotNull(dest);
        Assert.Null(reason);
        Assert.Equal(0, rem);

        // Sealed village rejected
        Assert.False(AshRiteService.CanTeleportToZone(
            "zona_mata_densa", devData, layout, seals, playedSeconds: 10.0, lastAshRitePlayedSeconds: double.NegativeInfinity,
            out _, out reason, out _));
        Assert.Equal("zone_sealed", reason);

        // Boss arena rejected even when unlocked
        Assert.False(AshRiteService.CanTeleportToZone(
            "zona_cratera", devData, layout, seals, playedSeconds: 10.0, lastAshRitePlayedSeconds: double.NegativeInfinity,
            out _, out reason, out _));
        Assert.Equal("boss_arena_disallowed", reason);

        // When a positive cooldown is configured, rapid reuse is rejected with remaining seconds
        var releaseData = WithBossArenaAndAshRite(cooldownSeconds: 60f);
        Assert.False(AshRiteService.CanTeleportToZone(
            "zona_vila", releaseData, layout, seals, playedSeconds: 25.0, lastAshRitePlayedSeconds: 10.0,
            out _, out reason, out rem));
        Assert.Equal("ash_rite_on_cooldown", reason);
        Assert.Equal(45, rem);

        // Arrival position lands safely beside the campfire
        var arrival = AshRiteService.ResolveArrivalPosition(new Vector2(10f, 12f), new FlatTerrain(3.5f));
        Assert.Equal(new Vector3(10f, 3.5f, 14f), arrival);
    }

    private sealed class FlatTerrain(float y) : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 100f;
        public float GetHeight(float x, float z) => y;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public float GetWaterDepth(float x, float z) => 0f;
        public float GetBlockingWaterDepth(float x, float z) => 0f;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }
}
