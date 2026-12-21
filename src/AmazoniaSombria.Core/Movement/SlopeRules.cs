using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Movement;

/// <summary>
/// Single source of truth for walkable terrain slope thresholds and hysteresis.
/// </summary>
public static class SlopeRules
{
    /// <summary>Maximum walkable slope angle (45 deg).</summary>
    public static readonly float WalkableSlopeCos = MathF.Cos(MathHelper.ToRadians(45f));

    /// <summary>Slope angle where uphill movement starts slowing down (35 deg).</summary>
    public static readonly float SlowSlopeCos = MathF.Cos(MathHelper.ToRadians(35f));

    /// <summary>Hysteresis threshold to regain footing after sliding (42 deg).</summary>
    public static readonly float RegainSlopeCos = MathF.Cos(MathHelper.ToRadians(42f));

    /// <summary>
    /// Maximum slope angle where static environment props can sit naturally: cos(28 deg). A literal, not
    /// <c>MathF.Cos</c>, because it gates <c>VegetationScatter.CanGrow</c>: the scatter must stay bit-identical on every
    /// OS and runtime (golden hashes), and a platform's cosine may differ in the last bit.
    /// </summary>
    public const float PropSlopeCos = 0.88294756f; // cos(28 deg), float bits 0x3F6208DA

    public static bool IsWalkable(Vector3 normal) => normal.Y >= WalkableSlopeCos;

    public static bool CanRegainFooting(Vector3 normal) => normal.Y >= RegainSlopeCos;

    public static bool IsPropGround(Vector3 normal) => normal.Y >= PropSlopeCos;

    /// <summary>
    /// Returns a speed multiplier in [<paramref name="minMultiplier"/>, 1.0] when moving uphill between 35 and 45
    /// degrees; <paramref name="minMultiplier"/> is <c>uphill_min_speed_mult</c> from <c>balance_constants</c>.
    /// </summary>
    public static float UphillSpeedMultiplier(Vector3 normal, Vector2 horizontalMoveDir, float minMultiplier)
    {
        if (normal.Y >= SlowSlopeCos)
            return 1f;

        if (horizontalMoveDir.LengthSquared() < 1e-4f)
            return 1f;

        // Moving uphill means dot(moveDir, normalXZ) < 0 because normal points downhill horizontally.
        float uphillDot = -(horizontalMoveDir.X * normal.X + horizontalMoveDir.Y * normal.Z);
        if (uphillDot <= 0f)
            return 1f;

        float t = Math.Clamp((SlowSlopeCos - normal.Y) / (SlowSlopeCos - WalkableSlopeCos), 0f, 1f);
        return MathHelper.Lerp(1f, minMultiplier, t);
    }
}
