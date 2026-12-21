using System.Globalization;
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.UI.Presenters;

/// <summary>
/// A key named in a hint: the live key of an action (<see cref="InputBindings.GetKey"/>, the first hard key of a fixed
/// one), or the <see cref="FixedIndex"/>-th hard key of a fixed UI action, e.g. Space, the second key of
/// <see cref="GameAction.MenuConfirm"/>.
/// </summary>
public readonly record struct KeyRef(GameAction Action, int FixedIndex = -1)
{
    public static implicit operator KeyRef(GameAction action) => new(action);

    /// <summary>The <paramref name="index"/>-th hard key of <paramref name="action"/> (<see cref="InputBindings.GetFixedKeys"/>).</summary>
    public static KeyRef Fixed(GameAction action, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new KeyRef(action, index);
    }
}

/// <summary>A control hint: its <c>pt-BR.json</c> template and the keys filling <c>{0}</c>, <c>{1}</c>... in order.</summary>
public sealed class ControlHint
{
    public ControlHint(string templateKey, params KeyRef[] keys)
    {
        TemplateKey = templateKey ?? throw new ArgumentNullException(nameof(templateKey));
        Keys = keys ?? throw new ArgumentNullException(nameof(keys));
    }

    public string TemplateKey { get; }

    public IReadOnlyList<KeyRef> Keys { get; }
}

/// <summary>
/// Player-facing key names for actions, read from the live <see cref="InputBindings"/> through <see cref="KeyDisplay"/>,
/// and control hints filled from them: a <c>pt-BR.json</c> template such as "{0}: Confirmar   {1}: Fechar" gets the
/// keys the player actually bound, so rebinding updates every hint. Mouse actions use <c>ui.mousename.Left/Right</c>.
/// Labels and hints are cached and rebuilt only when a binding they depend on changes.
/// </summary>
public sealed class KeyLabels
{
    private readonly ITextProvider _text;
    private readonly InputBindings _bindings;
    private readonly Keys[] _labelKeys;
    private readonly string?[] _labels;
    private readonly Dictionary<HintKey, HintEntry> _hints = new();

    public KeyLabels(ITextProvider text, InputBindings? bindings)
    {
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _bindings = bindings ?? new InputBindings();
        int count = Enum.GetValues<GameAction>().Length;
        _labelKeys = new Keys[count];
        _labels = new string?[count];
    }

    /// <summary>Display name of the key or mouse button that triggers <paramref name="action"/>.</summary>
    public string For(GameAction action)
    {
        switch (action)
        {
            case GameAction.MoveClick:
            case GameAction.UiClick:
                return _text.Get("ui.mousename.Left");
            case GameAction.Attack:
                return _text.Get("ui.mousename.Right");
        }

        int index = (int)action;
        Keys key = _bindings.GetKey(action);
        if (_labels[index] is null || _labelKeys[index] != key)
        {
            _labelKeys[index] = key;
            _labels[index] = KeyDisplay.For(_text, key);
        }
        return _labels[index]!;
    }

    public Keys KeyOf(GameAction action) => _bindings.GetKey(action);

    /// <summary>Bumped whenever a binding changes, so screens caching a label know when to rebuild it.</summary>
    public int BindingsVersion => _bindings.Version;

    /// <summary>Display name of the key <paramref name="key"/> refers to.</summary>
    public string For(KeyRef key)
    {
        if (key.FixedIndex < 0)
            return For(key.Action);

        var fixedKeys = InputBindings.GetFixedKeys(key.Action);
        if (key.FixedIndex >= fixedKeys.Count)
            throw new ArgumentOutOfRangeException(nameof(key), $"{key.Action} has {fixedKeys.Count} hard keys, not {key.FixedIndex + 1}.");
        return KeyDisplay.For(_text, fixedKeys[key.FixedIndex]);
    }

    /// <summary>
    /// <paramref name="hint"/> filled with the keys it names. Built once and rebuilt only when a binding changes, so
    /// drawing it every frame allocates nothing.
    /// </summary>
    public string Hint(ControlHint hint)
    {
        ArgumentNullException.ThrowIfNull(hint);
        int version = _bindings.Version;
        if (_controlHints.TryGetValue(hint, out var cached) && cached.Version == version)
            return cached.Text;

        var labels = new object[hint.Keys.Count];
        for (int i = 0; i < labels.Length; i++)
            labels[i] = For(hint.Keys[i]);
        string text = string.Format(CultureInfo.InvariantCulture, _text.Get(hint.TemplateKey), labels);
        _controlHints[hint] = (version, text);
        return text;
    }

    private readonly Dictionary<ControlHint, (int Version, string Text)> _controlHints = new(ReferenceEqualityComparer.Instance);

    public string Hint(string templateKey, GameAction a0) => Hint(templateKey, 1, a0, a0, a0, a0);

    public string Hint(string templateKey, GameAction a0, GameAction a1) => Hint(templateKey, 2, a0, a1, a1, a1);

    public string Hint(string templateKey, GameAction a0, GameAction a1, GameAction a2) => Hint(templateKey, 3, a0, a1, a2, a2);

    public string Hint(string templateKey, GameAction a0, GameAction a1, GameAction a2, GameAction a3) =>
        Hint(templateKey, 4, a0, a1, a2, a3);

    private string Hint(string templateKey, int count, GameAction a0, GameAction a1, GameAction a2, GameAction a3)
    {
        Keys k0 = _bindings.GetKey(a0), k1 = _bindings.GetKey(a1), k2 = _bindings.GetKey(a2), k3 = _bindings.GetKey(a3);
        var cacheKey = new HintKey(templateKey, a0, a1, a2, a3);
        if (_hints.TryGetValue(cacheKey, out var entry) && entry.Matches(k0, k1, k2, k3))
            return entry.Text;

        string template = _text.Get(templateKey);
        string text = count switch
        {
            1 => string.Format(CultureInfo.InvariantCulture, template, For(a0)),
            2 => string.Format(CultureInfo.InvariantCulture, template, For(a0), For(a1)),
            3 => string.Format(CultureInfo.InvariantCulture, template, For(a0), For(a1), For(a2)),
            _ => string.Format(CultureInfo.InvariantCulture, template, For(a0), For(a1), For(a2), For(a3)),
        };
        _hints[cacheKey] = new HintEntry(k0, k1, k2, k3, text);
        return text;
    }

    /// <summary>
    /// Hint with any number of keys, for long texts such as the Totem guide. Pass a static array: the hint is cached
    /// per template and rebuilt only when one of the bound keys changes.
    /// </summary>
    public string Hint(string templateKey, IReadOnlyList<GameAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (_longHints.TryGetValue(templateKey, out var cached) && cached.Keys.Length == actions.Count)
        {
            bool same = true;
            for (int i = 0; i < actions.Count && same; i++)
                same = cached.Keys[i] == _bindings.GetKey(actions[i]);
            if (same)
                return cached.Text;
        }

        var keys = new Keys[actions.Count];
        var labels = new object[actions.Count];
        for (int i = 0; i < actions.Count; i++)
        {
            keys[i] = _bindings.GetKey(actions[i]);
            labels[i] = For(actions[i]);
        }
        string text = string.Format(CultureInfo.InvariantCulture, _text.Get(templateKey), labels);
        _longHints[templateKey] = (keys, text);
        return text;
    }

    private readonly Dictionary<string, (Keys[] Keys, string Text)> _longHints = new(StringComparer.Ordinal);

    private readonly record struct HintKey(string TemplateKey, GameAction A0, GameAction A1, GameAction A2, GameAction A3);

    private readonly record struct HintEntry(Keys K0, Keys K1, Keys K2, Keys K3, string Text)
    {
        public bool Matches(Keys k0, Keys k1, Keys k2, Keys k3) => K0 == k0 && K1 == k1 && K2 == k2 && K3 == k3;
    }
}
