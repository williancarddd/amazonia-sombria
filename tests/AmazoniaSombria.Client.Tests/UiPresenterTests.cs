using System.Globalization;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Scenes.Gameplay;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Client.UI.Widgets;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Infrastructure.Localization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>The shared UI layer (Client/UI, V39): text layout, number formatting, key labels and the stat presenters.</summary>
public sealed class UiPresenterTests
{
    private static readonly JsonTextProvider Text = new(Path.Combine(TestPaths.RepoRoot, "Content", "Localization", "pt-BR.json"));

    /// <summary>Every glyph 10 px wide at scale 1, so widths are easy to reason about.</summary>
    private static UiTextLayout FixedWidthLayout() => new(_ => 10f);

    [Fact]
    public void Wrap_honours_newlines_breaks_long_words_and_never_overflows()
    {
        var layout = FixedWidthLayout();

        var lines = layout.Wrap("ab cd ef\nghijklmnop qr", 50f, 1f);

        Assert.Equal(["ab cd", "ef", "ghijk", "lmnop", "qr"], lines);
        Assert.All(lines, line => Assert.True(layout.Width(line, 1f) <= 50f));
        Assert.Empty(layout.Wrap("   ", 50f, 1f));
        Assert.Same(lines, layout.Wrap("ab cd ef\nghijklmnop qr", 50f, 1f));
    }

    [Fact]
    public void Truncate_keeps_what_fits_and_marks_the_cut()
    {
        var layout = FixedWidthLayout();

        Assert.Equal("abc", layout.Truncate("abc", 30f, 1f));
        Assert.Equal("abcd" + UiTextLayout.TruncationSuffix, layout.Truncate("abcdefgh", 50f, 1f));
        Assert.Equal("a", layout.Truncate("abcdefgh", 5f, 1f));
        Assert.Equal(0.25f, layout.FitScale("abcdefgh", 0.5f, 20f), 3);
    }

    [Fact]
    public void Numbers_use_the_brazilian_decimal_comma_whatever_the_os_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            var format = new UiNumberFormat(Text);

            Assert.Equal("1,5", UiNumberFormat.Decimal(1.5f));
            Assert.Equal("2", UiNumberFormat.Decimal(2f));
            Assert.Equal("2,0", UiNumberFormat.Fixed1(2f));
            Assert.Equal("+1,5", UiNumberFormat.Signed(1.5f));
            Assert.Equal("-3", UiNumberFormat.Signed(-3f));
            Assert.Equal("02:05", UiNumberFormat.Clock(125));
            Assert.Equal("1,5 s", format.Seconds(1.5f));
            Assert.Equal("4,5 m", format.Meters(4.5f));
            Assert.Equal("-20%", format.SignedPercent(-20));
            Assert.Equal("30 min", format.Minutes(1800f));
            Assert.Equal("1,5 min", format.Minutes(90f));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Key_labels_and_hints_follow_the_live_bindings()
    {
        var bindings = new InputBindings();
        var keys = new KeyLabels(Text, bindings);

        Assert.Equal("M1", keys.For(GameAction.MoveClick));
        Assert.Equal("M1", keys.For(GameAction.UiClick));
        Assert.Equal("M2", keys.For(GameAction.Attack));
        Assert.Equal("Espaço", keys.For(KeyRef.Fixed(GameAction.MenuConfirm, 1)));
        Assert.Equal("WASD", keys.Hint("ui.keys.move_cluster", GameAction.MoveUp, GameAction.MoveLeft, GameAction.MoveDown, GameAction.MoveRight));
        string before = keys.Hint(ControlHints.AshRite);
        Assert.Contains("T ou Esc", before, StringComparison.Ordinal);
        Assert.Same(before, keys.Hint(ControlHints.AshRite)); // cached: drawing it every frame allocates nothing

        bindings.TryRebind(GameAction.RiteOfAshes, Keys.G);
        string after = keys.Hint(ControlHints.AshRite);
        Assert.Contains("G ou Esc", after, StringComparison.Ordinal);
        Assert.DoesNotContain("{", after, StringComparison.Ordinal);
    }

    [Fact]
    public void Respec_toast_names_the_live_skill_tree_key()
    {
        var bindings = new InputBindings();
        var keys = new KeyLabels(Text, bindings);

        Assert.Contains("(K)", keys.Hint(ControlHints.RespecDoneToast), StringComparison.Ordinal);
        bindings.TryRebind(GameAction.ToggleSkillTree, Keys.N);
        Assert.Contains("(N)", keys.Hint(ControlHints.RespecDoneToast), StringComparison.Ordinal);
    }

    [Fact]
    public void Hex_colours_parse_with_or_without_hash()
    {
        Assert.True(HexColor.TryParse("#FF8000", out var a));
        Assert.Equal(new Color(255, 128, 0), a);
        Assert.True(HexColor.TryParse("00ff7f", out var b));
        Assert.Equal(new Color(0, 255, 127), b);
        Assert.False(HexColor.TryParse("#12345", out _));
        Assert.False(HexColor.TryParse(null, out _));
    }

    [Fact]
    public void Item_stats_read_the_same_everywhere_and_compare_with_the_worn_piece()
    {
        var item = new ItemDefinition("a", "A", "", "equipment", "weapon", "common", 1, 0, 0, 10, 0, 0, 0,
            2, 0, 0, 0, 5f, 0f, "{}", null, CombatRange: "melee");
        var worn = item with { Id = "b", BonusStrength = 0, BonusAttackPower = 3f, BonusDefense = 1f };
        var lines = new List<ItemStatLine>();

        ItemStatsPresenter.Collect(item, broken: false, worn, comparedBroken: false, lines);

        Assert.Equal(["ui.stat.attack", "ui.stat.defense", "ui.attr.strength"], lines.Select(l => l.LabelKey));
        Assert.Equal("+5", lines[0].ValueText);
        Assert.Equal(2f, lines[0].Delta);
        Assert.True(lines[1].IsZero);
        Assert.Equal(-1f, lines[1].Delta);
        Assert.Equal("+2", lines[2].ValueText);
    }

    [Fact]
    public void Item_stats_show_a_penalty_as_negative_not_as_zero()
    {
        var item = new ItemDefinition("cursed", "Cursed", "", "equipment", "talisman", "rare", 1, 0, 0, 10, 0, 0, 0,
            0, -2, 0, 0, 0f, -1.5f, "{}", null);
        var lines = new List<ItemStatLine>();

        ItemStatsPresenter.Collect(item, broken: false, compared: null, comparedBroken: false, lines);

        var defense = lines.Single(l => l.LabelKey == "ui.stat.defense");
        var dexterity = lines.Single(l => l.LabelKey == "ui.attr.dexterity");
        Assert.Equal("-1,5", defense.ValueText);
        Assert.False(defense.IsZero);
        Assert.Equal("-2", dexterity.ValueText);
        Assert.False(dexterity.IsZero);
    }

    [Fact]
    public void Skill_stats_come_from_the_typed_ability_catalog()
    {
        var format = new UiNumberFormat(Text);
        var zone = new SkillDefinition("s", "flora", "S", "", "active", "skill_tree", 20f, 6.5f, 30f, 12f, 3f, 4f,
            """{"behavior":"ground_zone","windup_s":0.1,"active_s":0.1,"recovery_s":0.2,"slow_ratio":0.35,"zone_tag":"wet"}""", null, null, null);
        var slam = new SkillDefinition("t", "stone", "T", "", "active", "skill_tree", 20f, 5f, 30f, 0f, 3f, 0f,
            """{"behavior":"area_slam","windup_s":0.1,"active_s":0.1,"recovery_s":0.2,"knockback_m":2.0,"stagger_s":0.5,"ignore_frontal_armor":true}""", null, null, null);
        var mastery = new SkillDefinition("m", "stone", "M", "", "passive", "village_mastery", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_damage_mult":1.15,"cooldown_mult":0.9}""", null, null, null);
        var data = new GameDataSet([], [], [], [], [], [], [], skills: [zone, slam, mastery]);
        var views = new SkillEffectViews(SkillEffectCatalog.Build(data, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict));
        var lines = new List<StatLine>();

        var zoneView = views.Get("s");
        SkillStatsPresenter.Collect(zone, zoneView, isActive: true, format, lines);
        Assert.Equal("ground_zone", zoneView.Behavior);
        Assert.Equal("wet", zoneView.ZoneTag);
        Assert.Contains(lines, l => l.LabelKey == "ui.skill.stat_cooldown" && l.ValueText == "6,5 s");
        Assert.Contains(lines, l => l.LabelKey == "ui.skill.stat_range" && l.ValueText == "12 m");
        Assert.Contains(lines, l => l.LabelKey == "ui.skill.stat_slow" && l.ValueText == "-35%");

        SkillStatsPresenter.Collect(slam, views.Get("t"), isActive: true, format, lines);
        Assert.Contains(lines, l => l.LabelKey == "ui.skill.stat_stagger" && l.ValueText == "0,5 s");
        Assert.Contains(lines, l => l.LabelKey == "ui.skill.stat_armor_pierce");

        SkillStatsPresenter.Collect(mastery, views.Get("m"), isActive: false, format, lines);
        Assert.Equal(["ui.skill.passive_damage", "ui.skill.passive_cooldown"], lines.Select(l => l.LabelKey));
        Assert.Equal("+15%", lines[0].ValueText);
        Assert.Equal("-10%", lines[1].ValueText);

        Assert.Same(SkillEffectInfo.None, views.Get("unknown"));
    }

    [Fact]
    public void Apex_drawbacks_read_as_penalties_and_modifiers_keep_their_targets()
    {
        var format = new UiNumberFormat(Text);
        var stomp = new SkillDefinition("stomp", "stone", "Pisada", "", "active", "skill_tree", 14f, 3.5f, 26f, 4.5f, 3.2f, 0f,
            """{"behavior":"area_slam","windup_s":0.1,"active_s":0.1,"recovery_s":0.2,"knockback_m":2.0,"ignore_frontal_armor":true}""", null, null, null);
        // V61 apex: two gains and two drawbacks (damage down, cooldown up), and a modifier of the stomp.
        var apex = new SkillDefinition("apex", "stone", "Ápice", "", "passive", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_area_mult":1.08,"sap_cost_mult":0.90,"bonus_damage_mult":0.90,"cooldown_mult":1.10}""", null, null, null);
        var modifier = new SkillDefinition("mod", "stone", "Modificador", "", "modifier", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"target_skill_ids":["stomp"],"bonus_damage_mult":1.15}""", null, null, null);
        var data = new GameDataSet([], [], [], [], [], [], [], skills: [stomp, apex, modifier]);
        var views = new SkillEffectViews(SkillEffectCatalog.Build(data, AbilityRegistry.CreateDefault(), ContentValidationMode.Strict));
        var lines = new List<StatLine>();

        SkillStatsPresenter.Collect(apex, views.Get("apex"), isActive: false, format, lines);
        var tones = lines.ToDictionary(l => l.LabelKey, l => l.Tone);
        Assert.Equal(StatTone.Penalty, tones["ui.skill.passive_damage"]);
        Assert.Equal(StatTone.Penalty, tones["ui.skill.passive_cooldown"]);
        Assert.NotEqual(StatTone.Penalty, tones["ui.skill.passive_area"]);
        Assert.NotEqual(StatTone.Penalty, tones["ui.skill.passive_sap_cost"]);
        Assert.Equal("-10%", lines.Single(l => l.LabelKey == "ui.skill.passive_damage").ValueText);
        Assert.Equal("+10%", lines.Single(l => l.LabelKey == "ui.skill.passive_cooldown").ValueText);

        Assert.False(views.Get("apex").IsModifier);
        Assert.True(views.Get("mod").IsModifier);
        Assert.Equal(["stomp"], views.Get("mod").TargetSkillIds);
        Assert.Empty(views.Get("stomp").TargetSkillIds);
    }

    [Fact]
    public void Skill_tree_labels_and_reasons_exist_in_pt_BR()
    {
        // D10: tree passives read "Habilidade Passiva", modifiers "Modificador"; the village mastery keeps its label.
        Assert.Equal("Habilidade Passiva", Text.Get("ui.skill.kind_passive"));
        Assert.Equal("Modificador", Text.Get("ui.skill.kind_modifier"));
        Assert.Equal("Maestria Passiva", Text.Get("ui.skill.kind_mastery"));
        foreach (string key in new[]
                 {
                     "ui.skill.cost_points", "ui.skill.action_unlock_points", "ui.skill.reason_points_cost",
                     "ui.skill.how_modifier", "ui.skill.targets_separator", "ui.skill.action_tree_passive",
                     "ui.skill.action_modifier", "ui.status.passives_group_title", "ui.status.passives_group_line",
                 })
            Assert.True(Text.ContainsKey(key), key);
    }

    [Fact]
    public void Shop_failures_map_to_existing_player_text()
    {
        foreach (string? reason in new[] { "bag_full", "insufficient_amber", "insufficient_stock", "mission_prerequisite_not_met", "item_not_sellable", "shop_not_found", null })
        {
            string key = RpgSessionController.ShopFailureTextKey(reason);
            Assert.True(Text.ContainsKey(key), $"Missing text for shop failure '{reason}' ({key}).");
        }
        Assert.Equal("ui.toast.bag_full", RpgSessionController.ShopFailureTextKey("bag_full"));
    }
}
