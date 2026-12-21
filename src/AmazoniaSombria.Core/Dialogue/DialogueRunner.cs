using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;

namespace AmazoniaSombria.Core.Dialogue;

/// <summary>
/// Pure-domain dialogue state machine that steps through dialogue_lines in LineOrder,
/// emits DialogueFinished, and unlocks journal clues when JournalEntryText is defined.
/// </summary>
public sealed class DialogueRunner
{
    private readonly HashSet<string> _discoveredClueDialogueIds = new(StringComparer.Ordinal);
    private readonly List<string> _journalEntries = new();

    private DialogueDefinition? _activeDialogue;
    private DialogueLineDefinition[] _orderedLines = [];
    private string?[] _lineVoiceCues = [];
    private int _currentIndex = -1;

    public bool IsActive => _activeDialogue is not null;

    /// <summary>
    /// How many dialogues this runner has started. It changes exactly when a dialogue opens (even the same dialogue
    /// replayed), so input handling can tell a freshly opened dialogue from one already on screen.
    /// </summary>
    public int StartCount { get; private set; }
    public DialogueDefinition? ActiveDialogue => _activeDialogue;
    public int CurrentIndex => _currentIndex;
    public IReadOnlyList<string> JournalEntries => _journalEntries;
    public IReadOnlyCollection<string> DiscoveredClueDialogueIds => _discoveredClueDialogueIds;

    public DialogueLineDefinition? CurrentLine =>
        _activeDialogue is not null && _currentIndex >= 0 && _currentIndex < _orderedLines.Length
            ? _orderedLines[_currentIndex]
            : null;

    public bool TryStart(string dialogueId, GameDataSet data, IEventBus? events = null)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (_activeDialogue is not null || !data.Dialogues.TryGetValue(dialogueId, out var dialogue))
            return false;

        if (dialogue.Lines.Count == 0)
            return false;

        _activeDialogue = dialogue;
        _orderedLines = dialogue.Lines.OrderBy(l => l.LineOrder).ToArray();
        _lineVoiceCues = _orderedLines.Select(line =>
        {
            if (!string.IsNullOrWhiteSpace(line.VoiceCueOverride))
                return line.VoiceCueOverride;
            return line.SpeakerNpcId is { } speakerId && data.Npcs.TryGetValue(speakerId, out var speaker)
                ? speaker.VoiceCue
                : null;
        }).ToArray();
        _currentIndex = 0;
        StartCount++;
        PublishCurrentLine(events);
        return true;
    }

    /// <summary>
    /// Advances to the next line. Returns true while dialogue remains active, false when finished.
    /// </summary>
    public bool Advance(IEventBus? events = null) => AdvanceCore(events, presentLines: true);

    private bool AdvanceCore(IEventBus? events, bool presentLines)
    {
        if (_activeDialogue is null)
            return false;

        if (_currentIndex + 1 < _orderedLines.Length)
        {
            _currentIndex++;
            if (presentLines)
                PublishCurrentLine(events);
            return true;
        }

        var finished = _activeDialogue;
        _activeDialogue = null;
        _orderedLines = [];
        _lineVoiceCues = [];
        _currentIndex = -1;

        if (!string.IsNullOrWhiteSpace(finished.JournalEntryText) &&
            _discoveredClueDialogueIds.Add(finished.Id))
        {
            _journalEntries.Add(finished.JournalEntryText);
            events?.Publish(new ClueDiscovered(finished.Id, finished.JournalEntryText));
        }

        events?.Publish(new DialogueFinished(finished.Id, finished.MissionId));
        return false;
    }

    /// <summary>
    /// The player closes the dialogue on screen (Esc). A one-shot boss scene (<see cref="DialogueDefinition.IsBossPhase"/>)
    /// cannot be replayed, so skipping it still finishes it: its journal clue is recorded and <c>DialogueFinished</c> is
    /// published. Any other dialogue is simply cancelled and can be read again.
    /// </summary>
    public void Dismiss(IEventBus? events = null)
    {
        if (_activeDialogue is { IsBossPhase: true })
        {
            while (AdvanceCore(events, presentLines: false))
            {
            }
            return;
        }

        Cancel();
    }

    public void Cancel()
    {
        _activeDialogue = null;
        _orderedLines = [];
        _lineVoiceCues = [];
        _currentIndex = -1;
    }

    private void PublishCurrentLine(IEventBus? events)
    {
        if (events is null || _activeDialogue is null || _currentIndex < 0 || _currentIndex >= _orderedLines.Length)
            return;

        DialogueLineDefinition line = _orderedLines[_currentIndex];
        events.Publish(new DialogueLinePresented(
            _activeDialogue.Id,
            line.SpeakerNpcId,
            _currentIndex < _lineVoiceCues.Length ? _lineVoiceCues[_currentIndex] : null));
    }

    /// <summary>
    /// Restores discovered clues from a save. The save keeps only which entries were found, so they come back in
    /// story order (<see cref="CompareStoryOrder"/>) rather than in the order the ids were stored.
    /// </summary>
    public void RestoreClues(IEnumerable<string> clueDialogueIds, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(clueDialogueIds);
        ArgumentNullException.ThrowIfNull(data);
        _discoveredClueDialogueIds.Clear();
        _journalEntries.Clear();

        var ordered = clueDialogueIds.Distinct(StringComparer.Ordinal).ToList();
        ordered.Sort((a, b) => CompareStoryOrder(a, b, data));
        foreach (string dlgId in ordered)
        {
            if (_discoveredClueDialogueIds.Add(dlgId) &&
                data.Dialogues.TryGetValue(dlgId, out var dlg) &&
                !string.IsNullOrWhiteSpace(dlg.JournalEntryText))
            {
                _journalEntries.Add(dlg.JournalEntryText);
            }
        }
    }

    /// <summary>
    /// Story order of two dialogues, from data only: their mission's <c>sequence_order</c>, then the beat within the
    /// mission (opening, then Fear Traces and other mid-mission lines, then closing), then the <c>step_order</c> of the
    /// objective that plays it, then the id. Dialogues without a mission (or unknown ids) come last.
    /// </summary>
    public static int CompareStoryOrder(string a, string b, GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var ka = StoryKey(a, data);
        var kb = StoryKey(b, data);
        int c = ka.Mission.CompareTo(kb.Mission);
        if (c == 0)
            c = ka.Beat.CompareTo(kb.Beat);
        if (c == 0)
            c = ka.Step.CompareTo(kb.Step);
        return c != 0 ? c : string.CompareOrdinal(a, b);
    }

    private static (int Mission, int Beat, int Step) StoryKey(string dialogueId, GameDataSet data)
    {
        if (!data.Dialogues.TryGetValue(dialogueId, out var dialogue) || dialogue.MissionId is null ||
            !data.Missions.TryGetValue(dialogue.MissionId, out var mission))
            return (int.MaxValue, int.MaxValue, int.MaxValue);

        int beat = dialogue.TriggerType switch
        {
            "mission_start" => 0,
            "mission_end" => 2,
            _ => 1,
        };
        int step = int.MaxValue;
        foreach (var objective in mission.Objectives)
        {
            if (string.Equals(objective.TargetId, dialogueId, StringComparison.Ordinal))
                step = Math.Min(step, objective.StepOrder);
        }
        return (mission.SequenceOrder, beat, step);
    }
}
