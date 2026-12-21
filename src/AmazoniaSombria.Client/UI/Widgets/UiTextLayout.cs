using AmazoniaSombria.Client.Assets;

namespace AmazoniaSombria.Client.UI.Widgets;

/// <summary>
/// The one text-layout helper for HUD and screens (§8.25): measuring, greedy word wrap and truncation over the
/// bitmap font's glyph advances. Wrapping honours explicit newlines, breaks a word wider than the box by character,
/// and is O(n) in the number of glyphs (each glyph advance is looked up once per call). Results are cached by
/// (text, width, scale), so a tooltip or a Bornal cell redrawn every frame allocates only the first time.
/// </summary>
public sealed class UiTextLayout
{
    /// <summary>Appended to truncated text; the font has no ellipsis glyph.</summary>
    public const string TruncationSuffix = ".";

    private const int CacheLimit = 1024;

    private readonly Func<char, float> _advanceAtUnitScale;
    private readonly Func<char, float> _cachedAdvance;
    private readonly Dictionary<char, float> _advances = new();
    private readonly Dictionary<CacheKey, string[]> _wraps = new();
    private readonly Dictionary<CacheKey, string> _truncations = new();

    /// <param name="advanceAtUnitScale">Horizontal advance of one glyph at scale 1 (0 for glyphs the font lacks).</param>
    public UiTextLayout(Func<char, float> advanceAtUnitScale)
    {
        _advanceAtUnitScale = advanceAtUnitScale ?? throw new ArgumentNullException(nameof(advanceAtUnitScale));
        _cachedAdvance = Advance;
    }

    public static UiTextLayout For(BitmapFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return new UiTextLayout(c => font.Measure(c.ToString(), 1f).X);
    }

    /// <summary>Width of <paramref name="text"/> at <paramref name="scale"/>, same rule as <see cref="BitmapFont.Measure"/>.</summary>
    public float Width(string? text, float scale) => string.IsNullOrEmpty(text) ? 0f : Width(text.AsSpan(), scale);

    public float Width(ReadOnlySpan<char> text, float scale)
    {
        float width = 0f;
        foreach (char c in text)
            width += Advance(c);
        return width * scale;
    }

    /// <summary>The largest scale at or below <paramref name="preferred"/> that keeps <paramref name="text"/> inside <paramref name="room"/>.</summary>
    public float FitScale(string? text, float preferred, float room)
    {
        if (string.IsNullOrEmpty(text) || room <= 0f)
            return preferred;
        float width = Width(text, preferred);
        return width <= room ? preferred : preferred * (room / width);
    }

    /// <summary>Greedy wrap into lines no wider than <paramref name="maxWidth"/>; empty when the text is blank.</summary>
    public IReadOnlyList<string> Wrap(string? text, float maxWidth, float scale)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Array.Empty<string>();

        var key = new CacheKey(text, maxWidth, scale);
        if (_wraps.TryGetValue(key, out var cached))
            return cached;

        var lines = new List<string>();
        WrapInto(text, maxWidth, scale, _cachedAdvance, lines);
        var result = lines.ToArray();
        Remember(_wraps, key, result);
        return result;
    }

    /// <summary><paramref name="text"/> cut to fit <paramref name="maxWidth"/>, with <see cref="TruncationSuffix"/> when cut.</summary>
    public string Truncate(string? text, float maxWidth, float scale)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var key = new CacheKey(text, maxWidth, scale);
        if (_truncations.TryGetValue(key, out var cached))
            return cached;

        string result = TruncateUncached(text, maxWidth, scale);
        Remember(_truncations, key, result);
        return result;
    }

    private string TruncateUncached(string text, float maxWidth, float scale)
    {
        if (Width(text, scale) <= maxWidth)
            return text;

        // Longest prefix whose width plus the suffix fits; widths accumulate left to right, so this is O(n).
        float suffix = Width(TruncationSuffix, scale);
        float running = 0f;
        int best = 1;
        for (int i = 0; i < text.Length - 1; i++)
        {
            running += Advance(text[i]) * scale;
            int length = i + 1;
            if (running + suffix > maxWidth)
                break;
            if (length >= 2)
                best = length;
        }
        return best >= 2 ? string.Concat(text.AsSpan(0, best).TrimEnd(), TruncationSuffix) : text[..1];
    }

    /// <summary>
    /// Same wrap without a cache, for callers that hold only a font (the theme's static helpers, the loading screen).
    /// </summary>
    public static List<string> WrapOnce(BitmapFont font, string? text, float maxWidth, float scale)
    {
        ArgumentNullException.ThrowIfNull(font);
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(text))
            WrapInto(text, maxWidth, scale, c => font.Measure(c.ToString(), 1f).X, lines);
        return lines;
    }

    private static void WrapInto(string text, float maxWidth, float scale, Func<char, float> advance, List<string> lines)
    {
        int paragraphStart = 0;
        while (paragraphStart <= text.Length)
        {
            int newline = text.IndexOf('\n', paragraphStart);
            int paragraphEnd = newline < 0 ? text.Length : newline;
            WrapParagraph(text.AsSpan(paragraphStart, paragraphEnd - paragraphStart).Trim(), maxWidth, scale, advance, lines);
            if (newline < 0)
                break;
            paragraphStart = newline + 1;
        }
    }

    private static void WrapParagraph(ReadOnlySpan<char> paragraph, float maxWidth, float scale, Func<char, float> advance, List<string> lines)
    {
        if (paragraph.IsEmpty)
        {
            lines.Add(string.Empty);
            return;
        }

        float space = advance(' ') * scale;
        int lineStart = -1;
        int lineEnd = -1;
        float lineWidth = 0f;
        int i = 0;
        while (i < paragraph.Length)
        {
            if (paragraph[i] == ' ')
            {
                i++;
                continue;
            }

            int wordStart = i;
            float wordWidth = 0f;
            while (i < paragraph.Length && paragraph[i] != ' ')
                wordWidth += advance(paragraph[i++]) * scale;
            int wordEnd = i;

            if (lineStart >= 0 && lineWidth + space + wordWidth <= maxWidth)
            {
                lineEnd = wordEnd;
                lineWidth += space + wordWidth;
                continue;
            }

            if (lineStart >= 0)
                lines.Add(CollapseSpaces(paragraph[lineStart..lineEnd]));

            if (wordWidth <= maxWidth)
            {
                lineStart = wordStart;
                lineEnd = wordEnd;
                lineWidth = wordWidth;
                continue;
            }

            // A single token wider than the box: break it by character so it never overflows.
            int chunkStart = wordStart;
            float chunkWidth = 0f;
            for (int c = wordStart; c < wordEnd; c++)
            {
                float glyph = advance(paragraph[c]) * scale;
                if (c > chunkStart && chunkWidth + glyph > maxWidth)
                {
                    lines.Add(paragraph[chunkStart..c].ToString());
                    chunkStart = c;
                    chunkWidth = 0f;
                }
                chunkWidth += glyph;
            }
            lineStart = chunkStart;
            lineEnd = wordEnd;
            lineWidth = chunkWidth;
        }

        if (lineStart >= 0)
            lines.Add(CollapseSpaces(paragraph[lineStart..lineEnd]));
    }

    /// <summary>Lines are measured with single spaces between words, so runs of spaces collapse to one.</summary>
    private static string CollapseSpaces(ReadOnlySpan<char> line)
    {
        if (!line.Contains("  ", StringComparison.Ordinal))
            return line.ToString();

        var buffer = new System.Text.StringBuilder(line.Length);
        bool previousSpace = false;
        foreach (char c in line)
        {
            if (c == ' ' && previousSpace)
                continue;
            buffer.Append(c);
            previousSpace = c == ' ';
        }
        return buffer.ToString();
    }

    private float Advance(char c)
    {
        if (!_advances.TryGetValue(c, out float advance))
        {
            advance = _advanceAtUnitScale(c);
            _advances[c] = advance;
        }
        return advance;
    }

    private static void Remember<T>(Dictionary<CacheKey, T> cache, CacheKey key, T value)
    {
        if (cache.Count >= CacheLimit)
            cache.Clear();
        cache[key] = value;
    }

    private readonly record struct CacheKey(string Text, float MaxWidth, float Scale);
}
