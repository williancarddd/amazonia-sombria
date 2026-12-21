using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Core.Time;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>Frame cap with VSync off and the smooth shown-time delta of the views (W7 review, §6.1).</summary>
public sealed class FramePacingTests
{
    private const long TicksPerSecond = 1_000_000; // a microsecond clock for the fake

    private const long SpinTicks = 20;

    private sealed class FakeClock
    {
        public long Now;
        public int Sleeps;
        public int Spins;
        public List<TimeSpan> SleepRequests { get; } = [];

        /// <summary>How much longer than asked the n-th sleep takes, in ticks (a little, by default).</summary>
        public Func<int, long> SleepOvershootTicks { get; init; } = _ => 50;

        public void Sleep(TimeSpan span)
        {
            SleepRequests.Add(span);
            Now += (long)(span.TotalSeconds * TicksPerSecond) + SleepOvershootTicks(Sleeps);
            Sleeps++;
        }

        public void Spin() { Spins++; Now += SpinTicks; }
    }

    private static (FrameLimiter Limiter, FakeClock Clock) CreateLimiter(int fps, FakeClock? clock = null)
    {
        clock ??= new FakeClock();
        var limiter = new FrameLimiter(fps, () => clock.Now, TicksPerSecond, clock.Sleep, clock.Spin) { Enabled = true };
        return (limiter, clock);
    }

    [Fact]
    public void Fast_frames_are_held_to_the_cap_on_average()
    {
        var (limiter, clock) = CreateLimiter(240);
        limiter.WaitForNextFrame(); // starts the grid
        long start = clock.Now;
        const int frames = 480;
        for (int i = 0; i < frames; i++)
        {
            clock.Now += 300; // a 0.3 ms frame: the GPU could run at 3000+ FPS
            limiter.WaitForNextFrame();
        }

        double seconds = (clock.Now - start) / (double)TicksPerSecond;
        Assert.InRange(frames / seconds, 238.0, 241.0);
        Assert.True(clock.Sleeps > 0, "the limiter should sleep while the deadline is far");
    }

    [Fact]
    public void A_slow_frame_is_not_delayed_and_a_stall_restarts_the_grid()
    {
        var (limiter, clock) = CreateLimiter(240);
        limiter.WaitForNextFrame();

        clock.Now += 10_000; // 10 ms: slower than the cap
        long before = clock.Now;
        limiter.WaitForNextFrame();
        Assert.Equal(before, clock.Now);

        // The next fast frame waits a normal period from the restarted grid, not a burst of catch-up frames.
        clock.Now += 100;
        limiter.WaitForNextFrame();
        Assert.InRange(clock.Now - before, 4000, 4400);
    }

    [Fact]
    public void The_wait_sleeps_in_whole_steps_and_spins_only_the_last_stretch()
    {
        // R2-E review S2: the old plan slept once and spun ~1.5-2.5 ms of every 4.2 ms frame (40-60 % of a core).
        var (limiter, clock) = CreateLimiter(240);
        limiter.WaitForNextFrame();
        for (int i = 0; i < 60; i++) // the overshoot estimate learns the 50 us wakes of this clock
        {
            clock.Now += 300;
            limiter.WaitForNextFrame();
        }
        Assert.InRange(limiter.SleepOvershootSeconds, 49e-6, 60e-6);

        int spinsBefore = clock.Spins;
        long start = clock.Now;
        const int frames = 240;
        int worstSpins = 0;
        for (int i = 0; i < frames; i++)
        {
            clock.Now += 300;
            int before = clock.Spins;
            limiter.WaitForNextFrame();
            worstSpins = Math.Max(worstSpins, clock.Spins - before);
        }

        Assert.All(clock.SleepRequests, span => Assert.Equal(FrameLimiter.SleepStep, span));
        // The spin covers at most one sleep step plus the measured overshoot and the wake margin.
        double bound = FrameLimiter.SleepStep.TotalSeconds + limiter.SleepOvershootSeconds + FrameLimiter.WakeMarginSeconds;
        Assert.True(worstSpins * SpinTicks / (double)TicksPerSecond <= bound + SpinTicks / (double)TicksPerSecond,
            $"spun {worstSpins * SpinTicks} us in one frame");
        double spinShare = (clock.Spins - spinsBefore) * SpinTicks / (double)(clock.Now - start);
        Assert.True(spinShare < 0.25, $"spinning {spinShare:P0} of the time");
        Assert.InRange(frames / ((clock.Now - start) / (double)TicksPerSecond), 238.0, 241.0);
    }

    [Fact]
    public void A_preemption_spike_does_not_turn_the_limiter_into_a_busy_loop()
    {
        // One sleep is preempted for 6 ms; afterwards the 1.2 ms frames leave too little room under the raised estimate,
        // so it decays on the frames that cannot sleep until sleeping resumes.
        var clock = new FakeClock { SleepOvershootTicks = n => n == 40 ? 6_000 : 50 };
        var (limiter, _) = CreateLimiter(240, clock);
        limiter.WaitForNextFrame();
        int frame = 0;
        while (clock.Sleeps <= 40)
        {
            clock.Now += 1_200;
            limiter.WaitForNextFrame();
            Assert.True(++frame < 1_000, "the spike sleep never happened");
        }
        Assert.Equal(FrameLimiter.MaxSleepOvershootSeconds, limiter.SleepOvershootSeconds, 6);

        int sleepsAfterSpike = clock.Sleeps;
        for (int i = 0; i < 30; i++)
        {
            clock.Now += 1_200;
            limiter.WaitForNextFrame();
        }
        Assert.True(clock.Sleeps > sleepsAfterSpike + 10, "the limiter stopped sleeping after one late wake");
        Assert.True(limiter.SleepOvershootSeconds < 0.0005);
    }

    [Fact]
    public void A_disabled_limiter_never_waits()
    {
        var (limiter, clock) = CreateLimiter(240);
        limiter.Enabled = false;
        for (int i = 0; i < 10; i++)
        {
            clock.Now += 100;
            limiter.WaitForNextFrame();
        }
        Assert.Equal(1000, clock.Now);
        Assert.Equal(0, clock.Sleeps + clock.Spins);
    }

    [Theory]
    [InlineData(144f)]
    [InlineData(165f)]
    [InlineData(240f)]
    [InlineData(60f)]
    public void Shown_time_moves_every_frame_above_sixty_hertz_and_adds_up_to_the_simulation(float hz)
    {
        var clock = new GameClock();
        var shown = new PresentationClock();
        float frame = 1f / hz;
        double total = 0;
        int frames = (int)(hz * 2f);
        for (int i = 0; i < frames; i++)
        {
            int steps = clock.Advance(frame);
            float delta = shown.Advance(clock.CreateFrameTime(frame, steps));
            if (i > 0)
                Assert.InRange(delta, frame * 0.98f, frame * 1.02f); // no 0 / 1/60 s alternation
            total += delta;
        }

        double expected = clock.SimulatedSeconds + clock.InterpolationAlpha * GameClock.FixedDeltaSeconds - frame;
        Assert.InRange(total, expected - 1e-3, expected + 1e-3);
    }

    [Fact]
    public void Shown_time_stops_during_hit_stop_and_is_clamped_after_a_stall()
    {
        var clock = new GameClock();
        var shown = new PresentationClock();
        shown.Advance(clock.CreateFrameTime(0f, clock.Advance(0f)));

        clock.HitStop(0.05f);
        int steps = clock.Advance(1f / 144f);
        Assert.Equal(0f, shown.Advance(clock.CreateFrameTime(1f / 144f, steps)));

        // Whatever jump the shown time makes (a reload, a debug skip), one frame hands out at most the clamp.
        var jumped = new FrameTime(0.25f, GameClock.FixedDeltaSeconds, 5, 0.5f, clock.SimulatedSeconds + 3.0);
        Assert.Equal(PresentationClock.MaxDeltaSeconds, shown.Advance(jumped));

        shown.Reset();
        Assert.Equal(0f, shown.Advance(jumped));
    }

    [Fact]
    public void Directional_clip_names_are_built_once()
    {
        var resolver = new DirectionResolver();
        string first = resolver.ClipName("walk", 1, 8);
        string again = resolver.ClipName("walk", 1, 8);
        Assert.Equal("walk_se", first);
        Assert.Same(first, again);
        Assert.Equal("idle", resolver.ClipName("idle", 0, 1));
        Assert.Equal("run_n", resolver.ClipName("run", 2, 4));
    }
}
