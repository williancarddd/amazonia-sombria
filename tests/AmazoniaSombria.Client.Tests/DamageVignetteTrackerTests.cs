using AmazoniaSombria.Client.Presentation.Feedback;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

public sealed class DamageVignetteTrackerTests
{
    private const float Tolerance = 1e-4f;

    [Fact]
    public void Starts_at_zero()
    {
        var tracker = new DamageVignetteTracker();

        Assert.Equal(0f, tracker.Intensity);
    }

    [Fact]
    public void Hit_peaks_at_expected_intensity_and_holds_subtle_glow_before_fading()
    {
        var tracker = new DamageVignetteTracker();

        tracker.OnPlayerHit(isCritical: false);
        Assert.Equal(DamageVignetteTracker.NormalHitIntensity, tracker.Intensity, Tolerance);

        tracker.OnPlayerHit(isCritical: true);
        Assert.Equal(DamageVignetteTracker.CriticalHitIntensity, tracker.Intensity, Tolerance);

        // After the initial hit pulse decays, the recent-hit hold keeps a subtle glow.
        for (int i = 0; i < 10; i++)
            tracker.Update(0.1f, underAttack: false);

        float held = tracker.Intensity;
        Assert.InRange(held, 0.1f, DamageVignetteTracker.NormalHitIntensity);

        // Once the hold window expires without active attackers, the vignette fades completely out.
        for (int i = 0; i < 35; i++)
            tracker.Update(0.1f, underAttack: false);

        Assert.Equal(0f, tracker.Intensity, Tolerance);
    }

    [Fact]
    public void Under_attack_ramps_into_subtle_sustained_range_and_fades_when_clear()
    {
        var tracker = new DamageVignetteTracker();

        for (int i = 0; i < 10; i++)
            tracker.Update(0.1f, underAttack: true);

        float sustained = tracker.Intensity;
        Assert.InRange(
            sustained,
            DamageVignetteTracker.SustainedBaseIntensity - DamageVignetteTracker.SustainedPulseAmplitude - Tolerance,
            DamageVignetteTracker.SustainedBaseIntensity + DamageVignetteTracker.SustainedPulseAmplitude + Tolerance);
        Assert.True(sustained < DamageVignetteTracker.NormalHitIntensity);

        for (int i = 0; i < 20; i++)
            tracker.Update(0.1f, underAttack: false);

        Assert.Equal(0f, tracker.Intensity, Tolerance);
    }

    [Fact]
    public void Clear_resets_intensity_to_zero()
    {
        var tracker = new DamageVignetteTracker();
        tracker.OnPlayerHit(isCritical: true);
        tracker.Update(0.1f, underAttack: true);
        Assert.True(tracker.Intensity > 0f);

        tracker.Clear();

        Assert.Equal(0f, tracker.Intensity, Tolerance);
    }

    [Fact]
    public void Non_positive_dt_leaves_state_unchanged()
    {
        var tracker = new DamageVignetteTracker();
        tracker.OnPlayerHit(isCritical: false);
        float before = tracker.Intensity;

        tracker.Update(0f, underAttack: true);
        tracker.Update(-0.5f, underAttack: false);

        Assert.Equal(before, tracker.Intensity, Tolerance);
        Assert.False(float.IsNaN(tracker.Intensity));
    }
}
