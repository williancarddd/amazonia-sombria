using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.Input;

/// <summary>
/// Logical input actions; at most 64, since <see cref="InputFrame"/> keeps one bit per action in a <c>ulong</c>.
/// Labels, Manual placement and whether the player may rebind each one live in <see cref="GameActionCatalog"/>.
/// </summary>
public enum GameAction
{
    MoveUp,
    MoveDown,
    MoveLeft,
    MoveRight,
    Sprint,
    Dodge,
    Jump,
    Attack,
    MoveClick,
    Interact,
    Pause,
    Confirm,
    Cancel,
    ToggleDebugOverlay,
    CaptureScreenshot,
    Skill1,
    Skill2,
    Skill3,
    Skill4,
    Skill5,
    Skill6,
    Skill7,
    QuickHealHealth,
    QuickHealSap,
    ToggleBag,
    ToggleMap,
    ToggleSkillTree,
    ToggleJournal,
    QuickSave,
    RiteOfAshes,
    UseTool,
    RotatePreviewLeft,
    RotatePreviewRight,
    MarkTarget,

    // Fixed UI navigation (§8.3): menus read these, never the rebindable movement actions, so a rebind of
    // MoveUp cannot take W away from the menus (V26).
    NavigateUp,
    NavigateDown,
    NavigateLeft,
    NavigateRight,
    DeleteEntry,

    // V52: confirm in the front-end menus (title, profiles, settings, prologue) and to advance a dialogue, on Enter or
    // Space. In-game modals (shop, Bornal, Rito das Cinzas, campfire, Totem, map, pause) read Confirm (Enter only), so
    // a Space meant as Jump (D32) never buys, travels or picks a path.
    // Fixed UI left-click (kept on M1 regardless of Attack/MoveClick mouse button mapping).
    UiClick,
    MenuConfirm,
}

/// <summary>What a rebind attempt did (Settings shows a message for everything but <see cref="Assigned"/>).</summary>
public enum RebindOutcome
{
    Unchanged,
    Assigned,
    Swapped,
    RejectedReserved,
    RejectedFixedAction,
    RejectedConflict,
}

/// <param name="Other">The action that gave up the key (swap) or still holds it (conflict).</param>
/// <param name="OtherNewKey">The key <paramref name="Other"/> received in a swap.</param>
public readonly record struct RebindResult(RebindOutcome Outcome, GameAction? Other = null, Keys OtherNewKey = Keys.None)
{
    public bool Changed => Outcome is RebindOutcome.Assigned or RebindOutcome.Swapped;
}

/// <summary>
/// Key ↔ action map (§4.4 owner). Rebindable actions carry one player-chosen key; fixed actions (UI navigation,
/// confirm/cancel, debug) and the arrow keys of movement are hard keys the player cannot move (V26).
/// </summary>
public sealed class InputBindings
{
    private const string LogCategory = "Input";

    private static readonly Dictionary<GameAction, Keys> Defaults = new()
    {
        [GameAction.MoveUp] = Keys.W,
        [GameAction.MoveDown] = Keys.S,
        [GameAction.MoveLeft] = Keys.A,
        [GameAction.MoveRight] = Keys.D,
        [GameAction.Sprint] = Keys.LeftShift,
        [GameAction.Dodge] = Keys.LeftControl,
        [GameAction.Jump] = Keys.Space,
        [GameAction.Interact] = Keys.E,
        [GameAction.Skill1] = Keys.D1,
        [GameAction.Skill2] = Keys.D2,
        [GameAction.Skill3] = Keys.D3,
        [GameAction.Skill4] = Keys.D4,
        [GameAction.Skill5] = Keys.D5,
        [GameAction.Skill6] = Keys.D6,
        [GameAction.Skill7] = Keys.D7,
        [GameAction.QuickHealHealth] = Keys.Q,
        [GameAction.QuickHealSap] = Keys.R,
        [GameAction.ToggleBag] = Keys.B,
        [GameAction.ToggleMap] = Keys.Tab,
        [GameAction.ToggleSkillTree] = Keys.K,
        [GameAction.ToggleJournal] = Keys.J,
        [GameAction.QuickSave] = Keys.F5,
        [GameAction.RiteOfAshes] = Keys.T,
        [GameAction.UseTool] = Keys.F,
        // Only read inside the Bornal, where gameplay input is suspended, so they can share Q/E with heal/interact.
        [GameAction.RotatePreviewLeft] = Keys.Q,
        [GameAction.RotatePreviewRight] = Keys.E,
        [GameAction.MarkTarget] = Keys.C,
    };

    private static readonly Dictionary<GameAction, Keys[]> FixedKeyMap = new()
    {
        // The arrows always move, whatever WASD is rebound to.
        [GameAction.MoveUp] = [Keys.Up],
        [GameAction.MoveDown] = [Keys.Down],
        [GameAction.MoveLeft] = [Keys.Left],
        [GameAction.MoveRight] = [Keys.Right],
        [GameAction.Pause] = [Keys.Escape],
        // In-game modals confirm on Enter only; the front-end menus and dialogue also take Space (V52).
        [GameAction.Confirm] = [Keys.Enter],
        [GameAction.MenuConfirm] = [Keys.Enter, Keys.Space],
        [GameAction.Cancel] = [Keys.Escape],
        [GameAction.ToggleDebugOverlay] = [Keys.F3],
        [GameAction.CaptureScreenshot] = [Keys.F12],
        [GameAction.NavigateUp] = [Keys.W, Keys.Up],
        [GameAction.NavigateDown] = [Keys.S, Keys.Down],
        [GameAction.NavigateLeft] = [Keys.A, Keys.Left],
        [GameAction.NavigateRight] = [Keys.D, Keys.Right],
        [GameAction.DeleteEntry] = [Keys.Delete],
    };

    /// <summary>
    /// Keys no rebindable action may take: menu confirm/back, the movement arrows and the debug keys. Space is not
    /// reserved: it is Jump's default (D32) and only the front-end menus and dialogue read it as a confirm.
    /// </summary>
    public static IReadOnlyList<Keys> ReservedKeys { get; } =
        [Keys.Enter, Keys.Escape, Keys.Up, Keys.Down, Keys.Left, Keys.Right, Keys.F3, Keys.F12];

    /// <summary>Keys tried, in order, when an imported clash leaves an action with no free key of the default table.</summary>
    private static readonly Keys[] FallbackKeys = BuildFallbackKeys();

    private readonly Dictionary<GameAction, Keys> _keys = new(Defaults);

    /// <summary>Bumped on every change, so views that cache key labels know when to rebuild.</summary>
    public int Version { get; private set; }

    public static bool IsReserved(Keys key)
    {
        for (int i = 0; i < ReservedKeys.Count; i++)
        {
            if (ReservedKeys[i] == key)
                return true;
        }
        return false;
    }

    /// <summary>The player's key for a rebindable action, or the first hard key of a fixed one.</summary>
    public Keys GetKey(GameAction action)
    {
        if (_keys.TryGetValue(action, out var key))
            return key;
        return FixedKeyMap.TryGetValue(action, out var fixedKeys) && fixedKeys.Length > 0 ? fixedKeys[0] : Keys.None;
    }

    /// <summary>Hard keys that always trigger <paramref name="action"/> (empty for purely rebindable actions).</summary>
    public static IReadOnlyList<Keys> GetFixedKeys(GameAction action) =>
        FixedKeyMap.TryGetValue(action, out var keys) ? keys : [];

    /// <summary>
    /// Binds <paramref name="key"/> to <paramref name="action"/>. A key already held by another action read in the
    /// same context is swapped onto that action (V25). Refused: fixed actions, reserved keys, and keys a fixed UI action
    /// reads in the same context (W/A/S/D navigate the Bornal and the Totem, V26).
    /// </summary>
    public RebindResult TryRebind(GameAction action, Keys key)
    {
        if (!_keys.TryGetValue(action, out Keys previous) || !GameActionCatalog.Get(action).Rebindable)
            return new RebindResult(RebindOutcome.RejectedFixedAction);
        var info = GameActionCatalog.Get(action);
        if (key == Keys.None || IsReserved(key) || IsFixedKeyIn(key, info))
            return new RebindResult(RebindOutcome.RejectedReserved);

        if (previous == key)
            return new RebindResult(RebindOutcome.Unchanged);

        GameAction? other = null;
        foreach (var (candidate, candidateKey) in _keys)
        {
            if (candidate == action || candidateKey != key || !GameActionCatalog.SharesContext(info, GameActionCatalog.Get(candidate)))
                continue;
            if (other is not null)
                return new RebindResult(RebindOutcome.RejectedConflict, other); // two holders: a swap cannot satisfy both
            other = candidate;
        }

        if (other is not { } swapped)
        {
            _keys[action] = key;
            Version++;
            return new RebindResult(RebindOutcome.Assigned);
        }

        // The swap must not create a new clash for the action that receives the old key.
        var swappedInfo = GameActionCatalog.Get(swapped);
        if (FindHolder(previous, swappedInfo, except: action) is { } blocker)
            return new RebindResult(RebindOutcome.RejectedConflict, blocker);
        if (IsFixedKeyIn(previous, swappedInfo))
            return new RebindResult(RebindOutcome.RejectedConflict, swapped);

        _keys[action] = key;
        _keys[swapped] = previous;
        Version++;
        return new RebindResult(RebindOutcome.Swapped, swapped, previous);
    }

    public void ResetDefaults()
    {
        _keys.Clear();
        foreach (var (action, key) in Defaults)
            _keys[action] = key;
        Version++;
    }

    /// <summary>Rebindable actions only: fixed keys are not the player's to save.</summary>
    public Dictionary<string, string> Export() =>
        _keys.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.ToString());

    /// <summary>
    /// Loads the player's saved keys. Nothing is dropped silently: a saved key a newer build reserved (a legacy
    /// Jump=Enter) or that a fixed UI action reads in the same context returns its action to the default and is logged,
    /// and any clash the file leaves (two saved actions on one key, or a default someone else now holds) is resolved.
    /// </summary>
    public void Import(IReadOnlyDictionary<string, string>? saved, ILog? log = null)
    {
        if (saved is null) return;

        // Migrate pre-Jump profiles where Dodge used the old Space default so the new LeftControl/Space layout applies automatically.
        bool migrateLegacyDodge = !saved.ContainsKey(nameof(GameAction.Jump))
            && saved.TryGetValue(nameof(GameAction.Dodge), out var savedDodge)
            && string.Equals(savedDodge, nameof(Keys.Space), StringComparison.OrdinalIgnoreCase);

        var explicitlySaved = new HashSet<GameAction>();
        foreach (var (actionName, keyName) in saved)
        {
            // Fixed actions (older builds saved Confirm, Pause...) and removed ones are not the player's to bind.
            if (!Enum.TryParse<GameAction>(actionName, true, out var action) || !_keys.ContainsKey(action))
                continue;
            if (migrateLegacyDodge && action == GameAction.Dodge)
            {
                _keys[action] = Defaults[action];
                continue;
            }

            if (!Enum.TryParse<Keys>(keyName, true, out var key) || key == Keys.None)
            {
                _keys[action] = Defaults[action];
                log?.Warn(LogCategory, $"Saved key '{keyName}' for {action} is not a key; {action} uses its default {Defaults[action]}.");
                continue;
            }

            if (IsReserved(key) || IsFixedKeyIn(key, GameActionCatalog.Get(action)))
            {
                _keys[action] = Defaults[action];
                log?.Warn(LogCategory, $"Saved key {key} for {action} is now reserved for the menus; {action} uses its default {Defaults[action]}.");
                continue;
            }

            _keys[action] = key;
            explicitlySaved.Add(action);
        }

        ResolveImportedClashes(explicitlySaved, log);
        Version++;
    }

    /// <summary>
    /// Settles the clashes an imported file can leave. First, an action the player never touched gives way to a
    /// saved one and takes the key the saved action vacated, exactly what a manual swap would have done (a legacy
    /// Sprint=LeftControl meets the migrated Dodge default, R6-03). Then any clash still left (two saved actions on one
    /// key, or no free vacated key) is settled in Settings order: the untouched action, else the later one, moves to
    /// the first free key, starting with its own default.
    /// </summary>
    private void ResolveImportedClashes(HashSet<GameAction> explicitlySaved, ILog? log)
    {
        foreach (var saved in explicitlySaved)
        {
            var savedInfo = GameActionCatalog.Get(saved);
            foreach (var action in GameActionCatalog.RebindableActions)
            {
                if (action == saved || explicitlySaved.Contains(action) || _keys[action] != _keys[saved] ||
                    !GameActionCatalog.SharesContext(savedInfo, GameActionCatalog.Get(action)))
                    continue;

                Keys vacated = Defaults[saved];
                if (vacated != _keys[saved] && FindHolder(vacated, GameActionCatalog.Get(action), except: action) is null &&
                    !IsFixedKeyIn(vacated, GameActionCatalog.Get(action)))
                    _keys[action] = vacated;
            }
        }

        var actions = GameActionCatalog.RebindableActions;
        for (int i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            var info = GameActionCatalog.Get(action);
            while (FindEarlierHolder(actions, i, info) is { } holder)
            {
                GameAction loser = explicitlySaved.Contains(action) && !explicitlySaved.Contains(holder) ? holder : action;
                Keys free = FindFreeKey(loser);
                if (free == Keys.None)
                    break; // every candidate is taken: keep the clash rather than leave the action unbound
                log?.Warn(LogCategory, $"Saved keys put {holder} and {action} on {_keys[action]}; {loser} moves to {free}.");
                _keys[loser] = free;
                if (loser == action)
                    break;
            }
        }
    }

    /// <summary>An action before <paramref name="index"/> in Settings order holding the same key in a shared context.</summary>
    private GameAction? FindEarlierHolder(IReadOnlyList<GameAction> actions, int index, GameActionInfo info)
    {
        Keys key = _keys[actions[index]];
        for (int j = 0; j < index; j++)
        {
            if (_keys[actions[j]] == key && GameActionCatalog.SharesContext(info, GameActionCatalog.Get(actions[j])))
                return actions[j];
        }
        return null;
    }

    /// <summary>First key <paramref name="action"/> may take without a clash: its default, the other defaults, then spares.</summary>
    private Keys FindFreeKey(GameAction action)
    {
        var info = GameActionCatalog.Get(action);
        if (IsFree(Defaults[action], action, info))
            return Defaults[action];
        foreach (var candidate in Defaults.Values)
        {
            if (IsFree(candidate, action, info))
                return candidate;
        }
        foreach (var candidate in FallbackKeys)
        {
            if (IsFree(candidate, action, info))
                return candidate;
        }
        return Keys.None;
    }

    private bool IsFree(Keys key, GameAction action, GameActionInfo info) =>
        !IsReserved(key) && !IsFixedKeyIn(key, info) && FindHolder(key, info, except: action) is null;

    /// <summary>
    /// True when a fixed UI action reads <paramref name="key"/> in a context of <paramref name="info"/>: the Bornal and the
    /// Totem navigate with W/A/S/D (V26), so their rotate and toggle keys may not take those.
    /// </summary>
    private static bool IsFixedKeyIn(Keys key, GameActionInfo info)
    {
        foreach (var (action, keys) in FixedKeyMap)
        {
            var fixedInfo = GameActionCatalog.Get(action);
            if (fixedInfo.Rebindable || !GameActionCatalog.SharesContext(info, fixedInfo))
                continue;
            if (Array.IndexOf(keys, key) >= 0)
                return true;
        }
        return false;
    }

    private static Keys[] BuildFallbackKeys()
    {
        var keys = new List<Keys>();
        for (var k = Keys.A; k <= Keys.Z; k++)
            keys.Add(k);
        for (var k = Keys.D0; k <= Keys.D9; k++)
            keys.Add(k);
        for (var k = Keys.F1; k <= Keys.F11; k++)
            keys.Add(k);
        return keys.Where(k => !IsReserved(k)).ToArray();
    }

    private GameAction? FindHolder(Keys key, GameActionInfo context, GameAction except)
    {
        foreach (var (candidate, candidateKey) in _keys)
        {
            if (candidate != except && candidateKey == key && GameActionCatalog.SharesContext(context, GameActionCatalog.Get(candidate)))
                return candidate;
        }
        return null;
    }
}

public readonly record struct InputFrame(
    Vector2 Move,
    Point CursorPosition,
    ulong PressedMask,
    ulong HeldMask,
    ulong ReleasedMask,
    Keys? FirstPressedKey = null,
    Point VirtualCursor = default,
    int ScrollDelta = 0,
    bool PointerMoved = false)
{
    public bool IsPressed(GameAction action) => (PressedMask & Bit(action)) != 0;
    public bool IsHeld(GameAction action) => (HeldMask & Bit(action)) != 0;
    public bool IsReleased(GameAction action) => (ReleasedMask & Bit(action)) != 0;

    public static ulong Bit(GameAction action) => 1UL << (int)action;

    /// <summary>Returns a copy with one-shot pressed/released flags cleared (for subsequent fixed steps).</summary>
    public InputFrame ConsumeOneShot() => this with { PressedMask = 0, ReleasedMask = 0, FirstPressedKey = null, ScrollDelta = 0 };
}

/// <summary>
/// Single point of keyboard and mouse polling (I-3). Produces an immutable InputFrame once per frame.
/// </summary>
public sealed class InputService
{
    private static readonly GameAction[] Actions = Enum.GetValues<GameAction>();
    private Keys[] _pressedKeys = [];
    private KeyboardState _prevKey;
    private MouseState _prevMouse;
    private bool _hasPrevious;

    public InputBindings Bindings { get; }

    public InputService(InputBindings bindings)
    {
        Bindings = bindings;
    }

    public InputFrame Poll(float uiScale = 1f) => Build(Keyboard.GetState(), Mouse.GetState(), uiScale);

    /// <summary>Turns one device sample into a frame against the previous sample (public for tests, §8.3).</summary>
    public InputFrame Build(KeyboardState kb, MouseState mouse, float uiScale = 1f)
    {
        bool firstSample = !_hasPrevious;
        if (firstSample)
        {
            // Seed previous state on the first frame so keys/buttons already held at boot (or reported held by
            // XWayland when the window maps) never fire a phantom IsPressed on Frame 1.
            _prevKey = kb;
            _prevMouse = mouse;
            _hasPrevious = true;
        }

        ulong pressed = 0;
        ulong held = 0;
        ulong released = 0;

        foreach (var action in Actions)
        {
            bool nowDown = IsActionDown(action, kb, mouse);
            bool wasDown = IsActionDown(action, _prevKey, _prevMouse);
            ulong bit = InputFrame.Bit(action);

            if (nowDown) held |= bit;
            if (nowDown && !wasDown) pressed |= bit;
            if (!nowDown && wasDown) released |= bit;
        }

        Keys? firstPressed = null;
        int pressedKeyCount = kb.GetPressedKeyCount();
        if (pressedKeyCount > _pressedKeys.Length)
            Array.Resize(ref _pressedKeys, Math.Max(16, pressedKeyCount));
        if (pressedKeyCount > 0)
            kb.GetPressedKeys(_pressedKeys);
        for (int i = 0; i < pressedKeyCount; i++)
        {
            if (!_prevKey.IsKeyDown(_pressedKeys[i]))
            {
                firstPressed = _pressedKeys[i];
                break;
            }
        }

        float moveX = 0f;
        float moveY = 0f;
        if ((held & InputFrame.Bit(GameAction.MoveRight)) != 0) moveX += 1f;
        if ((held & InputFrame.Bit(GameAction.MoveLeft)) != 0) moveX -= 1f;
        if ((held & InputFrame.Bit(GameAction.MoveDown)) != 0) moveY += 1f;
        if ((held & InputFrame.Bit(GameAction.MoveUp)) != 0) moveY -= 1f;

        var move = new Vector2(moveX, moveY);
        if (move.LengthSquared() > 1f)
            move.Normalize();

        float invScale = uiScale > 0.001f ? 1f / uiScale : 1f;
        var virtualCursor = new Point(
            (int)MathF.Round(mouse.Position.X * invScale),
            (int)MathF.Round(mouse.Position.Y * invScale));

        int scrollDelta = mouse.ScrollWheelValue - _prevMouse.ScrollWheelValue;
        bool pointerMoved = !firstSample && mouse.Position != _prevMouse.Position;
        _prevKey = kb;
        _prevMouse = mouse;

        return new InputFrame(move, mouse.Position, pressed, held, released, firstPressed, virtualCursor, scrollDelta, pointerMoved);
    }

    private bool IsActionDown(GameAction action, KeyboardState kb, MouseState mouse)
    {
        if (action == GameAction.UiClick)
            return mouse.LeftButton == ButtonState.Pressed;

        if (action == GameAction.MoveClick)
            return mouse.LeftButton == ButtonState.Pressed;

        if (action == GameAction.Attack)
            return mouse.RightButton == ButtonState.Pressed;

        if (action == GameAction.MarkTarget && mouse.MiddleButton == ButtonState.Pressed)
            return true;

        var fixedKeys = InputBindings.GetFixedKeys(action);
        for (int i = 0; i < fixedKeys.Count; i++)
        {
            if (kb.IsKeyDown(fixedKeys[i]))
                return true;
        }

        var key = Bindings.GetKey(action);
        return key != Keys.None && kb.IsKeyDown(key);
    }
}
