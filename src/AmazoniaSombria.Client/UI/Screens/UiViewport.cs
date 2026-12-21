using AmazoniaSombria.Client.Platform;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>
/// Size of the virtual UI space for one frame (<see cref="DisplayService.UiWidth"/> × <see cref="DisplayService.UiHeight"/>).
/// Every screen derives its rectangles from this value, for drawing, hover and click alike, so a click always lands on
/// what is drawn whatever the window's aspect ratio (1280×720, 1920×1200 → 1280×800, 2560×1080 → 1707×720).
/// </summary>
public readonly record struct UiViewport(float Width, float Height)
{
    public static UiViewport From(DisplayService display)
    {
        ArgumentNullException.ThrowIfNull(display);
        return new UiViewport(display.UiWidth, display.UiHeight);
    }

    /// <summary>The whole UI space, rounded outwards so a full-screen fill never leaves a 1 px seam.</summary>
    public Rectangle Bounds => new(0, 0, (int)MathF.Ceiling(Width), (int)MathF.Ceiling(Height));

    /// <summary>A <paramref name="width"/> × <paramref name="height"/> panel centred in the viewport.</summary>
    public Rectangle CenteredPanel(int width, int height) =>
        new((int)(Width * 0.5f - width * 0.5f), (int)(Height * 0.5f - height * 0.5f), width, height);

    /// <summary>
    /// Top-left of the 1280×720 reference canvas centred in the viewport. Screens authored on that canvas (the world
    /// map) are drawn translated by this offset and hit-tested with the cursor shifted back by it.
    /// </summary>
    public Point CanvasOffset => new(
        (int)MathF.Round((Width - DisplayService.VirtualWidth) * 0.5f),
        (int)MathF.Round((Height - DisplayService.VirtualHeight) * 0.5f));
}
