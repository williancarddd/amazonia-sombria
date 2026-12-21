using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.UI.Presenters;
using AmazoniaSombria.Infrastructure.Localization;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// PI-6 control-hint cleanup: leftover key-name strings route through <see cref="ControlHints"/>,
/// <c>ui.key.Skill1</c> does not bake a mouse button name, and the unused <c>ui.hud.amber</c> key is gone.
/// </summary>
public sealed class Pi6ControlHintTests
{
    private static readonly JsonTextProvider Text = new(Path.Combine(TestPaths.RepoRoot, "Content", "Localization", "pt-BR.json"));

    [Fact]
    public void Loading_tip5_formats_dodge_and_jump_and_follows_rebinds()
    {
        var bindings = new InputBindings();
        var keys = new KeyLabels(Text, bindings);

        string initial = keys.Hint(ControlHints.LoadingTip5);
        Assert.Contains(KeyDisplay.For(Text, Keys.LeftControl), initial, StringComparison.Ordinal);
        Assert.Contains(KeyDisplay.For(Text, Keys.Space), initial, StringComparison.Ordinal);
        Assert.DoesNotContain("{", initial, StringComparison.Ordinal);

        Assert.True(bindings.TryRebind(GameAction.Dodge, Keys.V).Changed);
        Assert.True(bindings.TryRebind(GameAction.Jump, Keys.B).Changed);

        string rebound = keys.Hint(ControlHints.LoadingTip5);
        Assert.Contains("V", rebound, StringComparison.Ordinal);
        Assert.Contains("B", rebound, StringComparison.Ordinal);
        Assert.DoesNotContain(KeyDisplay.For(Text, Keys.LeftControl), rebound, StringComparison.Ordinal);
        Assert.DoesNotContain(KeyDisplay.For(Text, Keys.Space), rebound, StringComparison.Ordinal);
    }

    [Fact]
    public void Manual_primary_skill_desc_formats_left_mouse_and_cancel_keys()
    {
        var keys = new KeyLabels(Text, new InputBindings());

        string text = keys.Hint(ControlHints.ManualPrimarySkillDesc);
        Assert.Contains(Text.Get("ui.mousename.Left"), text, StringComparison.Ordinal);
        Assert.Contains(KeyDisplay.For(Text, Keys.Escape), text, StringComparison.Ordinal);
        Assert.DoesNotContain("{", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Skill1_label_has_no_hardcoded_key_name_and_unused_hud_amber_is_removed()
    {
        string skill1 = Text.Get("ui.key.Skill1");
        Assert.DoesNotContain(Text.Get("ui.mousename.Right"), skill1, StringComparison.Ordinal);
        Assert.DoesNotContain(Text.Get("ui.mousename.Left"), skill1, StringComparison.Ordinal);
        Assert.False(Text.ContainsKey("ui.hud.amber"), "Unused key 'ui.hud.amber' should not exist in pt-BR.json.");
    }
}
