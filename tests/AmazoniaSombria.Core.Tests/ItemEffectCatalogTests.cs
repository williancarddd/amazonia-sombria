using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// Typed <c>items.effect_json</c> (W5 review): parsed once at session load, strict in DEBUG and lenient in Release (V36),
/// and the single source of the quick-slot extracts and the active tool.
/// </summary>
public sealed class ItemEffectCatalogTests
{
    private static ItemDefinition Item(string id, string type, string effectJson) =>
        new(id, id, "", type, null, "common", 1, 0, 0, 0, type == "consumable" ? 30f : 0f, 0f, 0f,
            0, 0, 0, 0, 0f, 0f, effectJson, null);

    private static GameDataSet Data(params ItemDefinition[] items) => new(
        elements: [],
        classes: [],
        zones: [new ZoneDefinition("lights_crater", "Cratera das Luzes", "", null, 7, 5, 1f, true, false, null)],
        campfires: [],
        difficultyPresets: [],
        levelProgression: [],
        balanceConstants: [],
        items: items);

    [Fact]
    public void Build_ReadsEveryToolAndExtractKey()
    {
        var catalog = ItemEffectCatalog.Build(Data(
            Item("smoke", "tool", """{"invisibility_s":3.0,"cooldown_s":15.0}"""),
            Item("lantern", "tool", """{"light_radius_m":9.0,"dispels_mist":true}"""),
            Item("key", "quest", """{"opens_zone":"lights_crater"}"""),
            Item("blood", "consumable", """{"quick_slot":"health"}"""),
            Item("broth", "consumable", """{"quick_slot":"sap"}"""),
            Item("club", "equipment", """{"vfx_profile":"heavy_club","hit_weight":"heavy","sfx":{}}"""),
            Item("plain", "material", "")), ContentValidationMode.Strict);

        Assert.Equal(new ItemEffect(3f, 15f, null, false, null, null, null), catalog.Get("smoke"));
        Assert.Equal(9f, catalog.Get("lantern").LightRadiusMeters);
        Assert.True(catalog.Get("lantern").DispelsMist);
        Assert.False(catalog.Get("lantern").HasActiveUse);
        Assert.Equal("lights_crater", catalog.Get("key").OpensZoneId);
        Assert.Equal("heavy_club", catalog.Get("club").VfxProfile); // weapon keys of other parsers are left alone
        Assert.Same(ItemEffect.None, catalog.Get("plain"));
        Assert.Same(ItemEffect.None, catalog.Get("unknown"));
        Assert.Equal("blood", catalog.QuickSlotItem(QuickSlotKind.Health));
        Assert.Equal("broth", catalog.QuickSlotItem(QuickSlotKind.Sap));
        Assert.Equal(["smoke"], catalog.ActiveTools);
    }

    [Theory]
    [InlineData("""{"invisibility_s":"3"}""")]
    [InlineData("""{"cooldown_s":0}""")]
    [InlineData("""{"quick_slot":"stamina"}""")]
    [InlineData("""{"opens_zone":"nowhere"}""")]
    [InlineData("""{"dispels_mist":1}""")]
    [InlineData("""not json""")]
    [InlineData("""[1,2]""")]
    public void Build_Strict_RejectsAMalformedEffect(string effectJson)
    {
        var data = Data(Item("bad", "tool", effectJson));

        var ex = Assert.Throws<ContentValidationException>(() => ItemEffectCatalog.Build(data, ContentValidationMode.Strict));
        Assert.Equal("bad", ex.ContentId);
    }

    [Fact]
    public void Build_Strict_RejectsTwoItemsOnOneQuickSlot()
    {
        var data = Data(
            Item("a", "consumable", """{"quick_slot":"health"}"""),
            Item("b", "consumable", """{"quick_slot":"health"}"""));

        var ex = Assert.Throws<ContentValidationException>(() => ItemEffectCatalog.Build(data, ContentValidationMode.Strict));
        Assert.Equal("b", ex.ContentId);
    }

    [Fact]
    public void Build_Strict_RejectsAnActiveToolWithNothingToDo()
    {
        var data = Data(Item("drum", "tool", """{"cooldown_s":10.0}"""));

        Assert.Throws<ContentValidationException>(() => ItemEffectCatalog.Build(data, ContentValidationMode.Strict));
    }

    [Fact]
    public void Build_Lenient_DisablesOnlyTheBrokenItemAndLogsIt()
    {
        var log = new ErrorLog();
        var catalog = ItemEffectCatalog.Build(Data(
            Item("bad", "tool", """{"opens_zone":"nowhere"}"""),
            Item("smoke", "tool", """{"invisibility_s":3.0,"cooldown_s":15.0}""")), ContentValidationMode.Lenient, log);

        Assert.Same(ItemEffect.None, catalog.Get("bad"));
        Assert.Equal(["bad"], catalog.DisabledItemIds);
        Assert.Equal(["smoke"], catalog.ActiveTools);
        Assert.Single(log.Errors);
    }

    private sealed class ErrorLog : ILog
    {
        public List<string> Errors { get; } = new();

        public void Write(LogLevel level, string category, string message)
        {
            if (level == LogLevel.Error)
                Errors.Add(message);
        }
    }
}
