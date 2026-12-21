using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

public enum UiPanelSurface
{
    Wood,
    Bark,
    Leather,
    Paper,
    Parchment,
}

/// <summary>Frame art for <see cref="AmazoniaUiTheme.DrawCarvedPanel"/>.</summary>
public enum UiPanelFrame
{
    Default,
    Dialogue,
}

/// <summary>
/// Dark Amazonian UI theme kit ("Casca, Itaúba, Couro & Pergaminho"):
/// automatically loads real surface textures from Content/UI/Textures/ with seamless procedural fallbacks,
/// carved itaúba borders with jenipapo corner clasps, Diablo-style circular liquid orbs, and expedition parchment sheets.
/// </summary>
public sealed partial class AmazoniaUiTheme : IDisposable
{
    public static readonly Color PanelDeep = new(10, 14, 12, 245);
    public static readonly Color BarkBorderDark = new(42, 30, 20, 255);
    public static readonly Color AmberFillet = new(194, 152, 78, 255);
    public static readonly Color AmberBright = new(244, 212, 128, 255);
    public static readonly Color MossMuted = new(138, 166, 140, 255);
    public static readonly Color TextPrimary = new(232, 236, 224, 255);
    public static readonly Color TextSubtle = new(168, 186, 168, 255);
    public static readonly Color BloodDeep = new(126, 18, 26, 255);
    public static readonly Color BloodBright = new(204, 48, 54, 255);
    public static readonly Color SapDeep = new(20, 88, 114, 255);
    public static readonly Color SapBright = new(66, 178, 204, 255);

    // Rich dark sepia ink colors for high contrast on warm aged parchment sheets
    public static readonly Color ParchmentInk = new(34, 23, 14, 255);
    public static readonly Color ParchmentHeading = new(98, 42, 14, 255);
    public static readonly Color ParchmentSubtle = new(82, 60, 40, 255);
    public static readonly Color ParchmentDone = new(42, 92, 46, 255);

    /// <summary>Fixed palette per Escalao (I..V) used across Bornal, Cabana de Troca and enemy world bars.</summary>
    public static Color GetTierColor(int tier) => Math.Clamp(tier, 1, 5) switch
    {
        1 => new Color(176, 172, 156, 255),
        2 => new Color(118, 198, 132, 255),
        3 => new Color(98, 206, 184, 255),
        4 => new Color(236, 156, 78, 255),
        _ => new Color(246, 204, 92, 255),
    };

    private readonly Texture2D _pixel;
    private readonly List<Texture2D> _ownedTextures = [];
    private readonly Texture2D _woodTex;
    private readonly Texture2D _barkTex;
    private readonly Texture2D _leatherTex;
    private readonly Texture2D _paperTex;
    private readonly Texture2D _parchmentTex;
    private readonly Texture2D _orbMaskTex;
    private readonly Texture2D _orbGlassTex;
    private readonly Texture2D _orbBezelTex;
    private readonly Texture2D _glowTex;
    private readonly Texture2D _vignetteTex;
    private readonly Texture2D _mapRimTex;
    private readonly Texture2D _facingArrowTex;
    private readonly Texture2D _roundBadgeTex;
    private readonly Texture2D _experienceFillTexture;
    private readonly bool _hasExternalWood;
    private readonly bool _hasExternalBark;
    private readonly bool _hasExternalLeather;
    private readonly bool _hasExternalPaper;
    private readonly bool _hasExternalParchment;
    private readonly Dictionary<string, Texture2D> _icons = new(StringComparer.OrdinalIgnoreCase);

    // Generated UI art (D18), resolved through the asset catalog (I-19). Each icon sheet is addressed by its
    // catalog id (= items/skills.icon_asset_id, elements.emblem_asset_id) and its cells by database row id
    // (items.id, skills.id, elements.id), plus "amber" and "<item_id>_broken".
    private static readonly string[] IconAtlasAssetIds =
    [
        "ico_consumables_economy",
        "ico_tools",
        "ico_equipment",
        "ico_quest_clues",
        "ico_element_emblems",
        "ico_skill_tree",
    ];
    private const string SurfaceTexturesAssetId = "ui_surface_textures"; // folder of the wood, bark, leather, paper and parchment surfaces
    private const string HudAtlasAssetId = "ui_hud_frames";
    private const string SculptedHudAssetId = "ui_hud_sculpted";

    private readonly Dictionary<string, UiAtlas> _iconAtlases = new(StringComparer.Ordinal);
    private readonly UiAtlas? _hudAtlas;
    private readonly UiAtlas? _sculptedHudAtlas;

    public Texture2D Pixel => _pixel;
    public Texture2D Glow => _glowTex;
    public Texture2D Vignette => _vignetteTex;

    /// <summary>
    /// Looks up a piece of the decomposed sculpted bottom bar (orb frames and skill slots).
    /// </summary>
    public bool TryGetHudPiece(string id, out UiAtlasRegion region)
    {
        if (_sculptedHudAtlas is not null && _sculptedHudAtlas.TryGet(id, out region))
            return true;

        region = default;
        return false;
    }

    /// <summary>Looks up a piece from the Amazonian HUD atlas, such as the world quest marker.</summary>
    public bool TryGetHudArtPiece(string id, out UiAtlasRegion region)
    {
        if (_hudAtlas is not null && _hudAtlas.TryGet(id, out region))
            return true;

        region = default;
        return false;
    }

    /// <summary>Thin dark contour for the minimap's edge; see <see cref="UiProceduralFactory.CreateMapRimTexture"/>.</summary>
    public Texture2D MapRim => _mapRimTex;

    /// <summary>Chevron pointing up the texture, for showing which way an actor faces on the map.</summary>
    public Texture2D FacingArrow => _facingArrowTex;

    /// <summary>
    /// A circular utility badge hugging an orb: an icon or a short value, the key that triggers it
    /// underneath, and a cooldown that fills from the bottom. Round because these sit against the
    /// orbs, and a rectangle beside a circle reads as a sticker that missed its slot.
    /// </summary>
    private Texture2D? TryLoadUiTexture(GraphicsDevice device, AssetCatalog? assets, string fileName, ILog? log, out bool loaded)
    {
        loaded = false;
        if (assets is null || !assets.Entries.ContainsKey(SurfaceTexturesAssetId))
            return null;

        string path = assets.ResolveInFolder(SurfaceTexturesAssetId, fileName);
        if (!File.Exists(path))
            return null;

        try
        {
            var tex = Track(TextureLoader.LoadPremultiplied(device, path));
            loaded = true;
            log?.Info("UI", $"Loaded UI surface texture: {fileName} ({tex.Width}x{tex.Height})");
            return tex;
        }
        catch (Exception ex)
        {
            log?.Warn("UI", $"Failed to load UI texture '{path}', using procedural fallback: {ex.Message}");
            return null;
        }
    }

    private Texture2D Track(Texture2D texture)
    {
        _ownedTextures.Add(texture);
        return texture;
    }

    private static void DrawPart(SpriteBatch sb, Texture2D tex, Rectangle src, Rectangle dst, Color tint)
    {
        if (src.Width > 0 && src.Height > 0 && dst.Width > 0 && dst.Height > 0)
            sb.Draw(tex, dst, src, tint);
    }

    /// <summary>Repeats <paramref name="src"/> along one axis of <paramref name="dst"/> at scale k; the last tile is cropped.</summary>
    private static void DrawTiledStrip(SpriteBatch sb, Texture2D tex, Rectangle src, Rectangle dst, bool horizontal, float k, Color tint)
    {
        if (src.Width <= 0 || src.Height <= 0 || dst.Width <= 0 || dst.Height <= 0)
            return;

        if (horizontal)
        {
            int tile = Math.Max(1, (int)MathF.Round(src.Width * k));
            for (int x = 0; x < dst.Width; x += tile)
            {
                int w = Math.Min(tile, dst.Width - x);
                int sw = Math.Clamp((int)MathF.Round(w / k), 1, src.Width);
                sb.Draw(tex, new Rectangle(dst.X + x, dst.Y, w, dst.Height), new Rectangle(src.X, src.Y, sw, src.Height), tint);
            }
        }
        else
        {
            int tile = Math.Max(1, (int)MathF.Round(src.Height * k));
            for (int y = 0; y < dst.Height; y += tile)
            {
                int h = Math.Min(tile, dst.Height - y);
                int sh = Math.Clamp((int)MathF.Round(h / k), 1, src.Height);
                sb.Draw(tex, new Rectangle(dst.X, dst.Y + y, dst.Width, h), new Rectangle(src.X, src.Y, src.Width, sh), tint);
            }
        }
    }

    private static UiAtlas? TryLoadAtlas(GraphicsDevice device, AssetCatalog assets, string assetId, ILog? log)
    {
        if (!assets.Entries.ContainsKey(assetId))
        {
            log?.Warn("UI", $"UI asset '{assetId}' is not in GDD_ASSETS.json; using procedural art.");
            return null;
        }

        string path = assets.ResolvePath(assetId);
        if (!File.Exists(path) || !File.Exists(Path.ChangeExtension(path, ".json")))
        {
            log?.Warn("UI", $"UI atlas for '{assetId}' not found at '{path}'; using procedural art.");
            return null;
        }

        try
        {
            var atlas = UiAtlas.Load(device, path, mipmaps: true);
            log?.Info("UI", $"Loaded UI atlas '{assetId}' ({atlas.Regions.Count} regions, {atlas.Texture.Width}x{atlas.Texture.Height}).");
            return atlas;
        }
        catch (Exception ex)
        {
            log?.Warn("UI", $"Failed to load UI atlas '{assetId}', using procedural art: {ex.Message}");
            return null;
        }
    }
}
