using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The mission rules the gameplay session applies around the Core mission state, driven on the real
/// <see cref="RpgSessionController"/> with the real content and world (W1 review #3): the M3 escort on a player death
/// (V02) and its hunters only while the collector follows (R4-03), the boss and marker encounter after a lost fight
/// (V13, the boss entrance shown once), the mission clock hold after a respawn and after a load (V03, V55), and the
/// NPC guidance from data, also when the path is chosen out of order (R4-08, R2-C).
/// </summary>
public sealed class SessionMissionRulesTests : IDisposable
{
    private const string PathId = "stone_warden";
    private const float StepSeconds = 0.1f;

    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Data = new(() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load());
    private static readonly Lazy<WorldLayout> Layout = new(() => ContentTestSupport.ReadWorldWithoutWarnings(Root));
    private static readonly Lazy<JsonTextProvider> Text = new(() =>
        new JsonTextProvider(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));

    private readonly EventBus _events = new();
    private readonly List<BossPhaseChanged> _bossEntrances = new();
    private readonly IDisposable _bossSubscription;

    public SessionMissionRulesTests()
    {
        // Mist-pulse screams reuse the event; only phase entrances count here.
        _bossSubscription = _events.Subscribe<BossPhaseChanged>(e =>
        {
            if (e.PhaseName != "scream")
                _bossEntrances.Add(e);
        });
    }

    public void Dispose() => _bossSubscription.Dispose();

    // ── Escort (V02, R4-03) ──

    [Fact]
    public void Escort_HuntersComeOnlyWhileTheCollectorFollows()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj3");
        var at = Ground(Marker("m3_obj3"));
        KeepPlayerAlive(rpg);

        Step(rpg, at);
        var escort = Assert.IsType<EscortUnit>(rpg.ActiveEscort);
        Assert.False(escort.IsFollowing);

        // R4-03: waiting to be found, the collector draws no pressure however long the player lingers.
        StepFor(rpg, at, Data.Value.GetConstant(BalanceKeys.EscortWaveIntervalSeconds) * 2f);
        Assert.Empty(HuntersOf(rpg, escort));

        Assert.True(rpg.TryInteractWith(rpg.Interactables.First(i => i.Kind == "escort").Key));
        Assert.True(escort.IsFollowing);
        StepFor(rpg, at, Data.Value.GetConstant(BalanceKeys.EscortWaveIntervalSeconds) + StepSeconds * 2f);

        Assert.NotEmpty(HuntersOf(rpg, escort));
    }

    [Fact]
    public void Escort_StopsAtThePlayersDeath_AndWaitsUnhurtAtItsStartAfterTheRespawn()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj3");
        var at = Ground(Marker("m3_obj3"));
        KeepPlayerAlive(rpg);
        Step(rpg, at);
        var escort = rpg.ActiveEscort!;
        Assert.True(rpg.TryInteractWith(rpg.Interactables.First(i => i.Kind == "escort").Key));
        StepFor(rpg, at, Data.Value.GetConstant(BalanceKeys.EscortWaveIntervalSeconds) + StepSeconds * 2f);
        Assert.NotEmpty(HuntersOf(rpg, escort));

        // Led some way and wounded when the player falls.
        escort.Actor.Position = escort.SpawnPosition + new Vector3(6f, 0f, 3f);
        escort.Actor.Health!.RestoreCurrent(escort.Actor.Health.Max * 0.4f);
        Kill(rpg);
        Step(rpg, at);

        // V02: the waves stop at once and the collector no longer follows while the player lies dead.
        Assert.True(rpg.IsPlayerDying);
        Assert.False(escort.IsFollowing);
        Assert.Empty(HuntersOf(rpg, escort));
        StepFor(rpg, at, Data.Value.GetConstant(BalanceKeys.PlayerDeathSequenceSeconds) * 0.5f);
        Assert.True(rpg.IsPlayerDying);
        Assert.Empty(HuntersOf(rpg, escort));

        FinishDeath(rpg);

        Assert.False(rpg.IsPlayerDying);
        Assert.Same(escort, rpg.ActiveEscort);
        Assert.Equal(escort.SpawnPosition, escort.Actor.Position);
        Assert.Equal(escort.Actor.Health.Max, escort.Actor.Health.Current);
        Assert.False(escort.IsFollowing);
        Assert.Contains(rpg.Interactables, i => i.Kind == "escort");
        Assert.Equal("m3_obj3", rpg.Missions.GetCurrentObjective("m3_thorns")?.Id); // the mission does not restart
    }

    // ── Boss and marker encounter after a lost fight (V13) ──

    [Fact]
    public void Boss_ReturnsAtFullHealthInItsFirstPhase_WithoutAnnouncingItsEntranceAgain()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m4_quarry", "m4_obj3");
        var near = Ground(Marker("m4_obj3") + new Vector2(5f, 0f));
        KeepPlayerAlive(rpg);

        Step(rpg, near);
        var boss = LivingBoss(rpg, "voice_echo");
        string entranceToast = Text.Value.Get("ui.toast.voice_echo_spawned");
        Assert.Equal(entranceToast, rpg.ToastMessage);
        Assert.Single(_bossEntrances);

        boss.Actor.Health!.RestoreCurrent(boss.Actor.Health.Max * 0.3f);
        Step(rpg, near);
        var firstPhase = boss.BossPhases!.Phases[0];
        Assert.NotEqual(firstPhase, boss.BossPhases.CurrentPhase);
        int entrancesBeforeDeath = _bossEntrances.Count;

        Kill(rpg);
        FinishDeath(rpg);
        Step(rpg, rpg.RespawnPosition);

        var fresh = LivingBoss(rpg, "voice_echo");
        Assert.NotSame(boss, fresh);
        Assert.Equal(fresh.Actor.Health!.Max, fresh.Actor.Health.Current);
        Assert.Equal(firstPhase, fresh.BossPhases!.CurrentPhase);
        // Spawned anew at its marker (one step of patrol at most since).
        Assert.True(Vector2.Distance(Marker("m4_obj3"), new Vector2(fresh.Actor.Position.X, fresh.Actor.Position.Z)) < 1f);
        // R2-C item 4: the entrance (phase burst and toast) belongs to the first time the boss appears.
        Assert.Equal(entrancesBeforeDeath, _bossEntrances.Count);
        Assert.NotEqual(entranceToast, rpg.ToastMessage);
    }

    [Fact]
    public void MarkerEncounter_RegroupsAtFullHealthWhenThePlayerReturns_KeepingCountedKills()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m5_igapo", "m5_obj2");
        var at = Ground(Marker("m5_obj2"));
        KeepPlayerAlive(rpg);

        var first = SpawnedBy(rpg, () => Step(rpg, at));
        int required = Data.Value.Missions["m5_igapo"].Objectives.Single(o => o.Id == "m5_obj2").RequiredCount;
        Assert.Equal(required, first.Count);

        KillEnemy(rpg, first[0]);
        first[1].Actor.Health!.RestoreCurrent(1f);
        Assert.Equal(1, rpg.Missions.GetObjectiveProgress("m5_igapo", "m5_obj2")!.CurrentCount);

        Kill(rpg);
        FinishDeath(rpg);
        Assert.All(first.Skip(1), unit => Assert.DoesNotContain(unit, rpg.Enemies));

        var regrouped = SpawnedBy(rpg, () => Step(rpg, at));

        Assert.Equal(required - 1, regrouped.Count);
        Assert.All(regrouped, unit => Assert.Equal(unit.Actor.Health!.Max, unit.Actor.Health.Current));
        Assert.Equal(1, rpg.Missions.GetObjectiveProgress("m5_igapo", "m5_obj2")!.CurrentCount);
    }

    [Fact]
    public void Escort_CollectorAppearsOnceTheFearTraceIsInvestigated()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj_clue");
        KeepPlayerAlive(rpg);
        var body = Ground(Layout.Value.Clues.Single(c => c.DialogueId == "clue_m3_amulet").Position);

        Step(rpg, body);
        Assert.Null(rpg.ActiveEscort);

        Assert.True(rpg.TryInteractWith(rpg.Interactables.Single(i => i.Id == "clue_m3_amulet").Key));
        while (rpg.Dialogue.Advance(_events))
        {
        }
        rpg.ActiveModal = RpgModalKind.None;
        Step(rpg, body);

        Assert.Equal("m3_obj3", rpg.Missions.GetCurrentObjective("m3_thorns")?.Id);
        var escort = Assert.IsType<EscortUnit>(rpg.ActiveEscort);
        Assert.Equal(Marker("m3_obj3"), new Vector2(escort.Actor.Position.X, escort.Actor.Position.Z));
    }

    [Fact]
    public void FearTrace_StaysHighlightedUntilItCountsForItsObjective()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj2");
        Assert.True(rpg.IsClueHighlighted("clue_m3_amulet"));

        // Read before its turn: nothing left to point at for now...
        PlayToTheEnd(rpg, "clue_m3_amulet");
        Assert.False(rpg.IsClueHighlighted("clue_m3_amulet"));

        // ...but it lights up again when the objective asks for it, and goes out once that is done.
        EnterObjective(rpg, "m3_thorns", "m3_obj_clue");
        Assert.True(rpg.IsClueHighlighted("clue_m3_amulet"));
        PlayToTheEnd(rpg, "clue_m3_amulet");
        Assert.False(rpg.IsClueHighlighted("clue_m3_amulet"));
    }

    [Fact]
    public void Escort_LostCollectorFailsTheMissionWithoutMovingThePlayer()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj3");
        KeepPlayerAlive(rpg);
        var at = Ground(Marker("m3_obj3"));
        Step(rpg, at);
        var escort = rpg.ActiveEscort!;

        Strike(rpg, escort.Actor);

        Vector3? teleport = null;
        for (float t = 0f; t < 5f && rpg.ActiveEscort is not null; t += StepSeconds)
        {
            rpg.Update(StepSeconds, at, 0f, out var target);
            teleport ??= target;
        }

        Assert.Null(teleport);
        Assert.Null(rpg.ActiveEscort);
        Assert.True(rpg.Missions.IsFailed("m3_thorns"));
        Assert.Equal("m3_obj1", rpg.Missions.GetCurrentObjective("m3_thorns")?.Id);

        // The mark survives the save, and ends once the giver is heard again.
        var loaded = CreateSession(rpg.BuildSnapshot());
        Assert.True(loaded.Missions.IsFailed("m3_thorns"));
        PlayToTheEnd(loaded, "dlg_m3_intro");
        Assert.False(loaded.Missions.IsFailed("m3_thorns"));
        Assert.Equal("m3_obj2", loaded.Missions.GetCurrentObjective("m3_thorns")?.Id);
    }

    [Fact]
    public void Cover_HidesThePlayerAsTheSporeCloudDoes_UntilTheyActOrLeave()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj2");
        KeepPlayerAlive(rpg);
        var bush = Layout.Value.Cover.First(c => c.Name == "m3_cover_bush_1").Bounds;
        var inside = Ground(new Vector2(bush.X + bush.Width / 2f, bush.Z + bush.Depth / 2f));
        var outside = Ground(new Vector2(bush.MaxX + 3f, bush.MaxZ + 3f));
        var vanished = new List<PlayerConcealed>();
        using var subscription = _events.Subscribe<PlayerConcealed>(vanished.Add);

        Step(rpg, outside);
        Assert.False(rpg.PlayerIsInvisible);
        Step(rpg, inside);
        Step(rpg, inside);
        Assert.True(rpg.IsConcealedByCover);
        Assert.True(rpg.PlayerIsInvisible);
        Assert.Single(vanished);

        _events.Publish(new BasicAttackStarted(rpg.PlayerActor.Id, inside, Vector3.UnitZ, WindupSeconds: 0.15f));
        Assert.False(rpg.PlayerIsInvisible);
        StepFor(rpg, inside, Data.Value.GetConstant(BalanceKeys.CoverRevealAfterActionSeconds) + StepSeconds * 2f);
        Assert.True(rpg.PlayerIsInvisible);
        Assert.Equal(2, vanished.Count);

        Step(rpg, outside);
        Assert.False(rpg.PlayerIsInvisible);
    }

    // ── Bosses always available (V102) ──

    [Fact]
    public void EveryBoss_StandsInItsArenaFromTheStart_AndNeverTwiceDuringItsMission()
    {
        var rpg = CreateSession();
        KeepPlayerAlive(rpg);
        var at = rpg.PlayerActor.Position;
        Step(rpg, at);

        LivingBoss(rpg, "voice_echo");
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "master_kaue");
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "void_anhanga");

        EnterObjective(rpg, "m4_quarry", "m4_obj3");
        Step(rpg, at);
        Step(rpg, at);
        Assert.Single(rpg.Enemies, e => e.Definition.Id == "voice_echo" && e.Actor.Health is { IsAlive: true });

        EnterObjective(rpg, "m8_dead_lights", "m8_obj1");
        Step(rpg, at);
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "master_kaue");
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "void_anhanga");

        // O-1: master_kaue and void_anhanga stay permanently suppressed outside M8's scripted objectives.
        rpg.Missions.RestoreState(
            Data.Value.Missions.Values.Select(m => (m.Id, MissionStatus.Completed)),
            Array.Empty<(string, int)>());
        Step(rpg, at);
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "master_kaue");
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "void_anhanga");
    }

    [Fact]
    public void BossRematch_GivesNoXpOrAmber_KeepsTheBody_AndTheBossReturnsAfterAMinute()
    {
        var rpg = CreateSession();
        KeepPlayerAlive(rpg);
        var at = rpg.PlayerActor.Position;
        Step(rpg, at);
        var boss = LivingBoss(rpg, "voice_echo");
        int xp = rpg.Progression.Xp, level = rpg.Progression.Level, amber = rpg.Wallet.Amber;

        KillBoss(rpg, boss);
        Step(rpg, at);

        Assert.Equal((xp, level, amber), (rpg.Progression.Xp, rpg.Progression.Level, rpg.Wallet.Amber));
        StepFor(rpg, at, Data.Value.GetConstant(BalanceKeys.BossRespawnSeconds) - 1f);
        Assert.Contains(rpg.Enemies, e => e.Actor.Id == boss.Actor.Id); // the body lies there
        Assert.True(rpg.IsBossBody(boss.Actor.Id));
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "voice_echo" && e.Actor.Health is { IsAlive: true });

        StepFor(rpg, at, 2f);
        var back = LivingBoss(rpg, "voice_echo");
        Assert.NotEqual(boss.Actor.Id, back.Actor.Id);
        // The body leaves with the return, unless it still holds loot.
        Assert.Equal(rpg.HasBossLoot(boss.Actor.Id), rpg.Enemies.Any(e => e.Actor.Id == boss.Actor.Id));
    }

    [Fact]
    public void BossLoot_StaysUntilTakenAndThenTheMarkGoes()
    {
        var rpg = CreateSession();
        KeepPlayerAlive(rpg);
        var at = rpg.PlayerActor.Position;
        Step(rpg, at);

        // The drop is a chance: keep fighting rematches until one leaves something.
        EnemyUnit boss = null!;
        for (int i = 0; i < 40; i++)
        {
            boss = LivingBoss(rpg, "voice_echo");
            KillBoss(rpg, boss);
            if (rpg.HasBossLoot(boss.Actor.Id))
                break;
            StepFor(rpg, at, Data.Value.GetConstant(BalanceKeys.BossRespawnSeconds) + 1f);
        }
        Assert.True(rpg.HasBossLoot(boss.Actor.Id));

        var mark = rpg.Interactables.Single(i => i.Kind == RpgSessionController.LootInteractableKind);
        rpg.PlayerActor.Position = mark.Position;
        Assert.True(rpg.TryInteractWith(mark.Key));
        Assert.Equal(RpgModalKind.Loot, rpg.ActiveModal);
        Assert.NotEmpty(rpg.OpenLoot);

        rpg.TakeAllLoot();

        Assert.False(rpg.HasBossLoot(boss.Actor.Id));
        Assert.Equal(RpgModalKind.None, rpg.ActiveModal);
        Assert.DoesNotContain(rpg.Interactables, i => i.Kind == RpgSessionController.LootInteractableKind);
    }

    // ── Boss scenes (boss_phase dialogues) and the epilogue lead-in ──

    private static void CloseDialogueLikeTheHud(RpgSessionController rpg, IEventBus events)
    {
        while (rpg.Dialogue.Advance(events))
        {
        }
        rpg.ActiveModal = RpgModalKind.None;
    }

    [Fact]
    public void VoiceEchoIntro_PlaysOnceWhenTheBossEnters_AndNotAgainAfterADeathOrALoad()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m4_quarry", "m4_obj3");
        var near = Ground(Marker("m4_obj3") + new Vector2(5f, 0f));
        KeepPlayerAlive(rpg);

        Step(rpg, near);
        LivingBoss(rpg, "voice_echo");
        Step(rpg, near);

        Assert.Equal(RpgModalKind.Dialogue, rpg.ActiveModal);
        Assert.Equal("dlg_m4_echo", rpg.Dialogue.ActiveDialogue?.Id);
        Assert.Equal(Text.Value.Get("ui.toast.voice_echo_spawned"), rpg.ToastMessage);
        CloseDialogueLikeTheHud(rpg, _events);
        Assert.Single(rpg.Dialogue.JournalEntries);

        // A death and respawn bring the boss back silently: no second scene, no second clue.
        Kill(rpg);
        FinishDeath(rpg);
        StepFor(rpg, rpg.RespawnPosition, 1f);
        LivingBoss(rpg, "voice_echo");
        Assert.Equal(RpgModalKind.None, rpg.ActiveModal);
        Assert.False(rpg.Dialogue.IsActive);
        Assert.Single(rpg.Dialogue.JournalEntries);

        // The clue is in the save: loading it mid-objective does not replay the scene.
        var loaded = CreateSession(rpg.BuildSnapshot());
        StepFor(loaded, near, 1f);
        LivingBoss(loaded, "voice_echo");
        Assert.Equal(RpgModalKind.None, loaded.ActiveModal);
        Assert.Single(loaded.Dialogue.JournalEntries);
    }

    [Fact]
    public void VoiceEchoIntro_IsNotPlayedForARematch()
    {
        var rpg = CreateSession();
        KeepPlayerAlive(rpg);
        var at = rpg.PlayerActor.Position;
        Step(rpg, at);

        KillBoss(rpg, LivingBoss(rpg, "voice_echo"));
        Step(rpg, at);

        Assert.Equal(RpgModalKind.None, rpg.ActiveModal);
        Assert.Empty(rpg.Dialogue.JournalEntries);
    }

    [Fact]
    public void KaueFall_PlaysBeforeTheAnhangaTakesOver_WithoutSkippingTheSuccession()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m8_dead_lights", "m8_obj2");
        var near = Ground(Marker("m8_obj2") + new Vector2(5f, 0f));
        KeepPlayerAlive(rpg);
        Step(rpg, near);
        var kaue = LivingBoss(rpg, "master_kaue");

        KillBoss(rpg, kaue);
        Step(rpg, near);

        // The fall plays first, and the objective already moved on: the Anhanga waits for the scene to end.
        Assert.Equal("m8_obj3", rpg.Missions.GetCurrentObjective("m8_dead_lights")?.Id);
        Assert.Equal(RpgModalKind.Dialogue, rpg.ActiveModal);
        Assert.Equal("dlg_m8_fall", rpg.Dialogue.ActiveDialogue?.Id);
        StepFor(rpg, near, 1f);
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "void_anhanga" && e.Actor.Health is { IsAlive: true });

        CloseDialogueLikeTheHud(rpg, _events);
        Assert.Empty(rpg.Dialogue.JournalEntries); // the fall of Kaue leaves no clue
        Step(rpg, near);
        LivingBoss(rpg, "void_anhanga");
        Assert.Equal(RpgModalKind.None, rpg.ActiveModal);
    }

    [Fact]
    public void FinalBossArenas_StaySuppressedAfterCampaignEnds_O1()
    {
        var rpg = CreateSession();
        KeepPlayerAlive(rpg);
        var at = rpg.PlayerActor.Position;
        rpg.Missions.RestoreState(
            Data.Value.Missions.Values.Select(m => (m.Id, MissionStatus.Completed)),
            Array.Empty<(string, int)>());
        StepFor(rpg, at, 2f);

        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "master_kaue" && e.Actor.Health is { IsAlive: true });
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "void_anhanga" && e.Actor.Health is { IsAlive: true });
    }

    [Fact]
    public void WinningTheFinalMission_OpensTheEpilogueOnce_WithoutRespawningKaue()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m8_dead_lights", "m8_obj2");
        var near = Ground(Marker("m8_obj2") + new Vector2(5f, 0f));
        KeepPlayerAlive(rpg);
        Step(rpg, near);

        // Defeat Phase 1 (Kaue), close his fall dialogue, and fight Phase 2 long enough for boss_respawn_s to elapse.
        KillBoss(rpg, LivingBoss(rpg, "master_kaue"));
        Step(rpg, near);
        CloseDialogueLikeTheHud(rpg, _events);
        Step(rpg, near);
        var anhanga = LivingBoss(rpg, "void_anhanga");
        float respawn = Data.Value.GetConstant(BalanceKeys.BossRespawnSeconds);
        StepFor(rpg, near, respawn + 1f);
        Assert.False(rpg.TickEpilogueDue(100f)); // nothing is due while the fight is on

        KillBoss(rpg, anhanga);
        Step(rpg, near);

        Assert.Equal(MissionStatus.Completed, rpg.Missions.GetStatus("m8_dead_lights"));
        // Final boss guaranteed relic drop lands in the Bornal.
        Assert.Contains(rpg.Bag.Slots, s => s?.ItemId == "dead_lights_core");
        float delay = Data.Value.GetConstant(BalanceKeys.EpilogueDelaySeconds);

        // Regression: master_kaue must NOT respawn during the epilogue lead-in or after the epilogue ends.
        StepFor(rpg, near, delay);
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "master_kaue" && e.Actor.Health is { IsAlive: true });
        Assert.DoesNotContain(rpg.Enemies, e => e.Definition.Id == "void_anhanga" && e.Actor.Health is { IsAlive: true });

        Assert.False(rpg.TickEpilogueDue(delay * 0.5f));
        Assert.True(rpg.TickEpilogueDue(delay));
        Assert.False(rpg.TickEpilogueDue(100f));
    }

    [Fact]
    public void LoadingAFinishedCampaign_DoesNotOpenTheEpilogue()
    {
        var done = CreateSession();
        done.Missions.RestoreState(
            Data.Value.Missions.Values.Select(m => (m.Id, MissionStatus.Completed)),
            Array.Empty<(string, int)>());

        var loaded = CreateSession(done.BuildSnapshot());
        Step(loaded, loaded.PlayerActor.Position);

        Assert.False(loaded.TickEpilogueDue(100f));
    }

    [Fact]
    public void AnEarlierMissionDoesNotOpenTheEpilogue()
    {
        var rpg = CreateSession();
        Assert.NotEqual("m4_quarry", rpg.FinalMissionId);
        EnterObjective(rpg, "m4_quarry", "m4_obj4");
        var near = Ground(Marker("m4_obj4"));
        KeepPlayerAlive(rpg);
        Step(rpg, near);
        PlayToTheEnd(rpg, "dlg_m4_outro");
        Step(rpg, near);

        Assert.Equal(MissionStatus.Completed, rpg.Missions.GetStatus("m4_quarry"));
        Assert.False(rpg.TickEpilogueDue(100f));
    }

    // ── Mission period on the local clock (V03, V55, V103) ──

    [Fact]
    public void MissionClockPeriod_IsAppliedAgainAfterARespawn()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m3_thorns", "m3_obj2");
        float dusk = TimeOfDayPeriods.FromBalance(Data.Value).HourOf("dusk");

        Assert.Equal(TimeOfDayRequest.LocalAt(dusk), rpg.ConsumePendingForcedTimeOfDay());
        Assert.Null(rpg.ConsumePendingForcedTimeOfDay());

        Kill(rpg);
        FinishDeath(rpg);

        // M3 has no time_on_complete objective: the Boca da Noite stays for the whole mission (V55).
        Assert.Equal(TimeOfDayRequest.LocalAt(dusk), rpg.ConsumePendingForcedTimeOfDay());
        Assert.Null(rpg.ConsumePendingForcedTimeOfDay());
    }

    [Fact]
    public void LocalBreu_DrivesTheEncounterRules_WithoutTouchingTheWorldHourSaved()
    {
        float gameplayHour = 10.5f;
        var rpg = CreateSession(gameplayHours: () => gameplayHour);
        Assert.False(rpg.IsBreu);

        gameplayHour = TimeOfDayPeriods.FromBalance(Data.Value).HourOf("night"); // a mission imposes the Breu
        Assert.True(rpg.IsBreu);
        Assert.Equal(10.5f, rpg.BuildSnapshot().TimeOfDayHours, 3); // the save keeps the shared world hour
    }

    [Fact]
    public void MissionClockPeriod_ReturnsAfterLoadingASave_UnlessItsReleaseObjectiveIsDone()
    {
        var periods = TimeOfDayPeriods.FromBalance(Data.Value);

        var duringM3 = CreateSession();
        EnterObjective(duringM3, "m3_thorns", "m3_obj3");
        var loadedM3 = CreateSession(duringM3.BuildSnapshot());
        Assert.Equal(TimeOfDayRequest.LocalAt(periods.HourOf("dusk")), loadedM3.ConsumePendingForcedTimeOfDay());

        // M6 after its last wave: the dawn already broke, so the loaded view simply follows the world clock.
        var afterWaves = CreateSession();
        EnterObjective(afterWaves, "m6_dark_night", "m6_obj3");
        var loadedM6 = CreateSession(afterWaves.BuildSnapshot());
        Assert.Null(loadedM6.ConsumePendingForcedTimeOfDay());
        Kill(loadedM6);
        FinishDeath(loadedM6);
        Assert.Null(loadedM6.ConsumePendingForcedTimeOfDay());
    }

    // ── NPC guidance from data (R4-08) and after a step done out of order (R2-C) ──

    [Fact]
    public void ChoosingThePath_PlaysKauesPostTotemGuidance()
    {
        var rpg = CreateSession(choosePath: false);
        PlayToTheEnd(rpg, "dlg_m1_intro");
        Assert.Equal("m1_obj2", rpg.Missions.GetCurrentObjective("m1_clearing")?.Id);

        Assert.True(rpg.TrySelectClass(PathId));

        Assert.Equal(RpgModalKind.Dialogue, rpg.ActiveModal);
        Assert.Equal("dlg_remind_m1_obj3", rpg.Dialogue.ActiveDialogue?.Id);
    }

    [Fact]
    public void ChoosingThePathBeforeTheTalk_StillPlaysTheGuidanceOnceTheTalkCompletesTheStep()
    {
        var rpg = CreateSession(choosePath: false);
        Assert.True(rpg.TrySelectClass(PathId));
        Assert.Equal(RpgModalKind.None, rpg.ActiveModal);
        Assert.Equal("m1_obj1", rpg.Missions.GetCurrentObjective("m1_clearing")?.Id);

        PlayToTheEnd(rpg, "dlg_m1_intro");
        Assert.Equal("m1_obj3", rpg.Missions.GetCurrentObjective("m1_clearing")?.Id);
        Step(rpg, rpg.PlayerActor.Position);

        Assert.Equal(RpgModalKind.Dialogue, rpg.ActiveModal);
        Assert.Equal("dlg_remind_m1_obj3", rpg.Dialogue.ActiveDialogue?.Id);
    }

    [Fact]
    public void AskingTheGiverAgain_PlaysTheReminderOfTheCurrentStepFromData()
    {
        var rpg = CreateSession(choosePath: false);
        PlayToTheEnd(rpg, "dlg_m1_intro");
        var kaue = Layout.Value.Npcs.First(n => n.NpcId == "master_kaue");
        rpg.PlayerActor.Position = Ground(kaue.Position + new Vector2(0.5f, 0f));

        Assert.True(rpg.TryInteractWith(rpg.Interactables.First(i => i.Kind == "npc" && i.Id == "master_kaue").Key));

        Assert.Equal(rpg.Missions.Guidance.ReminderOf("m1_obj2"), rpg.Dialogue.ActiveDialogue?.Id);
        Assert.Equal("dlg_remind_m1_obj2", rpg.Dialogue.ActiveDialogue?.Id);
    }

    [Fact]
    public void EveryMidMissionReminder_IsLinkedFromTheObjectiveItGuides()
    {
        var data = Data.Value;
        var guidance = new ObjectiveGuidance(data);
        var objectives = data.Missions.Values.SelectMany(m => m.Objectives).ToList();

        var linked = objectives.Select(o => guidance.ReminderOf(o.Id)).OfType<string>().Order(StringComparer.Ordinal);
        var reminders = data.Dialogues.Values
            .Where(d => d.TriggerType == "npc_ambient" && d.MissionId is not null)
            .Select(d => d.Id)
            .Order(StringComparer.Ordinal);
        Assert.Equal(reminders, linked); // each reminder guides exactly one objective, none is orphaned

        // GDD_ROTEIRO_MISSOES M1: only Kauê's post-Totem instructions play by themselves.
        Assert.Equal(["m1_obj3"], objectives.Where(o => guidance.PlaysOnStart(o.Id)).Select(o => o.Id));
    }

    // ── Puzzle and defense decided in Core (R4-08 remainder) ──

    [Fact]
    public void SealStones_CountOnceEach_FromBesideThem_AndSurviveAReload()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m4_quarry", "m4_obj2");
        Step(rpg, rpg.PlayerActor.Position);
        var stones = rpg.Interactables.Where(i => i.Kind == "seal_stone").ToList();
        var progress = rpg.Missions.GetObjectiveProgress("m4_quarry", "m4_obj2")!;
        Assert.Equal(progress.RequiredCount, stones.Count);
        Assert.All(stones, s => Assert.Equal(rpg.Missions.Goals.PuzzleAlignRadiusMeters, s.RadiusMeters));

        rpg.PlayerActor.Position = stones[0].Position + new Vector3(rpg.Missions.Goals.PuzzleAlignRadiusMeters + 1f, 0f, 0f);
        Assert.False(rpg.TryInteractWith(stones[0].Key));
        Align(rpg, stones[0]);
        Assert.Equal(1, progress.CurrentCount);
        Assert.False(rpg.TryInteractWith(stones[0].Key)); // turned: no longer offered

        var loaded = CreateSession(rpg.BuildSnapshot());
        Assert.Equal(1, loaded.Missions.GetObjectiveProgress("m4_quarry", "m4_obj2")!.CurrentCount);
        Step(loaded, loaded.PlayerActor.Position);
        var left = loaded.Interactables.Where(i => i.Kind == "seal_stone").ToList();
        Assert.Equal(progress.RequiredCount - 1, left.Count);
        Assert.DoesNotContain(left, s => s.Id == stones[0].Id);
        foreach (var stone in left)
            Align(loaded, stone);

        Assert.Equal("m4_obj3", loaded.Missions.GetCurrentObjective("m4_quarry")?.Id);
    }

    [Fact]
    public void DefenseWaves_AreRaisedAtTheFire_AndEachBeatenWaveCountsOnce()
    {
        var rpg = CreateSession();
        EnterObjective(rpg, "m6_dark_night", "m6_obj2");
        KeepPlayerAlive(rpg);
        var fire = Marker("m6_obj2");
        float activation = rpg.Missions.Goals.EncounterActivationRadiusMeters;

        Assert.Empty(SpawnedBy(rpg, () => Step(rpg, Ground(fire + new Vector2(activation + 2f, 0f)))));
        var wave = SpawnedBy(rpg, () => Step(rpg, Ground(fire)));
        var binding = Assert.IsType<DefenseWorldBinding>(
            new MissionWorldBindings(Data.Value, Layout.Value, _ => true).Get("m6_obj2"));
        Assert.Equal(binding.Enemies.Select(e => e.Id), wave.Select(u => u.Definition.Id));
        // Q-17: the Eco-Faminto arrives without a target (its Isca de voz can play from the dark); the rest are provoked.
        Assert.Equal(["hungry_echo"], binding.UnprovokedEnemyIds);
        Assert.All(wave, unit => Assert.Equal(!binding.UnprovokedEnemyIds.Contains(unit.Definition.Id),
            unit.Brain.Context.IsProvoked));

        foreach (var unit in wave)
            KillEnemy(rpg, unit);
        Step(rpg, Ground(fire));

        var progress = rpg.Missions.GetObjectiveProgress("m6_dark_night", "m6_obj2")!;
        Assert.Equal(1, progress.CurrentCount);
        Assert.Equal(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            Text.Value.Get("ui.toast.defense_wave_complete"), 1, progress.RequiredCount), rpg.ToastMessage);

        // The next wave rises at the fire; the beaten one is not counted again meanwhile.
        Assert.Equal(binding.Enemies.Count, SpawnedBy(rpg, () => Step(rpg, Ground(fire))).Count);
        Step(rpg, Ground(fire));
        Assert.Equal(1, progress.CurrentCount);
    }

    // ── Helpers ──

    private static void Align(RpgSessionController rpg, WorldInteractable stone)
    {
        rpg.PlayerActor.Position = stone.Position + new Vector3(0.6f, 0f, 0f);
        Assert.True(rpg.TryInteractWith(stone.Key));
    }

    private RpgSessionController CreateSession(
        SessionSnapshot? loaded = null, bool choosePath = true, Func<float>? gameplayHours = null)
    {
        var layout = Layout.Value;
        var start = layout.Campfires[0].Position + new Vector2(5f, 5f);
        var rpg = new RpgSessionController(
            Data.Value,
            _events,
            Text.Value,
            new FlatTerrain(),
            layout,
            new SpatialHashGrid(),
            saves: null,
            Ground(start),
            gameVersion: "0.1.0",
            loadedSnapshot: loaded,
            getTimeOfDayHours: () => 10.5f,
            getGameplayHours: gameplayHours,
            automaticSaves: false);
        if (choosePath && loaded is null)
            Assert.True(rpg.TrySelectClass(PathId, suppressToastAndAudio: true));
        return rpg;
    }

    /// <summary>Every earlier mission completed and <paramref name="missionId"/> active with <paramref name="objectiveId"/> current.</summary>
    private static void EnterObjective(RpgSessionController rpg, string missionId, string objectiveId)
    {
        var data = Data.Value;
        var mission = data.Missions[missionId];
        var current = mission.Objectives.Single(o => o.Id == objectiveId);
        rpg.Missions.RestoreState(
            data.Missions.Values
                .Where(m => m.SequenceOrder <= mission.SequenceOrder)
                .Select(m => (m.Id, m.Id == missionId ? MissionStatus.Active : MissionStatus.Completed)),
            mission.Objectives.Where(o => o.StepOrder < current.StepOrder).Select(o => (o.Id, o.RequiredCount)));
        Assert.Equal(objectiveId, rpg.Missions.GetCurrentObjective(missionId)?.Id);
    }

    private void PlayToTheEnd(RpgSessionController rpg, string dialogueId)
    {
        // As the HUD does: the dialogue modal advances line by line, then closes.
        Assert.True(rpg.Dialogue.TryStart(dialogueId, Data.Value));
        rpg.ActiveModal = RpgModalKind.Dialogue;
        while (rpg.Dialogue.Advance(_events))
        {
        }
        rpg.ActiveModal = RpgModalKind.None;
    }

    private static Vector2 Marker(string objectiveId) =>
        Layout.Value.ObjectiveMarkers.Single(m => m.ObjectiveId == objectiveId).Position;

    private static EnemyUnit LivingBoss(RpgSessionController rpg, string bossId) =>
        rpg.Enemies.Single(e => e.Definition.Id == bossId && e.Actor.Health is { IsAlive: true });

    private static List<EnemyUnit> HuntersOf(RpgSessionController rpg, EscortUnit escort) =>
        rpg.Enemies.Where(e => e.Actor.Health is { IsAlive: true } && e.Brain.Context.Target == escort.Actor).ToList();

    private static List<EnemyUnit> SpawnedBy(RpgSessionController rpg, Action step)
    {
        var before = rpg.Enemies.Select(e => e.Actor.Id).ToHashSet();
        step();
        // The arena bosses that are always there (V102) are not part of what a mission raises.
        return rpg.Enemies.Where(e => !before.Contains(e.Actor.Id) && rpg.BossArenas.All(a => a.Living != e.Actor.Id)).ToList();
    }

    /// <summary>A boss takes one blow per phase: its health gate holds until the next form has appeared (V62).</summary>
    private static void KillBoss(RpgSessionController rpg, EnemyUnit boss)
    {
        // Fought from close by, as in play: a distant arena boss sleeps and its phases do not advance.
        Step(rpg, boss.Actor.Position);
        for (int i = 0; i < 12 && boss.Actor.Health is { IsAlive: true }; i++)
        {
            var foe = rpg.Actors.Register(new Actor("test_foe", Faction.Player, boss.Actor.Position));
            rpg.Combat.Resolve(new DamageRequest(foe.Id, boss.Actor.Id, null, 1_000_000f, boss.Actor.Position, Vector3.Zero),
                simulatedSeconds: 1e9, rpg.Difficulty);
            rpg.Actors.Remove(foe.Id);
            if (boss.Actor.Health is { IsAlive: true })
                Step(rpg, boss.Actor.Position);
        }
        Assert.False(boss.Actor.Health!.IsAlive);
    }

    private static void Step(RpgSessionController rpg, Vector3 playerPosition) =>
        rpg.Update(StepSeconds, playerPosition, 0f, out _);

    private static void StepFor(RpgSessionController rpg, Vector3 playerPosition, float seconds)
    {
        for (float t = 0f; t < seconds; t += StepSeconds)
            Step(rpg, playerPosition);
    }

    /// <summary>Enemies near the mission markers cannot end the test early; <see cref="Kill"/> still can.</summary>
    private static void KeepPlayerAlive(RpgSessionController rpg) => rpg.NotifyDodgeStarted(10_000f);

    [Fact]
    public void Shop_StartsTupiaraM6MissionDialogueBeforeOpeningTheStore()
    {
        var rpg = CreateSession();
        var data = Data.Value;
        rpg.Missions.RestoreState(
            data.Missions.Values
                .Where(m => m.SequenceOrder <= 5)
                .Select(m => (m.Id, MissionStatus.Completed)),
            Array.Empty<(string, int)>());
        Assert.Equal(MissionStatus.Available, rpg.Missions.GetStatus("m6_dark_night"));

        var shop = rpg.Interactables.Single(i => i.Kind == "shop" && i.Id == "shop_season_igapo");
        Step(rpg, shop.Position);

        Assert.True(rpg.TryInteractWith(shop.Key));
        Assert.Equal(RpgModalKind.Dialogue, rpg.ActiveModal);
        Assert.Equal(MissionStatus.Active, rpg.Missions.GetStatus("m6_dark_night"));
        Assert.Equal("dlg_m6_intro", rpg.Dialogue.ActiveDialogue?.Id);

        while (rpg.Dialogue.Advance(_events))
        {
        }
        rpg.ActiveModal = RpgModalKind.None;
        Assert.Equal("m6_obj2", rpg.Missions.GetCurrentObjective("m6_dark_night")?.Id);

        Assert.True(rpg.TryInteractWith(shop.Key));
        Assert.Equal(RpgModalKind.Shop, rpg.ActiveModal);
    }

    [Fact]
    public void M8_KaueConfrontation_ResolvesSpeakerNpcAndSpriteAssets()
    {
        var rpg = CreateSession();
        var data = Data.Value;

        Assert.Equal("master_kaue", rpg.ResolveMarkerDialogueNpcId("m8_obj1"));

        var npc = data.Npcs["master_kaue"];
        Assert.Equal("char_master_kaue", npc.SpriteAssetId);
        var boss = data.Enemies["master_kaue"];
        Assert.Equal("boss_master_kaue_phase1", boss.SpriteAssetId);

        string contentRoot = Path.Combine(AppContext.BaseDirectory, "Content");
        var catalog = new AmazoniaSombria.Client.Assets.AssetCatalog(
            Path.Combine(contentRoot, "Data", "GDD_ASSETS.json"),
            contentRoot);
        Assert.True(File.Exists(catalog.ResolveSpriteSheet(npc.SpriteAssetId!, npc.Id)));
        Assert.True(File.Exists(catalog.ResolveSpriteSheet(boss.SpriteAssetId!, boss.Id)));
    }

    [Fact]
    public void TargetFrame_ResolvesActiveDialogueShopAndNearbyNpc()
    {
        var rpg = CreateSession(choosePath: false);

        // 1. Standing next to master_kaue -> nearby interactable NPC resolves him.
        var kaue = rpg.Interactables.First(i => i.Kind == "npc" && i.Id == "master_kaue");
        Step(rpg, kaue.Position);
        Assert.Equal("master_kaue", rpg.GetNearbyInteractableNpc()?.Id);

        // 2. Interacting starts dialogue -> returns the speaking NPC with its line's portrait mood.
        Assert.True(rpg.TryInteractWith(kaue.Key));
        Assert.Equal(RpgModalKind.Dialogue, rpg.ActiveModal);
        var activeDlg = rpg.GetActiveInteractingNpc();
        Assert.NotNull(activeDlg);
        Assert.Equal("master_kaue", activeDlg.Value.Npc.Id);
        Assert.Equal(rpg.Dialogue.CurrentLine?.PortraitMood, activeDlg.Value.PortraitMood);

        while (rpg.Dialogue.Advance(_events))
        {
        }
        rpg.ActiveModal = RpgModalKind.None;

        // 3. Open shop in Igapó -> active interacting NPC resolves the shopkeeper.
        var shop = rpg.Interactables.Single(i => i.Kind == "shop" && i.Id == "shop_season_igapo");
        Step(rpg, shop.Position);
        Assert.True(rpg.TryInteractWith(shop.Key));
        Assert.Equal(RpgModalKind.Shop, rpg.ActiveModal);
        var activeShop = rpg.GetActiveInteractingNpc();
        Assert.NotNull(activeShop);
        Assert.Equal("merchant_tupiara", activeShop.Value.Npc.Id);
    }

    private static void FinishDeath(RpgSessionController rpg)
    {
        Assert.True(rpg.IsPlayerDying || rpg.PlayerActor.Health is { IsAlive: false });
        rpg.Update(Data.Value.GetConstant(BalanceKeys.PlayerDeathSequenceSeconds) + StepSeconds, rpg.PlayerActor.Position, 0f, out _);
        Assert.False(rpg.IsPlayerDying);
    }

    private static void Kill(RpgSessionController rpg) => Strike(rpg, rpg.PlayerActor);

    private static void KillEnemy(RpgSessionController rpg, EnemyUnit unit)
    {
        Strike(rpg, unit.Actor);
        Assert.False(unit.Actor.Health!.IsAlive);
    }

    private static void Strike(RpgSessionController rpg, Actor target)
    {
        var foe = rpg.Actors.Register(new Actor("test_foe", target.Faction == Faction.Player ? Faction.Hostile : Faction.Player, target.Position));
        // Far past any granted i-frames (KeepPlayerAlive), so the blow always lands.
        var result = rpg.Combat.Resolve(
            new DamageRequest(foe.Id, target.Id, null, 1_000_000f, target.Position, Vector3.Zero),
            simulatedSeconds: 1e9,
            rpg.Difficulty);
        rpg.Actors.Remove(foe.Id);
        Assert.True(result.Applied);
        Assert.False(target.Health!.IsAlive);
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
