using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Actors;

/// <summary>
/// Single owner of the D11 derived-stat formulas (GDD Bloco 4): maximum Vitality and Sap, Sap regeneration and
/// Defense. Coefficients come from <c>balance_constants</c>; the client and the combat pipeline read them here
/// instead of repeating the formulas with their own fallbacks.
/// </summary>
public readonly record struct DerivedStats(
    float HealthPerVitality,
    float SapPerSpirit,
    float SapRegenBasePerSecond,
    float SapRegenPerSpiritPerSecond,
    float DefensePerVitality,
    float HealthPerLevel = 0f,
    float AttackPowerPerStrength = 0f,
    float ShieldPerVitality = 0f,
    float AttackSpeedPerDexterity = 0f,
    float MaxAttackSpeedMult = 2.0f)
{
    public static DerivedStats FromData(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new DerivedStats(
            data.GetConstant(BalanceKeys.HealthPerVitality),
            data.GetConstant(BalanceKeys.SapPerSpirit),
            data.GetConstant(BalanceKeys.SapRegenBase),
            data.GetConstant(BalanceKeys.SapRegenPerSpirit),
            data.GetConstant(BalanceKeys.DefensePerVitality),
            data.GetConstant(BalanceKeys.HealthPerLevel),
            data.GetConstant(BalanceKeys.AttackPowerPerStrength),
            data.GetConstant(BalanceKeys.ShieldPerVitality),
            data.GetConstant(BalanceKeys.AttackSpeedPerDexterity),
            data.GetConstant(BalanceKeys.MaxAttackSpeedMult));
    }

    /// <summary>Maximum Vitality: <c>base_health + a · VIG + l · (Grau - 1)</c>.</summary>
    public float MaxHealth(ClassDefinition path, AttributesComponent attributes, int level = 1)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(attributes);
        return path.BaseHealth + HealthPerVitality * attributes.TotalVitality + HealthPerLevel * Math.Max(0, level - 1);
    }

    /// <summary>Maximum Sap: <c>base_sap + b · ESP</c>.</summary>
    public float MaxSap(ClassDefinition path, AttributesComponent attributes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(attributes);
        return path.BaseSap + SapPerSpirit * attributes.TotalSpirit;
    }

    /// <summary>Sap regenerated per second: <c>r₀ + r₁ · ESP</c> (paused by <c>sap_regen_delay_s</c> after spending).</summary>
    public float SapRegenPerSecond(AttributesComponent? attributes) =>
        SapRegenBasePerSecond + SapRegenPerSpiritPerSecond * (attributes?.TotalSpirit ?? 0);

    /// <summary>Defense: <c>DEF_equip + d · VIG</c>, never negative. Actors without attributes (enemies) only count equipment.</summary>
    public float Defense(float equipmentDefense, AttributesComponent? attributes) =>
        MathF.Max(0f, equipmentDefense + DefensePerVitality * (attributes?.TotalVitality ?? 0));

    /// <summary>Universal secondary Strength bonus to attack power: <c>s · FOR</c>.</summary>
    public float StrengthAttackBonus(AttributesComponent? attributes) =>
        MathF.Max(0f, AttackPowerPerStrength * (attributes?.TotalStrength ?? 0));

    /// <summary>Shield absorption scaled by Vitality and passive multipliers: <c>(base + v · VIG) · mult</c>.</summary>
    public float ShieldAmount(float baseShield, AttributesComponent? attributes, float shieldMult) =>
        MathF.Max(0f, (baseShield + ShieldPerVitality * (attributes?.TotalVitality ?? 0)) * shieldMult);

    /// <summary>
    /// Basic attack speed multiplier: <c>clamp(1 + k · DES + weaponBonus + passiveBonus, 0.25, maxMult)</c>.
    /// </summary>
    public float AttackSpeedMultiplier(
        AttributesComponent? attributes,
        float weaponAttackSpeedBonus = 0f,
        float passiveAttackSpeedBonus = 0f)
    {
        float dexBonus = AttackSpeedPerDexterity * Math.Max(0, attributes?.TotalDexterity ?? 0);
        float maxMult = MaxAttackSpeedMult > 0f ? MaxAttackSpeedMult : 2.0f;
        return Math.Clamp(1f + dexBonus + weaponAttackSpeedBonus + passiveAttackSpeedBonus, 0.25f, maxMult);
    }

    /// <summary>Scales a base attack cooldown or windup duration by the current attack speed multiplier.</summary>
    public static float ScaledAttackDuration(float baseSeconds, float attackSpeedMult) =>
        baseSeconds / MathF.Max(0.25f, attackSpeedMult);

    /// <summary>Basic attacks per second for UI display.</summary>
    public static float AttacksPerSecond(float baseCooldownSeconds, float attackSpeedMult) =>
        baseCooldownSeconds > 0f ? MathF.Max(0.25f, attackSpeedMult) / baseCooldownSeconds : 0f;
}
