namespace AmazoniaSombria.Client.Rendering.Water;

/// <summary>
/// Turns variable frame time into whole fixed simulation steps (R7-05): time is added from <c>Update</c>, and each
/// drawn frame consumes the whole steps owed, at most <see cref="MaxStepsPerFrame"/>. Time owed beyond the cap is
/// dropped instead of carried, so a long stall never turns into a burst of catch-up steps.
/// </summary>
public sealed class FixedStepAccumulator
{
    private float _pendingSeconds;

    public FixedStepAccumulator(float stepSeconds, int maxStepsPerFrame)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(stepSeconds, 0f);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxStepsPerFrame, 1);
        StepSeconds = stepSeconds;
        MaxStepsPerFrame = maxStepsPerFrame;
    }

    /// <summary>Length of one step, in seconds.</summary>
    public float StepSeconds { get; }

    /// <summary>Most steps a single frame may run.</summary>
    public int MaxStepsPerFrame { get; }

    /// <summary>Time added but not yet consumed by a step, in seconds.</summary>
    public float PendingSeconds => _pendingSeconds;

    /// <summary>Adds elapsed time; negative or non-finite values are ignored.</summary>
    public void Add(float deltaSeconds)
    {
        if (float.IsFinite(deltaSeconds) && deltaSeconds > 0f)
            _pendingSeconds += deltaSeconds;
    }

    /// <summary>Returns how many whole steps to run now and removes their time from the account.</summary>
    public int ConsumeSteps()
    {
        int steps = (int)(_pendingSeconds / StepSeconds);
        if (steps > MaxStepsPerFrame)
        {
            steps = MaxStepsPerFrame;
            _pendingSeconds = _pendingSeconds % StepSeconds; // drop the backlog, keep the phase
            return steps;
        }

        _pendingSeconds -= steps * StepSeconds;
        return steps;
    }

    /// <summary>Forgets any owed time (e.g. after a teleport or a load).</summary>
    public void Reset() => _pendingSeconds = 0f;
}
