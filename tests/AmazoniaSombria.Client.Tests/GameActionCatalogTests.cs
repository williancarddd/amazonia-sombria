using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Scenes.Settings;
using AmazoniaSombria.Infrastructure.Localization;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>
/// The single action table (R6-04) keeps Settings, the Manual and pt-BR.json in sync: these tests are the sync rule.
/// </summary>
public sealed class GameActionCatalogTests
{
    private static readonly JsonTextProvider Text = new(Path.Combine(TestPaths.RepoRoot, "Content", "Localization", "pt-BR.json"));

    [Fact]
    public void EveryGameAction_HasExactlyOneEntry()
    {
        foreach (var action in Enum.GetValues<GameAction>())
            Assert.Equal(action, GameActionCatalog.Get(action).Action);
        Assert.Equal(Enum.GetValues<GameAction>().Length, GameActionCatalog.All.Count);
    }

    [Fact]
    public void EveryGameAction_DeclaredTextKeysExistInPtBr()
    {
        foreach (var info in GameActionCatalog.All)
        {
            if (info.LabelKey is { } label)
                Assert.True(Text.ContainsKey(label), $"{info.Action}: missing pt-BR key '{label}'.");
            if (info.DescriptionKey is { } description)
                Assert.True(Text.ContainsKey(description), $"{info.Action}: missing pt-BR key '{description}'.");

            // Anything the player can see (Settings list, Manual keyboard) needs both a label and a description.
            if (info.Rebindable || info.ShownOnManualKeyboard)
            {
                Assert.True(info.LabelKey is not null, $"{info.Action} is shown to the player but has no label key.");
                Assert.True(info.DescriptionKey is not null, $"{info.Action} is shown to the player but has no description key.");
            }
        }
    }

    [Fact]
    public void ManualRows_TextKeysExistAndEveryVisibleActionHasARow()
    {
        var inRows = new HashSet<GameAction>();
        foreach (var row in GameActionCatalog.ManualRows)
        {
            Assert.True(Text.ContainsKey(row.ShortLabelKey), $"Missing pt-BR key '{row.ShortLabelKey}'.");
            Assert.True(Text.ContainsKey(row.DescriptionKey), $"Missing pt-BR key '{row.DescriptionKey}'.");
            Assert.NotEmpty(row.Actions);
            inRows.UnionWith(row.Actions);
        }

        foreach (var info in GameActionCatalog.All)
        {
            if (info.Rebindable || info.ShownOnManualKeyboard)
                Assert.True(inRows.Contains(info.Action), $"{info.Action} is rebindable/shown but no Manual card row lists it.");
        }
    }

    [Fact]
    public void RebindableActions_AllHaveADefaultKey()
    {
        var bindings = new InputBindings();
        foreach (var action in GameActionCatalog.RebindableActions)
            Assert.NotEqual(Keys.None, bindings.GetKey(action));
    }

    [Fact]
    public void ManualCards_FitTheirRowsAtTheVirtualLayout()
    {
        // Cards size to their content; a new row must not squeeze a card below a legible row height.
        int cardsArea = ManualInputDiagram.CardsAreaHeight(SettingsScene.ContentAreaHeight);
        foreach (var category in new[] { ManualCategory.Movement, ManualCategory.Combat, ManualCategory.World })
        {
            int rows = ManualInputDiagram.RowsInCategory(category);
            Assert.True(rows > 0, $"Card {category} has no rows.");
            int step = ManualInputDiagram.SummaryRowStep(cardsArea, rows);
            Assert.True(step >= ManualInputDiagram.MinSummaryRowStepPx,
                $"Card {category} holds {rows} rows of {step} px; below {ManualInputDiagram.MinSummaryRowStepPx} px they overflow.");
        }
    }

    [Fact]
    public void KeyDisplay_EveryManualKeyboardKeyHasAPlayerFacingName()
    {
        // R6-11: no framework identifier ("D5", "OemMinus", "Back") may reach the screen.
        foreach (var key in ManualInputDiagram.KeyboardKeys)
            AssertReadableName(key);
    }

    [Theory]
    [InlineData(Keys.D0)]
    [InlineData(Keys.D5)]
    [InlineData(Keys.D9)]
    [InlineData(Keys.Delete)]
    [InlineData(Keys.Back)]
    [InlineData(Keys.Tab)]
    [InlineData(Keys.NumPad1)]
    [InlineData(Keys.OemMinus)]
    [InlineData(Keys.OemComma)]
    [InlineData(Keys.Left)]
    [InlineData(Keys.PageDown)]
    public void KeyDisplay_CommonRebindTargetsHaveNames(Keys key)
    {
        Assert.True(Text.ContainsKey(KeyDisplay.LookupKey(key)), $"Missing pt-BR name for {key}.");
        AssertReadableName(key);
    }

    [Fact]
    public void KeyNameEntries_NameRealKeys()
    {
        // Catches typos: every ui.keyname.* entry must be a MonoGame key, or it never shows.
        foreach (var entry in Text.AllEntries.Keys.Where(k => k.StartsWith("ui.keyname.", StringComparison.Ordinal)))
            Assert.True(Enum.TryParse<Keys>(entry["ui.keyname.".Length..], out _), $"'{entry}' is not a Keys name.");
    }

    private static void AssertReadableName(Keys key)
    {
        string name = KeyDisplay.For(Text, key);
        bool hasEntry = Text.ContainsKey(KeyDisplay.LookupKey(key));
        bool frameworkNameIsTheCap = name.Length == 1 || (name.Length <= 3 && name[0] == 'F' && name[1..].All(char.IsDigit));
        Assert.True(hasEntry || frameworkNameIsTheCap, $"{key} shows as '{name}', which is a framework name.");
    }
}

internal static class TestPaths
{
    public static string RepoRoot { get; } = FindRepoRoot();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AmazoniaSombria.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root containing AmazoniaSombria.sln.");
    }
}
