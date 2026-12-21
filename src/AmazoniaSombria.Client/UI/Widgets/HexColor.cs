using System.Globalization;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Widgets;

/// <summary>The one parser for database colours such as <c>elements.color_hex</c> ("#RRGGBB" or "RRGGBB").</summary>
public static class HexColor
{
    public static bool TryParse(string? hex, out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.StartsWith('#'))
            span = span[1..];
        if (span.Length != 6)
            return false;

        if (byte.TryParse(span[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r)
            && byte.TryParse(span[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g)
            && byte.TryParse(span[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            color = new Color(r, g, b, (byte)255);
            return true;
        }
        return false;
    }
}
