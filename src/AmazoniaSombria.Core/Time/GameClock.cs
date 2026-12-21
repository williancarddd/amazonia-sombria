namespace AmazoniaSombria.Core.Time;

/// <summary>
/// Frame timing snapshot passed to scenes and presentation systems.
/// </summary>
public readonly record struct FrameTime(
    float RealDeltaSeconds,
    float FixedDeltaSeconds,
    int FixedSteps,
    float InterpolationAlpha,
    double SimulatedSeconds);

/// <summary>
/// Fixed-timestep accumulator (1/60s) with time scale and real-time hit-stop support.
/// </summary>
public sealed class GameClock
{
    public const float FixedDeltaSeconds = 1f / 60f;
    public const int MaxStepsPerFrame = 5;
    private const float MaxFrameDeltaSeconds = 0.25f;

    private double _accumulator;
    private double _hitStopRemaining;

    public float TimeScale { get; set; } = 1f;
    public double SimulatedSeconds { get; private set; }
    public float InterpolationAlpha => (float)(_accumulator / FixedDeltaSeconds);
    public bool IsHitStopped => _hitStopRemaining > 0.0;

    /// <summary>
    /// Freezes simulation for <paramref name="realSeconds"/> of real time (overlapping hit-stops take the max).
    /// </summary>
    public void HitStop(float realSeconds)
    {
        if (realSeconds > _hitStopRemaining)
            _hitStopRemaining = realSeconds;
    }

    public int Advance(float realFrameSeconds)
    {
        float clamped = Math.Clamp(realFrameSeconds, 0f, MaxFrameDeltaSeconds);

        if (_hitStopRemaining > 0.0)
        {
            _hitStopRemaining -= clamped;
            if (_hitStopRemaining <= 1e-6)
                _hitStopRemaining = 0.0;
            return 0;
        }

        float scale = MathF.Max(0f, TimeScale);
        _accumulator += clamped * scale;

        int steps = 0;
        while (_accumulator >= FixedDeltaSeconds && steps < MaxStepsPerFrame)
        {
            _accumulator -= FixedDeltaSeconds;
            SimulatedSeconds += FixedDeltaSeconds;
            steps++;
        }

        if (steps == MaxStepsPerFrame && _accumulator >= FixedDeltaSeconds)
            _accumulator %= FixedDeltaSeconds;

        return steps;
    }

    public FrameTime CreateFrameTime(float realFrameSeconds, int steps) =>
        new(realFrameSeconds, FixedDeltaSeconds, steps, InterpolationAlpha, SimulatedSeconds);
}
