using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// R3-11: every literal localization key the code asks for exists in Content/Localization/pt-BR.json. In Release a
/// missing key is shown raw on screen, so a typo must fail here instead.
/// </summary>
public sealed partial class LocalizationKeyContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    [Fact]
    public void Every_literal_text_key_used_in_src_exists_in_pt_BR()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "Content", "Localization", "pt-BR.json")));
        var keys = doc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        var used = new List<(string File, int Line, string Key)>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (IsBuildOutput(file))
                continue;
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (Match match in TextGetCall().Matches(lines[i]))
                    used.Add((Path.GetRelativePath(Root, file), i + 1, match.Groups["key"].Value));
                foreach (Match match in MessageKeyAssignment().Matches(lines[i]))
                    used.Add((Path.GetRelativePath(Root, file), i + 1, match.Groups["key"].Value));
            }
        }

        Assert.True(used.Count > 100, $"the scan found only {used.Count} `_text.Get(\"...\")` calls; did the pattern break?");
        var missing = used.Where(u => !keys.Contains(u.Key)).Select(u => $"{u.File}:{u.Line}: {u.Key}").ToList();
        Assert.True(missing.Count == 0, "Keys missing from pt-BR.json:\n" + string.Join("\n", missing));
    }

    private static bool IsBuildOutput(string file)
    {
        string separator = Path.DirectorySeparatorChar.ToString();
        return file.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
            || file.Contains($"{separator}obj{separator}", StringComparison.Ordinal);
    }

    /// <summary>A <c>_text.Get("...")</c> call with a plain literal key (interpolated keys are built at runtime).</summary>
    [GeneratedRegex(@"_text\.Get\(""(?<key>[^""{}]+)""\)")]
    private static partial Regex TextGetCall();

    /// <summary>A key handed to a scene to resolve later, e.g. <c>_playUnavailableMessageKey = "ui.menu..."</c>.</summary>
    [GeneratedRegex(@"MessageKey\s*=\s*""(?<key>ui\.[^""{}]+)""")]
    private static partial Regex MessageKeyAssignment();
}
