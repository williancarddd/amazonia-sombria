using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Combat;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;


namespace AmazoniaSombria.Client.Presentation.Vfx;

public sealed partial class AttackVfxSystem
{
    // -------------------------------------------------------------------------
    // High-definition procedural VFX textures (generated once at scene load)
    // -------------------------------------------------------------------------

    private static Texture2D BuildSlashArcTexture(GraphicsDevice device, int size)
    {
        var data = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            // v=0 is top (forward tip of slash), v=1 is bottom (toward attacker).
            float ny = (y * inv) * 2f - 1f; // -1 (forward) to +1 (back)
            for (int x = 0; x < size; x++)
            {
                float nx = (x * inv) * 2f - 1f;
                // Center of crescent sits slightly behind origin so the arc curves forward nicely.
                float cx = nx;
                float cy = ny - 0.32f;
                float r = MathF.Sqrt(cx * cx + cy * cy);
                float angle = MathF.Atan2(cx, -cy); // 0 = dead ahead (-Y), +-pi/2 = sides

                float maxAngle = 1.24f;
                float angNorm = MathF.Abs(angle) / maxAngle;
                if (angNorm >= 1f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                // Crescent thickness peaks near the middle-front and tapers to sharp blades at both ends.
                float sweepBias = Math.Clamp((angle + maxAngle) / (2f * maxAngle), 0f, 1f);
                float endTaper = MathF.Pow(1f - angNorm * angNorm, 1.35f) * (0.45f + 0.55f * MathF.Pow(sweepBias, 0.55f));
                float outerR = 0.94f;
                float thickness = 0.34f * endTaper;
                float innerR = outerR - thickness;

                if (r > outerR || r < innerR || thickness <= 0.005f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float radial = (r - innerR) / thickness; // 0 = trailing inner edge, 1 = leading sharp blade edge
                float sharpRim = MathF.Pow(radial, 2.2f);
                float softEdge = Math.Clamp((1f - radial) * 9f, 0f, 1f) * Math.Clamp(radial * 2.4f, 0f, 1f);
                float brush = 0.78f + 0.22f * MathF.Sin(radial * 28f + angle * 9f) * MathF.Cos(angle * 15f);
                float alpha = Math.Clamp(softEdge * endTaper * brush * (0.55f + 0.65f * sharpRim), 0f, 1f);
                float brightness = Math.Clamp(0.65f + 0.45f * sharpRim, 0f, 1f);
                data[y * size + x] = Premult(brightness, alpha);
            }
        }

        return CreateTexture(device, size, size, data);
    }

    private static Texture2D BuildClawMarksTexture(GraphicsDevice device, int size)
    {
        var data = new Color[size * size];
        float inv = 1f / (size - 1);

        // 3 parallel claw marks: center longest, outer two slightly shorter and gracefully arched.
        ReadOnlySpan<float> trackOffsets = [-0.46f, 0.0f, 0.46f];
        ReadOnlySpan<float> trackLengths = [0.84f, 0.98f, 0.84f];
        ReadOnlySpan<float> trackWidths = [0.095f, 0.118f, 0.095f];
        ReadOnlySpan<float> trackCurvature = [0.09f, 0.07f, 0.05f];

        for (int y = 0; y < size; y++)
        {
            float ny = (y * inv) * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x * inv) * 2f - 1f; // -1..+1 along slash direction
                float bestAlpha = 0f;
                float bestCore = 0f;

                for (int c = 0; c < 3; c++)
                {
                    float len = trackLengths[c];
                    float along = nx / len;
                    if (MathF.Abs(along) >= 1f)
                        continue;

                    // Gentle natural claw arc curve + sharp needle tips at both ends.
                    float archY = trackOffsets[c] + trackCurvature[c] * (1f - along * along) - 0.05f * along;
                    float dist = MathF.Abs(ny - archY);

                    // Asymmetric tear profile: slightly fuller near the leading third, razor sharp at tip & tail.
                    float tipTaper = MathF.Pow(1f - along * along, 1.45f) * (0.65f + 0.35f * (along * 0.5f + 0.5f));
                    float halfW = trackWidths[c] * tipTaper;
                    if (halfW <= 0.002f || dist >= halfW)
                        continue;

                    float radial = 1f - dist / halfW; // 1 at claw spine, 0 at outer edge
                    float serrated = 0.84f + 0.16f * MathF.Sin(along * 26f + c * 2.1f);
                    float a = Math.Clamp(MathF.Pow(radial, 0.75f) * tipTaper * serrated * 1.15f, 0f, 1f);
                    float core = MathF.Pow(radial, 2.2f);
                    if (a > bestAlpha)
                    {
                        bestAlpha = a;
                        bestCore = core;
                    }
                }

                float bright = Math.Clamp(0.62f + 0.42f * bestCore, 0f, 1f);
                data[y * size + x] = Premult(bright, bestAlpha);
            }
        }

        return CreateTexture(device, size, size, data);
    }

    private static Texture2D BuildThrustBeamTexture(GraphicsDevice device, int width, int height)
    {
        var data = new Color[width * height];
        float invX = 1f / (width - 1);
        float invY = 1f / (height - 1);

        for (int y = 0; y < height; y++)
        {
            float ny = (y * invY) * 2f - 1f;
            for (int x = 0; x < width; x++)
            {
                float u = x * invX; // 0 = base/tail, 1 = sharp forward tip
                // Sharp spearhead envelope: widens quickly near front then narrows to a needle tip.
                float env = u < 0.72f
                    ? MathF.Pow(u / 0.72f, 0.85f)
                    : MathF.Pow((1f - u) / 0.28f, 0.65f);
                float halfH = MathF.Max(0.01f, 0.58f * env);
                float dist = MathF.Abs(ny);
                if (dist >= halfH)
                {
                    data[y * width + x] = Color.Transparent;
                    continue;
                }

                float radial = 1f - dist / halfH;
                float streak = 0.82f + 0.18f * MathF.Sin(u * 22f - dist * 16f);
                float alpha = Math.Clamp(MathF.Pow(radial, 1.1f) * env * streak, 0f, 1f);
                float bright = Math.Clamp(0.55f + 0.50f * MathF.Pow(radial, 2.0f) * (0.5f + 0.5f * u), 0f, 1f);
                data[y * width + x] = Premult(bright, alpha);
            }
        }

        return CreateTexture(device, width, height, data);
    }

    private static Texture2D BuildStormVortexTexture(GraphicsDevice device, int size)
    {
        var data = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = (y * inv) * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x * inv) * 2f - 1f;
                float r = MathF.Sqrt(nx * nx + ny * ny);
                if (r >= 0.98f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float angle = MathF.Atan2(ny, nx);
                // 3-arm swirling storm vortex + bright outer shock ring + soft core.
                float spiral = 0.5f + 0.5f * MathF.Sin(angle * 3f + r * 9.5f);
                float spiralSharp = MathF.Pow(spiral, 1.8f);
                float ring = MathF.Exp(-MathF.Pow((r - 0.68f) / 0.17f, 2f));
                float innerRing = MathF.Exp(-MathF.Pow((r - 0.34f) / 0.18f, 2f)) * 0.65f;
                float edgeFade = Math.Clamp((0.98f - r) * 5.0f, 0f, 1f);

                float intensity = (ring * (0.45f + 0.75f * spiralSharp) + innerRing * spiralSharp) * edgeFade;
                float alpha = Math.Clamp(intensity, 0f, 1f);
                float bright = Math.Clamp(0.60f + 0.45f * spiralSharp, 0f, 1f);
                data[y * size + x] = Premult(bright, alpha);
            }
        }

        return CreateTexture(device, size, size, data);
    }

    private static Texture2D BuildStormOrbTexture(GraphicsDevice device, int size)
    {
        var data = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = (y * inv) * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x * inv) * 2f - 1f;
                float r = MathF.Sqrt(nx * nx + ny * ny);
                if (r >= 1f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float angle = MathF.Atan2(ny, nx);
                float rays = 0.65f + 0.35f * MathF.Pow(0.5f + 0.5f * MathF.Sin(angle * 6f + r * 5f), 2f);
                float core = MathF.Exp(-r * r * 6.5f);
                float halo = MathF.Pow(1f - r, 2.2f) * rays * 0.72f;
                float alpha = Math.Clamp(core + halo, 0f, 1f);
                float bright = Math.Clamp(0.65f + 0.45f * core, 0f, 1f);
                data[y * size + x] = Premult(bright, alpha);
            }
        }

        return CreateTexture(device, size, size, data);
    }

    private static Texture2D BuildThornDartTexture(GraphicsDevice device, int width, int height)
    {
        var data = new Color[width * height];
        float invX = 1f / (width - 1);
        float invY = 1f / (height - 1);

        for (int y = 0; y < height; y++)
        {
            float ny = (y * invY) * 2f - 1f;
            for (int x = 0; x < width; x++)
            {
                float u = x * invX; // 0 = tail feathers, 1 = needle tip
                float halfH = u < 0.24f
                    ? MathHelper.Lerp(0.38f, 0.14f, u / 0.24f) // fletched fiber tail
                    : u < 0.70f
                        ? 0.13f                               // slim dart shaft
                        : MathHelper.Lerp(0.20f, 0.01f, (u - 0.70f) / 0.30f); // sharp poisoned tip

                float dist = MathF.Abs(ny);
                if (dist >= halfH)
                {
                    data[y * width + x] = Color.Transparent;
                    continue;
                }

                float radial = 1f - dist / halfH;
                float alpha = Math.Clamp(MathF.Pow(radial, 0.55f), 0f, 1f);
                float bright = u > 0.68f ? 1.0f : 0.68f + 0.25f * radial;
                data[y * width + x] = Premult(bright, alpha);
            }
        }

        return CreateTexture(device, width, height, data);
    }

    private static Texture2D BuildTrailRibbonTexture(GraphicsDevice device, int width, int height)
    {
        var data = new Color[width * height];
        float invX = 1f / (width - 1);
        float invY = 1f / (height - 1);

        for (int y = 0; y < height; y++)
        {
            float ny = MathF.Abs((y * invY) * 2f - 1f);
            float cross = MathF.Pow(1f - ny, 1.65f);
            for (int x = 0; x < width; x++)
            {
                float u = x * invX; // 0 = head, 1 = tail
                float along = MathF.Pow(1f - u, 0.9f);
                float wisp = 0.80f + 0.20f * MathF.Sin(u * 20f + ny * 8f);
                float alpha = Math.Clamp(cross * along * wisp, 0f, 1f);
                float bright = Math.Clamp(0.65f + 0.35f * (1f - ny), 0f, 1f);
                data[y * width + x] = Premult(bright, alpha);
            }
        }

        return CreateTexture(device, width, height, data);
    }

    private static Texture2D BuildImpactCrackTexture(GraphicsDevice device, int size)
    {
        var data = new Color[size * size];
        float inv = 1f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = (y * inv) * 2f - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x * inv) * 2f - 1f;
                float r = MathF.Sqrt(nx * nx + ny * ny);
                if (r >= 0.98f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float angle = MathF.Atan2(ny, nx);
                // 7 radial jagged crack spokes + shock ring.
                float spokes = MathF.Pow(0.5f + 0.5f * MathF.Cos(angle * 7f + MathF.Sin(r * 14f) * 0.65f), 8f);
                float crackFade = Math.Clamp((0.95f - r) * 2.4f, 0f, 1f) * Math.Clamp(r * 6f, 0f, 1f);
                float ring = MathF.Exp(-MathF.Pow((r - 0.72f) / 0.12f, 2f)) * 0.72f;
                float alpha = Math.Clamp(spokes * crackFade * 0.92f + ring, 0f, 1f);
                float bright = Math.Clamp(0.58f + 0.42f * spokes, 0f, 1f);
                data[y * size + x] = Premult(bright, alpha);
            }
        }

        return CreateTexture(device, size, size, data);
    }

    private static Color Premult(float brightness, float alpha)
    {
        byte c = (byte)Math.Clamp((int)(brightness * alpha * 255f), 0, 255);
        byte a = (byte)Math.Clamp((int)(alpha * 255f), 0, 255);
        return new Color(c, c, c, a);
    }

    private static Texture2D CreateTexture(GraphicsDevice device, int w, int h, Color[] pixels)
    {
        var tex = new Texture2D(device, w, h);
        tex.SetData(pixels);
        return tex;
    }
}
