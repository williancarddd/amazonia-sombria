using System.Globalization;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Infrastructure.Localization;
using AmazoniaSombria.Infrastructure.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>The real content against the screens' presenters: text templates, typed item effects and Totem styles.</summary>
public sealed class PresenterContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    private static JsonTextProvider Text() =>
        new(Path.Combine(Root, "Content", "Localization", "pt-BR.json"));

    private static GameDataSet Data() =>
        new SqliteGameDataSource(Path.Combine(Root, "Content", "Data", "game_data.db")).Load();

    [Fact]
    public void Every_text_template_has_contiguous_placeholders_and_formats()
    {
        var text = Text();
        foreach (var (key, value) in text.AllEntries)
        {
            var indices = System.Text.RegularExpressions.Regex.Matches(value, @"\{(\d+)\}")
                .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                .Distinct()
                .Order()
                .ToArray();
            Assert.True(indices.SequenceEqual(Enumerable.Range(0, indices.Length)), $"'{key}' skips a placeholder index.");
            object[] args = Enumerable.Repeat<object>("x", indices.Length).ToArray();
            string formatted = string.Format(CultureInfo.InvariantCulture, value, args);
            Assert.DoesNotContain("{", formatted, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Item_effects_of_the_content_parse_strictly_and_bind_the_quick_slots_and_the_active_tool()
    {
        var data = Data();

        // Strict, as in DEBUG: any malformed effect, unknown seal zone or doubled quick slot throws here.
        var effects = ItemEffectCatalog.Build(data, ContentValidationMode.Strict);

        string? health = effects.QuickSlotItem(QuickSlotKind.Health);
        string? sap = effects.QuickSlotItem(QuickSlotKind.Sap);
        Assert.NotNull(health);
        Assert.NotNull(sap);
        Assert.True(data.Items[health].HealHealthAmount > 0f, "The health quick slot must hold a Vitality extract.");
        Assert.True(data.Items[sap].HealSapAmount > 0f, "The sap quick slot must hold a Sap extract.");
        Assert.NotEmpty(effects.ActiveTools);
        Assert.All(effects.ActiveTools, id => Assert.Equal("tool", data.Items[id].ItemType));
        Assert.Contains(data.Items.Keys, id => effects.Get(id).OpensZoneId is { } zone && data.Zones.ContainsKey(zone));
    }

    [Fact]
    public void Totem_demo_styles_cover_every_weapon_profile_and_skill_behaviour_in_the_data()
    {
        var data = Data();
        var items = ItemEffectCatalog.Build(data, ContentValidationMode.Strict);
        var skills = new SkillEffectViews(SkillEffectCatalog.Build(data, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict));

        foreach (var item in data.Items.Values.Where(i => i.EquipmentSlot == "weapon"))
        {
            string? profile = items.Get(item.Id).VfxProfile;
            Assert.False(string.IsNullOrEmpty(profile));
            var style = TotemVfxStyles.ForWeapon(profile);
            Assert.True(style.Core.A > 0);
        }

        var palette = new ElementVfxPalette(data);
        foreach (var skill in data.Skills.Values)
        {
            var view = skills.Get(skill.Id);
            var style = TotemVfxStyles.ForSkill(palette, view.Behavior, skill.ElementId, view.ZoneTag);
            Assert.True(style.Primary.A > 0);
        }
    }
}
