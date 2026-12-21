namespace AmazoniaSombria.Client.Input;

/// <summary>Colour group of an action in Settings and in the in-game Manual.</summary>
public enum ManualCategory
{
    None,
    Movement,
    Combat,
    World,
}

/// <summary>
/// Where an action is read. Two actions clash on a key only when they share a context: the Bornal/Totem
/// turntable keys are read while gameplay input is suspended, which is why they may reuse Q/E (the documented pair).
/// </summary>
[Flags]
public enum InputContext
{
    None = 0,
    World = 1,

    /// <summary>
    /// A modal that reads the fixed W/A/S/D navigation is open (the Bornal and Totem previews, the map, the journal, the
    /// Ash Rite list): the preview rotate keys plus every toggle that closes one of those modals, so none may take
    /// W/A/S/D.
    /// </summary>
    Turntable = 2,
}

/// <summary>Mouse button that drives an action besides (or instead of) a key.</summary>
public enum MouseButtonBinding
{
    None,
    Left,
    Right,
    Middle,
}

/// <summary>How a Manual row prints the keys of its actions: "Q", "WASD", "1-4" or "Q / R".</summary>
public enum ManualBadgeStyle
{
    Single,
    Concat,
    Range,
    Slash,
}

/// <summary>Part of the Manual's mouse drawing a row lights up.</summary>
public enum ManualMouseZone
{
    None,
    LeftButton,
    RightButton,
    ScrollWheel,
}

/// <summary>Metadata of one <see cref="GameAction"/>; keys are pt-BR.json entries (null when never shown).</summary>
public sealed record GameActionInfo(
    GameAction Action,
    string? LabelKey,
    string? DescriptionKey,
    ManualCategory Category,
    bool Rebindable,
    bool ShownOnManualKeyboard,
    InputContext Contexts,
    MouseButtonBinding Mouse = MouseButtonBinding.None);

/// <summary>One line of a Manual card: a short label, a tooltip and the actions whose keys it shows.</summary>
public sealed record ManualRowInfo(
    ManualCategory Category,
    string ShortLabelKey,
    string DescriptionKey,
    IReadOnlyList<GameAction> Actions,
    ManualBadgeStyle Badge = ManualBadgeStyle.Single,
    ManualMouseZone MouseZone = ManualMouseZone.None);

/// <summary>
/// The single table of action metadata (R6-04): Settings' rebind list, the Manual's keyboard map, categories,
/// tooltips and cards all derive from it. Adding an action = one row here, its default key in
/// <see cref="InputBindings"/>, its Manual row below and its pt-BR keys; Client tests check the rest.
/// </summary>
public static class GameActionCatalog
{
    private const InputContext WorldAndTurntable = InputContext.World | InputContext.Turntable;

    /// <summary>Rebindable actions first, in the order Settings lists them.</summary>
    public static IReadOnlyList<GameActionInfo> All { get; } =
    [
        // Movement only: the modals browse with the fixed Navigate* keys (V26), so a rebind of movement cannot reach them.
        new(GameAction.MoveUp, "ui.key.MoveUp", "ui.manual.move_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.MoveDown, "ui.key.MoveDown", "ui.manual.move_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.MoveLeft, "ui.key.MoveLeft", "ui.manual.move_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.MoveRight, "ui.key.MoveRight", "ui.manual.move_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.Sprint, "ui.key.Sprint", "ui.manual.sprint_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.Dodge, "ui.key.Dodge", "ui.manual.dodge_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.Jump, "ui.key.Jump", "ui.manual.jump_desc", ManualCategory.Movement, true, true, InputContext.World),
        new(GameAction.MarkTarget, "ui.key.MarkTarget", "ui.manual.mark_target_desc", ManualCategory.Combat, true, true, InputContext.World, MouseButtonBinding.Middle),
        new(GameAction.Interact, "ui.key.Interact", "ui.manual.interact_desc", ManualCategory.World, true, true, InputContext.World),
        new(GameAction.Skill1, "ui.key.Skill1", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.Skill2, "ui.key.Skill2", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.Skill3, "ui.key.Skill3", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.Skill4, "ui.key.Skill4", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.Skill5, "ui.key.Skill5", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.Skill6, "ui.key.Skill6", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.Skill7, "ui.key.Skill7", "ui.manual.skills_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.QuickHealHealth, "ui.key.QuickHealHealth", "ui.manual.extracts_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.QuickHealSap, "ui.key.QuickHealSap", "ui.manual.extracts_desc", ManualCategory.Combat, true, true, InputContext.World),
        new(GameAction.UseTool, "ui.key.UseTool", "ui.manual.tool_desc", ManualCategory.Combat, true, true, InputContext.World),
        // Read inside the Bornal too (it closes the Bornal), so it clashes with the turntable keys.
        new(GameAction.ToggleBag, "ui.key.ToggleBag", "ui.manual.bag_desc", ManualCategory.World, true, true, WorldAndTurntable),
        new(GameAction.RotatePreviewLeft, "ui.key.RotatePreviewLeft", "ui.manual.bag_rotate_desc", ManualCategory.Combat, true, false, InputContext.Turntable),
        new(GameAction.RotatePreviewRight, "ui.key.RotatePreviewRight", "ui.manual.bag_rotate_desc", ManualCategory.Combat, true, false, InputContext.Turntable),
        // Also switches the Totem between its Paths and Guide tabs.
        new(GameAction.ToggleMap, "ui.key.ToggleMap", "ui.manual.map_desc", ManualCategory.World, true, true, WorldAndTurntable),
        new(GameAction.ToggleSkillTree, "ui.key.ToggleSkillTree", "ui.manual.tree_desc", ManualCategory.World, true, true, InputContext.World),
        // Read inside the journal (it closes it) while W/S scroll its clues.
        new(GameAction.ToggleJournal, "ui.key.ToggleJournal", "ui.manual.journal_desc", ManualCategory.World, true, true, WorldAndTurntable),
        new(GameAction.QuickSave, "ui.key.QuickSave", "ui.manual.save_desc", ManualCategory.World, true, true, InputContext.World),
        // Read inside the Ash Rite list (it closes it) while W/S choose a village.
        new(GameAction.RiteOfAshes, "ui.key.RiteOfAshes", "ui.manual.ash_rite_desc", ManualCategory.World, true, true, WorldAndTurntable),

        // Fixed: mouse buttons, pause and the menu keys (V26, V52), plus the DEBUG-only F3/F12. Their keys reach the
        // player only through hint templates (UI/Presenters/ControlHints), never as rows of Settings or the Manual.
        new(GameAction.MoveClick, "ui.manual.move_click_key", "ui.manual.move_click_desc", ManualCategory.Movement, false, false, InputContext.World, MouseButtonBinding.Left),
        new(GameAction.Attack, "ui.manual.attack_key", "ui.manual.attack_desc", ManualCategory.Combat, false, false, InputContext.World, MouseButtonBinding.Right),
        new(GameAction.UiClick, null, null, ManualCategory.None, false, false, InputContext.None),
        new(GameAction.Pause, "ui.pause.title", "ui.manual.pause_desc", ManualCategory.World, false, true, InputContext.World),
        // Enter: confirms in the in-game modals (V52).
        new(GameAction.Confirm, null, null, ManualCategory.None, false, false, InputContext.None),
        // Enter or Space: confirms in the front-end menus and advances dialogue (V52).
        new(GameAction.MenuConfirm, null, null, ManualCategory.None, false, false, InputContext.None),
        new(GameAction.Cancel, null, null, ManualCategory.None, false, false, InputContext.None),
        // W/A/S/D and the arrows browse every menu and modal, including the Bornal grid and the Totem paths.
        new(GameAction.NavigateUp, null, null, ManualCategory.None, false, false, InputContext.Turntable),
        new(GameAction.NavigateDown, null, null, ManualCategory.None, false, false, InputContext.Turntable),
        new(GameAction.NavigateLeft, null, null, ManualCategory.None, false, false, InputContext.Turntable),
        new(GameAction.NavigateRight, null, null, ManualCategory.None, false, false, InputContext.Turntable),
        new(GameAction.DeleteEntry, null, null, ManualCategory.None, false, false, InputContext.None),
        new(GameAction.ToggleDebugOverlay, null, null, ManualCategory.None, false, false, InputContext.None),
        new(GameAction.CaptureScreenshot, null, null, ManualCategory.None, false, false, InputContext.None),
    ];

    /// <summary>The Manual's three cards, top to bottom; each row lists the actions whose keys it shows.</summary>
    public static IReadOnlyList<ManualRowInfo> ManualRows { get; } =
    [
        new(ManualCategory.Movement, "ui.manual.short.move", "ui.manual.move_desc",
            [GameAction.MoveUp, GameAction.MoveLeft, GameAction.MoveDown, GameAction.MoveRight], ManualBadgeStyle.Concat),
        new(ManualCategory.Movement, "ui.manual.short.move_click", "ui.manual.move_click_desc",
            [GameAction.MoveClick], MouseZone: ManualMouseZone.LeftButton),
        new(ManualCategory.Movement, "ui.manual.short.sprint", "ui.manual.sprint_desc", [GameAction.Sprint]),
        new(ManualCategory.Movement, "ui.manual.short.dodge", "ui.manual.dodge_desc", [GameAction.Dodge]),
        new(ManualCategory.Movement, "ui.manual.short.jump", "ui.manual.jump_desc", [GameAction.Jump]),

        new(ManualCategory.Combat, "ui.manual.short.attack", "ui.manual.attack_desc", [GameAction.Attack],
            MouseZone: ManualMouseZone.RightButton),
        new(ManualCategory.Combat, "ui.manual.short.skills", "ui.manual.skills_desc",
            [GameAction.Skill1, GameAction.Skill2, GameAction.Skill3, GameAction.Skill4, GameAction.Skill5, GameAction.Skill6, GameAction.Skill7], ManualBadgeStyle.Range),
        new(ManualCategory.Combat, "ui.manual.short.mark_target", "ui.manual.mark_target_desc", [GameAction.MarkTarget],
            MouseZone: ManualMouseZone.ScrollWheel),
        new(ManualCategory.Combat, "ui.manual.short.extracts", "ui.manual.extracts_desc",
            [GameAction.QuickHealHealth, GameAction.QuickHealSap], ManualBadgeStyle.Slash),
        new(ManualCategory.Combat, "ui.manual.short.tool", "ui.manual.tool_desc", [GameAction.UseTool]),
        new(ManualCategory.Combat, "ui.manual.short.bag_rotate", "ui.manual.bag_rotate_desc",
            [GameAction.RotatePreviewLeft, GameAction.RotatePreviewRight], ManualBadgeStyle.Slash),

        new(ManualCategory.World, "ui.manual.short.interact", "ui.manual.interact_desc", [GameAction.Interact]),
        new(ManualCategory.World, "ui.manual.short.bag", "ui.manual.bag_desc", [GameAction.ToggleBag]),
        new(ManualCategory.World, "ui.manual.short.map", "ui.manual.map_desc", [GameAction.ToggleMap]),
        new(ManualCategory.World, "ui.manual.short.tree_journal", "ui.manual.tree_journal_desc",
            [GameAction.ToggleSkillTree, GameAction.ToggleJournal], ManualBadgeStyle.Slash),
        new(ManualCategory.World, "ui.manual.short.ash_rite", "ui.manual.ash_rite_desc", [GameAction.RiteOfAshes]),
        new(ManualCategory.World, "ui.manual.short.save_pause", "ui.manual.save_pause_desc",
            [GameAction.QuickSave, GameAction.Pause], ManualBadgeStyle.Slash),
    ];

    private static readonly GameActionInfo[] ByAction = BuildIndex();

    /// <summary>Settings' rebind list, in table order.</summary>
    public static IReadOnlyList<GameAction> RebindableActions { get; } =
        All.Where(a => a.Rebindable).Select(a => a.Action).ToArray();

    /// <summary>Actions whose bound key the Manual keyboard lights up and explains on hover.</summary>
    public static IReadOnlyList<GameAction> ManualKeyboardActions { get; } =
        All.Where(a => a.ShownOnManualKeyboard).Select(a => a.Action).ToArray();

    public static GameActionInfo Get(GameAction action) => ByAction[(int)action];

    public static ManualCategory CategoryOf(GameAction action) => Get(action).Category;

    /// <summary>True when both actions are read in at least one common context, so they cannot share a key.</summary>
    public static bool SharesContext(GameActionInfo a, GameActionInfo b) => (a.Contexts & b.Contexts) != 0;

    private static GameActionInfo[] BuildIndex()
    {
        var actions = Enum.GetValues<GameAction>();
        var index = new GameActionInfo[actions.Length];
        foreach (var info in All)
        {
            if (index[(int)info.Action] is not null)
                throw new InvalidOperationException($"GameAction {info.Action} is listed twice in GameActionCatalog.");
            index[(int)info.Action] = info;
        }
        foreach (var action in actions)
        {
            if (index[(int)action] is null)
                throw new InvalidOperationException($"GameAction {action} has no GameActionCatalog entry.");
        }
        return index;
    }
}
