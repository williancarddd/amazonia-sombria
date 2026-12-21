using System.Diagnostics;

namespace AmazoniaSombria.Client.Platform;

/// <summary>
/// Frame-rate cap for when VSync is off (W7 review): without it the variable-step loop (§6.1) would draw menus and
/// gameplay as fast as the GPU allows, heating the machine for frames nobody sees. Paces frames on a deadline grid of
/// <see cref="TargetFrameSeconds"/>. A frame that ran late by more than one period restarts the grid instead of bursting
/// to catch up. It only paces the host loop: <c>GameClock</c> stays the one simulation accumulator, and nothing here is
/// a gameplay timer (§4.4).
/// </summary>
/// <remarks>
/// <para>
/// Wait plan (R2-E review S2): <see cref="Thread.Sleep(TimeSpan)"/> only has whole-millisecond resolution, so the limiter
/// sleeps in steps of <see cref="SleepStep"/> while one more step, plus the overshoot measured on earlier sleeps and a
/// small margin, still ends before the deadline; the last stretch (about one step at most) is a yield/spin wait. The
/// overshoot estimate rises at once after a late wake and decays slowly, also on frames that could not sleep, so a
/// single preemption spike does not turn the limiter back into a busy loop.
/// </para>
/// <para>
/// Platform notes: on Windows a 1 ms sleep only lasts about 1 ms because SDL2 (MonoGame DesktopGL) raises the system
/// timer resolution with <c>timeBeginPeriod</c> at start-up (hint <c>SDL_TIMER_RESOLUTION</c>, default 1 ms); with the
/// default 15.6 ms timer every sleep would overshoot, the estimate would hit <see cref="MaxSleepOvershootSeconds"/> and
/// the cap would fall well below <see cref="DefaultMaxFramesPerSecond"/>. Linux and macOS sleeps are already about 1 ms.
/// A minimised or occluded window may be throttled further by the OS, the compositor or MonoGame's inactive sleep;
/// that is expected and harmless here.
/// </para>
/// </remarks>
public sealed class FrameLimiter
{
    /// <summary>Frame cap with VSync off, in frames per second: above common high-refresh displays, far below unbounded.</summary>
    public const int DefaultMaxFramesPerSecond = 240;

    /// <summary>One sleep request: the finest step <see cref="Thread.Sleep(TimeSpan)"/> honours.</summary>
    public static readonly TimeSpan SleepStep = TimeSpan.FromMilliseconds(1);

    /// <summary>Overshoot assumed before any sleep was measured (a 1 ms step may take up to 2 ms), in seconds.</summary>
    internal const double InitialSleepOvershootSeconds = 0.001;

    /// <summary>Ceiling of the overshoot estimate, in seconds, so one long preemption cannot stop the sleeping for good.</summary>
    internal const double MaxSleepOvershootSeconds = 0.002;

    /// <summary>Kept on top of the measured overshoot before the last sleep, in seconds: absorbs the jitter of a wake.</summary>
    internal const double WakeMarginSeconds = 0.0002;

    /// <summary>Share of the gap to a lower overshoot measurement the estimate closes per sleep.</summary>
    private const double OvershootDecayPerSleep = 1.0 / 8.0;

    /// <summary>Share of the estimate dropped per frame that could not sleep at all (so it probes again).</summary>
    private const double OvershootDecayPerIdleFrame = 1.0 / 32.0;

    private readonly Func<long> _timestamp;
    private readonly double _ticksPerSecond;
    private readonly Action<TimeSpan> _sleep;
    private readonly Action _spin;
    private readonly long _sleepStepTicks;
    private double _overshootTicks;
    private long _deadline;
    private bool _onGrid;
    private bool _enabled;

    /// <param name="maxFramesPerSecond">The cap, in frames per second.</param>
    /// <param name="timestamp">Monotonic clock in ticks (default <see cref="Stopwatch.GetTimestamp"/>).</param>
    /// <param name="ticksPerSecond">Ticks per second of <paramref name="timestamp"/> (default <see cref="Stopwatch.Frequency"/>).</param>
    /// <param name="sleep">Blocks the thread (default <see cref="Thread.Sleep(TimeSpan)"/>); always handed <see cref="SleepStep"/>; injectable for tests.</param>
    /// <param name="spin">One short wait of the last stretch (default: <see cref="Thread.Yield"/>, or a short
    /// <see cref="Thread.SpinWait(int)"/> when no other thread was ready); injectable for tests.</param>
    public FrameLimiter(
        int maxFramesPerSecond = DefaultMaxFramesPerSecond,
        Func<long>? timestamp = null,
        long ticksPerSecond = 0,
        Action<TimeSpan>? sleep = null,
        Action? spin = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFramesPerSecond, 1);
        TargetFrameSeconds = 1.0 / maxFramesPerSecond;
        _timestamp = timestamp ?? Stopwatch.GetTimestamp;
        _ticksPerSecond = ticksPerSecond > 0 ? ticksPerSecond : Stopwatch.Frequency;
        _sleep = sleep ?? Thread.Sleep;
        _spin = spin ?? YieldOrSpin;
        _sleepStepTicks = (long)(SleepStep.TotalSeconds * _ticksPerSecond);
        _overshootTicks = InitialSleepOvershootSeconds * _ticksPerSecond;
    }

    /// <summary>Shortest frame the limiter lets through, in seconds.</summary>
    public double TargetFrameSeconds { get; }

    /// <summary>How much longer than <see cref="SleepStep"/> a sleep is currently expected to take, in seconds.</summary>
    internal double SleepOvershootSeconds => _overshootTicks / _ticksPerSecond;

    /// <summary>On while VSync is off; off, every call returns at once (VSync already paces the frames).</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (value != _enabled)
                _onGrid = false;
            _enabled = value;
        }
    }

    /// <summary>Call once per frame, right after the frame is presented: waits until the next frame slot.</summary>
    public void WaitForNextFrame()
    {
        if (!_enabled)
            return;

        long period = (long)(TargetFrameSeconds * _ticksPerSecond);
        long now = _timestamp();
        if (!_onGrid || now - _deadline > period)
        {
            // First frame, or a stall longer than a whole period: start a fresh grid from now.
            _onGrid = true;
            _deadline = now + period;
            return;
        }

        bool slept = false;
        long margin = (long)(WakeMarginSeconds * _ticksPerSecond);
        while (_deadline - now > _sleepStepTicks + (long)_overshootTicks + margin)
        {
            _sleep(SleepStep);
            long woke = _timestamp();
            MeasureOvershoot(woke - now - _sleepStepTicks);
            now = woke;
            slept = true;
        }

        if (!slept)
            _overshootTicks -= _overshootTicks * OvershootDecayPerIdleFrame;

        while (_deadline - now > 0)
        {
            _spin();
            now = _timestamp();
        }

        _deadline += period;
    }

    /// <summary>Rises at once to a later wake, decays slowly toward earlier ones, clamped to [0, max].</summary>
    private void MeasureOvershoot(long overshootTicks)
    {
        double measured = Math.Clamp(overshootTicks, 0L, (long)(MaxSleepOvershootSeconds * _ticksPerSecond));
        _overshootTicks = measured > _overshootTicks
            ? measured
            : _overshootTicks + (measured - _overshootTicks) * OvershootDecayPerSleep;
    }

    private static void YieldOrSpin()
    {
        if (!Thread.Yield())
            Thread.SpinWait(32);
    }
}
