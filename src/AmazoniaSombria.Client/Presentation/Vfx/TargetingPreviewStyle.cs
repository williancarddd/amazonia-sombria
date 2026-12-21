using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Shared muted palette and opacity for player-facing attack and skill targeting previews.</summary>
public static class TargetingPreviewStyle
{
    public static readonly Color RangeBoundary = new Color(177, 190, 170) * 0.22f;
    public static readonly Color Path = new Color(194, 205, 178) * 0.32f;
    public static readonly Color Destination = new Color(231, 210, 160) * 0.54f;

    public static float Pulse(float elapsedSeconds) => 0.96f + 0.04f * MathF.Sin(elapsedSeconds * 6.5f);
}
