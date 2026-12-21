using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>Core-neutral scatter candidate passed from the client's vegetation scatter generator.</summary>
public readonly record struct NatureScatterCandidate(string AssetId, bool IsTreeLayer, Vector2 Position, int VariantRoll);

/// <summary>Selected representative forest specimen placed as a subtle, inspectable world interactable.</summary>
public sealed record NatureSpecimen(
    string InstanceId,
    string NatureId,
    Vector3 Position,
    float InteractionRadiusMeters,
    string RegionId);

/// <summary>
/// Picks a sparse, non-cluttered set of representative forest specimens across the world so every nature category can
/// be inspected without polluting the map with prompts.
/// </summary>
public static class NatureSpecimenSelector
{
    public const float GameplayExclusionRadiusMeters = 6.0f;
    public const float SameSpeciesMinSpacingMeters = 28.0f;
    public const float AnySpecimenMinSpacingMeters = 10.0f;

    private const string TotemAssetId = "str_five_paths_totem";

    private readonly record struct Candidate(
        string NatureId,
        Vector2 Position,
        bool IsProp,
        string RegionId,
        uint Hash);

    public static IReadOnlyList<NatureSpecimen> Select(
        WorldLayout layout,
        IReadOnlyList<NatureScatterCandidate> scatterCandidates,
        Func<float, float, float> getGroundHeight,
        Func<float, float, float?>? getWaterSurface = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(scatterCandidates);
        ArgumentNullException.ThrowIfNull(getGroundHeight);

        var exclusions = CollectGameplayExclusions(layout);
        var regionMap = new RegionMap(layout.Regions);
        var candidates = new List<Candidate>(layout.Props.Count + 256);

        for (int i = 0; i < layout.Props.Count; i++)
        {
            var prop = layout.Props[i];
            if (NatureLoreCatalog.ResolveNatureId(prop.AssetId) is not { } natureId)
                continue;
            if (IsNearAny(prop.Position, exclusions, GameplayExclusionRadiusMeters))
                continue;

            string regionId = regionMap.ZoneAt(prop.Position.X, prop.Position.Y) ?? "world";
            candidates.Add(new Candidate(natureId, prop.Position, IsProp: true, regionId, ComputeHash(natureId, prop.Position)));
        }

        for (int i = 0; i < scatterCandidates.Count; i++)
        {
            var s = scatterCandidates[i];
            if (NatureLoreCatalog.ResolveNatureId(s.AssetId, s.IsTreeLayer, s.VariantRoll) is not { } natureId)
                continue;
            if (IsNearAny(s.Position, exclusions, GameplayExclusionRadiusMeters))
                continue;

            string regionId = regionMap.ZoneAt(s.Position.X, s.Position.Y) ?? "world";
            candidates.Add(new Candidate(natureId, s.Position, IsProp: false, regionId, ComputeHash(natureId, s.Position)));
        }

        candidates.Sort(static (a, b) =>
        {
            int propCmp = b.IsProp.CompareTo(a.IsProp);
            if (propCmp != 0) return propCmp;
            int hashCmp = a.Hash.CompareTo(b.Hash);
            if (hashCmp != 0) return hashCmp;
            int idCmp = string.CompareOrdinal(a.NatureId, b.NatureId);
            if (idCmp != 0) return idCmp;
            int xCmp = a.Position.X.CompareTo(b.Position.X);
            return xCmp != 0 ? xCmp : a.Position.Y.CompareTo(b.Position.Y);
        });

        var selected = new List<NatureSpecimen>(64);
        var seenInRegion = new HashSet<(string RegionId, string NatureId)>();
        float sameSq = SameSpeciesMinSpacingMeters * SameSpeciesMinSpacingMeters;
        float anySq = AnySpecimenMinSpacingMeters * AnySpecimenMinSpacingMeters;

        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (!NatureLoreCatalog.TryGet(c.NatureId, out var entry))
                continue;
            if (seenInRegion.Contains((c.RegionId, c.NatureId)))
                continue;

            bool tooClose = false;
            for (int j = 0; j < selected.Count; j++)
            {
                var existing = selected[j];
                float dx = c.Position.X - existing.Position.X;
                float dz = c.Position.Y - existing.Position.Z;
                float distSq = dx * dx + dz * dz;
                if (distSq < anySq || (string.Equals(existing.NatureId, c.NatureId, StringComparison.Ordinal) && distSq < sameSq))
                {
                    tooClose = true;
                    break;
                }
            }

            if (tooClose)
                continue;

            float y = string.Equals(c.NatureId, "giant_water_lily", StringComparison.Ordinal)
                ? getWaterSurface?.Invoke(c.Position.X, c.Position.Y) ?? getGroundHeight(c.Position.X, c.Position.Y)
                : getGroundHeight(c.Position.X, c.Position.Y);

            var pos = new Vector3(c.Position.X, y, c.Position.Y);
            selected.Add(new NatureSpecimen($"nature:{c.NatureId}:{selected.Count}", c.NatureId, pos, entry.InteractionRadiusMeters, c.RegionId));
            seenInRegion.Add((c.RegionId, c.NatureId));
        }

        return selected;
    }

    private static List<Vector2> CollectGameplayExclusions(WorldLayout layout)
    {
        var list = new List<Vector2>(
            layout.Npcs.Count + layout.Campfires.Count + layout.Shops.Count +
            layout.Pickups.Count + layout.Clues.Count + layout.PlayerStarts.Count + 2);

        for (int i = 0; i < layout.Npcs.Count; i++)
            list.Add(layout.Npcs[i].Position);
        for (int i = 0; i < layout.Campfires.Count; i++)
            list.Add(layout.Campfires[i].Position);
        for (int i = 0; i < layout.Shops.Count; i++)
            list.Add(layout.Shops[i].Position);
        for (int i = 0; i < layout.Pickups.Count; i++)
            list.Add(layout.Pickups[i].Position);
        for (int i = 0; i < layout.Clues.Count; i++)
            list.Add(layout.Clues[i].Position);
        for (int i = 0; i < layout.PlayerStarts.Count; i++)
            list.Add(layout.PlayerStarts[i].Position);
        for (int i = 0; i < layout.Props.Count; i++)
        {
            if (string.Equals(layout.Props[i].AssetId, TotemAssetId, StringComparison.Ordinal))
                list.Add(layout.Props[i].Position);
        }

        return list;
    }

    private static bool IsNearAny(Vector2 p, List<Vector2> points, float radius)
    {
        float rSq = radius * radius;
        for (int i = 0; i < points.Count; i++)
        {
            float dx = p.X - points[i].X;
            float dz = p.Y - points[i].Y;
            if (dx * dx + dz * dz <= rSq)
                return true;
        }
        return false;
    }

    private static uint ComputeHash(string natureId, Vector2 pos)
    {
        unchecked
        {
            uint h = 2166136261u;
            for (int i = 0; i < natureId.Length; i++)
            {
                h ^= natureId[i];
                h *= 16777619u;
            }
            int rx = (int)MathF.Round(pos.X * 10f);
            int rz = (int)MathF.Round(pos.Y * 10f);
            h ^= (uint)rx;
            h *= 16777619u;
            h ^= (uint)rz;
            h *= 16777619u;
            return h;
        }
    }
}
