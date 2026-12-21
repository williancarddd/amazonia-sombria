using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

public sealed partial class AmazoniaUiTheme
{
    public void DrawLiquidOrb(
        SpriteBatch sb,
        BitmapFont font,
        int centerX,
        int centerY,
        int diameter,
        float fillRatio,
        Color deepColor,
        Color brightColor,
        float pulseTime,
        string topCaption,
        string numericText)
    {
        float ratio = Math.Clamp(fillRatio, 0f, 1f);
        int radius = diameter / 2;
        int innerRadius = radius - 5;
        int x0 = centerX - radius;
        int y0 = centerY - radius;

        // 1. Deep dark spherical cavity (the empty container behind the liquid)
        // Strictly circular: row by row with span = sqrt(innerRadius^2 - y^2)
        for (int y = -innerRadius; y <= innerRadius; y++)
        {
            int span = (int)MathF.Sqrt(Math.Max(0, (innerRadius * innerRadius) - (y * y)));
            if (span > 0)
            {
                float ny = y / (float)innerRadius;
                float radial = Math.Clamp(1f - (MathF.Abs(ny) * 0.45f), 0f, 1f);
                Color cavityCol = Color.Lerp(new Color(6, 9, 8, 255), new Color(18, 24, 20, 255), radial);
                sb.Draw(_pixel, new Rectangle(centerX - span, centerY + y, span * 2, 1), cavityCol);
            }
        }

        // 2. Dynamic Undulating Fluid Body with animated wave simulation
        // Strictly contained inside innerRadius (column by column with chord = sqrt(innerRadius^2 - dx^2))
        float isLow = ratio < 0.35f ? 1f : 0f;
        float pulseSpeed = MathHelper.Lerp(2.2f, 6.5f, isLow);
        float pulse = 0.5f + (0.5f * MathF.Sin(pulseTime * pulseSpeed));

        if (ratio > 0.005f)
        {
            float fillHeight = innerRadius * 2 * ratio;
            float targetSurfaceY = innerRadius - fillHeight; // relative to centerY

            float waveFreq1 = 0.085f;
            float waveSpeed1 = pulseTime * 3.4f;
            float waveAmp1 = 2.4f * (1f - (MathF.Abs(ratio - 0.5f) * 0.8f));

            float waveFreq2 = 0.17f;
            float waveSpeed2 = pulseTime * -5.1f;
            float waveAmp2 = 1.2f * (1f - (MathF.Abs(ratio - 0.5f) * 0.8f));

            for (int dx = -innerRadius; dx <= innerRadius; dx++)
            {
                int chord = (int)MathF.Sqrt(Math.Max(0, (innerRadius * innerRadius) - (dx * dx)));
                if (chord <= 0)
                    continue;

                float wave = (waveAmp1 * MathF.Sin((dx * waveFreq1) + waveSpeed1)) +
                             (waveAmp2 * MathF.Cos((dx * waveFreq2) + waveSpeed2));

                int colSurfaceY = (int)MathF.Round(targetSurfaceY + wave);
                int colTopY = Math.Clamp(colSurfaceY, -chord, chord);
                int colBottomY = chord;
                int colLiquidHeight = colBottomY - colTopY;

                if (colLiquidHeight <= 0)
                    continue;

                int drawX = centerX + dx;
                int startY = centerY + colTopY;

                // Foam / meniscus shimmer line (top 2px)
                Color foamColor = Color.Lerp(brightColor, Color.White, 0.65f + (0.25f * pulse));
                sb.Draw(_pixel, new Rectangle(drawX, startY, 1, Math.Min(2, colLiquidHeight)), foamColor);

                // Glowing upper liquid body
                int upperH = Math.Min(colLiquidHeight - 2, (int)(colLiquidHeight * 0.45f));
                if (upperH > 0)
                {
                    Color upperLiquid = Color.Lerp(deepColor, brightColor, 0.70f + (0.25f * pulse));
                    sb.Draw(_pixel, new Rectangle(drawX, startY + 2, 1, upperH), upperLiquid);
                }

                // Viscous deep core fluid
                int lowerH = colLiquidHeight - 2 - upperH;
                if (lowerH > 0)
                {
                    sb.Draw(_pixel, new Rectangle(drawX, startY + 2 + upperH, 1, lowerH), deepColor);
                }
            }

            // 3. Rising bioluminescent embers / bubbles inside the fluid (strictly inside innerRadius)
            for (int b = 0; b < 7; b++)
            {
                float seed = b * 1.37f;
                float driftX = MathF.Sin((pulseTime * 1.6f) + seed) * (innerRadius * 0.55f);
                float bubbleYNorm = ((pulseTime * 0.28f) + (b * 0.16f)) % 1f;
                float bubbleRelY = innerRadius - (bubbleYNorm * fillHeight);

                int bx = (int)(centerX + driftX);
                int by = (int)(centerY + bubbleRelY);

                int chordAtB = (int)MathF.Sqrt(Math.Max(0, (innerRadius * innerRadius) - ((bx - centerX) * (bx - centerX))));
                if (MathF.Abs(by - centerY) < chordAtB - 2 && by > centerY + targetSurfaceY)
                {
                    Color emberCol = Color.Lerp(brightColor, AmberBright, 0.4f + (0.3f * pulse));
                    sb.Draw(_pixel, new Rectangle(bx, by, 2, 2), emberCol * 0.85f);
                }
            }
        }

        // 4. Spherical 3D Glass Volume Sheen & Specular Highlights (Strictly within innerRadius)
        // Upper-left curved glass crescent highlight
        for (int a = 0; a < 22; a++)
        {
            float t = a / 21.0f;
            float angle = MathHelper.ToRadians(110f + (t * 65f));
            float dist = innerRadius - 4.5f;
            int gx = (int)(centerX + (MathF.Cos(angle) * dist));
            int gy = (int)(centerY - (MathF.Sin(angle) * dist));
            float alpha = MathF.Sin(t * MathF.PI) * 0.75f;
            sb.Draw(_pixel, new Rectangle(gx, gy, 2, 2), Color.White * alpha);
        }

        // Secondary inner crescent sheen
        for (int a = 0; a < 16; a++)
        {
            float t = a / 15.0f;
            float angle = MathHelper.ToRadians(118f + (t * 50f));
            float dist = innerRadius * 0.76f;
            int gx = (int)(centerX + (MathF.Cos(angle) * dist));
            int gy = (int)(centerY - (MathF.Sin(angle) * dist));
            float alpha = MathF.Sin(t * MathF.PI) * 0.35f;
            sb.Draw(_pixel, new Rectangle(gx, gy, 2, 2), Color.White * alpha);
        }

        // Concentrated glass glint hotspot
        int spotX = centerX - (int)(innerRadius * 0.36f);
        int spotY = centerY - (int)(innerRadius * 0.38f);
        sb.Draw(_pixel, new Rectangle(spotX - 1, spotY - 1, 3, 3), Color.White * 0.45f);
        sb.Draw(_pixel, new Rectangle(spotX, spotY, 2, 2), Color.White * 0.90f);

        // Lower-right ambient bounce rim
        for (int i = 0; i < 9; i++)
        {
            float t = i / 8.0f;
            float angle = MathHelper.ToRadians(290f + (t * 50f));
            float rimDist = innerRadius - 3.5f;
            int rx = (int)(centerX + (MathF.Cos(angle) * rimDist));
            int ry = (int)(centerY - (MathF.Sin(angle) * rimDist));
            float rimAlpha = MathF.Sin(t * MathF.PI) * 0.32f;
            sb.Draw(_pixel, new Rectangle(rx, ry, 2, 2), brightColor * rimAlpha);
        }

        // 5. Heavy Cast-Iron & Ancient Amazonian Carved Bezel Ring (Strictly within radius)
        int bezelOuter = radius;
        int bezelInner = innerRadius;
        for (int y = -bezelOuter; y <= bezelOuter; y++)
        {
            int outerSpan = (int)MathF.Sqrt(Math.Max(0, (bezelOuter * bezelOuter) - (y * y)));
            int innerSpan = (int)MathF.Sqrt(Math.Max(0, (bezelInner * bezelInner) - (y * y)));
            int rimThickness = outerSpan - innerSpan;
            if (rimThickness > 0)
            {
                float verticalShade = y < 0 ? 0.35f : -0.25f;
                Color stoneRim = Color.Lerp(BarkBorderDark, AmberFillet, Math.Clamp(0.35f + verticalShade, 0f, 1f));
                sb.Draw(_pixel, new Rectangle(centerX - outerSpan, centerY + y, rimThickness, 1), stoneRim);
                sb.Draw(_pixel, new Rectangle(centerX + innerSpan, centerY + y, rimThickness, 1), stoneRim);

                // Sharp dark iron outer outline pixel (ensures a razor-clean 1px circular boundary)
                sb.Draw(_pixel, new Rectangle(centerX - outerSpan, centerY + y, 1, 1), new Color(6, 9, 8, 255));
                sb.Draw(_pixel, new Rectangle(centerX + outerSpan - 1, centerY + y, 1, 1), new Color(6, 9, 8, 255));
            }
        }

        // 8 Golden Sun Rivets around the bezel ring
        for (int r = 0; r < 8; r++)
        {
            float angle = r * (MathHelper.TwoPi / 8f);
            float rivetDist = (bezelOuter + bezelInner) * 0.5f;
            int rx = (int)(centerX + (MathF.Cos(angle) * rivetDist));
            int ry = (int)(centerY + (MathF.Sin(angle) * rivetDist));

            sb.Draw(_pixel, new Rectangle(rx - 1, ry - 1, 3, 3), new Color(14, 18, 15, 240));
            sb.Draw(_pixel, new Rectangle(rx, ry, 2, 2), AmberBright);
        }

        // 6. Embossed Typography with Dark Outlines and Golden Warmth
        var numSize = font.Measure(numericText, 0.46f);
        var numPos = new Vector2(centerX - (numSize.X * 0.5f), centerY - (numSize.Y * 0.45f));

        Color shadow = new(4, 6, 5, 240);
        font.Draw(sb, numericText, numPos + new Vector2(1f, 1f), shadow, 0.46f);
        font.Draw(sb, numericText, numPos + new Vector2(-1f, 1f), shadow, 0.46f);
        font.Draw(sb, numericText, numPos + new Vector2(1f, -1f), shadow, 0.46f);
        font.Draw(sb, numericText, numPos + new Vector2(-1f, -1f), shadow, 0.46f);
        font.Draw(sb, numericText, numPos, Color.White, 0.46f);

        var capSize = font.Measure(topCaption, 0.38f);
        var capPos = new Vector2(centerX - (capSize.X * 0.5f), y0 + diameter + 3);
        font.Draw(sb, topCaption, capPos + new Vector2(1f, 1f), shadow, 0.38f);
        font.Draw(sb, topCaption, capPos, AmberBright, 0.38f);
    }

    /// <summary>
    /// Fills a guardian's outline row by row so it tapers to nothing at both ends like carved
    /// stone. The first cut of these guardians filled a plain rectangle and laid thin ridges over
    /// it; the ridges covered about a third of the block and the rest read on screen as a grey
    /// slab standing beside the orb.
    /// </summary>
    private void DrawGuardianSilhouette(SpriteBatch sb, int x, int top, int width, int height, bool hugsLeftEdge)
    {
        for (int row = 0; row < height; row++)
        {
            int rowWidth = (int)(width * GuardianProfile((row + 0.5f) / height));
            if (rowWidth < 1)
                continue;

            sb.Draw(
                _pixel,
                new Rectangle(hugsLeftEdge ? x : x + width - rowWidth, top + row, rowWidth, 1),
                new Color(7, 11, 9, 236));
        }
    }

    /// <summary>
    /// Stacked carved layers — feathers on one guardian, muscle ridges on the other — sized to the
    /// same taper as the silhouette and tall enough to leave no bare stone between them.
    /// </summary>
    private void DrawGuardianPlumage(SpriteBatch sb, int x, int top, int width, int height, bool hugsLeftEdge, Color lip, Color inlay)
    {
        const int layers = 7;
        int step = Math.Max(3, height / layers);

        for (int i = 0; i < layers; i++)
        {
            float t = i / (float)(layers - 1);
            int layerY = top + (i * step);
            int layerH = step - 1;
            int layerW = Math.Max(6, (int)(width * GuardianProfile((i + 0.5f) / layers)));
            int layerX = hugsLeftEdge ? x : x + width - layerW;

            sb.Draw(_pixel, new Rectangle(layerX, layerY, layerW, layerH), Color.Lerp(BarkBorderDark, PanelDeep, t * 0.4f));

            // Lit upper lip, so each layer reads as sitting on the one below it.
            sb.Draw(_pixel, new Rectangle(layerX + 2, layerY, layerW - 4, 2), lip);

            // Inlay down the outer edge, away from the orb.
            int inlayX = hugsLeftEdge ? layerX + layerW - 3 : layerX;
            sb.Draw(_pixel, new Rectangle(inlayX, layerY + 2, 3, Math.Max(2, layerH - 3)), inlay);
        }
    }

    /// <summary>Widest across the middle, tapering to nothing at both ends. 0 to 1 along the shape.</summary>
    private static float GuardianProfile(float t) => MathF.Pow(MathF.Sin(t * MathF.PI), 0.62f);

    /// <summary>
    /// Segmented horizontal experience bar (Essência / Experiência) positioned below the action slots.
    /// Divided into 10 golden notched pips with rich amber resin fill.
    /// </summary>
}
