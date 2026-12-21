using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Assets;

/// <summary>
/// Runtime PNG loader with premultiplied alpha conversion and alpha-preserving mipmap generation.
/// Premultiplication runs on the decoded bytes before the single upload (MonoGame's color processor), and the
/// <see cref="AssetScope"/> overloads cache by path so a shared file is only loaded once per scope (R6-16).
/// </summary>
public static class TextureLoader
{
    public static Texture2D LoadPremultiplied(GraphicsDevice device, string path)
    {
        using var stream = File.OpenRead(path);
        return Texture2D.FromStream(device, stream, DefaultColorProcessors.PremultiplyAlpha);
    }

    /// <summary>Cached in <paramref name="scope"/>, which owns and disposes the texture.</summary>
    public static Texture2D LoadPremultiplied(GraphicsDevice device, string path, AssetScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.GetOrCreate(CacheKey("premultiplied", path), () => LoadPremultiplied(device, path));
    }

    /// <summary>
    /// Premultiplied PNG with a box-filtered mip chain, for art drawn smaller than its source (icons, emblems, sprite
    /// sheets) so minification does not alias. <paramref name="preserveCutout"/> keeps the alpha coverage of the smaller
    /// levels for art that is alpha-tested (sprite sheets), so thin features do not erode away at a distance.
    /// </summary>
    public static Texture2D LoadPremultipliedWithMipmaps(GraphicsDevice device, string path, bool preserveCutout = false)
    {
        Texture2D raw;
        using (var stream = File.OpenRead(path))
            raw = Texture2D.FromStream(device, stream, DefaultColorProcessors.PremultiplyAlpha);
        try
        {
            var data = new Color[raw.Width * raw.Height];
            raw.GetData(data);
            return CreateMipmappedTexture(device, raw.Width, raw.Height, data, preserveCutout, premultiplied: true);
        }
        finally
        {
            raw.Dispose();
        }
    }

    public static Texture2D LoadWithMipmaps(GraphicsDevice device, string path, bool generateMipmaps = true, bool preserveCutout = false)
    {
        Texture2D raw;
        using (var stream = File.OpenRead(path))
            raw = Texture2D.FromStream(device, stream);
        if (!generateMipmaps || (raw.Width <= 1 && raw.Height <= 1))
            return raw;

        try
        {
            var data = new Color[raw.Width * raw.Height];
            raw.GetData(data);
            return CreateMipmappedTexture(device, raw.Width, raw.Height, data, preserveCutout);
        }
        finally
        {
            raw.Dispose();
        }
    }

    /// <summary>Cached in <paramref name="scope"/>, which owns and disposes the texture.</summary>
    public static Texture2D LoadWithMipmaps(GraphicsDevice device, string path, AssetScope scope, bool generateMipmaps = true, bool preserveCutout = false)
    {
        ArgumentNullException.ThrowIfNull(scope);
        string mode = !generateMipmaps ? "straight" : preserveCutout ? "mip-cutout" : "mip";
        return scope.GetOrCreate(CacheKey(mode, path), () => LoadWithMipmaps(device, path, generateMipmaps, preserveCutout));
    }

    private static string CacheKey(string mode, string path) => $"texture:{mode}:{Path.GetFullPath(path)}";

    /// <param name="premultiplied">The data is premultiplied: a cutout-preserving alpha boost scales the colour with it,
    /// so the boosted texels keep their hue instead of darkening.</param>
    public static Texture2D CreateMipmappedTexture(GraphicsDevice device, int width, int height, Color[] baseData,
        bool preserveCutout = false, bool premultiplied = false)
    {
        var mipTex = new Texture2D(device, width, height, mipmap: true, SurfaceFormat.Color);
        try
        {
            FillMipChain(mipTex, width, height, baseData, preserveCutout, premultiplied);
            return mipTex;
        }
        catch
        {
            mipTex.Dispose();
            throw;
        }
    }

    private static void FillMipChain(Texture2D mipTex, int width, int height, Color[] baseData, bool preserveCutout, bool premultiplied)
    {
        mipTex.SetData(0, null, baseData, 0, baseData.Length);

        Color[] current = baseData;
        int curW = width;
        int curH = height;
        int level = 1;

        while (curW > 1 || curH > 1)
        {
            int nextW = Math.Max(1, curW / 2);
            int nextH = Math.Max(1, curH / 2);
            var next = new Color[nextW * nextH];

            for (int y = 0; y < nextH; y++)
            for (int x = 0; x < nextW; x++)
            {
                int sx0 = Math.Min(x * 2, curW - 1);
                int sx1 = Math.Min(x * 2 + 1, curW - 1);
                int sy0 = Math.Min(y * 2, curH - 1);
                int sy1 = Math.Min(y * 2 + 1, curH - 1);

                Color c00 = current[sy0 * curW + sx0];
                Color c10 = current[sy0 * curW + sx1];
                Color c01 = current[sy1 * curW + sx0];
                Color c11 = current[sy1 * curW + sx1];

                int r = (c00.R + c10.R + c01.R + c11.R + 2) / 4;
                int g = (c00.G + c10.G + c01.G + c11.G + 2) / 4;
                int b = (c00.B + c10.B + c01.B + c11.B + 2) / 4;
                int a = (c00.A + c10.A + c01.A + c11.A + 2) / 4;

                if (preserveCutout)
                {
                    int maxA = Math.Max(Math.Max(c00.A, c10.A), Math.Max(c01.A, c11.A));
                    if (maxA > 100)
                    {
                        int boosted = Math.Max(a, (int)(maxA * 0.90f));
                        if (premultiplied && a > 0 && boosted > a)
                        {
                            float k = boosted / (float)a;
                            r = Math.Min(boosted, (int)(r * k + 0.5f));
                            g = Math.Min(boosted, (int)(g * k + 0.5f));
                            b = Math.Min(boosted, (int)(b * k + 0.5f));
                        }
                        a = boosted;
                    }
                }

                next[y * nextW + x] = new Color(r, g, b, a);
            }

            mipTex.SetData(level, null, next, 0, next.Length);
            current = next;
            curW = nextW;
            curH = nextH;
            level++;
        }
    }
}
