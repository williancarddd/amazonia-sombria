using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Collision sizes of the static scenery (R7-16, V41): how big a blocker a trunk, a rock or a structure footprint gets,
/// and which plants count as trees for their health (W8 review N9). They decide where actors can walk and path and how
/// long felling takes, so they are gameplay numbers and come from <c>balance_constants</c>.
/// </summary>
/// <param name="TreeTrunkRadiusMetres">Trunk blocker radius of a scale-1 pack tree.</param>
/// <param name="TreeTrunkHeightMetres">Trunk blocker height of a scale-1 pack tree.</param>
/// <param name="LandmarkTrunkRadiusMetres">Trunk blocker radius of a scale-1 landmark tree stand-in.</param>
/// <param name="LandmarkTrunkHeightMetres">Trunk blocker height of a scale-1 landmark tree stand-in.</param>
/// <param name="RockWidthShare">Rock blocker radius as a share of the rock model's width.</param>
/// <param name="RockHeightShare">Rock blocker height as a share of the rock model's height.</param>
/// <param name="RockMinHeightMetres">Lowest rock blocker height.</param>
/// <param name="FootprintShare">Blocker radius of catalog plants and structures as a share of their ground footprint extent.</param>
/// <param name="PlantBlockingHeightMetres">Catalog plants taller than this block movement with their footprint.</param>
/// <param name="LandmarkHealthMultiplier">Health of a landmark tree stand-in as a multiple of a tree's.</param>
/// <param name="TreeHealthMinHeightMetres">Catalog plants taller than this (after scale) have a tree's health, lower ones an undergrowth plant's.</param>
public sealed record SceneryCollisionProfile(
    float TreeTrunkRadiusMetres,
    float TreeTrunkHeightMetres,
    float LandmarkTrunkRadiusMetres,
    float LandmarkTrunkHeightMetres,
    float RockWidthShare,
    float RockHeightShare,
    float RockMinHeightMetres,
    float FootprintShare,
    float PlantBlockingHeightMetres,
    float LandmarkHealthMultiplier,
    float TreeHealthMinHeightMetres)
{
    /// <summary>The seeded values, for tools and tests that run without the content database.</summary>
    public static SceneryCollisionProfile Default { get; } = new(0.36f, 3.8f, 0.95f, 5.2f, 0.35f, 0.75f, 0.7f, 0.4f, 1.5f, 3f, 2.5f);

    public static SceneryCollisionProfile FromBalance(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new SceneryCollisionProfile(
            data.GetConstant("world_tree_trunk_radius_m"),
            data.GetConstant("world_tree_trunk_height_m"),
            data.GetConstant("world_landmark_trunk_radius_m"),
            data.GetConstant("world_landmark_trunk_height_m"),
            data.GetConstant("world_rock_blocker_width_share"),
            data.GetConstant("world_rock_blocker_height_share"),
            data.GetConstant("world_rock_blocker_min_height_m"),
            data.GetConstant("world_footprint_blocker_share"),
            data.GetConstant("world_plant_blocking_height_m"),
            data.GetConstant("world_landmark_health_mult"),
            data.GetConstant("world_tree_health_min_height_m"));
    }
}
