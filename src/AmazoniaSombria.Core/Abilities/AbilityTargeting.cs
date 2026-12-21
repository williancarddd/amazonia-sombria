using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>
/// Shared cursor-relative targeting math used by both ability execution and live client aim previews,
/// guaranteeing that ground indicators and real skill impacts match identically.
/// </summary>
public static class AbilityTargeting
{
    /// <summary>
    /// The filter of the choosing shapes (R1-08): alive, not the caster, and on the opposing side (player ↔ hostile).
    /// <c>mark_target</c> and every auto-targeting search use it, so they never pick a neutral prop.
    /// </summary>
    public static bool IsValidHostileTarget(Actor caster, Actor target)
    {
        ArgumentNullException.ThrowIfNull(caster);
        return IsValidHostileTarget(caster.Id, caster.Faction, target);
    }

    /// <inheritdoc cref="IsValidHostileTarget(Actor, Actor)"/>
    public static bool IsValidHostileTarget(ActorId casterId, Faction casterFaction, Actor target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Id != casterId &&
            target.Health is { IsAlive: true } &&
            AreHostile(casterFaction, target.Faction);
    }

    /// <summary>
    /// The filter of the damage shapes (slam, line, projectile, dash, zone): every valid hostile plus the neutral
    /// destructible props, so the M1 training posts take skills as well as basic attacks (GDD_ROTEIRO_MISSOES M1:
    /// "Treinar golpes e habilidade contra troncos").
    /// </summary>
    public static bool IsValidStrikeTarget(ActorId casterId, Faction casterFaction, Actor target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return IsValidHostileTarget(casterId, casterFaction, target) || IsStrikableProp(casterId, casterFaction, target);
    }

    /// <summary>
    /// A status effect may land on <paramref name="target"/>. Neutral props are struck but never afflicted: nothing
    /// ticks their statuses, so a slow or a stun would stay on a training post forever.
    /// </summary>
    public static bool CanReceiveStatus(Actor target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.Faction != Faction.Neutral;
    }

    public static bool AreHostile(Faction a, Faction b) =>
        (a == Faction.Player && b == Faction.Hostile) || (a == Faction.Hostile && b == Faction.Player);

    private static bool IsStrikableProp(ActorId casterId, Faction casterFaction, Actor target) =>
        target.Faction == Faction.Neutral &&
        casterFaction != Faction.Neutral &&
        target.Id != casterId &&
        target.Health is { IsAlive: true };

    /// <summary>
    /// Resolves a world target point clamped horizontally to <paramref name="maxRangeMeters"/> from
    /// <paramref name="origin"/>. Samples <paramref name="sampleTerrainHeight"/> at the clamped XZ when
    /// provided so sloped hills never push the impact point underground.
    /// </summary>
    public static Vector3 ResolveTargetPoint(
        Vector3 origin,
        Vector3? targetPoint,
        float maxRangeMeters,
        Func<float, float, float>? sampleTerrainHeight = null)
    {
        if (maxRangeMeters <= 0f || !targetPoint.HasValue)
        {
            float oy = sampleTerrainHeight is not null ? sampleTerrainHeight(origin.X, origin.Z) : origin.Y;
            return new Vector3(origin.X, oy, origin.Z);
        }

        var target = targetPoint.Value;
        float dx = target.X - origin.X;
        float dz = target.Z - origin.Z;
        float dist = MathF.Sqrt(dx * dx + dz * dz);
        if (dist <= 1e-5f)
        {
            float y0 = sampleTerrainHeight is not null ? sampleTerrainHeight(origin.X, origin.Z) : target.Y;
            return new Vector3(origin.X, y0, origin.Z);
        }

        float clampRatio = dist > maxRangeMeters ? maxRangeMeters / dist : 1f;
        float cx = origin.X + dx * clampRatio;
        float cz = origin.Z + dz * clampRatio;
        float cy = sampleTerrainHeight is not null
            ? sampleTerrainHeight(cx, cz)
            : MathHelper.Lerp(origin.Y, target.Y, clampRatio);
        return new Vector3(cx, cy, cz);
    }

    /// <summary>
    /// Resolves a directional distance relative to the cursor's horizontal distance from <paramref name="origin"/>,
    /// clamped to [<paramref name="minRangeMeters"/>, <paramref name="maxRangeMeters"/>].
    /// Falls back to <paramref name="maxRangeMeters"/> when no cursor point is supplied (AI / legacy casts).
    /// </summary>
    public static float ResolveRelativeRange(Vector3 origin, Vector3? targetPoint, float minRangeMeters, float maxRangeMeters)
    {
        float effectiveMax = MathF.Max(minRangeMeters, maxRangeMeters);
        if (!targetPoint.HasValue)
            return effectiveMax;

        float dx = targetPoint.Value.X - origin.X;
        float dz = targetPoint.Value.Z - origin.Z;
        float dist = MathF.Sqrt(dx * dx + dz * dz);
        return Math.Clamp(dist, minRangeMeters, effectiveMax);
    }

    /// <summary>
    /// Finds the best valid hostile within <paramref name="maxRangeMeters"/> of the caster: prefers the one closest to
    /// <paramref name="targetPoint"/> when aimed, or closest to the caster otherwise. When <paramref name="canStrike"/> is
    /// given, targets behind a blocker are skipped.
    /// </summary>
    public static Actor? FindBestMarkTarget(
        Actor caster,
        ActorRegistry actors,
        float maxRangeMeters,
        Vector3? targetPoint,
        Func<Vector3, Vector3, bool>? canStrike = null)
    {
        ArgumentNullException.ThrowIfNull(caster);
        ArgumentNullException.ThrowIfNull(actors);

        Actor? best = null;
        float bestScoreSq = float.MaxValue;
        float maxRangeSq = maxRangeMeters * maxRangeMeters;

        var all = actors.All;
        for (int i = 0; i < all.Count; i++)
        {
            var target = all[i];
            if (!IsValidHostileTarget(caster, target))
                continue;

            float cdx = target.Position.X - caster.Position.X;
            float cdz = target.Position.Z - caster.Position.Z;
            float casterDistSq = cdx * cdx + cdz * cdz;
            if (casterDistSq > maxRangeSq)
                continue;

            float scoreSq;
            if (targetPoint.HasValue)
            {
                float tdx = target.Position.X - targetPoint.Value.X;
                float tdz = target.Position.Z - targetPoint.Value.Z;
                scoreSq = tdx * tdx + tdz * tdz;
            }
            else
            {
                scoreSq = casterDistSq;
            }

            if (scoreSq < bestScoreSq && (canStrike is null || canStrike(caster.Position, target.Position)))
            {
                bestScoreSq = scoreSq;
                best = target;
            }
        }

        return best;
    }
}
