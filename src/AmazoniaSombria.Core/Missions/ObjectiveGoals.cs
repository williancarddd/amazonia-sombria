using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Missions;

/// <summary>
/// Completion geometry of the objectives that finish by where something is (§8.17), each with one radius from
/// balance_constants: a <c>reach</c> or <c>stealth</c> goal is its objective marker, an <c>escort</c> goal is the
/// escort's destination (the mission giver's placement), a <c>puzzle</c> stone is aligned from beside it, and a
/// defense wave or marker encounter is raised when the player comes within reach of its marker. The scene only
/// reports positions; whether they count is decided here and in the handlers that use it (§4.4:
/// <see cref="MissionRunner"/> owns objective progress).
/// </summary>
public sealed class ObjectiveGoals
{
    private readonly MissionWorldBindings? _world;

    /// <param name="data">Content: the goal radii (fail fast when one is missing).</param>
    /// <param name="world">
    /// The map's objective bindings. Without them (domain tests, tools) only a <c>reach</c> or <c>stealth</c> goal
    /// falls back to the objective's <c>marker_world_x/z</c> columns, which stand for the same marker. An
    /// <c>escort</c> has no goal then: its destination is the giver's map placement, which only the map knows, and
    /// the marker columns would name the escort's start instead. Puzzles and encounters likewise need the map.
    /// </param>
    public ObjectiveGoals(GameDataSet data, MissionWorldBindings? world = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        _world = world;
        ReachRadiusMeters = data.GetConstant(BalanceKeys.ObjectiveReachRadiusMeters);
        StealthGoalRadiusMeters = data.GetConstant(BalanceKeys.ObjectiveStealthGoalRadiusMeters);
        EscortArrivalRadiusMeters = data.GetConstant(BalanceKeys.ObjectiveEscortArrivalRadiusMeters);
        PuzzleAlignRadiusMeters = data.GetConstant(BalanceKeys.ObjectivePuzzleAlignRadiusMeters);
        EncounterActivationRadiusMeters = data.GetConstant(BalanceKeys.ObjectiveEncounterActivationRadiusMeters);
    }

    public float ReachRadiusMeters { get; }

    public float StealthGoalRadiusMeters { get; }

    public float EscortArrivalRadiusMeters { get; }

    /// <summary>How close the player must stand to a seal stone to align it (also its interaction radius).</summary>
    public float PuzzleAlignRadiusMeters { get; }

    /// <summary>How close to its marker the player raises a defense wave or a marker encounter.</summary>
    public float EncounterActivationRadiusMeters { get; }

    /// <summary>The ground point (x, z) that completes <paramref name="objective"/>, or null when it has none.</summary>
    public Vector2? GoalOf(MissionObjectiveDefinition objective)
    {
        ArgumentNullException.ThrowIfNull(objective);
        return _world?.Get(objective.Id) switch
        {
            EscortWorldBinding escort => escort.Destination,
            GoalWorldBinding goal => goal.Position,
            _ when IsMarkerGoal(objective.ObjectiveType) &&
                   objective.MarkerWorldX is { } x && objective.MarkerWorldZ is { } z => new Vector2(x, z),
            _ => null,
        };
    }

    public float RadiusOf(string objectiveType)
    {
        if (string.Equals(objectiveType, "reach", StringComparison.OrdinalIgnoreCase))
            return ReachRadiusMeters;
        if (string.Equals(objectiveType, "stealth", StringComparison.OrdinalIgnoreCase))
            return StealthGoalRadiusMeters;
        if (string.Equals(objectiveType, "escort", StringComparison.OrdinalIgnoreCase))
            return EscortArrivalRadiusMeters;
        throw new ArgumentException($"Objective type '{objectiveType}' has no positional goal.", nameof(objectiveType));
    }

    /// <summary>True when <paramref name="position"/> is within the objective's goal radius (horizontal distance).</summary>
    public bool IsWithinGoal(MissionObjectiveDefinition objective, Vector3 position) =>
        GoalOf(objective) is { } goal && IsWithin(goal, position, RadiusOf(objective.ObjectiveType));

    /// <summary>
    /// True when a player at <paramref name="position"/> raises the objective's encounter: the next defense wave or
    /// the marker encounter of an <c>eliminate</c> objective (`spawn_at_marker`). False for any other objective.
    /// </summary>
    public bool IsWithinActivation(MissionObjectiveDefinition objective, Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(objective);
        Vector2? marker = _world?.Get(objective.Id) switch
        {
            DefenseWorldBinding defense => defense.Position,
            EliminationWorldBinding encounter => encounter.Position,
            _ => null,
        };
        return marker is { } point && IsWithin(point, position, EncounterActivationRadiusMeters);
    }

    /// <summary>The stone named <paramref name="propKey"/> when it belongs to the objective's puzzle.</summary>
    public bool TryGetPuzzleStone(MissionObjectiveDefinition objective, string? propKey, out PropPlacement stone)
    {
        ArgumentNullException.ThrowIfNull(objective);
        stone = null!;
        if (propKey is null || _world?.Get(objective.Id) is not PuzzleWorldBinding puzzle)
            return false;

        foreach (var prop in puzzle.Props)
        {
            if (string.Equals(MissionWorldBindings.PropKey(prop), propKey, StringComparison.Ordinal))
            {
                stone = prop;
                return true;
            }
        }
        return false;
    }

    /// <summary>True when <paramref name="position"/> is close enough to <paramref name="stone"/> to align it.</summary>
    public bool CanAlign(PropPlacement stone, Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(stone);
        return IsWithin(stone.Position, position, PuzzleAlignRadiusMeters);
    }

    private static bool IsMarkerGoal(string objectiveType) =>
        string.Equals(objectiveType, "reach", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(objectiveType, "stealth", StringComparison.OrdinalIgnoreCase);

    private static bool IsWithin(Vector2 point, Vector3 position, float radius)
    {
        float dx = position.X - point.X;
        float dz = position.Z - point.Y;
        return dx * dx + dz * dz <= radius * radius;
    }
}
