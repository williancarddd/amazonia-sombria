using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Navigation;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Perception;

public enum PerceptionPosture
{
    Standing,
    Crouching,
    Sprinting,
}

/// <summary>
/// One observer's sight for one step (§8.10): range R, aperture θ, light m_luz, posture m_postura, and the eye
/// and chest heights the line of sight runs between (<c>p_o + h_olho</c> → <c>p_t + h_peito</c>).
/// </summary>
public readonly record struct VisionParameters(
    float BaseRangeMeters,
    float FieldOfViewDegrees = 110f,
    float LightMultiplier = 1f,
    float PostureMultiplier = 1f,
    float EyeHeightMeters = 0f,
    float ChestHeightMeters = 0f);

/// <summary>
/// Global perception numbers from <c>balance_constants</c> (§8.10): posture multipliers m_postura, the Breu light
/// multiplier m_luz on a target outside every carried light (V59), and the eye/chest heights of the line of sight.
/// Per-enemy values (R, θ, an m_luz override) live in <c>enemies.behavior_json</c>; the zone's night danger comes from
/// <c>zones.night_danger_mult</c> (V54). Every number is read from the database: a missing row throws
/// <see cref="KeyNotFoundException"/> and an out-of-range one <see cref="InvalidDataException"/>.
/// </summary>
public sealed record PerceptionTuning(
    float CrouchRangeMultiplier,
    float SprintRangeMultiplier,
    float BreuLightMultiplier,
    float EyeHeightMeters,
    float ChestHeightMeters)
{
    public const string CrouchKey = "perception_crouch_range_mult";
    public const string SprintKey = "perception_sprint_range_mult";
    public const string BreuLightKey = "perception_breu_light_mult";
    public const string EyeHeightKey = "perception_eye_height_m";
    public const string ChestHeightKey = "perception_chest_height_m";

    public static PerceptionTuning FromBalance(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        float Read(string key, float min, float max)
        {
            float value = data.GetConstant(key);
            return value >= min && value <= max
                ? value
                : throw new InvalidDataException($"Balance constant '{key}' = {value} is outside [{min}, {max}].");
        }

        return new PerceptionTuning(
            Read(CrouchKey, 0.1f, 1f),
            Read(SprintKey, 1f, 4f),
            Read(BreuLightKey, 0.1f, 1f),
            Read(EyeHeightKey, 0f, 4f),
            Read(ChestHeightKey, 0f, 4f));
    }

    public float PostureMultiplier(PerceptionPosture posture) => posture switch
    {
        PerceptionPosture.Crouching => CrouchRangeMultiplier,
        PerceptionPosture.Sprinting => SprintRangeMultiplier,
        _ => 1f,
    };

    /// <summary>
    /// m_luz (§8.10, V59): in the Breu the darkness shortens sight, except on a target standing inside a carried
    /// light. The Lanterna de Copaíba lights its carrier, so enemies see a lantern bearer at full range (risk and
    /// reward). <paramref name="enemyOverride"/> is the enemy's own <c>light_mult</c> when its data has one.
    /// </summary>
    public float LightMultiplier(bool isBreu, bool targetLit, float? enemyOverride = null) =>
        isBreu && !targetLit ? enemyOverride ?? BreuLightMultiplier : 1f;

    /// <summary>
    /// Night danger (P10, V54): in the Breu the danger of the observer's zone (<c>zones.night_danger_mult</c>)
    /// widens its detection range. It never scales damage.
    /// </summary>
    public static float NightDangerRangeMultiplier(bool isBreu, float zoneNightDangerMult)
    {
        if (!isBreu)
            return 1f;
        return zoneNightDangerMult > 0f
            ? zoneNightDangerMult
            : throw new InvalidDataException($"Zone night danger multiplier {zoneNightDangerMult} must be positive.");
    }

    /// <summary>
    /// The sight of one enemy this step (§8.10): R = <paramref name="detectionRadiusMeters"/> widened by the night
    /// danger in the Breu, θ from behavior_json, m_luz from the light on the target, m_postura from the posture.
    /// </summary>
    public VisionParameters ForObserver(
        float detectionRadiusMeters,
        float fieldOfViewDegrees,
        float? enemyLightOverride,
        bool isBreu,
        float zoneNightDangerMult,
        bool targetLit,
        PerceptionPosture posture) =>
        new(
            detectionRadiusMeters * NightDangerRangeMultiplier(isBreu, zoneNightDangerMult),
            fieldOfViewDegrees,
            LightMultiplier(isBreu, targetLit, enemyLightOverride),
            PostureMultiplier(posture),
            EyeHeightMeters,
            ChestHeightMeters);
}

/// <summary>
/// Occlusion query over Blocker union Cover volumes (§8.10).
/// </summary>
public interface IOcclusionQuery
{
    bool IsLineOfSightBlocked(Vector3 from, Vector3 to);
}

public sealed class NavGridOcclusionQuery : IOcclusionQuery
{
    private readonly NavGrid _grid;

    public NavGridOcclusionQuery(NavGrid grid)
    {
        _grid = grid ?? throw new ArgumentNullException(nameof(grid));
    }

    public bool IsLineOfSightBlocked(Vector3 from, Vector3 to) =>
        !_grid.HasLineOfSight(_grid.WorldToCell(from), _grid.WorldToCell(to));
}

public sealed class DelegateOcclusionQuery : IOcclusionQuery
{
    private readonly Func<Vector3, Vector3, bool> _isBlocked;

    public DelegateOcclusionQuery(Func<Vector3, Vector3, bool> isBlocked)
    {
        _isBlocked = isBlocked ?? throw new ArgumentNullException(nameof(isBlocked));
    }

    public bool IsLineOfSightBlocked(Vector3 from, Vector3 to) => _isBlocked(from, to);
}

/// <summary>
/// Occlusion query over Tiled <see cref="WorldLayout.Blockers"/> and <see cref="WorldLayout.Cover"/> polygons (§8.10).
/// Blocks line of sight whenever the segment intersects a blocker/cover volume, or when the target is concealed
/// inside cover beyond <see cref="CoverRevealDistanceMeters"/>.
/// </summary>
public sealed class WorldOcclusionQuery : IOcclusionQuery
{
    private readonly IReadOnlyList<WorldShape> _blockers;
    private readonly IReadOnlyList<WorldShape> _cover;
    private readonly ISpatialQuery? _spatial;

    public float CoverRevealDistanceMeters { get; }

    public WorldOcclusionQuery(
        IReadOnlyList<WorldShape> blockers,
        IReadOnlyList<WorldShape> cover,
        float coverRevealDistanceMeters = 2.4f,
        ISpatialQuery? spatial = null)
    {
        _blockers = blockers ?? throw new ArgumentNullException(nameof(blockers));
        _cover = cover ?? throw new ArgumentNullException(nameof(cover));
        _spatial = spatial;
        CoverRevealDistanceMeters = MathF.Max(0.5f, coverRevealDistanceMeters);
    }

    public bool IsInsideCover(Vector3 position)
    {
        for (int i = 0; i < _cover.Count; i++)
        {
            if (_cover[i].Contains(position.X, position.Z))
                return true;
        }
        return false;
    }

    public bool IsLineOfSightBlocked(Vector3 from, Vector3 to)
    {
        var a = new Vector2(from.X, from.Z);
        var b = new Vector2(to.X, to.Z);
        float distSq = Vector2.DistanceSquared(a, b);
        bool withinReveal = distSq <= CoverRevealDistanceMeters * CoverRevealDistanceMeters;

        // Concealed inside a bush/cover volume unless the observer is right on top of the target.
        if (!withinReveal && IsInsideCover(to))
            return true;

        if (_spatial is not null)
        {
            if (GridRaycaster.TryGetFirstHit(_spatial, from, to, out _))
                return true;
        }
        else
        {
            for (int i = 0; i < _blockers.Count; i++)
            {
                if (GridRaycaster.TryHitOutline(a, b, _blockers[i], out _, includeBoundary: false))
                    return true;
            }
        }

        for (int i = 0; i < _cover.Count; i++)
        {
            // Within the reveal distance the bush hiding the target does not hide it: an observer standing just
            // outside sees in (the segment always crosses the outline of the bush the target is in).
            if (withinReveal && _cover[i].Contains(to.X, to.Z))
                continue;
            if (GridRaycaster.TryHitOutline(a, b, _cover[i], out _, includeBoundary: false))
                return true;
        }

        return false;
    }
}

/// <summary>
/// Pure perception / vision cone evaluation (§8.10):
/// ||p_t - p_o|| <= R * m_light * m_posture, within FOV cone, not Invisible, and the line from the observer's eye
/// to the target's chest unobstructed by Blocker U Cover. Every observer (enemy, boss, escort hunter) uses this rule.
/// </summary>
public static class VisionCone
{
    public static bool CanSee(
        Actor observer,
        Actor target,
        in VisionParameters parameters,
        IOcclusionQuery? occlusion = null)
    {
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(target);

        if (observer.Health is { IsAlive: false } || target.Health is { IsAlive: false })
            return false;

        if (target.StatusEffects.Has(StatusEffectKind.Invisible))
            return false;

        float effectiveRange = parameters.BaseRangeMeters *
                               MathF.Max(0.1f, parameters.LightMultiplier) *
                               MathF.Max(0.1f, parameters.PostureMultiplier);

        float dx = target.Position.X - observer.Position.X;
        float dz = target.Position.Z - observer.Position.Z;
        float distSq = dx * dx + dz * dz;

        if (distSq > effectiveRange * effectiveRange)
            return false;

        if (distSq > 0.0001f && parameters.FieldOfViewDegrees < 360f)
        {
            float dist = MathF.Sqrt(distSq);
            Vector2 toTarget = new(dx / dist, dz / dist);
            Vector3 fwd3 = observer.Forward;
            Vector2 fwd = new(fwd3.X, fwd3.Z);
            if (fwd.LengthSquared() > 0.0001f)
            {
                fwd.Normalize();
                float halfAngleRad = MathHelper.ToRadians(Math.Clamp(parameters.FieldOfViewDegrees, 1f, 360f) * 0.5f);
                float cosThreshold = MathF.Cos(halfAngleRad);
                if (Vector2.Dot(fwd, toTarget) < cosThreshold)
                    return false;
            }
        }

        if (occlusion is not null && occlusion.IsLineOfSightBlocked(
                observer.Position + Vector3.Up * parameters.EyeHeightMeters,
                target.Position + Vector3.Up * parameters.ChestHeightMeters))
            return false;

        return true;
    }
}

/// <summary>
/// Progressive stealth awareness gauge [0..1] for alert buildup and decay.
/// </summary>
public sealed class AwarenessMeter
{
    public float Value { get; private set; }
    public float FillRatePerSecond { get; }
    public float DecayRatePerSecond { get; }
    public bool IsDetected => Value >= 1f;

    public AwarenessMeter(float fillRatePerSecond = 0.8f, float decayRatePerSecond = 0.4f)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(fillRatePerSecond, 0f);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(decayRatePerSecond, 0f);
        FillRatePerSecond = fillRatePerSecond;
        DecayRatePerSecond = decayRatePerSecond;
    }

    public bool Update(float dt, bool targetVisible)
    {
        if (targetVisible)
            Value = MathF.Min(1f, Value + FillRatePerSecond * dt);
        else
            Value = MathF.Max(0f, Value - DecayRatePerSecond * dt);

        return IsDetected;
    }

    public void Reset() => Value = 0f;

    /// <summary>Fills the meter at once (the enemy was hit, so it is fully aware of the attacker).</summary>
    public void Alarm() => Value = 1f;
}
