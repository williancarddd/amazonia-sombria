using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.UI.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// The Raízes do Caminho scroll (owner requirement on V61 package B): four tier rows visible at the cards' full size,
/// whole-tier snapping with a clamp, hit-testing in scrolled coordinates and the scroll chosen when the screen opens.
/// </summary>
public sealed class SkillTreeScrollTests
{
    /// <summary>Root + the seven even Graus 2..14.</summary>
    private const int TreeTiers = 8;

    private static SkillTreeScreenLayout LayoutFor(int screenWidth, int screenHeight)
    {
        var display = new DisplayService();
        display.UpdateFromViewport(new Viewport(0, 0, screenWidth, screenHeight));
        return SkillTreeScreenLayout.For(UiViewport.From(display));
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1200)]
    [InlineData(2560, 1080)]
    public void Exactly_four_tiers_are_visible_at_every_scroll_position(int screenWidth, int screenHeight)
    {
        var layout = LayoutFor(screenWidth, screenHeight);
        for (int first = 0; first <= SkillTreeScreenLayout.MaxFirstTier(TreeTiers); first++)
        {
            for (int tier = 0; tier < TreeTiers; tier++)
            {
                bool expected = tier >= first && tier < first + SkillTreeScreenLayout.VisibleTiers;
                Assert.True(expected == layout.IsTierFullyVisible(tier, first), $"first={first} tier={tier}");
                Assert.Equal(SkillTreeScreenLayout.NodeHeight, layout.Node(tier, "left", first).Height);
            }
        }
    }

    [Fact]
    public void Scroll_snaps_to_whole_tiers_and_clamps_to_the_content()
    {
        var scroll = new SkillTreeScroll();
        scroll.Open(TreeTiers, focusTier: 0);
        Assert.Equal(0, scroll.FirstTier);
        Assert.False(scroll.CanScrollUp);
        Assert.True(scroll.CanScrollDown);
        Assert.False(scroll.ScrollBy(-1));

        Assert.True(scroll.ScrollBy(10));
        Assert.Equal(TreeTiers - SkillTreeScreenLayout.VisibleTiers, scroll.FirstTier);
        Assert.False(scroll.CanScrollDown);
        Assert.False(scroll.ScrollBy(1));

        // The position eases towards the target and settles exactly on it.
        Assert.Equal(0f, scroll.Position);
        scroll.Update(1f / 60f);
        Assert.InRange(scroll.Position, 0.01f, scroll.FirstTier - 0.01f);
        for (int i = 0; i < 120; i++)
            scroll.Update(1f / 60f);
        Assert.Equal(scroll.FirstTier, scroll.Position);

        // A tree that fits never scrolls.
        var small = new SkillTreeScroll();
        small.Open(3, focusTier: 2);
        Assert.Equal(0, small.FirstTier);
        Assert.False(small.ScrollBy(1));
        Assert.Equal(0, SkillTreeScreenLayout.ClampFirstTier(-3, TreeTiers));
        Assert.Equal(4, SkillTreeScreenLayout.ClampFirstTier(9, TreeTiers));
    }

    [Fact]
    public void Nodes_hit_where_they_are_drawn_after_scrolling()
    {
        var layout = LayoutFor(1280, 720);
        const float scroll = 3f;

        // Grau 12 (tier 6) is on screen at scroll 3, at its scrolled rectangle.
        var drawn = layout.Node(6, "right", scroll);
        Assert.True(layout.HitsNode(drawn.Center, 6, "right", scroll));
        Assert.False(layout.HitsNode(drawn.Center, 6, "left", scroll));

        // Where the row would be without scrolling is not a hit (it lies below the viewport).
        var unscrolled = layout.Node(6, "right");
        Assert.False(layout.HitsNode(unscrolled.Center, 6, "right", scroll));

        // A row scrolled out above the viewport is never hit, even where its card would overlap the canvas header.
        var hidden = layout.Node(1, "left", scroll);
        Assert.False(layout.TreeViewport.Intersects(hidden));
        Assert.False(layout.HitsNode(hidden.Center, 1, "left", scroll));

        // Mid-ease (fractional position) the hit still follows the drawn rectangle.
        var easing = layout.Node(4, "left", 2.5f);
        Assert.True(layout.HitsNode(easing.Center, 4, "left", 2.5f));
    }

    [Fact]
    public void Opening_scrolls_to_the_next_choice_or_the_last_chosen_row()
    {
        // Grau 10 just reached with a point: rows 0..4 chosen, row 5 (Grau 10) available.
        SkillTreeTierState[] progressing =
        [
            SkillTreeTierState.Chosen, SkillTreeTierState.Chosen, SkillTreeTierState.Chosen, SkillTreeTierState.Chosen,
            SkillTreeTierState.Chosen, SkillTreeTierState.Available, SkillTreeTierState.Locked, SkillTreeTierState.Locked,
        ];
        Assert.Equal(5, SkillTreeScroll.FocusTier(progressing));
        var scroll = new SkillTreeScroll();
        scroll.Open(TreeTiers, SkillTreeScroll.FocusTier(progressing));
        Assert.Equal(scroll.FirstTier, scroll.Position); // no ease on open
        Assert.True(LayoutFor(1280, 720).IsTierFullyVisible(5, scroll.Position));

        // Saved points: the first (lowest Grau) available row wins and the rows above it stay in view.
        SkillTreeTierState[] saved =
        [
            SkillTreeTierState.Chosen, SkillTreeTierState.Available, SkillTreeTierState.Available, SkillTreeTierState.Available,
            SkillTreeTierState.Locked, SkillTreeTierState.Locked, SkillTreeTierState.Locked, SkillTreeTierState.Locked,
        ];
        Assert.Equal(1, SkillTreeScroll.FocusTier(saved));
        scroll.Open(TreeTiers, 1);
        Assert.Equal(0, scroll.FirstTier);

        // No point to spend: the last chosen row; nothing chosen at all: the root.
        SkillTreeTierState[] waiting =
        [
            SkillTreeTierState.Chosen, SkillTreeTierState.Chosen, SkillTreeTierState.Chosen, SkillTreeTierState.Chosen,
            SkillTreeTierState.Chosen, SkillTreeTierState.Chosen, SkillTreeTierState.Chosen, SkillTreeTierState.Locked,
        ];
        Assert.Equal(6, SkillTreeScroll.FocusTier(waiting));
        scroll.Open(TreeTiers, 6);
        Assert.Equal(3, scroll.FirstTier);
        Assert.Equal(0, SkillTreeScroll.FocusTier(new SkillTreeTierState[TreeTiers]));
    }
}
