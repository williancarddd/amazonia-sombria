using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Ui;

/// <summary>
/// Lazily loads dialogue portraits through npcs.portrait_asset_id (I-19): the variant named after the line's
/// dialogue_lines.portrait_mood when that file exists ("portrait_&lt;npc&gt;_&lt;mood&gt;.png"), otherwise the NPC's
/// default portrait. Results, including misses, are cached for the scene's lifetime.
/// </summary>
public sealed class PortraitCache : IDisposable
{
    private const string NeutralMood = "neutral";

    private readonly GraphicsDevice _device;
    private readonly AssetCatalog? _assets;
    private readonly ILog? _log;
    // Keyed by the (npc, mood) pair itself: the dialogue asks every frame, and a composed string key allocated each time (R7-15).
    private readonly Dictionary<(string NpcId, string? Variant), Texture2D?> _cache = new();

    public PortraitCache(GraphicsDevice device, AssetCatalog? assets, ILog? log)
    {
        _device = device;
        _assets = assets;
        _log = log;
    }

    public Texture2D? Get(NpcDefinition npc, string? portraitMood)
    {
        if (_assets is null || npc.PortraitAssetId is null)
            return null;

        if (portraitMood is not null && !string.Equals(portraitMood, NeutralMood, StringComparison.Ordinal)
            && Load(npc.PortraitAssetId, npc.Id, portraitMood) is { } variant)
            return variant;

        return Load(npc.PortraitAssetId, npc.Id, null);
    }

    private Texture2D? Load(string portraitAssetId, string npcId, string? variant)
    {
        var key = (npcId, variant);
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        Texture2D? texture = null;
        try
        {
            string path = _assets!.ResolvePortrait(portraitAssetId, npcId, variant);
            if (File.Exists(path))
                texture = TextureLoader.LoadPremultipliedWithMipmaps(_device, path);
            else if (variant is null)
                _log?.Warn("UI", $"Portrait for '{npcId}' not found at '{path}'.");
        }
        catch (Exception ex)
        {
            _log?.Warn("UI", $"Failed to load portrait '{npcId}' ({variant ?? NeutralMood}): {ex.Message}");
        }

        _cache[key] = texture;
        return texture;
    }

    public void Dispose()
    {
        foreach (var texture in _cache.Values)
            texture?.Dispose();
        _cache.Clear();
    }
}
