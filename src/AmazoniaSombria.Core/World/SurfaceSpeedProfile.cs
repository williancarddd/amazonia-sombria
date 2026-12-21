using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Movement speed multiplier per ground material. Mud drags; a trail packed hard by traffic
/// runs slightly faster than untouched litter, which is what makes the trail the player wears in with
/// <see cref="SurfaceChannel.Trample"/> worth using. Water stays neutral (1.0).
/// </summary>
/// <remarks>
/// Authoritative values live in <c>balance_constants</c>; the <c>Default*</c> fallbacks mirror
/// <c>data/seed/004_balance_constants.sql</c> and only apply when no content database is loaded.
/// </remarks>
public sealed record SurfaceSpeedProfile(
    float ForestFloor,
    float Dirt,
    float Mud,
    float Stone,
    float Wood,
    float Water,
    float Grass,
    float ShallowWater,
    float Riverbed,
    float Ash)
{
    public const float DefaultForestFloor = 1.00f;

    /// <summary>A packed trail is the fastest ground in the forest: earned speed, not free speed.</summary>
    public const float DefaultDirt = 1.06f;

    /// <summary>Deep mud is the worst footing short of swimming.</summary>
    public const float DefaultMud = 0.62f;

    public const float DefaultStone = 1.00f;
    public const float DefaultWood = 1.02f;
    public const float DefaultWater = 1.00f;
    public const float DefaultGrass = 0.96f;
    public const float DefaultShallowWater = 1.00f;
    public const float DefaultRiverbed = 0.92f;
    public const float DefaultAsh = 0.88f;

    /// <summary>Fallback profile used when no content database is available.</summary>
    public static SurfaceSpeedProfile Default { get; } = new(
        DefaultForestFloor, DefaultDirt, DefaultMud, DefaultStone, DefaultWood,
        DefaultWater, DefaultGrass, DefaultShallowWater, DefaultRiverbed, DefaultAsh);

    /// <summary>Reads the authoritative multipliers from <c>balance_constants</c>.</summary>
    public static SurfaceSpeedProfile FromBalance(GameDataSet data) => new(
        data.GetConstant("surface_speed_forest_floor"),
        data.GetConstant("surface_speed_dirt"),
        data.GetConstant("surface_speed_mud"),
        data.GetConstant("surface_speed_stone"),
        data.GetConstant("surface_speed_wood"),
        data.GetConstant("surface_speed_water"),
        data.GetConstant("surface_speed_grass"),
        data.GetConstant("surface_speed_shallow_water"),
        data.GetConstant("surface_speed_riverbed"),
        data.GetConstant("surface_speed_ash"));

    /// <summary>Speed multiplier for one material.</summary>
    public float MultiplierFor(SurfaceMaterial material) => material switch
    {
        SurfaceMaterial.ForestFloor => ForestFloor,
        SurfaceMaterial.Dirt => Dirt,
        SurfaceMaterial.Mud => Mud,
        SurfaceMaterial.Stone => Stone,
        SurfaceMaterial.Wood => Wood,
        SurfaceMaterial.Water => Water,
        SurfaceMaterial.Grass => Grass,
        SurfaceMaterial.ShallowWater => ShallowWater,
        SurfaceMaterial.Riverbed => Riverbed,
        SurfaceMaterial.Ash => Ash,
        _ => 1f,
    };
}
