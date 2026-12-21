using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.UI.Hud;
using AmazoniaSombria.Client.UI.Screens;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// R5-01: every modal derives its rectangles from the real UI size (DisplayService), and the overlay draws and
/// hit-tests through the same <see cref="ScreenLayouts"/> instance. These tests prove, on 16:9, 16:10 and 21:9
/// screens, that each panel is centred in the real viewport and that clicking the centre of any drawn element hits
/// that element (the draw rect is the hit rect).
/// </summary>
public sealed class HudLayoutTests
{
    public static TheoryData<int, int, float, float> Screens => new()
    {
        { 1280, 720, 1280f, 720f },
        { 1920, 1200, 1280f, 800f },
        { 2560, 1080, 1706.67f, 720f },
    };

    private static UiViewport ViewportFor(int screenWidth, int screenHeight)
    {
        var display = new DisplayService();
        display.UpdateFromViewport(new Viewport(0, 0, screenWidth, screenHeight));
        return UiViewport.From(display);
    }

    private static void AssertCentred(Rectangle panel, UiViewport viewport)
    {
        Assert.InRange(panel.Center.X, viewport.Width * 0.5f - 1f, viewport.Width * 0.5f + 1f);
        Assert.InRange(panel.Center.Y, viewport.Height * 0.5f - 1f, viewport.Height * 0.5f + 1f);
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Ui_size_follows_the_display(int screenWidth, int screenHeight, float uiWidth, float uiHeight)
    {
        var viewport = ViewportFor(screenWidth, screenHeight);

        Assert.Equal(uiWidth, viewport.Width, 1);
        Assert.Equal(uiHeight, viewport.Height, 1);
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Bornal_cells_slots_and_stage_hit_where_they_are_drawn(int screenWidth, int screenHeight, float uiWidth, float uiHeight)
    {
        _ = (uiWidth, uiHeight);
        var layouts = ScreenLayouts.For(ViewportFor(screenWidth, screenHeight));
        var bag = layouts.Bag;
        AssertCentred(bag.Panel, layouts.Viewport);

        for (int i = 0; i < BagScreenLayout.CellCount; i++)
        {
            var cell = bag.Cell(i);
            Assert.True(bag.Panel.Contains(cell));
            Assert.Equal(i, bag.HitTestCell(cell.Center));
            // The lower band of a cell, which used to select the row below on 16:10, belongs to the same cell.
            Assert.Equal(i, bag.HitTestCell(new Point(cell.Center.X, cell.Bottom - 1)));
        }

        foreach (var slot in new[] { EquipmentSlot.Weapon, EquipmentSlot.Outfit, EquipmentSlot.Talisman })
        {
            var card = bag.EquipmentCard(slot);
            Assert.True(bag.Panel.Contains(card));
            Assert.Equal(slot, bag.HitTestEquipment(card.Center));
            Assert.Equal(slot, bag.HitTestEquipment(new Point(card.Center.X, card.Bottom - 1)));
            Assert.Equal(-1, bag.HitTestCell(card.Center));
        }

        for (int i = 0; i < BagScreenLayout.AttributeCount; i++)
            Assert.Equal(i, bag.HitTestAttribute(bag.AttributeRow(i).Center));

        Assert.True(bag.Stage.Contains(bag.StageArrow(-1)) && bag.Stage.Contains(bag.StageArrow(+1)));
        Assert.Null(bag.HitTestEquipment(bag.Stage.Center));
        Assert.Equal(-1, bag.HitTestCell(bag.Stage.Center));
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Mission_board_list_fits_above_the_footer_hint(int screenWidth, int screenHeight, float uiWidth, float uiHeight)
    {
        _ = (uiWidth, uiHeight);
        var journal = ScreenLayouts.For(ViewportFor(screenWidth, screenHeight)).Journal;

        // The list and details pane share the content area; all seven visible rows must remain above the footer.
        int missionsBottom = journal.ContentTop + JournalScreenLayout.VisibleMissionRows * JournalScreenLayout.MissionRowStep;
        Assert.True(missionsBottom <= journal.ContentBottom,
            $"Mission rows end at {missionsBottom}, below the content boundary {journal.ContentBottom}.");
        Assert.True(journal.HintY > journal.ContentBottom);
    }

    [Fact]
    public void Bornal_on_16_10_no_longer_uses_the_1280x720_rectangles()
    {
        var wide = ScreenLayouts.For(ViewportFor(1920, 1200)).Bag;
        var reference = ScreenLayouts.For(ViewportFor(1280, 720)).Bag;

        // UiHeight 800: the panel is drawn 40 px lower than on 16:9, and the hit rects follow it.
        Assert.Equal(reference.Panel.Y + 40, wide.Panel.Y);
        var outfit = wide.EquipmentCard(EquipmentSlot.Outfit);
        Assert.Equal(EquipmentSlot.Outfit, wide.HitTestEquipment(new Point(outfit.Center.X, outfit.Bottom - 2)));
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void List_screens_and_pause_menu_hit_where_they_are_drawn(int screenWidth, int screenHeight, float uiWidth, float uiHeight)
    {
        _ = (uiWidth, uiHeight);
        var layouts = ScreenLayouts.For(ViewportFor(screenWidth, screenHeight));

        var shop = layouts.Shop;
        AssertCentred(shop.Panel, layouts.Viewport);
        Assert.True(shop.Panel.Contains(shop.BuyTab) && shop.Panel.Contains(shop.SellTab));
        Assert.True(shop.Panel.Contains(shop.CheckoutBar));
        Assert.True(shop.CheckoutBar.Contains(shop.ClearCartButton));
        Assert.True(shop.CheckoutBar.Contains(shop.BuyAllButton));
        Assert.False(shop.ClearCartButton.Intersects(shop.BuyAllButton));
        const int total = 20;
        foreach (int first in new[] { 0, 5, total - ShopScreenLayout.VisibleRows })
        {
            for (int v = 0; v < ShopScreenLayout.VisibleRows; v++)
            {
                var row = shop.Row(v);
                Assert.True(shop.Panel.Contains(row));
                Assert.False(row.Intersects(shop.CheckoutBar));
                Assert.True(row.Contains(shop.RowDecrementButton(v)));
                Assert.True(row.Contains(shop.RowIncrementButton(v)));
                Assert.False(shop.RowDecrementButton(v).Intersects(shop.RowIncrementButton(v)));
                Assert.Equal(first + v, shop.HitTestRow(row.Center, first, total));
                Assert.Equal(first + v, shop.HitTestRow(new Point(row.Center.X, row.Bottom - 1), first, total));
            }
        }

        var campfire = layouts.Campfire;
        for (int i = 0; i < CampfireScreenLayout.OptionCount; i++)
            Assert.Equal(i, campfire.HitTestRow(campfire.Row(i).Center));

        var ashRite = layouts.AshRite;
        for (int i = 0; i < 6; i++)
        {
            Assert.True(ashRite.Panel.Contains(ashRite.Row(i)));
            Assert.Equal(i, ashRite.HitTestRow(ashRite.Row(i).Center, 6));
        }

        var pause = layouts.Pause;
        AssertCentred(pause.Panel, layouts.Viewport);
        for (int i = 0; i < PauseMenuLayout.ButtonCount; i++)
        {
            Assert.True(pause.Panel.Contains(pause.Button(i)));
            Assert.Equal(i, pause.HitTestButton(pause.Button(i).Center));
            Assert.Equal(i, pause.HitTestButton(new Point(pause.Button(i).Center.X, pause.Button(i).Bottom - 1)));
        }

        var dialogue = layouts.Dialogue.Box;
        Assert.InRange(dialogue.Center.X, layouts.Viewport.Width * 0.5f - 1f, layouts.Viewport.Width * 0.5f + 1f);
        Assert.True(dialogue.Bottom <= layouts.Viewport.Height);
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void Skill_tree_and_totem_hit_where_they_are_drawn(int screenWidth, int screenHeight, float uiWidth, float uiHeight)
    {
        _ = (uiWidth, uiHeight);
        var layouts = ScreenLayouts.For(ViewportFor(screenWidth, screenHeight));

        var tree = layouts.SkillTree;
        AssertCentred(tree.Panel, layouts.Viewport);
        for (int i = 0; i < SkillTreeScreenLayout.AttributeCount; i++)
            Assert.Equal(i, tree.HitTestAttribute(tree.AttributeRow(i).Center));
        for (int i = 0; i < SkillTreeScreenLayout.GiftCapacity; i++)
        {
            Assert.True(tree.GiftsFrame.Contains(tree.GiftCell(i)));
            Assert.Equal(i, tree.HitTestGift(tree.GiftCell(i).Center, SkillTreeScreenLayout.GiftCapacity));
        }
        for (int i = 0; i < HotbarModel.SkillSlotCount; i++)
        {
            Assert.True(tree.Panel.Contains(tree.HotbarCell(i)));
            Assert.Equal(i, tree.HitTestHotbar(tree.HotbarCell(i).Center));
        }
        // V61 + owner: the tree scrolls inside its viewport, which shows exactly four tier rows at the cards' full size.
        Assert.True(layouts.Viewport.Bounds.Contains(tree.Panel), "The Raízes do Caminho panel leaves the screen.");
        Assert.True(tree.Canvas.Contains(tree.TreeViewport));
        Assert.True(tree.TreeViewport.Height >= SkillTreeScreenLayout.RequiredViewportHeight);
        Assert.True(tree.HotbarCell(0).Bottom < tree.FooterY && tree.Canvas.Bottom < tree.FooterY);
        for (int tier = 0; tier < SkillTreeScreenLayout.VisibleTiers; tier++)
        {
            foreach (string side in new[] { "left", "center", "right" })
            {
                var card = tree.Node(tier, side);
                Assert.True(tree.TreeViewport.Contains(card), $"Tier {tier} {side} node leaves the viewport.");
                Assert.Equal(new Point(SkillTreeScreenLayout.NodeWidth, SkillTreeScreenLayout.NodeHeight), card.Size);
            }

            var left = tree.Node(tier, "left");
            var right = tree.Node(tier, "right");
            var plate = tree.GradeLabel(tier);
            Assert.True(plate.Left > left.Right && plate.Right < right.Left, $"Tier {tier} Grau plate overlaps a card.");
            Assert.InRange(tree.RowCenterY(tier), left.Top, left.Bottom);
            if (tier > 0)
                Assert.False(tree.Node(tier - 1, "left").Intersects(left), $"Tier {tier} overlaps the row above.");
        }
        Assert.False(tree.IsTierFullyVisible(SkillTreeScreenLayout.VisibleTiers, 0f));
        Assert.True(tree.TreeViewport.Contains(tree.ScrollTrack));
        Assert.True(tree.TreeViewport.Contains(tree.ScrollUpArrow) && tree.TreeViewport.Contains(tree.ScrollDownArrow));
        Assert.False(tree.ScrollTrack.Intersects(tree.Node(0, "right")));
        var totem = layouts.Totem;
        AssertCentred(totem.Panel, layouts.Viewport);
        Assert.True(totem.Panel.Contains(totem.Tab(0)) && totem.Panel.Contains(totem.Tab(1)));
        Assert.False(totem.Tab(0).Intersects(totem.Tab(1)));
        for (int i = 0; i < 5; i++)
            Assert.True(totem.Panel.Contains(totem.ClassCard(i)));
        for (int r = 0; r < TotemScreenLayout.DemoRows; r++)
        {
            for (int c = 0; c < TotemScreenLayout.DemoColumns; c++)
                Assert.True(totem.Panel.Contains(totem.DemoButton(r, c)));
        }
        Assert.True(totem.EquipCard.Contains(totem.WeaponChip(2, 3)));
        Assert.True(totem.EquipCard.Contains(totem.OtherSlotChip(1)));
        Assert.True(totem.SkillsCard.Contains(totem.SkillChip(2, 3)));
        Assert.True(totem.Panel.Contains(totem.FooterAction));
        Assert.True(totem.Stage.Contains(totem.StageArrow(-1)) && totem.Stage.Contains(totem.StageArrow(+1)));
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void World_map_canvas_is_centred_and_its_backdrop_covers_the_screen(int screenWidth, int screenHeight, float uiWidth, float uiHeight)
    {
        _ = (uiWidth, uiHeight);
        var viewport = ViewportFor(screenWidth, screenHeight);
        var map = ScreenLayouts.For(viewport).WorldMap;

        // The dim/backdrop is drawn over Viewport.Bounds, not over the 1280x720 canvas.
        Assert.True(viewport.Bounds.Width >= viewport.Width && viewport.Bounds.Height >= viewport.Height);

        var canvasCenterOnScreen = new Point(
            WorldMapScreenLayout.CanvasWidth / 2 + map.CanvasOffset.X,
            WorldMapScreenLayout.CanvasHeight / 2 + map.CanvasOffset.Y);
        Assert.InRange(canvasCenterOnScreen.X, viewport.Width * 0.5f - 1f, viewport.Width * 0.5f + 1f);
        Assert.InRange(canvasCenterOnScreen.Y, viewport.Height * 0.5f - 1f, viewport.Height * 0.5f + 1f);

        // A click on the drawn travel button maps back onto it in canvas space.
        var button = WorldMapScreenLayout.TravelButton;
        var onScreen = new Point(button.Center.X + map.CanvasOffset.X, button.Center.Y + map.CanvasOffset.Y);
        Assert.True(button.Contains(map.ToCanvas(onScreen)));
    }

    [Fact]
    public void World_map_seasons_button_and_cards_fit_frame_without_overlap()
    {
        var frame = WorldMapScreenLayout.Frame;
        Assert.True(frame.Contains(WorldMapScreenLayout.SeasonsButton));
        Assert.True(WorldMapScreenLayout.SeasonsButton.Bottom <= WorldMapScreenLayout.DividerY);
        Assert.True(frame.Contains(WorldMapScreenLayout.SeasonCycleStrip));

        for (int i = 0; i < 4; i++)
        {
            var card = WorldMapScreenLayout.SeasonCard(i);
            Assert.True(frame.Contains(card));
            Assert.True(card.Top > WorldMapScreenLayout.DividerY);
            Assert.False(card.Intersects(WorldMapScreenLayout.SeasonCycleStrip));
            for (int j = i + 1; j < 4; j++)
                Assert.False(card.Intersects(WorldMapScreenLayout.SeasonCard(j)));
        }
    }

    [Fact]
    public void List_window_keeps_the_selection_visible_and_stays_in_range()
    {
        Assert.Equal(0, ListWindow.FollowSelection(0, 3, 8, 20));
        Assert.Equal(2, ListWindow.FollowSelection(0, 9, 8, 20));
        Assert.Equal(4, ListWindow.FollowSelection(6, 4, 8, 20));
        Assert.Equal(12, ListWindow.Scroll(10, 5, 8, 20));
        Assert.Equal(0, ListWindow.Scroll(1, -3, 8, 20));
        Assert.Equal(0, ListWindow.Clamp(5, 8, 3));
    }

    [Fact]
    public void Hotbar_model_uses_one_slot_count_that_fits_the_ability_hotbar()
    {
        Assert.Equal(7, HotbarModel.SkillSlotCount);
        Assert.True(HotbarModel.SkillSlotCount <= AbilitySetComponent.HotbarSize);
        Assert.Equal(HotbarModel.SkillSlotCount, HotbarModel.Cells.Count);
        Assert.All(HotbarModel.Cells, c => Assert.Equal(HotbarCellKind.Skill, c.Kind));
        Assert.Equal(0, HotbarModel.NextCycleSlot(-1, _ => false));
        Assert.Equal(2, HotbarModel.NextCycleSlot(-1, slot => slot == 2));
        Assert.Equal(0, HotbarModel.NextCycleSlot(HotbarModel.SkillSlotCount - 1, _ => true));
    }

    [Fact]
    public void Map_chart_snaps_shared_edges_to_the_same_pixel()
    {
        var chart = MapChart.Fit(WorldMapScreenLayout.ChartArea, 640f, 480f);
        var west = chart.ToScreen(new WorldRect(0f, 0f, 160f, 320f));
        var east = chart.ToScreen(new WorldRect(160f, 0f, 320f, 160f));

        Assert.Equal(west.Right, east.X);
        Assert.True(chart.TryToWorld(new Point(west.Center.X, west.Center.Y), out var world));
        Assert.InRange(world.X, 0f, 160f);
        Assert.False(chart.TryToWorld(new Point(chart.Area.Right + 2, chart.Area.Y), out _));
    }

    [Fact]
    public void Map_borders_of_two_regions_share_one_edge()
    {
        var regions = new[]
        {
            new RegionLayout("a", 1, new WorldRect(0f, 0f, 100f, 100f)),
            new RegionLayout("b", 2, new WorldRect(100f, 0f, 100f, 50f)),
        };

        var segments = MapBorders.Compute(regions);

        // x = 100 is shared only where b exists (z 0..50); below that it is the outer edge of a.
        Assert.Contains(segments, s => s.Vertical && s.Fixed == 100f && s.Start == 0f && s.End == 50f && s.Kind == MapBorderKind.Shared);
        Assert.Contains(segments, s => s.Vertical && s.Fixed == 100f && s.Start == 50f && s.End == 100f && s.Kind == MapBorderKind.Outer);
        float outer = segments.Where(s => s.Kind == MapBorderKind.Outer).Sum(s => s.Length);
        // Union perimeter: both perimeters minus the shared stretch counted from each side.
        Assert.Equal(400f + 300f - 2f * 50f, outer, 3);
        Assert.Equal(50f, segments.Where(s => s.Kind == MapBorderKind.Shared).Sum(s => s.Length), 3);
    }

    [Fact]
    public void Map_borders_of_the_real_world_cover_every_region_edge_exactly_once()
    {
        string root = TestPaths.RepoRoot;
        var world = new TiledWorldReader(Path.Combine(root, "content-src", "tiled", "amazonia.tiled-project"), tilesetFallbackDirectory: null)
            .Read(Path.Combine(root, "Content", "World", "amazonia.world"));

        var segments = MapBorders.Compute(world.Regions);

        // No two runs on the same line overlap (each stretch is stroked once).
        foreach (var group in segments.GroupBy(s => (s.Vertical, s.Fixed)))
        {
            var ordered = group.OrderBy(s => s.Start).ToList();
            for (int i = 1; i < ordered.Count; i++)
                Assert.True(ordered[i].Start >= ordered[i - 1].End - 0.01f, $"Overlapping border runs at {group.Key}.");
        }

        float perimeterSum = world.Regions.Sum(r => 2f * (r.Bounds.Width + r.Bounds.Depth));
        float outer = segments.Where(s => s.Kind == MapBorderKind.Outer).Sum(s => s.Length);
        float shared = segments.Where(s => s.Kind == MapBorderKind.Shared).Sum(s => s.Length);
        Assert.Equal(2f * (world.Width + world.Depth), outer, 1);
        Assert.Equal((perimeterSum - outer) / 2f, shared, 1);
    }
}
