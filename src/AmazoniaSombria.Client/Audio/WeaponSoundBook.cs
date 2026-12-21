using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// One cue of a weapon sound event, read from the weapon's <c>items.effect_json</c> "sfx" block (V42).
/// </summary>
/// <param name="Cue">A <see cref="SoundCatalog"/> id.</param>
/// <param name="Volume">Multiplier on the cue's catalogued volume.</param>
/// <param name="Pitch">Pitch offset in octaves, as <see cref="AudioService.Play"/> takes it.</param>
/// <param name="MinVariation">The layer only plays on swings whose variation seed (0-3) is at least this.</param>
/// <param name="ForwardMeters">Plays this far ahead of the swing origin, along the attack direction.</param>
public readonly record struct WeaponSoundLayer(string Cue, float Volume, float Pitch, int MinVariation = 0, float ForwardMeters = 0f);

/// <summary>Sound layers of one weapon profile: melee swing, or ranged launch and the three ways a shot ends.</summary>
public sealed record WeaponSounds(
    IReadOnlyList<WeaponSoundLayer> Swing,
    IReadOnlyList<WeaponSoundLayer> Launch,
    IReadOnlyList<WeaponSoundLayer> HitTarget,
    IReadOnlyList<WeaponSoundLayer> HitObstacle,
    IReadOnlyList<WeaponSoundLayer> Expire);

/// <summary>
/// Weapon sounds by <c>vfx_profile</c> (the id the combat events carry), parsed once at boot so a new weapon only
/// needs data: <c>"sfx": {"swing": [{"cue": "...", "volume": 0.7, "pitch": 0.2}], "launch": [...],
/// "hit_target": [...], "hit_obstacle": [...], "expire": [...]}</c>.
/// </summary>
public sealed class WeaponSoundBook
{
    public const string SfxProperty = "sfx";

    private readonly Dictionary<string, WeaponSounds> _byProfile;

    public WeaponSoundBook(IReadOnlyDictionary<string, WeaponSounds> byProfile)
    {
        _byProfile = new Dictionary<string, WeaponSounds>(byProfile, StringComparer.Ordinal);
    }

    public static WeaponSoundBook Empty { get; } = new(new Dictionary<string, WeaponSounds>());

    public IReadOnlyCollection<string> Profiles => _byProfile.Keys;

    public bool TryGet(string? vfxProfile, out WeaponSounds sounds)
    {
        if (vfxProfile is not null && _byProfile.TryGetValue(vfxProfile, out var found))
        {
            sounds = found;
            return true;
        }
        sounds = null!;
        return false;
    }

    /// <summary>Collects the "sfx" block of every item whose effect_json declares a vfx_profile.</summary>
    public static WeaponSoundBook FromItems(IEnumerable<ItemDefinition> items, ILog? log)
    {
        ArgumentNullException.ThrowIfNull(items);
        var byProfile = new Dictionary<string, WeaponSounds>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.EffectJson))
                continue;
            try
            {
                if (!TryParse(item.EffectJson, out string? profile, out var sounds) || profile is null || sounds is null)
                    continue;
                if (!byProfile.TryAdd(profile, sounds))
                    log?.Warn("Audio", $"Weapon '{item.Id}' repeats the sounds of profile '{profile}'; the first item's sounds are kept.");
            }
            catch (JsonException ex)
            {
                log?.Warn("Audio", $"Weapon '{item.Id}' has an unreadable sfx block in effect_json: {ex.Message}");
            }
        }
        return new WeaponSoundBook(byProfile);
    }

    /// <summary>
    /// Reads the vfx profile and its "sfx" block. Returns false when the JSON declares no profile or no sounds;
    /// throws <see cref="JsonException"/> when the block exists but is malformed.
    /// </summary>
    public static bool TryParse(string effectJson, out string? vfxProfile, out WeaponSounds? sounds)
    {
        vfxProfile = null;
        sounds = null;
        using var doc = JsonDocument.Parse(effectJson);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("vfx_profile", out var profileEl) || profileEl.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty(SfxProperty, out var sfx))
            return false;
        if (sfx.ValueKind != JsonValueKind.Object)
            throw new JsonException($"'{SfxProperty}' must be an object.");

        vfxProfile = profileEl.GetString();
        sounds = new WeaponSounds(
            ReadLayers(sfx, "swing"),
            ReadLayers(sfx, "launch"),
            ReadLayers(sfx, "hit_target"),
            ReadLayers(sfx, "hit_obstacle"),
            ReadLayers(sfx, "expire"));
        return true;
    }

    private static WeaponSoundLayer[] ReadLayers(JsonElement sfx, string eventName)
    {
        if (!sfx.TryGetProperty(eventName, out var array))
            return [];
        if (array.ValueKind != JsonValueKind.Array)
            throw new JsonException($"'{SfxProperty}.{eventName}' must be an array.");

        var layers = new WeaponSoundLayer[array.GetArrayLength()];
        int i = 0;
        foreach (var layer in array.EnumerateArray())
        {
            if (layer.ValueKind != JsonValueKind.Object ||
                !layer.TryGetProperty("cue", out var cue) || cue.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(cue.GetString()))
                throw new JsonException($"Every '{SfxProperty}.{eventName}' layer needs a 'cue' string.");

            layers[i++] = new WeaponSoundLayer(
                cue.GetString()!,
                ReadNumber(layer, "volume", neutral: 1f),
                ReadNumber(layer, "pitch", neutral: 0f),
                (int)ReadNumber(layer, "min_variation", neutral: 0f),
                ReadNumber(layer, "forward_m", neutral: 0f));
        }
        return layers;
    }

    /// <summary>Optional field: absent means the neutral value (full volume, no pitch shift, no offset).</summary>
    private static float ReadNumber(JsonElement layer, string name, float neutral)
    {
        if (!layer.TryGetProperty(name, out var value))
            return neutral;
        if (value.ValueKind != JsonValueKind.Number)
            throw new JsonException($"Weapon sound field '{name}' must be a number.");
        return value.GetSingle();
    }
}
