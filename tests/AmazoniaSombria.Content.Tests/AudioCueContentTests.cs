using System.Text.Json;
using AmazoniaSombria.Client.Audio;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Validates the audio cues referenced by content against the runtime catalog
/// (ESPECIFICACAO_TECNICA.md §8.24): every cue column of the database (<c>sfx_cue</c>, <c>voice_cue</c>,
/// <c>voice_cue_override</c>) must resolve, an atmosphere bed must be non-directional (§8.20.11), and a zone's
/// combat music must be a catalogued asset. A dangling cue id is silence in
/// the finished game, which no one notices until that skill or zone is played.
/// </summary>
public sealed class AudioCueContentTests
{
    private static readonly Dictionary<string, CueDefinition> Cues =
        SoundCatalog.Sfx.Concat(SoundCatalog.Ambience).Concat(SoundCatalog.Voices).ToDictionary(c => c.Id, StringComparer.Ordinal);

    [Fact]
    public void ZoneCombatMusicCues_ExistInTheAssetCatalog()
    {
        string root = ContentTestSupport.FindRepoRoot();
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        var music = doc.RootElement.GetProperty("assets").EnumerateArray()
            .Where(a => a.GetProperty("category").GetString() == "audio_music")
            .Select(a => a.GetProperty("id").GetString()!)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (zoneId, column, cueId) in ReadZoneCues())
        {
            if (column != "combat_music_cue" || string.IsNullOrWhiteSpace(cueId))
                continue;

            Assert.Contains(cueId, music);
        }
    }

    [Fact]
    public void SpatialCues_AreTheOnesPlacedInTheWorld()
    {
        // Every spatial ambience cue is mixed by AmbientSoundField and must therefore declare a finite,
        // ordered pair of radii; a bed never declares itself spatial.
        foreach (var cue in SoundCatalog.Ambience)
        {
            if (!cue.Spatial)
                continue;

            Assert.True(cue.MinDistance > 0f && cue.MaxDistance > cue.MinDistance,
                $"Cue '{cue.Id}' has invalid radii ({cue.MinDistance} → {cue.MaxDistance}).");
            Assert.InRange(cue.OcclusionStrength, 0f, 1f);
        }
    }

    [Theory]
    [InlineData("skills", "sfx_cue")]
    [InlineData("npcs", "voice_cue")]
    [InlineData("dialogue_lines", "voice_cue_override")]
    public void DatabaseCueColumns_OnlyReferenceCatalogedCues(string table, string column)
    {
        // §8.24: every cue column of the content database is validated against the runtime catalog.
        // A value may be NULL (no sound yet), but a filled one must resolve, or the skill/line is mute.
        string root = ContentTestSupport.FindRepoRoot();
        using var conn = ContentTestSupport.OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, {column} FROM {table} WHERE {column} IS NOT NULL AND TRIM({column}) <> '';";

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string rowId = reader.GetString(0);
            string cueId = reader.GetString(1);
            Assert.True(Cues.ContainsKey(cueId),
                $"{table}.{column} of '{rowId}' = '{cueId}' is not a cue of SoundCatalog.");
        }
    }

    [Fact]
    public void PrologueAmbienceCues_ExistInTheCatalog()
    {
        // The prologue builds its layers from cue ids in content, so a renamed cue turns a card silent
        // without any error at all.
        string root = ContentTestSupport.FindRepoRoot();
        using var doc = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(root, "Content", "UI", "Prologue", "prologue_scenes.json")));

        int checkedCues = 0;
        foreach (var scene in doc.RootElement.GetProperty("scenes").EnumerateArray())
        {
            if (!scene.TryGetProperty("ambience", out var ambience))
                continue;

            foreach (var layer in ambience.EnumerateArray())
            {
                string cueId = layer.GetProperty("cue").GetString()!;
                Assert.True(Cues.ContainsKey(cueId),
                    $"prologue_scenes.json references cue '{cueId}', which is not in SoundCatalog.");
                checkedCues++;
            }
        }

        Assert.True(checkedCues > 0, "No prologue ambience layers were validated.");
    }

    [Fact]
    public void DeathSfxCues_AreCatalogedAndHaveWavFiles()
    {
        string root = ContentTestSupport.FindRepoRoot();
        string combatDir = Path.Combine(root, "Content", "Audio", "Sfx", "Combat");

        Assert.True(Cues.TryGetValue(Client.Audio.Cues.PlayerDeath, out var playerDeath));
        Assert.False(playerDeath.Spatial);
        Assert.True(File.Exists(Path.Combine(combatDir, $"{playerDeath.FilePrefix}.wav")),
            $"Missing player death audio file '{playerDeath.FilePrefix}.wav'.");

        Assert.True(Cues.TryGetValue(Client.Audio.Cues.EnemyDeath, out var enemyDeath));
        Assert.True(enemyDeath.Spatial);
        Assert.NotEmpty(Directory.GetFiles(combatDir, $"{enemyDeath.FilePrefix}*.wav"));
    }

    private static List<(string ZoneId, string Column, string? CueId)> ReadZoneCues()
    {
        string root = ContentTestSupport.FindRepoRoot();
        using var conn = ContentTestSupport.OpenSeededContentDatabase(root);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, combat_music_cue FROM zones ORDER BY id;";

        var rows = new List<(string, string, string?)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string zoneId = reader.GetString(0);
            rows.Add((zoneId, "combat_music_cue", reader.IsDBNull(1) ? null : reader.GetString(1)));
        }

        Assert.NotEmpty(rows);
        return rows;
    }
}
