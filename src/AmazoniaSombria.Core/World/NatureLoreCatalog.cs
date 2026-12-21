namespace AmazoniaSombria.Core.World;

/// <summary>
/// Biological field-note entry for an Amazonian forest item (tree, undergrowth, fungus, soil-fauna mound, aquatic plant,
/// or geological formation), backed by Brazilian research and conservation sources.
/// </summary>
public sealed record NatureEntry(
    string Id,
    string NameKey,
    string SubtitleKey,
    string CategoryKey,
    string SummaryKey,
    string RoleKey,
    string SourceKey,
    float InteractionRadiusMeters);

/// <summary>
/// Closed catalog of inspectable Amazonian nature categories and their mapping from Tiled/scatter asset IDs.
/// </summary>
public static class NatureLoreCatalog
{
    public const string ReusableNaturePack = "nat_reusable_base_pack";

    /// <summary>Undergrowth mix thresholds shared with <c>WorldBuilder.Vegetation</c> so scatter and lore stay in sync.</summary>
    public const float PackRockShare = 0.26f;
    public const float PackBushShareEnd = 0.59f;
    public const float PackFernShareEnd = 0.87f;

    private const string CatTree = "nature.category.tree";
    private const string CatPlant = "nature.category.plant";
    private const string CatSoilFauna = "nature.category.soil_fauna";
    private const string CatFungi = "nature.category.fungi";
    private const string CatGeology = "nature.category.geology";

    private static readonly NatureEntry[] Entries =
    [
        Create("kapok_tree", CatTree, 3.4f),
        Create("brazil_nut_tree", CatTree, 3.2f),
        Create("acai_palm", CatTree, 2.8f),
        Create("canopy_tree", CatTree, 3.0f),
        Create("dead_hollow_tree", CatTree, 2.8f),
        Create("fallen_wood", CatTree, 2.6f),
        Create("igapo_roots", CatTree, 2.8f),
        Create("leafcutter_anthill", CatSoilFauna, 2.5f),
        Create("termite_mound", CatSoilFauna, 2.5f),
        Create("mist_fungus", CatFungi, 2.4f),
        Create("giant_water_lily", CatPlant, 4.2f),
        Create("thorn_bush_vine", CatPlant, 2.5f),
        Create("fern", CatPlant, 2.3f),
        Create("undergrowth_bush", CatPlant, 2.4f),
        Create("wildflower", CatPlant, 2.3f),
        Create("quarry_rock", CatGeology, 2.8f),
        Create("river_stone", CatGeology, 2.5f),
    ];

    private static readonly Dictionary<string, NatureEntry> ById =
        Entries.ToDictionary(e => e.Id, StringComparer.Ordinal);

    private static readonly Dictionary<string, string> DirectAssetMap = new(StringComparer.Ordinal)
    {
        ["nat_kapok_tree"] = "kapok_tree",
        ["nat_brazil_nut_tree"] = "brazil_nut_tree",
        ["nat_acai_buriti_palm"] = "acai_palm",
        ["nat_dead_hollow_tree"] = "dead_hollow_tree",
        ["nat_fallen_wood"] = "fallen_wood",
        ["nat_igapo_roots"] = "igapo_roots",
        ["nat_leafcutter_anthill"] = "leafcutter_anthill",
        ["nat_termite_mound"] = "termite_mound",
        ["nat_mist_fungus"] = "mist_fungus",
        ["nat_giant_water_lily"] = "giant_water_lily",
        ["nat_thorn_bush_vine"] = "thorn_bush_vine",
        ["nat_quarry_rocks"] = "quarry_rock",
        ["nat_river_stones"] = "river_stone",
    };

    public static IReadOnlyList<NatureEntry> All => Entries;

    public static bool TryGet(string id, out NatureEntry entry) => ById.TryGetValue(id, out entry!);

    /// <summary>
    /// Maps a Tiled prop or scatter asset ID (and reusable-pack roll) to its <see cref="NatureEntry.Id"/>, or <c>null</c>
    /// when the asset is not a biological nature item (e.g. village structures).
    /// </summary>
    public static string? ResolveNatureId(string assetId, bool isTreeLayer = false, int variantRoll = 0)
    {
        if (string.IsNullOrEmpty(assetId))
            return null;

        if (string.Equals(assetId, ReusableNaturePack, StringComparison.Ordinal))
        {
            if (isTreeLayer)
                return "canopy_tree";

            float roll = (variantRoll & 0xffff) / 65535f;
            if (roll < PackRockShare)
                return "river_stone";
            if (roll < PackBushShareEnd)
                return "undergrowth_bush";
            if (roll < PackFernShareEnd)
                return "fern";
            return "wildflower";
        }

        return DirectAssetMap.TryGetValue(assetId, out string? natureId) ? natureId : null;
    }

    private static NatureEntry Create(string id, string categoryKey, float radiusMeters) => new(
        id,
        $"nature.{id}.name",
        $"nature.{id}.subtitle",
        categoryKey,
        $"nature.{id}.summary",
        $"nature.{id}.role",
        $"nature.{id}.source",
        radiusMeters);
}
