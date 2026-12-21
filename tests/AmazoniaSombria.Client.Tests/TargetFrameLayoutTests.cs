using AmazoniaSombria.Client.UI.Hud;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

public sealed class TargetFrameLayoutTests
{
    [Fact]
    public void Compact_layout_places_portrait_left_and_bars_stacked_inside_card()
    {
        var layout = TargetFrameLayout.Compute(hasBadges: false, badgeCount: 0);

        Assert.True(layout.Card.Contains(layout.Portrait));
        Assert.True(layout.Card.Contains(layout.VitalityBar));
        Assert.True(layout.Card.Contains(layout.SapBar));
        Assert.True(layout.VitalityBar.X > layout.Portrait.Right);
        Assert.True(layout.SapBar.X == layout.VitalityBar.X);
        Assert.True(layout.SapBar.Y > layout.VitalityBar.Bottom);
        Assert.False(layout.VitalityBar.Intersects(layout.SapBar));
        Assert.True(layout.StatusBadgesTopY > layout.Card.Bottom);
    }

    [Fact]
    public void Badges_expand_card_height_and_push_status_badges_below()
    {
        var compact = TargetFrameLayout.Compute(hasBadges: false, badgeCount: 0);
        var oneRow = TargetFrameLayout.Compute(hasBadges: true, badgeCount: 4);
        var twoRows = TargetFrameLayout.Compute(hasBadges: true, badgeCount: TargetFrameLayout.BadgesPerRow + 2);

        Assert.True(oneRow.Card.Height > compact.Card.Height);
        Assert.True(twoRows.Card.Height > oneRow.Card.Height);
        Assert.True(oneRow.Card.Contains(oneRow.BadgeRect(0)));
        Assert.True(oneRow.Card.Contains(oneRow.BadgeRect(3)));
        Assert.True(twoRows.Card.Contains(twoRows.BadgeRect(TargetFrameLayout.BadgesPerRow + 1)));
        Assert.True(twoRows.StatusBadgesTopY > twoRows.Card.Bottom);
    }
}
