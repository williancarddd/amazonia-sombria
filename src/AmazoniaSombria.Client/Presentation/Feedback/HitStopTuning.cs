using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>
/// How long each kind of hit freezes the game (§8.26, V67): the base <c>hit_stop_s</c> and its multiplier per hit type,
/// every one a <c>balance_constants</c> row read once by <see cref="FromData"/> (fail fast). The weapon weights apply to
/// the hits the player deals with a basic attack or a skill; a critical scales on top of them; a line strike that hits
/// and a conduction through a wet zone have their own scale.
/// </summary>
public readonly record struct HitStopTuning(
    float BaseSeconds,
    float LightWeaponMult,
    float MediumWeaponMult,
    float HeavyWeaponMult,
    float RangedBasicMult,
    float CriticalMult,
    float LineStrikeMult,
    float ConductionMult)
{
    /// <summary><c>hit_weight</c> tag of the fast light weapons (items.effect_json).</summary>
    public const string LightHitWeight = "light";

    /// <summary>No content database: a zero base, so nothing freezes.</summary>
    public static HitStopTuning None => default;

    public static HitStopTuning FromData(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new HitStopTuning(
            BaseSeconds: data.GetConstant(BalanceKeys.HitStopSeconds),
            LightWeaponMult: data.GetConstant(BalanceKeys.HitStopLightMult),
            MediumWeaponMult: data.GetConstant(BalanceKeys.HitStopMediumMult),
            HeavyWeaponMult: data.GetConstant(BalanceKeys.HitStopHeavyMult),
            RangedBasicMult: data.GetConstant(BalanceKeys.HitStopRangedBasicMult),
            CriticalMult: data.GetConstant(BalanceKeys.HitStopCriticalMult),
            LineStrikeMult: data.GetConstant(BalanceKeys.HitStopLineStrikeMult),
            ConductionMult: data.GetConstant(BalanceKeys.HitStopConductionMult));
    }

    /// <summary>
    /// The scale of a hit the player deals with the equipped weapon: a ranged basic attack has its own reduced scale (so
    /// a ranged path does not stall while kiting); otherwise the weapon's <c>hit_weight</c> decides, and a weapon
    /// without one (or with "medium") lands with the medium weight.
    /// </summary>
    public float WeaponMultiplier(string? hitWeight, bool rangedBasicAttack)
    {
        if (rangedBasicAttack)
            return RangedBasicMult;
        if (string.Equals(hitWeight, LightHitWeight, StringComparison.OrdinalIgnoreCase))
            return LightWeaponMult;
        if (string.Equals(hitWeight, CombatFeel.HeavyHitWeight, StringComparison.OrdinalIgnoreCase))
            return HeavyWeaponMult;
        return MediumWeaponMult;
    }
}
