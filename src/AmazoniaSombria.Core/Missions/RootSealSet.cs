using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Missions;

/// <summary>
/// Tracks unlocked zones and publishes RootSealOpened when a mission opens a sealed passage (R-10).
/// </summary>
public sealed class RootSealSet
{
    private readonly HashSet<string> _unlockedZones = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Vector3>> _sealCenters = new(StringComparer.Ordinal);

    /// <summary>Zones unlocked by the story so far: what the save stores (never includes the development override).</summary>
    public IReadOnlySet<string> UnlockedZones => _unlockedZones;

    /// <summary>
    /// Development override: every Root Seal counts as open, so the whole world can be walked during development.
    /// It is not part of the progression: <see cref="UnlockedZones"/> (and therefore the save) is unaffected.
    /// </summary>
    public bool AllZonesOpenForDevelopment { get; set; }

    /// <param name="data">Content: which zones start unlocked.</param>
    /// <param name="seals">The world's Root Seal barriers; each one opening is announced where it stood.</param>
    /// <param name="groundHeight">Terrain height at (x, z), so the announced position sits on the ground.</param>
    public RootSealSet(
        GameDataSet data,
        IReadOnlyList<RootSealPlacement>? seals = null,
        Func<float, float, float>? groundHeight = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (var zone in data.Zones.Values)
        {
            if (zone.IsUnlockedInitially)
                _unlockedZones.Add(zone.Id);
        }

        foreach (var seal in seals ?? [])
        {
            float x = seal.Bounds.X + seal.Bounds.Width * 0.5f;
            float z = seal.Bounds.Z + seal.Bounds.Depth * 0.5f;
            if (!_sealCenters.TryGetValue(seal.ZoneId, out var centers))
                _sealCenters[seal.ZoneId] = centers = new List<Vector3>();
            centers.Add(new Vector3(x, groundHeight?.Invoke(x, z) ?? 0f, z));
        }
    }

    public bool IsZoneUnlocked(string zoneId) => AllZonesOpenForDevelopment || _unlockedZones.Contains(zoneId);

    /// <summary>
    /// Unlocks <paramref name="zoneId"/> and publishes one <see cref="RootSealOpened"/> per barrier of that zone, at the
    /// barrier's centre (a zone can be sealed on up to three borders). A zone with no barrier in the world publishes
    /// nothing: there is no wall to open, and <see cref="MissionCompleted.UnlockedZoneId"/> still announces the unlock.
    /// </summary>
    public bool UnlockZone(string zoneId, IEventBus? events = null)
    {
        if (!_unlockedZones.Add(zoneId))
            return false;

        if (events is not null && _sealCenters.TryGetValue(zoneId, out var centers))
        {
            foreach (var center in centers)
                events.Publish(new RootSealOpened(zoneId, center));
        }
        return true;
    }

    public void RestoreUnlockedZones(IEnumerable<string> zoneIds)
    {
        foreach (string z in zoneIds)
            _unlockedZones.Add(z);
    }
}
