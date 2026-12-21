namespace AmazoniaSombria.Client.Input;

/// <summary>
/// Keeps one-shot presses that arrive on frames running no fixed step until a step consumes them (R4-02, §8.3).
/// A frame runs zero steps during hit-stop and, with the host loop no longer fixed (R6-01), on most frames of a
/// display faster than 60 Hz; without this a Jump or Dodge pressed on such a frame would be lost.
/// </summary>
public sealed class FixedStepInputBuffer
{
    private ulong _pendingPressed;

    /// <summary>True while a press is waiting for the next fixed step.</summary>
    public bool HasPending => _pendingPressed != 0;

    /// <summary>
    /// The frame the first fixed step should read. With no step this frame the presses are held back;
    /// otherwise held presses are merged into the frame and the buffer empties (the first step consumes them).
    /// </summary>
    public InputFrame ForFirstStep(in InputFrame frame, int fixedSteps)
    {
        if (fixedSteps <= 0)
        {
            _pendingPressed |= frame.PressedMask;
            return frame;
        }

        if (_pendingPressed == 0)
            return frame;

        var merged = frame with { PressedMask = frame.PressedMask | _pendingPressed };
        _pendingPressed = 0;
        return merged;
    }

    /// <summary>Drops held presses (pause, a modal or a scene change took the input away from the world).</summary>
    public void Clear() => _pendingPressed = 0;
}
