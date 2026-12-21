using AmazoniaSombria.Core.Abilities.Npc;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// The NPC ability pack (V51): a data-driven catalog of enemy ability archetypes configured in
/// <c>enemies.behavior_json.abilities</c>, ticked while the enemy is alive. First archetype: <c>knockback_immunity</c>,
/// a window in which hits stop pushing the boss, whose clock runs only while it is engaged. The Eco-Faminto's
/// <c>voice_lure</c> (V70) has its own tests (<see cref="VoiceLureAbilityTests"/>).
/// </summary>
public sealed class NpcAbilityTests
{
    private const float Step = 0.125f; // exact in binary, so the accumulated engaged time lands on the interval exactly
    private const float Interval = 15f;
    private const float Duration = 5f;
    private const string ImmunityJson = """{"abilities":[{"id":"knockback_immunity","interval_s":15.0,"duration_s":5.0}]}""";

    private static DifficultyPresetDefinition Normal => TestGameDataFactory.StandardDifficulty;

    private static EnemyDefinition Enemy(string id, string behaviorJson, bool boss = true) =>
        new(id, "Chefe", "mini_boss", 3, boss, false, 400f, 20f, 4f, 14f, 1, 1, 1, behaviorJson, null);

    private static GameDataSet DataWith(params EnemyDefinition[] enemies) =>
        new([], [], [], [], [], [], [], enemies: enemies);

    private static NpcAbilityCatalog Catalog(params EnemyDefinition[] enemies) =>
        NpcAbilityCatalog.Build(DataWith(enemies), NpcAbilityRegistry.CreateDefault(), ContentValidationMode.Strict);

    private static Actor Boss(Vector3 position) =>
        new("boss", Faction.Hostile, position) { Health = new HealthComponent(400f) };

    [Fact]
    public void Registry_RejectsASecondArchetypeWithTheSameId()
    {
        var registry = NpcAbilityRegistry.CreateDefault();
        Assert.True(registry.TryGet(KnockbackImmunityAbility.AbilityId, out var original));

        var ex = Assert.Throws<ArgumentException>(() => registry.Register(new KnockbackImmunityAbility()));
        Assert.Contains(KnockbackImmunityAbility.AbilityId, ex.Message, StringComparison.Ordinal);
        Assert.Equal([KnockbackImmunityAbility.AbilityId, VoiceLureAbility.AbilityId], registry.Ids.Order(StringComparer.Ordinal));
        Assert.True(registry.TryGet(KnockbackImmunityAbility.AbilityId, out var kept) && ReferenceEquals(original, kept));
    }

    /// <summary>Runs <paramref name="seconds"/> of fixed steps the way the session does: statuses, then abilities.</summary>
    private static void Simulate(NpcAbilityDirector director, Actor actor, EnemyDefinition enemy, float seconds, bool engaged)
    {
        int steps = (int)MathF.Round(seconds / Step);
        for (int i = 0; i < steps; i++)
        {
            actor.StatusEffects.Tick(Step, actor.Health, actor.Sap);
            var situation = engaged
                ? new NpcAbilitySituation(EnemyStateId.Chase, TargetKnown: true, IsBreu: false, Prey: null)
                : new NpcAbilitySituation(EnemyStateId.Patrol, TargetKnown: false, IsBreu: false, Prey: null);
            director.Tick(actor, enemy, in situation, Step);
        }
    }

    [Fact]
    public void Catalog_ParsesTheImmunityEntry()
    {
        var boss = Enemy("boss", ImmunityJson);
        var catalog = Catalog(boss, Enemy("shade", "{}", boss: false));

        var ability = Assert.Single(catalog.For("boss"));
        Assert.Equal(KnockbackImmunityAbility.AbilityId, ability.AbilityId);
        var parameters = Assert.IsType<KnockbackImmunityParameters>(ability.Parameters);
        Assert.Equal(Interval, parameters.IntervalSeconds);
        Assert.Equal(Duration, parameters.DurationSeconds);
        Assert.Empty(catalog.For("shade"));
        Assert.Empty(catalog.For("unknown_enemy"));
    }

    [Theory]
    [InlineData("""{"abilities":{"id":"knockback_immunity"}}""")]
    [InlineData("""{"abilities":["knockback_immunity"]}""")]
    [InlineData("""{"abilities":[{"id":"stone_skin","interval_s":15,"duration_s":5}]}""")]
    [InlineData("""{"abilities":[{"id":"knockback_immunity","interval_s":15}]}""")]
    [InlineData("""{"abilities":[{"id":"knockback_immunity","interval_s":15,"duration_s":5,"radius_m":2}]}""")]
    [InlineData("""{"abilities":[{"id":"knockback_immunity","interval_s":5,"duration_s":5}]}""")]
    [InlineData("""{"abilities":[{"id":"knockback_immunity","interval_s":"15","duration_s":5}]}""")]
    [InlineData("""{"abilities":[{"id":"knockback_immunity","interval_s":15,"duration_s":5},{"id":"knockback_immunity","interval_s":20,"duration_s":5}]}""")]
    public void Catalog_FailsFastOnABrokenEntry(string json)
    {
        Assert.Throws<ContentValidationException>(() => Catalog(Enemy("boss", json)));

        // Release keeps the game running: the enemy simply has no abilities, and it is reported.
        var lenient = NpcAbilityCatalog.Build(DataWith(Enemy("boss", json)), NpcAbilityRegistry.CreateDefault(), ContentValidationMode.Lenient);
        Assert.Empty(lenient.For("boss"));
        Assert.Equal("boss", Assert.Single(lenient.DisabledEnemyIds));
    }

    [Fact]
    public void Immunity_OpensEveryIntervalForItsDuration()
    {
        var events = new EventBus();
        var enemy = Enemy("boss", ImmunityJson);
        var director = new NpcAbilityDirector(Catalog(enemy), events);
        var boss = Boss(Vector3.Zero);

        Simulate(director, boss, enemy, Interval - 0.5f, engaged: true);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));

        Simulate(director, boss, enemy, 0.5f, engaged: true);
        var window = Assert.Single(boss.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.KnockbackImmune);
        Assert.Equal(Duration, window.TotalDurationSeconds, precision: 3);

        // The window closes after its duration; the next opens one interval after the previous one opened.
        Simulate(director, boss, enemy, Duration + Step, engaged: true);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
        Simulate(director, boss, enemy, Interval - Duration - 2f * Step, engaged: true);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
        Simulate(director, boss, enemy, 2f * Step, engaged: true);
        Assert.True(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
    }

    [Fact]
    public void Immunity_TimerRunsOnlyWhileEngagedAndAlive()
    {
        var enemy = Enemy("boss", ImmunityJson);
        var director = new NpcAbilityDirector(Catalog(enemy), new EventBus());
        var boss = Boss(Vector3.Zero);

        // A patrolling or returning boss never roots itself, however long it waits.
        Simulate(director, boss, enemy, 4f * Interval, engaged: false);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));

        // Engaged time accumulates across pauses: 10 s, a disengaged minute, then 5 s more.
        Simulate(director, boss, enemy, 10f, engaged: true);
        Simulate(director, boss, enemy, 60f, engaged: false);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
        Simulate(director, boss, enemy, 5f, engaged: true);
        Assert.True(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));

        // A dead enemy does not tick.
        var fallen = Boss(Vector3.Zero);
        var actors = new ActorRegistry();
        actors.Register(fallen);
        var killer = actors.Register(new Actor("player", Faction.Player, Vector3.UnitX) { Health = new HealthComponent(100f) });
        new CombatResolver(TestGameDataFactory.CreateNoCrit(), actors, new EventBus())
            .Resolve(new DamageRequest(killer.Id, fallen.Id, null, 10_000f, Vector3.Zero, Vector3.Zero), 0.0, Normal);
        Simulate(director, fallen, enemy, 2f * Interval, engaged: true);
        Assert.Empty(fallen.StatusEffects.Active);
    }

    [Fact]
    public void Immunity_ResetRestartsTheTimer()
    {
        var enemy = Enemy("boss", ImmunityJson);
        var director = new NpcAbilityDirector(Catalog(enemy), new EventBus());
        var boss = Boss(Vector3.Zero);

        Simulate(director, boss, enemy, Interval - 1f, engaged: true);
        director.Reset(boss);
        Simulate(director, boss, enemy, 2f, engaged: true);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
    }

    [Fact]
    public void Engagement_IsChaseAttackAndRecover()
    {
        Assert.True(NpcAbilityDirector.IsEngaged(EnemyStateId.Chase));
        Assert.True(NpcAbilityDirector.IsEngaged(EnemyStateId.Attack));
        Assert.True(NpcAbilityDirector.IsEngaged(EnemyStateId.Recover));
        foreach (var calm in new[] { EnemyStateId.Idle, EnemyStateId.Patrol, EnemyStateId.Alert, EnemyStateId.Return, EnemyStateId.Dead })
            Assert.False(NpcAbilityDirector.IsEngaged(calm));
    }

    [Fact]
    public void Immunity_BlocksKnockbackOnlyInsideTheWindow()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var pushes = new List<KnockbackApplied>();
        events.Subscribe<KnockbackApplied>(pushes.Add);
        var combat = new CombatResolver(data, actors, events, new Random(1), (actor, d) => actor.Position + d);
        var enemy = Enemy("boss", ImmunityJson);
        var director = new NpcAbilityDirector(Catalog(enemy), events);

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(100f),
            Attributes = new AttributesComponent(0, 0, 0, 0),
        });
        var boss = actors.Register(Boss(new Vector3(2f, 0f, 0f)));
        DamageRequest Hit() => new(player.Id, boss.Id, null, 5f, boss.Position, new Vector3(1.4f, 0f, 0f));

        // Outside the window the boss is pushed like anyone else.
        combat.Resolve(Hit(), 0.0, Normal);
        Assert.Equal(3.4f, boss.Position.X, precision: 3);
        Assert.Single(pushes);

        // Inside it, the hit still lands but the boss does not move and no push is published.
        Simulate(director, boss, enemy, Interval, engaged: true);
        Assert.True(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
        float health = boss.Health!.Current;
        var inside = combat.Resolve(Hit(), 1.0, Normal);
        Assert.True(inside.Applied);
        Assert.True(boss.Health.Current < health);
        Assert.Equal(3.4f, boss.Position.X, precision: 3);
        Assert.Single(pushes);

        // Once the window closes it is pushed again.
        Simulate(director, boss, enemy, Duration + Step, engaged: true);
        Assert.False(boss.StatusEffects.Has(StatusEffectKind.KnockbackImmune));
        combat.Resolve(Hit(), 2.0, Normal);
        Assert.Equal(4.8f, boss.Position.X, precision: 3);
        Assert.Equal(2, pushes.Count);
    }
}
