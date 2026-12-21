using System.Collections.ObjectModel;
using System.Text.Json;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Missions;

public abstract record MissionWorldBinding;

/// <summary>
/// Escort: the ally waits at <see cref="Start"/> (its objective marker) and is led to <see cref="Destination"/> (the
/// mission giver); while it follows, hunters drawn from <see cref="Hunters"/> (`world_behavior_json.enemies`) chase it.
/// </summary>
public sealed record EscortWorldBinding(Vector2 Start, Vector2 Destination, IReadOnlyList<EnemyDefinition> Hunters) : MissionWorldBinding;
public sealed record PuzzleWorldBinding(IReadOnlyList<PropPlacement> Props) : MissionWorldBinding;
public sealed record BossWorldBinding(Vector2 Position, EnemyDefinition Enemy) : MissionWorldBinding;
public sealed record EliminationWorldBinding(Vector2 Position, EnemyDefinition Enemy) : MissionWorldBinding;
/// <summary>
/// Defense waves: each wave raises <see cref="Enemies"/> (`world_behavior_json.enemies`) around the marker, provoked
/// toward the player except the ids in <see cref="UnprovokedEnemyIds"/> (`unprovoked_enemies`, Q-17): those arrive
/// without a target, so a night stalker among them can use its Isca de voz (V70) from the dark.
/// </summary>
public sealed record DefenseWorldBinding(
    Vector2 Position, IReadOnlyList<EnemyDefinition> Enemies, IReadOnlySet<string> UnprovokedEnemyIds) : MissionWorldBinding;
public sealed record DialogueWorldBinding(Vector2 Position, string DialogueId, string SpeakerNpcId, string SpeakerName) : MissionWorldBinding;

/// <summary>Goal point of a <c>reach</c> or <c>stealth</c> objective: its objective marker (see <see cref="ObjectiveGoals"/>).</summary>
public sealed record GoalWorldBinding(Vector2 Position) : MissionWorldBinding;

/// <summary>Resolves authored objective references before the session starts.</summary>
public sealed class MissionWorldBindings
{
    private readonly Dictionary<string, MissionWorldBinding> _bindings = new(StringComparer.Ordinal);
    private readonly Dictionary<PropPlacement, string> _puzzlePropKeys = new();

    public MissionWorldBindings(GameDataSet data, WorldLayout layout, Func<string, bool> spawnOnObjective)
    {
        foreach (var mission in data.Missions.Values)
        foreach (var objective in mission.Objectives)
        {
            var target = objective.TargetId;
            switch (objective.ObjectiveType)
            {
                case "escort":
                    if (string.IsNullOrEmpty(target))
                        throw Invalid(objective, "escort target is missing");
                    var giver = layout.Npcs.FirstOrDefault(npc => npc.NpcId == mission.GiverNpcId)
                        ?? throw Invalid(objective, $"mission giver '{mission.GiverNpcId}' has no placement");
                    using (var config = ReadConfig(objective))
                    {
                        _bindings.Add(objective.Id, new EscortWorldBinding(
                            Marker(layout, objective), giver.Position, ReadRoster(data, objective, config, "escort")));
                    }
                    break;

                case "reach":
                case "stealth":
                    _bindings.Add(objective.Id, new GoalWorldBinding(Marker(layout, objective)));
                    break;

                case "puzzle":
                    var props = layout.Props.Where(p => p.ZoneId == mission.ZoneId && p.AssetId == target).ToArray();
                    if (props.Length == 0 || props.Length != objective.RequiredCount ||
                        props.Select(PropKey).Distinct(StringComparer.Ordinal).Count() != props.Length)
                        throw Invalid(objective, $"expected {objective.RequiredCount} unique props of asset '{target}' in '{mission.ZoneId}'");
                    foreach (var prop in props)
                        _puzzlePropKeys[prop] = PropKey(prop);
                    _bindings.Add(objective.Id, new PuzzleWorldBinding(Array.AsReadOnly(props)));
                    break;

                case "eliminate" when !string.IsNullOrWhiteSpace(objective.WorldBehaviorJson):
                    using (var config = ReadConfig(objective))
                    {
                        if (!config.RootElement.TryGetProperty("spawn_at_marker", out var spawn) ||
                            spawn.ValueKind != JsonValueKind.True)
                            break;
                        if (target is null || !data.Enemies.TryGetValue(target, out var encounterEnemy) || encounterEnemy.IsBoss)
                            throw Invalid(objective, "marker encounter requires a normal enemy");
                        _bindings.Add(objective.Id, new EliminationWorldBinding(Marker(layout, objective), encounterEnemy));
                    }
                    break;

                case "defend":
                    if (target is null)
                        throw Invalid(objective, "defense requires a trigger");
                    using (var config = ReadConfig(objective))
                    {
                        var roster = ReadRoster(data, objective, config, "defense");
                        _bindings.Add(objective.Id, new DefenseWorldBinding(
                            Marker(layout, objective), roster, ReadUnprovoked(objective, config, roster)));
                    }
                    break;

                case "talk" when !string.IsNullOrWhiteSpace(objective.WorldBehaviorJson):
                    using (var config = ReadConfig(objective))
                    {
                        if (!config.RootElement.TryGetProperty("interact_at_marker", out var interact) ||
                            interact.ValueKind != JsonValueKind.True)
                            break;
                        if (target is null || !data.Dialogues.TryGetValue(target, out var dialogue) ||
                            dialogue.Lines.OrderBy(line => line.LineOrder).FirstOrDefault(line => line.SpeakerNpcId is not null)?.SpeakerNpcId is not { } speaker ||
                            !data.Npcs.TryGetValue(speaker, out var npc))
                            throw Invalid(objective, "marker dialogue requires a defined speaker and lines");
                        _bindings.Add(objective.Id, new DialogueWorldBinding(Marker(layout, objective), target, npc.Id, npc.DisplayName));
                    }
                    break;

                case "boss" when target is not null && spawnOnObjective(target):
                    if (!data.Enemies.TryGetValue(target, out var enemy) || !enemy.IsBoss)
                        throw Invalid(objective, $"target '{target}' is not a boss");
                    _bindings.Add(objective.Id, new BossWorldBinding(Marker(layout, objective), enemy));
                    break;

                case "boss":
                    if (target is null || !data.Enemies.TryGetValue(target, out var placedBoss) || !placedBoss.IsBoss ||
                        !layout.Spawners.Any(spawner => spawner.ZoneId == mission.ZoneId && spawner.EnemyId == target))
                        throw Invalid(objective, $"boss '{target}' has no spawn in '{mission.ZoneId}'");
                    break;
            }
        }
    }

    public MissionWorldBinding? Get(string? objectiveId) =>
        objectiveId is not null && _bindings.TryGetValue(objectiveId, out var binding) ? binding : null;

    public bool IsAligned(PropPlacement prop, IReadOnlySet<string> alignedKeys) =>
        _puzzlePropKeys.TryGetValue(prop, out var key) && alignedKeys.Contains(key);

    public static string PropKey(PropPlacement prop) => $"{prop.ZoneId}:{prop.AssetId}:{prop.Name}";

    private static Vector2 Marker(WorldLayout layout, MissionObjectiveDefinition objective)
    {
        var markers = layout.ObjectiveMarkers.Where(marker => marker.ObjectiveId == objective.Id).ToArray();
        return markers.Length == 1
            ? markers[0].Position
            : throw Invalid(objective, $"expected one objective marker, found {markers.Length}");
    }

    /// <summary>The <c>enemies</c> array of the objective's world behavior: known enemy ids, at least one.</summary>
    private static ReadOnlyCollection<EnemyDefinition> ReadRoster(
        GameDataSet data, MissionObjectiveDefinition objective, JsonDocument config, string kind)
    {
        if (!config.RootElement.TryGetProperty("enemies", out var roster) || roster.ValueKind != JsonValueKind.Array)
            throw Invalid(objective, $"{kind} requires an enemy roster");
        var enemies = new List<EnemyDefinition>();
        foreach (var entry in roster.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } enemyId ||
                !data.Enemies.TryGetValue(enemyId, out var enemy))
                throw Invalid(objective, $"{kind} roster contains an unknown enemy");
            enemies.Add(enemy);
        }
        if (enemies.Count == 0)
            throw Invalid(objective, $"{kind} roster is empty");
        return enemies.AsReadOnly();
    }

    /// <summary>The optional <c>unprovoked_enemies</c> array: ids that must also be in the roster.</summary>
    private static HashSet<string> ReadUnprovoked(
        MissionObjectiveDefinition objective, JsonDocument config, IReadOnlyList<EnemyDefinition> roster)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!config.RootElement.TryGetProperty("unprovoked_enemies", out var list))
            return ids;
        if (list.ValueKind != JsonValueKind.Array)
            throw Invalid(objective, "unprovoked_enemies must be an array");
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } enemyId ||
                !roster.Any(enemy => enemy.Id == enemyId))
                throw Invalid(objective, "unprovoked_enemies names an enemy outside the roster");
            ids.Add(enemyId);
        }
        return ids;
    }

    private static JsonDocument ReadConfig(MissionObjectiveDefinition objective)
    {
        var document = JsonDocument.Parse(objective.WorldBehaviorJson ?? "{}");
        if (document.RootElement.ValueKind == JsonValueKind.Object)
            return document;
        document.Dispose();
        throw Invalid(objective, "expected a world behavior object");
    }

    private static InvalidDataException Invalid(MissionObjectiveDefinition objective, string reason) =>
        new($"Invalid world binding for objective '{objective.Id}': {reason}.");
}
