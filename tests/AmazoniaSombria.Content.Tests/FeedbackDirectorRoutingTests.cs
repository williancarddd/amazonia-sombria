using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Xunit;
using static AmazoniaSombria.Content.Tests.PresentationTestDoubles;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Game feel owned by FeedbackDirector (V37): hit-stop and shake only for hits the player takes part in (R4-N1), no
/// red "0", flash or shake for a hit a shield soaked (V8 N2), stacked numbers (R8-19), one cached hit_stop_s (R4-14).
/// </summary>
public sealed class FeedbackDirectorRoutingTests
{
    private const float HitStop = 0.05f;
    private const float CriticalMult = 1.4f;
    private const float LineStrikeMult = 1.15f;
    private const float ConductionMult = 1.35f;
    private static readonly ActorId Player = new(1, 1);
    private static readonly ActorId Escort = new(2, 1);
    private static readonly ActorId Hunter = new(3, 1);

    private static readonly HitStopTuning Tuning = new(
        BaseSeconds: HitStop, LightWeaponMult: 0.55f, MediumWeaponMult: 1f, HeavyWeaponMult: 1.35f, RangedBasicMult: 0.25f,
        CriticalMult: CriticalMult, LineStrikeMult: LineStrikeMult, ConductionMult: ConductionMult);

    private static (CombatFeel Feel, RecordingCamera Camera, List<float> HitStops) NewFeel(float weaponMult = 1f)
    {
        var camera = new RecordingCamera();
        var hitStops = new List<float>();
        var feel = new CombatFeel(camera, hitStops.Add, in Tuning, () => Player, _ => weaponMult);
        return (feel, camera, hitStops);
    }

    private static DamageApplied Hit(ActorId source, ActorId target, float amount, bool crit = false, string? skill = null) =>
        new(source, target, skill, amount, crit, Vector3.Zero, Vector3.UnitX);

    [Fact]
    public void HitBetweenTwoNonPlayers_NeitherFreezesNorShakes()
    {
        // M3: an escort hunter striking the collector 35 m away must not stall the player's game (R4-N1).
        var (feel, camera, hitStops) = NewFeel();

        feel.OnDamage(Hit(Hunter, Escort, 12f));

        Assert.Empty(hitStops);
        Assert.Equal(0f, camera.Trauma);
        Assert.Equal(0, camera.Kicks);
    }

    [Fact]
    public void PlayerDealingOrTakingAHit_FreezesForTheCachedHitStop()
    {
        var (feel, camera, hitStops) = NewFeel(weaponMult: 0.55f);

        feel.OnDamage(Hit(Player, Hunter, 20f));
        feel.OnDamage(Hit(Hunter, Player, 9f, crit: true));

        Assert.Equal(2, hitStops.Count);
        Assert.Equal(HitStop * 0.55f, hitStops[0], 5);   // the player's weapon weight scales it
        Assert.Equal(HitStop * CriticalMult, hitStops[1], 5);    // an enemy critical on the player
        Assert.True(camera.Trauma > 0f);
    }

    [Fact]
    public void HitFullySoakedByAShield_NeitherFreezesNorShakes()
    {
        var (feel, camera, hitStops) = NewFeel();

        feel.OnDamage(Hit(Hunter, Player, 0f));

        Assert.Empty(hitStops);
        Assert.Equal(0f, camera.Trauma);
        Assert.Equal(0, camera.Kicks);
    }

    [Fact]
    public void SkillEventsOfAnotherCaster_DoNotShakeThePlayersView()
    {
        var (feel, camera, hitStops) = NewFeel();
        var line = new AbilityLineStruck(Hunter, "any", "seasons", Vector3.Zero, Vector3.UnitZ, 8f, 1f, [Vector3.One]);
        var zone = new AbilityZoneSpawned(1, Hunter, "any", "seasons", Vector3.Zero, 3f, 4f, "wet");

        feel.OnLineStruck(line);
        feel.OnZoneSpawned(zone);
        Assert.Empty(hitStops);
        Assert.Equal(0f, camera.Trauma);

        feel.OnLineStruck(line with { Caster = Player });
        Assert.Equal(HitStop * LineStrikeMult, Assert.Single(hitStops), 5);
        Assert.True(camera.Trauma > 0f);
    }

    [Fact]
    public void HitStopPerHitType_ComesFromBalanceConstants_WithTodaysValues()
    {
        // V67: the per-hit-type scales left C# for balance_constants with the values the game already used.
        var tuning = HitStopTuning.FromData(GameData());

        Assert.Equal(0.05f, tuning.BaseSeconds, 5);
        Assert.Equal(1.4f, tuning.CriticalMult, 5);
        Assert.Equal(1.15f, tuning.LineStrikeMult, 5);
        Assert.Equal(1.35f, tuning.ConductionMult, 5);
        Assert.Equal(1.0f, tuning.MediumWeaponMult, 5);
        Assert.Equal(0.55f, tuning.LightWeaponMult, 5);
        Assert.Equal(1.35f, tuning.HeavyWeaponMult, 5);
        Assert.Equal(0.25f, tuning.RangedBasicMult, 5);
    }

    [Fact]
    public void WeaponWeightsAndConduction_ScaleTheBaseHitStop()
    {
        Assert.Equal(Tuning.LightWeaponMult, Tuning.WeaponMultiplier("light", rangedBasicAttack: false));
        Assert.Equal(Tuning.HeavyWeaponMult, Tuning.WeaponMultiplier("heavy", rangedBasicAttack: false));
        Assert.Equal(Tuning.MediumWeaponMult, Tuning.WeaponMultiplier("medium", rangedBasicAttack: false));
        Assert.Equal(Tuning.MediumWeaponMult, Tuning.WeaponMultiplier(null, rangedBasicAttack: false));
        Assert.Equal(Tuning.RangedBasicMult, Tuning.WeaponMultiplier("heavy", rangedBasicAttack: true));

        var (feel, _, hitStops) = NewFeel();
        var conducted = new AbilityZoneConducted(1, Player, "storm", "flood", Vector3.Zero, 3f, Vector3.Zero, [Vector3.One]);
        feel.OnZoneConducted(conducted);
        feel.OnZoneConducted(conducted with { Caster = Hunter });

        Assert.Equal(HitStop * ConductionMult, Assert.Single(hitStops), 5);
    }

    [Fact]
    public void NumbersOnTheSameTargetInTheSameFrame_DoNotOverlap()
    {
        var text = new FloatingCombatText();
        var hitPoint = new Vector3(4f, 0f, 2f);

        text.SpawnDamage(Hunter, hitPoint, 30f, critical: false, targetIsPlayer: false);
        text.SpawnDamage(Hunter, hitPoint, 12f, critical: false, targetIsPlayer: false);
        text.SpawnDamage(Hunter, hitPoint, 7f, critical: true, targetIsPlayer: false);
        text.SpawnDamage(Escort, hitPoint, 5f, critical: false, targetIsPlayer: false);

        var positions = Enumerable.Range(0, 3).Select(text.PositionAt).ToList();
        for (int a = 0; a < positions.Count; a++)
            for (int b = a + 1; b < positions.Count; b++)
                Assert.True(Vector3.Distance(positions[a], positions[b]) > 0.25f, $"numbers {a} and {b} overlap");

        // A different target starts its own stack at the hit point.
        Assert.Equal(text.PositionAt(0), text.PositionAt(3));
        Assert.Equal("7!", text.TextAt(2));
    }

    [Fact]
    public void NumbersSpawnedLaterThanTheStackWindow_StartANewStack()
    {
        var text = new FloatingCombatText();
        text.SpawnDamage(Hunter, Vector3.Zero, 10f, critical: false, targetIsPlayer: false);
        text.Update(FloatingCombatText.StackWindowSeconds + 0.01f, Vector3.Zero);
        text.SpawnDamage(Hunter, Vector3.Zero, 10f, critical: false, targetIsPlayer: false);

        Vector3 first = text.PositionAt(0);
        Vector3 second = text.PositionAt(1);
        Assert.Equal(first.X, second.X, 4); // not fanned sideways: the first has only risen
    }

    [Fact]
    public void TextOverThePlayer_FollowsThePlayerWithoutASentinel()
    {
        var text = new FloatingCombatText();
        text.SpawnOverPlayer("+Seiva", Color.Cyan);

        text.Update(0.1f, new Vector3(10f, 0f, 5f));
        Assert.Equal(10f, text.PositionAt(0).X, 4);
        Assert.Equal(5f, text.PositionAt(0).Z, 4);

        text.Update(0.1f, new Vector3(-3f, 0f, 1f));
        Assert.Equal(-3f, text.PositionAt(0).X, 4);
    }

    [Fact]
    public void Regen_IsSummedPerIntervalForEveryActorAndResource()
    {
        var actors = new ActorRegistry();
        var npc = actors.Register(new Actor("villager", Faction.Neutral, Vector3.Zero)
        {
            Health = new HealthComponent(100f),
            Sap = new SapPoolComponent(50f),
        });
        npc.Health!.RestoreCurrent(40f);
        npc.Sap!.RestoreCurrent(10f);

        var tracker = new RegenTracker();
        var reports = new List<(ActorId, RegenResource, int)>();
        void Step() => tracker.Update(0.125f, actors.All, (a, r, n) => reports.Add((a.Id, r, n)));

        Step(); // baseline
        for (int i = 0; i < 4; i++)
        {
            npc.Health.Restore(2f);
            npc.Sap.Restore(0.5f);
            Step();
        }

        Assert.Equal([(npc.Id, RegenResource.Health, 8), (npc.Id, RegenResource.Sap, 2)], reports);
    }

    [Fact]
    public void Regen_OfPassiveSapAloneIsSummedForLonger()
    {
        var actors = new ActorRegistry();
        var actor = actors.Register(new Actor("player", Faction.Player, Vector3.Zero) { Sap = new SapPoolComponent(100f) });
        actor.Sap!.RestoreCurrent(10f);

        var tracker = new RegenTracker();
        var reports = new List<int>();
        void Step() => tracker.Update(0.125f, actors.All, (_, _, n) => reports.Add(n));
        void Passive(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                actor.Sap.TickRegen(0.125f, 4f);
                Step();
            }
        }

        Step(); // baseline
        Passive(11);
        Assert.Empty(reports);
        Passive(1);
        Assert.Equal([6], reports);

        // An extract or campfire on top of the passive regen keeps the normal pace.
        reports.Clear();
        for (int i = 0; i < 4; i++)
        {
            actor.Sap.Restore(2f);
            Passive(1);
        }
        Assert.Equal([10], reports);
    }

    [Fact]
    public void Regen_IgnoresDamageMaximumChangesAndRefillsAfterAClear()
    {
        var actors = new ActorRegistry();
        var actor = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            Health = new HealthComponent(100f),
        });
        actor.Health!.RestoreCurrent(50f);

        var tracker = new RegenTracker();
        var reports = new List<int>();
        void Step() => tracker.Update(RegenTracker.ReportIntervalSeconds, actors.All, (_, _, n) => reports.Add(n));

        Step();
        actor.Health.RestoreCurrent(30f); // damage
        Step();
        actor.Health.ResizeMax(130f, healDelta: true);
        Step();
        tracker.Clear();
        actor.Health.ResetFull();
        Step();
        Step();

        Assert.Empty(reports);
    }

    [Fact]
    public void RegenNumbers_FollowThePlayerAndKeepHealthAndSapApart()
    {
        var text = new FloatingCombatText();
        text.SpawnRegen(Vector3.Zero, actorIsPlayer: true, RegenResource.Health, 7, Color.Green);
        text.SpawnRegen(Vector3.Zero, actorIsPlayer: true, RegenResource.Sap, 3, Color.Cyan);

        text.Update(0.1f, new Vector3(10f, 0f, 5f));

        Assert.Equal("+7", text.TextAt(0));
        Assert.True(text.PositionAt(0).X < 10f && text.PositionAt(1).X > 10f);
        Assert.Equal(5f, text.PositionAt(0).Z, 4);
    }

    [Fact]
    public void SealStone_TurnsIntoPlaceWhenAligned_AndALoadedOneIsAlreadyThere()
    {
        var prop = new PropPlacement("water_quarry", "seal_stone_1", SealStoneVfx.AssetId, Vector2.Zero, 0f, 1f, true, false, 0f);
        float yaw = float.NaN;
        void Pose(int handle, Vector3 position, float y, float scale) => yaw = y;

        var stones = new SealStoneVfx();
        stones.Add(prop, 0, Vector3.Zero);
        bool aligned = false;
        stones.Update(0.1f, _ => aligned, Pose);
        float dormant = yaw;
        Assert.NotEqual(0f, dormant);

        aligned = true;
        stones.Update(SealStoneVfx.TurnSeconds / 2f, _ => aligned, Pose);
        Assert.InRange(MathF.Abs(yaw), 0.01f, MathF.Abs(dormant) - 0.01f);
        stones.Update(SealStoneVfx.TurnSeconds, _ => aligned, Pose);
        Assert.Equal(0f, yaw, 4);

        var loaded = new SealStoneVfx();
        loaded.Add(prop, 0, Vector3.Zero);
        loaded.Update(0.016f, _ => true, Pose);
        Assert.Equal(0f, yaw, 4);
    }

    [Fact]
    public void HitFlash_LastsItsWindowThenClears()
    {
        var flashes = new HitFlashTracker();
        flashes.Flash(Hunter);
        Assert.True(flashes.Remaining(Hunter) > 0f);

        flashes.Update(HitFlashTracker.FlashSeconds * 0.5f);
        Assert.True(flashes.Remaining(Hunter) > 0f);

        flashes.Update(HitFlashTracker.FlashSeconds);
        Assert.Equal(0f, flashes.Remaining(Hunter));
        Assert.Equal(0, flashes.Count);
    }

    [Fact]
    public void DeathBurst_FollowsFactionAndArchetype()
    {
        // R8-17: no violet spirit on training posts, the escort or the protagonist.
        Assert.Equal(DeathVfx.Splinters, DeathVfxStyles.Resolve(Faction.Neutral, null));
        Assert.Equal(DeathVfx.None, DeathVfxStyles.Resolve(Faction.Player, null));
        Assert.Equal(DeathVfx.Spirit, DeathVfxStyles.Resolve(Faction.Hostile, "melee"));

        var archetypes = GameData().Enemies.Values.Select(e => e.Archetype).ToHashSet(StringComparer.Ordinal);
        foreach (var (archetype, style) in DeathVfxStyles.HostileByArchetype)
        {
            Assert.Contains(archetype, archetypes);
            Assert.Equal(style, DeathVfxStyles.Resolve(Faction.Hostile, archetype));
        }
    }
}
