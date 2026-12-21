using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class CombatAndAbilitiesTests
{
    private static DifficultyPresetDefinition Normal => TestGameDataFactory.StandardDifficulty;

    [Fact]
    public void AbilityRegistry_RejectsASecondBehaviorWithTheSameKey()
    {
        var registry = AbilityRegistry.CreateDefault();
        Assert.True(registry.TryGet("area_slam", out var slam));
        int count = registry.Keys.Count;

        var ex = Assert.Throws<ArgumentException>(() => registry.Register(slam));
        Assert.Contains("area_slam", ex.Message, StringComparison.Ordinal);
        Assert.Equal(count, registry.Keys.Count);
        Assert.True(registry.TryGet("area_slam", out var kept) && ReferenceEquals(slam, kept));
    }

    [Fact]
    public void CombatResolver_DamageIsMonotonicInPowerBaseAndEquipmentAttack()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var combat = new CombatResolver(data, actors, new EventBus(), new Random(1));

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(200f),
            Attributes = new AttributesComponent(10, 0, 10, 5),
        });
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(2f, 0f, 0f))
        {
            Health = new HealthComponent(1000f),
        });

        var r1 = combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 20f, enemy.Position, Vector3.Zero), 0.0, Normal, attackerEquipAttackPower: 0f);
        var r2 = combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 20f, enemy.Position, Vector3.Zero), 0.0, Normal, attackerEquipAttackPower: 15f);
        player.Attributes!.BaseStrength += 10;
        var r3 = combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 20f, enemy.Position, Vector3.Zero), 0.0, Normal, attackerEquipAttackPower: 15f);

        Assert.True(r1.Applied && r2.Applied && r3.Applied);
        Assert.True(r2.FinalDamage > r1.FinalDamage);
        Assert.True(r3.FinalDamage > r2.FinalDamage);

        // D11 with seed k = 50 and attack_power_per_strength = 0.5: (20 + 0 + 10*0.5) · (1 + 10/50) = 30.
        float strAtk = 10f * TestGameDataFactory.Constant(BalanceKeys.AttackPowerPerStrength);
        Assert.Equal((20f + strAtk) * (1f + 10f / TestGameDataFactory.Constant(BalanceKeys.PowerDivisor)), r1.FinalDamage, precision: 3);
    }

    [Fact]
    public void R_D11_DefenseFiftyHalvesIncomingDamage()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var combat = new CombatResolver(data, actors, new EventBus(), new Random(1));

        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, Vector3.Zero)
        {
            EnemyDef = data.Enemies["rastreador"],
            Health = new HealthComponent(100f),
        });
        var player = actors.Register(new Actor("player", Faction.Player, new Vector3(1f, 0f, 0f))
        {
            Health = new HealthComponent(500f),
            Attributes = new AttributesComponent(10, 10, 0, 10),
        });

        var hitNoDef = combat.Resolve(new DamageRequest(enemy.Id, player.Id, null, 40f, player.Position, Vector3.Zero), 0.0, Normal, defenderEquipDefense: 0f);
        var hitWithDef = combat.Resolve(new DamageRequest(enemy.Id, player.Id, null, 40f, player.Position, Vector3.Zero), 0.0, Normal, defenderEquipDefense: 50f);

        // Seed K = 50: DEF 0 => 40; DEF 50 => 40 · 50 / 100 = 20 (GDD Bloco 4: "DEF 50 ⇒ metade do dano").
        Assert.Equal(50f, TestGameDataFactory.Constant(BalanceKeys.DefenseConstant));
        Assert.Equal(40f, hitNoDef.FinalDamage, precision: 3);
        Assert.Equal(20f, hitWithDef.FinalDamage, precision: 3);
    }

    [Theory]
    [InlineData(0.39, true)]
    [InlineData(0.41, false)]
    public void R_D11_CritChanceClampsAtCritMax(double roll, bool expectCrit)
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var combat = new CombatResolver(data, actors, new EventBus(), new FixedRandom(roll));

        // c0 + c1 · 200 DEX = 0.85, clamped to crit_max = 0.40.
        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["ash_stalker"],
            Health = new HealthComponent(100f),
            Attributes = new AttributesComponent(0, 200, 0, 0),
        });
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, Vector3.UnitX) { Health = new HealthComponent(10_000f) });

        Assert.Equal(0.40f, TestGameDataFactory.Constant(BalanceKeys.CritMax), precision: 4);
        var result = combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 10f, enemy.Position, Vector3.Zero), 0.0, Normal);
        Assert.Equal(expectCrit, result.IsCritical);
    }

    [Fact]
    public void CombatResolver_UndetectedGuaranteedCritAndFrontalArmorAndShield()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var combat = new CombatResolver(data, actors, new EventBus(), new Random(1));

        var player = actors.Register(new Actor("player", Faction.Player, new Vector3(0f, 0f, 3f))
        {
            ClassDef = data.Classes["ash_stalker"],
            Health = new HealthComponent(100f),
            Attributes = new AttributesComponent(0, 0, 0, 0),
        });

        // Enemy faces +Z (Yaw=0 -> Forward=(0,0,1)), player stands at (0,0,3) directly in front
        var enemy = actors.Register(new Actor("casca", Faction.Hostile, Vector3.Zero)
        {
            Health = new HealthComponent(500f),
            YawRadians = 0f,
            FrontalArmorArcCos = 0.5f,
            FrontalDamageMult = 0.5f,
            HasDetectedPlayer = false,
        });

        var frontCrit = combat.Resolve(
            new DamageRequest(player.Id, enemy.Id, "whisper_blade", 100f, enemy.Position, Vector3.Zero, GuaranteedCritWhenUndetected: true),
            0.0, Normal);

        // 100 · M (seed 1.5, guaranteed crit) · 0.5 (frontal armor) = 75
        Assert.True(frontCrit.IsCritical);
        Assert.Equal(100f * TestGameDataFactory.Constant(BalanceKeys.CritMultiplier) * 0.5f, frontCrit.FinalDamage, precision: 2);

        // Now move behind enemy (0, 0, -3) and apply shield of 50
        player.Position = new Vector3(0f, 0f, -3f);
        enemy.HasDetectedPlayer = true;
        enemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Shield, 5f, 50f));

        var rearVsShield = combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 100f, enemy.Position, Vector3.Zero), 0.0, Normal);

        Assert.False(rearVsShield.IsCritical);
        Assert.Equal(50f, rearVsShield.FinalDamage, precision: 2);
        Assert.False(enemy.StatusEffects.Has(StatusEffectKind.Shield));
    }

    [Fact]
    public void R2_AbilityCasterEnforcesPreconditionsAndExecutesPhasedLifecycle()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var phases = new List<string>();
        events.Subscribe<AbilityPhaseChanged>(e => phases.Add(e.Phase));

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(120f),
            Sap = new SapPoolComponent(60f),
            Attributes = new AttributesComponent(10, 8, 10, 7),
            Abilities = new AbilitySetComponent(),
        });
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(1.5f, 0f, 0f))
        {
            Health = new HealthComponent(100f),
        });

        // R-2: fails when not unlocked, then when unlocked but not equipped
        Assert.False(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));
        player.Abilities!.Unlock("basalt_stomp");
        Assert.False(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));

        // Equip and test stun block
        Assert.True(player.Abilities.EquipToSlot(0, "basalt_stomp"));
        player.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Stun, 0.5f, 1f));
        Assert.False(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));

        // Clear stun and cast successfully
        player.StatusEffects.Tick(1.0f, player.Health, player.Sap);
        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));

        // Sap spent once (60 - 14), regen paused for sap_regen_delay_s, cooldown started (3.5 s)
        Assert.Equal(46f, player.Sap!.Current, precision: 2);
        Assert.Equal(TestGameDataFactory.Constant(BalanceKeys.SapRegenDelaySeconds), player.Sap.RegenDelayRemaining, precision: 2);
        Assert.Equal(3.5f, player.Abilities.GetCooldownRemaining("basalt_stomp"), precision: 2);
        Assert.False(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.1));

        // Windup (0.22) -> Active (0.10) -> Recovery (0.32)
        caster.Tick(0.25f, actors, combat, Normal, 0.25);
        Assert.True(enemy.Health!.Current < 100f);
        Assert.True(enemy.StatusEffects.Has(StatusEffectKind.Stun)); // stagger applied

        caster.Tick(0.10f, actors, combat, Normal, 0.35);
        caster.Tick(0.35f, actors, combat, Normal, 0.70);

        Assert.Empty(caster.ActiveInstances);
        Assert.Contains("Active", phases);
        Assert.Contains("Completed", phases);
    }

    [Fact]
    public void AbilityCaster_StunDuringWindupPublishesInterruptedPhase()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var phases = new List<string>();
        events.Subscribe<AbilityPhaseChanged>(e => phases.Add(e.Phase));

        var player = CreatePlayer(actors, data, Vector3.Zero, "basalt_stomp");
        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));

        // Stunned before the 0.22 s windup ends: the cast is dropped and listeners (e.g. ActorView) must hear about it.
        player.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Stun, 0.5f, 1f));
        caster.Tick(0.05f, actors, combat, Normal, 0.05);

        Assert.Empty(caster.ActiveInstances);
        Assert.Equal(["Interrupted"], phases);
    }

    [Fact]
    public void AbilityBehaviors_SelfShieldAndStealthVeilApplyExpectedStatuses()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var player = CreatePlayer(actors, data, Vector3.Zero, "rock_shell", "ash_veil");

        Assert.True(caster.TryCast(player, "rock_shell", Vector3.UnitZ, actors, combat, Normal, 0.0));
        caster.Tick(0.5f, actors, combat, Normal, 0.5);
        var shield = Assert.Single(player.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.Shield);
        float expectedShield = 45f + player.Attributes!.TotalVitality * TestGameDataFactory.Constant(BalanceKeys.ShieldPerVitality);
        Assert.Equal(expectedShield, shield.Magnitude, precision: 3);
        Assert.Equal(5f, shield.TotalDurationSeconds, precision: 3);

        Assert.True(caster.TryCast(player, "ash_veil", Vector3.UnitZ, actors, combat, Normal, 0.6));
        caster.Tick(0.5f, actors, combat, Normal, 1.1);
        Assert.True(player.StatusEffects.Has(StatusEffectKind.Invisible));
    }

    [Fact]
    public void CombatResolver_MarkedTargetTakesAmplifiedDamage()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var resolver = new CombatResolver(data, actors, new EventBus(), new Random(7));

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Attributes = new AttributesComponent(10, 8, 8, 6),
            Health = new HealthComponent(120f),
        });
        var unmarked = actors.Register(new Actor("e1", Faction.Hostile, new Vector3(2f, 0f, 0f)) { Health = new HealthComponent(200f) });
        var marked = actors.Register(new Actor("e2", Faction.Hostile, new Vector3(2f, 0f, 0f)) { Health = new HealthComponent(200f) });
        marked.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Marked, 5f, 1f));

        var r1 = resolver.Resolve(new DamageRequest(player.Id, unmarked.Id, null, 20f, unmarked.Position, Vector3.Zero), 0.0, Normal);
        var r2 = resolver.Resolve(new DamageRequest(player.Id, marked.Id, null, 20f, marked.Position, Vector3.Zero), 0.0, Normal);

        Assert.True(r1.Applied && r2.Applied);
        Assert.Equal(r1.FinalDamage * TestGameDataFactory.Constant(BalanceKeys.MarkedDamageBonusMult), r2.FinalDamage, precision: 3);
    }

    [Fact]
    public void AbilityCaster_AppliesPassiveMasteryModifiersToCostCooldownAndDamage()
    {
        var data = TestGameDataFactory.WithExtraSkills(new SkillDefinition(
            "test_mastery", "stone", "Maestria Teste", "Passiva de teste.", "passive", "village_mastery",
            0f, 0f, 0f, 0f, 0f, 0f,
            """{"sap_cost_mult":0.80,"cooldown_mult":0.75,"bonus_damage_mult":1.25,"bonus_area_mult":1.20}""",
            null, null, null));
        var actors = new ActorRegistry();
        var bus = new EventBus();
        var combat = new CombatResolver(data, actors, bus, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), bus);

        var player = CreatePlayer(actors, data, Vector3.Zero, "basalt_stomp");
        player.Abilities!.Unlock("test_mastery");
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(4.0f, 0f, 0f)) { Health = new HealthComponent(200f) });

        // basalt_stomp: sap 14, cd 3.5, radius 3.2. With the mastery: sap 11.2, cd 2.625, radius 3.84 (reaches 4.0 m).
        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));
        Assert.Equal(100f - 14f * 0.80f, player.Sap!.Current, precision: 2);
        Assert.Equal(3.5f * 0.75f, player.Abilities.GetCooldownRemaining("basalt_stomp"), precision: 2);

        caster.Tick(0.25f, actors, combat, Normal, 0.25);
        Assert.True(enemy.Health!.Current < 200f, "Passive area multiplier should let the slam reach 4.0 m.");
    }

    [Fact]
    public void AbilitySet_EquipToSlotSwapsWithoutDuplicates()
    {
        var abilities = new AbilitySetComponent();
        abilities.Unlock("a");
        abilities.Unlock("b");
        abilities.EquipToSlot(0, "a");
        abilities.EquipToSlot(1, "b");

        abilities.EquipToSlot(1, "a");
        Assert.Equal("b", abilities.Hotbar[0]);
        Assert.Equal("a", abilities.Hotbar[1]);
    }

    [Fact]
    public void GroundZone_TargetedCastClampsToRangeAndPublishesTelegraphAndZoneSpawned()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var telegraphs = new List<AbilityTelegraphStarted>();
        var spawned = new List<AbilityZoneSpawned>();
        events.Subscribe<AbilityTelegraphStarted>(e => telegraphs.Add(e));
        events.Subscribe<AbilityZoneSpawned>(e => spawned.Add(e));

        var player = CreatePlayer(actors, data, Vector3.Zero, "flood_mire");

        // Aim 20 m along +X; flood_mire range_meters is 6.5 m so target must clamp to (6.5, y, 0).
        Assert.True(caster.TryCast(player, "flood_mire", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(20f, 2f, 0f)));

        var telegraph = Assert.Single(telegraphs);
        Assert.Equal("flood_mire", telegraph.SkillId);
        Assert.Equal("seasons", telegraph.ElementId);
        Assert.Equal(6.5f, telegraph.TargetPoint.X, precision: 3);
        Assert.Equal(0f, telegraph.TargetPoint.Z, precision: 3);
        Assert.Equal(3.6f, telegraph.RadiusMeters, precision: 3);
        Assert.Equal(0.15f, telegraph.WindupSeconds, precision: 3);
        Assert.Empty(spawned);

        caster.Tick(0.20f, actors, combat, Normal, 0.20);

        var zoneEvt = Assert.Single(spawned);
        Assert.Equal("flood_mire", zoneEvt.SkillId);
        Assert.Equal("wet", zoneEvt.ZoneTag);
        Assert.Equal(6.5f, zoneEvt.Center.X, precision: 3);
        Assert.Equal(3.6f, zoneEvt.RadiusMeters, precision: 3);
        Assert.Equal(4.0f, zoneEvt.DurationSeconds, precision: 3);
        Assert.Single(caster.ActiveZones);
    }

    [Fact]
    public void ActiveGroundZone_ContinuouslySlowsLateEntryEnemyAndPublishesExpired()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var expired = new List<AbilityZoneExpired>();
        events.Subscribe<AbilityZoneExpired>(e => expired.Add(e));

        var player = CreatePlayer(actors, data, Vector3.Zero, "flood_mire");
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(30f, 0f, 0f)) { Health = new HealthComponent(200f) });

        Assert.True(caster.TryCast(player, "flood_mire", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4f, 0f, 0f)));
        caster.Tick(0.20f, actors, combat, Normal, 0.20);

        Assert.Single(caster.ActiveZones);
        Assert.False(enemy.StatusEffects.Has(StatusEffectKind.Slow));

        // Enemy walks into the active mire after cast completed.
        enemy.Position = new Vector3(4.5f, 0f, 0f);
        caster.Tick(0.20f, actors, combat, Normal, 0.40);
        Assert.True(enemy.StatusEffects.Has(StatusEffectKind.Slow));
        Assert.Equal(0.45f, enemy.StatusEffects.GetMaxMagnitude(StatusEffectKind.Slow), precision: 3);

        // Multiple refresh ticks must refresh without stacking duplicate Slow entries.
        caster.Tick(0.20f, actors, combat, Normal, 0.60);
        caster.Tick(0.20f, actors, combat, Normal, 0.80);
        Assert.Single(enemy.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.Slow);

        caster.Tick(3.5f, actors, combat, Normal, 4.30);
        Assert.Empty(caster.ActiveZones);
        var expEvt = Assert.Single(expired);
        Assert.Equal("flood_mire", expEvt.SkillId);
        Assert.Equal(4f, expEvt.Center.X, precision: 3);
    }

    [Fact]
    public void VineWhipSlowsEachHitForTwoSeconds()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "vine_whip");
        Actor Target(float x, float z) => actors.Register(new Actor("target", Faction.Hostile, new Vector3(x, 0, z))
            { Health = new HealthComponent(200f) });
        var first = Target(2, 0);
        var second = Target(4, 0);
        var outside = Target(3, 4);

        Assert.True(caster.TryCast(player, "vine_whip", Vector3.UnitX, actors, combat, Normal, 0));
        caster.Tick(0.15f, actors, combat, Normal, 0.15);
        Assert.False(outside.StatusEffects.Has(StatusEffectKind.Slow));
        foreach (var target in new[] { first, second })
        {
            var effects = target.StatusEffects;
            Assert.Equal("vine_whip", Assert.Single(effects.Active).SourceId);
            Assert.Equal(0.2f, effects.GetMoveSpeedMultiplier(0f), precision: 4);
            effects.Tick(1.99f, target.Health, null);
            Assert.True(effects.Has(StatusEffectKind.Slow));
            effects.Tick(0.02f, target.Health, null);
            Assert.Equal(1f, effects.GetMoveSpeedMultiplier(0f));
        }
    }

    [Fact]
    public void LineFissure_WithShockPublishesLineStruckAndAppliesShocked()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var telegraphs = new List<AbilityTelegraphStarted>();
        var struck = new List<AbilityLineStruck>();
        events.Subscribe<AbilityTelegraphStarted>(e => telegraphs.Add(e));
        events.Subscribe<AbilityLineStruck>(e => struck.Add(e));

        var player = CreatePlayer(actors, data, Vector3.Zero, "storm_crack");
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(4f, 0f, 0.2f)) { Health = new HealthComponent(200f) });

        Assert.True(caster.TryCast(player, "storm_crack", Vector3.UnitX, actors, combat, Normal, 0.0));

        var telegraph = Assert.Single(telegraphs);
        Assert.Equal(7.5f, telegraph.RangeMeters, precision: 3);
        Assert.Equal(1.0f, telegraph.HalfWidthMeters, precision: 3);

        caster.Tick(0.20f, actors, combat, Normal, 0.20);

        var lineEvt = Assert.Single(struck);
        Assert.Equal("storm_crack", lineEvt.SkillId);
        Assert.Single(lineEvt.HitPoints);
        Assert.True(enemy.Health!.Current < 200f);
        Assert.True(enemy.StatusEffects.Has(StatusEffectKind.Shocked));
    }

    [Fact]
    public void LineFissure_ConductsThroughWetGroundZoneDamagingAndStunningSideTargets()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var conducted = new List<AbilityZoneConducted>();
        events.Subscribe<AbilityZoneConducted>(e => conducted.Add(e));

        var player = CreatePlayer(actors, data, Vector3.Zero, "flood_mire", "storm_crack");

        // Inside the wet zone at (4, 0, 1) but well outside the +X storm_crack corridor.
        var sideEnemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(4f, 0f, 3.8f)) { Health = new HealthComponent(200f) });

        Assert.True(caster.TryCast(player, "flood_mire", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4f, 0f, 1f)));
        caster.Tick(0.20f, actors, combat, Normal, 0.20);
        caster.Tick(0.35f, actors, combat, Normal, 0.55);

        float hpAfterMire = sideEnemy.Health!.Current;
        Assert.True(hpAfterMire < 200f);
        Assert.False(sideEnemy.StatusEffects.Has(StatusEffectKind.Shocked));

        Assert.True(caster.TryCast(player, "storm_crack", Vector3.UnitX, actors, combat, Normal, 0.60));
        caster.Tick(0.20f, actors, combat, Normal, 0.80);

        var condEvt = Assert.Single(conducted);
        Assert.Equal("storm_crack", condEvt.TriggerSkillId);
        Assert.Equal("flood_mire", condEvt.ZoneSkillId);
        Assert.Single(condEvt.ConductedTargets);
        Assert.Equal(1, caster.ActiveZones[0].ConductedCount);

        Assert.True(sideEnemy.Health.Current < hpAfterMire, "Conducted lightning should damage enemies inside the wet zone outside the line corridor.");
        Assert.True(sideEnemy.StatusEffects.Has(StatusEffectKind.Shocked));
        Assert.True(sideEnemy.StatusEffects.Has(StatusEffectKind.Stun));
    }

    [Fact]
    public void R1_04_ConductionHitsEachTargetOncePerCastThroughTheLargestZone()
    {
        var wideMire = new SkillDefinition("test_wide_mire", "seasons", "Atoleiro Largo", "Teste", "active", "skill_tree",
            1f, 0.1f, 0f, 10f, 6.0f, 4.0f,
            """{"behavior":"ground_zone","windup_s":0.05,"active_s":0.05,"recovery_s":0.05,"slow_ratio":0.30,"zone_tag":"wet"}""",
            null, null, null);
        var data = TestGameDataFactory.Create(TestGameDataFactory.CreateNoCrit().BalanceConstants.Values,
            TestGameDataFactory.Skills.Append(wideMire));
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "flood_mire", "test_wide_mire", "storm_crack");

        // Two overlapping wet zones centred on (4, 0, 2): radius 3.6 and 6.0.
        Assert.True(caster.TryCast(player, "flood_mire", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4f, 0f, 2f)));
        caster.Tick(0.5f, actors, combat, Normal, 0.5);
        Assert.True(caster.TryCast(player, "test_wide_mire", Vector3.UnitX, actors, combat, Normal, 0.5, aimWorldPoint: new Vector3(4f, 0f, 2f)));
        caster.Tick(0.2f, actors, combat, Normal, 0.7);
        Assert.Equal(2, caster.ActiveZones.Count);

        // Off the lane, inside both zones; and on the lane, inside both zones.
        var sideEnemy = actors.Register(new Actor("side", Faction.Hostile, new Vector3(4f, 0f, 4f)) { Health = new HealthComponent(500f) });
        var laneEnemy = actors.Register(new Actor("lane", Faction.Hostile, new Vector3(5f, 0f, 0.3f)) { Health = new HealthComponent(500f) });
        var stormHits = new Dictionary<ActorId, int>();
        var conducted = new List<AbilityZoneConducted>();
        events.Subscribe<DamageApplied>(e =>
        {
            if (e.SkillId == "storm_crack")
                stormHits[e.Target] = stormHits.GetValueOrDefault(e.Target) + 1;
        });
        events.Subscribe<AbilityZoneConducted>(e => conducted.Add(e));

        Assert.True(caster.TryCast(player, "storm_crack", Vector3.UnitX, actors, combat, Normal, 0.7));
        caster.Tick(0.2f, actors, combat, Normal, 0.9);

        Assert.Equal(1, stormHits[sideEnemy.Id]);
        Assert.Equal(1, stormHits[laneEnemy.Id]);
        Assert.Equal(2, conducted.Count);
        var throughWide = Assert.Single(conducted, c => c.ZoneSkillId == "test_wide_mire");
        Assert.Single(throughWide.ConductedTargets);
        Assert.Empty(Assert.Single(conducted, c => c.ZoneSkillId == "flood_mire").ConductedTargets);
    }

    [Fact]
    public void V73_AGustZone_ConductsNothing()
    {
        // The Dádiva das Estações' "gust" tag is a look only: the storm line conducts through "wet" zones alone.
        var gust = new SkillDefinition("test_gust", "seasons", "Rajada", "Teste", "active", "village_gift",
            1f, 0.1f, 0f, 10f, 3.2f, 3.5f,
            """{"behavior":"ground_zone","windup_s":0.05,"active_s":0.05,"recovery_s":0.05,"slow_ratio":0.40,"zone_tag":"gust"}""",
            null, null, null);
        var data = TestGameDataFactory.Create(TestGameDataFactory.CreateNoCrit().BalanceConstants.Values,
            TestGameDataFactory.Skills.Append(gust));
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "test_gust", "storm_crack");
        var conducted = new List<AbilityZoneConducted>();
        events.Subscribe<AbilityZoneConducted>(e => conducted.Add(e));

        Assert.True(caster.TryCast(player, "test_gust", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4f, 0f, 1f)));
        caster.Tick(0.5f, actors, combat, Normal, 0.5);
        Assert.Equal("gust", Assert.Single(caster.ActiveZones).ZoneTag);

        // Inside the gust zone but outside the +X storm_crack corridor.
        var sideEnemy = actors.Register(new Actor("side", Faction.Hostile, new Vector3(4f, 0f, 3.5f)) { Health = new HealthComponent(500f) });
        Assert.True(caster.TryCast(player, "storm_crack", Vector3.UnitX, actors, combat, Normal, 0.6));
        caster.Tick(0.2f, actors, combat, Normal, 0.8);

        Assert.Empty(conducted);
        Assert.Equal(500f, sideEnemy.Health!.Current);
        Assert.False(sideEnemy.StatusEffects.Has(StatusEffectKind.Shocked));
    }

    [Fact]
    public void R1_04_ConductedDamageIsAShareOfTheFinalLineHitNotBasePlusWeaponAttack()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "flood_mire", "storm_crack");
        const float weaponAttack = 14f;

        Assert.True(caster.TryCast(player, "flood_mire", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4f, 0f, 2.5f)));
        caster.Tick(0.6f, actors, combat, Normal, 0.6, a => a == player ? weaponAttack : 0f);

        var laneEnemy = actors.Register(new Actor("lane", Faction.Hostile, new Vector3(6.5f, 0f, 0f)) { Health = new HealthComponent(500f) });
        var sideEnemy = actors.Register(new Actor("side", Faction.Hostile, new Vector3(4f, 0f, 4.5f)) { Health = new HealthComponent(500f) });

        Assert.True(caster.TryCast(player, "storm_crack", Vector3.UnitX, actors, combat, Normal, 0.7));
        caster.Tick(0.2f, actors, combat, Normal, 0.9, a => a == player ? weaponAttack : 0f);

        float lineHit = 500f - laneEnemy.Health!.Current;
        float conductedHit = 500f - sideEnemy.Health!.Current;
        float share = TestGameDataFactory.Constant(BalanceKeys.StormConductDamageMult);
        Assert.True(lineHit > 0f);
        Assert.Equal(share * lineHit, conductedHit, precision: 3);
    }

    /// <summary>
    /// A storm crack along +X through a puddle centred on (4, 0, 2.5): one enemy on the lane (also inside the puddle) and
    /// one in the puddle beside it, conducted. Returns every storm_crack hit keyed by its target.
    /// </summary>
    private static (Dictionary<ActorId, DamageApplied> Hits, Actor Lane, Actor Side) CastStormThroughPuddle(
        GameDataSet data, Action<Actor, Actor, Actor>? prepare = null, bool laneEnemy = true)
    {
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "flood_mire", "storm_crack");
        Assert.True(caster.TryCast(player, "flood_mire", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4f, 0f, 2.5f)));
        caster.Tick(0.6f, actors, combat, Normal, 0.6);

        // Behind the caster when the lane must strike nobody.
        var lane = actors.Register(new Actor("lane", Faction.Hostile, laneEnemy ? new Vector3(6.5f, 0f, 0f) : new Vector3(-40f, 0f, 0f))
        {
            Health = new HealthComponent(500f),
        });
        var side = actors.Register(new Actor("side", Faction.Hostile, new Vector3(4f, 0f, 4.5f)) { Health = new HealthComponent(500f) });
        prepare?.Invoke(player, lane, side);

        var hits = new Dictionary<ActorId, DamageApplied>();
        events.Subscribe<DamageApplied>(e =>
        {
            if (e.SkillId == "storm_crack")
                hits.Add(e.Target, e);
        });
        Assert.True(caster.TryCast(player, "storm_crack", Vector3.UnitX, actors, combat, Normal, 0.7));
        caster.Tick(0.2f, actors, combat, Normal, 0.9);
        return (hits, lane, side);
    }

    private static float ConductShare => TestGameDataFactory.Constant(BalanceKeys.StormConductDamageMult);

    [Fact]
    public void V66_ACriticalLaneHitConductsItsShareOfTheCritAndTheConductedHitNeverCrits()
    {
        var alwaysCrit = TestGameDataFactory.WithConstants((BalanceKeys.CritBase, 1f), (BalanceKeys.CritMax, 1f));
        var (hits, lane, side) = CastStormThroughPuddle(alwaysCrit);

        var laneHit = hits[lane.Id];
        var conducted = hits[side.Id];
        Assert.True(laneHit.IsCritical);
        Assert.False(conducted.IsCritical);
        Assert.Equal(ConductShare * laneHit.Amount, conducted.Amount, precision: 3);

        // The share is of the crit: more than the same lane without the crit would conduct.
        var (plainHits, plainLane, _) = CastStormThroughPuddle(TestGameDataFactory.CreateNoCrit());
        Assert.True(laneHit.Amount > plainHits[plainLane.Id].Amount);
    }

    [Fact]
    public void V66_TheCastersWeakenedComesInOnceThroughTheLaneHit()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var (healthy, healthyLane, healthySide) = CastStormThroughPuddle(data);
        var (weak, weakLane, weakSide) = CastStormThroughPuddle(data, (player, _, _) =>
            player.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Weakened, 4f, 1f, "timbo_dart")));

        float weakenedMult = TestGameDataFactory.Constant(BalanceKeys.WeakenedDamageMult);
        Assert.Equal(healthy[healthyLane.Id].Amount * weakenedMult, weak[weakLane.Id].Amount, precision: 3);
        Assert.Equal(ConductShare * weak[weakLane.Id].Amount, weak[weakSide.Id].Amount, precision: 3);
        Assert.Equal(healthy[healthySide.Id].Amount * weakenedMult, weak[weakSide.Id].Amount, precision: 3);
    }

    [Fact]
    public void V66_ConductionCarriesTheMarkedLaneHitAndTheConductedTargetsShieldStillSoaksIt()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var (plain, plainLane, _) = CastStormThroughPuddle(data);
        var (hits, lane, side) = CastStormThroughPuddle(data, (_, laneEnemy, sideEnemy) =>
        {
            laneEnemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Marked, 4f, 1f, "mark_target"));
            sideEnemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Marked, 4f, 1f, "mark_target"));
            sideEnemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Shield, 5f, 3f, "rock_shell"));
        });

        // The lane's Marked bonus is part of its final hit; the conducted target's own mark does not scale the share,
        // and its shield still soaks it.
        float marked = TestGameDataFactory.Constant(BalanceKeys.MarkedDamageBonusMult);
        Assert.Equal(plain[plainLane.Id].Amount * marked, hits[lane.Id].Amount, precision: 3);
        Assert.Equal(ConductShare * hits[lane.Id].Amount - 3f, hits[side.Id].Amount, precision: 3);
        Assert.Equal(500f - hits[side.Id].Amount, side.Health!.Current, precision: 3);
    }

    [Fact]
    public void V66_AGatedLaneHitConductsTheShareOfTheStrikeNotOfTheGate()
    {
        // R4-A review S3: the V62 gate is a form rule, not a weaker strike, so a boss sitting on its gate takes only
        // what is left above it while the puddle still gets the share of the whole lane hit.
        var data = TestGameDataFactory.CreateNoCrit();
        var ungated = CastStormThroughPuddle(data);
        var (hits, lane, side) = CastStormThroughPuddle(data, (_, laneEnemy, _) =>
        {
            // A boss on the lane, 5 health above its next form (V62).
            new BossPhaseMachine(
            [
                new BossPhaseDefinition(1, "a", 1.0f, Array.Empty<string>()),
                new BossPhaseDefinition(2, "b", 0.5f, Array.Empty<string>()),
            ]).GateHealth(laneEnemy.Health!);
            laneEnemy.Health!.RestoreCurrent(255f);
        });

        Assert.Equal(5f, hits[lane.Id].Amount, precision: 3);
        Assert.Equal(ConductShare * ungated.Hits[ungated.Lane.Id].Amount, hits[side.Id].Amount, precision: 3);
    }

    [Fact]
    public void V66_ALaneThatStrikesNobodyConductsTheShareOfItsOffense()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var (hits, lane, side) = CastStormThroughPuddle(data, laneEnemy: false);

        Assert.False(hits.ContainsKey(lane.Id));
        var probe = new CombatResolver(data, new ActorRegistry(), new EventBus());
        var player = new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Attributes = new AttributesComponent(10, 4, 8, 4),
        };
        float offense = probe.ComputeOutgoingDamage(player, data.Skills["storm_crack"].BaseDamage, Normal);
        Assert.False(hits[side.Id].IsCritical);
        Assert.Equal(ConductShare * offense, hits[side.Id].Amount, precision: 3);
    }

    [Fact]
    public void R1_01_ProjectileSkillStopsAtTheFirstBlocker()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events, raycast: WallAtX(3f));
        var player = CreatePlayer(actors, data, Vector3.Zero, "thorn_burst");

        var behindWall = actors.Register(new Actor("behind", Faction.Hostile, new Vector3(5f, 0f, 0f)) { Health = new HealthComponent(200f) });
        Assert.True(caster.TryCast(player, "thorn_burst", Vector3.UnitX, actors, combat, Normal, 0.0));
        caster.Tick(0.2f, actors, combat, Normal, 0.2);
        Assert.Equal(200f, behindWall.Health!.Current);

        var inFront = actors.Register(new Actor("front", Faction.Hostile, new Vector3(2f, 0f, 0.2f)) { Health = new HealthComponent(200f) });
        caster.Tick(3f, actors, combat, Normal, 3.2);
        Assert.True(caster.TryCast(player, "thorn_burst", Vector3.UnitX, actors, combat, Normal, 3.2));
        caster.Tick(0.2f, actors, combat, Normal, 3.4);
        Assert.True(inFront.Health!.Current < 200f);
        Assert.Equal(200f, behindWall.Health.Current);
    }

    [Fact]
    public void R1_01_AreaSlamLandsBeforeAWallAndNeverHitsBehindIt()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events, raycast: WallAtX(3f));
        var telegraphs = new List<AbilityTelegraphStarted>();
        events.Subscribe<AbilityTelegraphStarted>(e => telegraphs.Add(e));
        var player = CreatePlayer(actors, data, Vector3.Zero, "basalt_stomp");

        var behindWall = actors.Register(new Actor("behind", Faction.Hostile, new Vector3(5.5f, 0f, 0f)) { Health = new HealthComponent(200f) });
        var sameSide = actors.Register(new Actor("same", Faction.Hostile, new Vector3(1f, 0f, 2f)) { Health = new HealthComponent(200f) });

        // Aimed over the wall at (4.5, 0, 0): the slam lands on the caster's side of it.
        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(4.5f, 0f, 0f)));
        Assert.True(Assert.Single(telegraphs).TargetPoint.X < 3f);
        caster.Tick(0.3f, actors, combat, Normal, 0.3);

        Assert.Equal(200f, behindWall.Health!.Current);
        Assert.True(sameSide.Health!.Current < 200f);
    }

    [Fact]
    public void R1_01_LineFissureEndsAtTheFirstBlocker()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events, raycast: WallAtX(3f));
        var struck = new List<AbilityLineStruck>();
        events.Subscribe<AbilityLineStruck>(e => struck.Add(e));
        var player = CreatePlayer(actors, data, Vector3.Zero, "ridge_fissure");

        var behindWall = actors.Register(new Actor("behind", Faction.Hostile, new Vector3(5f, 0f, 0f)) { Health = new HealthComponent(200f) });
        var inFront = actors.Register(new Actor("front", Faction.Hostile, new Vector3(2f, 0f, 0f)) { Health = new HealthComponent(200f) });

        Assert.True(caster.TryCast(player, "ridge_fissure", Vector3.UnitX, actors, combat, Normal, 0.0));
        caster.Tick(0.25f, actors, combat, Normal, 0.25);

        Assert.Equal(3f, Assert.Single(struck).RangeMeters, precision: 3);
        Assert.True(inFront.Health!.Current < 200f);
        Assert.Equal(200f, behindWall.Health!.Current);
    }

    [Fact]
    public void R1_02_TimboDartMarksAndWeakensForTheSkillDuration()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "timbo_dart");
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(4f, 0f, 0f)) { Health = new HealthComponent(200f) });

        Assert.True(caster.TryCast(player, "timbo_dart", Vector3.UnitX, actors, combat, Normal, 0.0));
        caster.Tick(0.15f, actors, combat, Normal, 0.15);

        Assert.True(enemy.Health!.Current < 200f);
        float duration = data.Skills["timbo_dart"].DurationSeconds;
        Assert.Equal(duration, Assert.Single(enemy.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.Marked).TotalDurationSeconds, precision: 3);
        Assert.Equal(duration, Assert.Single(enemy.StatusEffects.Active, fx => fx.Kind == StatusEffectKind.Weakened).TotalDurationSeconds, precision: 3);
    }

    [Fact]
    public void R1_02_WeakenedAttackerDealsLessDamage()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var combat = new CombatResolver(data, actors, new EventBus(), new Random(1));
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, Vector3.Zero)
        {
            EnemyDef = data.Enemies["rastreador"],
            Health = new HealthComponent(100f),
        });
        var player = actors.Register(new Actor("player", Faction.Player, Vector3.UnitX)
        {
            Health = new HealthComponent(500f),
            Attributes = new AttributesComponent(0, 0, 0, 0),
        });

        var normalHit = combat.Resolve(new DamageRequest(enemy.Id, player.Id, null, 40f, player.Position, Vector3.Zero), 0.0, Normal);
        enemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Weakened, 4f, 1f, "timbo_dart"));
        var weakHit = combat.Resolve(new DamageRequest(enemy.Id, player.Id, null, 40f, player.Position, Vector3.Zero), 0.0, Normal);

        Assert.Equal(normalHit.FinalDamage * TestGameDataFactory.Constant(BalanceKeys.WeakenedDamageMult), weakHit.FinalDamage, precision: 3);
        Assert.True(weakHit.FinalDamage < normalHit.FinalDamage);
    }

    [Fact]
    public void W3S1_DamageShapesHitTrainingPosts_ButMarksAndStatusesSkipThem()
    {
        // GDD_ROTEIRO_MISSOES M1: "Treinar golpes e habilidade contra troncos".
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1), (actor, d) => actor.Position + d);
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "thorn_burst", "grave_mark", "basalt_stomp", "timbo_dart");

        var post = actors.Register(new Actor("training_post", Faction.Neutral, new Vector3(2f, 0f, 0f)) { Health = new HealthComponent(600f) });
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(5f, 0f, 0f)) { Health = new HealthComponent(200f) });

        // A projectile stops on the first thing in its lane: the post in front of the enemy.
        Assert.True(caster.TryCast(player, "thorn_burst", Vector3.UnitX, actors, combat, Normal, 0.0));
        caster.Tick(0.2f, actors, combat, Normal, 0.2);
        Assert.True(post.Health!.Current < 600f, "the skill did not hit the training post");
        Assert.Equal(200f, enemy.Health!.Current);

        // A slam damages the post, but a prop is neither stunned nor pushed.
        float beforeSlam = post.Health.Current;
        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.3));
        caster.Tick(0.3f, actors, combat, Normal, 0.6);
        caster.Tick(0.1f, actors, combat, Normal, 0.7);
        Assert.True(post.Health.Current < beforeSlam);
        Assert.Empty(post.StatusEffects.Active);
        Assert.Equal(new Vector3(2f, 0f, 0f), post.Position);

        // The timbó dart wounds the post without marking or weakening it.
        float beforeDart = post.Health.Current;
        Assert.True(caster.TryCast(player, "timbo_dart", Vector3.UnitX, actors, combat, Normal, 0.7));
        caster.Tick(0.2f, actors, combat, Normal, 0.9);
        Assert.True(post.Health.Current < beforeDart);
        Assert.Empty(post.StatusEffects.Active);

        // Aimed right at the post, the mark still picks the enemy: choosing shapes never target props.
        Assert.True(caster.TryCast(player, "grave_mark", Vector3.UnitX, actors, combat, Normal, 1.0, aimWorldPoint: post.Position));
        caster.Tick(0.2f, actors, combat, Normal, 1.2);
        Assert.False(post.StatusEffects.Has(StatusEffectKind.Marked));
        Assert.True(enemy.StatusEffects.Has(StatusEffectKind.Marked));
        Assert.Null(AbilityTargeting.FindBestMarkTarget(player, actors, 3f, post.Position));
    }

    [Fact]
    public void W3S1_PropsAreStrikeTargetsOnlyForAFightingSide()
    {
        var player = new Actor("player", Faction.Player, Vector3.Zero) { Health = new HealthComponent(10f) };
        var post = new Actor("post", Faction.Neutral, Vector3.UnitX) { Health = new HealthComponent(10f) };
        var brokenPost = new Actor("broken", Faction.Neutral, Vector3.UnitX) { Health = new HealthComponent(10f) };
        var actors = new ActorRegistry();
        actors.Register(player);
        actors.Register(post);
        actors.Register(brokenPost);
        new CombatResolver(TestGameDataFactory.CreateNoCrit(), actors, new EventBus())
            .Resolve(new DamageRequest(player.Id, brokenPost.Id, null, 100f, Vector3.UnitX, Vector3.Zero), 0.0, Normal);

        Assert.True(AbilityTargeting.IsValidStrikeTarget(player.Id, Faction.Player, post));
        Assert.False(AbilityTargeting.IsValidHostileTarget(player, post));
        Assert.False(AbilityTargeting.IsValidStrikeTarget(player.Id, Faction.Player, brokenPost));
        Assert.False(AbilityTargeting.IsValidStrikeTarget(post.Id, Faction.Neutral, post));
        Assert.False(AbilityTargeting.CanReceiveStatus(post));
        Assert.True(AbilityTargeting.CanReceiveStatus(player));
    }

    [Fact]
    public void V66_AFinalAmountSkipsEveryScalingStepButTheTargetsShield()
    {
        // Guaranteed crit, a Weakened caster, a Marked armored target facing the caster: none of it touches a final amount.
        var data = TestGameDataFactory.WithConstants((BalanceKeys.CritBase, 1f), (BalanceKeys.CritMax, 1f));
        var actors = new ActorRegistry();
        var combat = new CombatResolver(data, actors, new EventBus(), new Random(1));
        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(100f),
            Attributes = new AttributesComponent(10, 0, 0, 0),
        });
        player.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Weakened, 4f, 1f, "timbo_dart"));
        var enemy = actors.Register(new Actor("casca", Faction.Hostile, new Vector3(2f, 0f, 0f))
        {
            Health = new HealthComponent(1000f),
            FrontalArmorArcCos = 0f,
            FrontalDamageMult = 0.4f,
            YawRadians = -MathF.PI / 2f, // facing the caster
        });
        enemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Marked, 4f, 1f, "mark_target"));

        var result = combat.Resolve(new DamageRequest(player.Id, enemy.Id, "storm_crack", 30f, enemy.Position, Vector3.Zero,
            AlreadyFinal: true), 0.0, Normal);
        Assert.False(result.IsCritical);
        Assert.Equal(30f, result.FinalDamage, precision: 4);

        // The conducted target's shield still soaks it.
        enemy.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Shield, 5f, 12f, "rock_shell"));
        var shielded = combat.Resolve(new DamageRequest(player.Id, enemy.Id, "storm_crack", 30f, enemy.Position, Vector3.Zero,
            AlreadyFinal: true), 0.0, Normal);
        Assert.Equal(18f, shielded.FinalDamage, precision: 4);
    }

    [Fact]
    public void DashKnockback_PushesTargetsAwayFromTheLanding_NeverIntoTheCaster()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1), (actor, d) => actor.Position + d);
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "jaguar_pounce");
        float range = data.Skills["jaguar_pounce"].RangeMeters;
        var landing = new Vector3(range, 0f, 0f);

        var passed = actors.Register(new Actor("passed", Faction.Hostile, landing - new Vector3(1.2f, 0f, 0f)) { Health = new HealthComponent(500f) });
        var ahead = actors.Register(new Actor("ahead", Faction.Hostile, landing + new Vector3(1.0f, 0f, 0f)) { Health = new HealthComponent(500f) });
        var underfoot = actors.Register(new Actor("underfoot", Faction.Hostile, landing) { Health = new HealthComponent(500f) });

        Assert.True(caster.TryCast(player, "jaguar_pounce", Vector3.UnitX, actors, combat, Normal, 0.0, aimWorldPoint: landing));
        caster.Tick(0.1f, actors, combat, Normal, 0.1);

        Assert.Equal(landing.X, player.Position.X, precision: 3);
        Assert.True(passed.Health!.Current < 500f && ahead.Health!.Current < 500f && underfoot.Health!.Current < 500f);
        // The enemy the dash went past is thrown back along the path, away from the caster.
        Assert.True(passed.Position.X < landing.X - 1.2f, $"passed enemy ended at {passed.Position}");
        Assert.True(ahead.Position.X > landing.X + 1.0f);
        // One standing on the landing point is pushed off the dash line, sideways.
        Assert.Equal(landing.X, underfoot.Position.X, precision: 3);
        Assert.True(MathF.Abs(underfoot.Position.Z) > 1f);
    }

    [Fact]
    public void R1_09_HitResolutionSurvivesActorsRegisteredDuringDamageEvents()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "basalt_stomp");
        var a = actors.Register(new Actor("a", Faction.Hostile, new Vector3(1f, 0f, 0f)) { Health = new HealthComponent(200f) });
        var b = actors.Register(new Actor("b", Faction.Hostile, new Vector3(-1f, 0f, 0f)) { Health = new HealthComponent(200f) });

        // A reinforcement spawned by a hit handler must neither break the loop nor be struck by this cast.
        Actor? reinforcement = null;
        events.Subscribe<DamageApplied>(_ =>
            reinforcement ??= actors.Register(new Actor("add", Faction.Hostile, Vector3.Zero) { Health = new HealthComponent(200f) }));

        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitX, actors, combat, Normal, 0.0));
        caster.Tick(0.3f, actors, combat, Normal, 0.3);

        Assert.True(a.Health!.Current < 200f && b.Health!.Current < 200f);
        Assert.NotNull(reinforcement);
        Assert.Equal(200f, reinforcement!.Health!.Current);
    }

    [Fact]
    public void R1_19_StrongestSlowWinsAndTheFloorHolds()
    {
        float floor = TestGameDataFactory.Constant(BalanceKeys.SlowMoveSpeedFloor);
        var effects = new StatusEffectsComponent();
        Assert.Equal(1f, effects.GetMoveSpeedMultiplier(floor));

        effects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Slow, 1f, 0.45f, "flood_mire"));
        effects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Slow, 1f, 0.55f, "blinding_mist"));
        Assert.Equal(0.45f, effects.GetMoveSpeedMultiplier(floor), precision: 4); // not 0.55 · 0.45

        effects.RefreshOrAdd(new ActiveStatusEffect(StatusEffectKind.Slow, 1f, 0.95f, "test"));
        Assert.Equal(floor, effects.GetMoveSpeedMultiplier(floor), precision: 4);
    }

    [Fact]
    public void R4_15_KnockbackMovesTargetsThroughTheMovementOwnerAndPublishesTheDisplacement()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new ActorRegistry();
        var events = new EventBus();
        // A wall at x = 3 stops the push, as KinematicController would.
        var combat = new CombatResolver(data, actors, events, new Random(1),
            (actor, d) => new Vector3(MathF.Min(actor.Position.X + d.X, 3f), actor.Position.Y, actor.Position.Z + d.Z));
        var pushes = new List<KnockbackApplied>();
        events.Subscribe<KnockbackApplied>(e => pushes.Add(e));

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(100f),
            Attributes = new AttributesComponent(0, 0, 0, 0),
        });
        var enemy = actors.Register(new Actor("rastreador", Faction.Hostile, new Vector3(2f, 0f, 0f)) { Health = new HealthComponent(500f) });
        var post = actors.Register(new Actor("post", Faction.Neutral, new Vector3(0f, 0f, 2f)) { Health = new HealthComponent(500f) });

        combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 5f, enemy.Position, new Vector3(2f, 0f, 0f)), 0.0, Normal);
        Assert.Equal(new Vector3(3f, 0f, 0f), enemy.Position);
        var push = Assert.Single(pushes);
        Assert.Equal(enemy.Id, push.Target);
        Assert.Equal(new Vector3(1f, 0f, 0f), push.Displacement);

        // Static props never move; a killing blow does not push the corpse.
        combat.Resolve(new DamageRequest(player.Id, post.Id, null, 5f, post.Position, new Vector3(2f, 0f, 0f)), 0.0, Normal);
        Assert.Equal(new Vector3(0f, 0f, 2f), post.Position);
        enemy.Position = Vector3.Zero;
        combat.Resolve(new DamageRequest(player.Id, enemy.Id, null, 10_000f, enemy.Position, new Vector3(2f, 0f, 0f)), 0.0, Normal);
        Assert.Equal(Vector3.Zero, enemy.Position);
        Assert.Single(pushes);
    }

    [Fact]
    public void R1_10_SkillEffectsFailFastOnUnknownOrMissingKeys()
    {
        static SkillDefinition Slam(string json) => new("test_bad", "stone", "Teste", "Teste", "active", "skill_tree",
            1f, 1f, 10f, 4f, 3f, 0f, json, null, null, null);
        var registry = AbilityRegistry.CreateDefault();

        string[] invalid =
        [
            """{"behavior":"area_slam","windup":0.3,"active_s":0.1,"recovery_s":0.3,"knockback_m":2,"ignore_frontal_armor":true}""",
            """{"windup_s":0.3,"active_s":0.1,"recovery_s":0.3,"knockback_m":2,"ignore_frontal_armor":true}""",
            """{"behavior":"area_smash","windup_s":0.3,"active_s":0.1,"recovery_s":0.3}""",
            """{"behavior":"area_slam","windup_s":0.3,"active_s":0.1,"recovery_s":0.3,"ignore_frontal_armor":true}""",
            """{"behavior":"area_slam" """,
        ];
        foreach (string json in invalid)
        {
            var data = TestGameDataFactory.WithExtraSkills(Slam(json));
            Assert.Throws<ContentValidationException>(() =>
                new AbilityCaster(data, registry, new EventBus(), validationMode: ContentValidationMode.Strict));
        }

        var badPassive = TestGameDataFactory.WithExtraSkills(new SkillDefinition("test_bad_passive", "stone", "Teste", "Teste",
            "passive", "village_mastery", 0f, 0f, 0f, 0f, 0f, 0f, """{"bonus_dmg_mult":1.2}""", null, null, null));
        Assert.Throws<ContentValidationException>(() =>
            new AbilityCaster(badPassive, registry, new EventBus(), validationMode: ContentValidationMode.Strict));

        // Release behaviour: the broken skill is logged and disabled, every other skill keeps working.
        var lenientData = TestGameDataFactory.WithExtraSkills(Slam(invalid[0]));
        var lenient = new AbilityCaster(lenientData, registry, new EventBus(), validationMode: ContentValidationMode.Lenient);
        Assert.Equal(["test_bad"], lenient.Catalog.DisabledSkillIds);
        Assert.False(lenient.TryGetCastDefinition("test_bad", out _));
        Assert.True(lenient.TryGetCastDefinition("basalt_stomp", out var stomp));
        Assert.Equal(new AreaSlamParameters(new AbilityTimeline(0.22f, 0.10f, 0.32f), 2.4f, true, 0.5f), stomp.Parameters);
    }

    [Fact]
    public void R2_CanCastChecksReadinessWithoutSpendingSap()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var player = actors.Register(new Actor("player", Faction.Player, Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(100f),
            Sap = new SapPoolComponent(30f),
            Attributes = new AttributesComponent(5, 5, 5, 5),
            Abilities = new AbilitySetComponent(),
        });

        Assert.False(caster.CanCast(player, "basalt_stomp"));

        player.Abilities!.Unlock("basalt_stomp");
        Assert.False(caster.CanCast(player, "basalt_stomp"));

        player.Abilities.EquipToSlot(0, "basalt_stomp");
        Assert.True(caster.CanCast(player, "basalt_stomp"));
        Assert.Equal(30f, player.Sap!.Current, precision: 3);

        player.StatusEffects.Add(new ActiveStatusEffect(StatusEffectKind.Stun, 1f, 1f));
        Assert.False(caster.CanCast(player, "basalt_stomp"));
        player.StatusEffects.Tick(1.5f, player.Health, player.Sap);
        Assert.True(caster.CanCast(player, "basalt_stomp"));

        Assert.True(caster.TryCast(player, "basalt_stomp", Vector3.UnitZ, actors, combat, Normal, 0.0));
        Assert.False(caster.CanCast(player, "basalt_stomp"));
    }

    [Fact]
    public void R1_12_AbilityCasterTicksCooldownsAndSapRegeneration()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new ActorRegistry();
        var events = new EventBus();
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);
        var player = CreatePlayer(actors, data, Vector3.Zero, "rock_shell");

        Assert.True(caster.TryCast(player, "rock_shell", Vector3.UnitZ, actors, combat, Normal, 0.0));
        float afterCast = player.Sap!.Current;

        // The regen pause (sap_regen_delay_s = 0.5 s) elapses first, then r0 + r1 · ESP per second.
        caster.Tick(0.5f, actors, combat, Normal, 0.5);
        Assert.Equal(afterCast, player.Sap.Current, precision: 3);
        caster.Tick(1.0f, actors, combat, Normal, 1.5);

        float regen = TestGameDataFactory.Constant(BalanceKeys.SapRegenBase) +
                      TestGameDataFactory.Constant(BalanceKeys.SapRegenPerSpirit) * player.Attributes!.TotalSpirit;
        Assert.Equal(afterCast + regen, player.Sap.Current, precision: 3);
        Assert.Equal(8f - 1.5f, player.Abilities!.GetCooldownRemaining("rock_shell"), precision: 3);
    }

    [Fact]
    public void R1_12_DerivedStatsFollowTheD11Formulas()
    {
        var data = TestGameDataFactory.CreateDefault();
        var stats = DerivedStats.FromData(data);
        var stone = data.Classes["stone_warden"];
        var attrs = new AttributesComponent(stone.BaseStrength, stone.BaseDexterity, stone.BaseVitality, stone.BaseSpirit);

        Assert.Equal(120f + 10f * 8, stats.MaxHealth(stone, attrs), precision: 3);
        Assert.Equal(60f + 5f * 4, stats.MaxSap(stone, attrs), precision: 3);
        Assert.Equal(4.0f + 0.2f * 4, stats.SapRegenPerSecond(attrs), precision: 3);
        Assert.Equal(8f + 0.5f * 8, stats.Defense(8f, attrs), precision: 3);
        Assert.Equal(0.5f * stone.BaseStrength, stats.StrengthAttackBonus(attrs), precision: 3);
        Assert.Equal(50f + 2.0f * stone.BaseVitality, stats.ShieldAmount(50f, attrs, 1f), precision: 3);
        Assert.Equal(0f, stats.Defense(-50f, attrs));
    }

    [Fact]
    public void CursorRelativeTargeting_ClampsAreaDashLineAndMarkToAimPoint()
    {
        var origin = Vector3.Zero;
        var nearAim = new Vector3(2.5f, 0f, 0f);
        var farAim = new Vector3(12f, 0f, 0f);

        Assert.Equal(nearAim, AbilityTargeting.ResolveTargetPoint(origin, nearAim, maxRangeMeters: 5.0f));
        Assert.Equal(new Vector3(5.0f, 0f, 0f), AbilityTargeting.ResolveTargetPoint(origin, farAim, maxRangeMeters: 5.0f));
        Assert.Equal(origin, AbilityTargeting.ResolveTargetPoint(origin, nearAim, maxRangeMeters: 0f));

        Assert.Equal(2.5f, AbilityTargeting.ResolveRelativeRange(origin, nearAim, 1.2f, 5.0f), precision: 3);
        Assert.Equal(1.2f, AbilityTargeting.ResolveRelativeRange(origin, new Vector3(0.3f, 0f, 0f), 1.2f, 5.0f), precision: 3);
        Assert.Equal(5.0f, AbilityTargeting.ResolveRelativeRange(origin, farAim, 1.2f, 5.0f), precision: 3);
        Assert.Equal(5.0f, AbilityTargeting.ResolveRelativeRange(origin, null, 1.2f, 5.0f), precision: 3);

        var dashSkill = new SkillDefinition("test_dash", "animals", "Bote", "Teste", "active", "skill_tree",
            10f, 2f, 20f, 6.0f, 1.5f, 0f,
            """{"behavior":"dash_strike","windup_s":0.01,"active_s":0.05,"recovery_s":0.05,"knockback_m":2.0}""", null, null, null);
        var markSkill = new SkillDefinition("test_mark", "animals", "Marca", "Teste", "active", "skill_tree",
            5f, 2f, 0f, 8.0f, 0f, 4f,
            """{"behavior":"mark_target","windup_s":0.01,"active_s":0.05,"recovery_s":0.05}""", null, null, null);
        var data = TestGameDataFactory.WithExtraSkills(dashSkill, markSkill);
        var actors = new ActorRegistry();
        var events = new EventBus();
        var dashStrikes = new List<AbilityDashStruck>();
        using var dashSubscription = events.Subscribe<AbilityDashStruck>(e => dashStrikes.Add(e));
        var combat = new CombatResolver(data, actors, events, new Random(1));
        var caster = new AbilityCaster(data, AbilityRegistry.CreateDefault(), events);

        var player = CreatePlayer(actors, data, Vector3.Zero, "test_dash", "test_mark");
        var closeEnemy = actors.Register(new Actor("close", Faction.Hostile, new Vector3(2.4f, 0f, 0f)) { Health = new HealthComponent(200f) });
        var aimedEnemy = actors.Register(new Actor("aimed", Faction.Hostile, new Vector3(0f, 0f, 5.5f)) { Health = new HealthComponent(200f) });

        // MarkTarget aimed near aimedEnemy (5.5m) marks aimedEnemy instead of closer enemy (2.4m)
        Assert.True(caster.TryCast(player, "test_mark", Vector3.UnitZ, actors, combat, Normal, 0.0, aimWorldPoint: new Vector3(0.2f, 0f, 5.4f)));
        caster.Tick(0.2f, actors, combat, Normal, 0.2);
        Assert.True(aimedEnemy.StatusEffects.Has(StatusEffectKind.Marked));
        Assert.False(closeEnemy.StatusEffects.Has(StatusEffectKind.Marked));

        // DashStrike aimed at closeEnemy (2.4m) lands at ~2.4m instead of overshooting to 6.0m
        Assert.True(caster.TryCast(player, "test_dash", Vector3.UnitX, actors, combat, Normal, 0.5, aimWorldPoint: closeEnemy.Position));
        caster.Tick(0.2f, actors, combat, Normal, 0.7);
        Assert.Equal(2.4f, player.Position.X, precision: 2);
        Assert.True(closeEnemy.Health!.Current < 200f);
        var dashStrike = Assert.Single(dashStrikes);
        Assert.Contains(closeEnemy.Position, dashStrike.HitPoints);
    }

    private static Actor CreatePlayer(ActorRegistry actors, GameDataSet data, Vector3 position, params string[] equippedSkills)
    {
        var player = actors.Register(new Actor("player", Faction.Player, position)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new HealthComponent(140f),
            Sap = new SapPoolComponent(100f),
            Attributes = new AttributesComponent(10, 4, 8, 4),
            Abilities = new AbilitySetComponent(),
        });
        for (int i = 0; i < equippedSkills.Length; i++)
        {
            player.Abilities!.Unlock(equippedSkills[i]);
            player.Abilities.EquipToSlot(i, equippedSkills[i]);
        }
        return player;
    }

    /// <summary>A static wall on the plane x = <paramref name="wallX"/> (stands in for GridRaycaster).</summary>
    private static StrikeRaycast WallAtX(float wallX) => (Vector3 from, Vector3 to, out float hitFraction) =>
    {
        hitFraction = 0f;
        if ((from.X - wallX) * (to.X - wallX) >= 0f)
            return false;
        hitFraction = (wallX - from.X) / (to.X - from.X);
        return true;
    };

    private sealed class FixedRandom(double value) : Random
    {
        public override double NextDouble() => value;
    }
}
