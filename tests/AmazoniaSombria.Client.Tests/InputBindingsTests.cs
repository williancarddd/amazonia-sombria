using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Infrastructure.Settings;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>Rebinding rules (R6-03, V25): automatic swap, the Q/E turntable exception, reserved keys and persistence.</summary>
public sealed class InputBindingsTests
{
    [Fact]
    public void TryRebind_FreeKey_Assigns()
    {
        var bindings = new InputBindings();
        int version = bindings.Version;

        var result = bindings.TryRebind(GameAction.UseTool, Keys.G);

        Assert.Equal(RebindOutcome.Assigned, result.Outcome);
        Assert.Equal(Keys.G, bindings.GetKey(GameAction.UseTool));
        Assert.NotEqual(version, bindings.Version);
    }

    [Fact]
    public void TryRebind_KeyOfAnotherAction_SwapsTheTwo()
    {
        var bindings = new InputBindings();

        // The old habit: Dodge on Space, where Jump lives.
        var result = bindings.TryRebind(GameAction.Dodge, Keys.Space);

        Assert.Equal(RebindOutcome.Swapped, result.Outcome);
        Assert.Equal(GameAction.Jump, result.Other);
        Assert.Equal(Keys.LeftControl, result.OtherNewKey);
        Assert.Equal(Keys.Space, bindings.GetKey(GameAction.Dodge));
        Assert.Equal(Keys.LeftControl, bindings.GetKey(GameAction.Jump));
    }

    [Fact]
    public void TryRebind_TurntableKeysMayShareWithGameplay_TheDocumentedQEPair()
    {
        var bindings = new InputBindings();

        // Interact takes Q from the heal extract; the Bornal's rotate-left key (also Q) is read in another context.
        var result = bindings.TryRebind(GameAction.Interact, Keys.Q);

        Assert.Equal(RebindOutcome.Swapped, result.Outcome);
        Assert.Equal(GameAction.QuickHealHealth, result.Other);
        Assert.Equal(Keys.E, bindings.GetKey(GameAction.QuickHealHealth));
        Assert.Equal(Keys.Q, bindings.GetKey(GameAction.RotatePreviewLeft));
        Assert.Equal(Keys.E, bindings.GetKey(GameAction.RotatePreviewRight));
    }

    [Fact]
    public void TryRebind_TurntableKeysClashWithEachOther()
    {
        var bindings = new InputBindings();

        var result = bindings.TryRebind(GameAction.RotatePreviewLeft, Keys.E);

        Assert.Equal(RebindOutcome.Swapped, result.Outcome);
        Assert.Equal(GameAction.RotatePreviewRight, result.Other);
        Assert.Equal(Keys.E, bindings.GetKey(GameAction.RotatePreviewLeft));
        Assert.Equal(Keys.Q, bindings.GetKey(GameAction.RotatePreviewRight));
        Assert.Equal(Keys.E, bindings.GetKey(GameAction.Interact)); // gameplay keeps its key
    }

    [Fact]
    public void TryRebind_KeyHeldInTwoContexts_IsRefusedWithoutChanges()
    {
        var bindings = new InputBindings();
        var before = bindings.Export();

        // B → Q would have to move both the heal extract (world) and the Bornal rotation (turntable) at once.
        var result = bindings.TryRebind(GameAction.ToggleBag, Keys.Q);

        Assert.Equal(RebindOutcome.RejectedConflict, result.Outcome);
        Assert.Equal(before, bindings.Export());
    }

    [Theory]
    [InlineData(Keys.Enter)]
    [InlineData(Keys.Escape)]
    [InlineData(Keys.Up)]
    [InlineData(Keys.Down)]
    [InlineData(Keys.Left)]
    [InlineData(Keys.Right)]
    [InlineData(Keys.F3)]
    [InlineData(Keys.F12)]
    public void TryRebind_ReservedKey_IsRejected(Keys reserved)
    {
        var bindings = new InputBindings();

        var result = bindings.TryRebind(GameAction.Interact, reserved);

        Assert.Equal(RebindOutcome.RejectedReserved, result.Outcome);
        Assert.False(result.Changed);
        Assert.Equal(Keys.E, bindings.GetKey(GameAction.Interact));
    }

    [Fact]
    public void TryRebind_FixedUiAction_IsRejected()
    {
        var bindings = new InputBindings();

        Assert.Equal(RebindOutcome.RejectedFixedAction, bindings.TryRebind(GameAction.Confirm, Keys.X).Outcome);
        Assert.Equal(RebindOutcome.RejectedFixedAction, bindings.TryRebind(GameAction.NavigateUp, Keys.I).Outcome);
        Assert.Equal(Keys.Enter, bindings.GetKey(GameAction.Confirm));
    }

    [Fact]
    public void Defaults_HaveNoClashInsideAContext()
    {
        var bindings = new InputBindings();
        var actions = GameActionCatalog.RebindableActions;
        for (int i = 0; i < actions.Count; i++)
        {
            for (int j = i + 1; j < actions.Count; j++)
            {
                if (!GameActionCatalog.SharesContext(GameActionCatalog.Get(actions[i]), GameActionCatalog.Get(actions[j])))
                    continue;
                Assert.True(bindings.GetKey(actions[i]) != bindings.GetKey(actions[j]),
                    $"{actions[i]} and {actions[j]} share {bindings.GetKey(actions[i])} in a common context.");
            }
        }
    }

    [Fact]
    public void Rebind_PersistsThroughSettingsFileAndReloads()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"amazonia-bindings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var bindings = new InputBindings();
            bindings.TryRebind(GameAction.Dodge, Keys.Space);   // swap with Jump
            bindings.TryRebind(GameAction.UseTool, Keys.NumPad1);

            var store = new JsonSettingsStore(Path.Combine(dir, "settings.json"));
            store.Save(new UserSettings(KeyBindings: bindings.Export()));

            var reloaded = new InputBindings();
            reloaded.Import(store.Load().KeyBindings);

            foreach (var action in GameActionCatalog.RebindableActions)
                Assert.Equal(bindings.GetKey(action), reloaded.GetKey(action));
            Assert.Equal(Keys.LeftControl, reloaded.GetKey(GameAction.Jump));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Export_ContainsOnlyRebindableActions()
    {
        var exported = new InputBindings().Export();

        Assert.Equal(GameActionCatalog.RebindableActions.Count, exported.Count);
        Assert.DoesNotContain(nameof(GameAction.Confirm), exported.Keys);
        Assert.DoesNotContain(nameof(GameAction.Pause), exported.Keys);
    }

    [Fact]
    public void Import_IgnoresReservedKeysAndFixedActions()
    {
        var bindings = new InputBindings();
        bindings.Import(new Dictionary<string, string>
        {
            ["Jump"] = "Enter",       // reserved: Confirm
            ["Interact"] = "Up",      // reserved: movement arrow
            ["Confirm"] = "X",        // fixed action
            ["Sprint"] = "RightShift",
        });

        Assert.Equal(Keys.Space, bindings.GetKey(GameAction.Jump));
        Assert.Equal(Keys.E, bindings.GetKey(GameAction.Interact));
        Assert.Equal(Keys.Enter, bindings.GetKey(GameAction.Confirm));
        Assert.Equal(Keys.RightShift, bindings.GetKey(GameAction.Sprint));
    }

    [Fact]
    public void Import_LegacyProfileClash_UntouchedActionTakesTheVacatedKey()
    {
        // R6-03: a pre-Jump profile with Sprint=LeftControl and the old Dodge=Space default. The migration resets
        // Dodge to LeftControl, which Sprint holds; Dodge then takes Sprint's vacated LeftShift.
        var bindings = new InputBindings();
        bindings.Import(new Dictionary<string, string>
        {
            ["Sprint"] = "LeftControl",
            ["Dodge"] = "Space",
        });

        Assert.Equal(Keys.LeftControl, bindings.GetKey(GameAction.Sprint));
        Assert.Equal(Keys.LeftShift, bindings.GetKey(GameAction.Dodge));
        Assert.Equal(Keys.Space, bindings.GetKey(GameAction.Jump));
    }

    [Fact]
    public void FixedUiKeys_SurviveARebindOfMovement()
    {
        // V26: after MoveUp moves to I, W still navigates menus and the arrow still moves.
        var bindings = new InputBindings();
        bindings.TryRebind(GameAction.MoveUp, Keys.I);

        Assert.Contains(Keys.W, InputBindings.GetFixedKeys(GameAction.NavigateUp));
        Assert.Contains(Keys.Up, InputBindings.GetFixedKeys(GameAction.NavigateUp));
        Assert.Contains(Keys.Up, InputBindings.GetFixedKeys(GameAction.MoveUp));
        Assert.Contains(Keys.Delete, InputBindings.GetFixedKeys(GameAction.DeleteEntry));
    }

    [Fact]
    public void ConfirmKeys_SpaceOnlyInTheMenuConfirm()
    {
        // V52: in-game modals confirm on Enter only; front-end menus and dialogue also take Space.
        Assert.Equal([Keys.Enter], InputBindings.GetFixedKeys(GameAction.Confirm));
        Assert.Equal([Keys.Enter, Keys.Space], InputBindings.GetFixedKeys(GameAction.MenuConfirm));
        Assert.False(InputBindings.IsReserved(Keys.Space)); // still Jump's default (D32)
        Assert.Equal(Keys.Space, new InputBindings().GetKey(GameAction.Jump));
    }

    [Theory]
    [InlineData(GameAction.RotatePreviewLeft, Keys.W)]
    [InlineData(GameAction.RotatePreviewRight, Keys.D)]
    [InlineData(GameAction.ToggleBag, Keys.S)]
    [InlineData(GameAction.ToggleMap, Keys.A)]
    [InlineData(GameAction.RiteOfAshes, Keys.S)]   // the Ash Rite list browses with W/S (R2-D review)
    [InlineData(GameAction.ToggleJournal, Keys.W)] // the journal scrolls its clues with W/S
    public void TryRebind_TurntableKeyOntoTheFixedNavigation_IsRejected(GameAction action, Keys key)
    {
        // The Bornal and the Totem browse with W/A/S/D (V26): a key read there may not take one of those.
        var bindings = new InputBindings();
        var before = bindings.Export();

        var result = bindings.TryRebind(action, key);

        Assert.Equal(RebindOutcome.RejectedReserved, result.Outcome);
        Assert.Equal(before, bindings.Export());
    }

    [Fact]
    public void TryRebind_SwapThatWouldPutANavigationKeyOnATurntableAction_IsRejected()
    {
        // MoveUp → B would hand W to the Bornal toggle, which the Bornal also reads as "navigate up".
        var bindings = new InputBindings();
        var before = bindings.Export();

        var result = bindings.TryRebind(GameAction.MoveUp, Keys.B);

        Assert.Equal(RebindOutcome.RejectedConflict, result.Outcome);
        Assert.Equal(GameAction.ToggleBag, result.Other);
        Assert.Equal(before, bindings.Export());
    }

    [Fact]
    public void TryRebind_MovementMayLeaveWasd_TheMenusKeepIt()
    {
        var bindings = new InputBindings();

        Assert.Equal(RebindOutcome.Assigned, bindings.TryRebind(GameAction.MoveUp, Keys.I).Outcome);
        Assert.Equal(RebindOutcome.Assigned, bindings.TryRebind(GameAction.Interact, Keys.W).Outcome);
        Assert.Equal(Keys.W, bindings.GetKey(GameAction.Interact));
        Assert.Contains(Keys.W, InputBindings.GetFixedKeys(GameAction.NavigateUp));
    }

    [Fact]
    public void Import_LegacyJumpOnEnter_FallsBackToTheDefaultAndIsLogged()
    {
        // A profile saved before W7 reserved Enter for the menus kept Jump on Enter. It is not dropped silently:
        // Jump returns to its default and the change is logged.
        var log = new ListLog();
        var bindings = new InputBindings();

        bindings.Import(new Dictionary<string, string> { ["Jump"] = "Enter" }, log);

        Assert.Equal(Keys.Space, bindings.GetKey(GameAction.Jump));
        Assert.Contains(log.Warnings, w => w.Contains(nameof(GameAction.Jump), StringComparison.Ordinal) &&
                                           w.Contains(nameof(Keys.Enter), StringComparison.Ordinal));
    }

    [Fact]
    public void Import_LegacyJumpOnEnterWithDodgeOnSpace_SwapsTheDefaults()
    {
        // The old swapped layout (Dodge=Space, Jump=Enter): Dodge keeps Space and Jump takes Dodge's vacated
        // LeftControl, as if the player had swapped them in Settings.
        var log = new ListLog();
        var bindings = new InputBindings();

        bindings.Import(new Dictionary<string, string> { ["Dodge"] = "Space", ["Jump"] = "Enter" }, log);

        Assert.Equal(Keys.Space, bindings.GetKey(GameAction.Dodge));
        Assert.Equal(Keys.LeftControl, bindings.GetKey(GameAction.Jump));
        Assert.NotEmpty(log.Warnings);
        AssertNoClash(bindings);
    }

    [Fact]
    public void Import_TwoSavedActionsOnOneKey_TheLaterOneMovesToItsDefault()
    {
        // A hand-edited or corrupted file: Interact and UseTool both on G. Interact comes first in Settings and keeps
        // G; UseTool returns to its default F.
        var log = new ListLog();
        var bindings = new InputBindings();

        bindings.Import(new Dictionary<string, string> { ["Interact"] = "G", ["UseTool"] = "G" }, log);

        Assert.Equal(Keys.G, bindings.GetKey(GameAction.Interact));
        Assert.Equal(Keys.F, bindings.GetKey(GameAction.UseTool));
        Assert.Contains(log.Warnings, w => w.Contains(nameof(GameAction.UseTool), StringComparison.Ordinal));
        AssertNoClash(bindings);
    }

    [Fact]
    public void Import_TwoSavedActionsOnOneKeyWhoseDefaultIsTaken_MovesToAFreeKey()
    {
        // UseTool's default F is also saved for Sprint, so UseTool cannot go home: it takes the first free key.
        var bindings = new InputBindings();

        bindings.Import(new Dictionary<string, string> { ["Interact"] = "G", ["UseTool"] = "G", ["Sprint"] = "F" });

        Assert.Equal(Keys.G, bindings.GetKey(GameAction.Interact));
        Assert.Equal(Keys.F, bindings.GetKey(GameAction.Sprint));
        Assert.NotEqual(Keys.G, bindings.GetKey(GameAction.UseTool));
        Assert.NotEqual(Keys.F, bindings.GetKey(GameAction.UseTool));
        Assert.NotEqual(Keys.None, bindings.GetKey(GameAction.UseTool));
        AssertNoClash(bindings);
    }

    [Fact]
    public void Import_TurntableActionSavedOnANavigationKey_FallsBackToItsDefault()
    {
        var log = new ListLog();
        var bindings = new InputBindings();

        bindings.Import(new Dictionary<string, string> { ["RotatePreviewLeft"] = "W" }, log);

        Assert.Equal(Keys.Q, bindings.GetKey(GameAction.RotatePreviewLeft));
        Assert.NotEmpty(log.Warnings);
    }

    [Fact]
    public void Defaults_NoTurntableActionHoldsANavigationKey()
    {
        var bindings = new InputBindings();
        var navigation = new[] { GameAction.NavigateUp, GameAction.NavigateDown, GameAction.NavigateLeft, GameAction.NavigateRight }
            .SelectMany(InputBindings.GetFixedKeys)
            .ToHashSet();
        foreach (var action in GameActionCatalog.RebindableActions)
        {
            if ((GameActionCatalog.Get(action).Contexts & InputContext.Turntable) != 0)
                Assert.DoesNotContain(bindings.GetKey(action), navigation);
        }
    }

    private static void AssertNoClash(InputBindings bindings)
    {
        var actions = GameActionCatalog.RebindableActions;
        for (int i = 0; i < actions.Count; i++)
        {
            for (int j = i + 1; j < actions.Count; j++)
            {
                if (!GameActionCatalog.SharesContext(GameActionCatalog.Get(actions[i]), GameActionCatalog.Get(actions[j])))
                    continue;
                Assert.True(bindings.GetKey(actions[i]) != bindings.GetKey(actions[j]),
                    $"{actions[i]} and {actions[j]} share {bindings.GetKey(actions[i])}.");
            }
        }
    }

    private sealed class ListLog : ILog
    {
        public List<string> Warnings { get; } = new();

        public void Write(LogLevel level, string category, string message)
        {
            if (level == LogLevel.Warn)
                Warnings.Add(message);
        }
    }
}
