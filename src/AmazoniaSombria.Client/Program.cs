using AmazoniaSombria.Client.Bootstrap;
using AmazoniaSombria.Infrastructure.Logging;
using AmazoniaSombria.Infrastructure.Paths;

// Top-level crash safety (R6-05): any exception that would end the process is written to amazonia.log and the running
// session gets the same save as a normal close (D38) before the process exits with the original error.
GameHost? host = null;

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    ReportFatal(e.ExceptionObject as Exception ?? new InvalidOperationException($"Non-exception thrown: {e.ExceptionObject}"),
        "unhandled exception");

// An unobserved background task does not end the process; it is only logged.
TaskScheduler.UnobservedTaskException += (_, e) =>
{
    if (host is not null)
        host.ReportUnobservedTaskError(e.Exception);
    e.SetObserved();
};

using var game = new GameHost();
host = game;
try
{
    game.Run();
}
catch (Exception ex)
{
    ReportFatal(ex, "game loop");
    throw;
}

void ReportFatal(Exception exception, string source)
{
    if (host?.HandleFatalError(exception, source) == true)
        return;

    // The game log does not exist yet (the crash happened during boot): write a log of its own.
    using var log = new FileLog(new AppPaths().LogsDirectory);
    log.Error("Crash", $"Unhandled exception before the game log was ready ({source}): {exception}");
}
