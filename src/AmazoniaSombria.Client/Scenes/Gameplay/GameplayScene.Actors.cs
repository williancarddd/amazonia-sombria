using AmazoniaSombria.Client.UI.Presenters;
using System.Text.Json;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.PostFx;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Rendering.Water;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.Time;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Settings;
using AmazoniaSombria.Infrastructure.Terrain;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class GameplayScene
{
    private void InitializePlayerView()
    {
        if (_assets is null)
            return;

        string variant = ResolveBodyVariant();
        var body = GetProtagonistBodyPair(variant);
        if (body.Base is null)
            return;

        _playerView = _scope!.Track(new ActorView(_rpg?.PlayerActor.Id ?? ActorId.Invalid, body.Base, _events, body.Action));
        // Bound to no actor, so combat events never pose it; it only mirrors the player's body and equipment.
        _bagPreviewView = _scope.Track(new ActorView(ActorId.Invalid, body.Base, _events, body.Action));
        _totemPreviewView = _scope.Track(new ActorView(ActorId.Invalid, body.Base, _events, body.Action));
        _appliedBodyVariant = variant;
        SyncPlayerAppearance(forceLayers: true);
    }

    /// <summary>
    /// Synchronizes protagonist body paint (classes.palette_variant or neutral) and equipped item layers
    /// (outfit, talisman, weapon) lazily with scene-scoped caching; no-op when unchanged (ADR 0001 §6.4, NFR-3).
    /// </summary>
    private void SyncPlayerAppearance(bool forceLayers = false)
    {
        if (_playerView is null || _assets is null)
            return;

        string variant = ResolveBodyVariant();
        if (!string.Equals(variant, _appliedBodyVariant, StringComparison.Ordinal))
        {
            var body = GetProtagonistBodyPair(variant);
            if (body.Base is not null)
            {
                _playerView.SetBody(body.Base, body.Action);
                _bagPreviewView?.SetBody(body.Base, body.Action);
                ReleaseUnusedSheets(_protagonistBodyCache, [variant, _totemAppliedBodyVariant]);   // keep active totem preview body too
            }
            _appliedBodyVariant = variant;
        }

        string? outfitId = _rpg?.Equipment.Get(EquipmentSlot.Outfit)?.ItemId;
        string? talismanId = _rpg?.Equipment.Get(EquipmentSlot.Talisman)?.ItemId;
        string? weaponId = _rpg?.Equipment.Get(EquipmentSlot.Weapon)?.ItemId;

        if (!forceLayers
            && string.Equals(outfitId, _appliedOutfitId, StringComparison.Ordinal)
            && string.Equals(talismanId, _appliedTalismanId, StringComparison.Ordinal)
            && string.Equals(weaponId, _appliedWeaponId, StringComparison.Ordinal))
        {
            return;
        }

        var outfit = GetProtagonistItemPair(outfitId);
        var talisman = GetProtagonistItemPair(talismanId);
        var weapon = GetProtagonistItemPair(weaponId);
        _playerView.SetLayers(outfit, talisman, weapon);
        _bagPreviewView?.SetLayers(outfit, talisman, weapon);
        _appliedOutfitId = outfitId;
        _appliedTalismanId = talismanId;
        _appliedWeaponId = weaponId;
        ReleaseUnusedSheets(_protagonistItemCache,
            [outfitId, talismanId, weaponId, _totemAppliedOutfitId, _totemAppliedTalismanId, _totemAppliedWeaponId]);
    }

    /// <summary>
    /// Frees cached layer sheets that are no longer drawn, so only the current body and the equipped items stay in
    /// VRAM (≈30 MB per base+action pair, NFR-12). Runs only when the path or the equipment changes, never per frame.
    /// </summary>
    private void ReleaseUnusedSheets(Dictionary<string, SpriteSheetPair> cache, string?[] keep)
    {
        List<string>? drop = null;
        foreach (string key in cache.Keys)
        {
            if (Array.IndexOf(keep, key) < 0)
                (drop ??= []).Add(key);
        }
        if (drop is null)
            return;

        foreach (string key in drop)
        {
            var pair = cache[key];
            cache.Remove(key);
            // A missing variant falls back to the neutral pair, so a sheet can be shared by two cache entries.
            ReleaseIfUnreferenced(cache, pair.Base);
            ReleaseIfUnreferenced(cache, pair.Action);
        }
    }

    private void ReleaseIfUnreferenced(Dictionary<string, SpriteSheetPair> cache, SpriteSheet? sheet)
    {
        if (sheet is null)
            return;
        foreach (var other in cache.Values)
        {
            if (ReferenceEquals(other.Base, sheet) || ReferenceEquals(other.Action, sheet))
                return;
        }
        _scope?.Release(sheet);
    }

    private string ResolveBodyVariant()
    {
        if (_rpg is not null
            && !string.IsNullOrEmpty(_rpg.Progression.ClassId)
            && _rpg.Data.Classes.TryGetValue(_rpg.Progression.ClassId, out var cls)
            && !string.IsNullOrWhiteSpace(cls.PaletteVariant))
        {
            return cls.PaletteVariant;
        }

        return DefaultBodyVariant;
    }

    private SpriteSheetPair GetProtagonistBodyPair(string variant)
    {
        if (_protagonistBodyCache.TryGetValue(variant, out var cached))
            return cached;

        var baseSheet = TryLoadOptionalSheet(() => _assets!.ResolveProtagonistBody(ProtagonistAssetId, variant, action: false));
        var actionSheet = TryLoadOptionalSheet(() => _assets!.ResolveProtagonistBody(ProtagonistAssetId, variant, action: true));
        var pair = new SpriteSheetPair(baseSheet, actionSheet);

        if (pair.Base is null && !string.Equals(variant, DefaultBodyVariant, StringComparison.Ordinal))
        {
            _log.Warn("Sprites", $"Protagonist body variant '{variant}' unavailable yet; falling back to '{DefaultBodyVariant}'.");
            pair = GetProtagonistBodyPair(DefaultBodyVariant);
        }

        _protagonistBodyCache[variant] = pair;
        return pair;
    }

    private SpriteSheetPair GetProtagonistItemPair(string? itemId)
    {
        if (string.IsNullOrEmpty(itemId))
            return default;

        if (_protagonistItemCache.TryGetValue(itemId, out var cached))
            return cached;

        var baseSheet = TryLoadOptionalSheet(() => _assets!.ResolveProtagonistItem(ProtagonistAssetId, itemId, action: false));
        var actionSheet = TryLoadOptionalSheet(() => _assets!.ResolveProtagonistItem(ProtagonistAssetId, itemId, action: true));
        var pair = new SpriteSheetPair(baseSheet, actionSheet);
        _protagonistItemCache[itemId] = pair;
        return pair;
    }

    private SpriteSheet? TryLoadOptionalSheet(Func<string> resolvePath)
    {
        try
        {
            string path = resolvePath();
            if (!File.Exists(path) || !File.Exists(Path.ChangeExtension(path, ".json")))
                return null;

            var sheet = _scope!.Track(SpriteSheetLoader.Load(_device, path));
            _log.Info("Sprites", $"Loaded spritesheet {Path.GetFileName(path)} ({sheet.Clips.Count} clips, {sheet.Directions} directions).");
            return sheet;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or System.Text.Json.JsonException or KeyNotFoundException)
        {
            _log.Warn("Sprites", $"Optional spritesheet unavailable: {ex.Message}");
            return null;
        }
    }

    private const int HandCursorCell = 64;
    private const int InteractCursorColumn = 4; // cursors_64.json: the "interact" hand

    /// <summary>The hand of the cursor set, reused over a body that holds loot.</summary>
    private (Texture2D Texture, Rectangle Source)? LoadLootHand()
    {
        if (_assets is null)
            return null;
        try
        {
            var texture = _scope!.Track(TextureLoader.LoadPremultipliedWithMipmaps(_device,
                _assets.ResolveInFolder("ui_cursors", "cursors_64.png"), preserveCutout: false));
            return (texture, new Rectangle(InteractCursorColumn * HandCursorCell, 0, HandCursorCell, HandCursorCell));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or KeyNotFoundException)
        {
            _log.Warn("Sprites", $"Loot hand unavailable: {ex.Message}");
            return null;
        }
    }

    // The countdown is drawn every frame: its text is rebuilt only when the shown second changes.
    private readonly Dictionary<int, string> _respawnLabels = new();

    private string BossRespawnLabel(float seconds)
    {
        int whole = (int)MathF.Ceiling(seconds);
        if (!_respawnLabels.TryGetValue(whole, out var label))
        {
            label = string.Format(System.Globalization.CultureInfo.InvariantCulture, _text.Get("ui.world.boss_respawn"),
                UiNumberFormat.Clock(whole));
            _respawnLabels[whole] = label;
        }
        return label;
    }

    /// <summary>
    /// Builds a spritesheet view for every interactable backed by a named NPC (the NPC itself, or a shop's
    /// keeper through shops.npc_id), resolved through npcs.sprite_asset_id. Missing art keeps the placeholder.
    /// </summary>
    private void CreateNpcViews()
    {
        _npcViews.Clear();
        _escortView = null;
        if (_rpg is null || _assets is null)
            return;

        if (TryLoadSheet(() => _assets.ResolveSpriteSheet("char_village_npcs", "thorn_collector")) is { } escortSheet)
            _escortView = new NpcView("thorn_collector", escortSheet);

        foreach (var item in _rpg.Interactables)
        {
            if (ResolveInteractableNpc(item) is not { SpriteAssetId: { } spriteAssetId } npc)
                continue;

            if (TryLoadSheet(() => _assets.ResolveSpriteSheet(spriteAssetId, npc.Id)) is { } sheet)
                _npcViews[item.Id] = new NpcView(npc.Id, sheet);
        }
    }

    /// <summary>The Samaúma of the Clareira (nat_kapok_tree): stood in by the large twisted tree until its model exists.</summary>
    private const string LandmarkTreeAssetId = "nat_kapok_tree";

    // Interactable kind -> catalogued 3D structure (§8.22) and its collision footprint in meters.
    private static readonly Dictionary<string, (string AssetId, float BlockerRadius, float BlockerHeight)> StructureByKind =
        new(StringComparer.Ordinal)
        {
            ["campfire"] = ("str_stone_campfire", 1.2f, 0.5f), // ~2.4 m stone ring (D41)
        };

    /// <summary>Catalog asset → its .obj when the model file exists (3D scenery, §8.22); null for sprites or pending art.</summary>
    private string? ResolveExistingModel(string assetId)
    {
        if (_assets is null)
            return null;
        try
        {
            string path = _assets.ResolvePath(assetId);
            return path.EndsWith(".obj", StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// The catalog asset's model and its variants: the catalog path names *_01, and *_02, *_03... beside it are
    /// variants of the same asset (catalog rule, GDD_ASSETS.json format).
    /// </summary>
    private List<string> ResolveModelVariants(string assetId)
    {
        if (ResolveExistingModel(assetId) is not { } first)
            return [];
        var variants = new List<string> { first };
        string stem = Path.GetFileNameWithoutExtension(first);
        if (stem.EndsWith("_01", StringComparison.Ordinal))
        {
            string dir = Path.GetDirectoryName(first) ?? ".";
            for (int n = 2; n <= 9; n++)
            {
                string candidate = Path.Combine(dir, $"{stem[..^3]}_{n:00}.obj");
                if (!File.Exists(candidate))
                    break;
                variants.Add(candidate);
            }
        }
        return variants;
    }

    /// <summary>FNV-1a, stable across runs (picks a prop's model variant from its name).</summary>
    private static int StableHash(string text)
    {
        uint hash = 2166136261;
        foreach (char ch in text)
            hash = (hash ^ ch) * 16777619;
        return (int)(hash & 0x7fffffff);
    }
}
