namespace AmazoniaSombria.Infrastructure.Paths;

/// <summary>
/// Cross-platform user data, logs, saves, settings and runtime content paths.
/// </summary>
public sealed class AppPaths
{
    public const string AppFolderName = "AmazoniaSombria";

    public string ContentRoot { get; }
    public string UserDataRoot { get; }
    public string SavesDirectory => Path.Combine(UserDataRoot, "saves");
    public string SaveDatabasePath => Path.Combine(SavesDirectory, "save_profiles.db");
    public string LogsDirectory => Path.Combine(UserDataRoot, "logs");
    public string SettingsPath => Path.Combine(UserDataRoot, "settings.json");

    public AppPaths(string? contentRoot = null, string? userDataRoot = null)
    {
        ContentRoot = contentRoot ?? Path.Combine(AppContext.BaseDirectory, "Content");
        UserDataRoot = userDataRoot ?? ResolveUserDataRoot();
    }

    public void EnsureUserDirectoriesExist()
    {
        Directory.CreateDirectory(UserDataRoot);
        Directory.CreateDirectory(SavesDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    private static string ResolveUserDataRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, AppFolderName);
        }

        string? xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdg))
            return Path.Combine(xdg, AppFolderName);

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".local", "share", AppFolderName);
    }
}
