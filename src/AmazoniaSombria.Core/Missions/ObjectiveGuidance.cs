using System.Text.Json;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Missions;

/// <summary>
/// What a mission's NPC says about an objective while it is current (§8.17), read once from the objective's
/// <c>world_behavior_json</c>:
/// <list type="bullet">
/// <item><c>"reminder_dialogue"</c>: the dialogue the NPC speaks when the player asks again mid-mission;</item>
/// <item><c>"reminder_on_start": true</c>: that dialogue also plays at once when the objective becomes current because
/// the previous one completed (GDD_ROTEIRO_MISSOES M1, "Diálogo Pós-Totem"), whatever completed it: its trigger or
/// a reconcile of an action done out of order (see <see cref="MissionRunner.TryTakeDueGuidance"/>).</item>
/// </list>
/// Replaces the old <c>dlg_remind_{objectiveId}</c> naming convention: the link is data, checked when the session
/// starts (the dialogue exists, has lines and belongs to the objective's mission).
/// </summary>
public sealed class ObjectiveGuidance
{
    private readonly Dictionary<string, (string DialogueId, bool OnStart)> _byObjective = new(StringComparer.Ordinal);

    public ObjectiveGuidance(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (var mission in data.Missions.Values)
        foreach (var objective in mission.Objectives)
        {
            if (string.IsNullOrWhiteSpace(objective.WorldBehaviorJson))
                continue;

            using var document = JsonDocument.Parse(objective.WorldBehaviorJson);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw Invalid(objective, "expected a world behavior object");

            bool hasReminder = root.TryGetProperty("reminder_dialogue", out var reminder);
            bool onStart = false;
            if (root.TryGetProperty("reminder_on_start", out var start))
            {
                onStart = start.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => throw Invalid(objective, "reminder_on_start must be true or false"),
                };
                if (!hasReminder)
                    throw Invalid(objective, "reminder_on_start needs a reminder_dialogue");
            }

            if (!hasReminder)
                continue;
            if (reminder.ValueKind != JsonValueKind.String || reminder.GetString() is not { Length: > 0 } dialogueId)
                throw Invalid(objective, "reminder_dialogue must be a dialogue id");
            if (!data.Dialogues.TryGetValue(dialogueId, out var dialogue) || dialogue.Lines.Count == 0)
                throw Invalid(objective, $"reminder dialogue '{dialogueId}' is missing or has no lines");
            if (!string.Equals(dialogue.MissionId, mission.Id, StringComparison.Ordinal))
                throw Invalid(objective, $"reminder dialogue '{dialogueId}' belongs to another mission");

            _byObjective.Add(objective.Id, (dialogueId, onStart));
        }
    }

    /// <summary>The dialogue that reminds the player of <paramref name="objectiveId"/>, or null when it has none.</summary>
    public string? ReminderOf(string? objectiveId) =>
        objectiveId is not null && _byObjective.TryGetValue(objectiveId, out var guidance) ? guidance.DialogueId : null;

    /// <summary>True when the reminder of <paramref name="objectiveId"/> also plays as soon as it becomes current.</summary>
    public bool PlaysOnStart(string? objectiveId) =>
        objectiveId is not null && _byObjective.TryGetValue(objectiveId, out var guidance) && guidance.OnStart;

    private static InvalidDataException Invalid(MissionObjectiveDefinition objective, string reason) =>
        new($"Invalid guidance for objective '{objective.Id}': {reason}.");
}
