using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>
/// Tracks an active timed channeling interaction when gathering a world pickup item (excludes boss drops).
/// The duration is rolled randomly inside [<c>pickup_collect_min_s</c>, <c>pickup_collect_max_s</c>] when gathering starts
/// and cancels cleanly if the player moves away, acts, opens a modal, takes damage or dies.
/// </summary>
public sealed class PickupChannelState
{
    /// <summary>Maximum horizontal drift allowed before movement cancels the gathering channel.</summary>
    public const float MaxMoveDriftMeters = 0.38f;

    public bool IsActive { get; private set; }
    public string? PickupKey { get; private set; }
    public string? ItemId { get; private set; }
    public string? ItemDisplayName { get; private set; }
    public int Quantity { get; private set; }
    public Vector3 PlayerStartPosition { get; private set; }
    public float ElapsedSeconds { get; private set; }
    public float DurationSeconds { get; private set; }

    public float Progress => !IsActive || DurationSeconds <= 0f
        ? 0f
        : Math.Clamp(ElapsedSeconds / DurationSeconds, 0f, 1f);

    public float RemainingSeconds => !IsActive
        ? 0f
        : MathF.Max(0f, DurationSeconds - ElapsedSeconds);

    /// <summary>
    /// Begins gathering <paramref name="pickupKey"/> with a duration rolled from <paramref name="random01"/> in [0, 1]
    /// between <paramref name="minSeconds"/> and <paramref name="maxSeconds"/>.
    /// </summary>
    public void Start(
        string pickupKey,
        string itemId,
        string itemDisplayName,
        int quantity,
        Vector3 playerPosition,
        float minSeconds,
        float maxSeconds,
        double random01)
    {
        float lo = MathF.Max(0f, MathF.Min(minSeconds, maxSeconds));
        float hi = MathF.Max(lo, MathF.Max(minSeconds, maxSeconds));
        float t = (float)Math.Clamp(random01, 0.0, 1.0);

        IsActive = true;
        PickupKey = pickupKey;
        ItemId = itemId;
        ItemDisplayName = itemDisplayName;
        Quantity = Math.Max(1, quantity);
        PlayerStartPosition = playerPosition;
        ElapsedSeconds = 0f;
        DurationSeconds = lo + (hi - lo) * t;
    }

    /// <summary>Returns true if the player has moved horizontally beyond <see cref="MaxMoveDriftMeters"/>.</summary>
    public bool HasMovedOutOfPosition(Vector3 currentPlayerPosition)
    {
        if (!IsActive)
            return false;

        float dx = currentPlayerPosition.X - PlayerStartPosition.X;
        float dz = currentPlayerPosition.Z - PlayerStartPosition.Z;
        return dx * dx + dz * dz > MaxMoveDriftMeters * MaxMoveDriftMeters;
    }

    /// <summary>Advances the channel by <paramref name="dt"/>; returns true once the channel finishes.</summary>
    public bool Tick(float dt)
    {
        if (!IsActive)
            return false;

        if (dt > 0f)
            ElapsedSeconds += dt;

        return ElapsedSeconds >= DurationSeconds;
    }

    public void Cancel()
    {
        IsActive = false;
        PickupKey = null;
        ItemId = null;
        ItemDisplayName = null;
        Quantity = 0;
        PlayerStartPosition = Vector3.Zero;
        ElapsedSeconds = 0f;
        DurationSeconds = 0f;
    }
}
