using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Authoritative terrain height, normal, water depth and surface material of the Tiled world (§4.4, §8.20.7, I-14):
/// heights from the generated global heightfield, materials from the `ground_material` layer, water from the water
/// bodies and rivers raised and lowered by the season's flood pulse, walkable bridge decks laid across rivers, and
/// the live ground layer (wetness, mud, trample) on top of the painted materials.
/// </summary>
/// <remarks>
/// <para>Sole owner of surface classification (§4.4). The static map supplies the base material and the optional
/// <see cref="SurfaceState"/> layers on what gameplay has since done to the ground, so one query answers both what
/// a place is made of and what has happened there. Without a live layer the classification is the static one.</para>
///
/// <para><b>Height stays pure.</b> <see cref="GetHeight"/> never consults the live layer or the season: the terrain
/// mesh is baked once at load and collision reads the same function. Only material classification and water
/// depth change at runtime. Blocking water uses the season-less depth (<see cref="GetBlockingWaterDepth"/>) so a
/// Cheia never closes a route (I-17).</para>
/// </remarks>
public sealed class TerrainField : ITerrainQuery
{
    /// <summary>Catalog id of the river bridge; the deck is laid across the nearest river (GDD Bloco 1 "Água").</summary>
    public const string BridgeAssetId = "str_vine_bridge";

    private const float BridgeHalfWidthMeters = 1.6f;
    private const float BridgeOverhangMeters = 4.5f; // deck length beyond each river edge
    private const float BridgeClearanceMeters = 0.6f; // deck height above the water at least
    private const float BridgeRailingClearanceMeters = 0.25f; // raised deck edge acts as a side railing above this height difference
    private const float SurfaceWaterBandMeters = 0.35f;
    private const float OpenWaterDepthMeters = 0.45f; // deeper than this sounds and walks as open water
    private const float SteepStoneNormalY = 0.86f;
    private const float ExposedMudBandMeters = 0.55f; // bared bed this close above the water stays mud

    private readonly Heightfield _heights;
    private readonly GroundMaterialGrid _ground;
    private readonly WaterSurfaceGrid _water;
    private readonly List<BridgeDeck> _bridges = new();
    private readonly SurfaceState? _surface;
    private readonly SurfaceThresholds _thresholds;
    private readonly SeasonCycle? _season;

    /// <param name="surface">Live ground layer, or null to classify on the static map alone.</param>
    /// <param name="thresholds">Live-layer cut-offs; defaults to the no-database fallback.</param>
    /// <param name="season">Global flood pulse raising and lowering every water body, or null to hold the base level.</param>
    public TerrainField(WorldLayout layout, SurfaceState? surface = null, SurfaceThresholds? thresholds = null,
        SeasonCycle? season = null)
    {
        Layout = layout;
        int width = (int)layout.Width;
        int depth = (int)layout.Depth;
        _heights = layout.Heights ?? new Heightfield(width + 1, depth + 1, 1f, new float[(width + 1) * (depth + 1)]);
        _ground = layout.Ground;
        _water = WaterSurfaceGrid.Build(width, depth, layout.WaterBodies, layout.Rivers, SeasonReachMeters(season));
        _surface = surface;
        _thresholds = thresholds ?? SurfaceThresholds.Default;
        _season = season;
        foreach (var prop in layout.Props)
        {
            if (string.Equals(prop.AssetId, BridgeAssetId, StringComparison.Ordinal) && BuildBridge(prop.Position, layout.Rivers) is { } deck)
                _bridges.Add(deck);
        }
    }

    private TerrainField(TerrainField source)
    {
        Layout = source.Layout;
        _heights = source._heights;
        _ground = source._ground;
        _water = source._water;
        _bridges = source._bridges;
        _thresholds = source._thresholds;
    }

    /// <summary>Shares immutable terrain and omits live surface and seasonal state.</summary>
    public TerrainField CreateStaticView() => new(this);

    public WorldLayout Layout { get; }
    public IReadOnlyList<BridgeDeck> Bridges => _bridges;

    /// <summary>The mutable ground layer this field consults, or null when running on the static map alone.</summary>
    public SurfaceState? Surface => _surface;

    /// <summary>Flood pulse right now: added to every water surface (positive in Cheia, negative in Vazante/Estio).</summary>
    public float SeasonWaterOffset => _season?.WaterLevelOffsetMetres ?? 0f;

    /// <summary>Largest rise the flood pulse can bring; water meshes are built wide enough for it.</summary>
    public float MaxSeasonWaterOffset => _season?.MaxWaterOffsetMetres ?? 0f;

    /// <summary>Not used by the Tiled world (water is per body, see <see cref="GetWaterDepth"/>).</summary>
    public float WaterLevelY => -1000f;

    public float WorldHalfSize => MathF.Max(Layout.Width, Layout.Depth) / 2f;
    public Vector2 WorldMin => Vector2.Zero;
    public Vector2 WorldMax => new(Layout.Width, Layout.Depth);

    /// <summary>Walkable height: the ground, or a bridge deck where one passes over it.</summary>
    public float GetHeight(float x, float z)
    {
        float ground = _heights.GetHeight(x, z);
        return DeckAt(x, z) is { } deck ? MathF.Max(ground, deck.HeightAt(x, z)) : ground;
    }

    /// <summary>Ground only (terrain mesh, vegetation): bridges are not part of it.</summary>
    public float GetGroundHeight(float x, float z) => _heights.GetHeight(x, z);

    public Vector3 GetGroundNormal(float x, float z) => _heights.GetNormal(x, z);

    public Vector3 GetNormal(float x, float z)
    {
        if (DeckAt(x, z) is { } deck && deck.HeightAt(x, z) >= _heights.GetHeight(x, z))
            return deck.GetNormal(x, z);
        return _heights.GetNormal(x, z);
    }

    /// <summary>Water depth right now (season included), 0 when dry or on a bridge deck.</summary>
    public float GetWaterDepth(float x, float z)
    {
        if (DeckAt(x, z) is not null)
            return 0f;
        return _water.SurfaceAt(x, z) is { } surface ? MathF.Max(0f, surface + SeasonWaterOffset - _heights.GetHeight(x, z)) : 0f;
    }

    /// <summary>Water depth at the base level, without the flood pulse: decides blocking (I-17).</summary>
    public float GetBlockingWaterDepth(float x, float z)
    {
        if (DeckAt(x, z) is not null)
            return 0f;
        return _water.SurfaceAt(x, z) is { } surface ? MathF.Max(0f, surface - _heights.GetHeight(x, z)) : 0f;
    }

    /// <summary>
    /// Blocks crossing the side railings of a raised bridge deck (both entering from the riverbank below and
    /// stepping off the side of the deck), while keeping both bridge entrances and flush ramp tips open.
    /// </summary>
    public bool BlocksHorizontalTransition(float fromX, float fromZ, float toX, float toZ)
    {
        var fromDeck = DeckAt(fromX, fromZ);
        var toDeck = DeckAt(toX, toZ);
        if (ReferenceEquals(fromDeck, toDeck))
            return false;

        var deck = fromDeck ?? toDeck!;
        float insideX = fromDeck is not null ? fromX : toX;
        float insideZ = fromDeck is not null ? fromZ : toZ;
        float outsideX = fromDeck is not null ? toX : fromX;
        float outsideZ = fromDeck is not null ? toZ : fromZ;

        // Crossing past Start or End is the open bridge entrance/exit.
        if (!deck.IsWithinSpan(outsideX, outsideZ))
            return false;

        return deck.HeightAt(insideX, insideZ) - _heights.GetHeight(outsideX, outsideZ) > BridgeRailingClearanceMeters;
    }

    /// <summary>Base water surface height of the cell (no season), or null when no water body reaches it.</summary>
    public float? GetWaterSurface(float x, float z) => _water.SurfaceAt(x, z);

    public GroundMaterial GetGroundMaterial(float x, float z) => _ground.At(x, z);

    public SurfaceMaterial GetSurfaceAt(Vector3 position)
    {
        float x = position.X, z = position.Z;
        if (DeckAt(x, z) is not null)
            return SurfaceMaterial.Wood;

        float waterDepth = GetWaterDepth(x, z);
        if (waterDepth > 0.02f && position.Y < _heights.GetHeight(x, z) + waterDepth + SurfaceWaterBandMeters)
            return waterDepth > OpenWaterDepthMeters ? SurfaceMaterial.Water : SurfaceMaterial.ShallowWater;

        // Bed bared by Vazante/Estio: soft mud just above the retreating water line, sand and gravel above that.
        if (waterDepth <= 0.02f && SeasonWaterOffset < 0f && GetBlockingWaterDepth(x, z) > 0f)
            return _water.SurfaceAt(x, z)!.Value + SeasonWaterOffset > _heights.GetHeight(x, z) - ExposedMudBandMeters
                ? SurfaceMaterial.Mud
                : SurfaceMaterial.Riverbed;

        // Live layer: rain, spills and mud carried out of the water turn ground to mud; traffic wears a trail.
        if (GetMudLevel(x, z) >= _thresholds.MudWetness)
            return SurfaceMaterial.Mud;
        if (GetTrailWear(x, z) >= _thresholds.TrailWear)
            return SurfaceMaterial.Dirt;

        return _ground.At(x, z) switch
        {
            GroundMaterial.Grass => SurfaceMaterial.Grass,
            GroundMaterial.IgapoMud => SurfaceMaterial.Mud,
            GroundMaterial.Riverbed => SurfaceMaterial.Riverbed,
            GroundMaterial.QuarryStone => SurfaceMaterial.Stone,
            GroundMaterial.CraterAsh => SurfaceMaterial.Ash,
            GroundMaterial.TrailDirt => SurfaceMaterial.Dirt,
            _ => _heights.GetNormal(x, z).Y < SteepStoneNormalY ? SurfaceMaterial.Stone : SurfaceMaterial.ForestFloor,
        };
    }

    /// <summary>Combined wetness and tracked-in mud in [0, 1] from the live layer, or zero without one.</summary>
    public float GetMudLevel(float x, float z)
    {
        if (_surface is null)
            return 0f;
        return MathF.Max(_surface.Sample(SurfaceChannel.Wetness, x, z), _surface.Sample(SurfaceChannel.MudLoad, x, z));
    }

    /// <summary>
    /// How worn the ground cover is in [0, 1]: a painted trail, or the trample the actors have actually earned,
    /// whichever is higher. This is what makes a walked path show up as a trail.
    /// </summary>
    public float GetTrailWear(float x, float z)
    {
        float authored = _ground.At(x, z) == GroundMaterial.TrailDirt ? 1f : 0f;
        return _surface is null ? authored : MathF.Max(authored, _surface.Sample(SurfaceChannel.Trample, x, z));
    }

    /// <summary>0 far from water, 1 at the water (ambience mix): nearest water within 32 m, sampled on rings.</summary>
    public float WaterProximity(float x, float z)
    {
        if (GetWaterDepth(x, z) > 0f)
            return 1f;
        for (int ring = 1; ring <= 8; ring++)
        {
            float r = ring * 4f;
            for (int i = 0; i < 12; i++)
            {
                float a = i * MathHelper.TwoPi / 12f;
                if (GetWaterDepth(x + MathF.Cos(a) * r, z + MathF.Sin(a) * r) > 0f)
                    return 1f - r / 34f;
            }
        }
        return 0f;
    }

    /// <summary>How far past their outline the water bodies may spread at the flood peak (bank slope ~ 1:4).</summary>
    private static float SeasonReachMeters(SeasonCycle? season) => season is null ? 0f : season.MaxWaterOffsetMetres * 4f;

    private BridgeDeck? DeckAt(float x, float z)
    {
        foreach (var deck in _bridges)
        {
            if (deck.Contains(x, z))
                return deck;
        }
        return null;
    }

    /// <summary>Deck across the river sample nearest to <paramref name="anchor"/>, perpendicular to the flow.</summary>
    private BridgeDeck? BuildBridge(Vector2 anchor, IReadOnlyList<RiverLayout> rivers)
    {
        RiverPoint? best = null;
        Vector2 flow = Vector2.UnitX;
        float bestDist = float.MaxValue;
        foreach (var river in rivers)
        {
            for (int i = 0; i + 1 < river.Points.Count; i++)
            {
                var a = river.Points[i];
                var b = river.Points[i + 1];
                float d = Vector2.DistanceSquared(anchor, a.Position);
                if (d < bestDist && b.Position != a.Position)
                {
                    bestDist = d;
                    best = a;
                    flow = Vector2.Normalize(b.Position - a.Position);
                }
            }
        }
        if (best is not { } center || bestDist > 20f * 20f)
            return null;

        var across = new Vector2(-flow.Y, flow.X);
        float half = center.WidthMeters / 2f + BridgeOverhangMeters;
        var start = center.Position - across * half;
        var end = center.Position + across * half;
        float deckY = MathF.Max(
            MathF.Max(_heights.GetHeight(start.X, start.Y), _heights.GetHeight(end.X, end.Y)) - 0.5f,
            center.SurfaceY + BridgeClearanceMeters + MaxSeasonWaterOffset);
        return new BridgeDeck(start, end, BridgeHalfWidthMeters,
            _heights.GetHeight(start.X, start.Y), _heights.GetHeight(end.X, end.Y), deckY);
    }
}

/// <summary>
/// Walkable bridge deck from <see cref="Start"/> to <see cref="End"/> (ground plane, global meters): flat at
/// <see cref="DeckY"/> over the water, sloping to the bank height in the last meters of each end.
/// </summary>
public sealed record BridgeDeck(Vector2 Start, Vector2 End, float HalfWidth, float StartGroundY, float EndGroundY, float DeckY)
{
    private const float RampMeters = 3f;

    public float Length => Vector2.Distance(Start, End);

    public bool Contains(float x, float z)
    {
        var p = new Vector2(x, z);
        var ab = End - Start;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f)
            return false;
        float t = Vector2.Dot(p - Start, ab) / lenSq;
        if (t < 0f || t > 1f)
            return false;
        return Vector2.Distance(p, Start + ab * t) <= HalfWidth;
    }

    /// <summary>True when (x, z) projects longitudinally between <see cref="Start"/> and <see cref="End"/>.</summary>
    public bool IsWithinSpan(float x, float z)
    {
        var ab = End - Start;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f)
            return false;
        float t = Vector2.Dot(new Vector2(x, z) - Start, ab) / lenSq;
        return t >= 0f && t <= 1f;
    }

    /// <summary>True when (x, z) lies on the deck or within <paramref name="marginMeters"/> of its footprint or entrances.</summary>
    public bool IsNear(float x, float z, float marginMeters)
    {
        var p = new Vector2(x, z);
        var ab = End - Start;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f)
            return Vector2.Distance(p, Start) <= HalfWidth + marginMeters;
        float len = MathF.Sqrt(lenSq);
        float along = Vector2.Dot(p - Start, ab) / len;
        if (along < -marginMeters || along > len + marginMeters)
            return false;
        float clamped = Math.Clamp(along, 0f, len);
        var closest = Start + ab * (clamped / len);
        return Vector2.Distance(p, closest) <= HalfWidth + marginMeters;
    }

    /// <summary>Deck surface height at a point on the deck.</summary>
    public float HeightAt(float x, float z)
    {
        var ab = End - Start;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f)
            return DeckY;
        float len = MathF.Sqrt(lenSq);
        float ramp = MathF.Min(RampMeters, len * 0.5f);
        float along = Math.Clamp(Vector2.Dot(new Vector2(x, z) - Start, ab) / lenSq, 0f, 1f) * len;
        if (ramp > 1e-4f)
        {
            if (along < ramp)
                return MathHelper.Lerp(StartGroundY, DeckY, along / ramp);
            if (along > len - ramp)
                return MathHelper.Lerp(EndGroundY, DeckY, (len - along) / ramp);
        }
        return DeckY;
    }

    /// <summary>
    /// Analytical deck normal (flat laterally, gentle ramp longitudinally), so sampling near a side railing never
    /// drops into the riverbed below and produces a fake cliff normal.
    /// </summary>
    public Vector3 GetNormal(float x, float z)
    {
        var ab = End - Start;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-6f)
            return Vector3.Up;

        float len = MathF.Sqrt(lenSq);
        var dir = ab / len;
        float ramp = MathF.Min(RampMeters, len * 0.5f);
        float along = Math.Clamp(Vector2.Dot(new Vector2(x, z) - Start, dir), 0f, len);

        float slope = 0f;
        if (ramp > 1e-4f)
        {
            if (along < ramp)
                slope = (DeckY - StartGroundY) / ramp;
            else if (along > len - ramp)
                slope = (EndGroundY - DeckY) / ramp;
        }

        return Vector3.Normalize(new Vector3(-dir.X * slope, 1f, -dir.Y * slope));
    }
}
