using AmazoniaSombria.Client.Assets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Procedural;

/// <summary>
/// Periodic value noise and fBm utilities plus lightweight base procedural textures (terrain detail, soft discs, clouds).
/// </summary>
public static class ProceduralTextures
{
    public static float Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }
    }

    public static float ValueNoise(float x, float y, int px, int py, int seed)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int xa = Mod(x0, px), xb = Mod(x0 + 1, px), ya = Mod(y0, py), yb = Mod(y0 + 1, py);
        float a = Hash(xa, ya, seed), b = Hash(xb, ya, seed);
        float c = Hash(xa, yb, seed), d = Hash(xb, yb, seed);
        return MathHelper.Lerp(MathHelper.Lerp(a, b, fx), MathHelper.Lerp(c, d, fx), fy);
    }

    public static float Fbm(float u, float v, int cellsX, int cellsY, int octaves, int seed)
    {
        float sum = 0f, amp = 0.5f, norm = 0f;
        int f = 1;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * ValueNoise(u * cellsX * f, v * cellsY * f, cellsX * f, cellsY * f, seed + o * 31);
            norm += amp;
            amp *= 0.5f;
            f *= 2;
        }
        return sum / norm;
    }

    public static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    public static Texture2D Pixel(GraphicsDevice device)
    {
        var tex = new Texture2D(device, 1, 1);
        tex.SetData([Color.White]);
        return tex;
    }

    public static Texture2D SoftDisc(GraphicsDevice device, int size, float core)
    {
        var data = new Color[size * size];
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r)) / r;
            float a = d < core ? 1f : MathF.Pow(Math.Clamp(1f - (d - core) / (1f - core), 0f, 1f), 2.2f) * 0.6f;
            data[y * size + x] = Premultiply(Vector3.One, a);
        }
        var tex = new Texture2D(device, size, size);
        tex.SetData(data);
        return tex;
    }

    public static Texture2D SoftRing(GraphicsDevice device, int size, float innerRadius = 0.62f, float outerRadius = 0.96f)
    {
        var data = new Color[size * size];
        float r = size * 0.5f;
        float mid = (innerRadius + outerRadius) * 0.5f;
        float halfBand = MathF.Max(0.02f, (outerRadius - innerRadius) * 0.5f);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f - r) / r;
            float dy = (y + 0.5f - r) / r;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            float distFromBand = MathF.Abs(d - mid) / halfBand;
            float ring = distFromBand >= 1f ? 0f : MathF.Pow(1f - distFromBand, 1.8f);
            // Subtle organic shimmer along the circle circumference so the ring reads like ash/firelight, not a UI circle.
            float angle = MathF.Atan2(dy, dx);
            float organic = 0.82f + 0.18f * MathF.Sin(angle * 7f) * MathF.Cos(angle * 3f);
            data[y * size + x] = Premultiply(Vector3.One, ring * organic);
        }
        var tex = new Texture2D(device, size, size);
        tex.SetData(data);
        return tex;
    }

    /// <summary>
    /// Crisp targeting ring with soft translucent interior fill and four cardinal ticks,
    /// used for live hold-to-aim ability area and range previews on the terrain.
    /// </summary>
    public static Texture2D AimRing(GraphicsDevice device, int size = 128)
    {
        var data = new Color[size * size];
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f - r) / r;
            float dy = (y + 0.5f - r) / r;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d > 1f)
            {
                data[y * size + x] = Color.Transparent;
                continue;
            }

            float rim = SmoothStep(0.87f, 0.92f, d) * (1f - SmoothStep(0.96f, 1.0f, d));
            float innerFill = (1f - SmoothStep(0.88f, 0.93f, d)) * (0.11f + 0.10f * d * d);

            float absX = MathF.Abs(dx);
            float absY = MathF.Abs(dy);
            bool onTick = d is >= 0.78f and <= 0.94f && (absX < 0.025f || absY < 0.025f);
            float tick = onTick ? 0.55f : 0f;

            float alpha = Math.Clamp(MathF.Max(rim * 0.92f, MathF.Max(innerFill, tick)), 0f, 1f);
            float bright = rim > 0.25f || onTick ? 1f : 0.85f;
            data[y * size + x] = Premultiply(new Vector3(bright), alpha);
        }

        var tex = new Texture2D(device, size, size);
        tex.SetData(data);
        return tex;
    }

    /// <summary>
    /// Directional targeting corridor (+v points forward along the skill direction) with bright side rails,
    /// soft translucent lane fill, and a pointed arrowhead tip at the far edge.
    /// </summary>
    public static Texture2D AimLane(GraphicsDevice device, int width = 64, int height = 128)
    {
        var data = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float nx = (x + 0.5f) / width * 2f - 1f;
            float v = (y + 0.5f) / height;
            float absX = MathF.Abs(nx);

            float maxHalf = v <= 0.84f ? 0.92f : 0.92f * Math.Clamp((1f - v) / 0.16f, 0f, 1f);
            if (absX > maxHalf || v < 0.02f || v > 0.99f)
            {
                data[y * width + x] = Color.Transparent;
                continue;
            }

            float edgeDist = maxHalf - absX;
            float sideRail = 1f - SmoothStep(0.05f, 0.14f, edgeDist);
            float tipEdge = v > 0.80f ? (1f - SmoothStep(0.06f, 0.16f, edgeDist)) : 0f;
            float originFade = SmoothStep(0.02f, 0.10f, v);
            float baseFill = 0.20f * originFade * (0.75f + 0.25f * v);

            float chevronWave = MathF.Sin((v * 5f - absX * 0.65f) * MathF.PI * 2f);
            float chevron = v < 0.82f && absX < 0.65f ? MathF.Max(0f, chevronWave - 0.68f) * 1.1f * originFade : 0f;

            float alpha = Math.Clamp(MathF.Max(MathF.Max(sideRail, tipEdge) * 0.92f, baseFill + chevron), 0f, 1f);
            data[y * width + x] = Premultiply(Vector3.One, alpha);
        }

        var tex = new Texture2D(device, width, height);
        tex.SetData(data);
        return tex;
    }

    public static Texture2D Puff(GraphicsDevice device, int size, int seed)
    {
        var data = new Color[size * size];
        float r = size * 0.5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f - r) / r, dy = (y + 0.5f - r) / r;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            float n = Fbm(x / (float)size, y / (float)size, 4, 4, 3, seed);
            float a = SmoothStep(1f, 0.45f, d + (n - 0.5f) * 0.5f);
            float shade = 0.82f + 0.18f * (1f - y / (float)size);
            data[y * size + x] = Premultiply(new Vector3(shade), a);
        }
        var tex = new Texture2D(device, size, size);
        tex.SetData(data);
        return tex;
    }

    /// <summary>
    /// A boot sole seen from above: heavy ball of the foot and heel with a light arch between them,
    /// and tread bars so it still reads as a print rather than a blob at decal size.
    /// </summary>
    /// <remarks>
    /// The toe points towards +v of the texture, which <c>BillboardBatch.AddGroundDecal</c> maps onto
    /// +Z at zero rotation — the direction an actor at yaw 0 faces — so passing the actor's yaw as the
    /// decal rotation makes the print point the way it walked.
    /// </remarks>
    public static Texture2D BootPrint(GraphicsDevice device, int size)
    {
        var data = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float nx = (x + 0.5f) / size * 2f - 1f;
            float ny = 1f - (y + 0.5f) / size * 2f; // -1 at the toe end, +1 at the heel end

            float forefoot = SmoothStep(0.10f, -0.50f, ny);
            float heel = SmoothStep(0.20f, 0.72f, ny);
            float halfWidth = 0.47f + 0.36f * forefoot + 0.22f * heel;

            float edge = 1f - SmoothStep(halfWidth - 0.17f, halfWidth, MathF.Abs(nx));
            float cap = 1f - SmoothStep(0.78f, 0.94f, MathF.Abs(ny));
            float arch = 1f - 0.62f * SmoothStep(0.30f, 0.04f, MathF.Abs(ny - 0.06f));
            float bars = 0.76f + 0.24f * MathF.Abs(MathF.Sin(ny * 10.5f));

            data[y * size + x] = Premultiply(Vector3.One, edge * cap * arch * bars);
        }

        var tex = new Texture2D(device, size, size);
        tex.SetData(data);
        return tex;
    }

    public static Texture2D TerrainDetail(GraphicsDevice device, int size, int seed)
    {
        var data = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = x / (float)size, v = y / (float)size;
            float n1 = Fbm(u, v, 6, 6, 4, seed);
            float n2 = Hash(x, y, seed + 19);
            float fine = Fbm(u * 2.5f, v * 2.5f, 10, 10, 3, seed + 47);
            float blades = 0.70f + 0.38f * n1 + 0.16f * (fine - 0.5f) + 0.08f * (n2 - 0.5f);
            data[y * size + x] = Premultiply(new Vector3(blades), 1f);
        }
        return TextureLoader.CreateMipmappedTexture(device, size, size, data);
    }

    /// <summary>
    /// Minimal neutral silhouette placeholder for the protagonist until Phase 1 Amazonian spritesheets arrive (D17).
    /// </summary>
    public static Texture2D ActorPlaceholder(GraphicsDevice device, int w = 64, int h = 96)
    {
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float nx = (x + 0.5f) / w - 0.5f;
            float ny = (y + 0.5f) / h;

            // Head circle + tapered cloak torso + feet base.
            float headD = MathF.Sqrt(nx * nx / (0.14f * 0.14f) + (ny - 0.19f) * (ny - 0.19f) / (0.11f * 0.11f));
            bool inHead = headD <= 1f;
            float halfBodyW = MathHelper.Lerp(0.16f, 0.27f, Math.Clamp((ny - 0.30f) / 0.58f, 0f, 1f));
            bool inBody = ny is >= 0.28f and <= 0.92f && MathF.Abs(nx) <= halfBodyW;

            if (!inHead && !inBody)
            {
                data[y * w + x] = Color.Transparent;
                continue;
            }

            // Warm forest-ochre silhouette with subtle edge highlight.
            float edge = inHead
                ? 1f - headD
                : 1f - MathF.Abs(nx) / MathF.Max(0.01f, halfBodyW);
            var col = inHead
                ? Vector3.Lerp(new Vector3(0.55f, 0.42f, 0.30f), new Vector3(0.82f, 0.68f, 0.50f), edge)
                : Vector3.Lerp(new Vector3(0.18f, 0.32f, 0.22f), new Vector3(0.32f, 0.52f, 0.34f), edge);

            // Subtle ochre sash band across chest.
            if (inBody && ny is >= 0.44f and <= 0.52f)
                col = new Vector3(0.76f, 0.46f, 0.18f);

            data[y * w + x] = Premultiply(col, 1f);
        }

        var tex = new Texture2D(device, w, h);
        tex.SetData(data);
        return tex;
    }

    private static int Mod(int a, int m) => ((a % m) + m) % m;

    private static Color Premultiply(Vector3 rgb, float a)
    {
        a = Math.Clamp(a, 0f, 1f);
        rgb = Vector3.Clamp(rgb, Vector3.Zero, Vector3.One);
        return new Color(rgb * a) { A = (byte)(a * 255) };
    }
}
