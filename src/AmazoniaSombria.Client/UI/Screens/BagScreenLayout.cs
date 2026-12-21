using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>
/// Bornal geometry: character stage | three worn-slot cards + attribute box | 5×4 item grid, all relative to the
/// panel centred in the current <see cref="UiViewport"/>. The overlay draws and hit-tests through the same instance.
/// </summary>
public readonly record struct BagScreenLayout(Rectangle Panel)
{
    public const int Columns = 5;
    public const int Rows = 4;
    public const int CellCount = Columns * Rows;
    public const int PanelWidth = 1066;
    public const int PanelHeight = 500;
    public const int CellSize = 86;
    public const int AttributeCount = 4;

    private const int StageOffsetX = 28;
    private const int StageOffsetY = 90;
    private const int StageWidth = 316;
    private const int StageHeight = 368;
    private const int EquipOffsetX = 356;
    private const int EquipWidth = 192;
    private const int EquipStartY = 90;
    private const int EquipCardHeight = 60;
    private const int EquipCardStep = 68;
    private const int AttributeOffsetY = 296;
    private const int AttributeBoxHeight = 162;
    private const int GridOffsetX = 576;
    private const int GridOffsetY = 90;
    private const int CellGap = 8;

    public static BagScreenLayout For(UiViewport viewport) => new(viewport.CenteredPanel(PanelWidth, PanelHeight));

    /// <summary>The turntable stage holding the paper-doll preview.</summary>
    public Rectangle Stage => new(Panel.X + StageOffsetX, Panel.Y + StageOffsetY, StageWidth, StageHeight);

    /// <summary>Rotate button at the stage's bottom corner: −1 = left, +1 = right.</summary>
    public Rectangle StageArrow(int direction) => PreviewStageLayout.Arrow(Stage, direction);

    public Rectangle EquipmentCard(EquipmentSlot slot)
    {
        int index = slot switch
        {
            EquipmentSlot.Weapon => 0,
            EquipmentSlot.Outfit => 1,
            _ => 2,
        };
        return new Rectangle(Panel.X + EquipOffsetX, Panel.Y + EquipStartY + index * EquipCardStep, EquipWidth, EquipCardHeight);
    }

    /// <summary>Attribute and combat summary box below the slot cards.</summary>
    public Rectangle AttributeBox => new(Panel.X + EquipOffsetX, Panel.Y + AttributeOffsetY, EquipWidth, AttributeBoxHeight);

    /// <summary>Hover band of one attribute line inside <see cref="AttributeBox"/> (tooltip target).</summary>
    public Rectangle AttributeRow(int index)
    {
        var box = AttributeBox;
        return new Rectangle(box.X + 12, box.Y + 30 + index * 20, box.Width - 24, 20);
    }

    public Rectangle Cell(int slotIndex)
    {
        int col = slotIndex % Columns;
        int row = slotIndex / Columns;
        return new Rectangle(
            Panel.X + GridOffsetX + col * (CellSize + CellGap),
            Panel.Y + GridOffsetY + row * (CellSize + CellGap),
            CellSize,
            CellSize);
    }

    /// <summary>Index of the grid cell under <paramref name="point"/>, or -1.</summary>
    public int HitTestCell(Point point)
    {
        for (int i = 0; i < CellCount; i++)
        {
            if (Cell(i).Contains(point))
                return i;
        }
        return -1;
    }

    /// <summary>Worn-slot card under <paramref name="point"/>, or null.</summary>
    public EquipmentSlot? HitTestEquipment(Point point)
    {
        if (EquipmentCard(EquipmentSlot.Weapon).Contains(point))
            return EquipmentSlot.Weapon;
        if (EquipmentCard(EquipmentSlot.Outfit).Contains(point))
            return EquipmentSlot.Outfit;
        if (EquipmentCard(EquipmentSlot.Talisman).Contains(point))
            return EquipmentSlot.Talisman;
        return null;
    }

    /// <summary>Attribute line under <paramref name="point"/>, or -1.</summary>
    public int HitTestAttribute(Point point)
    {
        for (int i = 0; i < AttributeCount; i++)
        {
            if (AttributeRow(i).Contains(point))
                return i;
        }
        return -1;
    }
}

/// <summary>Turntable controls shared by the Bornal and Totem paper-doll stages.</summary>
public static class PreviewStageLayout
{
    public const int ArrowWidth = 34;
    public const int ArrowHeight = 28;
    public const int ArrowInset = 12;

    /// <summary>Rotate button at <paramref name="stage"/>'s bottom corner: −1 = left, +1 = right.</summary>
    public static Rectangle Arrow(Rectangle stage, int direction)
    {
        int x = direction < 0 ? stage.X + ArrowInset : stage.Right - ArrowInset - ArrowWidth;
        return new Rectangle(x, stage.Bottom - ArrowInset - ArrowHeight, ArrowWidth, ArrowHeight);
    }

    /// <summary>Room left for the hint text between the two arrows.</summary>
    public static float HintRoom(Rectangle stage) => stage.Width - 2 * (ArrowInset + ArrowWidth + 8);
}
