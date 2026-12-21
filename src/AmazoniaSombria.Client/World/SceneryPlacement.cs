using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Decals;
using AmazoniaSombria.Client.Rendering.Lighting;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Places the static 3D scenery of the world (§8.20, §8.22) and owns its data: the model batches and their instances,
/// the deterministic vegetation of the ScatterAreas (<see cref="VegetationScatter"/>, classified by
/// <see cref="SceneryClassifier"/>), catalogued structures and landmarks, region-border blockers, Root Seals (visible
/// and blocking while their zone is locked), river bridge decks, plant life stages (<see cref="FloraRegistry"/>) and
/// the blob shadow casters. <see cref="VegetationRenderer"/> and <see cref="GroundShadowRenderer"/> draw what it
/// holds (R7-12).
/// </summary>
internal sealed class SceneryPlacement : IDisposable
{
    private const float BlockerHalfHeight = 60f;
    private const string ReusableNaturePack = VegetationScatter.ReusableNaturePack;
    private const string RootSealAssetId = "str_root_seal";
    private const float BridgeDeckFraction = 0.24f; // deck surface height as a fraction of the bridge module height

    /// <summary>Structures sink this far, in metres, so uneven terrain never shows a gap under the base.</summary>
    private const float StructureSinkMetres = 0.04f;

    /// <summary>Falling leaves are born at this share of the tree height, spread over this share of its half-width.</summary>
    private const float CrownCentreHeightShare = 0.76f;
    private const float CrownSpreadShare = 0.78f;

    /// <summary>Blob shadow half-size as a share of the caster's width, and the smallest blob of a whole caster, in metres.</summary>
    private const float ShadowRadiusShare = 0.44f;
    private const float MinShadowRadiusMetres = 1.3f;

    /// <summary>Rigid nature taller than this (model metres) reads as a rock on the map; lower as undergrowth.</summary>
    private const float MapRockMinHeightMetres = 1.2f;

    /// <summary>Catalogued Root Seal barrier tied to a zone lock and spatial blocker.</summary>
    private sealed class RootSealGroup
    {
        public required string ZoneId;
        public required BoundingBox Blocker;
        public int BlockerHandle = -1;
        public bool Visible = true;
        public List<(int Batch, int Index)> Instances = new();
    }

    /// <summary>
    /// Ties one registered plant to the instance that draws it and the blocker that stops actors walking through it,
    /// so a stage change (felled, sprout, sapling) can resize both. Indexed by <c>FloraId.Value</c>.
    /// </summary>
    private readonly record struct FloraBinding(int Batch, int Index, Matrix BaseWorld, int BlockerHandle, BoundingBox BaseBlocker);

    private readonly GraphicsDevice _device;
    private readonly TerrainField _terrain;
    private readonly WorldLayout _layout;
    private readonly AssetCatalog? _catalog;
    private readonly SceneryCollisionProfile _collision;
    private readonly ILog? _log;
    private readonly SpatialHashGrid _spatial;
    private readonly FloraRegistry _flora;
    private readonly Func<string, IReadOnlyList<string>> _resolveModelVariants;
    private readonly AssetScope _textures;
    private readonly GroundShadowRenderer _shadows;
    private readonly List<(int Batch, int Index)>?[] _shadowCellMembers;
    private readonly List<SolidMesh> _solids = new();
    private readonly List<RootSealGroup> _rootSealGroups = new();
    private readonly List<SceneryBatch> _batches = new();
    private readonly Dictionary<string, int> _structureIndexByPath = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reportedMissingAssets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<int>> _speciesModels = new(StringComparer.Ordinal);
    private readonly List<FloraBinding> _floraBindings = new(1024);
    private readonly List<(int Batch, int Index, Matrix BaseWorld)> _floating = new(); // lilies ride the water level
    private float _appliedSeasonOffset;

    /// <param name="textures">Scene-lifetime texture scope: a bark, leaf or model texture shared by several models uploads once (R6-16).</param>
    /// <param name="catalog">Asset catalog (I-19): nature pack and the category of every model id.</param>
    /// <param name="resolveModelVariants">Catalog asset id → its existing .obj files (*_01 then *_02...), empty when the asset has no file yet.</param>
    /// <param name="flora">Registry that owns the life stage of every destructible plant placed here (§4.4).</param>
    /// <param name="collision">Blocker sizes of trunks, rocks and footprints (<c>balance_constants</c>).</param>
    public SceneryPlacement(GraphicsDevice device, WorldLayout layout, TerrainField terrain, SpatialHashGrid spatial,
        FloraRegistry flora, AssetCatalog? catalog, Func<string, IReadOnlyList<string>> resolveModelVariants,
        SceneryCollisionProfile collision, AssetScope textures, ILog? log)
    {
        _device = device;
        _layout = layout;
        _terrain = terrain;
        _spatial = spatial;
        _flora = flora;
        _catalog = catalog;
        _resolveModelVariants = resolveModelVariants;
        _collision = collision;
        _textures = textures;
        _log = log;
        _shadows = new GroundShadowRenderer(device, layout.Width, layout.Depth, terrain.GetGroundHeight, CollectShadowBlobs);
        _shadowCellMembers = new List<(int Batch, int Index)>?[_shadows.CellCount];
    }

    /// <summary>Placed vegetation instances (the HUD counts them).</summary>
    public int NatureInstanceCount { get; private set; }

    /// <summary>The blob shadows of the scenery, drawn in the <c>GroundDecals</c> pass.</summary>
    public GroundShadowRenderer Shadows => _shadows;

    /// <summary>Every loaded model with its instances, for <see cref="VegetationRenderer"/>.</summary>
    public IReadOnlyList<SceneryBatch> Batches => _batches;

    /// <summary>Bridge decks and procedural Root Seal walls, drawn with the terrain.</summary>
    public IReadOnlyList<SolidMesh> Solids => _solids;

    /// <summary>Catalog category of an asset id, or empty when unknown (unknown models are rigid).</summary>
    private string CategoryOf(string assetId) =>
        _catalog is not null && _catalog.Entries.TryGetValue(assetId, out var entry) ? entry.Category : string.Empty;

    /// <summary>Bakes every blob shadow cell now (end of loading), so the first frames do not bake them all at once.</summary>
    public void BakeGroundShadows(in LightingState lighting) => _shadows.BakeAll(lighting);

    /// <summary>The region borders of the Tiled layout become static blockers.</summary>
    public void AddRegionBlockers()
    {
        foreach (var blocker in _layout.Blockers)
            _spatial.AddStaticBlocker(Blocker(blocker.Bounds));
    }

    /// <summary>The landmark stand-in is the pack's twisted tree enlarged this much (its health multiple is a balance constant).</summary>
    private const float LandmarkStandInScale = 2.2f;
    private const float LandmarkSinkMetres = 0.25f;
    private static readonly Vector3 LandmarkBarkTint = new(0.75f, 0.68f, 0.62f);

    /// <summary>How deep each kind of scattered plant is sunk into the ground, in metres, so no base floats on a slope.</summary>
    private const float TreeSinkMetres = 0.12f;
    private const float RockSinkPerScaleMetres = 0.18f;
    private const float BushSinkMetres = 0.08f;
    private const float FernSinkMetres = 0.05f;
    private const float FlowerSinkMetres = 0.04f;
    private const float SpeciesSinkMetres = 0.08f;
    private const float LilyFloatMetres = 0.02f;

    /// <summary>Bark and leaf tint of a pack tree, multiplied by the scatter point's shade.</summary>
    private static readonly Vector3 PackBarkTint = new(0.78f, 0.72f, 0.66f);
    private static readonly Vector3 PackLeafTint = new(0.96f, 1.00f, 0.92f);

    /// <summary>Undergrowth mix of the pack (cumulative shares of the roll): ~26% rocks, 33% bushes, 28% ferns, 13% flowers.</summary>
    private const float RockShare = NatureLoreCatalog.PackRockShare;
    private const float BushShareEnd = NatureLoreCatalog.PackBushShareEnd;
    private const float FernShareEnd = NatureLoreCatalog.PackFernShareEnd;

    /// <summary>Out of every 10 bushes, this many carry flowers.</summary>
    private const int FloweringBushesPerTen = 3;

    /// <summary>
    /// Scatter scale → pack rock scale: rocks spread wider than the scatter range (base + slope · (scale − origin)).
    /// </summary>
    private const float ScatterScaleOrigin = 0.8f;
    private const float RockScaleBase = 0.75f;
    private const float RockScaleSlope = 1.3f;

    /// <summary>
    /// Fern_1.obj is authored ~4.7x larger than its neighbours (9.05 units across against 1.91 for Bush_Common):
    /// this scale range gives the bush's own footprint (1.6-2.9 m), knee height to the player.
    /// </summary>
    private const float FernScaleMin = 0.18f;
    private const float FernScaleSpan = 0.14f;
    private const float FernScaleInputSpan = 0.7f;

    /// <summary>Draw distance of undergrowth models, in metres.</summary>
    private const float BushDrawDistanceMetres = 115f;
    private const float SmallPlantDrawDistanceMetres = 85f;

    private static readonly string[] PackTreeFiles = ["CommonTree_1.obj", "CommonTree_3.obj", "CommonTree_4.obj", "CommonTree_5.obj"];
    private static readonly string[] PackFlowerFiles = ["Flower_3_Group.obj", "Flower_4_Group.obj"];

    // Batch indices of the reusable nature pack (nat_reusable_base_pack); empty / -1 when the pack failed to load.
    private int[] _packTrees = [];
    private int[] _packFlowers = [];
    private int _heroTreeIndex = -1;
    private int _packBush = -1;
    private int _packFloweringBush = -1;
    private int _packFern = -1;


    /// <summary>
    /// The reusable nature pack, resolved through its catalog entry (I-19). A missing or broken file leaves the pack out
    /// (logged): pack scatter points then place nothing instead of crashing the load (R7-08).
    /// </summary>
    public void LoadNaturePack()
    {
        if (_catalog is null || !_catalog.Entries.ContainsKey(ReusableNaturePack))
        {
            _log?.Warn("World", $"'{ReusableNaturePack}' is not in the catalog; its trees and undergrowth are left out.");
            return;
        }

        var packTextures = new List<Texture2D>();
        int firstBatch = _batches.Count;
        try
        {
            string Pack(string folder, string file) => _catalog.ResolvePackFile(ReusableNaturePack, folder, file);
            Texture2D Texture(string file, bool cutout)
            {
                var texture = TextureLoader.LoadWithMipmaps(_device, Pack("Textures", file), _textures, true, cutout);
                packTextures.Add(texture);
                return texture;
            }
            int Register(StaticObjModel model, NaturePackPart part) =>
                AddBatch(model, SceneryClassifier.NatureCategory, ReusableNaturePack, part, isStructure: false, capacity: 32);

            var barkNormal = Texture("Bark_NormalTree.png", false);
            var barkTwisted = Texture("Bark_TwistedTree.png", false);
            var leafNormal = Texture("Leaves_NormalTree.png", true);
            var leafTwisted = Texture("Leaves_TwistedTree.png", true);
            var flowersTex = Texture("Flowers.png", true);
            var leavesTex = Texture("Leaves.png", true);

            // Dense deep-green Amazonian canopy trees.
            var canopyShadow = new Color(18, 38, 26);
            var canopyLit = new Color(58, 92, 52);
            var trees = new List<int>(PackTreeFiles.Length);
            foreach (string f in PackTreeFiles)
                trees.Add(Register(ObjModelLoader.LoadTree(_device, Pack("Trees", f), barkNormal, leafNormal, canopyShadow, canopyLit), NaturePackPart.Tree));

            // Ancient twisted Amazonian tree (also the landmark stand-in).
            int hero = Register(ObjModelLoader.LoadTree(_device, Pack("Trees", "TwistedTree_1.obj"),
                barkTwisted, leafTwisted, new Color(16, 34, 24), new Color(54, 86, 48)), NaturePackPart.Tree);

            // Undergrowth bushes (they rock whole with the wind; trees bend only their crowns).
            var bushLeaf = new StaticObjModel.MaterialSpec(leafTwisted, IsCutout: true, new Color(20, 44, 28), new Color(62, 96, 52), Tintable: true);
            int bush = Register(ObjModelLoader.Load(_device, Pack("Foliage", "Bush_Common.obj"), _ => bushLeaf,
                maxDrawDistance: BushDrawDistanceMetres), NaturePackPart.Bush);

            var bushFlowerLeaf = new StaticObjModel.MaterialSpec(leafNormal, IsCutout: true, new Color(24, 48, 30), new Color(66, 100, 56), Tintable: true);
            var flowerSpec = new StaticObjModel.MaterialSpec(flowersTex, IsCutout: true, new Color(168, 164, 168), new Color(226, 224, 226), Tintable: false);
            int floweringBush = Register(ObjModelLoader.Load(_device, Pack("Foliage", "Bush_Common_Flowers.obj"),
                mtl => mtl.Contains("Flower", StringComparison.OrdinalIgnoreCase) ? flowerSpec : bushFlowerLeaf,
                maxDrawDistance: BushDrawDistanceMetres), NaturePackPart.Bush);

            // Ferns.
            var fernSpec = new StaticObjModel.MaterialSpec(leavesTex, IsCutout: true, new Color(104, 116, 104), new Color(168, 178, 164), Tintable: true);
            int fern = Register(ObjModelLoader.Load(_device, Pack("Foliage", "Fern_1.obj"), _ => fernSpec,
                maxDrawDistance: SmallPlantDrawDistanceMetres), NaturePackPart.Fern);

            // Wildflowers.
            var stemSpec = new StaticObjModel.MaterialSpec(leavesTex, IsCutout: true, new Color(112, 122, 112), new Color(172, 180, 170), Tintable: false);
            var flowers = new List<int>(PackFlowerFiles.Length);
            foreach (string f in PackFlowerFiles)
            {
                flowers.Add(Register(ObjModelLoader.Load(_device, Pack("Foliage", f),
                    mtl => mtl.Contains("Flower", StringComparison.OrdinalIgnoreCase) ? flowerSpec : stemSpec,
                    maxDrawDistance: SmallPlantDrawDistanceMetres), NaturePackPart.Flower));
            }

            _packTrees = trees.ToArray();
            _heroTreeIndex = hero;
            _packBush = bush;
            _packFloweringBush = floweringBush;
            _packFern = fern;
            _packFlowers = flowers.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentException)
        {
            _log?.Warn("World", $"Reusable nature pack unavailable ({ex.Message}); its trees and undergrowth are left out.");
            for (int i = _batches.Count - 1; i >= firstBatch; i--)
            {
                _batches[i].Model.Dispose();
                _batches.RemoveAt(i);
            }
            // The pack loads first, so nothing else shares its textures yet.
            foreach (var texture in packTextures)
                _textures.Release(texture);
        }
    }

    /// <param name="maxHealth">Registers the plant in the flora registry (felled and regrown by gameplay) when above 0.</param>
    private int AddNatureInstance(int batchIndex, Vector3 basePos, float scale, float yaw, Vector3 barkTint, Vector3 leafTint,
        float trunkRadius, float trunkHeight, float sinkY, SpatialHashGrid spatial, float maxHealth = 0f, bool destructible = false)
    {
        var pos = basePos - Vector3.Up * sinkY;
        var world = Matrix.CreateScale(scale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(pos);
        int instanceIndex = _batches[batchIndex].Add(world, barkTint, leafTint);
        RegisterShadowCaster(batchIndex, instanceIndex);
        NatureInstanceCount++;

        int blockerHandle = -1;
        var blockerBox = default(BoundingBox);
        if (trunkRadius > 0f && trunkHeight > 0f)
        {
            var half = new Vector3(trunkRadius * scale, trunkHeight * 0.5f * scale, trunkRadius * scale);
            var center = basePos + Vector3.Up * (trunkHeight * 0.5f * scale);
            blockerBox = new BoundingBox(center - half, center + half);
            blockerHandle = spatial.AddStaticBlocker(blockerBox);
        }

        if (maxHealth > 0f)
        {
            // The registry hands back ids in registration order, which is the order of this list.
            var id = _flora.Register(maxHealth, destructible);
            while (_floraBindings.Count <= id.Value)
                _floraBindings.Add(default);
            _floraBindings[id.Value] = new FloraBinding(batchIndex, instanceIndex, world, blockerHandle, blockerBox);
        }
        return instanceIndex;
    }

    /// <summary>
    /// Instantiates the generated plants. The reusable nature pack (nat_reusable_base_pack) provides the canopy trees and
    /// the undergrowth mix; a tree asset without a model yet is stood in for by the twisted tree; other missing assets
    /// are skipped (logged once).
    /// </summary>
    public void PopulateVegetation(List<ScatterPoint> points)
    {
        var spatial = _spatial;
        bool packLoaded = _packTrees.Length > 0;
        foreach (var p in points)
        {
            float y = _terrain.GetGroundHeight(p.Position.X, p.Position.Y);
            var basePos = new Vector3(p.Position.X, y, p.Position.Y);
            bool pack = string.Equals(p.AssetId, ReusableNaturePack, StringComparison.Ordinal);

            if (!pack && Species(p.AssetId) is { Count: > 0 } variants)
            {
                PlaceSpecies(p, variants, basePos, spatial);
                continue;
            }

            if (!packLoaded)
            {
                ReportMissing(p.AssetId, "the reusable nature pack is unavailable");
                continue;
            }

            if (p.Layer == ScatterLayer.Tree)
            {
                int model = pack ? _packTrees[(p.VariantRoll & 0x7fffffff) % _packTrees.Length] : _heroTreeIndex;
                if (!pack)
                    ReportMissing(p.AssetId, "standing in with the twisted tree");
                float shade = p.Shade;
                AddNatureInstance(model, basePos, p.Scale, p.Yaw,
                    PackBarkTint * shade, PackLeafTint * shade,
                    _collision.TreeTrunkRadiusMetres, _collision.TreeTrunkHeightMetres, TreeSinkMetres, spatial,
                    maxHealth: _flora.Profile.TreeHealth * p.Scale, destructible: true);
                continue;
            }

            if (!pack)
            {
                ReportMissing(p.AssetId, "no undergrowth");
                continue;
            }

            float roll = (p.VariantRoll & 0xffff) / 65535f;
            int variant = (p.VariantRoll >> 16) & 0x7fff;
            if (roll < RockShare)
            {
                var packRocks = Species("nat_river_stones");
                if (packRocks.Count > 0)
                {
                    int modelIdx = packRocks[variant % packRocks.Count];
                    var batch = _batches[modelIdx];
                    float scale = RockScaleBase + (p.Scale - ScatterScaleOrigin) * RockScaleSlope;
                    float sinkY = RockSinkPerScaleMetres * scale;
                    AddNatureInstance(modelIdx, basePos, scale, p.Yaw, new Vector3(p.Shade), Vector3.One,
                        0f, 0f, sinkY, spatial);
                    var box = SceneryCollisionHelper.ComputeRotatedBoundsBlocker(
                        batch.Model.LocalBounds, basePos, scale, p.Yaw, sinkY, batch.WalkableTop);
                    spatial.AddStaticBlocker(box, batch.WalkableTop);
                }
            }
            else if (roll < BushShareEnd)
            {
                int bushIdx = variant % 10 < FloweringBushesPerTen ? _packFloweringBush : _packBush;
                AddNatureInstance(bushIdx, basePos, p.Scale, p.Yaw, Vector3.One, new Vector3(p.Shade), 0f, 0f, BushSinkMetres, spatial,
                    maxHealth: _flora.Profile.UndergrowthHealth, destructible: true);
            }
            else if (roll < FernShareEnd)
            {
                float fernScale = FernScaleMin + Math.Clamp((p.Scale - ScatterScaleOrigin) / FernScaleInputSpan, 0f, 1f) * FernScaleSpan;
                AddNatureInstance(_packFern, basePos, fernScale, p.Yaw, Vector3.One, new Vector3(p.Shade), 0f, 0f, FernSinkMetres, spatial,
                    maxHealth: _flora.Profile.UndergrowthHealth, destructible: true);
            }
            else
            {
                AddNatureInstance(_packFlowers[variant % _packFlowers.Length], basePos, p.Scale, p.Yaw, Vector3.One, Vector3.One,
                    0f, 0f, FlowerSinkMetres, spatial, maxHealth: _flora.Profile.UndergrowthHealth, destructible: true);
            }
        }
    }

    /// <summary>Models of a catalog nature asset (its *_01, *_02... variants), loaded once; empty when not made yet.</summary>
    private List<int> Species(string assetId)
    {
        if (_speciesModels.TryGetValue(assetId, out var cached))
            return cached;
        var models = new List<int>();
        string category = CategoryOf(assetId);
        foreach (string path in _resolveModelVariants(assetId))
        {
            if (!ObjModelLoader.HasMaterialFile(path))
                continue;
            try
            {
                var model = ObjModelLoader.LoadWithMaterials(_device, path, _textures);
                models.Add(AddBatch(model, category, assetId, NaturePackPart.None, isStructure: false, capacity: 64,
                    walkableTop: SceneryCollisionHelper.IsClimbableRock(assetId, path)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                           or FormatException or InvalidOperationException or ArgumentException)
            {
                _log?.Warn("World", $"Model '{path}' of '{assetId}' unavailable ({ex.Message}); variant skipped.");
            }
        }
        _speciesModels[assetId] = models;
        return models;
    }

    private void PlaceSpecies(ScatterPoint p, List<int> variants, Vector3 basePos, SpatialHashGrid spatial)
    {
        int index = variants[(p.VariantRoll & 0x7fffffff) % variants.Count];
        var batch = _batches[index];
        float height = batch.ModelHeight;
        var tint = new Vector3(p.Shade);

        if (p.Layer == ScatterLayer.Floating)
        {
            float surface = _terrain.GetWaterSurface(p.Position.X, p.Position.Y) ?? basePos.Y;
            int lily = AddNatureInstance(index, new Vector3(basePos.X, surface + LilyFloatMetres, basePos.Z), p.Scale, p.Yaw, tint, tint, 0f, 0f, 0f, spatial);
            _floating.Add((index, lily, batch.Instances[lily].World));
            return;
        }

        if (SceneryCollisionHelper.IsSolidRigidNatureProp(p.AssetId))
        {
            AddNatureInstance(index, basePos, p.Scale, p.Yaw, tint, tint, 0f, 0f, SpeciesSinkMetres, spatial,
                maxHealth: 0f, destructible: false);
            var box = SceneryCollisionHelper.ComputeRotatedBoundsBlocker(
                batch.Model.LocalBounds, basePos, p.Scale, p.Yaw, SpeciesSinkMetres, batch.WalkableTop);
            spatial.AddStaticBlocker(box, batch.WalkableTop);
            return;
        }

        // Anything taller than a person blocks with its ground footprint (trunk and roots, rock base).
        float trunkRadius = 0f, trunkHeight = 0f;
        if (height * p.Scale > _collision.PlantBlockingHeightMetres)
        {
            var f = batch.Model.GroundFootprint;
            trunkRadius = MathF.Max(f.Max.X - f.Min.X, f.Max.Z - f.Min.Z) * _collision.FootprintShare;
            trunkHeight = height;
        }
        bool rock = batch.Class.Motion == SceneryMotion.Rigid && height * p.Scale > MapRockMinHeightMetres;
        float health = rock ? 0f
            : height * p.Scale > _collision.TreeHealthMinHeightMetres ? _flora.Profile.TreeHealth * p.Scale
            : _flora.Profile.UndergrowthHealth;
        AddNatureInstance(index, basePos, p.Scale, p.Yaw, tint, tint, trunkRadius, trunkHeight, SpeciesSinkMetres, spatial,
            maxHealth: health, destructible: !rock);
    }

    private void ReportMissing(string assetId, string fallback)
    {
        if (_reportedMissingAssets.Add(assetId))
            _log?.Warn("World", $"Scatter asset '{assetId}' has no model yet; {fallback}.");
    }

    /// <summary>
    /// Fills <paramref name="into"/> with the crowns standing within <paramref name="radius"/> of
    /// <paramref name="centre"/>. This walks every tree instance on the map, so callers refresh it on a
    /// cadence (as the player moves) rather than once per frame. Only canopies with foliage shed leaves.
    /// </summary>
    public void CollectCanopiesNear(Vector3 centre, float radius, List<WorldBuilder.Canopy> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        float radiusSq = radius * radius;

        foreach (var batch in _batches)
        {
            if (!batch.Class.ShedsLeaves)
                continue;
            foreach (var inst in batch.Instances)
            {
                if (!inst.Visible) continue;
                var t = inst.World.Translation;
                if (Vector3.DistanceSquared(new Vector3(t.X, centre.Y, t.Z), centre) > radiusSq) continue;

                var min = inst.Bounds.Min;
                var max = inst.Bounds.Max;
                float height = max.Y - min.Y;
                // The crown sits in the upper third and spreads a little short of the bounding box,
                // so leaves are born under foliage instead of out in the open air beside it.
                float spread = MathF.Max(max.X - min.X, max.Z - min.Z) * 0.5f * CrownSpreadShare;
                into.Add(new WorldBuilder.Canopy(new Vector3(t.X, min.Y + height * CrownCentreHeightShare, t.Z), spread, min.Y));
            }
        }
    }

    /// <summary>Adds the blockers of every Root Seal whose zone is still locked (R-10); call once after loading the save.</summary>
    public void ApplyRootSeals(Func<string, bool> isZoneUnlocked, SpatialHashGrid spatial)
    {
        foreach (var seal in _solids.Where(m => m.SealZoneId is not null))
        {
            seal.Visible = !isZoneUnlocked(seal.SealZoneId!);
            if (seal.Visible)
                seal.SealHandle = spatial.AddStaticBlocker(seal.SealBlocker!.Value);
        }

        foreach (var group in _rootSealGroups)
        {
            group.Visible = !isZoneUnlocked(group.ZoneId);
            SetRootSealGroupVisible(group, group.Visible);
            if (group.Visible)
                group.BlockerHandle = spatial.AddStaticBlocker(group.Blocker);
        }
    }

    /// <summary>The zone was unlocked: its seals stop blocking, disappear and take their shadows with them.</summary>
    public void OpenRootSeals(string zoneId, SpatialHashGrid spatial)
    {
        foreach (var seal in _solids.Where(m => m.SealZoneId == zoneId && m.Visible))
        {
            seal.Visible = false;
            if (seal.SealHandle >= 0)
                spatial.SetBlockerEnabled(seal.SealHandle, false);
        }

        foreach (var group in _rootSealGroups.Where(g => g.ZoneId == zoneId && g.Visible))
        {
            group.Visible = false;
            SetRootSealGroupVisible(group, false);
            if (group.BlockerHandle >= 0)
                spatial.SetBlockerEnabled(group.BlockerHandle, false);
        }
    }

    private void SetRootSealGroupVisible(RootSealGroup group, bool visible)
    {
        foreach (var (batch, index) in group.Instances)
        {
            _batches[batch].SetVisible(index, visible);
            MarkShadowDirty(batch, index);
        }
    }

    /// <summary>Placeholder for a landmark tree whose model is not made yet (e.g. the Samaúma): the large twisted tree.</summary>
    public void AddLandmarkTree(Vector2 position, float yaw, float scale, SpatialHashGrid spatial)
    {
        if (_heroTreeIndex < 0)
            return;
        var basePos = new Vector3(position.X, _terrain.GetGroundHeight(position.X, position.Y), position.Y);
        AddNatureInstance(_heroTreeIndex, basePos, LandmarkStandInScale * scale, yaw, LandmarkBarkTint, Vector3.One,
            _collision.LandmarkTrunkRadiusMetres, _collision.LandmarkTrunkHeightMetres, LandmarkSinkMetres, spatial,
            maxHealth: _flora.Profile.TreeHealth * _collision.LandmarkHealthMultiplier, destructible: false);
    }

    /// <summary>
    /// Catalogued structure with its collision derived from the model bounds (scale applied). Returns a handle for
    /// <see cref="SetStructurePose"/>, or -1 when the model is not available.
    /// </summary>
    public int AddStructure(string assetId, string objPath, Vector3 position, float yaw, float scale, bool collides, SpatialHashGrid spatial)
    {
        int index = StructureModelIndex(assetId, objPath);
        if (index < 0)
            return -1;
        var model = _batches[index].Model;
        var foot = model.GroundFootprint;
        // Collide with what touches the ground (trunk and roots, posts), not with a canopy or roof overhead.
        float radius = MathF.Max(foot.Max.X - foot.Min.X, foot.Max.Z - foot.Min.Z) * _collision.FootprintShare * scale;
        float height = (model.LocalBounds.Max.Y - model.LocalBounds.Min.Y) * scale;
        int instance = AddStructureInstance(index, position, yaw, scale);
        if (collides)
        {
            if (SceneryCollisionHelper.IsSolidRigidNatureProp(assetId))
            {
                bool walkableTop = _batches[index].WalkableTop;
                var box = SceneryCollisionHelper.ComputeRotatedBoundsBlocker(
                    model.LocalBounds, position, scale, yaw, StructureSinkMetres, walkableTop);
                spatial.AddStaticBlocker(box, walkableTop);
            }
            else
            {
                AddCylinderBlocker(position, radius, height, spatial);
            }
        }
        _movableStructures.Add((index, instance));
        return _movableStructures.Count - 1;
    }

    private readonly List<(int Batch, int Instance)> _movableStructures = [];

    /// <summary>Redraws a structure placed by <see cref="AddStructure(string,string,Vector3,float,float,bool,SpatialHashGrid)"/>
    /// with a new pose (a turning Pedra-Selo). Its collision, a cylinder, stays where it was placed.</summary>
    public void SetStructurePose(int handle, Vector3 position, float yaw, float scale)
    {
        if ((uint)handle >= (uint)_movableStructures.Count)
            return;
        var (batch, instance) = _movableStructures[handle];
        _batches[batch].SetWorld(instance, StructureWorld(position, yaw, scale), 1f);
    }

    private static Matrix StructureWorld(Vector3 position, float yaw, float scale) =>
        Matrix.CreateScale(scale) * Matrix.CreateRotationY(yaw) * Matrix.CreateTranslation(position - Vector3.Up * StructureSinkMetres);

    /// <summary>
    /// Places a catalogued static structure (.obj plus a same-named .png texture, §8.22) at a gameplay-defined spot —
    /// e.g. the Fogueira de Pedra — with a box collision blocker. Structures never sway.
    /// </summary>
    public void AddStructure(string assetId, string objPath, Vector3 position, float yaw, float blockerRadius, float blockerHeight, SpatialHashGrid spatial)
    {
        int index = StructureModelIndex(assetId, objPath);
        if (index < 0)
            return;
        AddStructureInstance(index, position, yaw, 1f);
        if (blockerRadius > 0f && blockerHeight > 0f)
            AddCylinderBlocker(position, blockerRadius, blockerHeight, spatial);
    }

    /// <summary>Loads (once per file) a structure or landmark model; -1 (logged) when its files are missing or broken.</summary>
    private int StructureModelIndex(string assetId, string objPath)
    {
        if (_structureIndexByPath.TryGetValue(objPath, out int index))
            return index;

        StaticObjModel model;
        try
        {
            if (ObjModelLoader.HasMaterialFile(objPath))
            {
                // Imported third-party model (tools/import_model.py): one texture per material.
                model = ObjModelLoader.LoadWithMaterials(_device, objPath, _textures);
            }
            else
            {
                var texture = TextureLoader.LoadWithMipmaps(_device, Path.ChangeExtension(objPath, ".png"), _textures, true, false);
                var spec = new StaticObjModel.MaterialSpec(texture, IsCutout: false, Color.White, Color.White);
                model = ObjModelLoader.Load(_device, objPath, _ => spec);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or FormatException or InvalidOperationException or ArgumentException)
        {
            _log?.Warn("World", $"Structure '{assetId}' unavailable ({ex.Message}); not drawn.");
            _structureIndexByPath[objPath] = -1;
            return -1;
        }

        index = AddBatch(model, CategoryOf(assetId), assetId, NaturePackPart.None, isStructure: true, capacity: 4,
            walkableTop: SceneryCollisionHelper.IsClimbableRock(assetId, objPath));
        _structureIndexByPath[objPath] = index;
        return index;
    }

    private int AddBatch(StaticObjModel model, string category, string assetId, NaturePackPart part, bool isStructure, int capacity, bool walkableTop = false)
    {
        var info = new SceneryModelInfo(category, assetId, part, model.LocalBounds, model.GroundFootprint, model.CutoutParts.Count > 0);
        _batches.Add(new SceneryBatch(model, info, isStructure, capacity, walkableTop));
        return _batches.Count - 1;
    }

    private int AddStructureInstance(int index, Vector3 position, float yaw, float scale)
    {
        int instance = _batches[index].Add(StructureWorld(position, yaw, scale), Vector3.One, Vector3.One);
        RegisterShadowCaster(index, instance);
        return instance;
    }

    private static void AddCylinderBlocker(Vector3 position, float radius, float height, SpatialHashGrid spatial)
    {
        var half = new Vector3(radius, height * 0.5f, radius);
        var center = position + Vector3.Up * (height * 0.5f);
        spatial.AddStaticBlocker(new BoundingBox(center - half, center + half));
    }

    internal static BoundingBox Blocker(WorldRect r) =>
        new(new Vector3(r.X, -BlockerHalfHeight, r.Z), new Vector3(r.MaxX, BlockerHalfHeight, r.MaxZ));

    /// <summary>Floating plants (water lilies) rise and fall with the season's water level.</summary>
    public void FollowWaterLevel()
    {
        float offset = _terrain.SeasonWaterOffset;
        if (MathF.Abs(offset - _appliedSeasonOffset) < 0.01f)
            return;
        _appliedSeasonOffset = offset;
        foreach (var (batch, index, baseWorld) in _floating)
            _batches[batch].SetWorld(index, baseWorld * Matrix.CreateTranslation(0f, offset, 0f), 1f);
    }

    /// <summary>
    /// Drains the registry's stage changes and mirrors each onto the instance that draws the plant and the blocker
    /// that stops actors walking through it. Costs nothing while the forest is whole.
    /// </summary>
    public void ApplyFloraChanges()
    {
        var changed = _flora.DrainChanged();
        if (changed.Count == 0)
            return;
        for (int i = 0; i < changed.Count; i++)
            ApplyFloraStage(changed[i], _flora.StageOf(changed[i]));
        _flora.ClearChanged();
    }

    /// <summary>Resizes one plant's visual instance, ground shadow and blocker to match a life stage.</summary>
    public void ApplyFloraStage(FloraId id, FloraStage stage)
    {
        if ((uint)id.Value >= (uint)_floraBindings.Count)
            return;
        var binding = _floraBindings[id.Value];
        float scale = FloraProfile.ScaleFor(stage);

        // Uniform scales commute: pre-multiplying shrinks the model about its own origin, rotation and position kept.
        _batches[binding.Batch].SetWorld(binding.Index, Matrix.CreateScale(scale) * binding.BaseWorld, scale);
        MarkShadowDirty(binding.Batch, binding.Index);

        if (binding.BlockerHandle < 0)
            return;
        bool blocks = FloraProfile.BlocksMovement(stage);
        _spatial.SetBlockerEnabled(binding.BlockerHandle, blocks);
        if (blocks)
            _spatial.ReplaceBlocker(binding.BlockerHandle, ScaleBlocker(binding.BaseBlocker, scale));
    }

    /// <summary>Shrinks a trunk blocker about its footprint centre, keeping it planted on the ground.</summary>
    private static BoundingBox ScaleBlocker(BoundingBox baseBox, float scale)
    {
        float cx = (baseBox.Min.X + baseBox.Max.X) * 0.5f;
        float cz = (baseBox.Min.Z + baseBox.Max.Z) * 0.5f;
        float halfX = (baseBox.Max.X - baseBox.Min.X) * 0.5f * scale;
        float halfZ = (baseBox.Max.Z - baseBox.Min.Z) * 0.5f * scale;
        float height = (baseBox.Max.Y - baseBox.Min.Y) * scale;
        return new BoundingBox(new Vector3(cx - halfX, baseBox.Min.Y, cz - halfZ), new Vector3(cx + halfX, baseBox.Min.Y + height, cz + halfZ));
    }

    /// <summary>A shadow-casting instance joins the blob shadows of the cell it stands in.</summary>
    private void RegisterShadowCaster(int batch, int index)
    {
        if (!_batches[batch].Class.CastsGroundShadow)
            return;
        var t = _batches[batch].Instances[index].World.Translation;
        int cell = _shadows.CellOf(t.X, t.Z);
        (_shadowCellMembers[cell] ??= new List<(int Batch, int Index)>(8)).Add((batch, index));
        _shadows.MarkDirty(cell);
    }

    private void MarkShadowDirty(int batch, int index)
    {
        if (!_batches[batch].Class.CastsGroundShadow)
            return;
        var t = _batches[batch].Instances[index].World.Translation;
        _shadows.MarkDirty(_shadows.CellOf(t.X, t.Z));
    }

    /// <summary>The blob shadows of one cell: its visible casters, sized by their current bounds and life stage.</summary>
    private void CollectShadowBlobs(int cell, List<ShadowBlob> into)
    {
        if (_shadowCellMembers[cell] is not { } members)
            return;
        foreach (var (batch, index) in members)
        {
            var inst = _batches[batch].Instances[index];
            if (!inst.Visible)
                continue;
            var b = inst.Bounds;
            float minRadius = MinShadowRadiusMetres * inst.StageScale;
            into.Add(new ShadowBlob(inst.World.Translation,
                MathF.Max(minRadius, (b.Max.X - b.Min.X) * ShadowRadiusShare),
                MathF.Max(minRadius, (b.Max.Z - b.Min.Z) * ShadowRadiusShare)));
        }
    }

    /// <summary>
    /// The placed nature seen from above, for whoever draws a map of the world or places ambience (minimap, groves
    /// of birds, cricket patches). Read-only: a map paints what the world already built.
    /// </summary>
    public IEnumerable<MapFootprint> EnumerateMapFootprints()
    {
        foreach (var batch in _batches)
        {
            if (batch.IsStructure)
                continue; // landmarks the HUD marks by hand
            MapFootprintKind kind = MapKindOf(batch);
            foreach (var prop in batch.Instances)
            {
                var min = prop.Bounds.Min;
                var max = prop.Bounds.Max;
                yield return new MapFootprint(new Vector2((min.X + max.X) * 0.5f, (min.Z + max.Z) * 0.5f),
                    MathF.Max(max.X - min.X, max.Z - min.Z) * 0.5f, kind);
            }
        }
    }

    private static MapFootprintKind MapKindOf(SceneryBatch batch) => batch.Info.PackPart switch
    {
        NaturePackPart.Rock => MapFootprintKind.Rock,
        NaturePackPart.Bush or NaturePackPart.Fern or NaturePackPart.Flower => MapFootprintKind.Undergrowth,
        _ => batch.Class.Motion switch
        {
            SceneryMotion.Canopy => MapFootprintKind.Canopy,
            SceneryMotion.Rigid when batch.ModelHeight > MapRockMinHeightMetres => MapFootprintKind.Rock,
            _ => MapFootprintKind.Undergrowth,
        },
    };

    /// <summary>
    /// River bridges over the decks laid by TerrainField: the str_vine_bridge module (spanning its X axis) repeated
    /// along each deck, or plain plank boxes while the model is missing.
    /// </summary>
    public void BuildBridgeDecks()
    {
        var modules = _resolveModelVariants(TerrainField.BridgeAssetId);
        int index = modules.Count > 0 ? StructureModelIndex(TerrainField.BridgeAssetId, modules[0]) : -1;
        if (index >= 0)
        {
            var b = _batches[index].Model.LocalBounds;
            foreach (var deck in _terrain.Bridges)
            {
                var dir = Vector2.Normalize(deck.End - deck.Start);
                float scale = 2f * deck.HalfWidth / MathF.Max(b.Max.Z - b.Min.Z, 1e-3f);
                float moduleLength = (b.Max.X - b.Min.X) * scale;
                int count = Math.Max(1, (int)MathF.Ceiling(deck.Length / moduleLength));
                float yaw = MathF.Atan2(-dir.Y, dir.X); // model +X along the deck
                for (int i = 0; i < count; i++)
                {
                    var c = deck.Start + dir * ((i + 0.5f) * deck.Length / count);
                    float top = deck.HeightAt(c.X, c.Y);
                    float y = top - (b.Max.Y - b.Min.Y) * BridgeDeckFraction * scale;
                    AddStructureInstance(index, new Vector3(c.X, y, c.Y), yaw, scale);
                }
            }
            return;
        }

        foreach (var deck in _terrain.Bridges)
        {
            var verts = new List<TerrainVertex>();
            var idx = new List<short>();
            var along = Vector2.Normalize(deck.End - deck.Start);
            var side = new Vector2(-along.Y, along.X);
            int planks = (int)MathF.Ceiling(deck.Length / 0.6f);
            for (int i = 0; i < planks; i++)
            {
                float t0 = i / (float)planks, t1 = (i + 0.9f) / planks;
                var a = Vector2.Lerp(deck.Start, deck.End, t0);
                var b = Vector2.Lerp(deck.Start, deck.End, t1);
                var mid = (a + b) / 2f;
                float top = deck.HeightAt(mid.X, mid.Y);
                var tone = i % 3 == 0 ? new Color(104, 74, 46) : i % 3 == 1 ? new Color(120, 86, 54) : new Color(96, 68, 42);
                AddBox(verts, idx, mid, along, Vector2.Distance(a, b) / 2f, deck.HalfWidth, top - 0.22f, top, tone);
            }
            // Side beams.
            foreach (float s in new[] { -1f, 1f })
            {
                var offset = side * (deck.HalfWidth - 0.08f) * s;
                for (int i = 0; i < 6; i++)
                {
                    var a = Vector2.Lerp(deck.Start, deck.End, i / 6f) + offset;
                    var b = Vector2.Lerp(deck.Start, deck.End, (i + 1) / 6f) + offset;
                    var mid = (a + b) / 2f;
                    float top = deck.HeightAt(mid.X - offset.X, mid.Y - offset.Y);
                    AddBox(verts, idx, mid, along, Vector2.Distance(a, b) / 2f, 0.09f, top, top + 0.55f, new Color(78, 56, 36));
                }
            }
            AddSolid(verts, idx, null, null);
        }
    }

    /// <summary>
    /// Root Seal walls across locked passages: repeats the catalogued <c>str_root_seal</c> 3D root barrier along each
    /// seal rectangle, or falls back to procedural root trunks if the model is missing.
    /// </summary>
    public void BuildRootSealWalls()
    {
        var modules = _resolveModelVariants(RootSealAssetId);
        int modelIndex = modules.Count > 0 ? StructureModelIndex(RootSealAssetId, modules[0]) : -1;
        if (modelIndex >= 0)
        {
            var mb = _batches[modelIndex].Model.LocalBounds;
            float baseLen = MathF.Max(mb.Max.X - mb.Min.X, 1.0f);
            float baseDepth = MathF.Max(mb.Max.Z - mb.Min.Z, 0.5f);

            foreach (var seal in _layout.RootSeals)
            {
                var b = seal.Bounds;
                bool horizontal = b.Width >= b.Depth;
                float length = horizontal ? b.Width : b.Depth;
                float thickness = horizontal ? b.Depth : b.Width;
                var start = new Vector2(b.X, b.Z);
                var center = new Vector2(b.X + b.Width * 0.5f, b.Z + b.Depth * 0.5f);

                float scale = Math.Clamp(thickness / baseDepth, 0.90f, 1.35f);
                float stride = baseLen * scale * 0.84f;
                int count = Math.Max(1, (int)MathF.Ceiling(length / stride));
                float baseYaw = horizontal ? 0f : -MathF.PI * 0.5f;

                var group = new RootSealGroup
                {
                    ZoneId = seal.ZoneId,
                    Blocker = Blocker(b),
                };

                for (int i = 0; i < count; i++)
                {
                    float s = (i + 0.5f) * length / count;
                    var p = horizontal ? new Vector2(start.X + s, center.Y) : new Vector2(center.X, start.Y + s);
                    float y = _terrain.GetGroundHeight(p.X, p.Y) - 0.14f;
                    float yaw = baseYaw + (i % 2 == 0 ? 0f : MathF.PI);
                    int instIndex = _batches[modelIndex].Instances.Count;
                    AddStructureInstance(modelIndex, new Vector3(p.X, y, p.Y), yaw, scale);
                    group.Instances.Add((modelIndex, instIndex));
                }

                _rootSealGroups.Add(group);
            }
            return;
        }

        foreach (var seal in _layout.RootSeals)
        {
            var b = seal.Bounds;
            bool horizontal = b.Width >= b.Depth;
            var along = horizontal ? Vector2.UnitX : Vector2.UnitY;
            float length = horizontal ? b.Width : b.Depth;
            float thickness = horizontal ? b.Depth : b.Width;
            var start = new Vector2(b.X, b.Z);
            var center = new Vector2(b.X + b.Width / 2f, b.Z + b.Depth / 2f);
            var verts = new List<TerrainVertex>();
            var idx = new List<short>();
            var rng = new Random(seal.ZoneId.Length * 7919 + (int)b.X * 31 + (int)b.Z);
            int roots = (int)(length / 1.1f);
            for (int i = 0; i < roots; i++)
            {
                float s = (i + 0.5f) * length / roots + (rng.NextSingle() - 0.5f) * 0.4f;
                var p = horizontal ? new Vector2(start.X + s, center.Y) : new Vector2(center.X, start.Y + s);
                float ground = _terrain.GetGroundHeight(p.X, p.Y) - 0.3f;
                float height = 2.8f + rng.NextSingle() * 1.8f;
                var tone = Color.Lerp(new Color(48, 30, 40), new Color(74, 46, 52), rng.NextSingle());
                AddBox(verts, idx, p, along, 0.42f + rng.NextSingle() * 0.2f, thickness * 0.35f, ground, ground + height, tone);
            }
            AddSolid(verts, idx, seal.ZoneId, Blocker(b));
        }
    }

    private void AddSolid(List<TerrainVertex> verts, List<short> idx, string? sealZone, BoundingBox? sealBlocker)
    {
        if (idx.Count == 0)
            return;
        var array = verts.ToArray();
        var vb = new VertexBuffer(_device, TerrainVertex.Declaration, array.Length, BufferUsage.WriteOnly);
        vb.SetData(array);
        var ib = new IndexBuffer(_device, IndexElementSize.SixteenBits, idx.Count, BufferUsage.WriteOnly);
        ib.SetData(idx.ToArray());
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var v in array)
        {
            min = Vector3.Min(min, v.Position);
            max = Vector3.Max(max, v.Position);
        }
        _solids.Add(new SolidMesh
        {
            Vb = vb,
            Ib = ib,
            Bounds = new BoundingBox(min, max),
            PrimitiveCount = idx.Count / 3,
            SealZoneId = sealZone,
            SealBlocker = sealBlocker,
        });
    }

    /// <summary>Box with its length along <paramref name="axis"/> (ground plane), top and four sides, lit normals.</summary>
    private static void AddBox(List<TerrainVertex> verts, List<short> idx, Vector2 center, Vector2 axis, float halfLength,
        float halfWidth, float y0, float y1, Color color)
    {
        var u = new Vector3(axis.X, 0f, axis.Y) * halfLength;
        var v = new Vector3(-axis.Y, 0f, axis.X) * halfWidth;
        var c = new Vector3(center.X, 0f, center.Y);
        Vector3 Corner(float su, float sv, float y) => c + u * su + v * sv + Vector3.Up * y;

        void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 normal, Color col)
        {
            short start = (short)verts.Count;
            verts.Add(new TerrainVertex(a, normal, col, new Vector2(0, 0)));
            verts.Add(new TerrainVertex(b, normal, col, new Vector2(1, 0)));
            verts.Add(new TerrainVertex(cc, normal, col, new Vector2(1, 1)));
            verts.Add(new TerrainVertex(d, normal, col, new Vector2(0, 1)));
            idx.Add(start); idx.Add((short)(start + 1)); idx.Add((short)(start + 2));
            idx.Add(start); idx.Add((short)(start + 2)); idx.Add((short)(start + 3));
        }

        var nu = Vector3.Normalize(u);
        var nv = Vector3.Normalize(v);
        var side = color * 0.82f;
        side.A = 255;
        Quad(Corner(-1, -1, y1), Corner(1, -1, y1), Corner(1, 1, y1), Corner(-1, 1, y1), Vector3.Up, color);
        Quad(Corner(-1, -1, y0), Corner(1, -1, y0), Corner(1, -1, y1), Corner(-1, -1, y1), -nv, side);
        Quad(Corner(1, 1, y0), Corner(-1, 1, y0), Corner(-1, 1, y1), Corner(1, 1, y1), nv, side);
        Quad(Corner(1, -1, y0), Corner(1, 1, y0), Corner(1, 1, y1), Corner(1, -1, y1), nu, side);
        Quad(Corner(-1, 1, y0), Corner(-1, -1, y0), Corner(-1, -1, y1), Corner(-1, 1, y1), -nu, side);
    }

    public void Dispose()
    {
        _shadows.Dispose();
        foreach (var solid in _solids)
        {
            solid.Vb.Dispose();
            solid.Ib.Dispose();
        }
        _solids.Clear();

        foreach (var batch in _batches) batch.Model.Dispose();
        _batches.Clear();
    }
}
