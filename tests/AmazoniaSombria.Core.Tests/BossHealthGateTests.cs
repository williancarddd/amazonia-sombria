using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// V62 boss health gate ("o dano que passa do limiar se perde: cada forma sempre aparece"): no hit takes a boss past its
/// next phase threshold (raised by the light lead of V56) until that phase is entered, the overflow is lost and reported
/// as lost, the phases always come one by one and only the last one can fall.
/// </summary>
public sealed class BossHealthGateTests
{
    private const float BossHealth = 1000f;

    private static DifficultyPresetDefinition Normal => TestGameDataFactory.StandardDifficulty;

    private sealed record Arena(ActorRegistry Actors, EventBus Events, CombatResolver Combat, Actor Player, Actor Boss, BossPhaseMachine Phases)
    {
        public DamageResult Strike(float damage, Vector3 knockback = default) =>
            Combat.Resolve(new DamageRequest(Player.Id, Boss.Id, null, damage, Boss.Position, knockback), 0.0, Normal);
    }

    /// <summary>The Anhangá-Vazio's four forms at 100 / 75 / 50 / 25 % (V56), on a resolver that never crits.</summary>
    private static Arena CreateArena(Func<Actor, Vector3, Vector3>? moveActor = null)
    {
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(TestGameDataFactory.CreateNoCrit(), actors, events, new Random(1), moveActor);
        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero));
        var boss = actors.Register(new Actor("void_anhanga", Faction.Hostile, new Vector3(0f, 0f, 3f))
        {
            Health = new HealthComponent(BossHealth),
        });
        var phases = new BossPhaseMachine(
        [
            new BossPhaseDefinition(1, "jaguar_shadow", 1.0f, Array.Empty<string>()),
            new BossPhaseDefinition(2, "faceless_mother", 0.75f, Array.Empty<string>()),
            new BossPhaseDefinition(3, "cloaked_man", 0.50f, Array.Empty<string>()),
            new BossPhaseDefinition(4, "dead_lights", 0.25f, Array.Empty<string>()),
        ]);
        return new Arena(actors, events, combat, player, boss, phases);
    }

    [Fact]
    public void A_huge_hit_at_full_health_stops_at_the_next_form_and_reports_only_what_it_took()
    {
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health);
        var reported = new List<float>();
        arena.Events.Subscribe<DamageApplied>(e => reported.Add(e.Amount));

        var hit = arena.Strike(900f); // a one-hit 90 % strike
        Assert.True(hit.Applied);
        Assert.False(hit.TargetKilled);
        Assert.Equal(750f, health.Current);
        Assert.Equal(250f, hit.FinalDamage);

        // Before the boss is evaluated again the overflow keeps being lost.
        Assert.Equal(0f, arena.Strike(900f).FinalDamage);
        Assert.Equal(750f, health.Current);
        Assert.Equal([250f, 0f], reported);

        // The next evaluation enters form 2 and moves the gate to the following threshold.
        Assert.True(arena.Phases.EvaluateHealth(health));
        Assert.Equal("faceless_mother", arena.Phases.CurrentPhase.Name);
        Assert.Equal(500f, health.DamageFloor);
        Assert.Equal(250f, arena.Strike(900f).FinalDamage);
    }

    [Fact]
    public void Repeated_huge_hits_walk_every_form_in_order_and_only_the_last_can_fall()
    {
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health);

        while (!arena.Phases.IsFinalPhase)
        {
            var hit = arena.Strike(1_000_000f);
            Assert.False(hit.TargetKilled);
            Assert.True(health.IsAlive);
            Assert.True(arena.Phases.EvaluateHealth(health));
        }

        Assert.Equal([1, 2, 3, 4], arena.Phases.TransitionHistory);
        Assert.Equal(0f, health.DamageFloor); // the last form has no gate
        Assert.True(arena.Strike(1_000_000f).TargetKilled);
    }

    [Fact]
    public void With_the_lantern_lead_the_gates_are_85_60_35()
    {
        const float lead = 0.10f;
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health, lead);

        var stops = new List<float>();
        while (!arena.Phases.IsFinalPhase)
        {
            arena.Strike(1_000_000f);
            stops.Add(health.Current / health.Max);
            Assert.True(arena.Phases.EvaluateHealth(health, lead));
        }

        Assert.Equal(3, stops.Count);
        Assert.Equal(0.85f, stops[0], 3);
        Assert.Equal(0.60f, stops[1], 3);
        Assert.Equal(0.35f, stops[2], 3);
        Assert.Equal([1, 2, 3, 4], arena.Phases.TransitionHistory);
    }

    [Fact]
    public void A_gate_the_light_raises_above_health_holds_until_the_form_changes()
    {
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health);
        arena.Strike(200f); // 80 %: still the first form without the light

        // The light arrives: the gate (85 %) now sits above the boss, so a hit takes nothing until the form changes.
        arena.Phases.GateHealth(health, 0.10f);
        Assert.Equal(0f, arena.Strike(50f).FinalDamage);
        Assert.Equal(800f, health.Current);

        Assert.True(arena.Phases.EvaluateHealth(health, 0.10f));
        Assert.Equal("faceless_mother", arena.Phases.CurrentPhase.Name);
        Assert.Equal(600f, health.DamageFloor, 2);
        Assert.Equal(50f, arena.Strike(50f).FinalDamage);
    }

    /// <summary>Q-20: presentation tells "the form resists" (gate) from a shield soak, so the event says which held it.</summary>
    [Fact]
    public void A_hit_the_gate_holds_is_flagged_and_a_free_hit_is_not()
    {
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health);
        var reported = new List<DamageApplied>();
        arena.Events.Subscribe<DamageApplied>(reported.Add);

        arena.Strike(100f);          // 90 %: well above the 75 % gate
        arena.Strike(1_000_000f);    // stops at the gate, the overflow is lost
        arena.Strike(50f);           // resting on the gate: takes nothing

        Assert.False(reported[0].HeldByHealthGate);
        Assert.True(reported[1].HeldByHealthGate);
        Assert.True(reported[1].Amount > 0f);
        Assert.True(reported[2].HeldByHealthGate);
        Assert.Equal(0f, reported[2].Amount);
    }

    [Fact]
    public void A_gated_hit_still_pushes_the_survivor_unless_its_knockback_immunity_runs()
    {
        var arena = CreateArena(moveActor: (actor, displacement) => actor.Position + displacement);
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health);
        var pushes = new List<KnockbackApplied>();
        arena.Events.Subscribe<KnockbackApplied>(e => pushes.Add(e));
        var reported = new List<Vector3>();
        arena.Events.Subscribe<DamageApplied>(e => reported.Add(e.Knockback));
        var push = new Vector3(0f, 0f, 1.5f);

        Assert.False(arena.Strike(5_000f, push).TargetKilled);
        Assert.Single(pushes);
        Assert.Equal(4.5f, arena.Boss.Position.Z, 3);

        // V51: inside the boss's immunity window the gated hit lands but does not push.
        arena.Boss.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.KnockbackImmune, 5f, 1f, "knockback_immunity"));
        Assert.True(arena.Strike(5_000f, push).Applied);
        Assert.Single(pushes);
        Assert.Equal(4.5f, arena.Boss.Position.Z, 3);
        Assert.Equal([push, Vector3.Zero], reported);
    }

    [Fact]
    public void A_hit_stopped_at_the_lantern_gate_still_enters_the_form_after_the_boss_leaves_the_light()
    {
        // R4-A review S1: at 90 % inside the light the gate is 85 %; the hit's push (or the player stepping away) takes the
        // boss out of the 9 m light before the next evaluation, which then runs with no lead. The overflow is already
        // lost, so the form must still change.
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        arena.Phases.GateHealth(health, 0.10f);
        arena.Strike(BossHealth * 0.10f);                      // 100 % → 90 %, still form 1
        Assert.False(arena.Phases.EvaluateHealth(health, 0.10f));
        arena.Strike(BossHealth * 0.20f);                      // stops at the 85 % gate
        Assert.Equal(BossHealth * 0.85f, health.Current, precision: 2);

        Assert.True(arena.Phases.EvaluateHealth(health, 0f));  // out of the light now
        Assert.Equal(2, arena.Phases.CurrentPhase.PhaseIndex);
    }

    [Fact]
    public void Scripted_phases_set_no_gate()
    {
        var actors = new ActorRegistry();
        var combat = new CombatResolver(TestGameDataFactory.CreateNoCrit(), actors, new EventBus(), new Random(1));
        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero));
        var boss = actors.Register(new Actor("scripted", Faction.Hostile, Vector3.UnitZ) { Health = new HealthComponent(BossHealth) });
        var phases = new BossPhaseMachine(
        [
            new BossPhaseDefinition(1, "opening", 1.0f, Array.Empty<string>()),
            new BossPhaseDefinition(2, "scripted", null, Array.Empty<string>()),
        ]);

        phases.GateHealth(boss.Health!);
        Assert.Equal(0f, boss.Health!.DamageFloor);
        combat.Resolve(new DamageRequest(player.Id, boss.Id, null, 900f, boss.Position, Vector3.Zero), 0.0, Normal);
        Assert.Equal(100f, boss.Health.Current);
        Assert.False(phases.EvaluateHealth(boss.Health));
        Assert.Equal("opening", phases.CurrentPhase.Name);
    }

    [Fact]
    public void A_health_jump_below_several_thresholds_still_enters_one_form_per_evaluation()
    {
        // Health set outside combat (no gate involved) never skips a form either.
        var arena = CreateArena();
        var health = arena.Boss.Health!;
        health.RestoreCurrent(100f);

        Assert.True(arena.Phases.EvaluateHealth(health));
        Assert.True(arena.Phases.EvaluateHealth(health));
        Assert.True(arena.Phases.EvaluateHealth(health));
        Assert.False(arena.Phases.EvaluateHealth(health));
        Assert.Equal([1, 2, 3, 4], arena.Phases.TransitionHistory);
    }
}
