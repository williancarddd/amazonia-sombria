using System.Text.Json;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>One preset of <c>Content/Rendering/atmospheres.json</c> (§8.20.11): light modulation plus ambience beds.</summary>
public sealed record AtmospherePreset(string Id, AtmosphereState State, string? BedDayCue, string? BedNightCue);

/// <summary>
/// Presets cited by the Tiled <c>Atmosphere</c> areas. Presentation parameters like <c>camera.json</c>, so they live
/// in Content/Rendering and not in <c>balance_constants</c> (§8.20.11). <c>default</c> is mandatory (I-29).
/// </summary>
public sealed class AtmospherePresets
{
    public const string DefaultPresetId = "default";

    private readonly Dictionary<string, AtmospherePreset> _presets;

    private AtmospherePresets(Dictionary<string, AtmospherePreset> presets, float smoothingSeconds)
    {
        _presets = presets;
        SmoothingSeconds = smoothingSeconds;
    }

    /// <summary>Time constant of the exponential approach between atmospheres (§7.3).</summary>
    public float SmoothingSeconds { get; }

    public AtmospherePreset Default => _presets[DefaultPresetId];

    public IReadOnlyCollection<AtmospherePreset> All => _presets.Values;

    public AtmospherePreset? Find(string id) => _presets.TryGetValue(id, out var p) ? p : null;

    /// <summary>Only the <c>default</c> preset, neutral and with the classic forest/crickets beds.</summary>
    public static AtmospherePresets Neutral { get; } = new(
        new Dictionary<string, AtmospherePreset>(StringComparer.Ordinal)
        {
            [DefaultPresetId] = new(DefaultPresetId, AtmosphereState.Neutral, "amb.forest", "amb.crickets"),
        },
        smoothingSeconds: 1.2f);

    /// <exception cref="InvalidDataException">A preset misses a field or <c>default</c> is absent (I-29).</exception>
    public static AtmospherePresets Load(string jsonPath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
        var root = doc.RootElement;
        float smoothing = root.TryGetProperty("smoothing_s", out var sm) ? sm.GetSingle() : 1.2f;
        var presets = new Dictionary<string, AtmospherePreset>(StringComparer.Ordinal);
        foreach (var entry in root.GetProperty("presets").EnumerateObject())
        {
            var p = entry.Value;
            var state = new AtmosphereState(
                Rgb(p, "fog_tint", entry.Name, jsonPath),
                Rgb(p, "sun_tint", entry.Name, jsonPath),
                Rgb(p, "ambient_tint", entry.Name, jsonPath),
                Required(p, "fog_distance_mult", entry.Name, jsonPath).GetSingle());
            presets[entry.Name] = new AtmospherePreset(entry.Name, state,
                Required(p, "bed_day_cue", entry.Name, jsonPath).GetString(),
                Required(p, "bed_night_cue", entry.Name, jsonPath).GetString());
        }
        if (!presets.ContainsKey(DefaultPresetId))
            throw new InvalidDataException($"{jsonPath}: the '{DefaultPresetId}' preset is mandatory (I-29).");
        return new AtmospherePresets(presets, smoothing);
    }

    private static JsonElement Required(JsonElement preset, string field, string id, string path) =>
        preset.TryGetProperty(field, out var value)
            ? value
            : throw new InvalidDataException($"{path}: preset '{id}' has no '{field}' (I-29).");

    private static Vector3 Rgb(JsonElement preset, string field, string id, string path)
    {
        var a = Required(preset, field, id, path);
        if (a.GetArrayLength() != 3)
            throw new InvalidDataException($"{path}: preset '{id}'.{field} must have 3 components.");
        return new Vector3(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
    }
}
