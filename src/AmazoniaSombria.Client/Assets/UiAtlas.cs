using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Assets;

/// <summary>9-slice insets in source pixels.</summary>
public readonly record struct UiSlice(int Left, int Top, int Right, int Bottom);

/// <summary>A named region of a UI atlas, with optional 9-slice insets.</summary>
public readonly record struct UiAtlasRegion(Texture2D Texture, Rectangle Source, UiSlice? Slice);

/// <summary>
/// UI texture atlas (.png + .json) produced by tools/pack_ui_art.py. Two JSON layouts are accepted:
/// icon grids {"cell_width", "cell_height", "icons": [{"id", "col", "row"}]} and free-form piece atlases
/// {"pieces": [{"id", "x", "y", "w", "h", "slice"?: [left, top, right, bottom]}]}.
/// </summary>
public sealed class UiAtlas : IDisposable
{
    private readonly Dictionary<string, UiAtlasRegion> _regions;

    public Texture2D Texture { get; }
    public IReadOnlyDictionary<string, UiAtlasRegion> Regions => _regions;

    private UiAtlas(Texture2D texture, Dictionary<string, UiAtlasRegion> regions)
    {
        Texture = texture;
        _regions = regions;
    }

    public bool TryGet(string id, out UiAtlasRegion region) => _regions.TryGetValue(id, out region);

    public static UiAtlas Load(GraphicsDevice device, string pngPath, bool mipmaps)
    {
        string jsonPath = Path.ChangeExtension(pngPath, ".json");
        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        var root = doc.RootElement;

        var texture = mipmaps
            ? TextureLoader.LoadPremultipliedWithMipmaps(device, pngPath)
            : TextureLoader.LoadPremultiplied(device, pngPath);
        var regions = new Dictionary<string, UiAtlasRegion>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (root.TryGetProperty("icons", out var icons))
            {
                int cw = root.GetProperty("cell_width").GetInt32();
                int ch = root.GetProperty("cell_height").GetInt32();
                foreach (var icon in icons.EnumerateArray())
                {
                    var src = new Rectangle(icon.GetProperty("col").GetInt32() * cw, icon.GetProperty("row").GetInt32() * ch, cw, ch);
                    regions[icon.GetProperty("id").GetString()!] = new UiAtlasRegion(texture, Validate(src, texture, jsonPath), null);
                }
            }

            if (root.TryGetProperty("pieces", out var pieces))
            {
                foreach (var piece in pieces.EnumerateArray())
                {
                    var src = new Rectangle(
                        piece.GetProperty("x").GetInt32(), piece.GetProperty("y").GetInt32(),
                        piece.GetProperty("w").GetInt32(), piece.GetProperty("h").GetInt32());
                    UiSlice? slice = null;
                    if (piece.TryGetProperty("slice", out var s) && s.GetArrayLength() == 4)
                        slice = new UiSlice(s[0].GetInt32(), s[1].GetInt32(), s[2].GetInt32(), s[3].GetInt32());
                    regions[piece.GetProperty("id").GetString()!] = new UiAtlasRegion(texture, Validate(src, texture, jsonPath), slice);
                }
            }
        }
        catch
        {
            texture.Dispose();
            throw;
        }

        return new UiAtlas(texture, regions);
    }

    public void Dispose() => Texture.Dispose();

    private static Rectangle Validate(Rectangle src, Texture2D texture, string jsonPath)
    {
        if (src.Left < 0 || src.Top < 0 || src.Right > texture.Width || src.Bottom > texture.Height || src.Width <= 0 || src.Height <= 0)
            throw new InvalidDataException($"UI atlas region {src} is outside the {texture.Width}x{texture.Height} texture ({jsonPath}).");
        return src;
    }
}
