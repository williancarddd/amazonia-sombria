using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Navigation;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class ProgressionMissionsAndAiTests
{
    [Fact]
    public void Progression_EnforcesR1R6R7R8AndR13()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var state = new PlayerProgressionState();
        var abilities = new AbilitySetComponent();

        // R-1: Disabled class rejected; enabled class permanent once chosen
        Assert.False(state.TryAssignClass("season_shaman", data));
        Assert.True(state.TryAssignClass("stone_warden", data));
        Assert.False(state.TryAssignClass("ash_stalker", data));

        var stoneWarden = data.Classes["stone_warden"];
        var attrs = new AttributesComponent(stoneWarden.BaseStrength, stoneWarden.BaseDexterity, stoneWarden.BaseVitality, stoneWarden.BaseSpirit);

        // R-13: XP leveling up to Lv3 (required XP for Lv3 = 400)
        int gained = LevelingService.AddXp(state, 400, TestGameDataFactory.StandardDifficulty, data, events);
        Assert.Equal(2, gained);
        Assert.Equal(3, state.Level);
        Assert.Equal(4, state.UnspentAttributePoints);
        Assert.Equal(2, state.UnspentSkillPoints);

        // Allocate attribute points
        Assert.True(LevelingService.TryAllocateAttribute(state, attrs, "strength", 3));
        Assert.Equal(stoneWarden.BaseStrength + 3, attrs.BaseStrength);
        Assert.Equal(1, state.UnspentAttributePoints);

        // R-6: Cannot unlock a Lv2 child before the Lv1 root
        Assert.False(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv2_left", data, events, out var err));
        Assert.Equal("parent_not_unlocked", err);

        // Unlock root and the left branch; the right branch of the same tier (Lv2) must be blocked!
        Assert.True(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv1_root", data, events, out _));
        Assert.True(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv2_left", data, events, out _));

        // Give an extra point via R-8 same-element Village Gift (stone_warden = stone, anciao_terra = stone)
        Assert.True(VillageGiftService.TryGrantGift(state, abilities, stoneWarden, data.Npcs["anciao_terra"], events,
            out var masteryId, out bool bonusPt));
        Assert.Equal("mastery_stone_heart", masteryId);
        Assert.True(bonusPt);
        Assert.Equal(1, state.UnspentSkillPoints);

        // Even with 1 skill point available, exclusive branch B is rejected
        Assert.False(SkillTreeService.TryUnlockNode(state, abilities, "stone_lv2_right", data, events, out err));
        Assert.Equal("exclusive_tier_already_chosen", err);

        // R-8 different element Village Gift (stone_warden = stone, anciao_ar = dead) grants GiftSkillId, no bonus point
        Assert.True(VillageGiftService.TryGrantGift(state, abilities, stoneWarden, data.Npcs["anciao_ar"], events,
            out var windGift, out bool windBonus));
        Assert.Equal("gift_dead_veil", windGift);
        Assert.False(windBonus);

        // R-7: Respec denied at ineligible campfire (must not publish RespecPerformed)
        var respecEvents = new List<RespecPerformed>();
        using var respecSub = events.Subscribe<RespecPerformed>(e => respecEvents.Add(e));
        var playerActorId = new ActorId(0, 1);
        var campfirePos = new Vector3(-0.5f, 0f, -6.0f);
        var playerPos = new Vector3(0.4f, 0f, -5.2f);

        Assert.False(RespecService.TryPerformRespec(state, attrs, abilities, stoneWarden,
            data.Campfires["fogueira_trilha"], 100.0, data, out err,
            events: events, actorId: playerActorId, campfirePosition: campfirePos, playerPosition: playerPos));
        Assert.Equal("campfire_disallows_respec", err);
        Assert.Empty(respecEvents);

        // R-7: Respec succeeds at eligible campfire, refunds attributes & tree skills, preserves village gifts, publishes RespecPerformed
        Assert.True(RespecService.TryPerformRespec(state, attrs, abilities, stoneWarden,
            data.Campfires["fogueira_vila"], 100.0, data, out _,
            events: events, actorId: playerActorId, campfirePosition: campfirePos, playerPosition: playerPos));
        Assert.Equal(stoneWarden.BaseStrength, attrs.BaseStrength);
        Assert.Equal(4, state.UnspentAttributePoints);
        Assert.Equal(3, state.UnspentSkillPoints); // 2 from levels + 1 from mastery
        Assert.False(abilities.IsUnlocked("basalt_stomp"));
        Assert.True(abilities.IsUnlocked("gift_dead_veil"));
        Assert.True(abilities.IsUnlocked("mastery_stone_heart"));
        Assert.Single(respecEvents);
        Assert.Equal(playerActorId, respecEvents[0].ActorId);
        Assert.Equal("fogueira_vila", respecEvents[0].CampfireId);
        Assert.Equal(campfirePos, respecEvents[0].CampfirePosition);
        Assert.Equal(playerPos, respecEvents[0].PlayerPosition);
        Assert.Equal(stoneWarden.ElementId, respecEvents[0].ElementId);
        Assert.Equal(3, respecEvents[0].RefundedAttributePoints);
        Assert.Equal(2, respecEvents[0].RefundedSkillPoints);

        // R-7: Cooldown blocks second respec before 1800s have elapsed (no event emitted)
        Assert.False(RespecService.TryPerformRespec(state, attrs, abilities, stoneWarden,
            data.Campfires["fogueira_vila"], 1000.0, data, out err, events: events));
        Assert.Equal("respec_on_cooldown", err);
        Assert.Single(respecEvents);

        // After 1800s elapsed (100 + 1800 = 1900), respec succeeds again and emits a second event
        Assert.True(RespecService.TryPerformRespec(state, attrs, abilities, stoneWarden,
            data.Campfires["fogueira_vila"], 1900.0, data, out _, events: events));
        Assert.Equal(2, respecEvents.Count);

        // R-13: Massive XP caps strictly at level 15
        LevelingService.AddXp(state, 9_999_999, TestGameDataFactory.StandardDifficulty, data, events);
        Assert.Equal(15, state.Level);
    }

    [Fact]
    public void MissionAndDialogueRunners_AdvanceSequentiallyUnlockZoneAndEmitClue()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var seals = new RootSealSet(data,
            [new RootSealPlacement("zona_mata_densa", new WorldRect(20f, 30f, 4f, 10f))],
            groundHeight: (_, _) => 1.5f);
        var missions = new MissionRunner(data, events, seals);
        using var busSub = missions.AttachToEventBus();
        var dialogue = new DialogueRunner();

        string? openedZone = null;
        Vector3? openedAt = null;
        string? discoveredClue = null;
        var completed = new List<MissionCompleted>();
        events.Subscribe<RootSealOpened>(e => (openedZone, openedAt) = (e.ZoneId, e.Position));
        events.Subscribe<ClueDiscovered>(e => discoveredClue = e.JournalEntryText);
        events.Subscribe<MissionCompleted>(completed.Add);

        Assert.True(seals.IsZoneUnlocked("zona_vila"));
        Assert.False(seals.IsZoneUnlocked("zona_mata_densa"));
        Assert.Equal(MissionStatus.Available, missions.GetStatus("m1_teste"));
        Assert.Equal(MissionStatus.Locked, missions.GetStatus("m2_teste"));

        Assert.True(missions.TryStartMission("m1_teste"));
        Assert.Equal("m1_obj1", missions.GetCurrentObjective("m1_teste")!.Id);

        // Dialogue orders lines by LineOrder (1 then 2), emits ClueDiscovered + DialogueFinished -> completes obj1
        Assert.True(dialogue.TryStart("dlg_intro", data));
        Assert.Equal(1, dialogue.CurrentLine!.LineOrder);
        Assert.True(dialogue.Advance(events));
        Assert.Equal(2, dialogue.CurrentLine!.LineOrder);
        Assert.False(dialogue.Advance(events)); // finishes

        Assert.NotNull(discoveredClue);
        Assert.Equal("m1_obj2", missions.GetCurrentObjective("m1_teste")!.Id);

        // Kill 2 rastreador enemies via EventBus -> completes m1_teste, opens zona_mata_densa, unlocks m2_teste
        events.Publish(new ActorKilled(1, Vector3.Zero, "rastreador"));
        Assert.Equal(MissionStatus.Active, missions.GetStatus("m1_teste"));
        events.Publish(new ActorKilled(2, new Vector3(4f, 0f, 4f), "rastreador"));

        Assert.Equal(MissionStatus.Completed, missions.GetStatus("m1_teste"));
        Assert.Equal(MissionStatus.Available, missions.GetStatus("m2_teste"));
        Assert.Equal("zona_mata_densa", openedZone);
        // R2-11: the opening is announced at the seal barrier's centre on the ground, not where the last kill fell.
        Assert.Equal(new Vector3(22f, 1.5f, 35f), openedAt);
        Assert.True(seals.IsZoneUnlocked("zona_mata_densa"));
        var done = Assert.Single(completed);
        Assert.Equal(("m1_teste", 250, 40), (done.MissionId, done.RewardXp, done.RewardAmber));

        // Start M2 and satisfy coordinate-based Reach objective
        Assert.True(missions.TryStartMission("m2_teste"));
        Assert.True(missions.NotifyTrigger(new MissionTrigger("reach", WorldPosition: new Vector3(12.5f, 0f, 8.2f))));
        Assert.Equal(MissionStatus.Completed, missions.GetStatus("m2_teste"));
    }

    [Fact]
    public void NavigationPerceptionAndAi_HandlePathfindingSealsStealthAndBossPhases()
    {
        // 1. NavGrid + A* around wall + RootSeal opening
        var grid = new NavGrid(12, 12, cellSizeMeters: 1f);
        for (int z = 0; z < 12; z++)
            grid.SetBlocked(5, z, true);
        // Carve a sealed doorway at (5, 6)
        grid.SetBlocked(5, 6, false);
        grid.RegisterRootSeal("zona_mata_densa", [new NavCell(5, 6)]);

        var start = new Vector3(1.5f, 0f, 6.5f);
        var goal = new Vector3(9.5f, 0f, 6.5f);
        Assert.Empty(AStarPathfinder.FindWorldPath(grid, start, goal));

        Assert.True(grid.OpenRootSeal("zona_mata_densa"));
        var path = AStarPathfinder.FindWorldPath(grid, start, goal, smooth: true);
        Assert.NotEmpty(path);
        Assert.Equal(grid.CellToWorld(new NavCell(9, 6)), path[^1]);

        // 2. Perception / VisionCone (range, FOV, occlusion, Invisible status)
        var guard = new Actor("guard", Faction.Hostile, new Vector3(2.5f, 0f, 6.5f)) { YawRadians = MathF.PI * 0.5f }; // faces +X
        var player = new Actor("player", Faction.Player, new Vector3(4.5f, 0f, 6.5f)) { Health = new HealthComponent(100f) };
        var vision = new VisionParameters(BaseRangeMeters: 8f, FieldOfViewDegrees: 90f);
        var occlusion = new NavGridOcclusionQuery(grid);

        Assert.True(VisionCone.CanSee(guard, player, in vision, occlusion));

        // Behind wall at x=5, z=2 -> occluded
        player.Position = new Vector3(6.5f, 0f, 2.5f);
        Assert.False(VisionCone.CanSee(guard, player, in vision, occlusion));

        // Back in clear line of sight, but Invisible -> unseen
        player.Position = new Vector3(4.5f, 0f, 6.5f);
        player.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Invisible, 4f, 1f));
        Assert.False(VisionCone.CanSee(guard, player, in vision, occlusion));

        // 3. Enemy FSM transitions: Idle -> Chase -> Attack -> Recover -> Return -> Dead
        var enemyActor = new Actor("rastreador", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(50f) };
        var brain = new EnemyBrainContext(enemyActor, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning)
        {
            Target = player,
            AttackRangeMeters = 2.0f,
            AttackWindupSeconds = 0.2f,
            RecoverSeconds = 0.2f,
            LeashRadiusMeters = 10f,
            TargetVisible = true,
        };
        var fsm = new EnemyStateMachine(brain);
        Assert.Equal(EnemyStateId.Idle, fsm.CurrentStateId);

        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);

        player.Position = new Vector3(1.0f, 0f, 0f);
        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Attack, fsm.CurrentStateId);

        fsm.Update(0.25f);
        Assert.True(brain.AttackTriggeredThisCycle);
        Assert.Equal(EnemyStateId.Recover, fsm.CurrentStateId);

        // Exceed leash -> Chase -> Return
        fsm.Update(0.25f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);
        enemyActor.Position = new Vector3(20f, 0f, 0f);
        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Return, fsm.CurrentStateId);

        // Kill enemy -> Dead
        var actors = new ActorRegistry();
        var eReg = actors.Register(enemyActor);
        var killer = actors.Register(new Actor("p", Faction.Player, Vector3.Zero));
        // Seeded per §7.5: an unseeded resolver rolls a live crit, and a critical 500 damage below drops
        // the boss past the Phase 3 threshold instead of Phase 2 (flaked in roughly 8% of runs).
        new Combat.CombatResolver(TestGameDataFactory.CreateDefault(), actors, new EventBus(), new Random(1))
            .Resolve(new Combat.DamageRequest(killer.Id, eReg.Id, null, 200f, Vector3.Zero, Vector3.Zero),
                0.0, TestGameDataFactory.StandardDifficulty);
        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Dead, fsm.CurrentStateId);

        // 4. BossPhaseMachine (M4 / M8)
        var bossHealth = new HealthComponent(1000f);
        var bossPhases = new BossPhaseMachine(
        [
            new BossPhaseDefinition(1, "Fase 1", 1.0f, ["basalt_stomp"], 1.0f),
            new BossPhaseDefinition(2, "Fase 2", 0.60f, ["basalt_stomp", "ridge_fissure"], 1.25f),
            new BossPhaseDefinition(3, "Fase 3", 0.25f, ["basalt_stomp", "ridge_fissure", "rock_shell"], 1.5f),
        ]);

        Assert.Equal(1, bossPhases.CurrentPhase.PhaseIndex);
        Assert.False(bossPhases.EvaluateHealth(bossHealth));

        // Drop boss health to 50% -> enters Phase 2
        var bActor = actors.Register(new Actor("boss", Faction.Hostile, Vector3.Zero) { Health = bossHealth });
        new Combat.CombatResolver(TestGameDataFactory.CreateDefault(), actors, new EventBus(), new Random(1))
            .Resolve(new Combat.DamageRequest(killer.Id, bActor.Id, null, 500f, Vector3.Zero, Vector3.Zero),
                0.0, TestGameDataFactory.StandardDifficulty);

        Assert.True(bossPhases.EvaluateHealth(bossHealth));
        Assert.Equal(2, bossPhases.CurrentPhase.PhaseIndex);

        Assert.True(bossPhases.ForcePhase(3));
        Assert.Equal(3, bossPhases.CurrentPhase.PhaseIndex);
        Assert.Equal([1, 2, 3], bossPhases.TransitionHistory);
    }

    [Fact]
    public void DomainRestoreMethods_RestoreProgressionMissionsCluesAndShopState()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var seals = new RootSealSet(data);
        var missions = new MissionRunner(data, events, seals);
        var dialogue = new DialogueRunner();
        var prog = new PlayerProgressionState();
        var shopState = new Economy.ShopState();

        prog.RestoreFromSnapshot("stone_warden", level: 5, xp: 1800, unspentAttrPts: 3, unspentSkillPts: 2, lastRespecPlayedSec: 600, ["stone_lv1_root"]);
        Assert.Equal("stone_warden", prog.ClassId);
        Assert.Equal(5, prog.Level);
        Assert.Contains("stone_lv1_root", prog.UnlockedNodeIds);

        seals.RestoreUnlockedZones(["zona_vila", "zona_mata_densa"]);
        Assert.True(seals.IsZoneUnlocked("zona_mata_densa"));

        missions.RestoreState(
            [("m1_teste", MissionStatus.Completed), ("m2_teste", MissionStatus.Active)],
            [("m2_obj1", 0)]);
        Assert.Equal(MissionStatus.Completed, missions.GetStatus("m1_teste"));
        Assert.Equal(MissionStatus.Active, missions.GetStatus("m2_teste"));

        dialogue.RestoreClues(["dlg_intro"], data);
        Assert.Single(dialogue.JournalEntries);
        Assert.Contains("dlg_intro", dialogue.DiscoveredClueDialogueIds);

        shopState.RestorePurchases([("shop_jaguar_village", "samauma_seed", 1)]);
        Assert.Equal(1, shopState.GetPurchasedCount("shop_jaguar_village", "samauma_seed"));
    }

    [Fact]
    public void EnemyBehaviorProfile_ParsesRangedArmoredAndFastTraits()
    {
        var ranged = new Definitions.EnemyDefinition(
            "timbo_spitter", "Cuspidor", "ranged", 2, false, false, 55f, 14f, 3.4f, 12f, 40, 5, 10,
            """{"attack_range_m":7.5,"windup_s":0.55,"recover_s":0.90,"fov_deg":150,"leash_radius_m":16.5,"preferred_min_range_ratio":0.42}""", null);
        var rp = EnemyBehaviorProfile.FromDefinition(ranged);
        Assert.True(rp.IsRanged);
        Assert.False(rp.IsFastLunge);
        Assert.Equal(7.5f, rp.AttackRangeMeters);
        Assert.Equal(0.55f, rp.WindupSeconds);
        Assert.Equal(0.90f, rp.RecoverSeconds);
        Assert.Equal(150f, rp.FieldOfViewDegrees);
        Assert.Equal(16.5f, rp.LeashRadiusMeters);
        Assert.Equal(7.5f * 0.42f, rp.PreferredMinRangeMeters, 4);

        var armored = new Definitions.EnemyDefinition(
            "deep_bark", "Casca-Funda", "armored", 3, false, false, 130f, 18f, 2.7f, 10f, 65, 8, 16,
            """{"attack_range_m":2.1,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14.0,"frontal_armor_arc_cos":0.45,"frontal_damage_mult":0.40}""", null);
        var ap = EnemyBehaviorProfile.FromDefinition(armored);
        Assert.False(ap.IsRanged);
        Assert.Equal(0.45f, ap.FrontalArmorArcCos);
        Assert.Equal(0.40f, ap.FrontalDamageMult);
    }

    [Fact]
    public void EnemyStateMachine_RangedEnemyBacksOffWhenCrowdedInsideMinRange()
    {
        var self = new Actor("timbo_spitter", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(55f) };
        var player = new Actor("player", Faction.Player, new Vector3(1.2f, 0f, 0f)) { Health = new HealthComponent(100f) };

        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning)
        {
            Target = player,
            TargetVisible = true,
            AttackRangeMeters = 7.5f,
            PreferredMinRangeMeters = 3.0f,
        };
        var fsm = new EnemyStateMachine(ctx);

        fsm.Update(0.1f); // Idle -> Chase
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);

        fsm.Update(0.1f); // Too close (< 3.0m) -> backs away (-X)
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);
        Assert.True(ctx.DesiredMoveDirection.X < -0.5f);
    }

    [Fact]
    public void EnemyStateMachine_HitFromOutsideVisionProvokesChaseUntilMemoryExpires()
    {
        var self = new Actor("touched_shade", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(60f) };
        var player = new Actor("player", Faction.Player, new Vector3(9f, 0f, 0f)) { Health = new HealthComponent(100f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning)
        {
            Target = player,
            TargetVisible = false,
            AttackRangeMeters = 2.0f,
            LeashRadiusMeters = 20f,
        };
        var fsm = new EnemyStateMachine(ctx);

        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Idle, fsm.CurrentStateId);

        // Hit from behind / beyond detection radius: the enemy is never "visible" but still gives chase.
        fsm.Provoke(player.Position, memorySeconds: 1.0f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);
        Assert.True(self.HasDetectedPlayer);

        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);
        Assert.True(ctx.DesiredMoveDirection.X > 0.9f);

        // The player keeps moving while the memory lasts: the enemy tracks the live position.
        player.Position = new Vector3(0f, 0f, 9f);
        fsm.Update(0.1f);
        Assert.True(ctx.DesiredMoveDirection.Z > 0.9f);

        // Memory expires without line of sight -> Alert (investigates the last known spot).
        fsm.Update(1.0f);
        Assert.False(ctx.IsProvoked);
        Assert.Equal(EnemyStateId.Alert, fsm.CurrentStateId);
        Assert.Equal(new Vector3(0f, 0f, 9f), ctx.LastKnownTargetPosition);
    }

    [Fact]
    public void EnemyStateMachine_ProvocationReengagesReturningEnemyAndIsIgnoredWhenDead()
    {
        var self = new Actor("rastreador", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(40f) };
        var player = new Actor("player", Faction.Player, new Vector3(5f, 0f, 0f)) { Health = new HealthComponent(100f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning, [new Vector3(3f, 0f, 0f)])
        {
            Target = player,
            AttackRangeMeters = 2.0f,
            LeashRadiusMeters = 10f,
        };
        var fsm = new EnemyStateMachine(ctx);
        Assert.Equal(EnemyStateId.Patrol, fsm.CurrentStateId);

        fsm.Provoke(player.Position, 3f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);

        // Dragged past the leash: it gives up and forgets the provocation.
        self.Position = new Vector3(12f, 0f, 0f);
        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Return, fsm.CurrentStateId);
        Assert.False(ctx.IsProvoked);

        // Hit again while walking home inside the leash -> back to Chase.
        self.Position = new Vector3(4f, 0f, 0f);
        fsm.Provoke(player.Position, 3f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);

        // A killing blow never revives the brain.
        var actors = new ActorRegistry();
        var selfReg = actors.Register(self);
        var playerReg = actors.Register(player);
        new Combat.CombatResolver(TestGameDataFactory.CreateDefault(), actors, new EventBus(), new Random(1))
            .Resolve(new Combat.DamageRequest(playerReg.Id, selfReg.Id, null, 500f, Vector3.Zero, Vector3.Zero),
                0.0, TestGameDataFactory.StandardDifficulty);
        Assert.False(self.Health!.IsAlive);
        fsm.Update(0.1f);
        Assert.Equal(EnemyStateId.Dead, fsm.CurrentStateId);
        fsm.Provoke(player.Position, 3f);
        Assert.Equal(EnemyStateId.Dead, fsm.CurrentStateId);
    }

    [Fact]
    public void Progression_RestoreClaimedGiftsPreventsDuplicateVillageGiftGrant()
    {
        var data = TestGameDataFactory.CreateDefault();
        var prog = new PlayerProgressionState();
        prog.TryAssignClass("stone_warden", data);
        var abilities = new AbilitySetComponent();

        prog.RestoreClaimedGiftsFromSkills(["gift_dead_veil"], data);
        bool grantedAgain = VillageGiftService.TryGrantGift(
            prog, abilities, data.Classes["stone_warden"], data.Npcs["anciao_ar"], null, out _, out _);

        Assert.False(grantedAgain);
    }

    [Fact]
    public void MissionRunner_RestoreStateUnlocksDownstreamMissionWhenPrerequisiteCompleted()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var seals = new RootSealSet(data);
        var missions = new MissionRunner(data, events, seals);

        // Simulate an older save where m1_teste was Completed while m2_teste was still stored as Locked.
        missions.RestoreState(
            [("m1_teste", MissionStatus.Completed), ("m2_teste", MissionStatus.Locked)],
            []);

        Assert.Equal(MissionStatus.Completed, missions.GetStatus("m1_teste"));
        Assert.Equal(MissionStatus.Available, missions.GetStatus("m2_teste"));
        var available = missions.GetAvailableMissions();
        Assert.Single(available);
        Assert.Equal("m2_teste", available[0].Id);
    }

    [Fact]
    public void CombatResolver_PublishesActorKilledWithTargetFaction()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new Core.Combat.CombatResolver(data, actors, events, new Random(1));

        var kills = new List<ActorKilled>();
        using var sub = events.Subscribe<ActorKilled>(k => kills.Add(k));

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            Health = new HealthComponent(20f),
        });
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(1f, 0f, 0f))
        {
            EnemyDef = data.Enemies["rastreador"],
            Health = new HealthComponent(10f),
        });

        // Player kills enemy -> Faction.Hostile
        var enemyKillReq = new Core.Combat.DamageRequest(player.Id, enemy.Id, null, 50f, enemy.Position, Vector3.Zero);
        combat.Resolve(in enemyKillReq, 0.0, TestGameDataFactory.StandardDifficulty);

        // Another enemy kills player -> Faction.Player
        var killer = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(1f, 0f, 0f))
        {
            EnemyDef = data.Enemies["rastreador"],
            Health = new HealthComponent(50f),
        });
        var playerKillReq = new Core.Combat.DamageRequest(killer.Id, player.Id, null, 100f, player.Position, Vector3.Zero);
        combat.Resolve(in playerKillReq, 0.0, TestGameDataFactory.StandardDifficulty);

        Assert.Equal(2, kills.Count);
        Assert.Equal(Faction.Hostile, kills[0].Faction);
        Assert.Equal(Faction.Player, kills[1].Faction);
    }

    [Fact]
    public void WorldOcclusionQuery_BlocksLineOfSightAcrossBlockerAndConcealsInsideCover()
    {
        var blocker = new Core.World.WorldShape("rock", [
            new Vector2(4f, -2f), new Vector2(6f, -2f), new Vector2(6f, 2f), new Vector2(4f, 2f),
        ]);
        var bush = new Core.World.WorldShape("bush", [
            new Vector2(10f, 10f), new Vector2(14f, 10f), new Vector2(14f, 14f), new Vector2(10f, 14f),
        ]);
        var occlusion = new WorldOcclusionQuery([blocker], [bush], coverRevealDistanceMeters: 2.4f);

        var observer = new Actor("enemy", Faction.Hostile, new Vector3(0f, 0f, 0f)) { YawRadians = MathF.PI * 0.5f };
        var target = new Actor("player", Faction.Player, new Vector3(10f, 0f, 0f));
        var vision = new VisionParameters(BaseRangeMeters: 20f, FieldOfViewDegrees: 180f);

        // Rock sits between (0,0) and (10,0) -> occluded.
        Assert.True(occlusion.IsLineOfSightBlocked(observer.Position, target.Position));
        Assert.False(VisionCone.CanSee(observer, target, in vision, occlusion));

        // Player inside bush at (12,12) is concealed from an observer 6 m away, but revealed at 1.5 m.
        target.Position = new Vector3(12f, 0f, 12f);
        Assert.True(occlusion.IsInsideCover(target.Position));

        observer.Position = new Vector3(12f, 0f, 6f);
        observer.YawRadians = 0f;
        Assert.False(VisionCone.CanSee(observer, target, in vision, occlusion));

        observer.Position = new Vector3(12f, 0f, 10.6f);
        Assert.True(VisionCone.CanSee(observer, target, in vision, occlusion));
    }

    [Fact]
    public void R7_Respec_RefundsStartingRootNodeAndPreservesVillageGiftHotbarSlots()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new EventBus();
        var state = new PlayerProgressionState();
        var abilities = new AbilitySetComponent();

        Assert.True(state.TryAssignClass("stone_warden", data));
        var stoneWarden = data.Classes["stone_warden"];
        var attrs = new AttributesComponent(stoneWarden.BaseStrength, stoneWarden.BaseDexterity, stoneWarden.BaseVitality, stoneWarden.BaseSpirit);

        // Granting the Lv1 root node records it in progression and equips slot 1.
        var root = SkillTreeService.GrantStartingRootNode(state, abilities, data);
        Assert.NotNull(root);
        Assert.Contains(root.Id, state.UnlockedNodeIds);
        Assert.Equal(root.SkillId, abilities.Hotbar[0]);

        // Acquire a cross-element Village Gift and equip it on slot 2.
        Assert.True(VillageGiftService.TryGrantGift(state, abilities, stoneWarden, data.Npcs["anciao_ar"], events,
            out var giftSkillId, out _));
        Assert.NotNull(giftSkillId);
        Assert.True(abilities.EquipToSlot(1, giftSkillId!));

        // Performing Rito da Muda refunds the Lv1 root point so the player is never stranded,
        // clears the tree skill from slot 1, and preserves the Village Gift in slot 2.
        Assert.True(RespecService.TryPerformRespec(state, attrs, abilities, stoneWarden,
            data.Campfires["fogueira_vila"], 100.0, data, out _, events: events));

        Assert.Equal(1, state.UnspentSkillPoints);
        Assert.Null(abilities.Hotbar[0]);
        Assert.Equal(giftSkillId, abilities.Hotbar[1]);
        Assert.True(SkillTreeService.TryUnlockNode(state, abilities, root.Id, data, events, out _));
    }
}
