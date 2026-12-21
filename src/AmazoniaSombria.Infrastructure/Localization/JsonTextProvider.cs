using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Infrastructure.Localization;

/// <summary>
/// Loads player-facing UI text from a flat JSON dictionary (e.g. Content/Localization/pt-BR.json).
/// </summary>
public sealed class JsonTextProvider : ITextProvider
{
    private readonly Dictionary<string, string> _entries;

    public IReadOnlyDictionary<string, string> AllEntries => _entries;

    public JsonTextProvider(string jsonPath)
    {
        if (!File.Exists(jsonPath))
            throw new FileNotFoundException($"Localization file not found: {jsonPath}", jsonPath);

        string json = File.ReadAllText(jsonPath);
        _entries = JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? throw new InvalidDataException($"Invalid localization JSON: {jsonPath}");
    }

    public bool ContainsKey(string key) => _entries.ContainsKey(key);

    public string Get(string key)
    {
        if (_entries.TryGetValue(key, out string? value))
            return value;

#if DEBUG
        return $"\u27E6{key}\u27E7";
#else
        return key;
#endif
    }
}
