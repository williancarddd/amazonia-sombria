using AmazoniaSombria.Client.Scenes.Epilogue;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>The epilogue's card sequence, press grace, skip and final spark (no graphics device needed).</summary>
public sealed class EpilogueTimelineTests
{
    private const float Step = 0.05f;

    private static void Run(EpilogueTimeline t, float seconds, bool advance = false, bool skip = false)
    {
        for (float elapsed = 0f; elapsed < seconds - 0.001f; elapsed += Step)
            t.Update(Step, advance && elapsed < Step, skip && elapsed < Step);
    }

    private static void Press(EpilogueTimeline t, bool skip = false) => t.Update(Step, advance: !skip, skip: skip);

    [Fact]
    public void Three_cards_in_order_and_only_the_first_two_have_a_caption()
    {
        var t = new EpilogueTimeline();
        Assert.Equal(0, t.CardIndex);
        Assert.True(t.HasCaption);

        Run(t, EpilogueTimeline.InputGraceSeconds + Step);
        Press(t);
        Assert.Equal(1, t.CardIndex);
        Assert.True(t.HasCaption);
        Assert.Equal(0f, t.CardElapsed, 1);

        Run(t, EpilogueTimeline.InputGraceSeconds + Step);
        Press(t);
        Assert.Equal(2, t.CardIndex);
        Assert.False(t.HasCaption);
        Assert.False(t.ShowsHint);
    }

    [Fact]
    public void A_press_in_the_first_moments_of_a_card_never_skips_it()
    {
        var t = new EpilogueTimeline();

        Press(t); // the click that ended the fight lands as the scene opens
        Run(t, EpilogueTimeline.InputGraceSeconds * 0.5f, advance: true);

        Assert.Equal(0, t.CardIndex);
        Assert.False(t.IsLeaving);
    }

    [Fact]
    public void Cancel_jumps_to_the_spark_card_and_the_scene_then_ends_after_the_spark()
    {
        var t = new EpilogueTimeline();
        Run(t, EpilogueTimeline.InputGraceSeconds + Step);

        Press(t, skip: true);
        Assert.True(t.IsFinalCard, $"card={t.CardIndex} elapsed={t.CardElapsed:R} leaving={t.IsLeaving}");
        Assert.False(t.IsLeaving);

        // The spark always plays (O-5): a second skip before it went out is ignored.
        Run(t, EpilogueTimeline.InputGraceSeconds + Step);
        Press(t, skip: true);
        Assert.False(t.IsLeaving);

        float peak = 0f;
        for (float e = 0f; e < EpilogueTimeline.SparkDelaySeconds + EpilogueTimeline.SparkSeconds && !t.IsLeaving; e += Step)
        {
            t.Update(Step, advance: false, skip: false);
            peak = Math.Max(peak, t.SparkIntensity);
        }
        Assert.True(peak > 0.9f);

        Press(t, skip: true); // the spark is out: now a skip counts
        Assert.True(t.IsLeaving);
        Assert.False(t.IsComplete);
        Assert.False(t.ShowsHint);

        Run(t, EpilogueTimeline.FadeOutSeconds + Step);
        Assert.True(t.IsComplete);
        Assert.Equal(1f, t.BlackOverlay, 2);
    }

    [Fact]
    public void The_scene_fades_in_from_black_when_it_opens()
    {
        var t = new EpilogueTimeline();
        Assert.Equal(1f, t.BlackOverlay, 2);

        Run(t, EpilogueTimeline.FadeInSeconds + Step);
        Assert.Equal(0f, t.BlackOverlay, 2);
    }

    [Fact]
    public void The_spark_blinks_once_for_half_a_second_and_goes_out()
    {
        Assert.Equal(0f, EpilogueTimeline.SparkAt(0f));
        Assert.Equal(0f, EpilogueTimeline.SparkAt(EpilogueTimeline.SparkDelaySeconds - 0.01f));
        Assert.Equal(0f, EpilogueTimeline.SparkAt(EpilogueTimeline.SparkDelaySeconds + EpilogueTimeline.SparkSeconds + 0.01f));

        float peak = 0f;
        int lit = 0;
        const int samples = 500;
        for (int i = 0; i < samples; i++)
        {
            float v = EpilogueTimeline.SparkAt(EpilogueTimeline.SparkDelaySeconds + EpilogueTimeline.SparkSeconds * i / samples);
            Assert.InRange(v, 0f, 1f);
            peak = Math.Max(peak, v);
            if (v > 0.02f)
                lit++;
        }
        Assert.True(peak > 0.95f);
        Assert.InRange(EpilogueTimeline.SparkSeconds, 0.4f, 0.6f);
        Assert.True(lit < samples); // it flares and dies, it does not stay lit
    }

    [Fact]
    public void The_final_card_plays_its_spark_then_leaves_on_its_own()
    {
        var t = new EpilogueTimeline(startCard: 2);
        Assert.True(t.IsFinalCard);
        Assert.Equal(0f, t.SparkIntensity);

        Run(t, EpilogueTimeline.SparkDelaySeconds + EpilogueTimeline.SparkSeconds * 0.33f + 0.001f);
        Assert.True(t.SparkIntensity > 0.9f);

        Run(t, EpilogueTimeline.SparkSeconds + EpilogueTimeline.AfterSparkSeconds);
        Assert.True(t.IsLeaving);
        Run(t, EpilogueTimeline.FadeOutSeconds + Step);
        Assert.True(t.IsComplete);
    }

    [Fact]
    public void A_press_on_the_final_card_waits_for_the_spark_to_go_out()
    {
        var t = new EpilogueTimeline(startCard: 2);
        Run(t, EpilogueTimeline.SparkDelaySeconds, advance: false);

        Press(t); // mid-spark: ignored
        Assert.False(t.IsLeaving);

        Run(t, EpilogueTimeline.SparkSeconds + Step);
        Press(t); // spark already out: leaves at once instead of waiting for the silence
        Assert.True(t.IsLeaving);
    }

    [Fact]
    public void The_start_card_is_clamped()
    {
        Assert.Equal(0, new EpilogueTimeline(-3).CardIndex);
        Assert.Equal(2, new EpilogueTimeline(99).CardIndex);
    }

    [Fact]
    public void A_completed_timeline_ignores_further_input()
    {
        var t = new EpilogueTimeline(EpilogueTimeline.FinalCardIndex);
        Run(t, EpilogueTimeline.SparkDelaySeconds + EpilogueTimeline.SparkSeconds + EpilogueTimeline.AfterSparkSeconds + Step);
        Run(t, EpilogueTimeline.FadeOutSeconds + Step);
        Assert.True(t.IsComplete);

        float total = t.TotalElapsed;
        Press(t);
        Assert.Equal(total, t.TotalElapsed);
    }
}
