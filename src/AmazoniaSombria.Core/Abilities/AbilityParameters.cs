namespace AmazoniaSombria.Core.Abilities;

/// <summary>Windup → Active → Recovery durations shared by every archetype (§8.11).</summary>
public readonly record struct AbilityTimeline(float WindupSeconds, float ActiveSeconds, float RecoverySeconds)
{
    public static AbilityTimeline Read(EffectJsonReader json) => new(
        json.RequireFloat("windup_s", min: 0f),
        json.RequireFloat("active_s", min: 0.01f),
        json.RequireFloat("recovery_s", min: 0f));
}

/// <summary><c>area_slam</c>: radial burst at the aimed point (radius = <c>area_radius_meters</c>).</summary>
public readonly record struct AreaSlamParameters(
    AbilityTimeline Timeline,
    float KnockbackMeters,
    bool IgnoreFrontalArmor,
    float StaggerSeconds) : IAbilityParameters;

/// <summary>
/// <c>line_fissure</c>: lane of <c>half_width_m</c> along the aim; optional shock status and conduction through
/// ground zones carrying <c>conducts_zone_tag</c>.
/// </summary>
public readonly record struct LineFissureParameters(
    AbilityTimeline Timeline,
    float HalfWidthMeters,
    float KnockbackMeters,
    bool IgnoreFrontalArmor,
    float ShockSeconds,
    string? ConductsZoneTag,
    float SlowRatio = 0f) : IAbilityParameters;

/// <summary><c>self_shield</c>: absorbs <c>shield_amount</c> damage for <c>duration_seconds</c>.</summary>
public readonly record struct SelfShieldParameters(AbilityTimeline Timeline, float ShieldAmount) : IAbilityParameters;

/// <summary><c>stealth_veil</c>: Invisible for <c>duration_seconds</c>.</summary>
public readonly record struct StealthVeilParameters(AbilityTimeline Timeline) : IAbilityParameters;

/// <summary>
/// <c>projectile</c>: first hostile along the aim, stopped by the first blocker; may Mark and/or Weaken the target
/// for <c>duration_seconds</c> (Dardo de Timbó, V06).
/// </summary>
public readonly record struct ProjectileParameters(
    AbilityTimeline Timeline,
    float KnockbackMeters,
    bool GuaranteedCritWhenUndetected,
    bool AppliesMarked,
    bool AppliesWeakened) : IAbilityParameters;

/// <summary><c>dash_strike</c>: dash toward the aim, then a burst of <c>area_radius_meters</c> at the landing.</summary>
public readonly record struct DashStrikeParameters(
    AbilityTimeline Timeline,
    float KnockbackMeters,
    bool GuaranteedCritWhenUndetected) : IAbilityParameters;

/// <summary><c>ground_zone</c>: persistent zone that slows by <c>slow_ratio</c>; <c>zone_tag</c> feeds combos.</summary>
public readonly record struct GroundZoneParameters(
    AbilityTimeline Timeline,
    float SlowRatio,
    string? ZoneTag) : IAbilityParameters;

/// <summary><c>mark_target</c>: Marks the best hostile in range for <c>duration_seconds</c>.</summary>
public readonly record struct MarkTargetParameters(AbilityTimeline Timeline) : IAbilityParameters;

/// <summary>
/// Passive or modifier skill effect. Every multiplier key is optional and its absence is the identity (multiplier 1,
/// bonus 0); unknown keys are rejected at load. A passive (tree passives, village masteries) applies to every skill
/// the actor casts; a modifier applies only to its <see cref="TargetSkillIds"/> (<c>effect_json.target_skill_ids</c>,
/// V61 package A).
/// </summary>
public readonly record struct PassiveSkillEffect(
    float SapCostMult,
    float CooldownMult,
    float DamageMult,
    float RangeMult,
    float AreaMult,
    float DurationMult,
    float ShieldMult,
    float BonusDashRangeMeters,
    float BonusStealthCritMult,
    float AttackSpeedBonus = 0f)
{
    private static readonly string[] NoTargets = [];

    private readonly IReadOnlyList<string>? _targetSkillIds;

    /// <summary>Skills a modifier applies to; empty for a passive (global), also on a <c>default</c> value.</summary>
    public IReadOnlyList<string> TargetSkillIds
    {
        get => _targetSkillIds ?? NoTargets;
        init => _targetSkillIds = value;
    }

    /// <summary>True for a modifier: the effect only reaches <see cref="TargetSkillIds"/>.</summary>
    public bool IsModifier => TargetSkillIds.Count > 0;

    /// <summary>Whether this effect changes <paramref name="skillId"/> when it is cast or previewed.</summary>
    public bool AppliesTo(string skillId)
    {
        var targets = TargetSkillIds;
        if (targets.Count == 0)
            return true;
        for (int i = 0; i < targets.Count; i++)
        {
            if (string.Equals(targets[i], skillId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>Reads the multiplier keys; the catalog adds the modifier targets.</summary>
    public static PassiveSkillEffect Read(EffectJsonReader json)
    {
        const float minMult = 0.01f;
        return new PassiveSkillEffect(
            json.OptionalFloat("sap_cost_mult", 1f, min: minMult),
            json.OptionalFloat("cooldown_mult", 1f, min: minMult),
            json.OptionalFloat("bonus_damage_mult", 1f, min: minMult),
            json.OptionalFloat("bonus_range_mult", 1f, min: minMult),
            json.OptionalFloat("bonus_area_mult", 1f, min: minMult),
            json.OptionalFloat("bonus_duration_mult", 1f, min: minMult),
            json.OptionalFloat("bonus_shield_mult", 1f, min: minMult),
            json.OptionalFloat("bonus_dash_range_m", 0f, min: 0f),
            json.OptionalFloat("bonus_stealth_crit_mult", 0f, min: 0f),
            json.OptionalFloat("attack_speed_bonus", 0f, min: 0f));
    }
}
