using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Sqlite;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Data.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The gameplay session against the real content, world and a real save file: resting and saving only at a Fogueira de
/// Pedra (V01, R4-01, R4-05), the inspected vs. saved campfire (V31, R4-06), the v6 fields surviving a reload, the
/// full save after a respawn (V30, R6-07) in the respawn point's zone, and the 4-slot hotbar on restore (V58).
/// </summary>
public sealed class SessionSaveBehaviourTests : IDisposable
{
    private const string PathId = "stone_warden";

    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load());
    private static readonly Lazy<WorldLayout> Layout = new(() => ContentTestSupport.ReadWorldWithoutWarnings(Root));
    private static readonly Lazy<JsonTextProvider> Text = new(() =>
        new JsonTextProvider(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));

    private readonly string _saveDir = Path.Combine(Path.GetTempPath(), $"amazonia_session_test_{Guid.NewGuid():N}");
    private readonly SqliteSaveRepository _repo;

    public SessionSaveBehaviourTests()
    {
        _repo = new SqliteSaveRepository(Path.Combine(_saveDir, "save_profiles.db"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_saveDir))
            Directory.Delete(_saveDir, recursive: true);
    }

    [Fact]
    public void QuickSave_away_from_every_campfire_does_nothing_but_ask_to_get_close()
    {
        var rpg = CreateSession();
        rpg.TrySelectClass(PathId, suppressToastAndAudio: true);
        var fire = Layout.Value.Campfires[0];
        rpg.PlayerActor.Position = Ground(fire.Position + new Vector2(40f, 40f));
        var respawnBefore = rpg.RespawnPosition;
        string campfireBefore = rpg.ActiveCampfireId;

        Assert.False(rpg.SaveAtCampfire());

        Assert.Equal(Text.Value.Get("ui.toast.save_needs_campfire"), rpg.ToastMessage);
        Assert.Equal(respawnBefore, rpg.RespawnPosition);
        Assert.Equal(campfireBefore, rpg.ActiveCampfireId);
        Assert.Empty(rpg.DiscoveredCampfireIds);
        Assert.Empty(_repo.ListSlots());
    }

    [Fact]
    public void Resting_at_a_campfire_respawns_beside_it_and_saves_it_as_discovered()
    {
        var rpg = CreateSession();
        rpg.TrySelectClass(PathId, suppressToastAndAudio: true);
        var fire = Layout.Value.Campfires[^1];
        rpg.PlayerActor.Position = Ground(fire.Position + new Vector2(0.8f, -0.5f));

        Assert.True(rpg.SaveAtCampfire());

        Assert.Equal(Text.Value.Get("ui.toast.saved"), rpg.ToastMessage);
        Assert.Equal(fire.CampfireId, rpg.ActiveCampfireId);
        // Same rule as loading a save: beside the fire, never where the player happened to stand.
        Assert.Equal(AshRiteService.ResolveArrivalPosition(fire.Position, new FlatTerrain()), rpg.RespawnPosition);
        Assert.Equal([fire.CampfireId], rpg.DiscoveredCampfireIds);
        var saved = _repo.Load(1)!;
        Assert.Equal(fire.CampfireId, saved.LastCampfireId);
        Assert.Equal([fire.CampfireId], saved.DiscoveredCampfires);
    }

    [Fact]
    public void Resting_before_choosing_a_path_heals_but_says_nothing_was_saved()
    {
        // R4-05: no class yet means nothing to save; the toast must not claim "Progresso salvo".
        var rpg = CreateSession();
        var fire = Layout.Value.Campfires[0];
        rpg.PlayerActor.Position = Ground(fire.Position);

        Assert.False(rpg.SaveAtCampfire());

        Assert.Equal(Text.Value.Get("ui.toast.save_skipped_needs_path"), rpg.ToastMessage);
        Assert.Equal(fire.CampfireId, rpg.ActiveCampfireId);
        Assert.Empty(_repo.ListSlots());
    }

    [Fact]
    public void Opening_a_campfire_modal_only_inspects_it()
    {
        // R4-06: browsing another fire's menu must not move the saved respawn fire.
        var rpg = CreateSession();
        rpg.TrySelectClass(PathId, suppressToastAndAudio: true);
        var rested = Layout.Value.Campfires[0];
        var other = Layout.Value.Campfires[^1];
        rpg.PlayerActor.Position = Ground(rested.Position);
        Assert.True(rpg.SaveAtCampfire());

        rpg.PlayerActor.Position = Ground(other.Position);
        var key = rpg.Interactables.First(i => i.Kind == "campfire" && i.Id == other.CampfireId).Key;
        Assert.True(rpg.TryInteractWith(key));

        Assert.Equal(RpgModalKind.Campfire, rpg.ActiveModal);
        Assert.Equal(other.CampfireId, rpg.InspectedCampfireId);
        Assert.Equal(rested.CampfireId, rpg.ActiveCampfireId);
        Assert.Equal(rested.CampfireId, rpg.BuildSnapshot().LastCampfireId);
    }

    [Fact]
    public void Discovered_campfires_season_and_ash_rite_time_survive_a_reload()
    {
        var rpg = CreateSession(seasonYear: 0.8125f);
        rpg.TrySelectClass(PathId, suppressToastAndAudio: true);
        foreach (var fire in new[] { Layout.Value.Campfires[0], Layout.Value.Campfires[^1] })
        {
            rpg.PlayerActor.Position = Ground(fire.Position);
            Assert.True(rpg.SaveAtCampfire());
        }

        var saved = _repo.Load(1)! with { LastAshRitePlayedSec = 1234 };
        Assert.Equal(0.8125f, saved.SeasonNormalizedYear);

        var reloaded = CreateSession(loaded: saved, seasonYear: 0.25f);

        Assert.Equal(saved.DiscoveredCampfires.Order(StringComparer.Ordinal), reloaded.DiscoveredCampfireIds.Order(StringComparer.Ordinal));
        var again = reloaded.BuildSnapshot();
        Assert.Equal(1234, again.LastAshRitePlayedSec);
        Assert.Equal(0.25f, again.SeasonNormalizedYear);
        Assert.Equal(saved.LastCampfireId, again.LastCampfireId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Dying_writes_one_full_snapshot_after_the_respawn_unless_the_session_is_throwaway(bool automaticSaves)
    {
        // V30 + R6-07: the death is persisted by the full snapshot taken right after the respawn; a debug capture
        // session (no automatic saves) never touches the profile already stored in its slot.
        var setup = CreateSession(saveSlotIndex: 3);
        setup.TrySelectClass(PathId, suppressToastAndAudio: true);
        var fire = Layout.Value.Campfires[0];
        setup.PlayerActor.Position = Ground(fire.Position);
        Assert.True(setup.SaveAtCampfire());
        var stored = _repo.Load(3)!;

        var rpg = CreateSession(saveSlotIndex: 3, loaded: stored, automaticSaves: automaticSaves);
        var deathSpot = Ground(fire.Position + new Vector2(30f, 25f));
        rpg.PlayerActor.Position = deathSpot;
        Kill(rpg);
        float sequence = Data.Value.GetConstant("player_death_sequence_s");
        rpg.Update(sequence + 0.1f, deathSpot, 0f, out var teleport);
        rpg.Saves.WaitForPendingWrite();

        Assert.False(rpg.IsPlayerDying);
        Assert.Equal(rpg.RespawnPosition, teleport);
        var after = _repo.Load(3)!;
        if (automaticSaves)
        {
            Assert.Equal(stored.DeathCount + 1, after.DeathCount);
            Assert.Equal(rpg.RespawnPosition.X, after.WorldX);
            Assert.Equal(rpg.RespawnPosition.Z, after.WorldZ);
            Assert.Equal(SaveResult.Updated, rpg.Saves.LastResult);
        }
        else
        {
            Assert.Equivalent(stored, after, strict: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_death_in_another_zone_is_saved_in_the_respawn_campfire_zone(bool respawnFirst)
    {
        // R2 (W2 review): the respawn snapshot, and a session-end save taken during the death sequence, record the zone
        // of the campfire the player respawns at, not the zone where they fell.
        var regions = new RegionMap(Layout.Value.Regions);
        var fire = Layout.Value.Campfires[0];
        string fireZone = regions.ZoneAt(fire.Position.X, fire.Position.Y)!;
        var elsewhere = Layout.Value.Campfires.First(c => regions.ZoneAt(c.Position.X, c.Position.Y) is { } z && z != fireZone);
        string deathZone = regions.ZoneAt(elsewhere.Position.X, elsewhere.Position.Y)!;

        var setup = CreateSession(saveSlotIndex: 2);
        setup.TrySelectClass(PathId, suppressToastAndAudio: true);
        setup.PlayerActor.Position = Ground(fire.Position);
        Assert.True(setup.SaveAtCampfire());

        var rpg = CreateSession(saveSlotIndex: 2, loaded: _repo.Load(2)!);
        var deathSpot = Ground(elsewhere.Position);
        rpg.PlayerActor.Position = deathSpot;
        Kill(rpg);
        float sequence = Data.Value.GetConstant("player_death_sequence_s");
        if (respawnFirst)
        {
            rpg.Update(sequence + 0.1f, deathSpot, 0f, out _);
            rpg.Saves.WaitForPendingWrite();
            Assert.Equal(fireZone, rpg.CurrentZoneId);
        }
        else
        {
            rpg.Update(0.05f, deathSpot, 0f, out _);
            Assert.True(rpg.IsPlayerDying);
            Assert.Equal(deathZone, rpg.CurrentZoneId);
            Assert.Equal(SaveResult.Updated, rpg.Saves.Save(SaveTrigger.SessionEnd));
        }

        var saved = _repo.Load(2)!;
        Assert.NotEqual(fireZone, deathZone);
        Assert.Equal(fireZone, saved.CurrentZoneId);
        Assert.Equal(rpg.RespawnPosition.X, saved.WorldX);
        Assert.Equal(rpg.RespawnPosition.Z, saved.WorldZ);
    }

    [Fact]
    public void A_restored_skill_in_a_slot_beyond_the_hotbar_takes_the_first_free_slot()
    {
        // V58: the hotbar has 4 slots; a skill saved in slot 5/6 is never equipped where no key casts it.
        string[] skills = Data.Value.Skills.Keys.Order(StringComparer.Ordinal).Take(4).ToArray();
        var setup = CreateSession();
        setup.TrySelectClass(PathId, suppressToastAndAudio: true);
        var snapshot = setup.BuildSnapshot() with
        {
            UnlockedSkills =
            [
                new UnlockedSkillSnapshot(skills[0], "skill_tree", null, 1),
                new UnlockedSkillSnapshot(skills[1], "skill_tree", null, 9),
                new UnlockedSkillSnapshot(skills[2], "skill_tree", null, 8),
                new UnlockedSkillSnapshot(skills[3], "skill_tree", null, null),
            ],
        };

        var rpg = CreateSession(loaded: snapshot);

        var hotbar = rpg.PlayerActor.Abilities!.Hotbar;
        Assert.Equal(AbilitySetComponent.HotbarSize, hotbar.Count);
        Assert.Equal([skills[0], skills[2], skills[1], null, null, null, null], hotbar);
        Assert.All(rpg.BuildSnapshot().UnlockedSkills!, s => Assert.True(s.HotbarSlot is null or (>= 1 and <= AbilitySetComponent.HotbarSize)));
    }

    private RpgSessionController CreateSession(
        int saveSlotIndex = 1,
        SessionSnapshot? loaded = null,
        bool automaticSaves = true,
        float seasonYear = 0.375f)
    {
        var layout = Layout.Value;
        var start = layout.Campfires[0].Position + new Vector2(5f, 5f);
        return new RpgSessionController(
            Data.Value,
            new EventBus(),
            Text.Value,
            new FlatTerrain(),
            layout,
            new SpatialHashGrid(),
            _repo,
            Ground(start),
            gameVersion: "0.1.0",
            saveSlotIndex: saveSlotIndex,
            loadedSnapshot: loaded,
            getTimeOfDayHours: () => 10.5f,
            automaticSaves: automaticSaves,
            getSeasonNormalizedYear: () => seasonYear);
    }

    private static void Kill(RpgSessionController rpg)
    {
        var foe = rpg.Actors.Register(new Actor("test_foe", Faction.Hostile, rpg.PlayerActor.Position));
        var result = rpg.Combat.Resolve(
            new DamageRequest(foe.Id, rpg.PlayerActor.Id, null, 1_000_000f, rpg.PlayerActor.Position, Vector3.Zero),
            simulatedSeconds: 0.0,
            rpg.Difficulty);
        Assert.True(result.Applied);
        Assert.False(rpg.PlayerActor.Health!.IsAlive);
    }

    private static Vector3 Ground(Vector2 xz) => new(xz.X, 0f, xz.Y);

    private sealed class FlatTerrain : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => 10_000f;
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }
}
