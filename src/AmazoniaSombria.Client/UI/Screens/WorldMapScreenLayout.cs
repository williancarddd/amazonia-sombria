using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>
/// Mapa da Mata-Mãe geometry, authored on the 1280×720 reference canvas that is centred in the viewport
/// (<see cref="CanvasOffset"/>): the world chart on the left (always at the world's own aspect ratio, never
/// stretched), the inspected-region card and the local radar on the right, key hints along the bottom.
/// The backdrop covers the whole viewport, so wide or tall windows never show the live world beside the canvas.
/// </summary>
public readonly record struct WorldMapScreenLayout(UiViewport Viewport, Point CanvasOffset)
{
    public const int CanvasWidth = DisplayService.VirtualWidth;
    public const int CanvasHeight = DisplayService.VirtualHeight;

    public static WorldMapScreenLayout For(UiViewport viewport) => new(viewport, viewport.CanvasOffset);

    /// <summary>Carved frame around the whole screen (canvas coordinates).</summary>
    public static Rectangle Frame => new(16, 12, 1248, 696);

    public static Vector2 TitlePosition => new(46, 26);

    public static int DividerY => 66;

    /// <summary>Space the chart may use; <see cref="Chart"/> fits the world inside it without distortion.</summary>
    public static Rectangle ChartArea => new(44, 84, 728, 546);

    public static Rectangle RegionCard => new(796, 84, 444, 270);

    public static Rectangle TravelButton
    {
        get
        {
            var card = RegionCard;
            return new Rectangle(card.X + 18, card.Bottom - 56, card.Width - 36, 40);
        }
    }

    public static Rectangle RadarCard => new(796, 364, 444, 266);

    public static Vector2 RadarCenter => new(RadarCard.X + 128, RadarCard.Y + 150);

    public const float RadarRadius = 100f;

    public static Point LegendOrigin => new(RadarCard.X + 262, RadarCard.Y + 82);

    public const int LegendRowStep = 38;

    public static Point FooterOrigin => new(46, 652);

    /// <summary>Header button (top-right) opening or leaving the 4 Seasons explanation sub-screen.</summary>
    public static Rectangle SeasonsButton => new(980, 22, 260, 36);

    /// <summary>One of the 4 season cards (2×2 grid) on the Seasons sub-screen.</summary>
    public static Rectangle SeasonCard(int index)
    {
        const int areaX = 44;
        const int areaY = 84;
        const int gap = 16;
        const int cardW = (1196 - gap) / 2;
        const int cardH = (428 - gap) / 2;
        int col = index % 2;
        int row = index / 2;
        return new Rectangle(areaX + col * (cardW + gap), areaY + row * (cardH + gap), cardW, cardH);
    }

    /// <summary>Bottom strip on the Seasons sub-screen explaining the global flood-pulse cycle.</summary>
    public static Rectangle SeasonCycleStrip => new(44, 528, 1196, 102);

    /// <summary>The world chart for a world of <paramref name="worldWidth"/> × <paramref name="worldDepth"/> metres.</summary>
    public static MapChart Chart(float worldWidth, float worldDepth) => MapChart.Fit(ChartArea, worldWidth, worldDepth);

    /// <summary>Cursor in canvas coordinates.</summary>
    public Point ToCanvas(Point uiPoint) => uiPoint - CanvasOffset;
}

/// <summary>
/// World (metres, x east, z south, origin north-west) ↔ chart pixels with one uniform scale. Every edge goes through
/// <see cref="ScreenX"/>/<see cref="ScreenY"/>, so regions that share a world edge share the exact same pixel column
/// or row: fills never overlap or leave gaps and borders line up everywhere.
/// </summary>
public readonly record struct MapChart(Rectangle Area, float Scale)
{
    public static MapChart Fit(Rectangle available, float worldWidth, float worldDepth)
    {
        if (worldWidth <= 0f || worldDepth <= 0f)
            return new MapChart(available, 1f);

        float scale = MathF.Min(available.Width / worldWidth, available.Height / worldDepth);
        int width = (int)MathF.Round(worldWidth * scale);
        int height = (int)MathF.Round(worldDepth * scale);
        var area = new Rectangle(
            available.X + (available.Width - width) / 2,
            available.Y + (available.Height - height) / 2,
            width,
            height);
        return new MapChart(area, scale);
    }

    public int ScreenX(float worldX) => Area.X + (int)MathF.Round(worldX * Scale);

    public int ScreenY(float worldZ) => Area.Y + (int)MathF.Round(worldZ * Scale);

    public Vector2 ToScreen(float worldX, float worldZ) => new(Area.X + worldX * Scale, Area.Y + worldZ * Scale);

    /// <summary>Pixel rectangle of a world rectangle, edges snapped like every other edge on the chart.</summary>
    public Rectangle ToScreen(WorldRect rect)
    {
        int x0 = ScreenX(rect.X);
        int y0 = ScreenY(rect.Z);
        int x1 = ScreenX(rect.MaxX);
        int y1 = ScreenY(rect.MaxZ);
        return new Rectangle(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
    }

    /// <summary>World point under a chart pixel; false outside the chart.</summary>
    public bool TryToWorld(Point point, out Vector2 world)
    {
        world = default;
        if (!Area.Contains(point) || Scale <= 0f)
            return false;
        world = new Vector2((point.X + 0.5f - Area.X) / Scale, (point.Y + 0.5f - Area.Y) / Scale);
        return true;
    }
}
