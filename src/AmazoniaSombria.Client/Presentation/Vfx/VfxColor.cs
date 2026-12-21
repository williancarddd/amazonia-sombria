using System.Globalization;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Colour helpers shared by every VFX system, so additive light and data colours are built one way.</summary>
public static class VfxColor
{
    /// <summary>
    /// Additive colour: RGB scaled by <paramref name="intensity"/>, alpha opaque. <c>BlendState.Additive</c> multiplies
    /// by source alpha once more, so keeping alpha at 255 makes the intensity read linearly.
    /// </summary>
    public static Color Light(Color color, float intensity)
    {
        float k = Math.Clamp(intensity, 0f, 1f);
        return new Color((int)(color.R * k), (int)(color.G * k), (int)(color.B * k), 255);
    }

    /// <summary>Premultiplied colour for <c>BlendState.AlphaBlend</c>: every channel scaled by <paramref name="alpha"/>.</summary>
    public static Color Alpha(Color color, float alpha) => color * Math.Clamp(alpha, 0f, 1f);

    /// <summary>Parses a <c>#RRGGBB</c> colour as stored in <c>elements.color_hex</c>.</summary>
    public static bool TryParseHex(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.Length > 0 && span[0] == '#')
            span = span[1..];
        if (span.Length != 6)
            return false;

        if (!byte.TryParse(span[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) ||
            !byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) ||
            !byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return false;
        }

        color = new Color(r, g, b);
        return true;
    }

    /// <summary>A clearly brighter version of a muted data colour, for glows that must read on dark soil.</summary>
    public static Color Brighten(Color color, float towardWhite) =>
        Color.Lerp(color, Color.White, Math.Clamp(towardWhite, 0f, 1f));

    /// <summary>A clearly darker version of a data colour, for the shadowed layer of a two-tone effect.</summary>
    public static Color Darken(Color color, float towardBlack) =>
        Color.Lerp(color, Color.Black, Math.Clamp(towardBlack, 0f, 1f));
}
