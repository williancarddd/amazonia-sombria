namespace AmazoniaSombria.Client.Scenes.Epilogue;

/// <summary>
/// Pure timing and scrolling logic of the final credits screen (no graphics device needed).
/// Scrolls upward until all lines have cleared the top of the viewport, then fades out.
/// Holding confirm/click accelerates the scroll; pressing cancel after the grace period skips to fade-out.
/// </summary>
public sealed class CreditsTimeline
{
    public const float FadeInSeconds = 1.2f;
    public const float FadeOutSeconds = 1.2f;
    public const float InputGraceSeconds = 0.6f;
    public const float ScrollSpeedPxPerSec = 54f;
    public const float FastScrollMultiplier = 3.2f;

    private float _fadeOutProgress;

    public float TotalElapsed { get; private set; }
    public float ScrollOffsetPx { get; private set; }
    public bool IsLeaving { get; private set; }
    public bool IsComplete { get; private set; }

    public float BlackOverlay =>
        IsLeaving ? Math.Max(_fadeOutProgress, FadeInOverlay) : FadeInOverlay;

    private float FadeInOverlay => 1f - Math.Clamp(TotalElapsed / FadeInSeconds, 0f, 1f);

    public bool ShowsHint => !IsLeaving;

    /// <summary>
    /// Advances time and scroll offset. <paramref name="maxScrollPx"/> is the total distance needed for the last
    /// line to exit the top of the screen.
    /// </summary>
    public void Update(float dt, float maxScrollPx, bool fastForward, bool skip)
    {
        if (IsComplete)
            return;

        TotalElapsed += dt;

        if (IsLeaving)
        {
            _fadeOutProgress = Math.Min(1f, _fadeOutProgress + dt / FadeOutSeconds);
            IsComplete = _fadeOutProgress >= 1f;
            return;
        }

        if (skip && TotalElapsed >= InputGraceSeconds)
        {
            IsLeaving = true;
            return;
        }

        float speed = fastForward ? ScrollSpeedPxPerSec * FastScrollMultiplier : ScrollSpeedPxPerSec;
        ScrollOffsetPx += dt * speed;

        if (maxScrollPx > 0f && ScrollOffsetPx >= maxScrollPx)
            IsLeaving = true;
    }
}
