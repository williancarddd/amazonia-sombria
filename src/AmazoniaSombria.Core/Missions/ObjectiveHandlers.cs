using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Missions;

/// <summary>
/// Completion rule of one objective type (§8.17): which triggers it consumes and when they advance the objective.
/// </summary>
public interface IObjectiveHandler
{
    string ObjectiveType { get; }
    bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger);
}

/// <summary>
/// Standard target-matching objective handler shared across data-driven objective types (I-12).
/// </summary>
public sealed class TargetCountObjectiveHandler : IObjectiveHandler
{
    public string ObjectiveType { get; }

    public TargetCountObjectiveHandler(string objectiveType)
    {
        ObjectiveType = objectiveType;
    }

    public bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(progress);

        if (!string.Equals(trigger.ObjectiveType, ObjectiveType, StringComparison.OrdinalIgnoreCase))
            return false;

        if (!string.IsNullOrEmpty(definition.TargetId) &&
            !string.Equals(definition.TargetId, trigger.TargetId, StringComparison.Ordinal))
            return false;

        return progress.Advance(trigger.Count);
    }
}

/// <summary>
/// Shared routing rule of the positional handlers: the trigger has their type and, when both name a target, the same
/// target. The scene reports a position every step; only the goal decides.
/// </summary>
internal static class PositionalTrigger
{
    public static bool Matches(string handlerType, MissionObjectiveDefinition definition, in MissionTrigger trigger) =>
        string.Equals(trigger.ObjectiveType, handlerType, StringComparison.OrdinalIgnoreCase) &&
        (string.IsNullOrEmpty(definition.TargetId) || string.IsNullOrEmpty(trigger.TargetId) ||
         string.Equals(definition.TargetId, trigger.TargetId, StringComparison.Ordinal));
}

/// <summary><c>reach</c>: the player's reported position is within the reach radius of the objective's marker.</summary>
public sealed class ReachObjectiveHandler(ObjectiveGoals goals) : IObjectiveHandler
{
    private readonly ObjectiveGoals _goals = goals ?? throw new ArgumentNullException(nameof(goals));

    public string ObjectiveType => "reach";

    public bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(progress);
        return PositionalTrigger.Matches(ObjectiveType, definition, in trigger) &&
               _goals.IsWithinGoal(definition, trigger.WorldPosition) &&
               progress.Advance(1);
    }
}

/// <summary>
/// <c>stealth</c>: the player reaches the far side of the guarded stretch (the objective marker) while no enemy is
/// engaged with them. Arriving with the alarm raised does not pass; the player has to break contact and try again.
/// </summary>
public sealed class StealthObjectiveHandler(ObjectiveGoals goals) : IObjectiveHandler
{
    private readonly ObjectiveGoals _goals = goals ?? throw new ArgumentNullException(nameof(goals));

    public string ObjectiveType => "stealth";

    public bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(progress);
        return PositionalTrigger.Matches(ObjectiveType, definition, in trigger) &&
               !trigger.AlarmRaised &&
               _goals.IsWithinGoal(definition, trigger.WorldPosition) &&
               progress.Advance(1);
    }
}

/// <summary><c>escort</c>: the escorted ally's reported position is within the arrival radius of its destination.</summary>
public sealed class EscortObjectiveHandler(ObjectiveGoals goals) : IObjectiveHandler
{
    private readonly ObjectiveGoals _goals = goals ?? throw new ArgumentNullException(nameof(goals));

    public string ObjectiveType => "escort";

    public bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(progress);
        return string.Equals(trigger.ObjectiveType, ObjectiveType, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(definition.TargetId, trigger.TargetId, StringComparison.Ordinal) &&
               _goals.IsWithinGoal(definition, trigger.WorldPosition) &&
               progress.Advance(1);
    }
}

/// <summary>
/// <c>puzzle</c>: one seal stone of the objective's puzzle (its <see cref="PuzzleWorldBinding"/>) aligned by a player
/// standing beside it. The trigger names the stone by its prop key; a stone of another puzzle, a stone already counted
/// or a report from out of reach does not count, so the objective completes once each of its stones is aligned. Without
/// the map's bindings no puzzle can complete (the stones are map props).
/// </summary>
public sealed class PuzzleObjectiveHandler(ObjectiveGoals goals) : IObjectiveHandler
{
    private readonly ObjectiveGoals _goals = goals ?? throw new ArgumentNullException(nameof(goals));

    public string ObjectiveType => "puzzle";

    public bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(progress);
        return string.Equals(trigger.ObjectiveType, ObjectiveType, StringComparison.OrdinalIgnoreCase) &&
               _goals.TryGetPuzzleStone(definition, trigger.TargetId, out var stone) &&
               _goals.CanAlign(stone, trigger.WorldPosition) &&
               progress.AdvanceOnce(trigger.TargetId!);
    }
}

/// <summary>
/// <c>defend</c>: one wave of the defense named by the objective's <c>target_id</c> was beaten. The scene raises each
/// wave from the binding's roster when <see cref="ObjectiveGoals.IsWithinActivation"/> says the player stands at the
/// defended point, and reports it once its last member falls; each report is worth exactly one wave, so the objective
/// completes after <c>required_count</c> waves (M6: three waves through the Breu).
/// </summary>
public sealed class DefenseObjectiveHandler : IObjectiveHandler
{
    public string ObjectiveType => "defend";

    public bool TryApply(MissionObjectiveDefinition definition, ObjectiveProgress progress, in MissionTrigger trigger)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(progress);
        return string.Equals(trigger.ObjectiveType, ObjectiveType, StringComparison.OrdinalIgnoreCase) &&
               !string.IsNullOrEmpty(definition.TargetId) &&
               string.Equals(definition.TargetId, trigger.TargetId, StringComparison.Ordinal) &&
               progress.Advance(1);
    }
}

public sealed class ObjectiveHandlerRegistry
{
    private readonly Dictionary<string, IObjectiveHandler> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public ObjectiveHandlerRegistry Register(IObjectiveHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _handlers[handler.ObjectiveType] = handler;
        return this;
    }

    public IObjectiveHandler? Get(string objectiveType) =>
        _handlers.TryGetValue(objectiveType, out var handler) ? handler : null;

    /// <summary>One handler per <c>objective_type</c> of the schema; the positional ones read <paramref name="goals"/>.</summary>
    public static ObjectiveHandlerRegistry CreateDefault(ObjectiveGoals goals)
    {
        ArgumentNullException.ThrowIfNull(goals);
        return new ObjectiveHandlerRegistry()
            .Register(new TargetCountObjectiveHandler("talk"))
            .Register(new TargetCountObjectiveHandler("choose_class"))
            .Register(new TargetCountObjectiveHandler("eliminate"))
            .Register(new TargetCountObjectiveHandler("collect"))
            .Register(new StealthObjectiveHandler(goals))
            .Register(new ReachObjectiveHandler(goals))
            .Register(new PuzzleObjectiveHandler(goals))
            .Register(new EscortObjectiveHandler(goals))
            .Register(new DefenseObjectiveHandler())
            .Register(new TargetCountObjectiveHandler("boss"));
    }
}
