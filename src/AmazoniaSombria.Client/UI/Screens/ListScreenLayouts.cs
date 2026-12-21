using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>Panel shared by the list screens (Cabana de Troca, Fogueira de Pedra, Rito das Cinzas, Quadro de Incumbências).</summary>
public static class ListScreenPanel
{
    public const int Width = 790;
    public const int Height = 480;

    public static Rectangle For(UiViewport viewport) => viewport.CenteredPanel(Width, Height);
}

/// <summary>Cabana de Troca: Buy/Sell tabs, scrolling item rows with quantity controls, and a batch checkout bar.</summary>
public readonly record struct ShopScreenLayout(Rectangle Panel)
{
    /// <summary>Rows that fit between the header divider and the checkout bar.</summary>
    public const int VisibleRows = 7;
    private const int RowTop = 68;
    private const int RowStep = 44;
    private const int RowHeight = 38;

    public static ShopScreenLayout For(UiViewport viewport) => new(ListScreenPanel.For(viewport));

    public Rectangle BuyTab => new(Panel.Right - 236, Panel.Y + 14, 100, 30);
    public Rectangle SellTab => new(Panel.Right - 128, Panel.Y + 14, 100, 30);

    /// <summary>Row in visible position <paramref name="visibleIndex"/> (0 = top of the window).</summary>
    public Rectangle Row(int visibleIndex) =>
        new(Panel.X + 24, Panel.Y + RowTop + visibleIndex * RowStep, Panel.Width - 48, RowHeight);

    /// <summary>Decrement (-) button inside visible Buy row <paramref name="visibleIndex"/>.</summary>
    public Rectangle RowDecrementButton(int visibleIndex)
    {
        var row = Row(visibleIndex);
        return new(row.Right - 196, row.Y + 7, 24, 24);
    }

    /// <summary>Increment (+) button inside visible Buy row <paramref name="visibleIndex"/>.</summary>
    public Rectangle RowIncrementButton(int visibleIndex)
    {
        var row = Row(visibleIndex);
        return new(row.Right - 140, row.Y + 7, 24, 24);
    }

    /// <summary>Bottom bar holding the selected cart summary, Clear button and Buy All button.</summary>
    public Rectangle CheckoutBar => new(Panel.X + 24, Panel.Y + 386, Panel.Width - 48, 42);

    /// <summary>"Comprar Tudo" button on the right side of <see cref="CheckoutBar"/>.</summary>
    public Rectangle BuyAllButton => new(CheckoutBar.Right - 196, CheckoutBar.Y + 4, 190, 34);

    /// <summary>"Limpar" button beside <see cref="BuyAllButton"/>.</summary>
    public Rectangle ClearCartButton => new(BuyAllButton.X - 96, CheckoutBar.Y + 4, 88, 34);

    /// <summary>"More above" marker, between the header divider and the first row.</summary>
    public Point MoreAboveAnchor => new(Panel.Center.X, Panel.Y + RowTop - 9);

    /// <summary>"More below" marker, under the last visible row.</summary>
    public Point MoreBelowAnchor => new(Panel.Center.X, Panel.Y + RowTop + VisibleRows * RowStep + 2);

    /// <summary>Item index (not visible position) under <paramref name="point"/> for a window starting at <paramref name="first"/>, or -1.</summary>
    public int HitTestRow(Point point, int first, int total)
    {
        int shown = Math.Min(VisibleRows, total - first);
        for (int i = 0; i < shown; i++)
        {
            if (Row(i).Contains(point))
                return first + i;
        }
        return -1;
    }
}

/// <summary>Espólio (V102): two rows of four item slots and the "collect all" button.</summary>
public readonly record struct LootScreenLayout(Rectangle Panel)
{
    public const int SlotCount = 8;
    private const int Columns = 4;
    private const int Cell = 112;
    private const int Gap = 12;

    public static LootScreenLayout For(UiViewport viewport) => new(ListScreenPanel.For(viewport));

    public Rectangle Slot(int index) => new(
        Panel.Center.X - (Columns * Cell + (Columns - 1) * Gap) / 2 + index % Columns * (Cell + Gap),
        Panel.Y + 76 + index / Columns * (Cell + Gap), Cell, Cell);

    public Rectangle TakeAllButton => new(Panel.Center.X - 130, Panel.Y + 336, 260, 44);

    public int HitTestSlot(Point point)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (Slot(i).Contains(point))
                return i;
        }
        return -1;
    }
}

/// <summary>Fogueira de Pedra: two action rows.</summary>
public readonly record struct CampfireScreenLayout(Rectangle Panel)
{
    public const int OptionCount = 2;

    public static CampfireScreenLayout For(UiViewport viewport) => new(ListScreenPanel.For(viewport));

    public Rectangle Row(int index) => new(Panel.X + 30, Panel.Y + 92 + index * 56, Panel.Width - 60, 44);

    public int HitTestRow(Point point)
    {
        for (int i = 0; i < OptionCount; i++)
        {
            if (Row(i).Contains(point))
                return i;
        }
        return -1;
    }
}

/// <summary>Rito das Cinzas: one row per village destination.</summary>
public readonly record struct AshRiteScreenLayout(Rectangle Panel)
{
    public static AshRiteScreenLayout For(UiViewport viewport) => new(ListScreenPanel.For(viewport));

    public Rectangle Row(int index) => new(Panel.X + 28, Panel.Y + 96 + index * 54, Panel.Width - 56, 44);

    public int HitTestRow(Point point, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (Row(i).Contains(point))
                return i;
        }
        return -1;
    }
}

/// <summary>Mission board: a scrolling mission list beside the selected mission's story and checklist.</summary>
public readonly record struct JournalScreenLayout(Rectangle Panel)
{
    public static JournalScreenLayout For(UiViewport viewport) => new(ListScreenPanel.For(viewport));

    public const int VisibleMissionRows = 7;
    public const int MissionRowStep = 46;
    public int ListX => Panel.X + 22;
    public int ListWidth => 244;
    public int DetailsX => ListX + ListWidth + 18;
    public int DetailsWidth => Panel.Right - 24 - DetailsX;
    public int ContentTop => Panel.Y + 68;
    public int ContentBottom => Panel.Bottom - 48;
    public int HintY => Panel.Bottom - 32;

    public Rectangle MissionRow(int visibleIndex) =>
        new(ListX, ContentTop + visibleIndex * MissionRowStep, ListWidth, MissionRowStep - 3);

    public int HitTestMission(Point point, int visibleCount)
    {
        for (int i = 0; i < visibleCount; i++)
            if (MissionRow(i).Contains(point)) return i;
        return -1;
    }

    public bool IsOverMissionList(Point point) => new Rectangle(ListX, ContentTop, ListWidth, ContentBottom - ContentTop).Contains(point);
}

/// <summary>Pause menu: three carved buttons.</summary>
public readonly record struct PauseMenuLayout(Rectangle Panel)
{
    public const int Width = 440;
    public const int Height = 310;
    public const int ButtonCount = 3;

    public static PauseMenuLayout For(UiViewport viewport) => new(viewport.CenteredPanel(Width, Height));

    public Rectangle Button(int index) => new(Panel.X + 34, Panel.Y + 88 + index * 54, Panel.Width - 68, 42);

    public int HitTestButton(Point point)
    {
        for (int i = 0; i < ButtonCount; i++)
        {
            if (Button(i).Contains(point))
                return i;
        }
        return -1;
    }
}

/// <summary>Biological field-note modal for representative Amazonian forest items.</summary>
public readonly record struct NatureNoteScreenLayout(Rectangle Panel)
{
    public const int Width = 680;
    public const int Height = 430;

    public static NatureNoteScreenLayout For(UiViewport viewport) => new(viewport.CenteredPanel(Width, Height));

    public Rectangle CloseButton => new(Panel.Right - 144, Panel.Bottom - 46, 118, 30);
    public int HintY => Panel.Bottom - 36;
}

/// <summary>Dialogue box anchored to the bottom centre.</summary>
public readonly record struct DialogueLayout(Rectangle Box)
{
    public const int Width = 880;
    public const int Height = 200;
    private const int BottomMargin = 44;

    public static DialogueLayout For(UiViewport viewport) => new(new Rectangle(
        (int)(viewport.Width * 0.5f - Width * 0.5f),
        (int)viewport.Height - Height - BottomMargin,
        Width,
        Height));
}

/// <summary>
/// Scrolling window over a list: which item sits at the top so the selection stays visible. Pure, so the Cabana de
/// Troca and the Quadro de Incumbências share one rule.
/// </summary>
public static class ListWindow
{
    /// <summary>First index clamped so the window never runs past either end of the list.</summary>
    public static int Clamp(int first, int visible, int total) =>
        Math.Clamp(first, 0, Math.Max(0, total - Math.Max(1, visible)));

    /// <summary>Moves the window the least needed for <paramref name="selected"/> to be visible.</summary>
    public static int FollowSelection(int first, int selected, int visible, int total)
    {
        visible = Math.Max(1, visible);
        if (selected < first)
            first = selected;
        else if (selected >= first + visible)
            first = selected - visible + 1;
        return Clamp(first, visible, total);
    }

    /// <summary>Scrolls by <paramref name="rows"/> (positive = down) and clamps.</summary>
    public static int Scroll(int first, int rows, int visible, int total) => Clamp(first + rows, visible, total);
}
