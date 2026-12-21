namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>What a tier row of the Raízes do Caminho offers the player right now (drives the scroll on open).</summary>
public enum SkillTreeTierState
{
    /// <summary>Nothing unlocked and nothing the player can unlock now (Grau too high, no points, no root).</summary>
    Locked,

    /// <summary>A node of the row can be unlocked now.</summary>
    Available,

    /// <summary>A node of the row is unlocked.</summary>
    Chosen,
}

/// <summary>
/// Scroll state of the Raízes do Caminho tree (<see cref="SkillTreeScreenLayout.TreeViewport"/>): the target snaps to
/// whole tiers (<see cref="FirstTier"/>, clamped to the content) and <see cref="Position"/> eases towards it, so a wheel
/// notch or a W/S press moves one row smoothly. Drawing and hit-testing both read <see cref="Position"/>.
/// </summary>
public sealed class SkillTreeScroll
{
    /// <summary>Exponential approach rate of the ease (1/s): ~0.15 s to settle one tier.</summary>
    public const float EaseRatePerSecond = 18f;

    private const float SettleEpsilonTiers = 0.005f;

    public int TierCount { get; private set; }

    /// <summary>First visible tier the scroll is heading to (whole tiers).</summary>
    public int FirstTier { get; private set; }

    /// <summary>Current, eased scroll position in tiers (0 = root row at the top).</summary>
    public float Position { get; private set; }

    public bool CanScrollUp => FirstTier > 0;
    public bool CanScrollDown => FirstTier < SkillTreeScreenLayout.MaxFirstTier(TierCount);

    /// <summary>
    /// The tier to show when the screen opens: the first (lowest Grau) row with a node the player can unlock now, or
    /// else the last row with an unlocked node, or else the root row.
    /// </summary>
    public static int FocusTier(IReadOnlyList<SkillTreeTierState> tiers)
    {
        ArgumentNullException.ThrowIfNull(tiers);
        for (int i = 0; i < tiers.Count; i++)
        {
            if (tiers[i] == SkillTreeTierState.Available)
                return i;
        }
        for (int i = tiers.Count - 1; i >= 0; i--)
        {
            if (tiers[i] == SkillTreeTierState.Chosen)
                return i;
        }
        return 0;
    }

    /// <summary>Resets the scroll for a freshly opened tree so <paramref name="focusTier"/> is in view, without easing.</summary>
    public void Open(int tierCount, int focusTier)
    {
        TierCount = Math.Max(0, tierCount);
        FirstTier = SkillTreeScreenLayout.FirstTierShowing(focusTier, TierCount);
        Position = FirstTier;
    }

    /// <summary>Moves the target by <paramref name="tiers"/> rows (positive = down), clamped; false when it did not move.</summary>
    public bool ScrollBy(int tiers)
    {
        int next = SkillTreeScreenLayout.ClampFirstTier(FirstTier + tiers, TierCount);
        if (next == FirstTier)
            return false;
        FirstTier = next;
        return true;
    }

    /// <summary>Eases <see cref="Position"/> towards <see cref="FirstTier"/> by <paramref name="realDeltaSeconds"/>.</summary>
    public void Update(float realDeltaSeconds)
    {
        float target = FirstTier;
        if (MathF.Abs(target - Position) <= SettleEpsilonTiers)
        {
            Position = target;
            return;
        }

        float k = 1f - MathF.Exp(-EaseRatePerSecond * MathF.Max(0f, realDeltaSeconds));
        Position += (target - Position) * k;
        if (MathF.Abs(target - Position) <= SettleEpsilonTiers)
            Position = target;
    }
}
