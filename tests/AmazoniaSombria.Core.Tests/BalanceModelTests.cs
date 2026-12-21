using AmazoniaSombria.Core.Balance;
using AmazoniaSombria.Core.Definitions;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

public sealed class BalanceModelTests
{
    [Theory]
    [InlineData(1, 1, "I")]
    [InlineData(2, 1, "I")]
    [InlineData(3, 2, "II")]
    [InlineData(4, 2, "II")]
    [InlineData(5, 3, "III")]
    [InlineData(6, 3, "III")]
    [InlineData(7, 4, "IV")]
    [InlineData(8, 4, "IV")]
    [InlineData(9, 5, "V")]
    [InlineData(10, 5, "V")]
    [InlineData(15, 5, "V")]
    public void TierMapping_MapsGrauToExpectedEscalaoAndRoman(int level, int expectedTier, string expectedRoman)
    {
        int tier = TierMapping.ExpectedTierForLevel(level);
        Assert.Equal(expectedTier, tier);
        Assert.Equal(expectedRoman, TierMapping.ToRoman(tier));
    }

    [Fact]
    public void EquipmentBudgetModel_MonotonicInTierAndRespectsSlotWeights()
    {
        for (int t = 1; t < 5; t++)
        {
            Assert.True(
                EquipmentBudgetModel.ComputeTargetBudget(t + 1, "weapon", "common") >
                EquipmentBudgetModel.ComputeTargetBudget(t, "weapon", "common"));
        }

        Assert.True(
            EquipmentBudgetModel.ComputeTargetBudget(3, "weapon", "rare") >
            EquipmentBudgetModel.ComputeTargetBudget(3, "outfit", "rare"));
        Assert.True(
            EquipmentBudgetModel.ComputeTargetBudget(3, "outfit", "rare") >
            EquipmentBudgetModel.ComputeTargetBudget(3, "talisman", "rare"));
    }

    [Fact]
    public void SkillDamageEstimator_MatchesCombatResolverOffenseFormula()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        float powerDivisor = data.GetConstant(BalanceKeys.PowerDivisor);

        float est = SkillDamageEstimator.EstimateActiveSkillDamage(
            baseDamage: 30f,
            equipAttackPower: 10f,
            classPower: 25f,
            damageMult: 1.2f,
            powerDivisor: powerDivisor,
            strengthAttackBonus: 5f);

        float expected = (30f + 10f + 5f) * 1.2f * (1f + 25f / powerDivisor);
        Assert.Equal(expected, est, precision: 4);
    }

    [Fact]
    public void CombatBalanceSimulator_IsDeterministicAndMonotonicInLevelAndTier()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var path = data.Classes["stone_warden"];

        var low = CombatBalanceSimulator.BuildAnchorPlayer(path, level: 1, tier: 1, data);
        var high = CombatBalanceSimulator.BuildAnchorPlayer(path, level: 10, tier: 5, data);

        Assert.True(high.MaxHealth > low.MaxHealth);
        Assert.True(high.EffectiveHealth >= low.EffectiveHealth);
        Assert.True(high.PlayerDps > low.PlayerDps);

        var low2 = CombatBalanceSimulator.BuildAnchorPlayer(path, level: 1, tier: 1, data);
        Assert.Equal(low, low2);
    }

    [Fact]
    public void DerivedStats_MaxHealthGrowsAutomaticallyWithLevelEvenWithoutVitalityInvestment()
    {
        var data = TestGameDataFactory.CreateDefault();
        var derived = Core.Actors.DerivedStats.FromData(data);
        var path = data.Classes["stone_warden"];
        var attrs = new Core.Actors.AttributesComponent(path.BaseStrength, path.BaseDexterity, path.BaseVitality, path.BaseSpirit);

        float hpLv1 = derived.MaxHealth(path, attrs, level: 1);
        float hpLv5 = derived.MaxHealth(path, attrs, level: 5);
        float hpLv10 = derived.MaxHealth(path, attrs, level: 10);

        float perLevel = data.GetConstant(BalanceKeys.HealthPerLevel);
        Assert.True(perLevel > 0f);
        Assert.Equal(hpLv1 + 4f * perLevel, hpLv5, precision: 3);
        Assert.Equal(hpLv1 + 9f * perLevel, hpLv10, precision: 3);
    }

    [Fact]
    public void CombatResolver_PlayerAttackBreaksInvisibilityAndScalesDamageMultPostEquipAttack()
    {
        var data = TestGameDataFactory.CreateNoCrit();
        var actors = new Core.Actors.ActorRegistry();
        var events = new Core.Events.EventBus();
        var combat = new Core.Combat.CombatResolver(data, actors, events, new Random(1));

        var player = actors.Register(new Core.Actors.Actor("player", Core.Actors.Faction.Player, Microsoft.Xna.Framework.Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new Core.Actors.HealthComponent(150f),
            Attributes = new Core.Actors.AttributesComponent(6, 10, 6, 4),
        });
        player.StatusEffects.Add(new Core.Actors.ActiveStatusEffect(Core.Actors.StatusEffectKind.Invisible, 5f, 1f, "ash_veil"));
        var enemy = actors.Register(new Core.Actors.Actor("enemy", Core.Actors.Faction.Hostile, new Microsoft.Xna.Framework.Vector3(2f, 0f, 0f))
        {
            Health = new Core.Actors.HealthComponent(500f),
        });

        var req = new Core.Combat.DamageRequest(
            player.Id, enemy.Id, "whisper_blade", 20f, enemy.Position, Microsoft.Xna.Framework.Vector3.Zero,
            SkillDamageMultiplier: 1.25f);
        var res = combat.Resolve(req, 0.0, TestGameDataFactory.StandardDifficulty, attackerEquipAttackPower: 20f);

        Assert.True(res.Applied);
        Assert.False(player.StatusEffects.Has(Core.Actors.StatusEffectKind.Invisible));

        // Verify DamageMult multiplied (base + equipAtk + strAtk), not only base:
        float strAtk = 6f * data.GetConstant(BalanceKeys.AttackPowerPerStrength);
        float pow = player.Attributes!.ComputeClassPower(player.ClassDef!);
        float expected = (20f + 20f + strAtk) * 1.25f * (1f + pow / data.GetConstant(BalanceKeys.PowerDivisor));
        Assert.Equal(expected, res.FinalDamage, precision: 3);
    }

    [Fact]
    public void AbilityBehaviors_SelfShieldRefreshesInsteadOfStacking()
    {
        var data = TestGameDataFactory.CreateDefault();
        var actors = new Core.Actors.ActorRegistry();
        var events = new Core.Events.EventBus();
        var combat = new Core.Combat.CombatResolver(data, actors, events, new Random(1));
        var caster = new Core.Abilities.AbilityCaster(data, Core.Abilities.AbilityRegistry.CreateDefault(), events);

        var player = actors.Register(new Core.Actors.Actor("player", Core.Actors.Faction.Player, Microsoft.Xna.Framework.Vector3.Zero)
        {
            ClassDef = data.Classes["stone_warden"],
            Health = new Core.Actors.HealthComponent(200f),
            Sap = new Core.Actors.SapPoolComponent(200f),
            Attributes = new Core.Actors.AttributesComponent(8, 4, 8, 4),
            Abilities = new Core.Actors.AbilitySetComponent(),
        });
        player.Abilities!.Unlock("rock_shell");
        player.Abilities.EquipToSlot(0, "rock_shell");

        Assert.True(caster.TryCast(player, "rock_shell", Microsoft.Xna.Framework.Vector3.UnitZ, actors, combat, TestGameDataFactory.StandardDifficulty, 0.0));
        caster.Tick(0.5f, actors, combat, TestGameDataFactory.StandardDifficulty, 0.5);
        float firstShield = player.StatusEffects.Active.Single(e => e.Kind == Core.Actors.StatusEffectKind.Shield).Magnitude;

        // Clear cooldown and cast again while shield is still active -> must refresh, not add a second shield.
        player.Abilities.TickCooldowns(20f);
        Assert.True(caster.TryCast(player, "rock_shell", Microsoft.Xna.Framework.Vector3.UnitZ, actors, combat, TestGameDataFactory.StandardDifficulty, 1.0));
        caster.Tick(0.5f, actors, combat, TestGameDataFactory.StandardDifficulty, 1.5);

        var activeShields = player.StatusEffects.Active.Where(e => e.Kind == Core.Actors.StatusEffectKind.Shield).ToList();
        Assert.Single(activeShields);
        Assert.Equal(firstShield, activeShields[0].Magnitude, precision: 3);
    }

    [Fact]
    public void DurabilityRules_RepairScrollRepairsPartiallyDamagedGear()
    {
        var data = TestGameDataFactory.CreateDefault();
        var events = new Core.Events.EventBus();
        var bag = new Core.Inventory.Bag();
        var equipment = new Core.Inventory.Equipment();

        bag.TryAdd(data.Items["itauba_club"], 1);
        bag.TryAdd(data.Items["repair_scroll"], 1);
        Assert.True(equipment.TryEquipFromBag(bag, 0, data, "stone_warden"));

        // Degrade weapon partially (100 -> 75, not broken).
        Core.Inventory.DurabilityRules.DegradeAllOnDeath(equipment, bag, data, TestGameDataFactory.StandardDifficulty, events, 1);
        Assert.Equal(75, equipment.Get(Core.Inventory.EquipmentSlot.Weapon)!.CurrentDurability);

        bool repaired = Core.Inventory.DurabilityRules.TryRepairWithScroll(
            bag, equipment, data, "repair_scroll", events: events);
        Assert.True(repaired);
        Assert.Equal(100, equipment.Get(Core.Inventory.EquipmentSlot.Weapon)!.CurrentDurability);
        Assert.Equal(0, bag.CountOf("repair_scroll"));
    }

    [Fact]
    public void DerivedStats_AttackSpeedMultiplierScalesWithDexterityWeaponAndPassivesAndRespectsCap()
    {
        var data = TestGameDataFactory.CreateDefault();
        var stats = Core.Actors.DerivedStats.FromData(data);
        var attrs = new Core.Actors.AttributesComponent(5, 20, 5, 5);

        // 1 + 20 * 0.005 (0.10) + 0.25 weapon + 0.30 passives = 1.65x
        float mult = stats.AttackSpeedMultiplier(attrs, weaponAttackSpeedBonus: 0.25f, passiveAttackSpeedBonus: 0.30f);
        Assert.Equal(1.65f, mult, precision: 3);

        // Cooldown scales inversely with attack speed multiplier
        float baseCd = data.GetConstant(BalanceKeys.BasicAttackCooldownSeconds);
        float scaledCd = Core.Actors.DerivedStats.ScaledAttackDuration(baseCd, mult);
        Assert.Equal(baseCd / 1.65f, scaledCd, precision: 4);

        // Cap at max_attack_speed_mult (2.0x)
        float capped = stats.AttackSpeedMultiplier(attrs, weaponAttackSpeedBonus: 1.5f, passiveAttackSpeedBonus: 1.0f);
        Assert.Equal(data.GetConstant(BalanceKeys.MaxAttackSpeedMult), capped, precision: 3);
    }

    [Fact]
    public void WeaponCombatProfile_ReadsAttackSpeedBonusFromEffectJson()
    {
        var data = TestGameDataFactory.CreateDefault();
        float meleeDefault = data.GetConstant(BalanceKeys.BasicAttackRangeMeters);

        var fastMelee = data.Items["itauba_club"] with
        {
            Id = "test_fast_blade",
            EffectJson = "{\"vfx_profile\":\"obsidian_blade\",\"hit_weight\":\"light\",\"attack_speed_bonus\":0.15}",
        };
        var plainMelee = fastMelee with { Id = "test_plain_club", EffectJson = "{\"vfx_profile\":\"heavy_club\",\"hit_weight\":\"heavy\"}" };

        var fastProfile = Core.Combat.WeaponCombatProfile.Resolve(fastMelee, data, meleeDefault);
        var plainProfile = Core.Combat.WeaponCombatProfile.Resolve(plainMelee, data, meleeDefault);

        Assert.Equal(0.15f, fastProfile.AttackSpeedBonus, precision: 3);
        Assert.Equal(0f, plainProfile.AttackSpeedBonus, precision: 3);
        Assert.Equal(0.15f, Core.Combat.WeaponCombatProfile.ReadAttackSpeedBonus(fastMelee), precision: 3);
    }
}
