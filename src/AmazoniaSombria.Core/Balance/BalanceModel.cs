using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Balance;

/// <summary>
/// Maps character Graus (1..15) and progression tiers (Escalao I..V).
/// Single source of truth for tier labels and expected tier per level.
/// </summary>
public static class TierMapping
{
    public const int MinTier = 1;
    public const int MaxTier = 5;

    /// <summary>
    /// Expected equipment/zone Escalao for a character Grau:
    /// 1-2 -> I, 3-4 -> II, 5-6 -> III, 7-8 -> IV, 9-15 -> V.
    /// </summary>
    public static int ExpectedTierForLevel(int level) => level switch
    {
        <= 2 => 1,
        <= 4 => 2,
        <= 6 => 3,
        <= 8 => 4,
        _ => 5,
    };

    /// <summary>Converts a tier (1..5) to its Roman numeral label ("I".."V").</summary>
    public static string ToRoman(int tier) => Math.Clamp(tier, MinTier, MaxTier) switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        4 => "IV",
        _ => "V",
    };
}

/// <summary>
/// Parametric Power Budget model for equipment items (Tier x Slot x Rarity).
/// </summary>
public static class EquipmentBudgetModel
{
    public const float AttackPowerWeight = 1.0f;
    public const float DefenseWeight = 1.0f;
    public const float AttributePointWeight = 2.5f;

    public static float BaseBudget(int tier) => Math.Clamp(tier, TierMapping.MinTier, TierMapping.MaxTier) switch
    {
        1 => 16.0f,
        2 => 24.0f,
        3 => 34.0f,
        4 => 46.0f,
        _ => 60.0f,
    };

    public static float SlotMultiplier(string? slot) => slot switch
    {
        "weapon" => 1.00f,
        "outfit" => 0.90f,
        "talisman" => 0.65f,
        _ => 0.0f,
    };

    public static float RarityMultiplier(string? rarity) => rarity switch
    {
        "common" => 1.00f,
        "rare" => 1.15f,
        "relic" => 1.25f,
        _ => 1.00f,
    };

    /// <summary>Target Power Budget for a given (tier, slot, rarity) tuple.</summary>
    public static float ComputeTargetBudget(int tier, string? slot, string? rarity) =>
        BaseBudget(tier) * SlotMultiplier(slot) * RarityMultiplier(rarity);

    /// <summary>Actual Power Budget consumed by an item's stat bonuses.</summary>
    public static float ComputeActualBudget(ItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        int totalAttrs = item.BonusStrength + item.BonusDexterity + item.BonusVitality + item.BonusSpirit;
        return item.BonusAttackPower * AttackPowerWeight
             + item.BonusDefense * DefenseWeight
             + totalAttrs * AttributePointWeight;
    }
}

/// <summary>
/// Pure damage estimator for active skills using the exact D11 offensive formula from CombatResolver.
/// Shared by the headless balance simulator and UI skill tooltips.
/// </summary>
public static class SkillDamageEstimator
{
    public static float EstimateActiveSkillDamage(
        SkillDefinition skill,
        float equipAttackPower,
        float classPower,
        float damageMult,
        GameDataSet data,
        float strengthAttackBonus = 0f)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(data);
        return EstimateActiveSkillDamage(
            skill.BaseDamage,
            equipAttackPower,
            classPower,
            damageMult,
            data.GetConstant(BalanceKeys.PowerDivisor),
            strengthAttackBonus);
    }

    public static float EstimateActiveSkillDamage(
        float baseDamage,
        float equipAttackPower,
        float classPower,
        float damageMult,
        float powerDivisor,
        float strengthAttackBonus = 0f)
    {
        if (baseDamage <= 0f)
            return 0f;
        return (baseDamage + equipAttackPower + strengthAttackBonus) * damageMult * (1f + classPower / MathF.Max(1f, powerDivisor));
    }
}

public readonly record struct AnchorBuildSummary(
    string ClassId,
    int Level,
    int Tier,
    float MaxHealth,
    float EffectiveHealth,
    float MaxSap,
    float SapRegenPerSec,
    float ClassPower,
    float EquipAttackPower,
    float EquipDefense,
    float CritChance,
    float PlayerDps);

public readonly record struct CombatMatchupReport(
    string ClassId,
    string EnemyId,
    string DifficultyId,
    int PlayerLevel,
    int PlayerTier,
    int EnemyTier,
    float TtkSeconds,
    float HitsToDie,
    float PlayerDps,
    float PlayerEhp,
    float EnemyMaxHp,
    float EnemyAttackDamage);

/// <summary>
/// Deterministic headless combat balance simulator using the real Core formulas
/// (DerivedStats, PassiveModifiers, CombatResolver offense/defense math).
/// </summary>
public static class CombatBalanceSimulator
{
    private const float TacticalUptimeFactor = 0.65f;
    private const float ArmoredEnemyEffectiveMult = 0.78f;

    public static AnchorBuildSummary BuildAnchorPlayer(
        ClassDefinition path,
        int level,
        int tier,
        GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(data);

        int clampedLevel = Math.Clamp(level, 1, 15);
        int clampedTier = Math.Clamp(tier, TierMapping.MinTier, TierMapping.MaxTier);

        var derived = DerivedStats.FromData(data);
        float powerDivisor = data.GetConstant(BalanceKeys.PowerDivisor);
        float critBase = data.GetConstant(BalanceKeys.CritBase);
        float critPerDex = data.GetConstant(BalanceKeys.CritPerDexterity);
        float critMax = data.GetConstant(BalanceKeys.CritMax);
        float critMult = data.GetConstant(BalanceKeys.CritMultiplier);
        float defenseConstant = data.GetConstant(BalanceKeys.DefenseConstant);
        float basicDamage = data.GetConstant(BalanceKeys.BasicAttackDamage);
        float basicCooldown = data.GetConstant(BalanceKeys.BasicAttackCooldownSeconds);

        // Equip best available weapon (matching path & combat_range of starting weapon), outfit and talisman <= tier.
        string preferredRange = path.StartingWeaponId is not null && data.Items.TryGetValue(path.StartingWeaponId, out var startWep)
            ? startWep.CombatRange ?? "melee"
            : "melee";

        var weapon = SelectBestEquipment(data.Items.Values, "weapon", clampedTier, path.Id, preferredRange);
        var outfit = SelectBestEquipment(data.Items.Values, "outfit", clampedTier, null, null);
        var talisman = SelectBestEquipment(data.Items.Values, "talisman", clampedTier, null, null);

        int eqStr = (weapon?.BonusStrength ?? 0) + (outfit?.BonusStrength ?? 0) + (talisman?.BonusStrength ?? 0);
        int eqDex = (weapon?.BonusDexterity ?? 0) + (outfit?.BonusDexterity ?? 0) + (talisman?.BonusDexterity ?? 0);
        int eqVit = (weapon?.BonusVitality ?? 0) + (outfit?.BonusVitality ?? 0) + (talisman?.BonusVitality ?? 0);
        int eqSpi = (weapon?.BonusSpirit ?? 0) + (outfit?.BonusSpirit ?? 0) + (talisman?.BonusSpirit ?? 0);
        float eqAtk = (weapon?.BonusAttackPower ?? 0f) + (outfit?.BonusAttackPower ?? 0f) + (talisman?.BonusAttackPower ?? 0f);
        float eqDef = (weapon?.BonusDefense ?? 0f) + (outfit?.BonusDefense ?? 0f) + (talisman?.BonusDefense ?? 0f);

        // Distribute 2 attribute points per level gained: 70% into primary POW stat(s), 30% into Vitality/Spirit.
        int totalAttrPts = Math.Max(0, clampedLevel - 1) * 2;
        int powPts = (int)MathF.Round(totalAttrPts * 0.70f);
        int supportPts = totalAttrPts - powPts;
        int addVit = (int)MathF.Ceiling(supportPts * 0.65f);
        int addSpi = supportPts - addVit;

        float wSum = path.PowerWeightStrength + path.PowerWeightDexterity + path.PowerWeightVitality + path.PowerWeightSpirit;
        int addStr = wSum > 0f ? (int)MathF.Round(powPts * (path.PowerWeightStrength / wSum)) : 0;
        int addDex = wSum > 0f ? (int)MathF.Round(powPts * (path.PowerWeightDexterity / wSum)) : 0;
        addVit += wSum > 0f ? (int)MathF.Round(powPts * (path.PowerWeightVitality / wSum)) : 0;
        addSpi += wSum > 0f ? (int)MathF.Round(powPts * (path.PowerWeightSpirit / wSum)) : 0;

        var attrs = new AttributesComponent(
            path.BaseStrength + addStr,
            path.BaseDexterity + addDex,
            path.BaseVitality + addVit,
            path.BaseSpirit + addSpi)
        {
            BonusStrength = eqStr,
            BonusDexterity = eqDex,
            BonusVitality = eqVit,
            BonusSpirit = eqSpi,
        };

        float maxHp = derived.MaxHealth(path, attrs, clampedLevel);
        float maxSap = derived.MaxSap(path, attrs);
        float sapRegen = derived.SapRegenPerSecond(attrs);
        float totalDef = derived.Defense(eqDef, attrs);
        float ehp = maxHp * ((defenseConstant + totalDef) / MathF.Max(1f, defenseConstant));
        float pow = attrs.ComputeClassPower(path);
        float critChance = MathF.Min(critMax, critBase + critPerDex * attrs.TotalDexterity);
        float avgCritMult = 1f + critChance * (critMult - 1f);

        // Unlock skill tree nodes up to clampedLevel (picking highest-damage branch at each even Grau).
        var unlockedIds = SelectAnchorSkills(path.Id, clampedLevel, data);
        var effectCatalog = SkillEffectCatalog.Build(data, AbilityRegistry.CreateDefault(), ContentValidationMode.Lenient);

        // Compute realistic tactical DPS: basic attack filler + active skills constrained by cooldowns & Sap regen.
        float strAtk = derived.StrengthAttackBonus(attrs);
        float basicHit = (basicDamage + eqAtk + strAtk) * (1f + pow / powerDivisor) * avgCritMult;
        float basicDps = basicHit / MathF.Max(0.1f, basicCooldown);

        float rawSkillDps = 0f;
        float sapDemandPerSec = 0f;
        float castsPerSec = 0f;
        foreach (string skillId in unlockedIds)
        {
            if (!data.Skills.TryGetValue(skillId, out var skill) ||
                !string.Equals(skill.SkillKind, "active", StringComparison.OrdinalIgnoreCase) ||
                skill.BaseDamage <= 0f)
                continue;

            var mods = PassiveModifiers.Compute(unlockedIds, effectCatalog, skill.Id);
            float effDmg = SkillDamageEstimator.EstimateActiveSkillDamage(skill, eqAtk, pow, mods.DamageMult, data, strAtk) * avgCritMult;
            float effCd = MathF.Max(0.5f, skill.CooldownSeconds * mods.CooldownMult);
            float effSap = MathF.Max(0f, skill.SapCost * mods.SapCostMult);

            rawSkillDps += effDmg / effCd;
            sapDemandPerSec += effSap / effCd;
            castsPerSec += 1f / effCd;
        }

        // Account for Sap regen pause after each cast (sap_regen_delay_s).
        float regenDelay = data.GetConstant(BalanceKeys.SapRegenDelaySeconds);
        float regenDuty = Math.Clamp(1f - castsPerSec * regenDelay, 0.25f, 1.0f);
        float effectiveSapRegen = sapRegen * regenDuty;

        float sapSustainability = sapDemandPerSec > 0.01f
            ? Math.Clamp(effectiveSapRegen / sapDemandPerSec, 0.25f, 1.0f)
            : 1.0f;

        // Skills replace a portion of basic attack time; tactical uptime accounts for dodging & repositioning.
        float combinedDps = (basicDps * 0.65f + rawSkillDps * sapSustainability) * TacticalUptimeFactor;

        return new AnchorBuildSummary(
            ClassId: path.Id,
            Level: clampedLevel,
            Tier: clampedTier,
            MaxHealth: maxHp,
            EffectiveHealth: ehp,
            MaxSap: maxSap,
            SapRegenPerSec: sapRegen,
            ClassPower: pow,
            EquipAttackPower: eqAtk,
            EquipDefense: totalDef,
            CritChance: critChance,
            PlayerDps: combinedDps);
    }

    public static CombatMatchupReport SimulateMatchup(
        ClassDefinition path,
        int level,
        int tier,
        EnemyDefinition enemy,
        DifficultyPresetDefinition difficulty,
        GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(enemy);
        ArgumentNullException.ThrowIfNull(difficulty);
        ArgumentNullException.ThrowIfNull(data);

        var build = BuildAnchorPlayer(path, level, tier, data);
        float enemyHp = enemy.MaxHealth * difficulty.EnemyHealthMult;
        float enemyDmg = enemy.AttackDamage * difficulty.EnemyDamageMult;

        float effectiveDps = build.PlayerDps;
        var behavior = EnemyBehaviorCatalog.Parse(enemy, ContentValidationMode.Lenient).Profile;
        if (behavior.FrontalDamageMult < 0.99f)
            effectiveDps *= ArmoredEnemyEffectiveMult;

        float ttk = enemyHp / MathF.Max(1f, effectiveDps);
        float hitsToDie = build.EffectiveHealth / MathF.Max(1f, enemyDmg);

        return new CombatMatchupReport(
            ClassId: path.Id,
            EnemyId: enemy.Id,
            DifficultyId: difficulty.Id,
            PlayerLevel: build.Level,
            PlayerTier: build.Tier,
            EnemyTier: enemy.DifficultyTier,
            TtkSeconds: ttk,
            HitsToDie: hitsToDie,
            PlayerDps: effectiveDps,
            PlayerEhp: build.EffectiveHealth,
            EnemyMaxHp: enemyHp,
            EnemyAttackDamage: enemyDmg);
    }

    private static ItemDefinition? SelectBestEquipment(
        IEnumerable<ItemDefinition> items,
        string slot,
        int maxTier,
        string? classId,
        string? preferredRange)
    {
        ItemDefinition? best = null;
        float bestScore = -1f;
        foreach (var item in items)
        {
            if (!string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(item.EquipmentSlot, slot, StringComparison.OrdinalIgnoreCase))
                continue;
            if ((item.Tier ?? 1) > maxTier)
                continue;
            if (slot == "weapon")
            {
                if (item.RequiredClassId is not null && !string.Equals(item.RequiredClassId, classId, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (item.RequiredClassId is null && preferredRange is not null &&
                    !string.Equals(item.CombatRange, preferredRange, StringComparison.OrdinalIgnoreCase))
                    continue;
            }

            float score = EquipmentBudgetModel.ComputeActualBudget(item) + (item.Tier ?? 1) * 100f;
            if (score > bestScore)
            {
                bestScore = score;
                best = item;
            }
        }
        return best;
    }

    private static List<string> SelectAnchorSkills(string classId, int level, GameDataSet data)
    {
        var result = new List<string>();
        var nodes = data.SkillTreeNodes.Values
            .Where(n => string.Equals(n.ClassId, classId, StringComparison.OrdinalIgnoreCase) && n.RequiredLevel <= level)
            .OrderBy(n => n.RequiredLevel)
            .ThenBy(n => n.BranchSide, StringComparer.Ordinal)
            .ToList();

        foreach (var group in nodes.GroupBy(n => n.RequiredLevel))
        {
            SkillTreeNodeDefinition? chosen = null;
            float bestDmg = -1f;
            foreach (var node in group)
            {
                float dmg = data.Skills.TryGetValue(node.SkillId, out var sk) ? sk.BaseDamage : 0f;
                if (chosen is null || dmg > bestDmg)
                {
                    bestDmg = dmg;
                    chosen = node;
                }
            }
            if (chosen is not null)
                result.Add(chosen.SkillId);
        }
        return result;
    }
}
