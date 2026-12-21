namespace AmazoniaSombria.Client.Scenes.Profiles;

/// <summary>
/// The two-step delete of a saved profile (R6-06). Apagar (button or Del) opens the confirmation with the keyboard
/// focus on Cancelar; only Confirmar deletes, by click or by Enter while it has the focus. While it is open every arrow
/// (and A/D, W/S) moves the focus between Confirmar (left) and Cancelar (right), so the keyboard stays on the two
/// buttons. Del again, Esc, or Enter on Cancelar close it, so no sequence of the delete key alone ever deletes.
/// </summary>
internal sealed class ProfileDeleteConfirmation
{
    /// <summary>Zero-based slot whose confirmation is open, or -1.</summary>
    public int PendingSlot { get; private set; } = -1;

    /// <summary>True when the keyboard focus is on Confirmar (false: on Cancelar).</summary>
    public bool ConfirmFocused { get; private set; }

    public bool IsOpen => PendingSlot >= 0;

    public bool IsOpenFor(int slot) => IsOpen && PendingSlot == slot;

    /// <summary>Opens the confirmation on <paramref name="slot"/>, focus on Cancelar.</summary>
    public void Open(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        PendingSlot = slot;
        ConfirmFocused = false;
    }

    public void Close()
    {
        PendingSlot = -1;
        ConfirmFocused = false;
    }

    /// <summary>
    /// The delete key on <paramref name="slot"/>: opens the confirmation, or closes it when it is already open there.
    /// Returns true when it opened. It never deletes.
    /// </summary>
    public bool ToggleWithDeleteKey(int slot)
    {
        if (IsOpenFor(slot))
        {
            Close();
            return false;
        }
        Open(slot);
        return true;
    }

    /// <summary>Moves the keyboard focus to Confirmar (true) or Cancelar (false) while the confirmation is open.</summary>
    public void Focus(bool confirm)
    {
        if (IsOpen)
            ConfirmFocused = confirm;
    }

    /// <summary>Up or down while open: the focus goes to the other button.</summary>
    public void ToggleFocus() => Focus(!ConfirmFocused);

    /// <summary>
    /// Enter while open: closes the confirmation and returns the slot to delete when Confirmar had the focus, or -1
    /// (Cancelar had it, or nothing was open).
    /// </summary>
    public int ActivateFocused()
    {
        int slot = IsOpen && ConfirmFocused ? PendingSlot : -1;
        Close();
        return slot;
    }
}
