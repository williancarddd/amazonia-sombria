using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Terrain;
using DotTiled;
using DotTiled.Serialization;
using Microsoft.Xna.Framework;
using TiledObject = DotTiled.Object;

namespace AmazoniaSombria.Infrastructure.Tiled;

/// <summary>
/// Reads the Tiled world (amazonia.world + one .tmj per region) into the engine-neutral <see cref="WorldLayout"/>
/// (§8.20.2). Local map pixels are converted to global meters with the map offset from the .world (§7.2).
/// The `relief` layer is not read here: tools/build_heightmap.py already baked it into the heightfield.
/// </summary>
public sealed class TiledWorldReader
{
    /// <summary>Project constant (§7.2): one 32 px tile is one meter.</summary>
    public const int PixelsPerMeter = 32;

    private static readonly Dictionary<string, GroundMaterial> MaterialIds = new(StringComparer.Ordinal)
    {
        ["forest_floor"] = GroundMaterial.ForestFloor,
        ["igapo_mud"] = GroundMaterial.IgapoMud,
        ["quarry_stone"] = GroundMaterial.QuarryStone,
        ["crater_ash"] = GroundMaterial.CraterAsh,
        ["grass"] = GroundMaterial.Grass,
        ["riverbed"] = GroundMaterial.Riverbed,
        ["trail_dirt"] = GroundMaterial.TrailDirt,
    };

    private readonly PropertyBinder _binder;
    private readonly Loader _loader;
    private readonly ILog? _log;

    /// <param name="projectFile">The Tiled project with the custom types (§8.20.6).</param>
    /// <param name="tilesetFallbackDirectory">Shipped copy of the authoring tilesets (see <see cref="WorldResourceReader"/>).</param>
    public TiledWorldReader(string projectFile, string? tilesetFallbackDirectory, ILog? log = null)
    {
        _binder = new PropertyBinder(projectFile);
        _loader = Loader.DefaultWith(
            resourceReader: new WorldResourceReader(tilesetFallbackDirectory),
            customTypeDefinitions: _binder.Definitions);
        _log = log;
    }

    public WorldLayout Read(string worldFile, HeightfieldData? terrain = null)
    {
        var entries = ReadWorldEntries(worldFile);
        var maps = entries.Select(e => (Entry: e, Map: _loader.LoadMap(Path.Combine(Path.GetDirectoryName(worldFile)!, e.FileName)))).ToList();

        int width = (int)MathF.Ceiling(maps.Max(m => m.Entry.X + m.Map.Width * m.Map.TileWidth) / (float)PixelsPerMeter);
        int depth = (int)MathF.Ceiling(maps.Max(m => m.Entry.Y + m.Map.Height * m.Map.TileHeight) / (float)PixelsPerMeter);
        var ground = new GroundMaterial[width * depth];

        var c = new Collector();
        foreach (var (entry, map) in maps)
        {
            if (map.TileWidth != PixelsPerMeter || map.TileHeight != PixelsPerMeter)
                throw new InvalidDataException($"{entry.FileName}: tiles must be {PixelsPerMeter} px (1 m), §7.2.");

            var mapProps = _binder.Bind(map.Class, map.Properties);
            string zoneId = mapProps.GetString("zone_id");
            int seed = mapProps.GetInt("seed");
            var origin = new Vector2(entry.X, entry.Y) / PixelsPerMeter;
            var bounds = new WorldRect(origin.X, origin.Y, map.Width, map.Height);
            c.Regions.Add(new RegionLayout(zoneId, seed, bounds));

            foreach (var layer in map.Layers)
            {
                switch (layer)
                {
                    case TileLayer tiles when tiles.Name == "ground_material":
                        PaintGround(map, tiles, (int)origin.X, (int)origin.Y, width, ground, entry.FileName);
                        break;
                    case ObjectLayer objects:
                        ReadObjects(objects, zoneId, seed, origin, terrain, c);
                        break;
                }
            }
        }

        return new WorldLayout
        {
            Width = width,
            Depth = depth,
            Regions = c.Regions,
            Ground = new GroundMaterialGrid(width, depth, ground),
            Heights = terrain?.Heights,
            Blockers = c.Blockers,
            Cover = c.Cover,
            WaterBodies = c.WaterBodies,
            Rivers = terrain?.Rivers ?? [],
            ScatterAreas = c.Scatter,
            ClearPaths = c.ClearPaths,
            BossArenas = c.BossArenas,
            Props = c.Props,
            PlayerStarts = c.PlayerStarts,
            Campfires = c.Campfires,
            Npcs = c.Npcs,
            Shops = c.Shops,
            Spawners = c.Spawners,
            RootSeals = c.RootSeals,
            ObjectiveMarkers = c.Markers,
            Triggers = c.Triggers,
            Atmospheres = c.Atmospheres,
            AmbientEmitters = c.AmbientEmitters,
            Pickups = c.Pickups,
            Clues = c.Clues,
        };
    }

    private static List<(string FileName, float X, float Y)> ReadWorldEntries(string worldFile)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(worldFile));
        return doc.RootElement.GetProperty("maps").EnumerateArray()
            .Select(m => (m.GetProperty("fileName").GetString()!, m.GetProperty("x").GetSingle(), m.GetProperty("y").GetSingle()))
            .ToList();
    }

    private void PaintGround(Map map, TileLayer layer, int ox, int oz, int worldWidth, GroundMaterial[] ground, string file)
    {
        var byGid = new Dictionary<uint, GroundMaterial>();
        foreach (var tileset in map.Tilesets)
        {
            uint first = tileset.FirstGID.GetValueOr(1);
            foreach (var tile in tileset.Tiles)
            {
                string id = _binder.Bind(tile.Type, tile.Properties).GetString("material_id");
                if (MaterialIds.TryGetValue(id, out var material))
                    byGid[first + tile.ID] = material;
            }
        }

        uint[] gids = layer.Data.Value.GlobalTileIDs.Value;
        for (int tz = 0; tz < layer.Height; tz++)
        {
            for (int tx = 0; tx < layer.Width; tx++)
            {
                uint gid = gids[tz * layer.Width + tx];
                if (gid == 0)
                    continue;
                if (!byGid.TryGetValue(gid, out var material))
                {
                    _log?.Warn("World", $"{file}: tile gid {gid} has no material_id; using forest_floor.");
                    byGid[gid] = material = GroundMaterial.ForestFloor;
                }
                ground[(oz + tz) * worldWidth + ox + tx] = material;
            }
        }
    }

    private void ReadObjects(ObjectLayer layer, string zoneId, int seed, Vector2 origin, HeightfieldData? terrain, Collector c)
    {
        if (layer.Name is "relief" or "notes")
            return;

        foreach (var o in layer.Objects)
        {
            var props = _binder.Bind(o.Type, o.Properties);
            string name = o.Name;
            switch (layer.Name, o.Type)
            {
                case ("blockers", _):
                    if (Outline(o, origin) is { } blocker)
                        c.Blockers.Add(new WorldShape(name, blocker));
                    break;
                case ("cover", _):
                    if (Outline(o, origin) is { } cover)
                        c.Cover.Add(new WorldShape(name, cover));
                    break;
                case ("water", "Water"):
                    if (Outline(o, origin) is { } water)
                        c.WaterBodies.Add(WaterBody(zoneId, o, water, props, terrain));
                    break;
                case ("water", "River"):
                    break; // River chains (merged across regions, with surfaces) come from the heightfield metadata.
                case ("scatter", "ScatterArea"):
                    if (Outline(o, origin) is { } area)
                    {
                        c.Scatter.Add(new ScatterAreaLayout(zoneId, new WorldShape(name, area), seed ^ StableHash(name),
                            props.GetList("asset_ids"), props.GetFloat("density_per_m2"), props.GetFloat("min_spacing_m"),
                            props.GetFloat("scale_min"), props.GetFloat("scale_max"), props.GetBool("on_water"),
                            props.GetFloat("edge_falloff_m")));
                    }
                    break;
                case ("scatter", "ClearPath"):
                    if (o is PolylineObject path)
                        c.ClearPaths.Add(new ClearPathLayout(zoneId, name, Line(path, origin), props.GetFloat("width_m")));
                    break;
                case ("props", "Prop"):
                    c.Props.Add(new PropPlacement(zoneId, name, props.GetString("asset_id"), Position(o, origin),
                        -MathHelper.ToRadians(o.Rotation), props.GetFloat("scale"), props.GetBool("collides"),
                        props.GetBool("destructible"), props.GetFloat("max_health"), NullIfEmpty(props.GetString("variant"))));
                    break;
                case ("gameplay", "PlayerStart"):
                    c.PlayerStarts.Add(new PlayerStartPlacement(props.GetString("spawn_id"), Position(o, origin)));
                    break;
                case ("gameplay", "Campfire"):
                    c.Campfires.Add(new CampfirePlacement(props.GetString("campfire_id"), Position(o, origin)));
                    break;
                case ("gameplay", "NpcSpawn"):
                    c.Npcs.Add(new NpcPlacement(props.GetString("npc_id"), Position(o, origin)));
                    break;
                case ("gameplay", "Shop"):
                    c.Shops.Add(new ShopPlacement(props.GetString("shop_id"), Position(o, origin)));
                    break;
                case ("gameplay", "Spawner"):
                    c.Spawners.Add(new SpawnerPlacement(zoneId, name, props.GetString("enemy_id"), props.GetInt("count"),
                        props.GetFloat("patrol_radius_m"), props.GetBool("night_only"), Position(o, origin),
                        NullIfEmpty(props.GetString("from_mission_id"))));
                    break;
                case ("gameplay", "BossArena"):
                    c.BossArenas.Add(new BossArenaLayout(zoneId, props.GetString("enemy_id"), Position(o, origin)));
                    break;
                case ("gameplay", "RootSeal"):
                    if (Outline(o, origin) is { } seal)
                        c.RootSeals.Add(new RootSealPlacement(props.GetString("zone_id"), WorldRect.FromPoints(seal)));
                    break;
                case ("gameplay", "ObjectiveMarker"):
                    c.Markers.Add(new ObjectiveMarkerPlacement(props.GetString("objective_id"), Position(o, origin)));
                    break;
                case ("gameplay", "Trigger"):
                    if (Outline(o, origin) is { } trigger)
                        c.Triggers.Add(new TriggerPlacement(props.GetString("trigger_id"), props.GetBool("once"), new WorldShape(name, trigger)));
                    break;
                case ("atmosphere", "Atmosphere"):
                    if (Outline(o, origin) is { } air)
                        c.Atmospheres.Add(new AtmosphereAreaLayout(zoneId, new WorldShape(name, air), props.GetString("preset_id"), props.GetFloat("blend_m")));
                    break;
                case ("atmosphere", "AmbientEmitter"):
                    c.AmbientEmitters.Add(new AmbientEmitterPlacement(zoneId, props.GetString("cue_id"), props.GetString("schedule"),
                        props.GetFloat("gain"), Position(o, origin)));
                    break;
                case ("gameplay", "Pickup"):
                    c.Pickups.Add(new PickupPlacement($"{zoneId}:{o.ID.GetValueOr(0)}", zoneId, props.GetString("item_id"),
                        Math.Max(1, props.GetInt("quantity")), NullIfEmpty(props.GetString("mission_id")), props.GetBool("respawn"),
                        NullIfEmpty(props.GetString("variant")), Position(o, origin)));
                    break;
                case ("gameplay", "Clue"):
                    c.Clues.Add(new CluePlacement(zoneId, props.GetString("dialogue_id"), props.GetFloat("radius_m"), Position(o, origin)));
                    break;
                default:
                    _log?.Warn("World", $"{zoneId}: object '{name}' of class '{o.Type}' is not expected in layer '{layer.Name}'.");
                    break;
            }
        }
    }

    private WaterBodyLayout WaterBody(string zoneId, TiledObject o, List<Vector2> outline, BoundProperties props, HeightfieldData? terrain)
    {
        var shape = new WorldShape(o.Name, outline);
        int id = (int)o.ID.GetValueOr(0);
        var computed = terrain?.WaterBodies.FirstOrDefault(w => w.ZoneId == zoneId && w.ObjectId == id);
        if (computed is not null)
            return new WaterBodyLayout(zoneId, shape, computed.SurfaceY, computed.DepthMeters);

        // Heightfield older than the map (tool not re-run): lowest ground along the shore, as the tool computes it.
        float surface = terrain is null ? 0f : outline.Min(p => terrain.Heights.GetHeight(p.X, p.Y));
        if (terrain is not null)
            _log?.Warn("World", $"{zoneId}: water '{o.Name}' missing from terrain_height.json; run tools/build_heightmap.py.");
        return new WaterBodyLayout(zoneId, shape, surface, props.GetFloat("depth_m"));
    }

    /// <summary>Anchor of an object in global meters: the point itself, or the centre of a rectangle/ellipse.</summary>
    private static Vector2 Position(TiledObject o, Vector2 origin)
    {
        var local = new Vector2(o.X, o.Y);
        if (o is RectangleObject or EllipseObject)
            local += Rotate(new Vector2(o.Width / 2f, o.Height / 2f), o.Rotation);
        return origin + local / PixelsPerMeter;
    }

    /// <summary>Open line in global meters, in drawing order.</summary>
    private static List<Vector2> Line(PolylineObject line, Vector2 origin)
    {
        var anchor = new Vector2(line.X, line.Y);
        return line.Points.Select(p => origin + (anchor + Rotate(new Vector2(p.X, p.Y), line.Rotation)) / PixelsPerMeter).ToList();
    }

    /// <summary>Closed outline in global meters, or null for points, polylines and text.</summary>
    private static List<Vector2>? Outline(TiledObject o, Vector2 origin)
    {
        List<Vector2> rel;
        switch (o)
        {
            case PolygonObject polygon:
                rel = polygon.Points.Select(p => new Vector2(p.X, p.Y)).ToList();
                break;
            case EllipseObject:
                rel = Enumerable.Range(0, 32).Select(i =>
                {
                    float a = i * MathHelper.TwoPi / 32f;
                    return new Vector2(o.Width / 2f * (1f + MathF.Cos(a)), o.Height / 2f * (1f + MathF.Sin(a)));
                }).ToList();
                break;
            case RectangleObject when o.Width > 0 && o.Height > 0:
                rel = [new(0, 0), new(o.Width, 0), new(o.Width, o.Height), new(0, o.Height)];
                break;
            default:
                return null;
        }
        var anchor = new Vector2(o.X, o.Y);
        return rel.Select(p => origin + (anchor + Rotate(p, o.Rotation)) / PixelsPerMeter).ToList();
    }

    /// <summary>Tiled rotation: degrees, clockwise on screen (y down), around the object's origin.</summary>
    private static Vector2 Rotate(Vector2 p, float degrees)
    {
        if (degrees == 0f)
            return p;
        float r = MathHelper.ToRadians(degrees);
        float cos = MathF.Cos(r), sin = MathF.Sin(r);
        return new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>FNV-1a: stable across runs and platforms (string.GetHashCode is randomized per process).</summary>
    private static int StableHash(string text)
    {
        uint hash = 2166136261;
        foreach (char ch in text)
            hash = (hash ^ ch) * 16777619;
        return unchecked((int)hash);
    }

    private sealed class Collector
    {
        public List<RegionLayout> Regions { get; } = [];
        public List<WorldShape> Blockers { get; } = [];
        public List<WorldShape> Cover { get; } = [];
        public List<WaterBodyLayout> WaterBodies { get; } = [];
        public List<ScatterAreaLayout> Scatter { get; } = [];
        public List<ClearPathLayout> ClearPaths { get; } = [];
        public List<BossArenaLayout> BossArenas { get; } = [];
        public List<PropPlacement> Props { get; } = [];
        public List<PlayerStartPlacement> PlayerStarts { get; } = [];
        public List<CampfirePlacement> Campfires { get; } = [];
        public List<NpcPlacement> Npcs { get; } = [];
        public List<ShopPlacement> Shops { get; } = [];
        public List<SpawnerPlacement> Spawners { get; } = [];
        public List<RootSealPlacement> RootSeals { get; } = [];
        public List<ObjectiveMarkerPlacement> Markers { get; } = [];
        public List<TriggerPlacement> Triggers { get; } = [];
        public List<AtmosphereAreaLayout> Atmospheres { get; } = [];
        public List<AmbientEmitterPlacement> AmbientEmitters { get; } = [];
        public List<PickupPlacement> Pickups { get; } = [];
        public List<CluePlacement> Clues { get; } = [];
    }
}
