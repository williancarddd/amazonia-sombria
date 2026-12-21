using AmazoniaSombria.Infrastructure.Settings;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

public sealed class SettingsStoreTests
{
    [Fact]
    public void JsonSettingsStore_RoundTripsAndNormalizesInvalidValues()
    {
        string tempPath = Path.Combine(Path.GetTempPath(), $"amazonia_settings_{Guid.NewGuid():N}.json");
        try
        {
            var store = new JsonSettingsStore(tempPath);

            // Missing file returns clean defaults
            var defaults = store.Load();
            Assert.Equal(1.0f, defaults.MasterVolume);
            Assert.Equal(0.0f, defaults.AmbienceVolume); // background ambience is off by default
            Assert.Equal(1280, defaults.ResolutionWidth);
            Assert.Equal("normal", defaults.DefaultDifficultyId);
            Assert.True(defaults.ShowNpcNames);
            Assert.Equal(UserSettings.CastModeHoldToAim, defaults.SkillCastMode);

            // Out-of-range values are clamped/normalized on Save & Load
            var custom = new UserSettings(
                MasterVolume: 1.5f,
                SfxVolume: -0.2f,
                UiVolume: 0.6f,
                AmbienceVolume: 0.8f,
                Fullscreen: true,
                ResolutionWidth: 1600,
                ResolutionHeight: 900,
                VSync: false,
                DefaultDifficultyId: "hard",
                KeyBindings: new Dictionary<string, string> { ["Dodge"] = "LeftControl" },
                ShowNpcNames: false,
                SkillCastMode: UserSettings.CastModeInstant);

            store.Save(custom);
            var loaded = store.Load();

            Assert.Equal(1.0f, loaded.MasterVolume);
            Assert.Equal(0.0f, loaded.SfxVolume);
            Assert.Equal(0.6f, loaded.UiVolume, precision: 3);
            Assert.Equal(0.8f, loaded.AmbienceVolume, precision: 3);
            Assert.True(loaded.Fullscreen);
            Assert.Equal(1600, loaded.ResolutionWidth);
            Assert.Equal(900, loaded.ResolutionHeight);
            Assert.False(loaded.VSync);
            Assert.Equal("hard", loaded.DefaultDifficultyId);
            Assert.Equal("LeftControl", loaded.KeyBindings!["Dodge"]);
            Assert.False(loaded.ShowNpcNames);
            Assert.Equal(UserSettings.CastModeInstant, loaded.SkillCastMode);

            // Legacy JSON missing ShowNpcNames / SkillCastMode defaults cleanly
            File.WriteAllText(tempPath, """{"MasterVolume": 0.9, "DefaultDifficultyId": "normal"}""");
            var legacy = store.Load();
            Assert.True(legacy.ShowNpcNames);
            Assert.Equal(UserSettings.CastModeHoldToAim, legacy.SkillCastMode);

            // Invalid SkillCastMode normalizes to hold_to_aim
            File.WriteAllText(tempPath, """{"SkillCastMode": "unknown_mode"}""");
            var normalized = store.Load();
            Assert.Equal(UserSettings.CastModeHoldToAim, normalized.SkillCastMode);

            // Corrupted JSON falls back cleanly to defaults
            File.WriteAllText(tempPath, "{ broken json");
            var recovered = store.Load();
            Assert.Equal("normal", recovered.DefaultDifficultyId);
            Assert.Equal(1280, recovered.ResolutionWidth);
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
            foreach (string bad in Directory.GetFiles(Path.GetDirectoryName(tempPath)!, Path.GetFileName(tempPath) + ".bad-*"))
                File.Delete(bad);
        }
    }

    [Fact]
    public void JsonSettingsStore_MovesAnUnparsableFileAsideAndLogsIt()
    {
        // R3-12: the player's bad file is kept as settings.json.bad-<utc>, so the next save cannot erase the evidence.
        using var dir = new TempSaveDirectory();
        string path = Path.Combine(dir.Path, "settings.json");
        const string truncated = """{"MasterVolume": 0.4, "KeyBindings": {"Dodge": """;
        File.WriteAllText(path, truncated);
        var log = new ListLog();
        var store = new JsonSettingsStore(path, log);

        var loaded = store.Load();

        Assert.Equal(new UserSettings(), loaded);
        Assert.False(File.Exists(path));
        string bad = Assert.IsType<string>(store.LastBadFilePath);
        Assert.Matches(@"settings\.json\.bad-\d{8}T\d{6}Z(-\d+)?$", bad);
        Assert.Equal(truncated, File.ReadAllText(bad));
        Assert.Single(log.At(Core.Abstractions.LogLevel.Warn), m => m.Contains(bad, StringComparison.Ordinal));

        // A later save writes a fresh file and leaves the bad copy alone.
        store.Save(loaded with { MasterVolume = 0.3f });
        Assert.Equal(0.3f, store.Load().MasterVolume, precision: 3);
        Assert.True(File.Exists(bad));
    }

    [Fact]
    public void JsonSettingsStore_KeepsEveryEarlierBadFile()
    {
        // R2 (W2 review): a second bad file, even within the same second, never overwrites the first one.
        using var dir = new TempSaveDirectory();
        string path = Path.Combine(dir.Path, "settings.json");
        var store = new JsonSettingsStore(path);

        File.WriteAllText(path, "{ first broken");
        store.Load();
        string first = store.LastBadFilePath!;
        File.WriteAllText(path, "{ second broken");
        store.Load();
        string second = store.LastBadFilePath!;

        Assert.NotEqual(first, second);
        Assert.Equal("{ first broken", File.ReadAllText(first));
        Assert.Equal("{ second broken", File.ReadAllText(second));
        Assert.Equal(2, Directory.GetFiles(dir.Path, "settings.json.bad-*").Length);
    }

    [Fact]
    public void UserSettings_KeepsOnlyDifficultiesTheContentDatabaseDefines()
    {
        // R3-12: the ids come from difficulty_presets, not from a list in code.
        string[] presets = ["easy", "normal", "hard", "nightmare"];

        Assert.Equal("nightmare", new UserSettings(DefaultDifficultyId: "nightmare").WithKnownDifficulty(presets).DefaultDifficultyId);
        Assert.Equal("normal", new UserSettings(DefaultDifficultyId: "legacy").WithKnownDifficulty(presets).DefaultDifficultyId);
        Assert.Equal("calm", new UserSettings(DefaultDifficultyId: "legacy").WithKnownDifficulty(["calm", "harsh"]).DefaultDifficultyId);
        Assert.Equal("nightmare", new UserSettings(DefaultDifficultyId: "nightmare").Normalized().DefaultDifficultyId);
        Assert.Equal(UserSettings.DefaultDifficulty, new UserSettings(DefaultDifficultyId: " ").Normalized().DefaultDifficultyId);
    }
}
