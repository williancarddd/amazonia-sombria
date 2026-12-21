using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

public sealed partial class AmazoniaUiTheme
{
    public void DrawExperienceBar(SpriteBatch sb, Rectangle rect, float xpRatio, int segments = 10)
    {
        float ratio = Math.Clamp(xpRatio, 0f, 1f);

        sb.Draw(_pixel, new Rectangle(rect.X, rect.Y + 1, rect.Width, rect.Height), new Color(0, 0, 0, 130));
        sb.Draw(_pixel, rect, new Color(7, 10, 8, 238));
        DrawRectBorder(sb, rect, 1, new Color(78, 61, 36, 255));

        var groove = new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(0, rect.Width - 4), Math.Max(0, rect.Height - 4));
        if (groove.Width > 0 && groove.Height > 0)
            sb.Draw(_pixel, groove, new Color(17, 19, 15, 245));

        int fillW = (int)MathF.Round(groove.Width * ratio);
        if (fillW > 0)
        {
            var fillRect = new Rectangle(groove.X, groove.Y, fillW, groove.Height);
            var source = new Rectangle(0, 0, _experienceFillTexture.Width, _experienceFillTexture.Height);
            DrawTiledStrip(sb, _experienceFillTexture, source, fillRect, horizontal: true, k: 1f, tint: Color.White);
            sb.Draw(_pixel, new Rectangle(fillRect.X, fillRect.Y, fillRect.Width, 1), new Color(255, 232, 171, 220));
        }

        int step = groove.Width / Math.Max(1, segments);
        for (int i = 1; i < segments; i++)
        {
            int nx = groove.X + (i * step);
            sb.Draw(_pixel, new Rectangle(nx, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)), new Color(5, 7, 6, 225));
            sb.Draw(_pixel, new Rectangle(nx + 1, rect.Y + 2, 1, Math.Max(1, rect.Height - 4)), AmberFillet * 0.72f);
        }
    }

    /// <summary>
    /// The largest scale at or below <paramref name="preferred"/> that keeps <paramref name="text"/>
    /// inside <paramref name="room"/> pixels. HUD labels come from the dictionary and from
    /// rebindable keys, so their width is not known when the layout is written.
    /// </summary>
    public static float FitScale(BitmapFont font, string text, float preferred, float room)
    {
        ArgumentNullException.ThrowIfNull(font);

        if (string.IsNullOrEmpty(text) || room <= 0f)
            return preferred;

        float width = font.Measure(text, preferred).X;
        return width <= room ? preferred : preferred * (room / width);
    }

    public void DrawLine(SpriteBatch sb, Vector2 a, Vector2 b, float thickness, Color color)
    {
        Vector2 diff = b - a;
        float len = diff.Length();
        if (len < 0.5f) return;
        float angle = MathF.Atan2(diff.Y, diff.X);
        sb.Draw(_pixel, a, null, color, angle, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
    }

    public void DrawRectBorder(SpriteBatch sb, Rectangle r, int thickness, Color color)
    {
        sb.Draw(_pixel, new Rectangle(r.X, r.Y, r.Width, thickness), color);
        sb.Draw(_pixel, new Rectangle(r.X, r.Bottom - thickness, r.Width, thickness), color);
        sb.Draw(_pixel, new Rectangle(r.X, r.Y, thickness, r.Height), color);
        sb.Draw(_pixel, new Rectangle(r.Right - thickness, r.Y, thickness, r.Height), color);
    }

    private void DrawCarvedFrame(SpriteBatch sb, Rectangle rect, bool warmBorder)
    {
        DrawRectBorder(sb, rect, 2, BarkBorderDark);

        var inner = new Rectangle(rect.X + 3, rect.Y + 3, rect.Width - 6, rect.Height - 6);
        Color fillet = warmBorder ? AmberFillet : new Color(96, 118, 94, 220);
        DrawRectBorder(sb, inner, 1, fillet);

        DrawCornerClasp(sb, rect.X + 1, rect.Y + 1, 1, 1, fillet);
        DrawCornerClasp(sb, rect.Right - 2, rect.Y + 1, -1, 1, fillet);
        DrawCornerClasp(sb, rect.X + 1, rect.Bottom - 2, 1, -1, fillet);
        DrawCornerClasp(sb, rect.Right - 2, rect.Bottom - 2, -1, -1, fillet);
    }

    private static void DrawTiledSurface(SpriteBatch sb, Texture2D tex, Rectangle rect, Color tint, int tileDisplaySize)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        int tileW = Math.Max(64, tileDisplaySize);
        int tileH = Math.Max(64, tileDisplaySize);

        for (int ty = 0; ty < rect.Height; ty += tileH)
        {
            int dstH = Math.Min(tileH, rect.Height - ty);
            int srcH = Math.Clamp((int)MathF.Round(tex.Height * (dstH / (float)tileH)), 1, tex.Height);

            for (int tx = 0; tx < rect.Width; tx += tileW)
            {
                int dstW = Math.Min(tileW, rect.Width - tx);
                int srcW = Math.Clamp((int)MathF.Round(tex.Width * (dstW / (float)tileW)), 1, tex.Width);

                sb.Draw(tex, new Rectangle(rect.X + tx, rect.Y + ty, dstW, dstH), new Rectangle(0, 0, srcW, srcH), tint);
            }
        }
    }

    private void DrawCornerClasp(SpriteBatch sb, int x, int y, int sx, int sy, Color color)
    {
        sb.Draw(_pixel, new Rectangle(sx > 0 ? x : x - 11, sy > 0 ? y : y - 2, 12, 3), color);
        sb.Draw(_pixel, new Rectangle(sx > 0 ? x : x - 2, sy > 0 ? y : y - 11, 3, 12), color);
        sb.Draw(_pixel, new Rectangle(sx > 0 ? x + 5 : x - 7, sy > 0 ? y + 5 : y - 7, 3, 3), AmberBright);
    }
}
