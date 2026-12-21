using AmazoniaSombria.Client.Scenes.Epilogue;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>Credits scrolling, fast-forward, skip grace, and the post-credits sequel teaser timing.</summary>
public sealed class CreditsTimelineTests
{
    private const float Step = 0.05f;

    [Fact]
    public void Credits_ScrollsAndCompletesWhenMaxScrollReached()
    {
        var t = new CreditsTimeline();
        Assert.Equal(1f, t.BlackOverlay, 2);

        for (float e = 0f; e < 5f && !t.IsLeaving; e += Step)
            t.Update(Step, maxScrollPx: 120f, fastForward: false, skip: false);

        Assert.True(t.IsLeaving);
        Assert.False(t.ShowsHint);

        for (float e = 0f; e < CreditsTimeline.FadeOutSeconds + Step; e += Step)
            t.Update(Step, maxScrollPx: 120f, fastForward: false, skip: false);

        Assert.True(t.IsComplete);
        Assert.Equal(1f, t.BlackOverlay, 2);
    }

    [Fact]
    public void Credits_FastForwardScrollsFasterThanNormal()
    {
        var normal = new CreditsTimeline();
        var fast = new CreditsTimeline();

        normal.Update(1f, maxScrollPx: 1000f, fastForward: false, skip: false);
        fast.Update(1f, maxScrollPx: 1000f, fastForward: true, skip: false);

        Assert.True(fast.ScrollOffsetPx > normal.ScrollOffsetPx * 2.5f);
    }

    [Fact]
    public void Credits_SkipRespectsInputGrace()
    {
        var t = new CreditsTimeline();
        t.Update(CreditsTimeline.InputGraceSeconds * 0.5f, maxScrollPx: 1000f, fastForward: false, skip: true);
        Assert.False(t.IsLeaving);

        t.Update(CreditsTimeline.InputGraceSeconds, maxScrollPx: 1000f, fastForward: false, skip: true);
        Assert.True(t.IsLeaving);
    }

    [Fact]
    public void PostCreditsTeaser_FadesInOnlyAfterSparkGoesOut()
    {
        var t = new EpilogueTimeline(startCard: EpilogueTimeline.FinalCardIndex,
            endCard: EpilogueTimeline.FinalCardIndex, showPostCreditsTeaser: true);

        Assert.Equal(0f, t.PostCreditsTeaserAlpha);

        // Before and during the spark: teaser stays hidden.
        for (float e = 0f; e < EpilogueTimeline.SparkDelaySeconds + EpilogueTimeline.SparkSeconds * 0.5f; e += Step)
            t.Update(Step, advance: false, skip: false);
        Assert.Equal(0f, t.PostCreditsTeaserAlpha);

        // After the spark finishes: teaser fades in to full opacity.
        for (float e = 0f; e < EpilogueTimeline.SparkSeconds + 1.2f; e += Step)
            t.Update(Step, advance: false, skip: false);
        Assert.Equal(1f, t.PostCreditsTeaserAlpha, 2);
    }
}
