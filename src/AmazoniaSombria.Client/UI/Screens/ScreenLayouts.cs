namespace AmazoniaSombria.Client.UI.Screens;

/// <summary>
/// Every screen's geometry for one <see cref="UiViewport"/>. The HUD builds it once per viewport change and hands the
/// same instance to drawing, hover (cursor) and click handling, so the three can never disagree (R5-01).
/// </summary>
public readonly record struct ScreenLayouts(
    UiViewport Viewport,
    BagScreenLayout Bag,
    SkillTreeScreenLayout SkillTree,
    TotemScreenLayout Totem,
    ShopScreenLayout Shop,
    CampfireScreenLayout Campfire,
    AshRiteScreenLayout AshRite,
    JournalScreenLayout Journal,
    PauseMenuLayout Pause,
    DialogueLayout Dialogue,
    WorldMapScreenLayout WorldMap,
    LootScreenLayout Loot,
    NatureNoteScreenLayout NatureNote)
{
    public static ScreenLayouts For(UiViewport viewport) => new(
        viewport,
        BagScreenLayout.For(viewport),
        SkillTreeScreenLayout.For(viewport),
        TotemScreenLayout.For(viewport),
        ShopScreenLayout.For(viewport),
        CampfireScreenLayout.For(viewport),
        AshRiteScreenLayout.For(viewport),
        JournalScreenLayout.For(viewport),
        PauseMenuLayout.For(viewport),
        DialogueLayout.For(viewport),
        WorldMapScreenLayout.For(viewport),
        LootScreenLayout.For(viewport),
        NatureNoteScreenLayout.For(viewport));
}
