using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>
/// Totem dos Cinco Caminhos geometry (paths tab: class list | turntable stage + demo buttons | dossier cards;
/// guide tab: four cards + controls strip), relative to the panel centred in the current <see cref="UiViewport"/>.
/// </summary>
public readonly record struct TotemScreenLayout(Rectangle Panel)
{
    public const int PanelWidth = 1160;
    public const int PanelHeight = 620;
    public const int DemoRows = 2;
    public const int DemoColumns = 2;

    private const int BannerY = 60;
    private const int BannerHeight = 52;
    private const int BodyY = 122;
    private const int ListX = 24;
    private const int ListWidth = 248;
    private const int CardHeight = 78;
    private const int CardGap = 11;
    private const int StageX = 286;
    private const int StageWidth = 342;
    private const int StageHeight = 344;
    private const int DetailX = 642;
    private const int DetailWidth = 494;
    private const int ChipGap = 8;

    public static TotemScreenLayout For(UiViewport viewport) => new(viewport.CenteredPanel(PanelWidth, PanelHeight));

    /// <summary>Header tab: 0 = "Os 5 Caminhos", 1 = "Como Funciona o Jogo".</summary>
    public Rectangle Tab(int tabIndex) => tabIndex == 0
        ? new Rectangle(Panel.Right - 424, Panel.Y + 13, 188, 32)
        : new Rectangle(Panel.Right - 226, Panel.Y + 13, 202, 32);

    public Rectangle Banner => new(Panel.X + 24, Panel.Y + BannerY, PanelWidth - 48, BannerHeight);

    public Rectangle BannerGuideButton => new(Panel.Right - 24 - 166, Panel.Y + BannerY + 10, 154, 32);

    public Rectangle ClassCard(int index) =>
        new(Panel.X + ListX, Panel.Y + BodyY + index * (CardHeight + CardGap), ListWidth, CardHeight);

    public Rectangle Stage => new(Panel.X + StageX, Panel.Y + BodyY, StageWidth, StageHeight);

    public Rectangle StageArrow(int direction) => PreviewStageLayout.Arrow(Stage, direction);

    public Rectangle DemoButton(int row, int col)
    {
        int width = (StageWidth - 10) / 2;
        return new Rectangle(Panel.X + StageX + col * (width + 10), Panel.Y + BodyY + StageHeight + 10 + row * 42, width, 36);
    }

    public Rectangle IdentityCard => new(Panel.X + DetailX, Panel.Y + BodyY, DetailWidth, 102);
    public Rectangle EquipCard => new(Panel.X + DetailX, Panel.Y + BodyY + 110, DetailWidth, 112);
    public Rectangle StatsCard => new(Panel.X + DetailX, Panel.Y + BodyY + 230, DetailWidth, 88);
    public Rectangle SkillsCard => new(Panel.X + DetailX, Panel.Y + BodyY + 326, DetailWidth, 108);

    public Rectangle FooterAction => new(Panel.Right - 24 - 318, Panel.Bottom - 48, 318, 36);

    public Rectangle GuideCard(int index)
    {
        int col = index % 2;
        int row = index / 2;
        const int gapX = 18;
        const int gapY = 14;
        const int cardHeight = 186;
        int cardWidth = (PanelWidth - 48 - gapX) / 2;
        return new Rectangle(Panel.X + 24 + col * (cardWidth + gapX), Panel.Y + 66 + row * (cardHeight + gapY), cardWidth, cardHeight);
    }

    public Rectangle GuideControls => new(Panel.X + 24, Panel.Y + 462, PanelWidth - 48, 92);

    /// <summary>Weapon chip <paramref name="index"/> of <paramref name="count"/> inside <see cref="EquipCard"/>.</summary>
    public Rectangle WeaponChip(int index, int count) => SpreadChip(EquipCard, index, count, 30, 40);

    /// <summary>Outfit (0) or talisman (1) try-on chip inside <see cref="EquipCard"/>.</summary>
    public Rectangle OtherSlotChip(int column)
    {
        var card = EquipCard;
        int width = (card.Width - 24 - ChipGap) / 2;
        return new Rectangle(card.X + 12 + column * (width + ChipGap), card.Y + 76, width, 28);
    }

    /// <summary>Signature skill chip <paramref name="index"/> of <paramref name="count"/> inside <see cref="SkillsCard"/>.</summary>
    public Rectangle SkillChip(int index, int count) => SpreadChip(SkillsCard, index, count, 30, 68);

    private static Rectangle SpreadChip(Rectangle card, int index, int count, int top, int height)
    {
        int n = Math.Max(1, count);
        int width = (card.Width - 24 - ChipGap * (n - 1)) / n;
        return new Rectangle(card.X + 12 + index * (width + ChipGap), card.Y + top, width, height);
    }
}
