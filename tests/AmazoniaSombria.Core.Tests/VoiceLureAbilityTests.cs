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
/// The Eco-Faminto's <c>voice_lure</c> ("Isca de voz", V70): in the Breu, an enemy that has found no one throws its voice
/// toward a player within hearing, every interval; a player who comes to the voice is noticed at once and takes one
/// stronger ambush strike, only inside the ambush window.
/// </summary>
public sealed class VoiceLureAbilityTests
{
    private const float Step = 0.125f; // exact in binary, so accumulated time lands on the interval exactly
    private const float Interval = 9f;
    private const float Duration = 3f;
    private const float Offset = 4f;
    private const float Hearing = 18f;
    private const float Trigger = 3f;
    private const float Window = 2f;
    private const float Mult = 1.5f;

    private const string LureEntry =
        """{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}""";

    private static DifficultyPresetDefinition Normal => TestGameDataFactory.StandardDifficulty;

    private static EnemyDefinition Echo(string abilitiesJson = "[" + LureEntry + "]") =>
        new("echo", "Eco", "night_stalker", 5, false, true, 140f, 24f, 4.8f, 13f, 1, 1, 1,
            "{\"abilities\":" + abilitiesJson + "}", null);

    private static NpcAbilityCatalog Catalog(EnemyDefinition enemy, ContentValidationMode mode = ContentValidationMode.Strict) =>
        NpcAbilityCatalog.Build(new GameDataSet([], [], [], [], [], [], [], enemies: [enemy]), NpcAbilityRegistry.CreateDefault(), mode);

    /// <summary>An Eco at the origin, a player straight ahead on +Z, the bus recording what the ability publishes.</summary>
    private sealed class Rig
    {
        public Rig(float playerDistance, INpcAbilityWorld? world = null)
        {
            Enemy = Echo();
            Events.Subscribe<VoiceLureStarted>(Started.Add);
            Events.Subscribe<VoiceLureEnded>(Ended.Add);
            Events.Subscribe<AmbushStruck>(Ambushes.Add);
            Director = new NpcAbilityDirector(Catalog(Enemy), Events, world);
            Player = Actors.Register(new Actor("player", Faction.Player, new Vector3(0f, 0f, playerDistance))
            {
                Health = new HealthComponent(500f),
                Attributes = new AttributesComponent(0, 0, 0, 0),
            });
            Self = Actors.Register(new Actor("echo", Faction.Hostile, Vector3.Zero)
            {
                EnemyDef = Enemy,
                Health = new HealthComponent(140f),
            });
        }

        public EventBus Events { get; } = new();
        public ActorRegistry Actors { get; } = new();
        public List<VoiceLureStarted> Started { get; } = [];
        public List<VoiceLureEnded> Ended { get; } = [];
        public List<AmbushStruck> Ambushes { get; } = [];
        public EnemyDefinition Enemy { get; }
        public NpcAbilityDirector Director { get; }
        public Actor Self { get; }
        public Actor Player { get; }

        /// <summary>Fixed steps the way the session runs them: statuses, then abilities. Returns every signal raised.</summary>
        public NpcAbilitySignals Run(
            float seconds,
            EnemyStateId state = EnemyStateId.Patrol,
            bool targetKnown = false,
            bool breu = true,
            bool preyPerceivable = true)
        {
            var signals = NpcAbilitySignals.None;
            int steps = (int)MathF.Round(seconds / Step);
            for (int i = 0; i < steps; i++)
            {
                Self.StatusEffects.Tick(Step, Self.Health, Self.Sap);
                var situation = new NpcAbilitySituation(state, targetKnown, breu, preyPerceivable ? Player : null);
                signals |= Director.Tick(Self, Enemy, in situation, Step);
            }
            return signals;
        }

        /// <summary>Runs until the first lure starts (just after <see cref="Interval"/> of unaware time).</summary>
        public void RunUntilLure()
        {
            Run(Interval - Step);
            Assert.Empty(Started);
            Run(Step);
            Assert.Single(Started);
        }
    }

    // ------------------------------------------------------------------ data

    [Fact]
    public void Catalog_ParsesTheLureEntry()
    {
        var ability = Assert.Single(Catalog(Echo()).For("echo"));
        Assert.Equal(VoiceLureAbility.AbilityId, ability.AbilityId);
        var p = Assert.IsType<VoiceLureParameters>(ability.Parameters);
        Assert.Equal(new VoiceLureParameters(Interval, Duration, Offset, Hearing, Trigger, Window, Mult), p);
    }

    [Theory]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":9.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":7.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":0.8}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":-1.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":0.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":0.0,"ambush_damage_mult":1.5}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":"9","lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}]""")]
    [InlineData("""[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5,"voice":"yara"}]""")]
    public void Catalog_FailsFastOnABrokenLure(string abilitiesJson)
    {
        Assert.Throws<ContentValidationException>(() => Catalog(Echo(abilitiesJson)));

        // Release keeps the Eco: it simply never lures, and it is reported.
        var lenient = Catalog(Echo(abilitiesJson), ContentValidationMode.Lenient);
        Assert.Empty(lenient.For("echo"));
        Assert.Equal("echo", Assert.Single(lenient.DisabledEnemyIds));
    }

    // ------------------------------------------------------------------ cadence

    [Fact]
    public void Lure_SoundsEveryIntervalTowardThePlayer_ForItsDuration()
    {
        var rig = new Rig(playerDistance: 12f);
        rig.RunUntilLure();

        var lure = rig.Started[0];
        Assert.Equal(rig.Self.Id, lure.Actor);
        Assert.Equal(new Vector3(0f, 0f, Offset), lure.Position);
        Assert.Equal(new Vector3(0f, 0f, Offset), lure.Offset);
        Assert.Equal(Duration, lure.DurationSeconds);

        // The voice lasts its duration, then stops on its own.
        rig.Run(Duration - Step);
        Assert.Empty(rig.Ended);
        rig.Run(Step);
        Assert.Equal(VoiceLureEnd.Expired, Assert.Single(rig.Ended).Reason);

        // The next voice comes one interval after the previous one began.
        rig.Run(Interval - Duration - Step);
        Assert.Single(rig.Started);
        rig.Run(Step);
        Assert.Equal(2, rig.Started.Count);
        Assert.Empty(rig.Ambushes);
    }

    [Fact]
    public void Lure_OnlyWhenUnawareInTheBreu_AndThePlayerWithinHearing()
    {
        // Engaged, aware of a target, walking home, by day, or with nobody to perceive: never a voice.
        var engaged = new Rig(12f);
        engaged.Run(4f * Interval, EnemyStateId.Chase, targetKnown: true);
        engaged.Run(4f * Interval, EnemyStateId.Patrol, targetKnown: true);
        engaged.Run(4f * Interval, EnemyStateId.Return);
        engaged.Run(4f * Interval, breu: false);
        engaged.Run(4f * Interval, preyPerceivable: false);
        Assert.Empty(engaged.Started);

        // Out of hearing: a due lure waits, and sounds as soon as the player comes within hearing.
        var far = new Rig(Hearing + 0.5f);
        far.Run(3f * Interval);
        Assert.Empty(far.Started);
        far.Player.Position = new Vector3(0f, 0f, Hearing - 0.5f);
        far.Run(Step);
        Assert.Single(far.Started);

        // An idle Eco lures too; an alerted one has already chased someone (V70: only an Eco that has not found the
        // player lures).
        var idle = new Rig(12f);
        idle.Run(Interval, EnemyStateId.Idle);
        Assert.Single(idle.Started);
        var alerted = new Rig(12f);
        alerted.Run(4f * Interval, EnemyStateId.Alert);
        Assert.Empty(alerted.Started);
    }

    [Fact]
    public void Lure_NeverStartsOnAPlayerAlreadyStandingOnTheTrap()
    {
        // At 6 m the voice (4 m out) would be 2 m from the player, inside the trigger ring: no lure, no free ambush.
        var rig = new Rig(Offset + Trigger - 1f);
        Assert.Equal(NpcAbilitySignals.None, rig.Run(3f * Interval));
        Assert.Empty(rig.Started);
        Assert.False(rig.Self.StatusEffects.Has(StatusEffectKind.Ambush));

        rig.Player.Position = new Vector3(0f, 0f, 12f);
        rig.Run(Step);
        Assert.Single(rig.Started);
    }

    [Fact]
    public void Lure_IsSilencedWhenTheEcoBecomesAware_AndItsClockPauses()
    {
        var rig = new Rig(12f);
        rig.RunUntilLure();
        rig.Run(1f);

        // The player is seen (or the Eco is hit): the voice stops, nothing is armed.
        Assert.Equal(NpcAbilitySignals.None, rig.Run(Step, EnemyStateId.Chase, targetKnown: true));
        Assert.Equal(VoiceLureEnd.Interrupted, Assert.Single(rig.Ended).Reason);
        Assert.False(rig.Self.StatusEffects.Has(StatusEffectKind.Ambush));

        // A long chase does not count toward the next voice: only unaware time in the Breu does (1 s already ran).
        rig.Run(30f, EnemyStateId.Chase, targetKnown: true);
        rig.Run(Interval - 1f - Step);
        Assert.Single(rig.Started);
        rig.Run(Step);
        Assert.Equal(2, rig.Started.Count);
    }

    [Fact]
    public void Lure_StopsWhenTheBreuEnds()
    {
        var rig = new Rig(12f);
        rig.RunUntilLure();
        rig.Run(Step, breu: false);
        Assert.Equal(VoiceLureEnd.Interrupted, Assert.Single(rig.Ended).Reason);
    }

    // ------------------------------------------------------------------ trigger and ambush

    [Fact]
    public void ComingToTheVoice_RevealsThePlayer_AndArmsOneAmbushStrike()
    {
        var rig = new Rig(12f);
        rig.RunUntilLure();

        // Just outside the ring nothing happens; inside it the Eco notices the player at once.
        rig.Player.Position = new Vector3(0f, 0f, Offset + Trigger + 0.25f);
        Assert.Equal(NpcAbilitySignals.None, rig.Run(Step));
        rig.Player.Position = new Vector3(0f, 0f, Offset + Trigger - 0.25f);
        Assert.Equal(NpcAbilitySignals.RevealsPrey, rig.Run(Step));
        Assert.Equal(VoiceLureEnd.Sprung, Assert.Single(rig.Ended).Reason);

        var ambush = Assert.Single(rig.Self.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.Ambush);
        Assert.Equal(Window, ambush.TotalDurationSeconds, precision: 3);
        Assert.Equal(Mult, ambush.Magnitude);

        // One strike spends it, hit or miss; the next is a plain strike.
        Assert.Equal(Mult, rig.Director.SpendStrikeMultiplier(rig.Self, rig.Player.Id));
        Assert.Equal(1f, rig.Director.SpendStrikeMultiplier(rig.Self, rig.Player.Id));
        var struck = Assert.Single(rig.Ambushes);
        Assert.Equal(rig.Self.Id, struck.Attacker);
        Assert.Equal(rig.Player.Id, struck.Target);
        Assert.Equal(Mult, struck.DamageMultiplier);
    }

    [Fact]
    public void AmbushStrike_OnlyInsideTheWindow()
    {
        Rig Sprung()
        {
            var rig = new Rig(12f);
            rig.RunUntilLure();
            rig.Player.Position = new Vector3(0f, 0f, Offset);
            Assert.Equal(NpcAbilitySignals.RevealsPrey, rig.Run(Step));
            return rig;
        }

        // The aware Eco chases; its first strike just before the window closes is still the ambush.
        var inTime = Sprung();
        inTime.Run(Window - Step, EnemyStateId.Chase, targetKnown: true);
        Assert.Equal(Mult, inTime.Director.SpendStrikeMultiplier(inTime.Self, inTime.Player.Id));

        // Once the window has passed, the strike is plain and no ambush is reported.
        var late = Sprung();
        late.Run(Window, EnemyStateId.Chase, targetKnown: true);
        Assert.Equal(1f, late.Director.SpendStrikeMultiplier(late.Self, late.Player.Id));
        Assert.Empty(late.Ambushes);
    }

    [Fact]
    public void AmbushStrike_DealsTheMultiplierOnce_ThroughTheCombatResolver()
    {
        var rig = new Rig(12f);
        var hits = new List<DamageApplied>();
        rig.Events.Subscribe<DamageApplied>(hits.Add);
        var combat = new CombatResolver(TestGameDataFactory.CreateNoCrit(), rig.Actors, rig.Events, new Random(1));
        void Strike() =>
            combat.Resolve(new DamageRequest(rig.Self.Id, rig.Player.Id, null,
                rig.Enemy.AttackDamage * rig.Director.SpendStrikeMultiplier(rig.Self, rig.Player.Id),
                rig.Player.Position, Vector3.Zero), 0.0, Normal);

        Strike();
        rig.RunUntilLure();
        rig.Player.Position = new Vector3(0f, 0f, Offset);
        rig.Run(Step);
        Strike();
        Strike();

        Assert.Equal(3, hits.Count);
        Assert.Equal(hits[0].Amount * Mult, hits[1].Amount, precision: 3);
        Assert.Equal(hits[0].Amount, hits[2].Amount, precision: 3);
    }

    [Fact]
    public void TheVoiceKeepsItsOffsetFromAMovingEco()
    {
        var rig = new Rig(12f);
        rig.RunUntilLure();

        // The Eco walks 5 m sideways: the voice goes with it, and the spot where it first sounded is no trap.
        rig.Self.Position = new Vector3(5f, 0f, 0f);
        rig.Player.Position = new Vector3(0f, 0f, Offset);
        Assert.Equal(NpcAbilitySignals.None, rig.Run(Step));
        rig.Player.Position = new Vector3(5f, 0f, Offset + 1f);
        Assert.Equal(NpcAbilitySignals.RevealsPrey, rig.Run(Step));
    }

    [Fact]
    public void TheVoiceStaysOnWalkableGround_AndOnlySpringsOnItsSideOfTheWall()
    {
        // A wall 2 m in front of the Eco: the voice comes from the last walkable point, at the ground height there.
        var rig = new Rig(12f, new FixedWall(2f, groundY: 0.5f));
        rig.RunUntilLure();
        Assert.Equal(new Vector3(0f, 0.5f, 2f), rig.Started[0].Position);
        Assert.Equal(new Vector3(0f, 0f, 2f), rig.Started[0].Offset);

        // Behind the wall, within 3 m of the voice: nothing; on the Eco's side of it: sprung.
        rig.Player.Position = new Vector3(0f, 0.5f, 2f + Trigger - 0.25f);
        Assert.Equal(NpcAbilitySignals.None, rig.Run(Step));
        rig.Player.Position = new Vector3(2.5f, 0.5f, 1f);
        Assert.Equal(NpcAbilitySignals.RevealsPrey, rig.Run(Step));
    }

    [Fact]
    public void APlayerOnALedgeAboveTheVoice_DoesNotSpringIt()
    {
        var rig = new Rig(12f, new FixedWall(100f, groundY: 0f));
        rig.RunUntilLure();

        rig.Player.Position = new Vector3(0f, FixedWall.HeightReachMeters + 1f, Offset);
        Assert.Equal(NpcAbilitySignals.None, rig.Run(Step));
        rig.Player.Position = new Vector3(0f, FixedWall.HeightReachMeters - 0.5f, Offset);
        Assert.Equal(NpcAbilitySignals.RevealsPrey, rig.Run(Step));
    }

    [Fact]
    public void AWallRightAhead_LeavesNoVoice()
    {
        var rig = new Rig(12f, new FixedWall(VoiceLureAbility.MinVoiceOffsetMeters * 0.5f, groundY: 0f));
        rig.Run(3f * Interval);
        Assert.Empty(rig.Started);
    }

    [Fact]
    public void TheMovingVoice_IsKeptOffTheWall()
    {
        var rig = new Rig(12f, new FixedWall(Offset, groundY: 0f));
        rig.RunUntilLure();

        // The Eco patrols 2 m toward the wall: its voice stays at the wall (z 4), not dragged into it (z 6).
        rig.Self.Position = new Vector3(0f, 0f, 2f);
        // 2.75 m from the voice at the wall, 4.75 m from where an unchecked offset would have dragged it.
        rig.Player.Position = new Vector3(0f, 0f, 1.25f);
        Assert.Equal(NpcAbilitySignals.RevealsPrey, rig.Run(Step));
    }

    [Fact]
    public void AReset_EndsALiveLure_AndRestartsItsClock()
    {
        // The session resets an enemy that wakes from dormancy: nothing it had going may linger unseen.
        var rig = new Rig(12f);
        rig.RunUntilLure();
        rig.Director.Reset(rig.Self);
        Assert.Equal(VoiceLureEnd.Interrupted, Assert.Single(rig.Ended).Reason);

        rig.Run(Interval - Step);
        Assert.Single(rig.Started);
        rig.Run(Step);
        Assert.Equal(2, rig.Started.Count);
    }

    [Fact]
    public void ADeadEco_NeverLures()
    {
        var rig = new Rig(12f);
        var killer = rig.Actors.Register(new Actor("blade", Faction.Player, Vector3.UnitX));
        new CombatResolver(TestGameDataFactory.CreateNoCrit(), rig.Actors, rig.Events)
            .Resolve(new DamageRequest(killer.Id, rig.Self.Id, null, 10_000f, Vector3.Zero, Vector3.Zero), 0.0, Normal);
        Assert.False(rig.Self.Health!.IsAlive);
        rig.Run(3f * Interval);
        Assert.Empty(rig.Started);
    }

    [Fact]
    public void Situation_UnawareMeansIdleOrPatrolWithNoTarget()
    {
        foreach (var state in new[] { EnemyStateId.Idle, EnemyStateId.Patrol })
        {
            Assert.True(new NpcAbilitySituation(state, TargetKnown: false, IsBreu: true, Prey: null).IsUnaware, state.ToString());
            Assert.False(new NpcAbilitySituation(state, TargetKnown: true, IsBreu: true, Prey: null).IsUnaware, state.ToString());
        }
        foreach (var state in new[] { EnemyStateId.Alert, EnemyStateId.Chase, EnemyStateId.Attack, EnemyStateId.Recover, EnemyStateId.Return, EnemyStateId.Dead })
            Assert.False(new NpcAbilitySituation(state, TargetKnown: false, IsBreu: true, Prey: null).IsUnaware, state.ToString());
    }

    /// <summary>
    /// A wall across the world at z = <paramref name="wallZ"/> (walkable ground on the Eco's side, z below it) over
    /// flat ground at <paramref name="groundY"/>; reach also needs the feet within the melee height reach.
    /// </summary>
    private sealed class FixedWall(float wallZ, float groundY) : INpcAbilityWorld
    {
        public const float HeightReachMeters = 1.8f;

        public Vector3 FurthestWalkablePoint(Vector3 from, Vector3 to)
        {
            var point = to;
            if (to.Z > wallZ && to.Z > from.Z)
                point = Vector3.Lerp(from, to, Math.Clamp((wallZ - from.Z) / (to.Z - from.Z), 0f, 1f));
            return new Vector3(point.X, groundY, point.Z);
        }

        public bool IsWithinReach(Vector3 point, Vector3 targetFeet) =>
            targetFeet.Z <= wallZ && MathF.Abs(targetFeet.Y - groundY) <= HeightReachMeters;
    }
}
