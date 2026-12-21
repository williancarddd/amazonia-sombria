using AmazoniaSombria.Client.Audio;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Abilities.Npc;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Content.Tests.PresentationTestDoubles;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The Eco-Faminto's "Isca de voz" (V70) on the real content: the seed configures the voice lure (PROVISIONAL numbers),
/// the live session lures in the Breu and never by day, coming to the voice gets the player noticed and struck once at
/// ×1.5, and the presentation ripples where the voice comes from and plays a catalogued placeholder cue.
/// </summary>
public sealed class VoiceLureContentTests
{
    private const float Step = 1f / 60f;
    private const string Echo = "hungry_echo";
    private const string DangerZone = "ancients_edge"; // night_danger_mult 2.0, no map spawner nearby

    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load());
    private static readonly Lazy<WorldLayout> Layout = new(() => ContentTestSupport.ReadWorldWithoutWarnings(Root));
    private static readonly Lazy<JsonTextProvider> Text = new(() =>
        new JsonTextProvider(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));

    private static VoiceLureParameters SeedLure()
    {
        var catalog = NpcAbilityCatalog.Build(Data.Value, NpcAbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        var lure = Assert.Single(catalog.For(Echo), a => a.AbilityId == VoiceLureAbility.AbilityId);
        return Assert.IsType<VoiceLureParameters>(lure.Parameters);
    }

    [Fact]
    public void TheEcoFaminto_AloneCarriesTheVoiceLure_WithTheProvisionalNumbers()
    {
        var data = Data.Value;
        Assert.True(data.Enemies[Echo].IsNightOnly, "The Eco-Faminto only walks in the Breu (GDD_DICIONARIO).");
        Assert.Equal(new VoiceLureParameters(9f, 3f, 4f, 18f, 3f, 2f, 1.5f), SeedLure()); // owner V70, PROVISIONAL

        var catalog = NpcAbilityCatalog.Build(data, NpcAbilityRegistry.CreateDefault(), ContentValidationMode.Strict);
        foreach (var enemy in data.Enemies.Values.Where(e => e.Id != Echo))
            Assert.DoesNotContain(catalog.For(enemy.Id), a => a.AbilityId == VoiceLureAbility.AbilityId);
        Assert.DoesNotContain("mimics_voice", data.Enemies[Echo].BehaviorJson, StringComparison.Ordinal);
    }

    [Fact]
    public void In_the_breu_the_echo_lures_and_coming_to_its_voice_earns_one_ambush_strike()
    {
        var lure = SeedLure();
        var spot = QuietSpot();

        // A plain strike of an Eco that simply noticed the player, for comparison.
        float plain = FirstStrikes(spot, provokeAtOnce: true, out _, out _)[0];
        Assert.True(plain > 0f);

        var strikes = FirstStrikes(spot, provokeAtOnce: false, out var started, out var ambushes);
        var voice = Assert.Single(started);
        Assert.Equal(lure.LureDurationSeconds, voice.DurationSeconds);
        Assert.Equal(lure.AmbushDamageMult, Assert.Single(ambushes).DamageMultiplier);
        Assert.Equal(plain * lure.AmbushDamageMult, strikes[0], 2);
        Assert.Equal(plain, strikes[1], 2);
    }

    [Fact]
    public void A_player_on_a_ledge_above_the_voice_does_not_spring_it()
    {
        var (rpg, echo, voice, ended) = LuringEcho();
        float reach = Data.Value.GetConstant(EnemyAiTuning.MeleeHeightToleranceKey);

        // Above the voice, out of the Eco's melee reach (a bridge or ledge): nothing.
        var above = echo.Actor.Position + voice.Offset + Vector3.Up * (reach + 1f);
        rpg.Update(Step, above, 0f, out _);
        Assert.Empty(ended);
        Assert.NotEqual(EnemyStateId.Chase, echo.Brain.CurrentStateId);

        // On the ground there: sprung.
        rpg.Update(Step, echo.Actor.Position + voice.Offset, 0f, out _);
        Assert.Equal(VoiceLureEnd.Sprung, Assert.Single(ended).Reason);
    }

    [Fact]
    public void An_echo_that_goes_dormant_mid_lure_ends_it_when_it_wakes()
    {
        var (rpg, echo, _, ended) = LuringEcho();
        var near = rpg.PlayerActor.Position;

        // The player leaves the activity radius for a step (the Eco sleeps), then comes back (it wakes).
        float away = Data.Value.GetConstant("actor_activity_radius_m") + Data.Value.GetConstant("actor_activity_hysteresis_m") + 20f;
        rpg.Update(Step, near + new Vector3(away, 0f, 0f), 0f, out _);
        Assert.Empty(ended);
        rpg.Update(Step, near, 0f, out _);
        Assert.Equal(VoiceLureEnd.Interrupted, Assert.Single(ended).Reason);
        Assert.NotEqual(EnemyStateId.Chase, echo.Brain.CurrentStateId);
    }

    /// <summary>A session in the Breu with an Eco luring a player 17 m away (heard, unseen).</summary>
    private static (RpgSessionController Rpg, EnemyUnit Echo, VoiceLureStarted Voice, List<VoiceLureEnded> Ended) LuringEcho()
    {
        var spot = QuietSpot();
        var events = new EventBus();
        var lures = new List<VoiceLureStarted>();
        var ended = new List<VoiceLureEnded>();
        events.Subscribe<VoiceLureStarted>(lures.Add);
        events.Subscribe<VoiceLureEnded>(ended.Add);
        var rpg = CreateSession(23f, spot, events);
        var echo = rpg.SpawnEnemy(Data.Value.Enemies[Echo], spot);
        var player = spot + new Vector3(0f, 0f, 17f);
        for (int i = 0; i < 15 * 60 && lures.Count == 0; i++)
            rpg.Update(Step, player, 0f, out _);
        return (rpg, echo, Assert.Single(lures), ended);
    }

    [Fact]
    public void By_day_the_echo_never_lures()
    {
        var spot = QuietSpot();
        var events = new EventBus();
        var started = new List<VoiceLureStarted>();
        events.Subscribe<VoiceLureStarted>(started.Add);
        var rpg = CreateSession(10.5f, spot, events);
        rpg.SpawnEnemy(Data.Value.Enemies[Echo], spot);

        var player = spot + new Vector3(0f, 0f, 12f);
        for (int i = 0; i < 25 * 60; i++)
            rpg.Update(Step, player, 0f, out _);
        Assert.Empty(started);
    }

    /// <summary>
    /// An Eco in the Breu and a player standing out of its sight but within its hearing. Either the Eco is provoked at
    /// once, or the player waits for the voice and walks to it. Returns the damage of the Eco's first two strikes.
    /// </summary>
    private static float[] FirstStrikes(Vector3 spot, bool provokeAtOnce, out List<VoiceLureStarted> started, out List<AmbushStruck> ambushes)
    {
        var events = new EventBus();
        var lures = new List<VoiceLureStarted>();
        var sprung = new List<VoiceLureEnded>();
        var struck = new List<AmbushStruck>();
        events.Subscribe<VoiceLureStarted>(lures.Add);
        events.Subscribe<VoiceLureEnded>(sprung.Add);
        events.Subscribe<AmbushStruck>(struck.Add);
        var rpg = CreateSession(23f, spot, events);
        var echo = rpg.SpawnEnemy(Data.Value.Enemies[Echo], spot);
        var strikes = new List<float>();
        using var hits = events.Subscribe<DamageApplied>(e =>
        {
            if (e.Source == echo.Actor.Id && e.Target == rpg.PlayerActor.Id)
                strikes.Add(e.Amount);
        });

        // 17 m: inside the 18 m hearing, beyond the 15.6 m the Eco sees in this zone's Breu (13 m × 2.0 × 0.6).
        var player = spot + new Vector3(0f, 0f, 17f);
        if (provokeAtOnce)
        {
            player = spot + new Vector3(0f, 0f, 1.5f);
            echo.Brain.Provoke(player, memorySeconds: 4f);
        }
        else
        {
            for (int i = 0; i < 15 * 60 && lures.Count == 0; i++)
                rpg.Update(Step, player, 0f, out _);
            var voice = Assert.Single(lures);
            Assert.Equal(echo.Actor.Id, voice.Actor);
            Assert.False(echo.Actor.HasDetectedPlayer, "The Eco lures a player it has not found.");

            // The player walks into the voice: the Eco notices them at once, as a hit would make it.
            player = echo.Actor.Position + voice.Offset;
            rpg.Update(Step, player, 0f, out _);
            Assert.Equal(VoiceLureEnd.Sprung, Assert.Single(sprung).Reason);
            Assert.Equal(EnemyStateId.Chase, echo.Brain.CurrentStateId);
            Assert.True(echo.Brain.Context.IsProvoked);
            Assert.True(echo.Awareness.Value > 0.9f);
        }

        for (int i = 0; i < 6 * 60 && strikes.Count < 2; i++)
            rpg.Update(Step, player, 0f, out _);
        Assert.Equal(2, strikes.Count);
        started = lures;
        ambushes = struck;
        return strikes.ToArray();
    }

    // ------------------------------------------------------------------ presentation

    [Fact]
    public void TheRipple_HangsWhereTheVoiceIs_FollowingTheEcoAtTheDrawAlpha()
    {
        var vfx = new VoiceLureVfx(DummyTexture(), (_, _) => 0.25f);
        var echo = new Actor(Echo, Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(140f) };
        var actors = new List<Actor> { echo };
        vfx.Start(new VoiceLureStarted(echo.Id, new Vector3(0f, 0f, 4f), new Vector3(0f, 0f, 4f), 3f));

        // The Eco moved 2 m this step; drawn halfway, the voice hangs at mouth height over the ground there.
        echo.BeginFixedStep();
        echo.Position = new Vector3(2f, 0f, 0f);
        vfx.Update(0.5f, actors);
        var expected = new Vector3(1f, 0.25f + VoiceLureVfx.VoiceHeightMeters, 4f);
        Assert.True(vfx.TryGetVoicePoint(echo.Id, actors, 0.5f, out var point));
        Assert.Equal(expected, point);

        var sink = new RecordingBillboardSink();
        vfx.QueueAdditive(sink, Camera(), actors, 0.5f);
        Assert.True(sink.Additive > 0, "The ripple is drawn as additive rings.");
        Assert.Equal(0, sink.Alpha);
        Assert.All(sink.Centers, c => Assert.Equal(expected, c));
    }

    [Fact]
    public void TheRipple_EndsWithItsLure_ItsEcoOrItsDuration()
    {
        var echo = new Actor(Echo, Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(140f) };
        var actors = new List<Actor> { echo };
        VoiceLureVfx Started()
        {
            var v = new VoiceLureVfx(DummyTexture());
            v.Start(new VoiceLureStarted(echo.Id, Vector3.UnitZ * 4f, Vector3.UnitZ * 4f, 3f));
            v.Update(0.5f, actors);
            Assert.Equal(1, v.ActiveLureCount);
            return v;
        }

        // Sprung or interrupted: a short fade, then gone.
        var ended = Started();
        ended.End(echo.Id);
        ended.Update(VoiceLureVfx.EndFadeSeconds * 0.5f, actors);
        Assert.Equal(1, ended.ActiveLureCount);
        ended.Update(VoiceLureVfx.EndFadeSeconds, actors);
        Assert.Equal(0, ended.ActiveLureCount);

        // Its whole duration.
        var expired = Started();
        expired.Update(2.6f, actors);
        Assert.Equal(0, expired.ActiveLureCount);

        // The Eco despawned (dawn) or was killed.
        var despawned = Started();
        despawned.Update(Step, []);
        Assert.Equal(0, despawned.ActiveLureCount);
        var killed = Started();
        killed.ForgetIndex(echo.Id.Index);
        Assert.Equal(0, killed.ActiveLureCount);

        // A teleport drops the ambush flashes only: the ripple mirrors a lure still live in the simulation.
        var teleported = Started();
        teleported.Flash(Vector3.Zero);
        teleported.ClearFlashes();
        Assert.Equal(1, teleported.ActiveLureCount);
        Assert.Equal(0, teleported.ActiveFlashCount);
    }

    [Fact]
    public void TheAmbushStrike_FlashesOneRingOverTheAttacker()
    {
        var vfx = new VoiceLureVfx(DummyTexture());
        vfx.Flash(new Vector3(3f, 0f, 1f));
        var sink = new RecordingBillboardSink();
        vfx.QueueAdditive(sink, Camera(), [], 0f);
        Assert.Equal(1, sink.Additive);
        Assert.Equal(3f, sink.Centers[0].X);
        Assert.True(sink.Centers[0].Y > 0f);

        vfx.Update(1f);
        Assert.Equal(0, vfx.ActiveFlashCount);
    }

    [Fact]
    public void TheVoice_IsACataloguedPositionalCue_HeardBeyondTheLure()
    {
        var cue = Assert.Single(SoundCatalog.Sfx, c => c.Id == Cues.EchoVoiceLure);
        Assert.True(cue.Spatial, "The voice comes from a place.");
        Assert.True(cue.MaxDistance >= SeedLure().HearingRadiusMeters);
        string sfx = Path.Combine(Root, "Content", "Audio", "Sfx");
        Assert.NotEmpty(Directory.GetFiles(sfx, $"{cue.FilePrefix}*.wav", SearchOption.AllDirectories));
    }

    // ------------------------------------------------------------------ session fixtures

    private static RpgSessionController CreateSession(float hour, Vector3 start, EventBus events)
    {
        var layout = Layout.Value;
        return new RpgSessionController(
            Data.Value,
            events,
            Text.Value,
            new BoundedFlatTerrain(layout.Width, layout.Depth),
            layout,
            new SpatialHashGrid(),
            saves: null,
            start,
            gameVersion: "0.1.0",
            getTimeOfDayHours: () => hour,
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
