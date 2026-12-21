namespace AmazoniaSombria.Client.Scenes.Epilogue;

/// <summary>
/// Pure timing and card logic of the epilogue ("O Nascer de Kuaracy", GDD_ROTEIRO_MISSOES.md): three cards, the first two
/// advanced by the player, the third an automatic beat (a single pale spark blinks and goes out, the v2 hook) that ends
/// the scene. No graphics: <see cref="EpilogueScene"/> feeds it input and draws what it reports.
/// </summary>
public sealed class EpilogueTimeline
{
    public const int CardCount = 3;
    public const int FinalCardIndex = CardCount - 1;

    /// <summary>Fade from black when the scene opens.</summary>
    public const float FadeInSeconds = 1.4f;

    /// <summary>Fade to black when the scene ends or is skipped.</summary>
    public const float FadeOutSeconds = 1.2f;

    /// <summary>
    /// A press is ignored for this long after a card appears: the scene opens while the player may still be clicking or
    /// tapping at the fight that just ended, and that must not skip a card unseen.
    /// </summary>
    public const float InputGraceSeconds = 0.6f;

    /// <summary>On the final card: darkness before the spark, how long it blinks (~0.5 s), and the silence after it.</summary>
    public const float SparkDelaySeconds = 1.6f;
    public const float SparkSeconds = 0.5f;
    public const float AfterSparkSeconds = 1.4f;

    /// <summary>Longer hold after the spark when the post-credits sequel teaser line is shown.</summary>
    public const float PostCreditsAfterSparkSeconds = 4.6f;

    private readonly int _endCardIndex;
    private readonly bool _showPostCreditsTeaser;
    private float _fadeOutProgress;

    public EpilogueTimeline(int startCard = 0, int endCard = FinalCardIndex, bool showPostCreditsTeaser = false)
    {
        _endCardIndex = Math.Clamp(endCard, 0, FinalCardIndex);
        CardIndex = Math.Clamp(startCard, 0, _endCardIndex);
        _showPostCreditsTeaser = showPostCreditsTeaser;
    }

    public int CardIndex { get; private set; }

    /// <summary>Seconds since the current card appeared.</summary>
    public float CardElapsed { get; private set; }

    /// <summary>Seconds since the scene opened (drives the opening fade).</summary>
    public float TotalElapsed { get; private set; }

    /// <summary>True once the exit fade started (end of the final card, or a skip).</summary>
    public bool IsLeaving { get; private set; }

    /// <summary>True when the exit fade finished: the scene hands control back.</summary>
    public bool IsComplete { get; private set; }

    public bool IsFinalCard => CardIndex == FinalCardIndex;

    /// <summary>The final card carries no narration caption: only the spark (and optional post-credits teaser).</summary>
    public bool HasCaption => !IsFinalCard;

    /// <summary>Fade alpha [0, 1] of the post-credits sequel teaser line after the spark goes out.</summary>
    public float PostCreditsTeaserAlpha
    {
        get
        {
            if (!_showPostCreditsTeaser || !IsFinalCard)
                return 0f;
            float sinceSpark = CardElapsed - (SparkDelaySeconds + SparkSeconds);
            return sinceSpark <= 0f ? 0f : Math.Clamp(sinceSpark / 1.0f, 0f, 1f);
        }
    }

    /// <summary>Black overlay over the scene: 1 at the start, 0 once faded in; rises to 1 again while leaving.</summary>
    public float BlackOverlay =>
        IsLeaving ? Math.Max(_fadeOutProgress, FadeInOverlay) : FadeInOverlay;

    private float FadeInOverlay => 1f - Math.Clamp(TotalElapsed / FadeInSeconds, 0f, 1f);

    /// <summary>The hint is shown while the player can still act: not on the silent final card, not while leaving.</summary>
    public bool ShowsHint => HasCaption && !IsLeaving;

    /// <summary>Brightness of the spark in [0, 1] for the current card time: zero except for its one blink on the final card.</summary>
    public float SparkIntensity => IsFinalCard ? SparkAt(CardElapsed) : 0f;

    /// <summary>Spark curve: dark until <see cref="SparkDelaySeconds"/>, a quick rise and a slower fall over <see cref="SparkSeconds"/>, dark again.</summary>
    public static float SparkAt(float cardElapsed)
    {
        float u = (cardElapsed - SparkDelaySeconds) / SparkSeconds;
        if (u <= 0f || u >= 1f)
            return 0f;
        // Peaks at a third of the blink: it flares and dies rather than swelling symmetrically.
        float shaped = u < 0.33f ? u / 0.33f : 1f - (u - 0.33f) / 0.67f;
        return shaped * shaped * (3f - 2f * shaped);
    }

    /// <summary>Advances time and applies this frame's presses: <paramref name="advance"/> (confirm or click), <paramref name="skip"/> (cancel: jumps to the final card, so the spark always plays).</summary>
    public void Update(float dt, bool advance, bool skip)
    {
        if (IsComplete)
            return;

        TotalElapsed += dt;
        CardElapsed += dt;

        if (IsLeaving)
        {
            _fadeOutProgress = Math.Min(1f, _fadeOutProgress + dt / FadeOutSeconds);
            IsComplete = _fadeOutProgress >= 1f;
            return;
        }

        float afterSpark = _showPostCreditsTeaser ? PostCreditsAfterSparkSeconds : AfterSparkSeconds;
        if (IsFinalCard && CardElapsed >= SparkDelaySeconds + SparkSeconds + afterSpark)
        {
            BeginLeaving();
            return;
        }

        if (CardElapsed < InputGraceSeconds)
            return;

        if (skip)
        {
            if (_endCardIndex < FinalCardIndex)
            {
                BeginLeaving();
            }
            else if (!IsFinalCard)
            {
                // Skipping goes straight to the final card: the spark (the v2 hook) always plays (O-5).
                CardIndex = FinalCardIndex;
                CardElapsed = 0f;
            }
            else if (CardElapsed >= SparkDelaySeconds + SparkSeconds)
            {
                BeginLeaving();
            }
        }
        else if (advance)
        {
            if (CardIndex < _endCardIndex)
            {
                CardIndex++;
                CardElapsed = 0f;
            }
            else if (!IsFinalCard || CardElapsed >= SparkDelaySeconds + SparkSeconds)
            {
                // The hook is never skipped past: a press on the last card only counts once the spark went out.
                BeginLeaving();
            }
        }
    }

    private void BeginLeaving() => IsLeaving = true;
}
