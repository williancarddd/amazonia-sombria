using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework.Input;

namespace AmazoniaSombria.Client.Input;

/// <summary>
/// Turns a bound key into the name the player should read. The framework's own names are English
/// and sometimes not even that ("D1" for the 1 key, "OemMinus", "Back"), so anything shown on screen goes
/// through here and every key the player can bind has a <c>ui.keyname.*</c> entry in pt-BR.json.
/// </summary>
public static class KeyDisplay
{
    // Built once: the lookup strings are immutable, so drawing a key label allocates nothing.
    private static readonly string?[] LookupKeys = BuildLookupKeys();

    /// <summary>The pt-BR.json key holding the player-facing name of <paramref name="key"/>.</summary>
    public static string LookupKey(Keys key)
    {
        int index = (int)key;
        return index >= 0 && index < LookupKeys.Length && LookupKeys[index] is { } cached
            ? cached
            : $"ui.keyname.{key}";
    }

    /// <summary>
    /// The player-facing name of <paramref name="key"/>. Letters and function keys have no entry and fall back
    /// to the framework name, which is already what the keycap shows ("Q", "F5"); never blank.
    /// </summary>
    public static string For(ITextProvider text, Keys key)
    {
        ArgumentNullException.ThrowIfNull(text);

        string lookup = LookupKey(key);
        return text.ContainsKey(lookup) ? text.Get(lookup) : key.ToString();
    }

    private static string?[] BuildLookupKeys()
    {
        var keys = Enum.GetValues<Keys>();
        int max = 0;
        foreach (var key in keys)
            max = Math.Max(max, (int)key);

        var lookup = new string?[max + 1];
        foreach (var key in keys)
        {
            if ((int)key >= 0)
                lookup[(int)key] = $"ui.keyname.{key}";
        }
        return lookup;
    }
}
