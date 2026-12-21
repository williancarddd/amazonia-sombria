using System.Text.RegularExpressions;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The current phase of docs/PLANO_DESENVOLVIMENTO.md is derived from its own checkboxes (owner, 2026-11-29: "atualize
/// isso dinamicamente"): the lowest "## FASE n" whose exit-validation section still has an open item. tools/plan_status.py
/// writes the block; this test fails when someone ticks or adds plan items without re-running it.
/// </summary>
public sealed class PlanStatusTests
{
    private const string Begin = "<!-- plan-status:begin -->";
    private const string End = "<!-- plan-status:end -->";

    [Fact]
    public void Plan_phase_block_matches_the_checkboxes()
    {
        string text = File.ReadAllText(Path.Combine(ContentTestSupport.FindRepoRoot(), "docs", "PLANO_DESENVOLVIMENTO.md"));
        int b = text.IndexOf(Begin, StringComparison.Ordinal);
        int e = text.IndexOf(End, StringComparison.Ordinal);
        Assert.True(b >= 0 && e > b, "The plan must keep the plan-status markers.");
        string block = text[(b + Begin.Length)..e];

        var phases = Count(text.Split('\n'));
        int? current = phases.Keys.OrderBy(p => p).Cast<int?>().FirstOrDefault(p => phases[p!.Value].ExitOpen > 0);
        const string stale = " Run: python3 -I tools/plan_status.py";

        if (current is { } phase)
            Assert.True(block.Contains($"Fase atual (calculada): Fase {phase}**", StringComparison.Ordinal), "Current phase is stale." + stale);
        foreach (var (p, c) in phases)
        {
            string row = $"| Fase {p} | {c.Done}/{c.Done + c.Open} | {c.ExitDone}/{c.ExitDone + c.ExitOpen} |";
            Assert.True(block.Contains(row, StringComparison.Ordinal), $"Row for Fase {p} is stale (expected '{row}')." + stale);
        }
    }

    private sealed class Counts
    {
        public int Done, Open, ExitDone, ExitOpen;
    }

    private static SortedDictionary<int, Counts> Count(IEnumerable<string> lines)
    {
        var phases = new SortedDictionary<int, Counts>();
        Counts? phase = null;
        bool inExit = false;
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r');
            var m = Regex.Match(line, @"^## FASE (\d+)");
            if (m.Success)
            {
                phase = new Counts();
                phases[int.Parse(m.Groups[1].Value)] = phase;
                inExit = false;
                continue;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                phase = null;
                continue;
            }
            if (phase is null)
                continue;
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                inExit = line.StartsWith("### Validação de Saída", StringComparison.Ordinal);
                continue;
            }
            var box = Regex.Match(line, @"^\s*- \[( |x|X)\]");
            if (!box.Success)
                continue;
            bool done = box.Groups[1].Value != " ";
            if (done) phase.Done++; else phase.Open++;
            if (inExit)
            {
                if (done) phase.ExitDone++; else phase.ExitOpen++;
            }
        }
        return phases;
    }
}
