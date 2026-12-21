using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Progression;

namespace AmazoniaSombria.Core.Missions;

/// <summary>
/// Answers "how much of this objective does the session already satisfy?". Objectives normally advance on events,
/// and an event that arrives before its objective is current is ignored; without this check a player who acts out
/// of order (chooses a path at the Totem before the talk step, picks up mission items early) would leave the
/// objective waiting forever for an event that already happened. <see cref="MissionRunner"/> asks the probe every
/// time an objective becomes current and after a save is restored.
/// </summary>
public interface IObjectiveStateProbe
{
    /// <summary>
    /// The count already satisfied for <paramref name="objective"/>, or <see langword="null"/> when the objective
    /// type is purely event-driven (talk, eliminate, escort...) and has no persistent state to inspect.
    /// </summary>
    int? GetSatisfiedCount(MissionObjectiveDefinition objective);
}

/// <summary>State-based objective checks backed by the player's progression and bag.</summary>
public sealed class SessionObjectiveStateProbe : IObjectiveStateProbe
{
    private readonly PlayerProgressionState _progression;
    private readonly Bag _bag;

    public SessionObjectiveStateProbe(PlayerProgressionState progression, Bag bag)
    {
        _progression = progression ?? throw new ArgumentNullException(nameof(progression));
        _bag = bag ?? throw new ArgumentNullException(nameof(bag));
    }

    public int? GetSatisfiedCount(MissionObjectiveDefinition objective)
    {
        ArgumentNullException.ThrowIfNull(objective);

        if (string.Equals(objective.ObjectiveType, "choose_class", StringComparison.OrdinalIgnoreCase))
        {
            bool hasClass = !string.IsNullOrEmpty(_progression.ClassId) &&
                (string.IsNullOrEmpty(objective.TargetId) ||
                 string.Equals(objective.TargetId, _progression.ClassId, StringComparison.Ordinal));
            return hasClass ? objective.RequiredCount : 0;
        }

        if (string.Equals(objective.ObjectiveType, "collect", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(objective.TargetId))
        {
            return _bag.CountOf(objective.TargetId);
        }

        return null;
    }
}
