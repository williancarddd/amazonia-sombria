using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Missions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

public sealed record VillageBaseDestination(
    string ZoneId,
    string ZoneDisplayName,
    string CampfireId,
    string CampfireDisplayName,
    Vector2 CampfirePosition,
    bool IsUnlocked,
    bool IsCurrentZone);

/// <summary>
/// Pure domain rules for the Rito das Cinzas: fast travel strictly to the Fogueira de Pedra (base)
/// of unlocked villages (excluding boss arenas such as lights_crater). Cooldown and channel duration
/// are read from balance_constants (a missing constant fails fast, §8.5).
/// </summary>
public static class AshRiteService
{
    public const string CooldownConstantId = "ash_rite_cooldown_s";
    public const string ChannelConstantId = "ash_rite_channel_s";

    public static IReadOnlyList<VillageBaseDestination> GetVillageBaseDestinations(
        GameDataSet data,
        WorldLayout layout,
        RootSealSet rootSeals,
        string currentZoneId)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rootSeals);

        var campfiresById = layout.Campfires.ToDictionary(c => c.CampfireId, StringComparer.Ordinal);
        var result = new List<VillageBaseDestination>();

        foreach (var zone in data.Zones.Values.OrderBy(z => z.UnlockOrder))
        {
            if (zone.IsBossArena)
                continue;

            var campfireDef = data.Campfires.Values.FirstOrDefault(c =>
                string.Equals(c.ZoneId, zone.Id, StringComparison.Ordinal));
            if (campfireDef is null)
                continue;

            if (!TryResolveCampfirePosition(campfireDef, campfiresById, out var pos))
                continue;

            result.Add(new VillageBaseDestination(
                zone.Id,
                zone.DisplayName,
                campfireDef.Id,
                campfireDef.DisplayName,
                pos,
                rootSeals.IsZoneUnlocked(zone.Id),
                string.Equals(zone.Id, currentZoneId, StringComparison.Ordinal)));
        }

        return result;
    }

    public static bool CanTeleportToZone(
        string targetZoneId,
        GameDataSet data,
        WorldLayout layout,
        RootSealSet rootSeals,
        double playedSeconds,
        double lastAshRitePlayedSeconds,
        out VillageBaseDestination? destination,
        out string? failureReason,
        out int cooldownRemainingSeconds)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rootSeals);

        destination = null;
        failureReason = null;
        cooldownRemainingSeconds = 0;

        if (!data.Zones.TryGetValue(targetZoneId, out var zone))
        {
            failureReason = "zone_not_found";
            return false;
        }

        if (zone.IsBossArena)
        {
            failureReason = "boss_arena_disallowed";
            return false;
        }

        if (!rootSeals.IsZoneUnlocked(zone.Id))
        {
            failureReason = "zone_sealed";
            return false;
        }

        float cooldown = GetCooldownSeconds(data);
        if (cooldown > 0f && !double.IsNegativeInfinity(lastAshRitePlayedSeconds))
        {
            double elapsed = playedSeconds - lastAshRitePlayedSeconds;
            if (elapsed < cooldown)
            {
                cooldownRemainingSeconds = Math.Max(1, (int)Math.Ceiling(cooldown - elapsed));
                failureReason = "ash_rite_on_cooldown";
                return false;
            }
        }

        var campfireDef = data.Campfires.Values.FirstOrDefault(c =>
            string.Equals(c.ZoneId, zone.Id, StringComparison.Ordinal));
        if (campfireDef is null)
        {
            failureReason = "campfire_missing";
            return false;
        }

        var campfiresById = layout.Campfires.ToDictionary(c => c.CampfireId, StringComparer.Ordinal);
        if (!TryResolveCampfirePosition(campfireDef, campfiresById, out var pos))
        {
            failureReason = "campfire_missing";
            return false;
        }

        destination = new VillageBaseDestination(
            zone.Id,
            zone.DisplayName,
            campfireDef.Id,
            campfireDef.DisplayName,
            pos,
            IsUnlocked: true,
            IsCurrentZone: false);
        return true;
    }

    public static float GetCooldownSeconds(GameDataSet data) =>
        MathF.Max(0f, data.GetConstant(CooldownConstantId));

    /// <summary>Seconds the player must stay out of combat after invoking the Rito before it takes them away (0 = at once).</summary>
    public static float GetChannelSeconds(GameDataSet data) =>
        MathF.Max(0f, data.GetConstant(ChannelConstantId));

    /// <summary>Places the player safely beside the target village campfire (same convention as save restore).</summary>
    public static Vector3 ResolveArrivalPosition(Vector2 campfirePos, ITerrainQuery terrain)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var arrival = campfirePos + new Vector2(0f, 2f);
        return new Vector3(arrival.X, terrain.GetHeight(arrival.X, arrival.Y), arrival.Y);
    }

    private static bool TryResolveCampfirePosition(
        CampfireDefinition campfire,
        Dictionary<string, CampfirePlacement> placedById,
        out Vector2 position)
    {
        if (placedById.TryGetValue(campfire.Id, out var placement))
        {
            position = placement.Position;
            return true;
        }

        if (campfire.WorldX.HasValue && campfire.WorldZ.HasValue)
        {
            position = new Vector2(campfire.WorldX.Value, campfire.WorldZ.Value);
            return true;
        }

        position = default;
        return false;
    }
}
