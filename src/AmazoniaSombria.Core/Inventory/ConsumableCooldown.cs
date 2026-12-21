namespace AmazoniaSombria.Core.Inventory;

/// <summary>
/// Shared cooldown between extract uses (V04, <c>extract_cooldown_s</c>): drinking one extract starts it, and no
/// extract can be drunk until it runs out, so gradual heals never stack in parallel (R-4). The HUD reads
/// <see cref="RemainingSeconds"/> and <see cref="Progress"/>.
/// </summary>
public sealed class ConsumableCooldown
{
    public float RemainingSeconds { get; private set; }

    /// <summary>Length of the cooldown that is (or last was) running.</summary>
    public float DurationSeconds { get; private set; }

    public bool IsReady => RemainingSeconds <= 0f;

    /// <summary>0 right after a drink, 1 when ready again.</summary>
    public float Progress => DurationSeconds > 0f ? 1f - RemainingSeconds / DurationSeconds : 1f;

    public void Start(float seconds)
    {
        DurationSeconds = MathF.Max(0f, seconds);
        RemainingSeconds = DurationSeconds;
    }

    public void Tick(float dt)
    {
        if (RemainingSeconds > 0f)
            RemainingSeconds = MathF.Max(0f, RemainingSeconds - dt);
    }

    public void Reset() => RemainingSeconds = 0f;
}
