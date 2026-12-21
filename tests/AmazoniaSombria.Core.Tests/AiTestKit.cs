using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Perception;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// AI and perception fixtures: the tuning records read from the seed's <c>balance_constants</c> (no code copies of
/// seed values, W4 review) and a plain melee profile that tests reshape through the brain context.
/// </summary>
internal static class AiTestKit
{
    public static EnemyAiTuning Tuning { get; } = EnemyAiTuning.FromBalance(TestGameDataFactory.CreateDefault());

    public static PerceptionTuning Perception { get; } = PerceptionTuning.FromBalance(TestGameDataFactory.CreateDefault());

    /// <summary>A melee enemy without armor, backstep or light override (the Vulto-Tocado numbers of the seed).</summary>
    public static EnemyBehaviorProfile Melee { get; } = new(
        AttackRangeMeters: 1.8f,
        WindupSeconds: 0.45f,
        RecoverSeconds: 0.65f,
        FrontalArmorArcCos: EnemyBehaviorProfile.NoArmorArcCos,
        FrontalDamageMult: 1f,
        IsRanged: false,
        IsFastLunge: false,
        FieldOfViewDegrees: 150f,
        LeashRadiusMeters: 14f,
        PreferredMinRangeMeters: 0f,
        LightMultiplier: null);
}
