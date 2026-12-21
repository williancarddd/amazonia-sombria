using System.Text.Json;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// The final boss is 100% sprite (V106) and the M7 ambush is the five archetypes in tier 5 (V107): the sheets the seed
/// names exist and carry every clip the view asks for, no sheet passes 4096 px a side, the Kauê and the Anhangá fire
/// their radial special, and the guard wave of the ambush is one elite per archetype.
/// </summary>
public sealed class FinalBossSpritesTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();
    private static readonly Lazy<GameDataSet> Seed = new(LoadSeededData);

    private static GameDataSet LoadSeededData()
    {
        string path = Path.Combine(Path.GetTempPath(), $"amazonia_finalboss_{Guid.NewGuid():N}.db");
        try
        {
            using (var memory = ContentTestSupport.OpenSeededContentDatabase(Root))
            using (var file = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                file.Open();
                memory.BackupDatabase(file);
            }
            return new SqliteGameDataSource(path).Load();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static JsonElement ReadSheet(string stem)
    {
        string json = File.ReadAllText(Path.Combine(Root, "Content", "Sprites", "Bosses", stem + ".json"));
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    private static HashSet<string> Clips(JsonElement sheet) =>
        sheet.GetProperty("animations").EnumerateArray().Select(a => a.GetProperty("name").GetString()!).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void Anhanga_sheets_exist_stay_within_4096_px_and_carry_the_clips_the_view_plays()
    {
        var anhanga = BossEncounterProfile.From(Seed.Value.Enemies["void_anhanga"]);
        var sheets = anhanga.SpriteSheets ?? throw new InvalidOperationException("void_anhanga declares no sprite_sheets");
        var catalog = ContentTestSupport.LoadCatalog(Root)["boss_void_anhanga"];
        Assert.Equal("done", catalog.Status);
        string massStem = Path.GetFileNameWithoutExtension(catalog.Path);

        foreach (string stem in new[] { massStem, sheets.Forms, sheets.Transition, sheets.Core })
        {
            string png = Path.Combine(Root, "Content", "Sprites", "Bosses", stem + ".png");
            Assert.True(File.Exists(png), $"missing {stem}.png");
            var (width, height) = ContentTestSupport.ReadPngSize(png);
            Assert.True(width <= 4096 && height <= 4096, $"{stem}.png is {width}x{height}, over 4096 px a side");
        }

        var mass = Clips(ReadSheet(massStem));
        foreach (string clip in new[] { "idle", "patrol", "alert", "hurt", "death", "form_break" })
            Assert.Contains(clip, mass);

        var formsSheet = ReadSheet(sheets.Forms);
        int formDirections = formsSheet.GetProperty("directions").GetInt32();
        Assert.Equal(4, formDirections);
        string[] formSuffixes = ["_s", "_e", "_n"];
        var formClips = Clips(formsSheet);
        foreach (string form in anhanga.Phases.Where(p => p.Stage == "2A").Select(p => p.Form!))
        {
            Assert.Contains(BossFormClipNames.Morph(form), mass);
            foreach (string baseName in new[] { "idle", "patrol", "attack" })
            foreach (string suffix in formSuffixes)
                Assert.Contains($"{form}_{baseName}{suffix}", formClips);
        }

        Assert.Contains("transition", Clips(ReadSheet(sheets.Transition)));
        var core = Clips(ReadSheet(sheets.Core));
        foreach (string clip in new[] { "idle", "patrol", "alert", "attack", "hurt", "death" })
            Assert.Contains(clip, core);
    }

    [Fact]
    public void Both_final_bosses_fire_the_radial_special_in_every_phase()
    {
        foreach (string id in new[] { "master_kaue", "void_anhanga" })
        {
            var profile = BossEncounterProfile.From(Seed.Value.Enemies[id]);
            Assert.NotNull(profile.ThornBurst);
            Assert.All(profile.Phases, phase => Assert.Contains(BossEncounterProfile.ThornBurstAttackId, phase.AttackPattern));
        }
    }

    [Fact]
    public void The_m7_ambush_is_one_elite_of_each_archetype_in_tier_5()
    {
        var objective = Seed.Value.Missions["m7_no_return"].Objectives.Single(o => o.Id == "m7_obj3");
        Assert.Equal("defend", objective.ObjectiveType);

        using var config = JsonDocument.Parse(objective.WorldBehaviorJson!);
        var roster = config.RootElement.GetProperty("enemies").EnumerateArray().Select(e => Seed.Value.Enemies[e.GetString()!]).ToArray();

        Assert.Equal(5, roster.Length);
        Assert.All(roster, enemy => Assert.Equal(5, enemy.DifficultyTier));
        Assert.Equal(
            ["armored", "fast", "melee", "night_stalker", "ranged"],
            roster.Select(enemy => enemy.Archetype).OrderBy(a => a, StringComparer.Ordinal).ToArray());
        foreach (var elite in roster.Where(e => e.Id.EndsWith("_elite", StringComparison.Ordinal)))
            Assert.NotNull(EnemyBehaviorProfile.FromDefinition(elite).PaletteTint);
    }
}

/// <summary>Clip names the final boss sheets are packed with (the same rule as <c>BossFormSheets.MorphClip</c> in the client).</summary>
internal static class BossFormClipNames
{
    public static string Morph(string form) => form + "_morph";
}
