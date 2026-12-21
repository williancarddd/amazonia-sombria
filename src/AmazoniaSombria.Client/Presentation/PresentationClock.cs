using AmazoniaSombria.Core.Time;

namespace AmazoniaSombria.Client.Presentation;

/// <summary>
/// The simulated time a frame shows (§6.1): views draw between the last two fixed steps, so the shown time is
/// <c>SimulatedSeconds + α·Δ</c>. Its per-frame delta grows smoothly with real time × σ, is zero while the clock is
/// hit-stopped (or σ is 0), and adds up to the simulated time, so presentation driven by it (sprite animation, ambient
/// VFX, fireflies) keeps moving on frames that run no step instead of stuttering in 1/60 s jumps on displays above 60 Hz
/// (W7 review). <c>GameClock</c> has no pause of its own: the pause menu and modals are the scene's, which keeps the
/// clock running but stops handing this delta to what must freeze.
/// </summary>
public sealed class PresentationClock
{
    /// <summary>Longest delta handed out for one frame, in seconds, so a stall is not one big jump (W7 review).</summary>
    public const float MaxDeltaSeconds = 0.1f;

    private double _shownSeconds = double.NaN;

    /// <summary>Advances to this frame and returns the shown-time delta in [0, <see cref="MaxDeltaSeconds"/>].</summary>
    public float Advance(in FrameTime time)
    {
        double shown = time.SimulatedSeconds + time.InterpolationAlpha * (double)time.FixedDeltaSeconds;
        float delta = double.IsNaN(_shownSeconds) ? 0f : (float)(shown - _shownSeconds);
        _shownSeconds = shown;
        return Math.Clamp(delta, 0f, MaxDeltaSeconds);
    }

    /// <summary>Forgets the last frame (a new session); the next <see cref="Advance"/> returns 0.</summary>
    public void Reset() => _shownSeconds = double.NaN;
}
