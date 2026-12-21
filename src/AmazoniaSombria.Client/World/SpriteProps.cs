using System.Text.Json;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Static spritesheet scenery of the map (D2, D28): <c>Prop</c>s whose catalog asset is a spritesheet (training posts,
/// seal stones, the Fear Trace scenes) and the <c>Pickup</c>s lying on the ground. 3D props stay with
/// <see cref="WorldBuilder"/>; this only draws what the HD-2D sheets cover.
/// </summary>
/// <remarks>
/// <para><b>Variant (§8.20.6):</b> the animation of the sheet to show. It is looked up in the sheet itself and then in
/// its <c>_decals</c> sibling (e.g. <c>fear_clue_decals_sheet.png</c>); a decal lies flat on the ground instead of
/// standing up. An empty variant picks one of the sheet's animations by the object's name hash, like the
/// <c>_01</c>/<c>_02</c> model variants.</para>
/// <para>Collision: a standing sprite prop with <c>collides</c> gets a small cylinder blocker at its foot.</para>
/// </remarks>
public sealed class SpriteProps : IDisposable
{
    private const string DecalSibling = "decals";

    private readonly GraphicsDevice _device;
    private readonly AssetCatalog _assets;
    private readonly ITerrainQuery _terrain;
    private readonly ILog? _log;
    private readonly Dictionary<string, SpriteSheet?> _sheets = new(StringComparer.Ordinal);
    private readonly List<Placed> _props = new();
    private readonly List<(PickupPlacement Pickup, Placed Sprite)> _pickups = new();

    private readonly record struct Placed(string Name, SpriteSheet Sheet, Rectangle Source, Vector3 Feet, float Width, float Height, bool Decal, float Yaw);

    public SpriteProps(GraphicsDevice device, AssetCatalog assets, ITerrainQuery terrain, WorldLayout layout,
        SpatialHashGrid spatial, IReadOnlyDictionary<string, string?> itemWorldSprites, ILog? log = null)
    {
        _device = device;
        _assets = assets;
        _terrain = terrain;
        _log = log;

        foreach (var prop in layout.Props)
        {
            if (Resolve(prop.AssetId, prop.Variant, prop.Name, prop.Position, prop.Scale, prop.YawRadians) is not { } placed)
                continue;
            _props.Add(placed);
            if (prop.Collides && !placed.Decal)
            {
                float radius = MathF.Max(0.2f, placed.Width * 0.3f);
                var half = new Vector3(radius, placed.Height * 0.5f, radius);
                var centre = placed.Feet + Vector3.Up * (placed.Height * 0.5f);
                spatial.AddStaticBlocker(new BoundingBox(centre - half, centre + half));
            }
        }

        foreach (var pickup in layout.Pickups)
        {
            string? sprite = itemWorldSprites.TryGetValue(pickup.ItemId, out var id) ? id : null;
            if (sprite is null)
            {
                _log?.Warn("World", $"Pickup '{pickup.Key}' item '{pickup.ItemId}' has no world_sprite_asset_id; not drawn.");
                continue;
            }
            if (Resolve(sprite, pickup.Variant, pickup.Key, pickup.Position, 1f, 0f) is { } placed)
                _pickups.Add((pickup, placed));
        }
    }

    /// <summary>True when the catalog asset is a spritesheet this class draws (so the 3D path must skip it).</summary>
    public bool IsSpriteAsset(string assetId) => SheetFor(assetId, null) is not null;

    /// <summary>Queues the ground decals (alpha pass); call before the batch flushes its alpha quads.</summary>
    public void QueueDecals(BillboardBatch batch, TopDownCamera cam, Func<PickupPlacement, bool> pickupVisible)
    {
        foreach (var p in _props)
        {
            if (p.Decal)
                batch.AddGroundDecal(p.Sheet.Texture, p.Feet + Vector3.Up * 0.03f, p.Width * 0.5f, p.Height * 0.5f, Color.White, cam, p.Yaw, src: p.Source);
        }
        foreach (var (pickup, p) in _pickups)
        {
            if (p.Decal && pickupVisible(pickup))
                batch.AddGroundDecal(p.Sheet.Texture, p.Feet + Vector3.Up * 0.03f, p.Width * 0.5f, p.Height * 0.5f, Color.White, cam, p.Yaw, src: p.Source);
        }
    }

    /// <summary>Queues the standing sprites (cutout pass), lit like the actors.</summary>
    public void QueueSprites(
        BillboardBatch batch,
        TopDownCamera cam,
        Color lightTint,
        Func<PickupPlacement, bool> pickupVisible,
        Func<string, string?>? propVariantOverride = null)
    {
        foreach (var p in _props)
        {
            if (p.Decal)
                continue;
            Rectangle src = p.Source;
            if (propVariantOverride?.Invoke(p.Name) is { } variant && p.Sheet.HasClip(variant))
                src = p.Sheet.GetSourceRectangle(p.Sheet.GetClip(variant), 0);
            batch.AddTiltedActorSprite(p.Sheet.Texture, src, p.Feet, p.Width, p.Height, lightTint, cam);
        }
        foreach (var (pickup, p) in _pickups)
        {
            if (!p.Decal && pickupVisible(pickup))
                batch.AddTiltedActorSprite(p.Sheet.Texture, p.Source, p.Feet, p.Width, p.Height, lightTint, cam);
        }
    }

    public void Dispose()
    {
        foreach (var sheet in _sheets.Values)
            sheet?.Dispose();
        _sheets.Clear();
    }

    private Placed? Resolve(string assetId, string? variant, string name, Vector2 position, float scale, float yaw)
    {
        if (SheetFor(assetId, null) is not { } sheet)
            return null;
        if (sheet.Clips.Count == 0)
        {
            _log?.Warn("World", $"'{name}': sheet of '{assetId}' has no animations; not drawn.");
            return null;
        }

        bool decal = false;
        SpriteAnimationClip? clip = null;
        if (!string.IsNullOrEmpty(variant))
        {
            if (sheet.HasClip(variant))
            {
                clip = sheet.GetClip(variant);
            }
            else if (SheetFor(assetId, DecalSibling) is { } decals && decals.HasClip(variant))
            {
                sheet = decals;
                clip = decals.GetClip(variant);
                decal = true;
            }
            else
            {
                _log?.Warn("World", $"'{name}': variant '{variant}' is not an animation of '{assetId}' (nor of its decals); using the first.");
            }
        }
        clip ??= sheet.Clips.Values.OrderBy(c => c.Name, StringComparer.Ordinal).ElementAt(
            (int)(StableHash(name) % (uint)sheet.Clips.Count));

        float height = sheet.WorldHeightMeters * MathF.Max(scale, 0.05f);
        float width = height * sheet.CellWidth / sheet.CellHeight;
        var feet = new Vector3(position.X, _terrain.GetHeight(position.X, position.Y), position.Y);
        return new Placed(name, sheet, sheet.GetSourceRectangle(clip, 0), feet, width, height, decal, yaw);
    }

    /// <summary>The asset's sheet (or its <c>_&lt;sibling&gt;</c> variant), loaded once; null when it is not a spritesheet.</summary>
    private SpriteSheet? SheetFor(string assetId, string? sibling)
    {
        string key = sibling is null ? assetId : $"{assetId}#{sibling}";
        if (_sheets.TryGetValue(key, out var cached))
            return cached;

        SpriteSheet? sheet = null;
        try
        {
            string path = sibling is null ? _assets.ResolvePath(assetId) : _assets.ResolveVariantPath(assetId, sibling);
            if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
                && File.Exists(Path.ChangeExtension(path, ".json")))
                sheet = SpriteSheetLoader.Load(_device, path);
        }
        catch (KeyNotFoundException)
        {
            // Not catalogued: not a sprite asset (I-15 reports it).
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or JsonException or InvalidOperationException or ArgumentException)
        {
            // A broken sheet must not take the scene down (R7-08): the prop is simply not drawn.
            _log?.Warn("World", $"Sprite sheet of '{assetId}' unavailable ({ex.Message}); not drawn.");
        }
        _sheets[key] = sheet;
        return sheet;
    }

    private static uint StableHash(string text)
    {
        uint hash = 2166136261;
        foreach (char ch in text)
            hash = (hash ^ ch) * 16777619;
        return hash;
    }
}
