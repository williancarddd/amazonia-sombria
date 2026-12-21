using AmazoniaSombria.Infrastructure.Logging;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

/// <summary>The game log never turns a log line into a second failure (crash handler after teardown, R6-05).</summary>
public sealed class FileLogTests
{
    [Fact]
    public void Logging_after_dispose_does_not_throw_and_reports_it()
    {
        using var dir = new TempSaveDirectory();
        var log = new FileLog(dir.Path);
        log.Info("Test", "before");

        log.Dispose();
        log.Error("Crash", "after the teardown");
        log.Dispose();

        Assert.True(log.IsDisposed);
        Assert.Contains("before", File.ReadAllText(Path.Combine(dir.Path, "amazonia.log")), StringComparison.Ordinal);
    }

    [Fact]
    public void AppendTo_adds_to_the_current_log_without_rotating_it()
    {
        using var dir = new TempSaveDirectory();
        using (var log = new FileLog(dir.Path))
            log.Info("Boot", "session line");

        using (var crash = FileLog.AppendTo(dir.Path))
        {
            Assert.False(crash.IsDisposed);
            crash.Error("Crash", "crash line");
        }

        string[] lines = File.ReadAllLines(Path.Combine(dir.Path, "amazonia.log"));
        Assert.Equal(2, lines.Length);
        Assert.Contains("session line", lines[0], StringComparison.Ordinal);
        Assert.Contains("[Error] [Crash] crash line", lines[1], StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(dir.Path, "amazonia.1.log")));
    }

    [Fact]
    public void A_new_log_still_rotates_the_previous_one()
    {
        using var dir = new TempSaveDirectory();
        using (var first = new FileLog(dir.Path))
            first.Info("Boot", "first run");
        using (var second = new FileLog(dir.Path))
            second.Info("Boot", "second run");

        Assert.Contains("first run", File.ReadAllText(Path.Combine(dir.Path, "amazonia.1.log")), StringComparison.Ordinal);
        Assert.DoesNotContain("first run", File.ReadAllText(Path.Combine(dir.Path, "amazonia.log")), StringComparison.Ordinal);
    }
}
