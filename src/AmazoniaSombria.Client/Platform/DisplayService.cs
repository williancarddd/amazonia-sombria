using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Platform;

/// <summary>
/// Single owner of screen resolution, virtual UI space (1280x720), and UI transform matrix (replaces static screen fields).
/// </summary>
public sealed class DisplayService
{
    public const int VirtualWidth = 1280;
    public const int VirtualHeight = 720;

    public int ScreenWidth { get; private set; } = VirtualWidth;
    public int ScreenHeight { get; private set; } = VirtualHeight;
    public float UiScale { get; private set; } = 1f;
    public float UiWidth { get; private set; } = VirtualWidth;
    public float UiHeight { get; private set; } = VirtualHeight;
    public Matrix UiTransform { get; private set; } = Matrix.Identity;

    public void UpdateFromViewport(Viewport viewport)
    {
        ScreenWidth = Math.Max(1, viewport.Width);
        ScreenHeight = Math.Max(1, viewport.Height);
        UiScale = MathF.Min(ScreenWidth / (float)VirtualWidth, ScreenHeight / (float)VirtualHeight);
        UiWidth = ScreenWidth / UiScale;
        UiHeight = ScreenHeight / UiScale;
        UiTransform = Matrix.CreateScale(UiScale, UiScale, 1f);
    }

    public Vector2 ScreenToVirtual(Point screenPoint) =>
        new(screenPoint.X / UiScale, screenPoint.Y / UiScale);
}
