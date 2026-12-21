using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Client.Rendering.Terrain;
using AmazoniaSombria.Client.Rendering.Vegetation;
using AmazoniaSombria.Client.Rendering.Water;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Composition root of the continuous Tiled world (§8.20): loads the ground textures once, creates the pass renderers
/// and wires the three collaborators that build and hold the world data (R7-12):
/// - <see cref="TerrainMeshBuilder"/>: the terrain chunks and their live ground colour;
/// - <see cref="WaterMeshBuilder"/>: the water and river meshes;
/// - <see cref="SceneryPlacement"/>: vegetation, structures, Root Seals, bridge decks, plant stages and blob shadows.
/// It draws nothing: the Opaque and GroundDecals passes call <see cref="TerrainRenderer"/>,
/// <see cref="VegetationRenderer"/> and the scenery's shadow renderer with the data the collaborators hold.
/// </summary>
public sealed class WorldBuilder : IDisposable
{
    private const string GroundTextureAssetId = "tex_ground_forest";
    private const string ForestNormalRoughnessAssetId = "tex_ground_forest_nr";
    private const string IgapoMudTextureAssetId = "tex_ground_igapo_mud";
    private const string QuarryStoneTextureAssetId = "tex_ground_quarry_stone";
    private const string CraterAshTextureAssetId = "tex_ground_crater_ash";

    private readonly GraphicsDevice _device;
    private readonly TerrainField _terrain;
    private readonly AssetCatalog? _catalog;
    private readonly ILog? _log;
    // Every texture of the world (ground layers, bark, leaves, model textures), cached by file so one shared by several
    // models uploads once, and owned here so the world frees them together (R6-16).
    private readonly AssetScope _textures = new("WorldBuilder");
    private readonly TerrainRenderer _terrainRenderer;
    private readonly VegetationRenderer _vegetationRenderer;
    private readonly WaterMeshBuilder _water;
    private readonly TerrainMeshBuilder _terrainMesh;
    private readonly SceneryPlacement _scenery;
    private readonly WindField _wind = new();
    private float _worldTime;

    public Vector3 PlayerSpawn { get; }
    public int NatureInstanceCount => _scenery.NatureInstanceCount;
    public IReadOnlyList<WaterMeshData> WaterMeshes => _water.Meshes;
    public float WorldTime => _worldTime;

    /// <summary>The map's wind (D42), so leaf-shedding effects drift the same way the canopies lean.</summary>
    public WindField Wind => _wind;

    /// <summary>The terrain chunks, drawn by <see cref="TerrainRenderer"/> in the OpaqueStatic pass.</summary>
    internal TerrainMeshBuilder Terrain => _terrainMesh;

    /// <summary>The scenery data, drawn by <see cref="VegetationRenderer"/> (OpaqueStatic) and its shadow renderer (GroundDecals).</summary>
    internal SceneryPlacement Scenery => _scenery;

    internal TerrainRenderer TerrainRenderer => _terrainRenderer;
    internal VegetationRenderer VegetationRenderer => _vegetationRenderer;

    /// <summary>A crown that can shed leaves (D42): its centre, how wide it is and the ground beneath it.</summary>
    public readonly record struct Canopy(Vector3 Centre, float Radius, float GroundY);

    /// <param name="catalog">Asset catalog (I-19): ground textures, nature pack and the category of every model id.</param>
    /// <param name="resolveModelVariants">Catalog asset id → its existing .obj files (*_01 then *_02...), empty when the asset has no file yet.</param>
    /// <param name="flora">Registry that owns the life stage of every destructible plant placed here (§4.4).</param>
    /// <param name="collision">Blocker sizes of trunks, rocks and footprints (<c>balance_constants</c>).</param>
    /// <param name="precomputedPlants">Optional CPU-generated vegetation scatter from <c>LoadingScene</c> background task (§6.4).</param>
    public WorldBuilder(GraphicsDevice device, string contentRoot, TerrainField terrain, WorldLayout layout,
        SpatialHashGrid spatial, FloraRegistry flora, AssetCatalog? catalog, Func<string, IReadOnlyList<string>> resolveModelVariants,
        SceneryCollisionProfile collision, ILog? log = null, List<ScatterPoint>? precomputedPlants = null)
    {
        _device = device;
        _terrain = terrain;
        _catalog = catalog;
        _log = log;

        try
        {
            // D45: authored forest floor texture (tex_ground_forest), or the procedural detail when unavailable.
            var groundTexture = TryLoadGroundTexture();
            bool hasTerrainTexture = groundTexture is not null;
            var terrainDetail = groundTexture ?? _textures.Track(ProceduralTextures.TerrainDetail(device, 128, 73));
            var igapoMud = TryLoadGroundTexture(IgapoMudTextureAssetId);
            var quarryStone = TryLoadGroundTexture(QuarryStoneTextureAssetId);
            var craterAsh = TryLoadGroundTexture(CraterAshTextureAssetId);
            var forestNormalRoughness = TryLoadGroundTexture(ForestNormalRoughnessAssetId);

            _terrainRenderer = new TerrainRenderer(device, contentRoot, terrainDetail,
                igapoMud ?? terrainDetail, quarryStone ?? terrainDetail, craterAsh ?? terrainDetail,
                hasTerrainTexture ? forestNormalRoughness : null, log); // the maps only match the authored albedo
            _vegetationRenderer = new VegetationRenderer(device, contentRoot, log);

            _scenery = new SceneryPlacement(device, layout, terrain, spatial, flora, catalog, resolveModelVariants,
                collision, _textures, log);
            _scenery.LoadNaturePack();
            _water = new WaterMeshBuilder(device, layout, terrain);
            _water.Build();
            _terrainMesh = new TerrainMeshBuilder(device, layout, terrain, _water, hasTerrainTexture);
            _terrainMesh.Build();
            _scenery.BuildBridgeDecks();
            _scenery.BuildRootSealWalls();
            _scenery.AddRegionBlockers();
            var plants = precomputedPlants ?? VegetationScatter.Generate(layout, terrain);
            _log?.Info("World", "Vegetation: " + string.Join(", ", plants.GroupBy(p => $"{p.AssetId}/{p.Layer}")
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}={g.Count()}")));
            _scenery.PopulateVegetation(plants);
        }
        catch
        {
            Dispose();
            throw;
        }

        var start = layout.PlayerStarts.Count > 0 ? layout.PlayerStarts[0].Position : new Vector2(layout.Width / 2f, layout.Depth / 2f);
        PlayerSpawn = new Vector3(start.X, _terrain.GetHeight(start.X, start.Y), start.Y);
    }

    private Texture2D? TryLoadGroundTexture(string assetId = GroundTextureAssetId)
    {
        if (_catalog is null || !_catalog.Entries.ContainsKey(assetId))
        {
            _log?.Warn("World", $"'{assetId}' is not in the catalog; the ground uses its fallback texture.");
            return null;
        }
        try
        {
            return TextureLoader.LoadWithMipmaps(_device, _catalog.ResolvePath(assetId), _textures, true, false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            _log?.Warn("World", $"Ground texture '{assetId}' unavailable ({ex.Message}); the ground uses its fallback texture.");
            return null;
        }
    }

    /// <summary>Forest floor normal and roughness maps; off only to compare cost and look.</summary>
    public bool TerrainNormalMapsEnabled
    {
        get => _terrainRenderer.NormalMapsEnabled;
        set => _terrainRenderer.NormalMapsEnabled = value;
    }

    public void Update(float dt)
    {
        _worldTime += dt;
        _wind.Update(dt);
        _scenery.FollowWaterLevel();
    }

    /// <summary>Refreshes the ground colour of the chunks near a point (see <see cref="TerrainMeshBuilder.RefreshGroundColoursNear"/>).</summary>
    public void RefreshGroundColoursNear(Vector3 centre, float radiusMetres) =>
        _terrainMesh.RefreshGroundColoursNear(centre, radiusMetres);

    /// <summary>Bakes every blob shadow cell now (end of loading), so the first frames do not bake them all at once.</summary>
    public void BakeGroundShadows(in LightingState lighting) => _scenery.BakeGroundShadows(lighting);

    /// <inheritdoc cref="SceneryPlacement.CollectCanopiesNear"/>
    public void CollectCanopiesNear(Vector3 centre, float radius, List<Canopy> into) =>
        _scenery.CollectCanopiesNear(centre, radius, into);

    /// <inheritdoc cref="SceneryPlacement.ApplyRootSeals"/>
    public void ApplyRootSeals(Func<string, bool> isZoneUnlocked, SpatialHashGrid spatial) =>
        _scenery.ApplyRootSeals(isZoneUnlocked, spatial);

    /// <inheritdoc cref="SceneryPlacement.OpenRootSeals"/>
    public void OpenRootSeals(string zoneId, SpatialHashGrid spatial) => _scenery.OpenRootSeals(zoneId, spatial);

    /// <inheritdoc cref="SceneryPlacement.AddLandmarkTree"/>
    public void AddLandmarkTree(Vector2 position, float yaw, float scale, SpatialHashGrid spatial) =>
        _scenery.AddLandmarkTree(position, yaw, scale, spatial);

    /// <inheritdoc cref="SceneryPlacement.AddStructure(string,string,Vector3,float,float,bool,SpatialHashGrid)"/>
    public int AddStructure(string assetId, string objPath, Vector3 position, float yaw, float scale, bool collides, SpatialHashGrid spatial) =>
        _scenery.AddStructure(assetId, objPath, position, yaw, scale, collides, spatial);

    /// <inheritdoc cref="SceneryPlacement.AddStructure(string,string,Vector3,float,float,float,SpatialHashGrid)"/>
    public void AddStructure(string assetId, string objPath, Vector3 position, float yaw, float blockerRadius, float blockerHeight, SpatialHashGrid spatial) =>
        _scenery.AddStructure(assetId, objPath, position, yaw, blockerRadius, blockerHeight, spatial);

    /// <inheritdoc cref="SceneryPlacement.SetStructurePose"/>
    public void SetStructurePose(int handle, Vector3 position, float yaw, float scale) =>
        _scenery.SetStructurePose(handle, position, yaw, scale);

    /// <inheritdoc cref="SceneryPlacement.ApplyFloraChanges"/>
    public void ApplyFloraChanges() => _scenery.ApplyFloraChanges();

    /// <inheritdoc cref="SceneryPlacement.ApplyFloraStage"/>
    public void ApplyFloraStage(FloraId id, FloraStage stage) => _scenery.ApplyFloraStage(id, stage);

    /// <inheritdoc cref="SceneryPlacement.EnumerateMapFootprints"/>
    public IEnumerable<MapFootprint> EnumerateMapFootprints() => _scenery.EnumerateMapFootprints();

    public void Dispose()
    {
        _terrainRenderer?.Dispose();
        _vegetationRenderer?.Dispose();
        _scenery?.Dispose();
        _terrainMesh?.Dispose();
        _water?.Dispose();
        _textures.Dispose();
    }
}
