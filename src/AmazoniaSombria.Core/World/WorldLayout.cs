using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Ground material of a 1 m cell (ESPECIFICACAO_TECNICA §8.20.5). The order matches the Tiled tileset and only
/// grows at the end, because the tile index is what the maps store.
/// </summary>
public enum GroundMaterial : byte
{
    ForestFloor,
    IgapoMud,
    QuarryStone,
    CraterAsh,
    Grass,
    Riverbed,
    TrailDirt,
}

/// <summary>Axis-aligned rectangle on the ground plane, in global meters (x east, z south).</summary>
public readonly record struct WorldRect(float X, float Z, float Width, float Depth)
{
    public float MaxX => X + Width;
    public float MaxZ => Z + Depth;

    public bool Contains(float x, float z) => x >= X && x < MaxX && z >= Z && z < MaxZ;

    public static WorldRect FromPoints(IReadOnlyList<Vector2> points)
    {
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var p in points)
        {
            minX = MathF.Min(minX, p.X);
            minZ = MathF.Min(minZ, p.Y);
            maxX = MathF.Max(maxX, p.X);
            maxZ = MathF.Max(maxZ, p.Y);
        }
        return new WorldRect(minX, minZ, maxX - minX, maxZ - minZ);
    }
}

/// <summary>One Tiled region map placed in the world (§8.20.1).</summary>
public sealed record RegionLayout(string ZoneId, int Seed, WorldRect Bounds);

/// <summary>Closed outline on the ground plane (global meters; Vector2.Y is world Z).</summary>
public sealed record WorldShape(string Name, IReadOnlyList<Vector2> Outline)
{
    public WorldRect Bounds { get; } = WorldRect.FromPoints(Outline);

    public bool Contains(float x, float z)
    {
        if (!Bounds.Contains(x, z))
            return false;
        bool inside = false;
        for (int i = 0, j = Outline.Count - 1; i < Outline.Count; j = i++)
        {
            var a = Outline[i];
            var b = Outline[j];
            if ((a.Y > z) != (b.Y > z) && x < (b.X - a.X) * (z - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }
}

/// <summary>Still water: lake, pool or flooded igapó (`Water` objects). Surface and depth come from the relief tool.</summary>
public sealed record WaterBodyLayout(string ZoneId, WorldShape Shape, float SurfaceY, float DepthMeters);

/// <summary>River centre-line point with its water surface and width (`River` chains, §8.20.7).</summary>
public readonly record struct RiverPoint(Vector2 Position, float SurfaceY, float WidthMeters);

public sealed record RiverLayout(string Name, IReadOnlyList<RiverPoint> Points);

/// <summary>Hand-placed scenery (`Prop`). The asset catalog decides whether it is a 3D model or a sprite.</summary>
public sealed record PropPlacement(
    string ZoneId,
    string Name,
    string AssetId,
    Vector2 Position,
    float YawRadians,
    float Scale,
    bool Collides,
    bool Destructible,
    float MaxHealth,
    string? Variant = null);

/// <summary>Where a boss waits to be fought at any time (`BossArena`, V102).</summary>
public sealed record BossArenaLayout(string ZoneId, string EnemyId, Vector2 Position);

/// <summary>
/// A corridor where no vegetation grows (`ClearPath`, §8.20.8): the old footpaths stay walkable and open without
/// being painted on the ground or drawn on the map.
/// </summary>
public sealed record ClearPathLayout(string ZoneId, string Name, IReadOnlyList<Vector2> Points, float WidthMeters);

/// <summary>
/// Vegetation scatter area (`ScatterArea`, §8.20.8). Seed = region seed combined with the area name.
/// <see cref="OnWater"/> areas place floating plants (water lilies) on water surfaces only. With
/// <see cref="EdgeFalloffMeters"/> &gt; 0 the density fades to zero over that inner band of the outline, so neighbouring
/// areas overlap and their species interleave (D28).
/// </summary>
public sealed record ScatterAreaLayout(
    string ZoneId,
    WorldShape Shape,
    int Seed,
    IReadOnlyList<string> AssetIds,
    float DensityPerSquareMeter,
    float MinSpacingMeters,
    float ScaleMin,
    float ScaleMax,
    bool OnWater = false,
    float EdgeFalloffMeters = 0f);

public sealed record PlayerStartPlacement(string SpawnId, Vector2 Position);

public sealed record CampfirePlacement(string CampfireId, Vector2 Position);

public sealed record NpcPlacement(string NpcId, Vector2 Position);

public sealed record ShopPlacement(string ShopId, Vector2 Position);

/// <summary>
/// Map enemy spawner (`Spawner`, §8.20.6). <see cref="FromMissionId"/> (null = always) keeps it empty until that
/// mission has started: a newly introduced enemy does not roam the map before its mission presents it (Q-17).
/// </summary>
public sealed record SpawnerPlacement(
    string ZoneId,
    string Name,
    string EnemyId,
    int Count,
    float PatrolRadiusMeters,
    bool NightOnly,
    Vector2 Position,
    string? FromMissionId = null);

/// <summary>Root Seal barrier: blocks its rectangle while <see cref="ZoneId"/> is still locked (R-10).</summary>
public sealed record RootSealPlacement(string ZoneId, WorldRect Bounds);

public sealed record ObjectiveMarkerPlacement(string ObjectiveId, Vector2 Position);

public sealed record TriggerPlacement(string TriggerId, bool Once, WorldShape Shape);

/// <summary>
/// Biome atmosphere area (`Atmosphere`, §8.20.11): fog, light and ambience bed of <see cref="PresetId"/>, full inside
/// the outline and fading out over <see cref="BlendMeters"/> outside it. Applied in layout order, later areas win.
/// </summary>
public sealed record AtmosphereAreaLayout(string ZoneId, WorldShape Shape, string PresetId, float BlendMeters);

/// <summary>Hand-placed positional ambience (`AmbientEmitter`, §8.24.2); schedule is `always`, `daylight` or `nightfall`.</summary>
public sealed record AmbientEmitterPlacement(string ZoneId, string CueId, string Schedule, float Gain, Vector2 Position);

/// <summary>
/// Map pickup (`Pickup`, §8.20.12). <see cref="Key"/> = "&lt;zone_id&gt;:&lt;Tiled object id&gt;" identifies it in the
/// save. <see cref="MissionId"/> (null = always) limits it to while that mission is active.
/// </summary>
public sealed record PickupPlacement(
    string Key,
    string ZoneId,
    string ItemId,
    int Quantity,
    string? MissionId,
    bool Respawn,
    string? Variant,
    Vector2 Position);

/// <summary>Interaction point of a Fear Trace (`Clue`, §8.20.12); the scene around it is made of props.</summary>
public sealed record CluePlacement(string ZoneId, string DialogueId, float RadiusMeters, Vector2 Position);

/// <summary>
/// Engine-neutral, immutable model of the whole continuous world (§8.20.2), in global meters with the origin at the
/// world's north-west corner. Built by Infrastructure/Tiled from the Tiled maps; Core never sees Tiled types.
/// </summary>
public sealed class WorldLayout
{
    public required float Width { get; init; }
    public required float Depth { get; init; }
    public required IReadOnlyList<RegionLayout> Regions { get; init; }
    public required GroundMaterialGrid Ground { get; init; }

    /// <summary>Global relief, or null when the generated heightfield is not available (map validation only).</summary>
    public Heightfield? Heights { get; init; }

    public required IReadOnlyList<WorldShape> Blockers { get; init; }
    public required IReadOnlyList<WorldShape> Cover { get; init; }
    public required IReadOnlyList<WaterBodyLayout> WaterBodies { get; init; }
    public required IReadOnlyList<RiverLayout> Rivers { get; init; }
    public required IReadOnlyList<ScatterAreaLayout> ScatterAreas { get; init; }
    public IReadOnlyList<ClearPathLayout> ClearPaths { get; init; } = [];
    public IReadOnlyList<BossArenaLayout> BossArenas { get; init; } = [];
    public required IReadOnlyList<PropPlacement> Props { get; init; }
    public required IReadOnlyList<PlayerStartPlacement> PlayerStarts { get; init; }
    public required IReadOnlyList<CampfirePlacement> Campfires { get; init; }
    public required IReadOnlyList<NpcPlacement> Npcs { get; init; }
    public required IReadOnlyList<ShopPlacement> Shops { get; init; }
    public required IReadOnlyList<SpawnerPlacement> Spawners { get; init; }
    public required IReadOnlyList<RootSealPlacement> RootSeals { get; init; }
    public required IReadOnlyList<ObjectiveMarkerPlacement> ObjectiveMarkers { get; init; }
    public required IReadOnlyList<TriggerPlacement> Triggers { get; init; }
    public IReadOnlyList<AtmosphereAreaLayout> Atmospheres { get; init; } = [];
    public IReadOnlyList<AmbientEmitterPlacement> AmbientEmitters { get; init; } = [];
    public IReadOnlyList<PickupPlacement> Pickups { get; init; } = [];
    public IReadOnlyList<CluePlacement> Clues { get; init; } = [];
}
