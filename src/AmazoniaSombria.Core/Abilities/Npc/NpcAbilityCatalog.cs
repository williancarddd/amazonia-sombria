using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Abilities.Npc;

/// <summary>One ability entry of an enemy bound to its archetype and its typed, validated parameters.</summary>
public sealed record NpcAbilityDefinition(string EnemyId, INpcAbilityArchetype Archetype, INpcAbilityParameters Parameters)
{
    public string AbilityId => Archetype.Id;
}

/// <summary>
/// Every <c>enemies.behavior_json.abilities</c> array parsed once at load into typed records (§8.5, V51): never parsed
/// in the game loop. The key is optional (an enemy without it has no abilities); when present it is an array of
/// objects, each with an <c>id</c> the <see cref="NpcAbilityRegistry"/> knows, that archetype's keys and nothing else,
/// and no id twice. An invalid enemy throws in <see cref="ContentValidationMode.Strict"/> (DEBUG, content tests) or has
/// its abilities logged and disabled in <see cref="ContentValidationMode.Lenient"/> (Release).
/// </summary>
public sealed class NpcAbilityCatalog
{
    public const string AbilitiesKey = "abilities";
    private const string IdKey = "id";

    private readonly Dictionary<string, NpcAbilityDefinition[]> _byEnemy = new(StringComparer.Ordinal);
    private readonly List<string> _disabled = new();

    private NpcAbilityCatalog()
    {
    }

    /// <summary>Enemies whose abilities were rejected in lenient mode (always empty in strict mode, which throws).</summary>
    public IReadOnlyList<string> DisabledEnemyIds => _disabled;

    public static NpcAbilityCatalog Build(GameDataSet data, NpcAbilityRegistry registry, ContentValidationMode mode, ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(registry);

        var catalog = new NpcAbilityCatalog();
        foreach (var enemy in data.Enemies.Values.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            try
            {
                var abilities = Parse(enemy, registry);
                if (abilities.Length > 0)
                    catalog._byEnemy.Add(enemy.Id, abilities);
            }
            catch (ContentValidationException ex) when (mode == ContentValidationMode.Lenient)
            {
                catalog._disabled.Add(enemy.Id);
                log?.Error("Ability", $"Enemy '{enemy.Id}' abilities were disabled: {ex.Message}");
            }
        }

        return catalog;
    }

    /// <summary>The abilities of <paramref name="enemyId"/>, in data order; empty when it has none.</summary>
    public IReadOnlyList<NpcAbilityDefinition> For(string enemyId) =>
        _byEnemy.TryGetValue(enemyId, out var abilities) ? abilities : [];

    private static NpcAbilityDefinition[] Parse(EnemyDefinition enemy, NpcAbilityRegistry registry)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(string.IsNullOrWhiteSpace(enemy.BehaviorJson) ? "{}" : enemy.BehaviorJson);
        }
        catch (JsonException ex)
        {
            throw new ContentValidationException(enemy.Id, "behavior_json is not valid JSON.", ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(AbilitiesKey, out var list))
                return [];
            if (list.ValueKind != JsonValueKind.Array)
                throw new ContentValidationException(enemy.Id, $"behavior_json '{AbilitiesKey}' must be an array.");

            var result = new List<NpcAbilityDefinition>();
            int index = 0;
            foreach (var entry in list.EnumerateArray())
            {
                string entryId = $"{enemy.Id}.{AbilitiesKey}[{index++}]";
                if (entry.ValueKind != JsonValueKind.Object)
                    throw new ContentValidationException(entryId, "an ability entry must be a JSON object.");

                using var json = EffectJsonReader.Open(entryId, entry.GetRawText());
                string id = json.RequireString(IdKey);
                if (!registry.TryGet(id, out var archetype))
                    throw json.Error($"unknown NPC ability '{id}'.");
                if (result.Any(a => string.Equals(a.AbilityId, id, StringComparison.Ordinal)))
                    throw json.Error($"ability '{id}' is listed twice.");

                var parameters = archetype.Parse(enemy, json);
                json.RejectUnknownKeys();
                result.Add(new NpcAbilityDefinition(enemy.Id, archetype, parameters));
            }
            return result.ToArray();
        }
    }
}
