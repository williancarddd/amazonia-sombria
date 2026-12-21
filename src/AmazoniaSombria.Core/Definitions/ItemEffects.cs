using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Core.Definitions;

/// <summary>Quick-use extract slot an item is bound to (<c>items.effect_json.quick_slot</c>).</summary>
public enum QuickSlotKind
{
    Health,
    Sap,
}

/// <summary>
/// Typed view of the <c>items.effect_json</c> keys that gameplay and the screens read for tools, extracts and relics.
/// Weapon keys (<c>hit_weight</c>, <c>sfx</c>, projectile keys) belong to their own parsers and are not read here.
/// </summary>
public sealed record ItemEffect(
    float? InvisibilitySeconds,
    float? CooldownSeconds,
    float? LightRadiusMeters,
    bool DispelsMist,
    string? OpensZoneId,
    QuickSlotKind? QuickSlot,
    string? VfxProfile,
    string? WorldAction = null)
{
    public static readonly ItemEffect None = new(null, null, null, false, null, null, null, null);

    /// <summary>A tool with a cooldown is used actively (the UseTool key); the others work passively.</summary>
    public bool HasActiveUse => CooldownSeconds is > 0f;
}

/// <summary>
/// Every <c>items.effect_json</c> parsed once when the session loads (§8.5: never parsed in the game loop), plus the
/// two answers derived from it: which item each quick-use extract key consumes, and which tools have an active use.
/// An invalid row throws in <see cref="ContentValidationMode.Strict"/> (DEBUG, content tests) or is logged and read as
/// <see cref="ItemEffect.None"/> in <see cref="ContentValidationMode.Lenient"/> (Release), as skills do (V36).
/// </summary>
public sealed class ItemEffectCatalog
{
    private const string ToolItemType = "tool";

    private readonly Dictionary<string, ItemEffect> _effects = new(StringComparer.Ordinal);
    private readonly string?[] _quickSlotItems = new string?[Enum.GetValues<QuickSlotKind>().Length];
    private readonly List<string> _activeTools = new();
    private readonly List<string> _disabled = new();

    private ItemEffectCatalog()
    {
    }

    /// <summary>Strict in DEBUG builds, lenient in Release (V36).</summary>
    public static ContentValidationMode DefaultMode => SkillEffectCatalog.DefaultMode;

    /// <summary>Tools with an active use, by id (sorted, so the first owned one is stable).</summary>
    public IReadOnlyList<string> ActiveTools => _activeTools;

    /// <summary>Items rejected in lenient mode (always empty in strict mode, which throws instead).</summary>
    public IReadOnlyList<string> DisabledItemIds => _disabled;

    /// <exception cref="ContentValidationException">
    /// In strict mode: malformed JSON, a key of the wrong type or out of range, a seal key naming an unknown zone, two
    /// items bound to the same quick slot, or an active tool with no effect to apply.
    /// </exception>
    public static ItemEffectCatalog Build(GameDataSet data, ContentValidationMode mode, ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(data);

        var catalog = new ItemEffectCatalog();
        foreach (var item in data.Items.Values.OrderBy(i => i.Id, StringComparer.Ordinal))
        {
            ItemEffect effect;
            try
            {
                effect = Parse(item, data);
                catalog.Bind(item, effect);
            }
            catch (ContentValidationException ex) when (mode == ContentValidationMode.Lenient)
            {
                catalog._disabled.Add(item.Id);
                log?.Error("Items", $"Item '{item.Id}' effect was disabled: {ex.Message}");
                effect = ItemEffect.None;
            }
            catalog._effects[item.Id] = effect;
        }

        return catalog;
    }

    /// <summary>The typed effect of <paramref name="itemId"/>; <see cref="ItemEffect.None"/> for unknown ids.</summary>
    public ItemEffect Get(string itemId) => _effects.TryGetValue(itemId, out var effect) ? effect : ItemEffect.None;

    /// <summary>Item consumed by the quick-use key of <paramref name="slot"/>, or null when no item is bound to it.</summary>
    public string? QuickSlotItem(QuickSlotKind slot) => _quickSlotItems[(int)slot];

    private void Bind(ItemDefinition item, ItemEffect effect)
    {
        if (effect.QuickSlot is { } slot)
        {
            ref string? owner = ref _quickSlotItems[(int)slot];
            if (owner is not null)
                throw new ContentValidationException(item.Id, $"quick_slot '{slot}' is already bound to '{owner}'.");
            owner = item.Id;
        }

        if (effect.HasActiveUse && string.Equals(item.ItemType, ToolItemType, StringComparison.OrdinalIgnoreCase))
        {
            // The UseTool key's only effect in v1 is the Cabaça de Fumaça's invisibility (P26): an active tool without
            // it would spend its cooldown doing nothing.
            if (effect.InvisibilitySeconds is null)
                throw new ContentValidationException(item.Id, "an active tool ('cooldown_s') needs 'invisibility_s'.");
            _activeTools.Add(item.Id);
        }
    }

    private static ItemEffect Parse(ItemDefinition item, GameDataSet data)
    {
        if (string.IsNullOrWhiteSpace(item.EffectJson))
            return ItemEffect.None;

        using var json = EffectJsonReader.Open(item.Id, item.EffectJson);
        string? quickSlot = json.OptionalString("quick_slot");
        QuickSlotKind? slot = quickSlot switch
        {
            null => null,
            "health" => QuickSlotKind.Health,
            "sap" => QuickSlotKind.Sap,
            _ => throw json.Error($"'quick_slot' must be 'health' or 'sap', got '{quickSlot}'."),
        };

        string? opensZone = json.OptionalString("opens_zone");
        if (opensZone is not null && !data.Zones.ContainsKey(opensZone))
            throw json.Error($"'opens_zone' names unknown zone '{opensZone}'.");

        string? worldAction = json.OptionalString("world_action");
        if (worldAction is not null && worldAction != "ash_rite")
            throw json.Error($"'world_action' must be 'ash_rite', got '{worldAction}'.");

        return new ItemEffect(
            OptionalPositive(json, "invisibility_s"),
            OptionalPositive(json, "cooldown_s"),
            OptionalPositive(json, "light_radius_m"),
            json.OptionalFlag("dispels_mist"),
            opensZone,
            slot,
            json.OptionalString("vfx_profile"),
            worldAction);
    }

    /// <summary>Absent key → null (the feature is off); present → a number above zero.</summary>
    private static float? OptionalPositive(EffectJsonReader json, string key) =>
        json.Has(key) ? json.RequireFloat(key, min: 0.01f) : null;
}
