using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Enemies in the live gameplay session against the real content and world: boss adds and their spit removed with a
/// lost fight (V13), the lantern hastening the Anhangá-Vazio's forms (V56), every form shown against one-hit strikes
/// (V62), night danger widening sight but never damage (V54), the lantern lighting its bearer in the Breu (V59), the
/// corpse time read from data (W4 review) and a broken enemy row failing the session build as content (V64).
/// </summary>
public sealed class EnemySessionBehaviourTests
{
    private const float Step = 1f / 60f;
    private const string DangerZone = "ancients_edge"; // night_danger_mult 2.0, no map spawner nearby

    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load());
    private static readonly Lazy<WorldLayout> Layout = new(() => ContentTestSupport.ReadWorldWithoutWarnings(Root));
    private static readonly Lazy<JsonTextProvider> Text = new(() =>
        new JsonTextProvider(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));

    private sealed class Clock
    {
        public float Hour { get; set; } = 10.5f;
    }

    [Fact]
    public void A_lost_boss_fight_takes_the_summoned_adds_and_the_spit_in_flight_away()
    {
        var spot = QuietSpot();
        var rpg = CreateSession(new Clock(), spot);
        var boss = rpg.SpawnEnemy(Data.Value.Enemies["voice_echo"], spot + new Vector3(0f, 0f, 5f));
        var bossDef = boss.Definition;
        int shadesBefore = rpg.Enemies.Count(e => e.Definition.Id == "touched_shade");

        // Phase 2 at 50 % health summons its two Vultos-Tocados, tracked as this boss's adds.
        boss.Actor.Health!.RestoreCurrent(boss.Actor.Health.Max * 0.49f);
        rpg.Update(Step, spot, 0f, out _);
        Assert.Equal("phase_2", boss.BossPhases!.CurrentPhase.Name);
        var adds = rpg.GetBossAdds(boss.Actor.Id);
        Assert.Equal(2, adds.Count);
        Assert.Equal(shadesBefore + 2, rpg.Enemies.Count(e => e.Definition.Id == "touched_shade"));

        // A slow bolt still in flight when the player falls.
        rpg.Projectiles.Add(new EnemyProjectile(boss.Actor.Id, rpg.PlayerActor.Id, spot + new Vector3(0f, 1f, 30f),
            new Vector3(0f, 0f, 0.01f), damage: 1f, maxRangeMeters: 100f, isMistBolt: true));

        Kill(rpg);
        RunUntilRespawned(rpg, spot);

        Assert.All(adds, id => Assert.Null(rpg.Actors.TryGet(id)));
        Assert.DoesNotContain(rpg.Projectiles, p => p.SourceId == boss.Actor.Id);
        Assert.Equal(shadesBefore, rpg.Enemies.Count(e => e.Definition.Id == "touched_shade"));

        // The boss itself returns at full health in its first phase, with no adds yet (V13).
        var fresh = Assert.Single(rpg.Enemies, e => e.Definition == bossDef);
        Assert.Equal(fresh.Actor.Health!.Max, fresh.Actor.Health.Current);
        Assert.Equal("phase_1", fresh.BossPhases!.CurrentPhase.Name);
        Assert.Empty(rpg.GetBossAdds(fresh.Actor.Id));
    }

    [Fact]
    public void The_lantern_light_on_the_entity_breaks_its_first_form_ten_percent_earlier()
    {
        var spot = QuietSpot();
        string FormAtEightyPercent(bool carriesLantern)
        {
            var rpg = CreateSession(new Clock { Hour = 23f }, spot);
            if (carriesLantern)
                rpg.Tools.Add("copaiba_lantern");
            var boss = rpg.SpawnEnemy(Data.Value.Enemies["void_anhanga"], spot + new Vector3(0f, 0f, 4f));
            boss.Actor.Health!.RestoreCurrent(boss.Actor.Health.Max * 0.80f);
            rpg.Update(Step, spot, 0f, out _);
            return boss.BossPhases!.CurrentPhase.Form!;
        }

        Assert.Equal("jaguar_shadow", FormAtEightyPercent(carriesLantern: false));
        Assert.Equal("faceless_mother", FormAtEightyPercent(carriesLantern: true));
    }

    [Theory]
    [InlineData(false, new[] { 0.75f, 0.50f, 0.25f })]
    [InlineData(true, new[] { 0.85f, 0.60f, 0.35f })]
    public void The_entity_shows_every_form_in_order_against_one_hit_strikes(bool carriesLantern, float[] gates)
    {
        // V62: a strike of 90 % of its health stops at the next form (10 % earlier in the lantern light, V56); the
        // next step enters that form, and only the last form can fall.
        var spot = QuietSpot();
        var events = new EventBus();
        var rpg = CreateSession(new Clock { Hour = 23f }, spot, events);
        if (carriesLantern)
            rpg.Tools.Add("copaiba_lantern");
        var boss = rpg.SpawnEnemy(Data.Value.Enemies["void_anhanga"], spot + new Vector3(0f, 0f, 4f));
        var health = boss.Actor.Health!;
        var blade = rpg.Actors.Register(new Actor("test_blade", Faction.Player, spot));
        var reported = new List<float>();
        using var subscription = events.Subscribe<DamageApplied>(e =>
        {
            if (e.Target == boss.Actor.Id)
                reported.Add(e.Amount);
        });
        DamageResult Strike() => rpg.Combat.Resolve(
            new DamageRequest(blade.Id, boss.Actor.Id, null, health.Max * 0.9f, boss.Actor.Position, Vector3.Zero),
            0.0, rpg.Difficulty);

        foreach (float gate in gates)
        {
            float before = health.Current;
            var hit = Strike();
            Assert.False(hit.TargetKilled);
            Assert.Equal(gate * health.Max, health.Current, 1);
            Assert.Equal(before - health.Current, hit.FinalDamage, 2);
            Assert.Equal(hit.FinalDamage, reported[^1], 3);
            rpg.Update(Step, spot, 0f, out _);
        }

        var phases = boss.BossPhases!;
        Assert.Equal(["jaguar_shadow", "faceless_mother", "cloaked_man", "dead_lights"],
            phases.TransitionHistory.Select(index => phases.Phases.Single(p => p.PhaseIndex == index).Form));
        Assert.True(Strike().TargetKilled);
    }

    [Fact]
    public void A_broken_enemy_row_fails_the_session_build_as_a_content_error()
    {
        // V64: the session is built inside a loading stage, so this exception reaches the recoverable error screen
        // (strict DEBUG and lenient Release alike: a missing required key has no stand-in).
        var data = Data.Value;
        var broken = data.Enemies["touched_shade"] with
        {
            BehaviorJson = data.Enemies["touched_shade"].BehaviorJson.Replace("\"leash_radius_m\"", "\"leash_radius\"", StringComparison.Ordinal),
        };
        var brokenData = new GameDataSet(
            data.Elements.Values, data.Classes.Values, data.Zones.Values, data.Campfires.Values, data.DifficultyPresets.Values,
            data.LevelProgression.Values, data.BalanceConstants.Values, data.Items.Values, data.Skills.Values,
            data.SkillTreeNodes.Values, data.Npcs.Values, data.Missions.Values, data.Dialogues.Values, data.Shops.Values,
            data.Enemies.Values.Select(e => e.Id == broken.Id ? broken : e));

        var error = Assert.Throws<ContentValidationException>(() => CreateSession(new Clock(), QuietSpot(), data: brokenData));
        Assert.Equal("touched_shade", error.ContentId);
    }

    [Fact]
    public void Night_danger_widens_sight_in_the_breu_and_the_lantern_bearer_is_seen_from_furthest()
    {
        var spot = QuietSpot();
        var data = Data.Value;
        float radius = data.Enemies["touched_shade"].DetectionRadius;
        float danger = data.Zones[DangerZone].NightDangerMult;
        float breuLight = PerceptionTuning.FromBalance(data).BreuLightMultiplier;
        Assert.True(danger * breuLight > 1f, "The test needs a zone whose night danger outweighs the darkness.");

        bool Spots(float hour, float distance, bool lantern)
        {
            var rpg = CreateSession(new Clock { Hour = hour }, spot);
            if (lantern)
                rpg.Tools.Add("copaiba_lantern");
            var shade = rpg.SpawnEnemy(data.Enemies["touched_shade"], spot - new Vector3(0f, 0f, distance));
            shade.Actor.YawRadians = 0f; // facing +Z, at the player
            rpg.Update(Step, spot, 0f, out _);
            return shade.Awareness.Value > 0f;
        }

        float justBeyondDay = radius + 0.5f;
        Assert.False(Spots(10.5f, justBeyondDay, lantern: false));
        Assert.True(Spots(23f, justBeyondDay, lantern: false), "In the Breu the zone's danger widens the range (V54).");

        float beyondDark = radius * danger * breuLight + 0.5f;
        Assert.False(Spots(23f, beyondDark, lantern: false));
        Assert.True(Spots(23f, beyondDark, lantern: true), "The lantern lights its bearer (V59).");
        Assert.False(Spots(23f, radius * danger + 0.5f, lantern: true));
    }

    [Fact]
    public void Night_danger_never_scales_an_enemy_strike()
    {
        var spot = QuietSpot();
        float StrikeDamage(float hour)
        {
            var events = new EventBus();
            var rpg = CreateSession(new Clock { Hour = hour }, spot, events);
            var shade = rpg.SpawnEnemy(Data.Value.Enemies["touched_shade"], spot - new Vector3(0f, 0f, 1.2f));
            float taken = 0f;
            using var subscription = events.Subscribe<DamageApplied>(e =>
            {
                if (e.Target == rpg.PlayerActor.Id && e.Source == shade.Actor.Id && taken == 0f)
                    taken = e.Amount;
            });
            shade.Brain.Provoke(spot, memorySeconds: 4f);
            for (int i = 0; i < 240 && taken == 0f; i++)
                rpg.Update(Step, spot, 0f, out _);
            return taken;
        }

        float day = StrikeDamage(10.5f);
        Assert.True(day > 0f);
        Assert.Equal(day, StrikeDamage(23f), 3);
    }

    [Fact]
    public void A_body_is_removed_after_the_corpse_time_of_the_data()
    {
        var spot = QuietSpot();
        var rpg = CreateSession(new Clock(), spot);
        var shade = rpg.SpawnEnemy(Data.Value.Enemies["touched_shade"], spot + new Vector3(0f, 0f, 6f));
        var killer = rpg.Actors.Register(new Actor("test_blade", Faction.Player, spot));
        Assert.True(rpg.Combat.Resolve(
            new DamageRequest(killer.Id, shade.Actor.Id, null, 1_000_000f, shade.Actor.Position, Vector3.Zero),
            0.0, rpg.Difficulty).Applied);

        float corpseSeconds = Data.Value.GetConstant(EnemyAiTuning.CorpseSecondsKey);
        Run(rpg, spot, corpseSeconds - 0.25f);
        Assert.Contains(shade, rpg.Enemies);
        Run(rpg, spot, 0.5f);
        Assert.DoesNotContain(shade, rpg.Enemies);
        Assert.Null(rpg.Actors.TryGet(shade.Actor.Id));
    }

    private static RpgSessionController CreateSession(Clock clock, Vector3 start, EventBus? events = null, GameDataSet? data = null)
    {
        var layout = Layout.Value;
        return new RpgSessionController(
            data ?? Data.Value,
            events ?? new EventBus(),
            Text.Value,
            new BoundedFlatTerrain(layout.Width, layout.Depth),
            layout,
            new SpatialHashGrid(),
            saves: null,
            start,
            gameVersion: "0.1.0",
            getTimeOfDayHours: () => clock.Hour,
            automaticSaves: false);
    }

    /// <summary>A point of the danger zone with no cover within 20 m and no map spawner within 60 m.</summary>
    private static Vector3 QuietSpot()
    {
        var layout = Layout.Value;
        var region = layout.Regions.First(r => r.ZoneId == DangerZone).Bounds;
        var cover = new Core.Perception.WorldOcclusionQuery([], layout.Cover);
        for (float z = region.Z + 30f; z < region.MaxZ - 30f; z += 4f)
        for (float x = region.X + 30f; x < region.MaxX - 30f; x += 4f)
        {
            var p = new Vector3(x, 0f, z);
            if (layout.Spawners.Any(s => Vector2.Distance(s.Position, new Vector2(x, z)) < 60f))
                continue;
            bool clear = true;
            for (float d = -20f; d <= 20f && clear; d += 1f)
            {
                var q = p + new Vector3(0f, 0f, d);
                clear = !cover.IsInsideCover(q) && !cover.IsLineOfSightBlocked(p, q);
            }
            if (clear)
                return p;
        }
        throw new InvalidOperationException($"No open spot in {DangerZone} for the test.");
    }

    private static void Run(RpgSessionController rpg, Vector3 player, float seconds)
    {
        for (float t = 0f; t < seconds; t += Step)
            rpg.Update(Step, player, 0f, out _);
    }

    private static void RunUntilRespawned(RpgSessionController rpg, Vector3 player)
    {
        rpg.Update(Step, player, 0f, out _);
        Assert.True(rpg.IsPlayerDying);
        for (int i = 0; i < 600 && rpg.IsPlayerDying; i++)
            rpg.Update(Step, player, 0f, out _);
        Assert.False(rpg.IsPlayerDying);
    }

    private static void Kill(RpgSessionController rpg)
    {
        var foe = rpg.Actors.Register(new Actor("test_foe", Faction.Hostile, rpg.PlayerActor.Position));
        Assert.True(rpg.Combat.Resolve(
            new DamageRequest(foe.Id, rpg.PlayerActor.Id, null, 1_000_000f, rpg.PlayerActor.Position, Vector3.Zero),
            0.0, rpg.Difficulty).Applied);
    }

    /// <summary>Flat ground over the real world's extent, so the navigation grid has the world's size.</summary>
    private sealed class BoundedFlatTerrain(float width, float depth) : ITerrainQuery
    {
        public float WaterLevelY => -10f;
        public float WorldHalfSize => MathF.Max(width, depth) * 0.5f;
        public Vector2 WorldMin => Vector2.Zero;
        public Vector2 WorldMax => new(width, depth);
        public float GetHeight(float x, float z) => 0f;
        public Vector3 GetNormal(float x, float z) => Vector3.Up;
        public SurfaceMaterial GetSurfaceAt(Vector3 position) => SurfaceMaterial.ForestFloor;
    }
}
