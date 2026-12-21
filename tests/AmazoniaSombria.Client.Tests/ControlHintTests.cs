using System.Globalization;
using System.Text.RegularExpressions;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Scenes.Settings;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Infrastructure.Localization;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// Every hint that names a key is a template filled from the bindings (ControlHints), and Space appears only where it
/// confirms (V52): the front-end menus and the dialogue.
/// </summary>
public sealed partial class ControlHintTests
{
    private static readonly JsonTextProvider Text = new(Path.Combine(TestPaths.RepoRoot, "Content", "Localization", "pt-BR.json"));

    public static TheoryData<string> AllHints()
    {
        var data = new TheoryData<string>();
        foreach (var hint in ControlHints.All)
            data.Add(hint.TemplateKey);
        return data;
    }

    private static ControlHint Hint(string templateKey) => ControlHints.All.Single(h => h.TemplateKey == templateKey);

    [Theory]
    [MemberData(nameof(AllHints))]
    public void Each_template_has_exactly_one_placeholder_per_key(string templateKey)
    {
        var hint = Hint(templateKey);
        Assert.True(Text.ContainsKey(templateKey), $"Missing pt-BR key '{templateKey}'.");

        var indices = Placeholder().Matches(Text.Get(templateKey))
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .Distinct()
            .Order()
            .ToArray();
        Assert.Equal(Enumerable.Range(0, hint.Keys.Count), indices);

        string formatted = new KeyLabels(Text, new InputBindings()).Hint(hint);
        Assert.DoesNotContain("{", formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_hint_is_listed_once()
    {
        Assert.Equal(ControlHints.All.Count, ControlHints.All.Select(h => h.TemplateKey).Distinct().Count());
        Assert.All(ControlHints.InGameModals, h => Assert.Contains(h, ControlHints.All));
    }

    [Fact]
    public void In_game_modals_never_offer_Space_as_a_confirm()
    {
        var keys = new KeyLabels(Text, new InputBindings());
        string space = KeyDisplay.For(Text, Keys.Space);
        foreach (var hint in ControlHints.InGameModals)
        {
            Assert.DoesNotContain(hint.Keys, k => k.Action == GameAction.MenuConfirm);
            Assert.DoesNotContain(space, keys.Hint(hint), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("ui.profiles.hint")]
    [InlineData("ui.prologue.hint")]
    [InlineData("ui.settings.controls_hint")]
    [InlineData("ui.panel.dialogue_hint")]
    public void Front_end_menus_and_dialogue_offer_Enter_and_Space(string templateKey)
    {
        string text = new KeyLabels(Text, new InputBindings()).Hint(Hint(templateKey));

        Assert.Contains(KeyDisplay.For(Text, Keys.Enter), text, StringComparison.Ordinal);
        Assert.Contains(KeyDisplay.For(Text, Keys.Space), text, StringComparison.Ordinal);
    }

    [Fact]
    public void Hints_naming_a_rebindable_key_follow_the_rebind()
    {
        var bindings = new InputBindings();
        var keys = new KeyLabels(Text, bindings);
        Assert.Contains("1-7", keys.Hint(ControlHints.SettingsCastModeTooltip), StringComparison.Ordinal);

        bindings.TryRebind(GameAction.Skill1, Keys.Z);

        Assert.Contains("Z-7", keys.Hint(ControlHints.SettingsCastModeTooltip), StringComparison.Ordinal);
    }

    [Fact]
    public void Manual_right_button_title_names_the_mouse_button_from_the_text()
    {
        var diagram = new ManualInputDiagram(Text, null!, null!, new InputBindings());

        string title = diagram.RightButtonTitle();

        Assert.Contains(Text.Get("ui.mousename.Right"), title, StringComparison.Ordinal);
        Assert.DoesNotContain("{", title, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{(\d+)\}")]
    private static partial Regex Placeholder();
}
