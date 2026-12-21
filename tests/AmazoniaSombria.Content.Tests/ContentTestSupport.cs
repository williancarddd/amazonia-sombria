using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Sqlite;
using AmazoniaSombria.Infrastructure.Terrain;
using AmazoniaSombria.Infrastructure.Tiled;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>Shared helpers for content tests: repo root, catalog lookup, seeded in-memory content DB, PNG size.</summary>
internal static class ContentTestSupport
{
    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AmazoniaSombria.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing AmazoniaSombria.sln.");
    }

    /// <summary>Catalog entries by id: (path, status).</summary>
    public static Dictionary<string, (string Path, string Status)> LoadCatalog(string root)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs", "GDD_ASSETS.json")));
        return doc.RootElement.GetProperty("assets").EnumerateArray().ToDictionary(
            a => a.GetProperty("id").GetString()!,
            a => (a.GetProperty("path").GetString()!, a.GetProperty("status").GetString()!),
            StringComparer.Ordinal);
    }

    /// <summary>
    /// Builds a throw-away content database from <c>docs/database_schema.sql</c> (Part 1) and every <c>data/seed</c> file,
    /// then reads it through the real loader, so a test sees exactly what the DataBuilder would produce.
    /// </summary>
    public static GameDataSet LoadSeededGameData()
    {
        string root = FindRepoRoot();
        string dbPath = Path.Combine(Path.GetTempPath(), $"amazonia_content_{Guid.NewGuid():N}.db");
        try
        {
            using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            }.ToString()))
            {
                conn.Open();
                var (contentSql, _) = SchemaBootstrap.SplitSchemaSql(File.ReadAllText(Path.Combine(root, "docs", "database_schema.sql")));
                SchemaBootstrap.ExecuteNonQuery(conn, "PRAGMA foreign_keys = ON;");
                SchemaBootstrap.ExecuteNonQuery(conn, contentSql);
                foreach (string seed in Directory.GetFiles(Path.Combine(root, "data", "seed"), "*.sql").OrderBy(Path.GetFileName))
                    SchemaBootstrap.ExecuteNonQuery(conn, File.ReadAllText(seed));
            }

            return new SqliteGameDataSource(dbPath).Load();
        }
        finally
        {
            File.Delete(dbPath);
        }
    }

    public static SqliteConnection OpenSeededContentDatabase(string root)
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        var (contentSql, _) = SchemaBootstrap.SplitSchemaSql(File.ReadAllText(Path.Combine(root, "docs", "database_schema.sql")));
        SchemaBootstrap.ExecuteNonQuery(conn, contentSql);
        foreach (string seed in Directory.GetFiles(Path.Combine(root, "data", "seed"), "*.sql").OrderBy(Path.GetFileName))
            SchemaBootstrap.ExecuteNonQuery(conn, File.ReadAllText(seed));
        return conn;
    }

    /// <summary>
    /// Reads the Tiled world with a collecting log and fails on any reader warning (R3-10): an object dropped for an
    /// unexpected class or layer, a tile without material or a water body missing from the heightfield is a content
    /// error, not a log line nobody reads.
    /// </summary>
    public static WorldLayout ReadWorldWithoutWarnings(string root, HeightfieldData? terrain = null)
    {
        var log = new CollectingLog();
        var world = new TiledWorldReader(Path.Combine(root, "content-src", "tiled", "amazonia.tiled-project"), tilesetFallbackDirectory: null, log)
            .Read(Path.Combine(root, "Content", "World", "amazonia.world"), terrain);
        Assert.True(log.Problems.Count == 0, "TiledWorldReader reported:\n" + string.Join("\n", log.Problems));
        return world;
    }

    public static (int Width, int Height) ReadPngSize(string path)
    {
        // PNG signature (8 bytes) + IHDR length/type (8 bytes), then big-endian width and height.
        Span<byte> header = stackalloc byte[24];
        using (var fs = File.OpenRead(path))
            fs.ReadExactly(header);
        return (
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[16..20]),
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[20..24]));
    }
}

/// <summary>Keeps every warning and error written to it, for tests that require a silent run.</summary>
internal sealed class CollectingLog : ILog
{
    private readonly List<string> _problems = [];
    private readonly Lock _sync = new();

    public IReadOnlyList<string> Problems
    {
        get { lock (_sync) return _problems.ToArray(); }
    }

    public void Write(LogLevel level, string category, string message)
    {
        if (level < LogLevel.Warn)
            return;
        lock (_sync)
            _problems.Add($"[{level}] [{category}] {message}");
    }
}
