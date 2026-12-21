using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

/// <summary>
/// Generates fallback procedural UI surfaces, Diablo-style circular orb layers, atmospheric glow/vignette,
/// and crisp 32x32 procedural icons used by <see cref="AmazoniaUiTheme"/>.
/// </summary>
internal static class UiProceduralFactory
{
    public static Texture2D CreateBarkTexture(GraphicsDevice device, int w, int h)
    {
        var tex = new Texture2D(device, w, h);
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float grain = MathF.Sin(x * 0.42f + MathF.Sin(y * 0.08f) * 2.4f) * 0.5f + 0.5f;
                float fine = ((Hash(x, y) & 0xFF) / 255f - 0.5f) * 0.14f;
                float knot = MathF.Sin((x * 0.11f) + (y * 0.05f)) * 0.12f;
                float v = Math.Clamp(0.22f + grain * 0.16f + fine + knot, 0f, 1f);

                byte r = (byte)(12 + v * 28);
                byte g = (byte)(17 + v * 26);
                byte b = (byte)(13 + v * 17);
                data[y * w + x] = new Color(r, g, b, (byte)242);
            }
        }
        tex.SetData(data);
        return tex;
    }

    public static Texture2D CreateMapCanvasTexture(GraphicsDevice device, int w, int h)
    {
        var tex = new Texture2D(device, w, h);
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float wave = MathF.Sin(x * 0.09f) * MathF.Cos(y * 0.09f) * 0.18f;
                float contour = MathF.Abs(MathF.Sin((x + y * 0.7f) * 0.14f + MathF.Sin(y * 0.12f))) < 0.06f ? 0.14f : 0f;
                float noise = ((Hash(x * 3, y * 3) & 0xFF) / 255f - 0.5f) * 0.10f;
                float v = Math.Clamp(0.30f + wave + contour + noise, 0f, 1f);

                byte r = (byte)(18 + v * 36);
                byte g = (byte)(24 + v * 34);
                byte b = (byte)(16 + v * 22);
                data[y * w + x] = new Color(r, g, b, (byte)245);
            }
        }
        tex.SetData(data);
        return tex;
    }

    public static Texture2D CreateExperienceFillTexture(GraphicsDevice device, int width, int height)
    {
        var texture = new Texture2D(device, width, height);
        var pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float vertical = y / (float)Math.Max(1, height - 1);
            for (int x = 0; x < width; x++)
            {
                float phase = MathHelper.TwoPi * x / width;
                float grain = (MathF.Sin(phase) * 0.5f) + (MathF.Sin(phase * 3f + y * 0.7f) * 0.18f);
                float resin = Math.Clamp(0.58f + grain * 0.22f - vertical * 0.18f, 0f, 1f);
                byte r = (byte)(104f + resin * 135f);
                byte g = (byte)(43f + resin * 112f);
                byte b = (byte)(10f + resin * 46f);

                if (y == 0)
                {
                    r = 255;
                    g = 220;
                    b = 142;
                }
                else if (y == height - 1)
                {
                    r = (byte)(r * 0.68f);
                    g = (byte)(g * 0.68f);
                    b = (byte)(b * 0.68f);
                }

                pixels[y * width + x] = new Color(r, g, b, (byte)255);
            }
        }

        texture.SetData(pixels);
        return texture;
    }

    public static Texture2D CreateOrbMaskTexture(GraphicsDevice device, int size)
    {
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        float half = (size - 1) * 0.5f;
        float radius = half - 3.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - half;
                float dy = y - half;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist > radius + 1f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float edgeAlpha = Math.Clamp(radius + 1f - dist, 0f, 1f);
                float nx = dx / radius;
                float ny = dy / radius;
                float shade = Math.Clamp(1.08f - (nx * nx + (ny + 0.18f) * (ny + 0.18f)) * 0.52f, 0.35f, 1.05f);
                byte c = (byte)Math.Clamp(shade * 255f, 0f, 255f);
                // Premultiplied: BlendState.AlphaBlend adds src.rgb outright, so a raw colour
                // still paints where its alpha is zero. Left raw, the glass layer alone
                // dumped ~217 per channel over the whole orb and washed it white.
                data[y * size + x] = Color.FromNonPremultiplied(c, c, c, (int)(edgeAlpha * 255f));
            }
        }
        tex.SetData(data);
        return tex;
    }

    public static Texture2D CreateOrbGlassTexture(GraphicsDevice device, int size)
    {
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        float half = (size - 1) * 0.5f;
        float radius = half - 3.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / radius;
                float dy = (y - half) / radius;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist >= 0.96f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float hx = (dx + 0.34f) * 1.45f;
                float hy = (dy + 0.38f) * 2.15f;
                float spec = MathF.Exp(-(hx * hx + hy * hy) * 3.8f) * 0.52f;
                float rim = MathF.Pow(MathF.Max(0f, dist - 0.68f) / 0.28f, 2f) * (dy > 0.2f ? 0.20f : 0.08f);
                float a = Math.Clamp(spec + rim, 0f, 0.72f);
                // Premultiplied: BlendState.AlphaBlend adds src.rgb outright, so a raw colour
                // still paints where its alpha is zero. Left raw, the glass layer alone
                // dumped ~217 per channel over the whole orb and washed it white.
                data[y * size + x] = Color.FromNonPremultiplied(255, 248, 230, (int)(a * 255f));
            }
        }
        tex.SetData(data);
        return tex;
    }

    public static Texture2D CreateOrbBezelTexture(GraphicsDevice device, int size)
    {
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        float half = (size - 1) * 0.5f;
        float outerR = half - 0.5f;
        float innerR = half - 5.2f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - half;
                float dy = y - half;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist < innerR - 0.8f || dist > outerR + 0.8f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }

                float angle = MathF.Atan2(dy, dx);
                float carvedNotch = MathF.Sin(angle * 12f) * 0.14f;
                float ringT = (dist - innerR) / MathF.Max(0.1f, outerR - innerR);
                float ridge = 1f - MathF.Abs(ringT * 2f - 1f);
                float alpha = Math.Clamp(MathF.Min(dist - (innerR - 0.8f), (outerR + 0.8f) - dist), 0f, 1f);

                Color c = Color.Lerp(AmazoniaUiTheme.BarkBorderDark, AmazoniaUiTheme.AmberFillet, Math.Clamp(ridge * 0.88f + carvedNotch, 0f, 1f));
                if (dy < 0) c = Color.Lerp(c, AmazoniaUiTheme.AmberBright, 0.22f * ridge);
                // Premultiplied: BlendState.AlphaBlend adds src.rgb outright, so a raw colour
                // still paints where its alpha is zero. Left raw, the glass layer alone
                // dumped ~217 per channel over the whole orb and washed it white.
                data[y * size + x] = Color.FromNonPremultiplied(c.R, c.G, c.B, (int)(alpha * 255f));
            }
        }
        tex.SetData(data);
        return tex;
    }

    public static Texture2D CreateGlowTexture(GraphicsDevice device, int size)
    {
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                if (d >= 1f)
                {
                    data[y * size + x] = Color.Transparent;
                    continue;
                }
                float a = MathF.Pow(1f - d, 2.2f);
                data[y * size + x] = Color.FromNonPremultiplied(255, 255, 255, (int)(a * 255f));
            }
        }
        tex.SetData(data);
        return tex;
    }

    public static Texture2D CreateVignetteTexture(GraphicsDevice device, int w, int h)
    {
        var tex = new Texture2D(device, w, h);
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float nx = (x / (float)(w - 1)) * 2f - 1f;
                float ny = (y / (float)(h - 1)) * 2f - 1f;
                float d = MathF.Sqrt(nx * nx + ny * ny);
                float a = Math.Clamp((d - 0.45f) * 0.95f, 0f, 0.82f);
                data[y * w + x] = Color.FromNonPremultiplied(3, 7, 5, (int)(a * 255f));
            }
        }
        tex.SetData(data);
        return tex;
    }

    /// <summary>
    /// Side to draw <see cref="CreateMapRimTexture"/> at, as a multiple of the map's disc
    /// diameter. The texture's bands are cut for exactly this factor, so the two travel together.
    /// </summary>
    public const float MapRimDrawScale = 1.14f;

    /// <summary>
    /// A thin, soft dark ring sitting astride the minimap's edge — the whole texture is
    /// transparent apart from that band. The map blit underneath is already cut to the disc, so
    /// nothing here has to hide square corners; the ring only separates the map from the scene
    /// behind it and eats the stair-stepping of the clipped blit's rim.
    /// <para>
    /// It is dark bark rather than black, and never fully opaque: the brief is a contour, not a
    /// frame. The band is centred on d = 1 / <see cref="MapRimDrawScale"/>, where the disc's own
    /// edge lands once the texture is drawn at that scale.
    /// </para>
    /// </summary>
    public static Texture2D CreateMapRimTexture(GraphicsDevice device, int size)
    {
        const float discEdge = 1f / MapRimDrawScale;  // 0.877: the map's rim in texture space
        const float bandIn = discEdge - 0.055f;       // where the contour starts to darken
        const float bandOut = discEdge + 0.020f;      // last fully dark ring, then it dissolves
        const float peakAlpha = 0.62f;                // a contour, not a backdrop

        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = MathF.Sqrt((dx * dx) + (dy * dy));

                float a = Smoothstep(bandIn, discEdge, d) * (1f - Smoothstep(bandOut, 1f, d));

                // Premultiplied: SpriteBatch blends with BlendState.AlphaBlend, which adds src.rgb
                // outright. A raw colour with alpha 0 still carries its rgb and tints the whole
                // quad, which is how the first cut of this texture lit up a square on the scene.
                data[(y * size) + x] = Color.FromNonPremultiplied(14, 17, 13, (int)(a * peakAlpha * 255f));
            }
        }

        tex.SetData(data);
        return tex;
    }

    private static float Smoothstep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>
    /// A chevron pointing up the texture, antialiased and white so a tint picks its colour. Drawn
    /// twice — larger and dark underneath, then at size — it carries its own outline without the
    /// texture having to store one.
    /// </summary>
    public static Texture2D CreateFacingArrowTexture(GraphicsDevice device, int size)
    {
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        var apex = new Vector2(0.5f, 0.02f);
        var right = new Vector2(0.92f, 0.98f);
        var notch = new Vector2(0.5f, 0.56f);
        var left = new Vector2(0.08f, 0.98f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // 3x3 supersample: at this size a hard test leaves visible stair-stepping.
                int hits = 0;
                for (int sy = 0; sy < 3; sy++)
                {
                    for (int sx = 0; sx < 3; sx++)
                    {
                        var p = new Vector2((x + ((sx + 0.5f) / 3f)) / size, (y + ((sy + 0.5f) / 3f)) / size);
                        if (InTriangle(p, apex, right, notch) || InTriangle(p, apex, notch, left))
                            hits++;
                    }
                }

                // Premultiplied, for the reason spelled out in CreateMapRimTexture: left raw,
                // the transparent corners of this quad render as solid white.
                data[(y * size) + x] = Color.FromNonPremultiplied(255, 255, 255, (int)(hits / 9f * 255f));
            }
        }

        tex.SetData(data);
        return tex;
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Cross(p - a, b - a);
        float d2 = Cross(p - b, c - b);
        float d3 = Cross(p - c, a - c);
        bool negative = d1 < 0f || d2 < 0f || d3 < 0f;
        bool positive = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(negative && positive);
    }

    private static float Cross(Vector2 u, Vector2 v) => (u.X * v.Y) - (u.Y * v.X);

    /// <summary>
    /// A round badge: dark stone face inside a thin amber ring, antialiased, transparent outside.
    /// Drawing a cooldown through a source rectangle of this texture clips the shade to the circle
    /// for free, which is why the face is opaque rather than a ring alone.
    /// </summary>
    public static Texture2D CreateRoundBadgeTexture(GraphicsDevice device, int size)
    {
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = MathF.Sqrt((dx * dx) + (dy * dy));

                // Coverage feathered over the outermost texel so the rim is not stair-stepped.
                float coverage = 1f - Smoothstep(1f - (1.6f / half), 1f, d);
                if (coverage <= 0f)
                {
                    data[(y * size) + x] = Color.Transparent;
                    continue;
                }

                float ring = Smoothstep(0.70f, 0.86f, d) * (1f - Smoothstep(0.92f, 1f, d));
                Color face = Color.Lerp(new Color(22, 18, 13), new Color(13, 11, 8), d);
                Color c = Color.Lerp(face, AmazoniaUiTheme.AmberFillet, ring);

                data[(y * size) + x] = Color.FromNonPremultiplied(c.R, c.G, c.B, (int)(coverage * 245f));
            }
        }

        tex.SetData(data);
        return tex;
    }

    public static void PopulateProceduralIcons(GraphicsDevice device, Dictionary<string, Texture2D> icons)
    {
        icons["consumable_health"] = PaintGlyph(device, (x, y) =>
        {
            float dx = x - 15.5f, dy = y - 18f;
            if (dx * dx + dy * dy <= 72f) return new Color(206, 46, 52);
            if (MathF.Abs(x - 15.5f) <= 3.2f && y is >= 6 and <= 12) return new Color(188, 152, 92);
            return Color.Transparent;
        });

        icons["consumable_sap"] = PaintGlyph(device, (x, y) =>
        {
            float dx = x - 15.5f, dy = y - 18f;
            if (dx * dx + dy * dy <= 70f) return new Color(56, 174, 200);
            if (MathF.Abs(x - 15.5f) <= 3.2f && y is >= 6 and <= 12) return new Color(188, 152, 92);
            return Color.Transparent;
        });

        icons["repair"] = PaintGlyph(device, (x, y) =>
        {
            if (x is >= 8 and <= 23 && y is >= 6 and <= 25)
            {
                if (y is >= 14 and <= 17) return new Color(214, 156, 64);
                return new Color(212, 194, 152);
            }
            return Color.Transparent;
        });

        icons["weapon"] = PaintGlyph(device, (x, y) =>
        {
            float diag = MathF.Abs((x + y) - 31f);
            if (diag <= 2.6f && x is >= 6 and <= 25 && y is >= 6 and <= 25)
                return x > 18 ? new Color(156, 108, 62) : new Color(210, 218, 212);
            if (MathF.Abs((x - y) - 6f) <= 2.2f && x is >= 15 and <= 23)
                return AmazoniaUiTheme.AmberFillet;
            return Color.Transparent;
        });

        icons["strike_blade"] = PaintGlyph(device, (x, y) =>
        {
            float diag = MathF.Abs((x + y) - 25f);
            if (diag <= 2.4f && x is >= 2 and <= 24 && y is >= 2 and <= 24)
            {
                if (x <= 6 && y >= 18)
                    return new Color(185, 138, 88);
                if (diag <= 0.8f)
                    return new Color(245, 240, 230);
                return new Color(205, 195, 185);
            }
            if (MathF.Abs((x - y) - (-11f)) <= 1.8f && x is >= 5 and <= 9 && y is >= 16 and <= 20)
                return AmazoniaUiTheme.AmberFillet;
            return Color.Transparent;
        });

        icons["outfit"] = PaintGlyph(device, (x, y) =>
        {
            if (y is >= 7 and <= 25 && MathF.Abs(x - 15.5f) <= (y < 14 ? 9.5f : 7.5f))
            {
                if (y is >= 7 and <= 10 && MathF.Abs(x - 15.5f) <= 3.5f) return Color.Transparent;
                return new Color(112, 146, 104);
            }
            return Color.Transparent;
        });

        icons["talisman"] = PaintGlyph(device, (x, y) =>
        {
            float manhattan = MathF.Abs(x - 15.5f) + MathF.Abs(y - 16.5f);
            if (manhattan <= 9.5f)
                return manhattan <= 4.5f ? AmazoniaUiTheme.AmberBright : AmazoniaUiTheme.AmberFillet;
            return Color.Transparent;
        });

        icons["tool"] = PaintGlyph(device, (x, y) =>
        {
            float dx = x - 15.5f, dy = y - 17f;
            if (dx * dx + dy * dy <= 52f) return new Color(238, 190, 88);
            if (MathF.Abs(x - 15.5f) <= 5f && y is >= 7 and <= 10) return new Color(142, 118, 86);
            return Color.Transparent;
        });

        icons["amber"] = PaintGlyph(device, (x, y) =>
        {
            float m = MathF.Abs(x - 15.5f) * 1.15f + MathF.Abs(y - 15.5f) * 0.9f;
            if (m <= 10.5f) return m <= 5f ? new Color(252, 224, 134) : new Color(216, 152, 46);
            return Color.Transparent;
        });

        icons["lock"] = PaintGlyph(device, (x, y) =>
        {
            if (x is >= 8 and <= 23 && y is >= 14 and <= 26) return new Color(186, 108, 92);
            float dx = x - 15.5f, dy = y - 14f;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (y <= 14 && d is >= 4.2f and <= 6.8f) return new Color(186, 108, 92);
            return Color.Transparent;
        });

        icons["stone"] = PaintGlyph(device, (x, y) =>
            (MathF.Abs(x - 15.5f) + MathF.Abs(y - 16f) <= 10f) ? new Color(186, 146, 98) : Color.Transparent);

        icons["seasons"] = PaintGlyph(device, (x, y) =>
            ((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f) <= 88f && (x + y) % 5 != 0)
                ? new Color(84, 174, 212) : Color.Transparent);

        icons["flora"] = PaintGlyph(device, (x, y) =>
            (MathF.Abs(x - 15.5f) * 1.3f + MathF.Abs(y - 15.5f) * 0.85f <= 10f)
                ? new Color(102, 188, 104) : Color.Transparent);

        icons["dead"] = PaintGlyph(device, (x, y) =>
            ((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f) <= 78f &&
             !((MathF.Abs(x - 12f) < 2.2f || MathF.Abs(x - 19f) < 2.2f) && MathF.Abs(y - 14f) < 2.2f))
                ? new Color(182, 188, 198) : Color.Transparent);

        icons["animals"] = PaintGlyph(device, (x, y) =>
        {
            for (int c = -1; c <= 1; c++)
            {
                float d = MathF.Abs((x - (15.5f + c * 5.2f)) - (y - 15.5f) * 0.35f);
                if (d <= 1.5f && y is >= 7 and <= 24) return new Color(224, 168, 72);
            }
            return Color.Transparent;
        });

        // Esquiva / carreira: sweeping double wind-dash chevrons + speed streaks pointing forward.
        icons["movement"] = PaintGlyph(device, (x, y) =>
        {
            float dy = MathF.Abs(y - 15.5f);
            // Leading chevron arrow pointing right.
            float lead = MathF.Abs((x - 23.5f) + dy * 0.95f);
            if (lead <= 2.1f && dy <= 8.5f && x >= 13)
                return new Color(246, 218, 128);
            // Secondary ghost chevron trailing behind.
            float trail = MathF.Abs((x - 16.0f) + dy * 0.95f);
            if (trail <= 1.7f && dy <= 7.0f && x >= 7)
                return new Color(188, 224, 166);
            // Horizontal speed streaks on the left.
            if (x is >= 4 and <= 12 && (y is 11 or 12 or 15 or 16 or 19 or 20))
                return new Color(142, 194, 138);
            return Color.Transparent;
        });

        icons["walk"] = PaintGlyph(device, (x, y) =>
        {
            float dx1 = (x - 11f) / 4.5f, dy1 = (y - 11f) / 7f;
            float dx2 = (x - 21f) / 4.5f, dy2 = (y - 21f) / 7f;
            if (dx1 * dx1 + dy1 * dy1 <= 1f || dx2 * dx2 + dy2 * dy2 <= 1f)
                return new Color(194, 211, 200);
            return Color.Transparent;
        });

        icons["sprint"] = PaintGlyph(device, (x, y) =>
        {
            if (x is >= 4 and <= 13 && (y is 9 or 10 or 11 or 20 or 21 or 22))
                return new Color(154, 200, 166);
            if (x is >= 9 and <= 16 && (y is 14 or 15 or 16))
                return new Color(196, 216, 188);
            float shoe = MathF.Abs((y - 16f) + ((x - 18f) * 0.42f));
            if (x is >= 15 and <= 27 && shoe <= 4f)
                return new Color(246, 218, 128);
            if (x is >= 22 and <= 27 && y is >= 10 and <= 13)
                return new Color(224, 190, 108);
            return Color.Transparent;
        });

        icons["dodge"] = PaintGlyph(device, (x, y) =>
        {
            float arc = MathF.Abs((y - 18f) + (x - 15f) * 0.30f);
            if (x is >= 6 and <= 20 && arc <= 2.2f)
                return new Color(190, 218, 174);
            if (x is >= 14 and <= 27 && y is >= 9 and <= 23)
            {
                float dy = MathF.Abs(y - 16f);
                if (MathF.Abs((x - 26f) + dy) <= 2f)
                    return new Color(246, 218, 128);
            }
            if (x is >= 4 and <= 10 && y is 23 or 24)
                return new Color(142, 160, 138);
            return Color.Transparent;
        });

        // Salto (Diablo-style parabolic leap arc): rising-and-landing curve with arrowhead and impact dot.
        icons["jump"] = PaintGlyph(device, (x, y) =>
        {
            // Parabolic arc from (6, 23) peaking at (16, 8) to (25, 22).
            float t = (x - 6f) / 19f;
            if (t is >= 0f and <= 1f)
            {
                float arcY = 23f - 15f * 4f * t * (1f - t);
                if (MathF.Abs(y - arcY) <= 2.1f)
                    return Color.Lerp(new Color(146, 216, 152), new Color(252, 222, 124), t);
            }
            // Arrowhead at the landing end pointing down-right.
            if (x is >= 20 and <= 26 && y is >= 17 and <= 24)
            {
                float d1 = MathF.Abs((x - 25f) + (y - 22f) * 0.4f);
                float d2 = MathF.Abs((y - 22f) - (x - 21f) * 0.35f);
                if (d1 <= 1.8f || d2 <= 1.8f)
                    return new Color(252, 222, 124);
            }
            // Subtle ground landing line underneath.
            if (y is 25 or 26 && x is >= 6 and <= 26)
                return new Color(156, 140, 102);
            return Color.Transparent;
        });

        icons["season_cheia"] = PaintGlyph(device, (x, y) =>
        {
            if (x is < 4 or > 27) return Color.Transparent;
            float wave1 = 9.5f + MathF.Sin((x - 4) * 0.48f) * 2.2f;
            float wave2 = 16.5f + MathF.Sin((x - 2) * 0.48f) * 2.2f;
            float wave3 = 23.0f + MathF.Sin(x * 0.48f) * 2.0f;
            if (MathF.Abs(y - wave1) <= 1.5f) return new Color(156, 232, 250);
            if (MathF.Abs(y - wave2) <= 1.6f) return new Color(92, 198, 234);
            if (MathF.Abs(y - wave3) <= 1.6f) return new Color(64, 154, 198);
            return Color.Transparent;
        });

        icons["season_vazante"] = PaintGlyph(device, (x, y) =>
        {
            if (x is < 4 or > 27) return Color.Transparent;
            float wave1 = 9.5f + MathF.Sin((x - 4) * 0.45f) * 1.6f;
            float wave2 = 15.0f + MathF.Sin((x - 1) * 0.45f) * 1.5f;
            if (MathF.Abs(y - wave1) <= 1.4f) return new Color(112, 194, 218);
            if (MathF.Abs(y - wave2) <= 1.3f) return new Color(86, 162, 188);
            // Exposed silt bank at the bottom.
            if (y >= 20 && y <= 25 && (x + y) % 7 != 0)
                return y <= 21 ? new Color(204, 166, 102) : new Color(158, 120, 68);
            return Color.Transparent;
        });

        icons["season_estio"] = PaintGlyph(device, (x, y) =>
        {
            float dx = x - 15.5f, dy = y - 15.5f;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d <= 5.8f) return d <= 3.4f ? new Color(254, 232, 138) : new Color(242, 184, 72);
            if (d is >= 8.2f and <= 12.2f)
            {
                float angle = MathF.Atan2(dy, dx);
                float spoke = MathF.Abs(MathF.Sin(angle * 4f));
                if (spoke <= 0.24f)
                    return new Color(232, 160, 58);
            }
            return Color.Transparent;
        });

        icons["season_tormenta"] = PaintGlyph(device, (x, y) =>
        {
            // Storm cloud at the top.
            bool inCloud =
                ((x - 12f) * (x - 12f) + (y - 11.5f) * (y - 11.5f) <= 24f) ||
                ((x - 18f) * (x - 18f) + (y - 10.5f) * (y - 10.5f) <= 28f) ||
                ((x - 22.5f) * (x - 22.5f) + (y - 12.5f) * (y - 12.5f) <= 18f) ||
                (x is >= 8 and <= 24 && y is >= 11 and <= 15);
            if (inCloud)
                return y <= 11 ? new Color(168, 186, 206) : new Color(112, 128, 148);
            // Forked lightning bolt below the cloud.
            if (y is >= 16 and <= 21 && MathF.Abs((x - 17f) + (y - 16f) * 0.65f) <= 1.4f)
                return new Color(254, 226, 98);
            if (y is >= 21 and <= 27 && MathF.Abs((x - 18.5f) + (y - 21f) * 0.75f) <= 1.3f)
                return new Color(254, 226, 98);
            return Color.Transparent;
        });

        icons["default"] = PaintGlyph(device, (x, y) =>
            (MathF.Abs(x - 15.5f) + MathF.Abs(y - 15.5f) <= 8f) ? AmazoniaUiTheme.AmberFillet : Color.Transparent);
    }

    private static Texture2D PaintGlyph(GraphicsDevice device, Func<int, int, Color> painter)
    {
        const int size = 32;
        var tex = new Texture2D(device, size, size);
        var data = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
                data[y * size + x] = painter(x, y);
        }
        tex.SetData(data);
        return tex;
    }

    private static uint Hash(int x, int y)
    {
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }
}
