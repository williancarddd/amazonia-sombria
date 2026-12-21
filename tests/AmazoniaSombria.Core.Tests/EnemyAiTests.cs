using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>Enemy FSM fixes (R1-03, R1-07), boss phases from data (V10), threat geometry (R8-02) and AI tuning.</summary>
public sealed class EnemyAiTests
{
    private const string VoiceEchoJson =
        """{"attack_range_m":2.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":360,"leash_radius_m":26.0,"spawn_on_objective":true,"spawn_toast_key":"ui.toast.voice_echo_spawned","phases":[{"id":"phase_1","enter_below_health_ratio":1.0,"pattern":["mist_pulse"],"mist_bolts":1},{"id":"phase_2","enter_below_health_ratio":0.50,"aggression_mult":1.35,"pattern":["mist_pulse"],"mist_bolts":3,"adds":{"enemy_id":"touched_shade","count":2,"spread_m":3.2,"offset_z_m":2.4,"patrol_radius_m":4.0},"toast_key":"ui.toast.voice_echo_phase2"}],"mist_pulse":{"damage_mult":0.85,"push_m":2.0,"bolt_damage_mult":0.72,"bolt_range_m":14.0,"bolt_speed_mult":0.92,"bolt_spread_rad":0.28,"initial_cooldown_mult":0.65}}""";

    /// <summary>A boss whose later forms only a scripted event enters (no health threshold).</summary>
    private const string ScriptedFormsJson =
        """{"attack_range_m":2.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":360,"leash_radius_m":26.0,"spawn_on_objective":true,"phases":[{"id":"fear_jaguar_shadow","stage":"2A","form":"jaguar_shadow","enter_below_health_ratio":1.0},{"id":"fear_faceless_mother","stage":"2A","form":"faceless_mother"},{"id":"fear_cloaked_man","stage":"2A","form":"cloaked_man"},{"id":"true_form_dead_lights","stage":"2B","form":"dead_lights"}]}""";

    private const string BossBaseKeys = """ "attack_range_m":2.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":360,"leash_radius_m":26.0 """;

    private static EnemyDefinition Boss(string id, string json) =>
        new(id, id, "final_boss", 5, true, false, 1000f, 30f, 4f, 18f, 100, 1, 2, json, null);

    private static (EnemyStateMachine Fsm, EnemyBrainContext Ctx, Actor Self, Actor Player) RangedSpitter(Vector3 playerPos)
    {
        var self = new Actor("timbo_spitter", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(55f) };
        var player = new Actor("player", Faction.Player, playerPos) { Health = new HealthComponent(100f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning)
        {
            Target = player,
            TargetVisible = true,
            AttackRangeMeters = 7.5f,
            PreferredMinRangeMeters = 3.15f,
            LeashRadiusMeters = 30f,
        };
        return (new EnemyStateMachine(ctx), ctx, self, player);
    }

    [Fact]
    public void Cornered_ranged_enemy_that_cannot_back_off_fires_point_blank()
    {
        var (fsm, ctx, _, _) = RangedSpitter(new Vector3(1.5f, 0f, 0f));
        fsm.Update(0.02f); // Idle -> Chase

        // Backed into a wall: the brain asks to step back but the body never moves.
        for (int i = 0; i < 30 && fsm.CurrentStateId == EnemyStateId.Chase; i++)
            fsm.Update(0.02f);

        Assert.Equal(EnemyStateId.Attack, fsm.CurrentStateId);
        Assert.True(ctx.AttackSequence > 0);
    }

    [Fact]
    public void Ranged_enemy_backing_off_from_a_faster_player_gives_up_after_the_timeout()
    {
        var (fsm, ctx, self, player) = RangedSpitter(new Vector3(1.5f, 0f, 0f));
        fsm.Update(0.02f);

        float elapsed = 0f;
        while (fsm.CurrentStateId == EnemyStateId.Chase && elapsed < 5f)
        {
            fsm.Update(0.02f);
            elapsed += 0.02f;
            // It retreats at 2.55 m/s but the player keeps pace 1.5 m behind.
            self.Position += ctx.DesiredMoveDirection * 2.55f * 0.02f;
            player.Position = self.Position + new Vector3(1.5f, 0f, 0f);
        }

        Assert.Equal(EnemyStateId.Attack, fsm.CurrentStateId);
        Assert.InRange(elapsed, ctx.Tuning.BackstepTimeoutSeconds - 0.05f, ctx.Tuning.BackstepTimeoutSeconds + 0.1f);
    }

    [Fact]
    public void Returning_enemy_that_still_sees_the_player_keeps_it_detected()
    {
        var self = new Actor("touched_shade", Faction.Hostile, new Vector3(9f, 0f, 0f)) { Health = new HealthComponent(60f) };
        var player = new Actor("player", Faction.Player, new Vector3(14f, 0f, 0f)) { Health = new HealthComponent(100f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning) { Target = player, TargetVisible = true, LeashRadiusMeters = 10f };
        var fsm = new EnemyStateMachine(ctx);
        fsm.Update(0.02f); // Chase
        self.Position = new Vector3(10.5f, 0f, 0f);
        fsm.Update(0.02f); // past the leash -> Return
        Assert.Equal(EnemyStateId.Return, fsm.CurrentStateId);

        self.Position = new Vector3(8.5f, 0f, 0f); // between 0.75x and 1x the leash: stays in Return
        fsm.Update(0.02f);
        Assert.Equal(EnemyStateId.Return, fsm.CurrentStateId);
        Assert.True(self.HasDetectedPlayer, "An enemy walking home while watching the player must not grant a stealth crit.");

        ctx.TargetVisible = false;
        fsm.Update(0.02f);
        Assert.False(self.HasDetectedPlayer);
    }

    [Fact]
    public void Seeing_the_escort_never_counts_as_detecting_the_player()
    {
        var self = new Actor("touched_shade", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(60f) };
        var escort = new Actor("collector", Faction.Player, new Vector3(4f, 0f, 0f)) { Health = new HealthComponent(140f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning) { Target = escort, TargetVisible = true, TargetIsPlayer = false };
        var fsm = new EnemyStateMachine(ctx);

        fsm.Update(0.02f);
        fsm.Update(0.02f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);
        Assert.False(self.HasDetectedPlayer);
    }

    [Fact]
    public void Dead_enemy_counts_its_corpse_time()
    {
        var actors = new ActorRegistry();
        var self = actors.Register(new Actor("touched_shade", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(1f) });
        var killer = actors.Register(new Actor("player", Faction.Player, Vector3.Zero));
        var fsm = new EnemyStateMachine(new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning));
        new Combat.CombatResolver(TestGameDataFactory.CreateDefault(), actors, new Events.EventBus(), new Random(1))
            .Resolve(new Combat.DamageRequest(killer.Id, self.Id, null, 50f, Vector3.Zero, Vector3.Zero),
                0.0, TestGameDataFactory.StandardDifficulty);
        Assert.False(self.Health!.IsAlive);

        fsm.Update(0.5f);
        Assert.Equal(EnemyStateId.Dead, fsm.CurrentStateId);
        Assert.Equal(0f, fsm.DeadSeconds);
        fsm.Update(0.5f);
        fsm.Update(0.5f);
        Assert.Equal(1f, fsm.DeadSeconds, 4);
    }

    [Fact]
    public void Voice_echo_phases_come_from_behavior_json()
    {
        var encounter = BossEncounterProfile.From(Boss("voice_echo", VoiceEchoJson));

        Assert.True(encounter.SpawnOnObjective);
        Assert.Equal("ui.toast.voice_echo_spawned", encounter.SpawnToastKey);
        Assert.True(encounter.UsesMistPulse);
        Assert.Equal(["touched_shade"], encounter.ReinforcementIds);
        Assert.Equal(2, encounter.Phases.Count);
        var phase2 = encounter.Phases[1];
        Assert.Equal(0.50f, phase2.EnterBelowHealthRatio);
        Assert.Equal(1.35f, phase2.AggressionMultiplier);
        Assert.Equal(3, phase2.MistBolts);
        Assert.Equal(2, phase2.Adds!.Count);
        Assert.Equal("ui.toast.voice_echo_phase2", phase2.ToastKey);
        Assert.Equal(0.65f, encounter.MistPulse!.InitialCooldownMult);

        var machine = encounter.CreatePhaseMachine();
        var health = new HealthComponent(420f);
        health.RestoreCurrent(211f);
        Assert.False(machine.EvaluateHealth(health));
        health.RestoreCurrent(210f); // exactly 50 %
        Assert.True(machine.EvaluateHealth(health));
        Assert.Equal("phase_2", machine.CurrentPhase.Name);
    }

    [Fact]
    public void Phases_without_a_threshold_are_entered_only_by_a_scripted_event()
    {
        var encounter = BossEncounterProfile.From(Boss("void_anhanga", ScriptedFormsJson));
        Assert.Equal(["2A", "2A", "2A", "2B"], encounter.Phases.Select(p => p.Stage));
        Assert.Equal(["jaguar_shadow", "faceless_mother", "cloaked_man", "dead_lights"], encounter.Phases.Select(p => p.Form));
        Assert.False(encounter.ReactsToLight);

        // Health alone never changes a scripted-only form; a scripted event does.
        var machine = encounter.CreatePhaseMachine();
        var health = new HealthComponent(880f);
        health.RestoreCurrent(10f);
        Assert.False(machine.EvaluateHealth(health));
        Assert.True(machine.ForcePhase(2));
        Assert.Equal("faceless_mother", machine.CurrentPhase.Form);
    }

    [Fact]
    public void Boss_phases_only_move_forward()
    {
        var machine = new BossPhaseMachine(
        [
            new BossPhaseDefinition(1, "a", 1.0f, Array.Empty<string>()),
            new BossPhaseDefinition(2, "b", 0.6f, Array.Empty<string>()),
            new BossPhaseDefinition(3, "c", null, Array.Empty<string>()),
        ]);

        Assert.True(machine.ForcePhase(2));
        Assert.False(machine.ForcePhase(1));
        Assert.False(machine.ForcePhase(2));
        Assert.True(machine.ForcePhase(3));
        Assert.True(machine.IsFinalPhase);
        Assert.Equal([1, 2, 3], machine.TransitionHistory);
    }

    [Fact]
    public void Phase_attack_pattern_fires_on_a_cooldown_scaled_by_aggression()
    {
        var machine = new BossPhaseMachine(
        [
            new BossPhaseDefinition(1, "calm", 1.0f, ["mist_pulse"]),
            new BossPhaseDefinition(2, "fury", 0.5f, ["mist_pulse"], AggressionMultiplier: 2f),
        ]);
        machine.PrimePattern(1f);

        Assert.Null(machine.TickPattern(0.9f, engaged: true, baseCooldownSeconds: 4f));
        Assert.Null(machine.TickPattern(5f, engaged: false, baseCooldownSeconds: 4f)); // out of sight: frozen
        Assert.Equal("mist_pulse", machine.TickPattern(0.2f, engaged: true, baseCooldownSeconds: 4f));
        Assert.Null(machine.TickPattern(3.9f, engaged: true, baseCooldownSeconds: 4f));
        Assert.Equal("mist_pulse", machine.TickPattern(0.2f, engaged: true, baseCooldownSeconds: 4f));

        Assert.True(machine.ForcePhase(2));
        Assert.Null(machine.TickPattern(1.9f, engaged: true, baseCooldownSeconds: 4f));
        Assert.Equal("mist_pulse", machine.TickPattern(2.2f, engaged: true, baseCooldownSeconds: 4f));
    }

    [Theory]
    [InlineData(""" "phases":4 """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":0.9}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0,"pattern":["meteor"]}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0,"pattern":["mist_pulse"],"mist_bolts":1}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0},{"id":"b","enter_below_health_ratio":0.5},{"id":"c","enter_below_health_ratio":0.6}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0,"adds":{"enemy_id":"touched_shade","count":0,"spread_m":1,"offset_z_m":1,"patrol_radius_m":1}}] """)]
    [InlineData(""" "phasez":[],"phases":[{"id":"a","enter_below_health_ratio":1.0}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0,"agression_mult":1.2}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0,"adds":{"enemy_id":"touched_shade","count":1,"spread_m":1,"offset_z_m":1,"patrol_radius_m":1,"radius":2}}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0,"mist_bolts":2}] """)]
    [InlineData(""" "light_phase_lead_ratio":0.7,"phases":[{"id":"a","enter_below_health_ratio":1.0},{"id":"b","enter_below_health_ratio":0.5}] """)]
    [InlineData(""" "light_phase_lead_ratio":0.1,"phases":[{"id":"a","enter_below_health_ratio":1.0}] """)]
    [InlineData(""" "phases":[{"id":"a","enter_below_health_ratio":1.0},{"id":"b","enter_below_health_ratio":1.0}] """)]
    public void Malformed_boss_data_fails_fast(string bossPart) =>
        Assert.Throws<ContentValidationException>(() => BossEncounterProfile.From(Boss("broken", "{" + BossBaseKeys + "," + bossPart + "}")));

    [Fact]
    public void Enemy_profile_requires_its_perception_and_leash_keys()
    {
        var def = new EnemyDefinition("x", "x", "melee", 1, false, false, 10f, 1f, 3f, 9f, 1, 1, 1,
            """{"attack_range_m":1.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":150}""", null);
        Assert.Throws<ContentValidationException>(() => EnemyBehaviorProfile.FromDefinition(def));
    }

    [Theory]
    [InlineData(""" "fov_deg":400 """)]
    [InlineData(""" "fov_deg":150,"preferred_min_range_ratio":1.2 """)]
    [InlineData(""" "fov_deg":150,"frontal_damage_mult":0.4 """)]
    [InlineData(""" "fov_deg":150,"light_mult":0 """)]
    public void Enemy_profile_rejects_out_of_range_or_incomplete_features(string part)
    {
        var def = new EnemyDefinition("x", "x", "melee", 1, false, false, 10f, 1f, 3f, 9f, 1, 1, 1,
            "{" + """ "attack_range_m":1.8,"windup_s":0.45,"recover_s":0.65,"leash_radius_m":14,""" + part + "}", null);
        Assert.Throws<ContentValidationException>(() => EnemyBehaviorProfile.FromDefinition(def));
    }

    [Fact]
    public void The_retired_mimics_voice_flag_is_an_unknown_key()
    {
        // V70: the Eco-Faminto's mimicry is the voice_lure ability of the NPC pack; the old flag must not linger in data.
        var def = new EnemyDefinition("hungry_echo", "x", "night_stalker", 5, false, true, 10f, 1f, 3f, 9f, 1, 1, 1,
            """{"attack_range_m":2.2,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14,"mimics_voice":true}""", null);

        var strict = Assert.Throws<ContentValidationException>(() => EnemyBehaviorCatalog.Parse(def, ContentValidationMode.Strict));
        Assert.Contains("mimics_voice", strict.Message);
    }

    [Fact]
    public void Unknown_behavior_key_fails_strict_and_is_ignored_lenient()
    {
        // R1-10: "windup" is a typo of "windup_s"; strict (DEBUG, content tests) rejects it, Release keeps the enemy.
        var def = new EnemyDefinition("touched_shade", "x", "melee", 1, false, false, 10f, 1f, 3f, 9f, 1, 1, 1,
            """{"attack_range_m":1.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14,"windup":0.3}""", null);

        var strict = Assert.Throws<ContentValidationException>(() => EnemyBehaviorCatalog.Parse(def, ContentValidationMode.Strict));
        Assert.Contains("windup", strict.Message);

        var ignored = new List<string>();
        var lenient = EnemyBehaviorCatalog.Parse(def, ContentValidationMode.Lenient, ignored);
        Assert.Equal(0.45f, lenient.Profile.WindupSeconds);
        Assert.Equal(["behavior_json.windup"], ignored);

        // Lenient never invents a missing required value.
        var missing = def with { BehaviorJson = """{"attack_range_m":1.8,"windup_s":0.45,"fov_deg":150,"leash_radius_m":14}""" };
        Assert.Throws<ContentValidationException>(() => EnemyBehaviorCatalog.Parse(missing, ContentValidationMode.Lenient));
    }

    [Fact]
    public void The_npc_ability_pack_key_is_known_to_the_strict_parser()
    {
        // V51: "abilities" belongs to the NPC ability pack, which parses it itself.
        var boss = Boss("voice_echo", VoiceEchoJson.Replace("""{"attack_range_m""", """{"abilities":[{"id":"x"}],"attack_range_m"""));
        Assert.NotNull(EnemyBehaviorCatalog.Parse(boss, ContentValidationMode.Strict).Boss);
    }

    [Fact]
    public void A_carried_light_brings_every_later_phase_forward_by_its_lead()
    {
        var machine = new BossPhaseMachine(
        [
            new BossPhaseDefinition(1, "jaguar", 1.0f, Array.Empty<string>()),
            new BossPhaseDefinition(2, "mother", 0.75f, Array.Empty<string>()),
            new BossPhaseDefinition(3, "cloaked", 0.50f, Array.Empty<string>(), AggressionMultiplier: 1.35f),
        ]);
        var health = new HealthComponent(1000f);

        health.RestoreCurrent(800f);
        Assert.False(machine.EvaluateHealth(health));
        Assert.True(machine.EvaluateHealth(health, thresholdLeadRatio: 0.1f)); // 80 % <= 75 % + 10 %
        Assert.Equal("mother", machine.CurrentPhase.Name);

        health.RestoreCurrent(590f);
        Assert.True(machine.EvaluateHealth(health, 0.1f)); // 59 % <= 60 %
        Assert.Equal(1.35f, machine.CurrentPhase.AggressionMultiplier);
        Assert.Throws<ArgumentOutOfRangeException>(() => machine.EvaluateHealth(health, -0.1f));
    }

    [Fact]
    public void Melee_reach_has_a_height_tolerance()
    {
        var self = new Actor("touched_shade", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(60f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning);
        float reach = EnemyAttackGeometry.MeleeHitRangeMeters(ctx);
        float tolerance = AiTestKit.Tuning.MeleeHeightToleranceMeters;

        Assert.True(EnemyAttackGeometry.IsInMeleeReach(ctx, new Vector3(reach - 0.05f, 0f, 0f)));
        Assert.False(EnemyAttackGeometry.IsInMeleeReach(ctx, new Vector3(reach + 0.05f, 0f, 0f)));
        Assert.True(EnemyAttackGeometry.IsInMeleeReach(ctx, new Vector3(1f, tolerance - 0.05f, 0f)));
        Assert.False(EnemyAttackGeometry.IsInMeleeReach(ctx, new Vector3(1f, tolerance + 0.05f, 0f)), "A target on a ledge above is out of reach.");
        Assert.False(EnemyAttackGeometry.IsInMeleeReach(ctx, new Vector3(1f, -tolerance - 0.05f, 0f)), "A target below a bridge is out of reach.");
    }

    [Fact]
    public void Melee_enemy_never_winds_up_at_a_target_out_of_its_height_reach()
    {
        // R2-B review S3: a player on a bridge above used to draw an endless Attack/Recover whiff loop.
        float tolerance = AiTestKit.Tuning.MeleeHeightToleranceMeters;
        var self = new Actor("touched_shade", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(60f) };
        var player = new Actor("player", Faction.Player, new Vector3(1f, tolerance + 0.5f, 0f)) { Health = new HealthComponent(100f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning) { Target = player, TargetVisible = true };
        var fsm = new EnemyStateMachine(ctx);

        for (int i = 0; i < 30; i++)
            fsm.Update(0.02f);
        Assert.Equal(EnemyStateId.Chase, fsm.CurrentStateId);
        Assert.Equal(0, ctx.AttackSequence);

        // The player steps down within reach: the strike starts.
        player.Position = new Vector3(1f, tolerance - 0.2f, 0f);
        for (int i = 0; i < 5 && fsm.CurrentStateId != EnemyStateId.Attack; i++)
            fsm.Update(0.02f);
        Assert.Equal(EnemyStateId.Attack, fsm.CurrentStateId);
    }

    [Fact]
    public void Brain_context_takes_its_combat_numbers_from_the_profile()
    {
        var self = new Actor("timbo_spitter", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(55f) };
        var profile = AiTestKit.Melee with { AttackRangeMeters = 7.5f, WindupSeconds = 0.55f, RecoverSeconds = 0.9f, LeashRadiusMeters = 16.5f, PreferredMinRangeMeters = 3.15f };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, profile, AiTestKit.Tuning);

        Assert.Equal(7.5f, ctx.AttackRangeMeters);
        Assert.Equal(0.55f, ctx.AttackWindupSeconds);
        Assert.Equal(0.9f, ctx.RecoverSeconds);
        Assert.Equal(16.5f, ctx.LeashRadiusMeters);
        Assert.Equal(3.15f, ctx.PreferredMinRangeMeters);
        Assert.Same(AiTestKit.Tuning, ctx.Tuning);
    }

    [Fact]
    public void Melee_threat_disc_matches_the_hit_reach_and_includes_the_lunge_of_fast_enemies()
    {
        var self = new Actor("twisted_beast", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(95f) };
        var player = new Actor("player", Faction.Player, new Vector3(1.5f, 0f, 0f)) { Health = new HealthComponent(100f) };
        var ctx = new EnemyBrainContext(self, Vector3.Zero, AiTestKit.Melee, AiTestKit.Tuning) { Target = player, TargetVisible = true, AttackRangeMeters = 2.0f, AttackWindupSeconds = 0.3f };
        var fsm = new EnemyStateMachine(ctx);
        var fast = AiTestKit.Melee with { AttackRangeMeters = 2.0f, WindupSeconds = 0.3f, RecoverSeconds = 0.5f, IsFastLunge = true };

        Assert.Equal(EnemyThreatKind.None, EnemyAttackGeometry.Compute(fsm, fast, 0.55f).Kind);
        fsm.Update(0.02f); // Chase
        fsm.Update(0.02f); // in range -> Attack
        fsm.Update(0.15f);

        var threat = EnemyAttackGeometry.Compute(fsm, fast, 0.55f);
        Assert.Equal(EnemyThreatKind.Disc, threat.Kind);
        float hitReach = EnemyAttackGeometry.MeleeHitRangeMeters(ctx);
        Assert.Equal(2.0f + ctx.Tuning.MeleeReachPadMeters, hitReach, 4);
        Assert.Equal(hitReach + ctx.Tuning.FastLungeMeters, threat.RadiusMeters, 4);
        Assert.InRange(threat.Progress, 0.4f, 0.6f);

        var plain = fast with { IsFastLunge = false };
        Assert.Equal(hitReach, EnemyAttackGeometry.Compute(fsm, plain, 0.55f).RadiusMeters, 4);
    }

    [Fact]
    public void Ranged_threat_is_a_lane_toward_the_target_as_wide_as_the_projectile()
    {
        var (fsm, ctx, _, player) = RangedSpitter(new Vector3(0f, 0f, 6f));
        ctx.PreferredMinRangeMeters = 0f;
        fsm.Update(0.02f);
        fsm.Update(0.02f);
        Assert.Equal(EnemyStateId.Attack, fsm.CurrentStateId);

        var ranged = AiTestKit.Melee with { AttackRangeMeters = 7.5f, WindupSeconds = 0.55f, RecoverSeconds = 0.9f, IsRanged = true };
        var threat = EnemyAttackGeometry.Compute(fsm, ranged, 0.55f);
        Assert.Equal(EnemyThreatKind.Lane, threat.Kind);
        Assert.Equal(0.55f, threat.LaneHalfWidthMeters);
        Assert.Equal(EnemyAttackGeometry.ProjectileRangeMeters(ranged, ctx.Tuning), threat.LaneEnd.Z, 3);
        Assert.Equal(0f, threat.LaneEnd.X, 3);
        Assert.True(player.Position.Z < threat.LaneEnd.Z);
    }

    [Fact]
    public void Ai_tuning_reads_every_number_from_the_database_and_fails_fast()
    {
        Assert.Throws<KeyNotFoundException>(() => EnemyAiTuning.FromBalance(
            TestGameDataFactory.WithoutConstants("enemy_patrol_speed_mult")));
        Assert.Throws<KeyNotFoundException>(() => EnemyAiTuning.FromBalance(
            TestGameDataFactory.WithoutConstants(EnemyAiTuning.CorpseSecondsKey)));
        Assert.Throws<InvalidDataException>(() => EnemyAiTuning.FromBalance(
            TestGameDataFactory.WithConstants(("enemy_reengage_leash_ratio", 1.5f))));
        Assert.Throws<InvalidDataException>(() => EnemyAiTuning.FromBalance(
            TestGameDataFactory.WithConstants((EnemyAiTuning.MeleeHeightToleranceKey, 0f))));
        Assert.Equal(TestGameDataFactory.Constant(EnemyAiTuning.CorpseSecondsKey), AiTestKit.Tuning.CorpseSeconds);
    }
}
