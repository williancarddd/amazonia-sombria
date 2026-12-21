using AmazoniaSombria.Client.UI.Hud;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>
/// Raízes do Caminho geometry: left column (attributes, gifts, hotbar preview) and the root-tree canvas on the right,
/// relative to the panel centred in the current <see cref="UiViewport"/>. The tree has one row per tier (the root, then
/// each Grau with a choice: 2, 4, …, 14, V61) and scrolls inside <see cref="TreeViewport"/>, which shows
/// <see cref="VisibleTiers"/> rows at the cards' full size (owner: the text never shrinks). Rows are placed by a scroll
/// position in tiers (0 = root at the top); drawing, hover and click all take the same position.
/// </summary>
public readonly record struct SkillTreeScreenLayout(Rectangle Panel)
{
    public const int PanelWidth = 1040;
    public const int PanelHeight = 654;
    public const int AttributeCount = 4;
    public const int GiftColumns = 4;
    public const int GiftRows = 2;
    public const int GiftCapacity = GiftColumns * GiftRows;

    /// <summary>Tier rows shown at once; the rest scroll into view.</summary>
    public const int VisibleTiers = 4;

    public const int NodeWidth = 196;
    public const int NodeHeight = 86;

    /// <summary>Distance between two tier rows (card height + the gap the branches run in).</summary>
    public const int TierStep = 130;

    private const int LeftOffsetX = 26;
    private const int LeftWidth = 310;
    private const int AttributesTitleOffsetY = 80;
    private const int AttributeStartY = 104;
    private const int AttributeRowHeight = 30;
    private const int AttributeRowStep = 36;
    private const int GiftsTitleOffsetY = 262;
    private const int GiftsFrameY = 286;
    private const int GiftsFrameHeight = 122;
    private const int GiftCellWidth = 68;
    private const int GiftCellHeight = 52;
    private const int GiftGap = 6;
    private const int HotbarTitleOffsetY = 428;
    private const int HotbarY = 450;
    private const int HotbarCellWidth = 70;
    private const int HotbarCellHeight = 60;
    private const int HotbarGap = 8;
    private const int HotbarRowColumns = 4;
    private const int CanvasX = 356;
    private const int CanvasY = 82;
    private const int CanvasRightMargin = 26;
    private const int CanvasBottomMargin = 42;
    private const int CanvasHeaderHeight = 30;
    private const int TreeViewportBottomMargin = 4;
    private const int TreeViewportPadding = 10;
    private const int NodeSideInset = 34;
    private const int GradeLabelWidth = 70;
    private const int GradeLabelHeight = 20;
    private const int ScrollTrackInset = 14;
    private const int ScrollTrackWidth = 4;
    private const int ScrollArrowSize = 12;

    public static SkillTreeScreenLayout For(UiViewport viewport) => new(viewport.CenteredPanel(PanelWidth, PanelHeight));

    public int LeftX => Panel.X + LeftOffsetX;
    public int LeftWidthPixels => LeftWidth;

    /// <summary>Baselines of the left-column section titles.</summary>
    public int AttributesTitleY => Panel.Y + AttributesTitleOffsetY;
    public int GiftsTitleY => Panel.Y + GiftsTitleOffsetY;
    public int HotbarTitleY => Panel.Y + HotbarTitleOffsetY;

    /// <summary>Baseline of the footer control hint.</summary>
    public int FooterY => Panel.Bottom - 30;

    public Rectangle AttributeRow(int index) =>
        new(Panel.X + LeftOffsetX, Panel.Y + AttributeStartY + index * AttributeRowStep, LeftWidth, AttributeRowHeight);

    public static Rectangle AttributePlus(Rectangle row) => new(row.Right - 30, row.Y + 3, 26, row.Height - 6);

    public Rectangle GiftsFrame => new(Panel.X + LeftOffsetX, Panel.Y + GiftsFrameY, LeftWidth, GiftsFrameHeight);

    public Rectangle GiftCell(int index)
    {
        int col = index % GiftColumns;
        int row = index / GiftColumns;
        int gridWidth = GiftColumns * GiftCellWidth + (GiftColumns - 1) * GiftGap;
        int startX = Panel.X + LeftOffsetX + (LeftWidth - gridWidth) / 2;
        int startY = Panel.Y + GiftsFrameY + 6;
        return new Rectangle(startX + col * (GiftCellWidth + GiftGap), startY + row * (GiftCellHeight + GiftGap), GiftCellWidth, GiftCellHeight);
    }

    /// <summary>Preview cell of keyboard hotbar slot <paramref name="slot"/> (0-based, <see cref="HotbarModel.SkillSlotCount"/> cells).</summary>
    public Rectangle HotbarCell(int slot)
    {
        int row = slot / HotbarRowColumns;
        int col = slot % HotbarRowColumns;
        int rowCount = Math.Min(HotbarRowColumns, Math.Max(1, HotbarModel.SkillSlotCount - row * HotbarRowColumns));
        int totalWidth = rowCount * HotbarCellWidth + (rowCount - 1) * HotbarGap;
        int startX = Panel.X + LeftOffsetX + (LeftWidth - totalWidth) / 2;
        int y = Panel.Y + HotbarY + row * (HotbarCellHeight + HotbarGap);
        return new Rectangle(startX + col * (HotbarCellWidth + HotbarGap), y, HotbarCellWidth, HotbarCellHeight);
    }

    public Rectangle DevSwitchButton => new(Panel.Right - 222, Panel.Y + 16, 196, 28);

    public Rectangle Canvas => new(
        Panel.X + CanvasX,
        Panel.Y + CanvasY,
        PanelWidth - CanvasX - CanvasRightMargin,
        PanelHeight - CanvasY - CanvasBottomMargin);

    /// <summary>
    /// The clipped area the tier rows scroll in (below the canvas header): exactly <see cref="VisibleTiers"/> rows.
    /// Anything drawn for the tree (cards, trunk, branches, Grau plates) is clipped to it, and a node is hit only
    /// where it shows inside it.
    /// </summary>
    public Rectangle TreeViewport
    {
        get
        {
            var canvas = Canvas;
            return new Rectangle(
                canvas.X,
                canvas.Y + CanvasHeaderHeight,
                canvas.Width,
                canvas.Height - CanvasHeaderHeight - TreeViewportBottomMargin);
        }
    }

    /// <summary>Height the rows need: padding, <see cref="VisibleTiers"/> rows, padding (the viewport is at least this tall).</summary>
    public static int RequiredViewportHeight => TreeViewportPadding * 2 + (VisibleTiers - 1) * TierStep + NodeHeight;

    /// <summary>X of the central trunk every Grau branches from (all nodes hang from the root, V61/D3).</summary>
    public int TrunkX => Canvas.Center.X;

    /// <summary>Last scroll position (first visible tier) that still fills the viewport.</summary>
    public static int MaxFirstTier(int tierCount) => Math.Max(0, tierCount - VisibleTiers);

    /// <summary>A first visible tier clamped to [0, <see cref="MaxFirstTier"/>].</summary>
    public static int ClampFirstTier(int firstTier, int tierCount) => Math.Clamp(firstTier, 0, MaxFirstTier(tierCount));

    /// <summary>
    /// The scroll position that shows <paramref name="focusTier"/> while keeping as many tiers above it as possible
    /// (the root stays in view whenever the focus is among the first <see cref="VisibleTiers"/> rows).
    /// </summary>
    public static int FirstTierShowing(int focusTier, int tierCount) => ClampFirstTier(focusTier - (VisibleTiers - 1), tierCount);

    /// <summary>Top of tier row <paramref name="tierIndex"/> at scroll position <paramref name="scrollTiers"/>.</summary>
    public int RowTopY(int tierIndex, float scrollTiers = 0f) =>
        TreeViewport.Y + TreeViewportPadding + (int)MathF.Round((tierIndex - scrollTiers) * TierStep);

    /// <summary>Vertical centre of tier row <paramref name="tierIndex"/> (0 = root) at scroll position <paramref name="scrollTiers"/>.</summary>
    public int RowCenterY(int tierIndex, float scrollTiers = 0f) => RowTopY(tierIndex, scrollTiers) + NodeHeight / 2;

    /// <summary>
    /// Card of a tree node by tier (0 = root, then one row per Grau) and branch side ("left", "right", centre otherwise),
    /// at scroll position <paramref name="scrollTiers"/>. It may lie partly or fully outside <see cref="TreeViewport"/>.
    /// </summary>
    public Rectangle Node(int tierIndex, string? branchSide, float scrollTiers = 0f)
    {
        var canvas = Canvas;
        int x = string.Equals(branchSide, "left", StringComparison.OrdinalIgnoreCase)
            ? canvas.X + NodeSideInset
            : string.Equals(branchSide, "right", StringComparison.OrdinalIgnoreCase)
                ? canvas.Right - NodeSideInset - NodeWidth
                : canvas.Center.X - NodeWidth / 2;
        return new Rectangle(x, RowTopY(tierIndex, scrollTiers), NodeWidth, NodeHeight);
    }

    /// <summary>Plate on the trunk that names the Grau of tier row <paramref name="tierIndex"/> (between the two cards).</summary>
    public Rectangle GradeLabel(int tierIndex, float scrollTiers = 0f) =>
        new(TrunkX - GradeLabelWidth / 2, RowCenterY(tierIndex, scrollTiers) - GradeLabelHeight / 2, GradeLabelWidth, GradeLabelHeight);

    /// <summary>True when <paramref name="point"/> is on the visible part of that node's card.</summary>
    public bool HitsNode(Point point, int tierIndex, string? branchSide, float scrollTiers) =>
        TreeViewport.Contains(point) && Node(tierIndex, branchSide, scrollTiers).Contains(point);

    /// <summary>True when the whole card row of <paramref name="tierIndex"/> lies inside <see cref="TreeViewport"/>.</summary>
    public bool IsTierFullyVisible(int tierIndex, float scrollTiers)
    {
        var viewport = TreeViewport;
        int top = RowTopY(tierIndex, scrollTiers);
        return top >= viewport.Top && top + NodeHeight <= viewport.Bottom;
    }

    /// <summary>Slim scroll track along the right edge of the viewport.</summary>
    public Rectangle ScrollTrack
    {
        get
        {
            var viewport = TreeViewport;
            return new Rectangle(
                viewport.Right - ScrollTrackInset,
                viewport.Y + ScrollArrowSize + 4,
                ScrollTrackWidth,
                viewport.Height - 2 * (ScrollArrowSize + 4));
        }
    }

    /// <summary>The thumb of <see cref="ScrollTrack"/>: its length is the visible share of the tiers.</summary>
    public Rectangle ScrollThumb(float scrollTiers, int tierCount)
    {
        var track = ScrollTrack;
        if (tierCount <= VisibleTiers)
            return track;
        int length = Math.Max(12, track.Height * VisibleTiers / tierCount);
        float t = Math.Clamp(scrollTiers / MaxFirstTier(tierCount), 0f, 1f);
        return new Rectangle(track.X, track.Y + (int)MathF.Round((track.Height - length) * t), track.Width, length);
    }

    /// <summary>Arrow shown at the top of the track while tiers are hidden above.</summary>
    public Rectangle ScrollUpArrow
    {
        get
        {
            var track = ScrollTrack;
            return new Rectangle(track.Center.X - ScrollArrowSize / 2, track.Y - ScrollArrowSize - 2, ScrollArrowSize, ScrollArrowSize);
        }
    }

    /// <summary>Arrow shown at the bottom of the track while tiers are hidden below.</summary>
    public Rectangle ScrollDownArrow
    {
        get
        {
            var track = ScrollTrack;
            return new Rectangle(track.Center.X - ScrollArrowSize / 2, track.Bottom + 2, ScrollArrowSize, ScrollArrowSize);
        }
    }

    public int HitTestAttribute(Point point)
    {
        for (int i = 0; i < AttributeCount; i++)
        {
            if (AttributeRow(i).Contains(point))
                return i;
        }
        return -1;
    }

    public int HitTestGift(Point point, int count)
    {
        int shown = Math.Min(count, GiftCapacity);
        for (int i = 0; i < shown; i++)
        {
            if (GiftCell(i).Contains(point))
                return i;
        }
        return -1;
    }

    public int HitTestHotbar(Point point)
    {
        for (int i = 0; i < HotbarModel.SkillSlotCount; i++)
        {
            if (HotbarCell(i).Contains(point))
                return i;
        }
        return -1;
    }
}
