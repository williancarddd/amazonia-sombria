using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

/// <summary>
/// The Mata-Mãe as an explorer's chart, painted in memory from the loaded <see cref="WorldLayout"/> when the session
/// starts (1 px per metre): dark topographic ground tones per material, water with a lit shoreline, relief
/// shading and contour lines (every 4 m, stronger every 20 m). Nothing is written to disk, so the chart always matches
/// the current Tiled maps. A desaturated, hatched twin shows sealed regions as unknown land; the map screen draws the
/// live overlays (region borders, seals, campfires, objective, player) on top.
/// </summary>
public sealed class WorldMapImage : IDisposable
{
    private const float ContourStepMeters = 4f;
    private const int IndexContourEvery = 5;
    private const int SealedHatchSpacing = 7;

    private static readonly Vector3 ContourInk = new(176, 166, 124);
    private static readonly Vector3 ShoreInk = new(150, 176, 164);
    private static readonly Vector3 DeepWater = new(26, 50, 60);
    private static readonly Vector3 ShallowWater = new(44, 80, 88);

    private WorldMapImage(Texture2D color, Texture2D gray, int width, int depth)
    {
        Color = color;
        Gray = gray;
        Width = width;
        Depth = depth;
    }

    public Texture2D Color { get; }
    public Texture2D Gray { get; }

    /// <summary>World size in meters (= texture size in pixels).</summary>
    public int Width { get; }
    public int Depth { get; }

    public static WorldMapImage Build(GraphicsDevice device, WorldLayout layout)
    {
        var (color, gray, width, depth) = Paint(layout);
        var colorTex = new Texture2D(device, width, depth);
        colorTex.SetData(color);
        var grayTex = new Texture2D(device, width, depth);
        grayTex.SetData(gray);
        return new WorldMapImage(colorTex, grayTex, width, depth);
    }

    /// <summary>Pixels of the chart and of its sealed twin (row-major, 1 px per metre). Pure: no GPU involved.</summary>
    internal static (Color[] Color, Color[] Gray, int Width, int Depth) Paint(WorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        int width = Math.Max(1, (int)layout.Width);
        int depth = Math.Max(1, (int)layout.Depth);
        var heights = layout.Heights;
        var water = WaterSurfaceGrid.Build(width, depth, layout.WaterBodies, layout.Rivers);
        var light = Vector3.Normalize(new Vector3(-0.55f, 0.70f, -0.45f)); // north-west, like the relief previews

        // Pass 1: which cells are under water (needed for the shoreline in pass 2).
        var wet = new bool[width * depth];
        var waterDepth = new float[width * depth];
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                float cx = x + 0.5f, cz = z + 0.5f;
                float h = heights?.GetHeight(cx, cz) ?? 0f;
                if (water.SurfaceAt(cx, cz) is { } surface && surface > h + 0.05f)
                {
                    int k = z * width + x;
                    wet[k] = true;
                    waterDepth[k] = surface - h;
                }
            }
        }

        var color = new Color[width * depth];
        var gray = new Color[width * depth];
        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int k = z * width + x;
                float cx = x + 0.5f, cz = z + 0.5f;
                Vector3 ink;

                if (wet[k])
                {
                    ink = Vector3.Lerp(ShallowWater, DeepWater, Math.Clamp(waterDepth[k] / 2.5f, 0f, 1f));
                }
                else
                {
                    ink = Ink(layout.Ground.At(cx, cz));
                    if (heights is not null)
                    {
                        float h = heights.GetHeight(cx, cz);
                        float shade = 0.70f + 0.45f * MathF.Max(0f, Vector3.Dot(heights.GetNormal(cx, cz), light));
                        ink *= shade;

                        int band = (int)MathF.Floor(h / ContourStepMeters);
                        int east = (int)MathF.Floor(heights.GetHeight(cx + 1f, cz) / ContourStepMeters);
                        int south = (int)MathF.Floor(heights.GetHeight(cx, cz + 1f) / ContourStepMeters);
                        if (east != band || south != band)
                        {
                            bool index = Math.Max(band, Math.Max(east, south)) % IndexContourEvery == 0;
                            ink = Vector3.Lerp(ink, ContourInk, index ? 0.42f : 0.22f);
                        }
                    }

                    if (IsShore(wet, width, depth, x, z))
                        ink = Vector3.Lerp(ink, ShoreInk, 0.38f);
                }

                // Fixed paper grain so large flat areas do not read as flat fills.
                ink *= 0.96f + 0.08f * Grain(x, z);

                var c = Vector3.Clamp(ink, Vector3.Zero, new Vector3(255f));
                color[k] = new Color((int)c.X, (int)c.Y, (int)c.Z);

                // Sealed twin: washed-out, slightly cool, with a diagonal hatch, so locked land reads as unknown.
                float l = 0.30f * c.X + 0.59f * c.Y + 0.11f * c.Z;
                l = 26f + l * 0.50f;
                if ((x + z) % SealedHatchSpacing == 0)
                    l *= 0.78f;
                gray[k] = new Color((int)(l * 0.94f), (int)l, (int)(l * 1.05f));
            }
        }

        return (color, gray, width, depth);
    }

    /// <summary>Dry cell touching water on one of its four sides.</summary>
    private static bool IsShore(bool[] wet, int width, int depth, int x, int z) =>
        (x > 0 && wet[z * width + x - 1]) ||
        (x + 1 < width && wet[z * width + x + 1]) ||
        (z > 0 && wet[(z - 1) * width + x]) ||
        (z + 1 < depth && wet[(z + 1) * width + x]);

    /// <summary>Deterministic per-pixel noise in [0, 1].</summary>
    private static float Grain(int x, int z)
    {
        uint h = (uint)(x * 374761393 + z * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
    }

    /// <summary>Dark topographic tones per ground material; trails stay lighter so the paths read at a glance.</summary>
    private static Vector3 Ink(GroundMaterial material) => material switch
    {
        GroundMaterial.Grass => new Vector3(82, 92, 54),
        GroundMaterial.TrailDirt => new Vector3(138, 116, 76),
        GroundMaterial.IgapoMud => new Vector3(66, 68, 48),
        GroundMaterial.Riverbed => new Vector3(56, 70, 70),
        GroundMaterial.QuarryStone => new Vector3(86, 85, 76),
        GroundMaterial.CraterAsh => new Vector3(70, 62, 70),
        _ => new Vector3(60, 72, 46),
    };

    public void Dispose()
    {
        Color.Dispose();
        Gray.Dispose();
    }
}
