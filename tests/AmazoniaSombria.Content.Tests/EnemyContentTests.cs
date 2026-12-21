using System.Text.Json;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The bestiary and the AI/perception constants of the seed against their typed loaders (R1-10, V36): strict
/// behavior_json, boss phases reachable by health, the M8 chain with the forms of fear (V56), the Breu light (V59)
/// and the night danger of every zone (V54).
/// </summary>
public sealed class EnemyContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Seed = new(LoadSeededData);

    private static GameDataSet LoadSeededData()
    {
        string path = Path.Combine(Path.GetTempPath(), $"amazonia_enemies_{Guid.NewGuid():N}.db");
        try
        {
            using (var memory = ContentTestSupport.OpenSeededContentDatabase(Root))
            using (var file = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                file.Open();
                memory.BackupDatabase(file);
            }
            return new SqliteGameDataSource(path).Load();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Every_behavior_json_parses_strictly_with_no_unknown_key()
    {
        var catalog = EnemyBehaviorCatalog.Build(Seed.Value, ContentValidationMode.Strict);

        Assert.Equal(Seed.Value.Enemies.Count, catalog.Rows.Count);
        Assert.Empty(catalog.IgnoredKeys);
        Assert.All(Seed.Value.Enemies.Values, e => Assert.Equal(e.IsBoss, catalog.Rows[e.Id].Boss is not null));
    }

    [Fact]
    public void Every_later_boss_phase_is_reached_by_health()
    {
        // No scripted phase trigger exists in v1, so a phase without a threshold would never be entered (W4 review).
        foreach (var boss in Seed.Value.Enemies.Values.Where(e => e.IsBoss))
        {
            var phases = BossEncounterProfile.From(boss).Phases;
            Assert.All(phases, p => Assert.True(p.EnterBelowHealthRatio is not null, $"{boss.Id} phase '{p.Name}' has no threshold."));
        }
    }

    [Fact]
    public void Every_boss_shows_each_phase_in_order_and_falls_only_in_its_last()
    {
        // V62: damage past the next threshold is lost, so even a strike ten times the boss's health never skips a
        // phase; the M4 boss and both M8 bosses follow the same gate.
        var data = Seed.Value;
        var normal = data.DifficultyPresets["normal"];
        foreach (var definition in data.Enemies.Values.Where(e => e.IsBoss))
        {
            var encounter = BossEncounterProfile.From(definition);
            var actors = new ActorRegistry();
            var combat = new CombatResolver(data, actors, new EventBus(), new Random(1));
            var blade = actors.Register(new Actor("test_blade", Faction.Player, Vector3.Zero));
            var boss = actors.Register(new Actor(definition.Id, Faction.Hostile, Vector3.UnitZ)
            {
                Health = new HealthComponent(definition.MaxHealth),
            });
            var health = boss.Health!;
            var phases = encounter.CreatePhaseMachine();
            phases.GateHealth(health);
            DamageResult Strike() => combat.Resolve(
                new DamageRequest(blade.Id, boss.Id, null, definition.MaxHealth * 10f, boss.Position, Vector3.Zero), 0.0, normal);

            while (!phases.IsFinalPhase)
            {
                float next = encounter.Phases[phases.CurrentPhase.PhaseIndex].EnterBelowHealthRatio!.Value;
                var hit = Strike();
                Assert.False(hit.TargetKilled, $"{definition.Id} fell in '{phases.CurrentPhase.Name}'.");
                Assert.Equal(next * health.Max, health.Current, 2);
                Assert.True(phases.EvaluateHealth(health), $"{definition.Id} did not leave '{phases.CurrentPhase.Name}'.");
            }

            Assert.Equal(Enumerable.Range(1, encounter.Phases.Count), phases.TransitionHistory);
            Assert.True(Strike().TargetKilled, $"{definition.Id} cannot fall in its last phase.");
        }
    }

    [Fact]
    public void M8_chain_is_kaue_then_the_entity_changing_form_at_75_50_25_and_earlier_in_the_lantern_light()
    {
        var data = Seed.Value;

        // GDD_ROTEIRO_MISSOES M8: Fase 1 Ancião Kauê (enrages below 45 %), then Fase 2 Anhangá-Vazio.
        var kaue = BossEncounterProfile.From(data.Enemies["master_kaue"]);
        Assert.Equal("void_anhanga", kaue.SucceededById);
        Assert.False(kaue.ReactsToLight);
        Assert.Equal(1.35f, kaue.Phases[^1].AggressionMultiplier);
        Assert.Equal(["master_kaue", "void_anhanga"], data.Missions["m8_dead_lights"].Objectives
            .Where(o => o.ObjectiveType == "boss").OrderBy(o => o.StepOrder).Select(o => o.TargetId ?? string.Empty));

        // V56: forms at 75 % / 50 % / 25 % (provisional), the lantern bringing each change 10 % earlier.
        var entity = BossEncounterProfile.From(data.Enemies["void_anhanga"]);
        Assert.Equal(0.10f, entity.LightPhaseLeadRatio, 3);
        Assert.Equal(["jaguar_shadow", "faceless_mother", "cloaked_man", "dead_lights"], entity.Phases.Select(p => p.Form));
        Assert.Equal(["2A", "2A", "2A", "2B"], entity.Phases.Select(p => p.Stage));
        Assert.Equal([1f, 1f, 1.35f, 1.35f], entity.Phases.Select(p => p.AggressionMultiplier));

        Assert.Equal(new[] { (100, "jaguar_shadow"), (75, "faceless_mother"), (50, "cloaked_man"), (25, "dead_lights") },
            FormChanges(entity, lead: 0f));
        Assert.Equal(new[] { (100, "jaguar_shadow"), (85, "faceless_mother"), (60, "cloaked_man"), (35, "dead_lights") },
            FormChanges(entity, lead: entity.LightPhaseLeadRatio));

        // The light comes from the Lanterna de Copaíba, a tool the M6 reward gives before M8.
        Assert.Equal("copaiba_lantern", data.Missions["m6_dark_night"].RewardItemId);
        using var lantern = JsonDocument.Parse(data.Items["copaiba_lantern"].EffectJson!);
        Assert.True(lantern.RootElement.GetProperty("light_radius_m").GetSingle() > 0f);
    }

    /// <summary>Health percentage at which each form begins while the boss loses 1 % per hit.</summary>
    private static (int Percent, string Form)[] FormChanges(BossEncounterProfile boss, float lead)
    {
        var machine = boss.CreatePhaseMachine();
        var health = new HealthComponent(880f);
        var changes = new List<(int, string)> { (100, machine.CurrentPhase.Form!) };
        for (int percent = 99; percent >= 1; percent--)
        {
            health.RestoreCurrent(880f * percent / 100f);
            if (machine.EvaluateHealth(health, lead))
                changes.Add((percent, machine.CurrentPhase.Form!));
        }
        return changes.ToArray();
    }

    [Fact]
    public void Ai_and_perception_constants_load_and_the_breu_light_has_its_owner_value()
    {
        var data = Seed.Value;
        var ai = EnemyAiTuning.FromBalance(data);
        var perception = PerceptionTuning.FromBalance(data);

        Assert.Equal(0.6f, perception.BreuLightMultiplier, 3); // V59
        Assert.True(ai.CorpseSeconds > 0f);
        Assert.Contains("PROVISIONAL", data.BalanceConstants[EnemyAiTuning.MeleeHeightToleranceKey].Description);
    }

    [Fact]
    public void Every_zone_night_danger_only_widens_sight()
    {
        // V54: night_danger_mult is a detection-range multiplier in the Breu; below 1 it would hide enemies instead.
        Assert.All(Seed.Value.Zones.Values, z => Assert.True(z.NightDangerMult >= 1f, $"{z.Id}: {z.NightDangerMult}"));
    }
}
