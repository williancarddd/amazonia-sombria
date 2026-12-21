using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Hud;

public enum TargetKind
{
    Enemy,
    Boss,
    Npc,
    Escort,
}

/// <summary>
/// Active status or passive/pattern trait shown as a compact icon below the target's Vitality and Sap bars.
/// </summary>
public readonly record struct TargetTraitBadge(
    string IconKey,
    string Title,
    string Description,
    Color Accent,
    float? RemainingSeconds,
    float? TotalDurationSeconds,
    bool IsActive,
    bool IsDebuff = false,
    SkillDefinition? Skill = null);

/// <summary>
/// Computed top-left target frame geometry shared by drawing, hover hit-testing, and unit tests.
/// </summary>
public readonly record struct TargetFrameLayout(
    Rectangle Card,
    Rectangle Portrait,
    Rectangle VitalityBar,
    Rectangle SapBar,
    Point BadgeOrigin,
    int BadgeSize,
    int BadgeGap,
    int StatusBadgesTopY)
{
    public const int CardX = 18;
    public const int CardY = 18;
    public const int CardWidth = 332;
    public const int PortraitSize = 64;
    public const int DefaultBadgeSize = 24;
    public const int DefaultBadgeGap = 5;
    public const int BadgesPerRow = 10;

    public static TargetFrameLayout Compute(bool hasBadges, int badgeCount)
    {
        var portrait = new Rectangle(CardX + 8, CardY + 8, PortraitSize, PortraitSize);
        int rightX = portrait.Right + 10;
        int rightWidth = (CardX + CardWidth) - rightX - 10;

        var vitalityBar = new Rectangle(rightX, CardY + 30, rightWidth, 18);
        var sapBar = new Rectangle(rightX, CardY + 52, rightWidth, 16);

        var badgeOrigin = new Point(CardX + 8, CardY + 78);
        int cardHeight = 80;
        if (hasBadges && badgeCount > 0)
        {
            int rows = (badgeCount + BadgesPerRow - 1) / BadgesPerRow;
            cardHeight = 78 + rows * (DefaultBadgeSize + DefaultBadgeGap) + 4;
        }

        var card = new Rectangle(CardX, CardY, CardWidth, cardHeight);
        return new TargetFrameLayout(
            card,
            portrait,
            vitalityBar,
            sapBar,
            badgeOrigin,
            DefaultBadgeSize,
            DefaultBadgeGap,
            StatusBadgesTopY: card.Bottom + 8);
    }

    public Rectangle BadgeRect(int index)
    {
        int col = index % BadgesPerRow;
        int row = index / BadgesPerRow;
        return new Rectangle(
            BadgeOrigin.X + col * (BadgeSize + BadgeGap),
            BadgeOrigin.Y + row * (BadgeSize + BadgeGap),
            BadgeSize,
            BadgeSize);
    }
}
