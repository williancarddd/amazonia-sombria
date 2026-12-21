using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class SpawnDirectorTests
{
    private static readonly MissionObjectiveDefinition M2CollectBelongings =
        new("m2_obj2", "m2_riverbank", 2, "collect", "Recolher pertences dos caçadores na margem", "hunter_tracks_bundle", 3);

    private static readonly MissionObjectiveDefinition M2EliminateSpitters =
        new("m2_obj3", "m2_riverbank", 3, "eliminate", "Eliminar os Cuspidores de Timbó na ponte", "timbo_spitter", 3);

    private static readonly MissionDefinition M2Mission = new(
        "m2_riverbank",
        2,
        true,
        "Rastros na Margem",
        "Investigar a margem e liberar a ponte.",
        "jaguar_village",
        "shaman_jaguara",
        2,
        null,
        15,
        150,
        60,
        null,
        null,
        "thorn_village",
        "m1_clearing",
        [M2CollectBelongings, M2EliminateSpitters]);

    private static (SpawnDirector Director, ActorRegistry Actors, List<Actor> Spawned, HashSet<ActorId> Alive) CreateM2World(
        bool includeThornVillageSpitter = false,
        int bridgeSpitterCount = 3)
    {
        var spawners = new List<SpawnerPlacement>
        {
            new("jaguar_village", "m2_bridge_spitters", "timbo_spitter", bridgeSpitterCount, 4.5f, false, new Vector2(100f, 100f)),
            new("jaguar_village", "m2_riverbank_shades", "touched_shade", 2, 4.0f, false, new Vector2(80f, 90f)),
        };
        if (includeThornVillageSpitter)
            spawners.Add(new("thorn_village", "m3_ravine_spitter", "timbo_spitter", 1, 4.5f, false, new Vector2(220f, 140f)));

        var director = new SpawnDirector(spawners);
        var actors = new ActorRegistry();
        var spawned = new List<Actor>();
        var alive = new HashSet<ActorId>();

        foreach (var slot in director.Slots)
        {
            var actor = actors.Register(new Actor(slot.Spawner.EnemyId, Faction.Hostile, new Vector3(slot.PositionXZ.X, 0f, slot.PositionXZ.Y))
            {
                Health = new HealthComponent(40f),
            });
            director.BindActor(slot.SlotIndex, actor.Id);
            spawned.Add(actor);
            alive.Add(actor.Id);
        }

        return (director, actors, spawned, alive);
    }

    [Fact]
    public void All_targets_killed_before_eliminate_step_activates_replenishes_every_vacant_slot()
    {
        var (director, _, spawned, alive) = CreateM2World();
        // Kill all 3 bridge timbo_spitter during m2_obj2 (before m2_obj3 becomes active).
        for (int i = 0; i < 3; i++)
            alive.Remove(spawned[i].Id);

        var progress = new ObjectiveProgress(M2EliminateSpitters.Id, M2EliminateSpitters.RequiredCount);
        var replenishments = director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            progress,
            alive.Contains,
            zone => zone == "jaguar_village",
            objectiveJustActivated: true);

        Assert.Equal(3, replenishments.Count);
        Assert.Equal([0, 1, 2], replenishments.Select(r => r.Slot.SlotIndex).ToArray());
        Assert.All(replenishments, r => Assert.NotNull(r.PreviousDeadActorId));
    }

    [Fact]
    public void Partial_pre_kills_replenishes_only_dead_slots_and_keeps_living_enemies_untouched()
    {
        var (director, _, spawned, alive) = CreateM2World();
        // Kill only the second spitter early; slots 0 and 2 remain alive.
        alive.Remove(spawned[1].Id);

        var progress = new ObjectiveProgress(M2EliminateSpitters.Id, M2EliminateSpitters.RequiredCount);
        var replenishments = director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            progress,
            alive.Contains,
            zone => zone == "jaguar_village",
            objectiveJustActivated: true);

        var item = Assert.Single(replenishments);
        Assert.Equal(1, item.Slot.SlotIndex);
        Assert.Equal(spawned[1].Id, item.PreviousDeadActorId);
    }

    [Fact]
    public void All_targets_alive_when_eliminate_step_activates_spawns_nothing()
    {
        var (director, _, _, alive) = CreateM2World();
        var progress = new ObjectiveProgress(M2EliminateSpitters.Id, M2EliminateSpitters.RequiredCount);

        var replenishments = director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            progress,
            alive.Contains,
            zone => zone == "jaguar_village",
            objectiveJustActivated: true);

        Assert.Empty(replenishments);
    }

    [Fact]
    public void Dev_mode_with_all_zones_open_still_replenishes_the_mission_zone_encounter()
    {
        var (director, _, spawned, alive) = CreateM2World(includeThornVillageSpitter: true);
        // Kill 1 of 3 spitters in jaguar_village while thorn_village's spitter is alive and unlocked.
        alive.Remove(spawned[0].Id);

        var progress = new ObjectiveProgress(M2EliminateSpitters.Id, M2EliminateSpitters.RequiredCount);
        var replenishments = director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            progress,
            alive.Contains,
            isZoneUnlocked: _ => true,
            objectiveJustActivated: true);

        var item = Assert.Single(replenishments);
        Assert.Equal("jaguar_village", item.Slot.Spawner.ZoneId);
        Assert.Equal(0, item.Slot.SlotIndex);
    }

    [Fact]
    public void Mid_step_does_not_pop_replacements_while_targets_are_still_alive_but_recovers_when_zero_remain()
    {
        var (director, _, spawned, alive) = CreateM2World();
        // Objective requires 5 kills, but jaguar_village only has 3 spitters.
        var heavyObjective = M2EliminateSpitters with { RequiredCount = 5 };
        var progress = new ObjectiveProgress(heavyObjective.Id, heavyObjective.RequiredCount);

        // Player kills 2 of the 3 spitters (2/5 progress, 1 still alive): do not pop replacements mid-fight.
        alive.Remove(spawned[0].Id);
        alive.Remove(spawned[1].Id);
        progress.Advance(2);

        var midFight = director.CollectReplenishmentsForObjective(
            M2Mission,
            heavyObjective,
            progress,
            alive.Contains,
            zone => zone == "jaguar_village",
            objectiveJustActivated: false);
        Assert.Empty(midFight);

        // Player kills the 3rd spitter (3/5 progress, 0 alive, 2 remaining): replenish 2 slots.
        alive.Remove(spawned[2].Id);
        progress.Advance(1);

        var afterClear = director.CollectReplenishmentsForObjective(
            M2Mission,
            heavyObjective,
            progress,
            alive.Contains,
            zone => zone == "jaguar_village",
            objectiveJustActivated: false);
        Assert.Equal(2, afterClear.Count);
    }

    [Fact]
    public void Locked_zones_are_ignored_when_falling_back_beyond_mission_zone()
    {
        var (director, _, spawned, alive) = CreateM2World(includeThornVillageSpitter: true, bridgeSpitterCount: 2);
        // All spitters dead; mission zone only has 2 slots while objective wants 3.
        alive.Clear();
        var progress = new ObjectiveProgress(M2EliminateSpitters.Id, M2EliminateSpitters.RequiredCount);

        // With thorn_village still locked, only the 2 jaguar_village slots are eligible.
        var lockedResult = director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            progress,
            alive.Contains,
            zone => zone == "jaguar_village",
            objectiveJustActivated: true);
        Assert.Equal(2, lockedResult.Count);
        Assert.All(lockedResult, r => Assert.Equal("jaguar_village", r.Slot.Spawner.ZoneId));

        // With thorn_village unlocked, it fills the 2 mission-zone slots first and then the 1 fallback slot.
        var unlockedResult = director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            progress,
            alive.Contains,
            zone => zone is "jaguar_village" or "thorn_village",
            objectiveJustActivated: true);
        Assert.Equal(3, unlockedResult.Count);
        Assert.Equal("thorn_village", unlockedResult[2].Slot.Spawner.ZoneId);
    }

    [Fact]
    public void Non_eliminate_or_completed_objectives_never_replenish()
    {
        var (director, _, _, alive) = CreateM2World();
        alive.Clear();

        var collectProgress = new ObjectiveProgress(M2CollectBelongings.Id, M2CollectBelongings.RequiredCount);
        Assert.Empty(director.CollectReplenishmentsForObjective(
            M2Mission,
            M2CollectBelongings,
            collectProgress,
            alive.Contains,
            _ => true,
            objectiveJustActivated: true));

        var doneProgress = new ObjectiveProgress(M2EliminateSpitters.Id, M2EliminateSpitters.RequiredCount);
        doneProgress.Advance(3);
        Assert.Empty(director.CollectReplenishmentsForObjective(
            M2Mission,
            M2EliminateSpitters,
            doneProgress,
            alive.Contains,
            _ => true,
            objectiveJustActivated: true));
    }

    private static SpawnDirector NightWorld() => new(
    [
        new SpawnerPlacement("season_igapo", "igapo_shades", "touched_shade", 1, 3f, NightOnly: false, new Vector2(10f, 10f)),
        new SpawnerPlacement("season_igapo", "igapo_night_shades", "touched_shade", 1, 3f, NightOnly: true, new Vector2(20f, 10f)),
        new SpawnerPlacement("season_igapo", "igapo_echoes", "hungry_echo", 2, 3f, NightOnly: false, new Vector2(30f, 10f)),
    ]);

    private static bool NightOnlyEnemy(string id) => id == "hungry_echo";

    [Fact]
    public void Night_only_spawners_and_night_only_enemies_are_allowed_only_in_the_breu()
    {
        var director = NightWorld();
        var slots = director.Slots;
        Assert.True(SpawnDirector.IsSlotAllowed(slots[0], isBreu: false, NightOnlyEnemy));
        Assert.False(SpawnDirector.IsSlotAllowed(slots[1], isBreu: false, NightOnlyEnemy));
        Assert.False(SpawnDirector.IsSlotAllowed(slots[2], isBreu: false, NightOnlyEnemy));
        Assert.All(slots, s => Assert.True(SpawnDirector.IsSlotAllowed(s, isBreu: true, NightOnlyEnemy)));
    }

    [Fact]
    public void Breu_fills_vacant_night_slots_once_and_dawn_releases_them()
    {
        var director = NightWorld();
        var actors = new ActorRegistry();
        var day = actors.Register(new Actor("touched_shade", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(10f) });
        director.BindActor(0, day.Id);

        var toFill = director.CollectNightSlotsToPopulate(NightOnlyEnemy);
        Assert.Equal([1, 2, 3], toFill.Select(s => s.SlotIndex).ToArray());
        var bound = new List<ActorId>();
        foreach (var slot in toFill)
        {
            var night = actors.Register(new Actor(slot.Spawner.EnemyId, Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(10f) });
            director.BindActor(slot.SlotIndex, night.Id);
            bound.Add(night.Id);
        }

        // Killed during the night: the slot keeps its corpse and does not refill before the next Breu.
        Assert.Empty(director.CollectNightSlotsToPopulate(NightOnlyEnemy));

        var released = director.ReleaseNightSlots(NightOnlyEnemy);
        Assert.Equal(bound, released);
        Assert.Equal(3, director.CollectNightSlotsToPopulate(NightOnlyEnemy).Count);
    }

    [Fact]
    public void A_night_enemy_still_fighting_at_dawn_keeps_its_slot_until_it_may_leave()
    {
        var director = NightWorld();
        var bound = new List<ActorId>();
        var actors = new ActorRegistry();
        foreach (var slot in director.CollectNightSlotsToPopulate(NightOnlyEnemy))
        {
            var night = actors.Register(new Actor(slot.Spawner.EnemyId, Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(10f) });
            director.BindActor(slot.SlotIndex, night.Id);
            bound.Add(night.Id);
        }

        // Dawn: the first night enemy is mid-fight, the others leave at once.
        var fighting = new HashSet<ActorId> { bound[0] };
        var first = director.ReleaseNightSlots(NightOnlyEnemy, id => !fighting.Contains(id), out int remaining);
        Assert.Equal(bound.Skip(1), first);
        Assert.Equal(1, remaining);
        Assert.DoesNotContain(director.CollectNightSlotsToPopulate(NightOnlyEnemy), s => s.SlotIndex == 1);

        // The fight ends: the next call lets it go.
        fighting.Clear();
        var second = director.ReleaseNightSlots(NightOnlyEnemy, id => !fighting.Contains(id), out remaining);
        Assert.Equal([bound[0]], second);
        Assert.Equal(0, remaining);
    }

    [Fact]
    public void Daytime_replenishment_never_refills_a_night_only_slot()
    {
        var director = NightWorld();
        var objective = new MissionObjectiveDefinition("m6_obj_test", "m6_dark_night", 1, "eliminate", "x", "hungry_echo", 2);
        var mission = M2Mission with { Id = "m6_dark_night", ZoneId = "season_igapo", Objectives = [objective] };
        var progress = new ObjectiveProgress(objective.Id, objective.RequiredCount);

        director.SetTimeOfDay(isBreu: false, NightOnlyEnemy);
        Assert.Empty(director.CollectReplenishmentsForObjective(mission, objective, progress, _ => false, _ => true, objectiveJustActivated: true));

        director.SetTimeOfDay(isBreu: true, NightOnlyEnemy);
        Assert.Equal(2, director.CollectReplenishmentsForObjective(mission, objective, progress, _ => false, _ => true, objectiveJustActivated: true).Count);
    }

    [Fact]
    public void Mission_gated_slot_stays_empty_until_its_mission_starts()
    {
        var director = new SpawnDirector(
        [
            new SpawnerPlacement("season_igapo", "igapo_night_echoes", "hungry_echo", 1, 5f, true, new Vector2(10f, 10f), "m6_dark_night"),
            new SpawnerPlacement("season_igapo", "igapo_beasts", "twisted_beast", 1, 4f, false, new Vector2(30f, 30f)),
        ]);
        var started = new HashSet<string>();
        director.SetMissionGate(started.Contains);
        director.SetTimeOfDay(isBreu: true, NightOnlyEnemy);

        Assert.False(director.IsSlotActive(0));
        Assert.True(director.IsSlotActive(1));
        Assert.DoesNotContain(director.CollectNightSlotsToPopulate(NightOnlyEnemy), s => s.SlotIndex == 0);
        Assert.Empty(director.CollectGatedSlotsToPopulate());

        started.Add("m6_dark_night");
        Assert.True(director.IsSlotActive(0));
        Assert.Contains(director.CollectNightSlotsToPopulate(NightOnlyEnemy), s => s.SlotIndex == 0);
        Assert.Equal([0], director.CollectGatedSlotsToPopulate().Select(s => s.SlotIndex));

        // Open gate, but daylight: the night-only rule still holds.
        director.SetTimeOfDay(isBreu: false, NightOnlyEnemy);
        Assert.False(director.IsSlotActive(0));
        Assert.Empty(director.CollectGatedSlotsToPopulate());
    }

    [Fact]
    public void Mission_gated_slot_without_a_gate_source_stays_empty()
    {
        var director = new SpawnDirector(
            [new SpawnerPlacement("season_igapo", "gated", "touched_shade", 1, 3f, false, Vector2.Zero, "m6_dark_night")]);
        Assert.False(director.IsSlotActive(0));
    }
}
