using System.Globalization;
using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Infrastructure.Settings;

public sealed record UserSettings(
    float MasterVolume = 1.0f,
    float SfxVolume = 1.0f,
    float UiVolume = 1.0f,
    float AmbienceVolume = 0.0f, // background ambience starts muted; the player turns it up in Configurações
    float MusicVolume = 1.0f,
    bool Fullscreen = false,
    int ResolutionWidth = 1280,
    int ResolutionHeight = 720,
    bool VSync = true,
    string DefaultDifficultyId = UserSettings.DefaultDifficulty,
    Dictionary<string, string>? KeyBindings = null,
    bool ShowNpcNames = true,
    string SkillCastMode = "hold_to_aim",
    bool ShowRangedAttackIndicator = false)
{
    public const string CastModeHoldToAim = "hold_to_aim";
    public const string CastModeInstant = "instant";

    /// <summary>Difficulty preset (<c>difficulty_presets.id</c>) a fresh install starts with.</summary>
    public const string DefaultDifficulty = "normal";

    public static readonly (int Width, int Height)[] SupportedResolutions =
    [
        (1280, 720),
        (1600, 900),
        (1920, 1080),
    ];

    public UserSettings Normalized()
    {
        int w = ResolutionWidth;
        int h = ResolutionHeight;
        if (!SupportedResolutions.Any(r => r.Width == w && r.Height == h))
        {
            w = 1280;
            h = 720;
        }

        // Whether the id names a real preset is checked against the content database (WithKnownDifficulty).
        string diff = string.IsNullOrWhiteSpace(DefaultDifficultyId) ? DefaultDifficulty : DefaultDifficultyId;

        string castMode = SkillCastMode is CastModeHoldToAim or CastModeInstant
            ? SkillCastMode
            : CastModeHoldToAim;

        return this with
        {
            MasterVolume = Math.Clamp(MasterVolume, 0f, 1f),
            SfxVolume = Math.Clamp(SfxVolume, 0f, 1f),
            UiVolume = Math.Clamp(UiVolume, 0f, 1f),
            AmbienceVolume = Math.Clamp(AmbienceVolume, 0f, 1f),
            MusicVolume = Math.Clamp(MusicVolume, 0f, 1f),
            ResolutionWidth = w,
            ResolutionHeight = h,
            DefaultDifficultyId = diff,
            SkillCastMode = castMode,
        };
    }

    /// <summary>
    /// Keeps <see cref="DefaultDifficultyId"/> when it names one of <paramref name="knownDifficultyIds"/> (the
    /// <c>difficulty_presets</c> rows); otherwise falls back to <see cref="DefaultDifficulty"/>, or to the first known id
    /// when even that one is missing from the data.
    /// </summary>
    public UserSettings WithKnownDifficulty(IReadOnlyCollection<string> knownDifficultyIds)
    {
        ArgumentNullException.ThrowIfNull(knownDifficultyIds);
        if (knownDifficultyIds.Count == 0 || knownDifficultyIds.Contains(DefaultDifficultyId, StringComparer.Ordinal))
            return this;

        string fallback = knownDifficultyIds.Contains(DefaultDifficulty, StringComparer.Ordinal)
            ? DefaultDifficulty
            : knownDifficultyIds.First();
        return this with { DefaultDifficultyId = fallback };
    }
}

public sealed class JsonSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private const string LogCategory = "Settings";

    private readonly string _settingsPath;
    private readonly ILog? _log;

    public JsonSettingsStore(string settingsPath, ILog? log = null)
    {
        _settingsPath = settingsPath;
        _log = log;
    }

    /// <summary>
    /// Where the last settings file that could not be parsed was moved during this run
    /// (<c>settings.json.bad-&lt;utc&gt;</c>), or null when none was. Every bad file keeps its own name, so neither the
    /// next save nor a later bad file erases an earlier one.
    /// </summary>
    public string? LastBadFilePath { get; private set; }

    /// <summary>
    /// Reads the settings, or the defaults when there is no file. A file that is not valid settings JSON is logged and
    /// moved to a timestamped <c>settings.json.bad-&lt;utc&gt;</c> (<see cref="LastBadFilePath"/>) before falling back to
    /// the defaults; a file that cannot be read (locked, no permission) is logged and left in place.
    /// </summary>
    public UserSettings Load()
    {
        if (!File.Exists(_settingsPath))
            return new UserSettings();

        string json;
        try
        {
            json = File.ReadAllText(_settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Warn(LogCategory, $"Could not read '{_settingsPath}' ({ex.Message}); using default settings.");
            return new UserSettings();
        }

        try
        {
            return (JsonSerializer.Deserialize<UserSettings>(json, SerializerOptions) ?? new UserSettings()).Normalized();
        }
        catch (JsonException ex)
        {
            QuarantineBadFile(ex);
            return new UserSettings();
        }
    }

    public void Save(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = settings.Normalized();

        string? dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string tmpPath = _settingsPath + ".tmp";
        File.WriteAllText(tmpPath, JsonSerializer.Serialize(normalized, SerializerOptions));
        File.Move(tmpPath, _settingsPath, overwrite: true);
    }

    private void QuarantineBadFile(JsonException cause)
    {
        string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        string target = $"{_settingsPath}.bad-{stamp}";
        for (int n = 1; File.Exists(target); n++)
            target = $"{_settingsPath}.bad-{stamp}-{n}";

        try
        {
            File.Move(_settingsPath, target, overwrite: false);
            LastBadFilePath = target;
            _log?.Warn(LogCategory, $"'{_settingsPath}' is not valid settings JSON ({cause.Message}); moved to '{target}', using default settings.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log?.Warn(LogCategory, $"'{_settingsPath}' is not valid settings JSON ({cause.Message}) and could not be moved aside ({ex.Message}); using default settings.");
        }
    }
}
