using System.Text.Json;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>
/// Strict reader over one embedded JSON object (<c>skills.effect_json</c>) used only at load. It records every key it
/// reads so <see cref="RejectUnknownKeys"/> catches typos such as <c>"windup"</c> for <c>"windup_s"</c> (R1-10).
/// Numbers with gameplay meaning are required; optional keys are only features that are off when absent.
/// </summary>
public sealed class EffectJsonReader : IDisposable
{
    private readonly JsonDocument _document;
    private readonly JsonElement _root;
    private readonly HashSet<string> _readKeys = new(StringComparer.Ordinal);

    private EffectJsonReader(string contentId, JsonDocument document)
    {
        ContentId = contentId;
        _document = document;
        _root = document.RootElement;
    }

    public string ContentId { get; }

    /// <summary>Parses <paramref name="json"/> as an object; empty text is an empty object.</summary>
    public static EffectJsonReader Open(string contentId, string? json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        }
        catch (JsonException ex)
        {
            throw new ContentValidationException(contentId, "effect_json is not valid JSON.", ex);
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw new ContentValidationException(contentId, "effect_json must be a JSON object.");
        }

        return new EffectJsonReader(contentId, document);
    }

    public bool Has(string key) => _root.TryGetProperty(key, out _);

    public string RequireString(string key)
    {
        var value = Get(key, required: true)!.Value;
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw Error($"'{key}' must be a non-empty string.");
        return value.GetString()!;
    }

    public string? OptionalString(string key)
    {
        if (Get(key, required: false) is not { } value)
            return null;
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw Error($"'{key}' must be a non-empty string.");
        return value.GetString();
    }

    /// <summary>A required, non-empty array of distinct non-empty strings (e.g. a modifier's <c>target_skill_ids</c>).</summary>
    public string[] RequireStringArray(string key)
    {
        var value = Get(key, required: true)!.Value;
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
            throw Error($"'{key}' must be a non-empty array of strings.");

        var items = new string[value.GetArrayLength()];
        int index = 0;
        foreach (var element in value.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
                throw Error($"'{key}' must contain only non-empty strings.");
            string item = element.GetString()!;
            if (Array.IndexOf(items, item, 0, index) >= 0)
                throw Error($"'{key}' lists '{item}' twice.");
            items[index++] = item;
        }

        return items;
    }

    public float RequireFloat(string key, float min = float.NegativeInfinity, float max = float.PositiveInfinity)
    {
        var value = Get(key, required: true)!.Value;
        return ToFloat(key, value, min, max);
    }

    /// <summary>Optional number whose absence has a natural neutral value (identity multiplier, zero bonus).</summary>
    public float OptionalFloat(string key, float whenAbsent, float min = float.NegativeInfinity, float max = float.PositiveInfinity) =>
        Get(key, required: false) is { } value ? ToFloat(key, value, min, max) : whenAbsent;

    public bool RequireBool(string key)
    {
        var value = Get(key, required: true)!.Value;
        return ToBool(key, value);
    }

    /// <summary>Optional feature flag: absent means off.</summary>
    public bool OptionalFlag(string key) =>
        Get(key, required: false) is { } value && ToBool(key, value);

    /// <summary>Fails when the object holds a key no parser asked for.</summary>
    public void RejectUnknownKeys()
    {
        foreach (var property in _root.EnumerateObject())
        {
            if (!_readKeys.Contains(property.Name))
                throw Error($"unknown key '{property.Name}'.");
        }
    }

    public ContentValidationException Error(string message) => new(ContentId, message);

    public void Dispose() => _document.Dispose();

    private JsonElement? Get(string key, bool required)
    {
        _readKeys.Add(key);
        if (_root.TryGetProperty(key, out var value))
            return value;
        if (required)
            throw Error($"missing required key '{key}'.");
        return null;
    }

    private float ToFloat(string key, JsonElement value, float min, float max)
    {
        if (value.ValueKind != JsonValueKind.Number)
            throw Error($"'{key}' must be a number.");
        float number = value.GetSingle();
        if (!float.IsFinite(number) || number < min || number > max)
            throw Error($"'{key}' = {number} is outside [{min}, {max}].");
        return number;
    }

    private bool ToBool(string key, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Error($"'{key}' must be true or false."),
    };
}
