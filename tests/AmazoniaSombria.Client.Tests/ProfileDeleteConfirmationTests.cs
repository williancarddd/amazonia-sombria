using AmazoniaSombria.Client.Scenes.Profiles;
using Xunit;

namespace AmazoniaSombria.Client.Tests;

/// <summary>R6-06: deleting a saved profile always goes through the Confirmar button.</summary>
public sealed class ProfileDeleteConfirmationTests
{
    [Fact]
    public void Pressing_delete_twice_closes_the_confirmation_instead_of_deleting()
    {
        var confirmation = new ProfileDeleteConfirmation();

        Assert.True(confirmation.ToggleWithDeleteKey(1));
        Assert.True(confirmation.IsOpenFor(1));
        Assert.False(confirmation.ConfirmFocused);

        Assert.False(confirmation.ToggleWithDeleteKey(1));
        Assert.False(confirmation.IsOpen);
        Assert.Equal(-1, confirmation.ActivateFocused());
    }

    [Fact]
    public void Enter_with_the_initial_focus_presses_Cancelar()
    {
        var confirmation = new ProfileDeleteConfirmation();
        confirmation.ToggleWithDeleteKey(2);

        Assert.Equal(-1, confirmation.ActivateFocused());
        Assert.False(confirmation.IsOpen);
    }

    [Fact]
    public void Enter_deletes_only_after_the_focus_moved_to_Confirmar()
    {
        var confirmation = new ProfileDeleteConfirmation();
        confirmation.ToggleWithDeleteKey(0);
        confirmation.Focus(confirm: true);
        confirmation.Focus(confirm: false);
        confirmation.Focus(confirm: true);

        Assert.True(confirmation.ConfirmFocused);
        Assert.Equal(0, confirmation.ActivateFocused());
        Assert.False(confirmation.IsOpen);
    }

    [Fact]
    public void Up_and_down_switch_the_focus_between_the_two_buttons()
    {
        var confirmation = new ProfileDeleteConfirmation();
        confirmation.ToggleFocus();
        Assert.False(confirmation.ConfirmFocused); // nothing open: ignored

        confirmation.Open(1);
        confirmation.ToggleFocus();
        Assert.True(confirmation.ConfirmFocused);
        confirmation.ToggleFocus();
        Assert.False(confirmation.ConfirmFocused);
        Assert.True(confirmation.IsOpenFor(1));
    }

    [Fact]
    public void Reopening_starts_on_Cancelar_again_and_focus_is_ignored_while_closed()
    {
        var confirmation = new ProfileDeleteConfirmation();
        confirmation.Focus(confirm: true);
        Assert.False(confirmation.ConfirmFocused);

        confirmation.Open(1);
        confirmation.Focus(confirm: true);
        confirmation.Close();
        confirmation.Open(1);

        Assert.False(confirmation.ConfirmFocused);
        Assert.Equal(-1, confirmation.ActivateFocused());
    }

    [Fact]
    public void Delete_on_another_card_moves_the_confirmation_there()
    {
        var confirmation = new ProfileDeleteConfirmation();
        confirmation.ToggleWithDeleteKey(0);
        confirmation.Focus(confirm: true);

        Assert.True(confirmation.ToggleWithDeleteKey(2));
        Assert.True(confirmation.IsOpenFor(2));
        Assert.False(confirmation.ConfirmFocused);
    }
}
