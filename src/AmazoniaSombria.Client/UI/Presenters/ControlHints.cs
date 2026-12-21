using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.UI.Hud;

namespace AmazoniaSombria.Client.UI.Presenters;

/// <summary>
/// Every control hint that names keys, as a <c>pt-BR.json</c> template plus the keys that fill it, so no screen bakes a
/// key into its text: rebindable keys come from the live bindings, fixed UI keys from <see cref="InputBindings"/>'s hard
/// keys. Space appears only where it confirms (V52): the front-end menus and the dialogue; every in-game modal confirms
/// with <see cref="GameAction.Confirm"/> (Enter) or a click. Client tests check each template against its keys.
/// </summary>
public static class ControlHints
{
    private static readonly KeyRef MenuEnter = KeyRef.Fixed(GameAction.MenuConfirm, 0);
    private static readonly KeyRef MenuSpace = KeyRef.Fixed(GameAction.MenuConfirm, 1);

    // Front-end menus: Enter or Space confirms.
    public static readonly ControlHint Profiles = new("ui.profiles.hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.NavigateLeft, GameAction.NavigateRight,
        MenuEnter, MenuSpace, GameAction.DeleteEntry, GameAction.Cancel);

    /// <summary>Profile delete confirmation (R6-06): focus moves between Confirmar and Cancelar; Enter or Space presses the focused button.</summary>
    public static readonly ControlHint ProfilesDelete = new("ui.profiles.hint_delete",
        GameAction.NavigateLeft, GameAction.NavigateRight, MenuEnter, MenuSpace, GameAction.DeleteEntry, GameAction.Cancel);

    public static readonly ControlHint Prologue = new("ui.prologue.hint", MenuEnter, MenuSpace, GameAction.Cancel);

    /// <summary>Epilogue cards (O Nascer de Kuaracy): like the prologue, Enter or Space or a click continues, Esc skips.</summary>
    public static readonly ControlHint Epilogue = new("ui.epilogue.hint", MenuEnter, MenuSpace, GameAction.Cancel);

    /// <summary>Final credits screen: holding Enter, Space or click accelerates scroll; Esc skips to post-credits.</summary>
    public static readonly ControlHint Credits = new("ui.credits.hint", MenuEnter, MenuSpace, GameAction.Cancel);

    /// <summary>Recoverable load error (R7-08): a front-end screen, so Enter or Space (or Esc, or a click) returns to the menu.</summary>
    public static readonly ControlHint LoadingFailed = new("ui.loading.failed_hint", MenuEnter, MenuSpace, GameAction.Cancel);

    /// <summary>Loading screen tip naming the Dodge and Jump keys (PI-6).</summary>
    public static readonly ControlHint LoadingTip5 = new("ui.loading.tip5", GameAction.Dodge, GameAction.Jump);

    /// <summary>Manual primary skill description: left mouse button or cancel key cancels aim (PI-6).</summary>
    public static readonly ControlHint ManualPrimarySkillDesc = new("ui.manual.primary_skill_desc",
        GameAction.MoveClick, GameAction.Cancel);

    public static readonly ControlHint SettingsGeneral = new("ui.settings.hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.NavigateLeft, GameAction.NavigateRight, GameAction.Cancel);

    public static readonly ControlHint SettingsControls = new("ui.settings.controls_hint",
        GameAction.NavigateUp, GameAction.NavigateDown, MenuEnter, MenuSpace, GameAction.Cancel);

    public static readonly ControlHint SettingsManual = new("ui.settings.manual_hint", GameAction.Cancel);

    public static readonly ControlHint SettingsControlsSubtitle = new("ui.settings.controls_subtitle", GameAction.Cancel);

    public static readonly ControlHint SettingsPressKey = new("ui.settings.press_key", GameAction.Cancel);

    /// <summary>Hold-to-aim tooltip: the skill keys aim, the pause key cancels.</summary>
    public static readonly ControlHint SettingsCastModeTooltip = new("ui.settings.tooltip.skill_cast_mode",
        GameAction.Skill1, HotbarModel.SkillAction(HotbarModel.SkillSlotCount - 1), GameAction.Pause);

    // Dialogue: advancing a line is not a transaction, so Space joins Enter, Interact and the click.
    public static readonly ControlHint Dialogue = new("ui.panel.dialogue_hint",
        MenuEnter, MenuSpace, GameAction.Interact, GameAction.Cancel);

    // In-game modals: Enter or a click confirms, never Space.
    public static readonly ControlHint Pause = new("ui.pause.hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.Confirm, GameAction.Pause);

    public static readonly ControlHint Shop = new("ui.panel.shop_hint",
        GameAction.NavigateLeft, GameAction.NavigateRight, GameAction.NavigateUp, GameAction.NavigateDown,
        GameAction.Confirm, GameAction.Cancel);

    public static readonly ControlHint Campfire = new("ui.panel.campfire_hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.Confirm, GameAction.Cancel);

    public static readonly ControlHint AshRite = new("ui.panel.ash_rite_hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.Confirm, GameAction.RiteOfAshes, GameAction.Cancel);

    public static readonly ControlHint Journal = new("ui.panel.mission_board_hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.Cancel);

    /// <summary>Raízes do Caminho: skill keys pin a hovered skill; the wheel or the fixed W/S keys scroll the tree (V61).</summary>
    public static readonly ControlHint SkillTree = new("ui.panel.skill_tree_hint",
        GameAction.Skill1, HotbarModel.SkillAction(HotbarModel.SkillSlotCount - 1),
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.Cancel);

    public static readonly ControlHint TotemPaths = new("ui.panel.class_hint",
        GameAction.NavigateUp, GameAction.NavigateDown, GameAction.ToggleMap, GameAction.Confirm, GameAction.Cancel);

    public static readonly ControlHint TotemGuide = new("ui.totem.guide_hint",
        GameAction.ToggleMap, GameAction.Confirm, GameAction.Cancel);

    public static readonly ControlHint Loot = new("ui.panel.loot_hint",
        GameAction.NavigateLeft, GameAction.NavigateRight, GameAction.Confirm, GameAction.Cancel);

    public static readonly ControlHint NatureNote = new("ui.panel.nature_note_hint",
        GameAction.Interact, GameAction.Cancel);

    /// <summary>Toast after the Rito da Muda: names the Raízes do Caminho key.</summary>
    public static readonly ControlHint RespecDoneToast = new("ui.toast.respec_done", GameAction.ToggleSkillTree);

    /// <summary>Every hint above, for the Client tests.</summary>
    public static IReadOnlyList<ControlHint> All { get; } =
    [
        Profiles, ProfilesDelete, Prologue, Epilogue, Credits, LoadingFailed, LoadingTip5, ManualPrimarySkillDesc, SettingsGeneral, SettingsControls,
        SettingsManual, SettingsControlsSubtitle, SettingsPressKey, SettingsCastModeTooltip, Dialogue, Pause, Shop, Campfire,
        AshRite, Journal, SkillTree, TotemPaths, TotemGuide, RespecDoneToast, Loot, NatureNote,
    ];

    /// <summary>Hints of screens where Space must not confirm (V52); the tests check none of them names Space.</summary>
    public static IReadOnlyList<ControlHint> InGameModals { get; } =
        [Pause, Shop, Campfire, AshRite, Journal, SkillTree, TotemPaths, TotemGuide, Loot, NatureNote];
}
