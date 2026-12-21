using System.Text.Json;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.AI;

/// <summary>
/// Strict reader over one JSON object of <c>enemies.behavior_json</c> (the root or a nested object such as a boss
/// phase), used only at load (R1-10, V36). It records every key it reads, so <see cref="CollectUnknownKeys"/> finds
/// typos (<c>"windup"</c> for <c>"windup_s"</c>) in the object and in every child object it handed out. Errors name
/// the enemy and the JSON path, as <see cref="ContentValidationException"/>.
/// </summary>
internal sealed class BehaviorJsonReader
{
    private readonly string _contentId;
    private readonly string _path;
    private readonly JsonElement _element;
    private readonly HashSet<string> _readKeys = new(StringComparer.Ordinal);
    private readonly List<BehaviorJsonReader> _children = new();

    private BehaviorJsonReader(string contentId, string path, JsonElement element)
    {
        _contentId = contentId;
        _path = path;
        _element = element;
    }

    /// <summary>Parses the row's text (empty text is an empty object); the caller disposes the document.</summary>
    public static BehaviorJsonReader Open(string contentId, string? json, out JsonDocument document)
    {
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        }
        catch (JsonException ex)
        {
            throw new ContentValidationException(contentId, "behavior_json is not valid JSON.", ex);
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw new ContentValidationException(contentId, "behavior_json must be a JSON object.");
        }

        return new BehaviorJsonReader(contentId, "behavior_json", document.RootElement);
    }

    public bool Has(string key) => _element.TryGetProperty(key, out _);

    /// <summary>Marks a key whose value another loader parses (it is known, so never reported as unknown).</summary>
    public void Claim(string key) => _readKeys.Add(key);

    public float RequireFloat(string key, float min = float.NegativeInfinity, float max = float.PositiveInfinity) =>
        ToFloat(key, Get(key, required: true)!.Value, min, max);

    /// <summary>Optional number; null when absent (the caller decides what absence means).</summary>
    public float? OptionalFloat(string key, float min = float.NegativeInfinity, float max = float.PositiveInfinity) =>
        Get(key, required: false) is { } value ? ToFloat(key, value, min, max) : null;

    public int RequirePositiveInt(string key)
    {
        float value = RequireFloat(key, 1f);
        if (value != MathF.Floor(value))
            throw Error($"'{key}' must be a positive integer.");
        return (int)value;
    }

    public int? OptionalPositiveInt(string key)
    {
        if (OptionalFloat(key, 1f) is not { } value)
            return null;
        if (value != MathF.Floor(value))
            throw Error($"'{key}' must be a positive integer.");
        return (int)value;
    }

    public string RequireString(string key) => OptionalString(key) ?? throw Error($"missing required key '{key}'.");

    public string? OptionalString(string key)
    {
        if (Get(key, required: false) is not { } value)
            return null;
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw Error($"'{key}' must be a non-empty string.");
        return value.GetString();
    }

    /// <summary>Optional feature flag: absent means off.</summary>
    public bool OptionalFlag(string key) => Get(key, required: false) switch
    {
        null => false,
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        _ => throw Error($"'{key}' must be true or false."),
    };

    public IReadOnlyList<string> OptionalStringArray(string key)
    {
        if (Get(key, required: false) is not { } value)
            return Array.Empty<string>();
        if (value.ValueKind != JsonValueKind.Array)
            throw Error($"'{key}' must be an array.");

        var result = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                throw Error($"'{key}' must hold non-empty strings.");
            result.Add(item.GetString()!);
        }
        return result;
    }

    public BehaviorJsonReader? OptionalObject(string key)
    {
        if (Get(key, required: false) is not { } value)
            return null;
        if (value.ValueKind != JsonValueKind.Object)
            throw Error($"'{key}' must be an object.");
        return Child($"{_path}.{key}", value);
    }

    public IReadOnlyList<BehaviorJsonReader> RequireObjectArray(string key)
    {
        var value = Get(key, required: true)!.Value;
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
            throw Error($"'{key}' must be a non-empty array.");

        var result = new List<BehaviorJsonReader>();
        int index = 0;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                throw Error($"'{key}[{index}]' must be an object.");
            result.Add(Child($"{_path}.{key}[{index}]", item));
            index++;
        }
        return result;
    }

    /// <summary>Every key of this object and of its handed-out children that no parser read.</summary>
    public void CollectUnknownKeys(List<string> unknown)
    {
        foreach (var property in _element.EnumerateObject())
        {
            if (!_readKeys.Contains(property.Name))
                unknown.Add($"{_path}.{property.Name}");
        }
        foreach (var child in _children)
            child.CollectUnknownKeys(unknown);
    }

    public ContentValidationException Error(string message) => new(_contentId, $"{_path}: {message}");

    private BehaviorJsonReader Child(string path, JsonElement element)
    {
        var child = new BehaviorJsonReader(_contentId, path, element);
        _children.Add(child);
        return child;
    }

    private JsonElement? Get(string key, bool required)
    {
        _readKeys.Add(key);
        if (_element.TryGetProperty(key, out var value))
            return value;
        if (required)
            throw Error($"missing required key '{key}'.");
        return null;
    }

    private float ToFloat(string key, JsonElement value, float min, float max)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out float number))
            throw Error($"'{key}' must be a number.");
        if (!float.IsFinite(number) || number < min || number > max)
            throw Error($"'{key}' = {number} is outside [{min}, {max}].");
        return number;
    }
}
