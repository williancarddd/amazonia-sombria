using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

/// <summary>What the player's input does to the open dialogue this frame.</summary>
public enum DialogueInputAction : byte
{
    None,

    /// <summary>Show the next line, or finish the dialogue after its last line.</summary>
    Advance,

    /// <summary>Close the dialogue at once (Esc).</summary>
    Close,
}

/// <summary>
/// The input rule of the dialogue modal, owned by <see cref="RpgHudOverlay"/> (the one place that handles dialogue
/// input). Esc closes at once. Enter, Space (V52: MenuConfirm), the interact key and a click advance the line, except
/// during <c>dialogue_advance_grace_s</c> of real time after a dialogue opens, whatever opened it (an objective, a talk,
/// a Fear Trace): a Space pressed to jump, or an interact key pressed twice, never skips a line the player has not seen
/// (V63). Only fresh presses count, so a key held since before the dialogue opened never advances it either. The grace
/// restarts with every new dialogue (<see cref="DialogueRunner.StartCount"/>), not with every line.
/// </summary>
public sealed class DialogueInputGate
{
    /// <summary>
    /// Longest real step counted against the grace, in seconds, so one stalled frame (a portrait loading as the dialogue
    /// appears) never spends it at once.
    /// </summary>
    public const float MaxGraceStepSeconds = 0.1f;

    /// <summary>Float drift left after summing frame deltas; less than this counts as the grace being over.</summary>
    private const float GraceEndToleranceSeconds = 1e-5f;

    private int _seenStartCount = -1;
    private float _graceRemaining;

    public DialogueInputGate(float graceSeconds)
    {
        if (!float.IsFinite(graceSeconds) || graceSeconds < 0f)
            throw new ArgumentOutOfRangeException(nameof(graceSeconds), graceSeconds, "The dialogue advance grace must be a finite number of seconds >= 0.");
        GraceSeconds = graceSeconds;
    }

    /// <summary>The <c>dialogue_advance_grace_s</c> balance constant, read once (fail fast).</summary>
    public static DialogueInputGate FromData(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new DialogueInputGate(data.GetConstant(BalanceKeys.DialogueAdvanceGraceSeconds));
    }

    public float GraceSeconds { get; }

    /// <summary>True while advance presses are still held back for the dialogue on screen.</summary>
    public bool IsHoldingBack => _graceRemaining > 0f;

    /// <summary>The presses that advance a dialogue line once the grace is over.</summary>
    public static bool IsAdvancePress(in InputFrame input) =>
        input.IsPressed(GameAction.MenuConfirm) || input.IsPressed(GameAction.Interact) || input.IsPressed(GameAction.UiClick);

    /// <summary>
    /// Reads one frame of input for the open <paramref name="dialogue"/>. Call it on every frame the dialogue is shown,
    /// with that frame's real (unscaled, hit-stop free) delta: the first call for a newly opened dialogue starts the grace
    /// and, with a grace above 0, never advances.
    /// </summary>
    public DialogueInputAction Read(DialogueRunner dialogue, in InputFrame input, float realDeltaSeconds)
    {
        ArgumentNullException.ThrowIfNull(dialogue);

        if (dialogue.StartCount != _seenStartCount)
        {
            _seenStartCount = dialogue.StartCount;
            _graceRemaining = GraceSeconds;
        }
        else if (_graceRemaining > 0f)
        {
            float step = float.IsFinite(realDeltaSeconds) ? Math.Clamp(realDeltaSeconds, 0f, MaxGraceStepSeconds) : 0f;
            _graceRemaining -= step;
            if (_graceRemaining <= GraceEndToleranceSeconds)
                _graceRemaining = 0f;
        }

        if (input.IsPressed(GameAction.Cancel))
            return DialogueInputAction.Close;
        if (_graceRemaining > 0f || !IsAdvancePress(in input))
            return DialogueInputAction.None;
        return DialogueInputAction.Advance;
    }
}
