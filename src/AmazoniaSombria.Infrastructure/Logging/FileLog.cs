using System.Globalization;
using AmazoniaSombria.Core.Abstractions;

namespace AmazoniaSombria.Infrastructure.Logging;

/// <summary>
/// Simple file logger with 5-file rotation in the user logs directory. Logging never throws: a line that cannot go to
/// the file (the folder could not be opened, the disk failed, or the log was already disposed) goes to stderr instead.
/// </summary>
public sealed class FileLog : ILog, IDisposable
{
    private const int MaxArchivedLogs = 5;
    private const string CurrentLogFileName = "amazonia.log";

    private readonly Lock _sync = new();
    private StreamWriter? _writer;
    private bool _disposed;

    /// <summary>Starts a new <c>amazonia.log</c>, moving the previous ones to <c>amazonia.1.log</c> … <c>amazonia.5.log</c>.</summary>
    public FileLog(string logsDirectory)
        : this(logsDirectory, append: false)
    {
    }

    private FileLog(string logsDirectory, bool append)
    {
        try
        {
            Directory.CreateDirectory(logsDirectory);
            string currentPath = Path.Combine(logsDirectory, CurrentLogFileName);
            if (!append)
                RotateIfExists(logsDirectory, currentPath);
            _writer = new StreamWriter(currentPath, append) { AutoFlush = true };
        }
        catch
        {
            _writer = null; // lines go to stderr
        }
    }

    /// <summary>
    /// Opens the current <c>amazonia.log</c> for appending, without rotating: used to report a crash after the game's
    /// own log was disposed, so the report lands at the end of that run's log.
    /// </summary>
    public static FileLog AppendTo(string logsDirectory) => new(logsDirectory, append: true);

    /// <summary>True once <see cref="Dispose"/> ran; later lines go to stderr.</summary>
    public bool IsDisposed
    {
        get { lock (_sync) return _disposed; }
    }

    public void Info(string category, string message) => Write(LogLevel.Info, category, message);
    public void Warn(string category, string message) => Write(LogLevel.Warn, category, message);
    public void Error(string category, string message) => Write(LogLevel.Error, category, message);

    public void Write(LogLevel level, string category, string message)
    {
        string stamp = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        string line = $"[{stamp}] [{level}] [{category}] {message}";

        lock (_sync)
        {
            if (_writer is not null)
            {
                try
                {
                    _writer.WriteLine(line);
                    return;
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    // Fall through to stderr: a log line must never become a second failure.
                }
            }
            WriteToStandardError(line);
        }
    }

    private static void WriteToStandardError(string line)
    {
        try
        {
            Console.Error.WriteLine(line);
        }
        catch (IOException)
        {
            // Nowhere left to write.
        }
    }

    private static void RotateIfExists(string logsDirectory, string currentPath)
    {
        if (!File.Exists(currentPath))
            return;

        string oldest = Path.Combine(logsDirectory, $"amazonia.{MaxArchivedLogs}.log");
        if (File.Exists(oldest))
            File.Delete(oldest);

        for (int i = MaxArchivedLogs - 1; i >= 1; i--)
        {
            string src = Path.Combine(logsDirectory, $"amazonia.{i}.log");
            string dst = Path.Combine(logsDirectory, $"amazonia.{i + 1}.log");
            if (File.Exists(src))
                File.Move(src, dst, overwrite: true);
        }

        File.Move(currentPath, Path.Combine(logsDirectory, "amazonia.1.log"), overwrite: true);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _disposed = true;
            _writer?.Dispose();
            _writer = null;
        }
    }
}
