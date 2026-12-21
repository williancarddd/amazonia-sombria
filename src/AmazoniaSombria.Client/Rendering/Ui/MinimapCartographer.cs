using System.Diagnostics;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Events;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

/// <summary>
/// Bakes the zone's terrain and canopy into a single north-up sheet that the minimap blits from.
/// Height and surface material are pure functions of (x, z) owned by <see cref="ITerrainQuery"/>
/// (spec §4.4), so the sheet is produced once instead of being sampled every frame, and this type
/// never reimplements the height function: duplicating it is the anti-pattern that row names.
/// The bake runs off the main thread because it costs about a second, which is a visible stall on
/// the loading path; the minimap falls back to blank parchment until the sheet is ready.
/// </summary>
public sealed class MinimapCartographer : IDisposable
{
    /// <summary>
    /// Band baked beyond the playable square. It keeps a player-centred source rectangle inside
    /// the sheet even when the player stands at the rim, so the minimap never samples out of
    /// bounds. Must stay larger than half of the widest minimap view.
    /// </summary>
    public const float MarginMetres = 30f;

    private const int Resolution = 1024;
    private const float AmbientLight = 0.56f;
    private const float DiffuseLight = 0.62f;

    // Sun from the north-west, high enough that slopes separate without the shadows going black.
    private static readonly Vector3 SunDirection = Vector3.Normalize(new Vector3(-0.55f, 0.74f, -0.38f));

    private readonly GraphicsDevice _device;
    private readonly ILog _log;
    private readonly CancellationTokenSource _cancellation = new();
    private Task<Color[]>? _bake;

    private Texture2D? _sheet;
    private bool _disposed;

    public MinimapCartographer(GraphicsDevice device, ITerrainQuery terrain, IReadOnlyList<MapFootprint> footprints, ILog log)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(footprints);
        ArgumentNullException.ThrowIfNull(log);

        _device = device;
        _log = log;

        // The sheet is square and centred on the terrain domain; a rectangular world leaves forest margin on its short side.
        WorldMin = terrain.WorldMin;
        WorldMax = terrain.WorldMax;
        Centre = (WorldMin + WorldMax) * 0.5f;
        WorldHalfSize = MathF.Max(WorldMax.X - WorldMin.X, WorldMax.Y - WorldMin.Y) * 0.5f;
        SpanMetres = (WorldHalfSize + MarginMetres) * 2f;
        PixelsPerMetre = Resolution / SpanMetres;

        var cancellation = _cancellation.Token;
        _bake = Task.Run(() =>
        {
            var clock = Stopwatch.StartNew();
            Color[] pixels = Bake(terrain, footprints, cancellation);
            BakeDuration = clock.Elapsed;
            return pixels;
        }, cancellation);
    }

    /// <summary>Sheet texels per world metre.</summary>
    public float PixelsPerMetre { get; }

    /// <summary>Half the longest side of the terrain domain: the sheet covers Centre ± this, plus the margin.</summary>
    public float WorldHalfSize { get; }

    /// <summary>Centre of the terrain domain (x, z) and so of the sheet.</summary>
    public Vector2 Centre { get; }

    public Vector2 WorldMin { get; }

    public Vector2 WorldMax { get; }

    public float SpanMetres { get; }

    /// <summary>How long the bake took, once it has finished.</summary>
    public TimeSpan BakeDuration { get; private set; }

    /// <summary>
    /// The baked sheet, or null while the bake is still running. Call from the draw thread only:
    /// the first call after the bake finishes uploads the texture, and the graphics device
    /// requires that on its own thread.
    /// </summary>
    public Texture2D? TryGetSheet()
    {
        if (_sheet is not null || _disposed)
            return _sheet;

        if (_bake is not { IsCompleted: true } bake)
            return null;

        _bake = null;
        if (bake.IsFaulted)
        {
            _log.Error("Minimap", $"Terrain sheet bake failed: {bake.Exception?.GetBaseException().Message}");
            return null;
        }

        if (!bake.IsCompletedSuccessfully)
            return null;

        var sheet = new Texture2D(_device, Resolution, Resolution, false, SurfaceFormat.Color);
        try
        {
            sheet.SetData(bake.Result);
            _sheet = sheet;
        }
        catch
        {
            sheet.Dispose();
            throw;
        }
        _log.Info("Minimap", $"Baked terrain sheet {Resolution}x{Resolution} in {BakeDuration.TotalMilliseconds:F0} ms.");
        return _sheet;
    }

    /// <summary>Maps a world position to its texel on the sheet.</summary>
    public Vector2 ToTexel(float worldX, float worldZ) => new(
        (worldX - Centre.X + WorldHalfSize + MarginMetres) * PixelsPerMetre,
        (worldZ - Centre.Y + WorldHalfSize + MarginMetres) * PixelsPerMetre);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _cancellation.Cancel();
        _cancellation.Dispose();
        _bake = null;
        _sheet?.Dispose();
        _sheet = null;
    }

    private Color[] Bake(ITerrainQuery terrain, IReadOnlyList<MapFootprint> footprints, CancellationToken cancellation)
    {
        var options = new ParallelOptions { CancellationToken = cancellation };
        float metresPerPixel = SpanMetres / Resolution;
        float originX = Centre.X - (WorldHalfSize + MarginMetres) + (metresPerPixel * 0.5f);
        float originZ = Centre.Y - (WorldHalfSize + MarginMetres) + (metresPerPixel * 0.5f);

        // A one-texel skirt around the sheet gives every shaded texel four neighbours, so the
        // slope at the border is a real central difference instead of a clamped guess.
        const int gridSide = Resolution + 2;
        float[] heights = new float[gridSide * gridSide];
        Parallel.For(0, gridSide, options, gy =>
        {
            float worldZ = originZ + ((gy - 1) * metresPerPixel);
            int row = gy * gridSide;
            for (int gx = 0; gx < gridSide; gx++)
                heights[row + gx] = terrain.GetHeight(originX + ((gx - 1) * metresPerPixel), worldZ);
        });

        var ground = new Vector3[Resolution * Resolution];
        Parallel.For(0, Resolution, options, y =>
        {
            float worldZ = originZ + (y * metresPerPixel);
            int row = y * Resolution;
            for (int x = 0; x < Resolution; x++)
            {
                float worldX = originX + (x * metresPerPixel);
                int g = ((y + 1) * gridSide) + (x + 1);
                float height = heights[g];

                // Central differences on the baked grid: the normal then matches the sheet's own
                // resolution, which is what the shading needs, and costs no extra height samples.
                var normal = Vector3.Normalize(new Vector3(
                    heights[g - 1] - heights[g + 1],
                    2f * metresPerPixel,
                    heights[g - gridSide] - heights[g + gridSide]));

                var material = terrain.GetSurfaceAt(new Vector3(worldX, height, worldZ));
                float waterDepth = terrain.GetWaterDepth(worldX, worldZ);
                ground[row + x] = Shade(material, worldX, worldZ, normal, waterDepth, height);
            }
        });

        cancellation.ThrowIfCancellationRequested();
        PaintFootprints(ground, footprints, originX, originZ, metresPerPixel);

        var pixels = new Color[ground.Length];
        for (int i = 0; i < ground.Length; i++)
        {
            Vector3 c = ground[i];
            pixels[i] = new Color(
                Math.Clamp(c.X, 0f, 1f),
                Math.Clamp(c.Y, 0f, 1f),
                Math.Clamp(c.Z, 0f, 1f));
        }

        return pixels;
    }

    /// <summary>
    /// Stamps the props over the shaded ground. Without this the map shows bare earth where the
    /// player sees closed forest, which is the single thing that makes a terrain map read wrong.
    /// </summary>
    private static void PaintFootprints(Vector3[] ground, IReadOnlyList<MapFootprint> footprints, float originX, float originZ, float metresPerPixel)
    {
        foreach (MapFootprint prop in footprints)
        {
            // Crowns read wider than their trunk box; ground cover reads tighter than its leaves.
            float radius = prop.Kind switch
            {
                MapFootprintKind.Canopy => prop.RadiusMetres * 0.92f,
                MapFootprintKind.Rock => prop.RadiusMetres * 0.80f,
                _ => prop.RadiusMetres * 0.62f,
            };

            if (radius < metresPerPixel)
                continue;

            float cx = (prop.CenterXZ.X - originX) / metresPerPixel;
            float cy = (prop.CenterXZ.Y - originZ) / metresPerPixel;
            float radiusTexels = radius / metresPerPixel;

            int minX = Math.Max((int)MathF.Floor(cx - radiusTexels), 0);
            int maxX = Math.Min((int)MathF.Ceiling(cx + radiusTexels), Resolution - 1);
            int minY = Math.Max((int)MathF.Floor(cy - radiusTexels), 0);
            int maxY = Math.Min((int)MathF.Ceiling(cy + radiusTexels), Resolution - 1);
            float invRadius = 1f / radiusTexels;

            // No two crowns the same: without this the canopy tiles into visible repetition.
            Vector3 tint = PropTint(prop.Kind) * (0.84f + (Hash01(prop.CenterXZ.X, prop.CenterXZ.Y) * 0.34f));
            float opacity = prop.Kind switch
            {
                MapFootprintKind.Canopy => 0.94f,
                MapFootprintKind.Rock => 0.90f,
                _ => 0.46f,
            };

            // A crown is a lobed mass of foliage, not a ball. Drawing it as a perfect disc with a
            // smooth gradient is what made the first attempts read as soap bubbles, so the
            // silhouette is pushed in and out around the circle and the fill is mottled.
            float lobePhase = Hash01(prop.CenterXZ.X, prop.CenterXZ.Y) * MathF.Tau;
            int lobeCount = 3 + (int)(Hash01(prop.CenterXZ.Y, prop.CenterXZ.X) * 3f);
            bool foliage = prop.Kind != MapFootprintKind.Rock;

            for (int y = minY; y <= maxY; y++)
            {
                int row = y * Resolution;
                float dy = (y - cy) * invRadius;
                float worldZ = originZ + (y * metresPerPixel);
                for (int x = minX; x <= maxX; x++)
                {
                    float dx = (x - cx) * invRadius;
                    float d = MathF.Sqrt((dx * dx) + (dy * dy));

                    if (foliage && d > 0.001f)
                        d /= 0.84f + (0.16f * MathF.Cos((lobeCount * MathF.Atan2(dy, dx)) + lobePhase));

                    if (d >= 1f)
                        continue;

                    // Flat core with a quick roll-off, so the crown has an edge instead of fading
                    // into the floor across its whole radius.
                    float core = Math.Clamp((1f - d) * 5.0f, 0f, 1f);
                    float cover = opacity * (0.34f + (0.66f * core));

                    // Lit from the north-west like the terrain, mottled at leaf scale.
                    float relief = 1f + ((-dx - dy) * 0.20f);
                    float mottle = foliage
                        ? 0.88f + (Hash01(originX + (x * metresPerPixel), worldZ) * 0.26f)
                        : 1f;

                    ground[row + x] = Vector3.Lerp(
                        ground[row + x],
                        tint * relief * mottle * MathHelper.Lerp(0.70f, 1.10f, core),
                        cover);
                }
            }
        }
    }

    // Crowns are the lit layer of the forest and the floor is what lies in their shade, so the
    // canopy reads lighter than the ground it covers, not darker.
    private static Vector3 PropTint(MapFootprintKind kind) => kind switch
    {
        MapFootprintKind.Canopy => new Vector3(0.25f, 0.44f, 0.21f),
        MapFootprintKind.Rock => new Vector3(0.44f, 0.45f, 0.43f),
        _ => new Vector3(0.24f, 0.36f, 0.17f),
    };

    private Vector3 Shade(SurfaceMaterial material, float worldX, float worldZ, Vector3 normal, float waterDepth, float height)
    {
        Vector3 albedo = Albedo(material, waterDepth, height);

        float lambert = MathF.Max(Vector3.Dot(normal, SunDirection), 0f);
        float light = AmbientLight + (DiffuseLight * lambert);

        // Water sits level whatever the basin floor does, so it must not inherit the floor's relief.
        if (material == SurfaceMaterial.Water)
            light = MathHelper.Lerp(light, 0.95f, 0.75f);

        // Grain keeps large flat stretches from reading as plastic.
        light *= 1f + ((Hash01(worldX, worldZ) - 0.5f) * 0.16f);

        // Past the playable square the forest simply carries on, dimming into unlit canopy so the
        // sheet has no hard border to give itself away.
        float beyond = MathF.Max(
            MathF.Max(WorldMin.X - worldX, worldX - WorldMax.X),
            MathF.Max(WorldMin.Y - worldZ, worldZ - WorldMax.Y));
        if (beyond > 0f)
            light *= MathHelper.Lerp(1f, 0.38f, Math.Clamp(beyond / MarginMetres, 0f, 1f));

        return albedo * light;
    }

    private static Vector3 Albedo(SurfaceMaterial material, float waterDepth, float height) => material switch
    {
        // Tannin-stained igapó water: green-black, and darker the deeper the basin runs.
        SurfaceMaterial.Water => Vector3.Lerp(
            new Vector3(0.13f, 0.27f, 0.26f),
            new Vector3(0.04f, 0.11f, 0.12f),
            Math.Clamp(waterDepth / 3.0f, 0f, 1f)),
        // Tannin shallows: the bank still shows through the water.
        SurfaceMaterial.ShallowWater => Vector3.Lerp(
            new Vector3(0.22f, 0.33f, 0.28f),
            new Vector3(0.14f, 0.26f, 0.25f),
            Math.Clamp(waterDepth / 0.6f, 0f, 1f)),
        SurfaceMaterial.Mud => new Vector3(0.29f, 0.24f, 0.16f),
        SurfaceMaterial.Dirt => new Vector3(0.56f, 0.43f, 0.27f),
        SurfaceMaterial.Riverbed => new Vector3(0.62f, 0.56f, 0.42f),
        SurfaceMaterial.Stone => new Vector3(0.41f, 0.41f, 0.39f),
        SurfaceMaterial.Wood => new Vector3(0.35f, 0.25f, 0.15f),
        SurfaceMaterial.Grass => new Vector3(0.31f, 0.47f, 0.22f),
        SurfaceMaterial.Ash => new Vector3(0.33f, 0.31f, 0.30f),
        _ => ForestAlbedo(height),
    };

    // The forest floor is what shows between the crowns, so it is kept dark: the canopy layer
    // painted over it supplies the light, and that contrast is what makes the forest legible.
    private static Vector3 ForestAlbedo(float height) => Vector3.Lerp(
        new Vector3(0.09f, 0.17f, 0.10f),
        new Vector3(0.24f, 0.27f, 0.14f),
        Math.Clamp((height + 2f) / 26f, 0f, 1f));

    private static float Hash01(float x, float z)
    {
        int h = ((int)MathF.Floor(x * 4f) * 73856093) ^ ((int)MathF.Floor(z * 4f) * 19349663);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }
}
