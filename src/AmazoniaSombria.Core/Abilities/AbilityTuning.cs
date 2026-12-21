using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>
/// Archetype-wide tuning read once from <c>balance_constants</c>. Shared by casting and by the client aim previews so
/// a ground indicator always matches the real impact.
/// </summary>
public readonly record struct AbilityTuning(
    float MinLineRangeMeters,
    float MinDashDistanceMeters,
    float ProjectileHitRadiusMeters,
    float ZoneRefreshIntervalSeconds,
    float ZoneSlowLingerSeconds,
    float ZoneInitialSlowSeconds,
    float ConductDamageMult,
    float ConductStunSeconds,
    float ConductShockSeconds,
    float SapRegenDelaySeconds,
    float BossStunDurationMult = 0.35f,
    float BossSlowMaxRatio = 0.30f)
{
    public static AbilityTuning FromData(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new AbilityTuning(
            data.GetConstant(BalanceKeys.SkillMinLineRangeMeters),
            data.GetConstant(BalanceKeys.SkillMinDashDistanceMeters),
            data.GetConstant(BalanceKeys.SkillProjectileHitRadiusMeters),
            data.GetConstant(BalanceKeys.GroundZoneRefreshIntervalSeconds),
            data.GetConstant(BalanceKeys.GroundZoneSlowLingerSeconds),
            data.GetConstant(BalanceKeys.GroundZoneInitialSlowSeconds),
            data.GetConstant(BalanceKeys.StormConductDamageMult),
            data.GetConstant(BalanceKeys.StormConductStunSeconds),
            data.GetConstant(BalanceKeys.StormConductShockSeconds),
            data.GetConstant(BalanceKeys.SapRegenDelaySeconds),
            data.GetConstant(BalanceKeys.BossStunDurationMult),
            data.GetConstant(BalanceKeys.BossSlowMaxRatio));
    }
}
