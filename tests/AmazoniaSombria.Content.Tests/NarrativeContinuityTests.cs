using System.Text.Json;
using System.Text.RegularExpressions;
using AmazoniaSombria.Core.Definitions;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Mechanical half of the story judge (docs/NARRATIVA_CONTRATO.md, rules NC-1..NC-9): the invariants of the plot that a
/// regex can check on every <c>dotnet test</c>. The semantic half (tone, pacing, voice, plot holes) is the
/// <c>story-judge</c> agent (.claude/agents/story-judge.md), which reads the same contract.
/// </summary>
public sealed class NarrativeContinuityTests
{
    // NC-1: the Master's pact is revealed only in the final mission (and the epilogue). These phrases are the reveal.
    private static readonly Regex RevealTerms = new(
        @"\b(meu senhor|ofereci|servi-lo|pacto)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // NC-3: Yara's fate stays open in v1 (V113): no sentence about her, her necklace or "the mother" says dead or alive.
    private static readonly Regex MotherSubject = new(
        @"\b(Yara|m[ãa]e|colar)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FateWords = new(
        @"\b(morreu|morta|morto|morrer|viva|vivo|vive|assassinad[oa]|devorad[oa]|matou|matar[ãa]m?|sacrificad[oa])\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // NC-6: provisional names that the closed lexicon replaced.
    private static readonly string[] RetiredNames = ["Juraci", "Iracema", "Tainã", "Cauã", "Iago"];

    private static readonly int[] FearClueMissionSequence = [2, 3, 5, 7];

    private static readonly GameDataSet Data = ContentTestSupport.LoadSeededGameData();

    private sealed record Spoken(string Source, string MissionId, int Sequence, string Text, string? Speaker, string Mood);

    private static string FinalMissionId() =>
        Data.Missions.Values.Where(m => m.IsMainStory).OrderByDescending(m => m.SequenceOrder).First().Id;

    /// <summary>Every dialogue line and journal entry, with the mission it belongs to (ambient lines count as sequence 0).</summary>
    private static List<Spoken> AllStoryTexts()
    {
        var result = new List<Spoken>();
        foreach (var d in Data.Dialogues.Values)
        {
            string mission = d.MissionId ?? "";
            int seq = d.MissionId is not null && Data.Missions.TryGetValue(d.MissionId, out var m) ? m.SequenceOrder : 0;
            foreach (var l in d.Lines)
                result.Add(new Spoken($"{d.Id}#{l.LineOrder}", mission, seq, l.Text, l.SpeakerNpcId, l.PortraitMood));
            if (!string.IsNullOrWhiteSpace(d.JournalEntryText))
                result.Add(new Spoken($"{d.Id}/journal", mission, seq, d.JournalEntryText, null, "journal"));
        }
        foreach (var m in Data.Missions.Values)
        {
            result.Add(new Spoken($"{m.Id}/summary", m.Id, m.SequenceOrder, m.Summary, null, "mission"));
            foreach (var o in m.Objectives)
                result.Add(new Spoken($"{o.Id}/objective", m.Id, m.SequenceOrder, o.DisplayText, null, "objective"));
        }
        return result;
    }

    private static IEnumerable<string> Sentences(string text) =>
        Regex.Split(text, @"(?<=[.!?…])\s+").Where(s => s.Length > 0);

    [Fact]
    public void NC1_PactReveal_AppearsOnlyInTheFinalMission()
    {
        string final = FinalMissionId();
        var leaks = AllStoryTexts()
            .Where(t => t.MissionId != final && RevealTerms.IsMatch(t.Text))
            .Select(t => $"{t.Source}: \"{t.Text}\"")
            .ToList();

        Assert.True(leaks.Count == 0,
            "NC-1: the Master's pact is revealed before the final mission:\n" + string.Join("\n", leaks));
    }

    [Fact]
    public void NC1_PactReveal_AlsoStaysOutOfEveryOtherPlayerText()
    {
        string root = ContentTestSupport.FindRepoRoot();
        var loc = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(root, "Content", "Localization", "pt-BR.json")))!;

        var leaks = loc
            .Where(kv => !kv.Key.StartsWith("ui.epilogue.", StringComparison.Ordinal) && RevealTerms.IsMatch(kv.Value))
            .Select(kv => $"{kv.Key}: \"{kv.Value}\"")
            .ToList();

        Assert.True(leaks.Count == 0, "NC-1: reveal wording found in pt-BR.json outside the epilogue:\n" + string.Join("\n", leaks));
    }

    [Fact]
    public void NC2_RevealedPortraitMood_BelongsOnlyToTheFinalMission()
    {
        string final = FinalMissionId();
        var misuse = AllStoryTexts()
            .Where(t => t.Mood == "revealed" && t.MissionId != final)
            .Select(t => t.Source)
            .ToList();

        Assert.True(misuse.Count == 0, "NC-2: 'revealed' portrait (Kauê unmasked) used before the final mission: " + string.Join(", ", misuse));
    }

    [Fact]
    public void NC3_YarasFate_StaysUnsaid()
    {
        string root = ContentTestSupport.FindRepoRoot();
        var texts = AllStoryTexts().Select(t => (t.Source, t.Text)).ToList();
        var loc = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(root, "Content", "Localization", "pt-BR.json")))!;
        texts.AddRange(loc.Select(kv => (kv.Key, kv.Value)));

        var violations = new List<string>();
        foreach (var (source, text) in texts)
        {
            foreach (string sentence in Sentences(text))
            {
                if (MotherSubject.IsMatch(sentence) && FateWords.IsMatch(sentence))
                    violations.Add($"{source}: \"{sentence}\"");
            }
        }

        Assert.True(violations.Count == 0,
            "NC-3 (V113): a sentence about Yara/the mother/the necklace says whether she is alive or dead:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void NC3_MotherYara_SpeaksOnlyFromTheVoiceEchoOn()
    {
        var early = AllStoryTexts()
            .Where(t => t.Speaker == "mother_yara" && t.Sequence != 0 && t.Sequence < 4)
            .Select(t => t.Source)
            .ToList();
        Assert.True(early.Count == 0, "NC-3: Yara speaks before the Eco da Voz (M4): " + string.Join(", ", early));

        var ambient = AllStoryTexts().Where(t => t.Speaker == "mother_yara" && t.Sequence == 0).Select(t => t.Source).ToList();
        Assert.True(ambient.Count == 0, "NC-3: Yara has a regional/ambient line: " + string.Join(", ", ambient));
    }

    [Fact]
    public void NC4_TheScarIsPlantedInM4AndConfirmedInM6()
    {
        var scar = AllStoryTexts().Where(t => Regex.IsMatch(t.Text, @"\bcicatriz\b", RegexOptions.IgnoreCase)).ToList();
        Assert.NotEmpty(scar);

        int first = scar.Min(t => t.Sequence);
        Assert.True(first == 4, $"NC-4: the scar must first appear in M4 (Itajubá's tale), but first appears in sequence {first}.");
        Assert.Contains(scar, t => t.Sequence == 6 && t.Speaker is null && t.Mood == "dark" && t.Source.StartsWith("dlg_m6_outro#", StringComparison.Ordinal));
        Assert.Contains(scar, t => t.Source == "dlg_m6_outro/journal");
    }

    [Fact]
    public void NC5_FourFearClues_AreOrderedAndNumbered()
    {
        var clues = Data.Dialogues.Values.Where(d => d.TriggerType == "fear_clue")
            .Select(d => (d, seq: Data.Missions[d.MissionId!].SequenceOrder))
            .OrderBy(x => x.seq)
            .ToList();

        Assert.Equal(FearClueMissionSequence, clues.Select(c => c.seq).ToArray());
        for (int i = 0; i < clues.Count; i++)
            Assert.StartsWith($"Rastro #{i + 1}:", clues[i].d.JournalEntryText);
    }

    [Fact]
    public void NC6_NoRetiredProvisionalNames_InPlayerText()
    {
        var hits = AllStoryTexts()
            .Where(t => RetiredNames.Any(n => t.Text.Contains(n, StringComparison.Ordinal)))
            .Select(t => t.Source)
            .ToList();
        Assert.True(hits.Count == 0, "NC-6: provisional names retired by the lexicon appear in: " + string.Join(", ", hits));
    }

    [Fact]
    public void NC7_TheProtagonistNeverSpeaks()
    {
        Assert.DoesNotContain(Data.Npcs.Keys, id => id.Contains("protagonist", StringComparison.OrdinalIgnoreCase)
            || id.Contains("calado", StringComparison.OrdinalIgnoreCase));

        // A speakerless line is a narrator/clue line, never a quote: it carries no opening quotation mark.
        var quoted = AllStoryTexts()
            .Where(t => t.Speaker is null && t.Mood != "journal" && t.Mood != "mission" && t.Mood != "objective" && t.Text.Contains('"'))
            .Select(t => t.Source)
            .ToList();
        Assert.True(quoted.Count == 0, "NC-7: speakerless lines must not quote anyone: " + string.Join(", ", quoted));
    }

    [Fact]
    public void NC8_EveryMissionHasItsClosingBeat()
    {
        // M1..M6 close with a mission_end dialogue (M7 hands over to the descent; M8 ends in the epilogue).
        foreach (var m in Data.Missions.Values.Where(m => m.IsMainStory && m.SequenceOrder <= 6))
        {
            Assert.Contains(Data.Dialogues.Values, d => d.MissionId == m.Id && d.TriggerType == "mission_end" && d.Lines.Count > 0);
        }
    }

    [Fact]
    public void NC9_TheNarrativeContractExists_AndNamesTheJudge()
    {
        string root = ContentTestSupport.FindRepoRoot();
        string contract = File.ReadAllText(Path.Combine(root, "docs", "NARRATIVA_CONTRATO.md"));
        foreach (string rule in new[] { "NC-1", "NC-2", "NC-3", "NC-4", "NC-5", "NC-6", "NC-7", "NC-8" })
            Assert.Contains(rule, contract);

        Assert.True(File.Exists(Path.Combine(root, ".claude", "agents", "story-judge.md")),
            "The story-judge agent definition (.claude/agents/story-judge.md) is missing.");
    }
}
