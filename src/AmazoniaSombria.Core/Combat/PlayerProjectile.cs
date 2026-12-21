using System.Text.Json;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Combat;

/// <summary>
/// Data-driven combat and VFX profile parsed from a weapon's <c>items.effect_json</c> + <c>items.combat_range</c>
/// + <c>balance_constants</c>, keeping production code free of hardcoded content IDs (I-12).
/// </summary>
public readonly record struct WeaponCombatProfile(
    WeaponCombatRange CombatRange,
    string VfxProfile,
    string HitWeight,
    float MeleeRangeMeters,
    float ProjectileSpeedMps,
    float ProjectileRangeMeters,
    float AttackSpeedBonus = 0f,
    float MinMeleeReachMeters = 0f)
{
    public const string DefaultUnarmedProfile = "unarmed";
    public const string DefaultMeleeProfile = "heavy_club";
    public const string DefaultRangedProfile = "thorn_dart";

    /// <summary>
    /// The reach of a melee basic attack: the data reach, never below <see cref="MinMeleeReachMeters"/> (the
    /// <c>melee_min_reach_m</c> constant, set by <see cref="Resolve"/>; 0 = no floor). The hit test
    /// and the swing VFX both read it, so the swing is drawn exactly as far as it hits (R8-05).
    /// </summary>
    public float EffectiveMeleeReachMeters => MathF.Max(MinMeleeReachMeters, MeleeRangeMeters);

    /// <summary>
    /// Builds the profile once at session start. A ranged weapon must name its projectile speed and range keys;
    /// every referenced key must exist in <c>balance_constants</c> and malformed JSON fails fast (§8.5).
    /// Melee weapons and bare hands carry no projectile (speed and range 0).
    /// </summary>
    public static WeaponCombatProfile Resolve(
        ItemDefinition? weapon,
        GameDataSet data,
        float defaultMeleeRangeMeters)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (weapon is null)
            return new WeaponCombatProfile(WeaponCombatRange.Melee, DefaultUnarmedProfile, "light", defaultMeleeRangeMeters, 0f, 0f,
                MinMeleeReachMeters: data.GetConstant(BalanceKeys.MeleeMinReachMeters));

        WeaponCombatRange range = WeaponCombatRangeParser.TryParse(weapon.CombatRange, out var parsedRange)
            ? parsedRange
            : WeaponCombatRange.Melee;

        string vfxProfile = range == WeaponCombatRange.Ranged ? DefaultRangedProfile : DefaultMeleeProfile;
        string hitWeight = "medium";
        float meleeRange = defaultMeleeRangeMeters;
        float attackSpeedBonus = 0f;
        string? speedKey = null;
        string? projRangeKey = null;

        if (!string.IsNullOrWhiteSpace(weapon.EffectJson))
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(weapon.EffectJson);
            }
            catch (JsonException ex)
            {
                throw new ContentValidationException(weapon.Id, "effect_json is not valid JSON.", ex);
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    throw new ContentValidationException(weapon.Id, "effect_json must be a JSON object.");

                if (ReadString(root, "vfx_profile") is { } vpStr)
                    vfxProfile = vpStr;
                if (ReadString(root, "hit_weight") is { } hwStr)
                    hitWeight = hwStr;
                if (ReadString(root, "range_key") is { } rangeKey)
                    meleeRange = data.GetConstant(rangeKey);
                if (ReadFloat(root, "attack_speed_bonus") is { } spdBonus)
                    attackSpeedBonus = spdBonus;
                speedKey = ReadString(root, "projectile_speed_key");
                projRangeKey = ReadString(root, "projectile_range_key");
            }
        }

        float projSpeed = 0f;
        float projRange = 0f;
        if (range == WeaponCombatRange.Ranged)
        {
            if (speedKey is null || projRangeKey is null)
                throw new ContentValidationException(weapon.Id, "a ranged weapon needs projectile_speed_key and projectile_range_key.");
            projSpeed = data.GetConstant(speedKey);
            projRange = data.GetConstant(projRangeKey);
        }

        return new WeaponCombatProfile(range, vfxProfile, hitWeight, meleeRange, projSpeed, projRange, attackSpeedBonus,
            data.GetConstant(BalanceKeys.MeleeMinReachMeters));
    }

    /// <summary>Reads the optional <c>attack_speed_bonus</c> ratio from a weapon's <c>effect_json</c> for UI display.</summary>
    public static float ReadAttackSpeedBonus(ItemDefinition? weapon)
    {
        if (weapon is null || string.IsNullOrWhiteSpace(weapon.EffectJson))
            return 0f;
        try
        {
            using var doc = JsonDocument.Parse(weapon.EffectJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? ReadFloat(doc.RootElement, "attack_speed_bonus") ?? 0f
                : 0f;
        }
        catch (JsonException)
        {
            return 0f;
        }
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static float? ReadFloat(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out float f)
            ? f
            : null;
}

/// <summary>
/// Live ranged basic-attack projectile fired by the player (e.g. Zarabatana de Tucum thorn dart or
/// Cajado de Tormenta storm bolt). Carries previous and current positions for tunneling-free collision.
/// </summary>
public sealed class PlayerProjectile
{
    public int Id { get; }
    public ActorId SourceId { get; }
    public string? WeaponItemId { get; }
    public string VfxProfile { get; }
    public Vector3 Origin { get; }
    public Vector3 PreviousPosition { get; private set; }
    public Vector3 Position { get; private set; }
    public Vector3 Direction { get; }
    public float SpeedMetersPerSecond { get; }
    public float BaseDamage { get; }
    public float KnockbackMeters { get; }
    public float HitRadiusMeters { get; }
    public float RemainingRangeMeters { get; private set; }
    public float AgeSeconds { get; private set; }
    public bool HitTerrain { get; private set; }
    private float _traveledRange;
    private float? _targetHeight;

    public PlayerProjectile(
        int id,
        ActorId sourceId,
        string? weaponItemId,
        string vfxProfile,
        Vector3 origin,
        Vector3 direction,
        float speedMetersPerSecond,
        float baseDamage,
        float knockbackMeters,
        float hitRadiusMeters,
        float maxRangeMeters)
    {
        Id = id;
        SourceId = sourceId;
        WeaponItemId = weaponItemId;
        VfxProfile = vfxProfile;
        Origin = origin;
        PreviousPosition = origin;
        Position = origin;

        var flat = new Vector3(direction.X, 0f, direction.Z);
        Direction = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitZ;
        SpeedMetersPerSecond = MathF.Max(0.1f, speedMetersPerSecond);
        BaseDamage = baseDamage;
        KnockbackMeters = knockbackMeters;
        HitRadiusMeters = MathF.Max(0.05f, hitRadiusMeters);
        RemainingRangeMeters = MathF.Max(0.1f, maxRangeMeters);
    }

    /// <summary>The drawn position between the previous and the current step (§6.1), <paramref name="alpha"/> in [0, 1].</summary>
    public Vector3 GetInterpolatedPosition(float alpha) => Vector3.Lerp(PreviousPosition, Position, Math.Clamp(alpha, 0f, 1f));

    /// <summary>
    /// Advances the projectile along a straight 3D trajectory between its launch height and its height at maximum range.
    /// Terrain intersecting that trajectory stops the projectile.
    /// Returns true if the projectile reached or exceeded its maximum travel range.
    /// </summary>
    public bool Advance(float dt, float hoverHeightMeters, Func<float, float, float>? groundHeightAt = null)
    {
        PreviousPosition = Position;
        float dist = MathF.Min(SpeedMetersPerSecond * dt, RemainingRangeMeters);
        float nx = Position.X + Direction.X * dist;
        float nz = Position.Z + Direction.Z * dist;
        _targetHeight ??= groundHeightAt is not null
            ? groundHeightAt(Origin.X + Direction.X * (RemainingRangeMeters + _traveledRange),
                Origin.Z + Direction.Z * (RemainingRangeMeters + _traveledRange)) + hoverHeightMeters
            : Origin.Y;
        float nextTraveledRange = _traveledRange + dist;
        float progress = Math.Clamp(nextTraveledRange / MathF.Max(0.1f, _traveledRange + RemainingRangeMeters), 0f, 1f);
        float ny = float.Lerp(Origin.Y, _targetHeight.Value, progress);

        if (groundHeightAt is not null && TryFindTerrainImpact(Position, new Vector3(nx, ny, nz), groundHeightAt, out var impact))
        {
            Position = impact;
            RemainingRangeMeters = 0f;
            _traveledRange = nextTraveledRange;
            AgeSeconds += dt;
            HitTerrain = true;
            return false;
        }

        Position = new Vector3(nx, ny, nz);
        RemainingRangeMeters -= dist;
        _traveledRange = nextTraveledRange;
        AgeSeconds += dt;
        return RemainingRangeMeters <= 1e-4f;
    }

    private static bool TryFindTerrainImpact(
        Vector3 start,
        Vector3 end,
        Func<float, float, float> groundHeightAt,
        out Vector3 impact)
    {
        float dx = end.X - start.X;
        float dy = end.Y - start.Y;
        float dz = end.Z - start.Z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        int steps = Math.Max(1, (int)MathF.Ceiling(distance / 0.2f));
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            var point = new Vector3(start.X + dx * t, start.Y + dy * t, start.Z + dz * t);
            if (point.Y <= groundHeightAt(point.X, point.Z))
            {
                impact = point;
                return true;
            }
        }

        impact = default;
        return false;
    }
}

/// <summary>Pure horizontal collision helpers for projectiles.</summary>
public static class PlayerProjectileMath
{
    /// <summary>
    /// Tests whether the horizontal XZ segment from <paramref name="a"/> to <paramref name="b"/> passes
    /// within <paramref name="radius"/> of <paramref name="center"/>, returning the closest contact parameter t ∈ [0, 1].
    /// Prevents fast projectiles (e.g. 20 m/s darts) from tunneling through thin targets.
    /// </summary>
    public static bool SegmentIntersectsCircleXZ(
        Vector3 a,
        Vector3 b,
        Vector3 center,
        float radius,
        out float hitT)
    {
        var direction = new Vector2(b.X - a.X, b.Z - a.Z);
        var offset = new Vector2(a.X - center.X, a.Z - center.Z);
        float c = offset.LengthSquared() - radius * radius;
        hitT = 0f;
        if (c <= 0f)
            return true;

        float lengthSquared = direction.LengthSquared();
        float projection = Vector2.Dot(offset, direction);
        float discriminant = projection * projection - lengthSquared * c;
        if (lengthSquared <= 1e-8f || projection >= 0f || discriminant < 0f)
            return false;

        hitT = (-projection - MathF.Sqrt(discriminant)) / lengthSquared;
        return hitT <= 1f;
    }
}
