using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Content.Tests;

/// <summary>
/// Generated files are versioned so a fresh clone runs (Content/Data/game_data.db, Content/World/terrain_height.*).
/// These tests catch a seed or map edited without re-running its generator.
/// </summary>
public sealed class GeneratedContentTests
{
    private static readonly string Root = ContentTestSupport.FindRepoRoot();

    [Fact]
    public void Committed_content_database_matches_the_seeds()
    {
        string dbPath = Path.Combine(Root, "Content", "Data", "game_data.db");
        Assert.True(File.Exists(dbPath), "Content/Data/game_data.db missing: run `dotnet run --project tools/DataBuilder`.");

        string? referencePath = Environment.GetEnvironmentVariable("AMAZONIA_REFERENCE_CONTENT_DB");
        using var seeded = referencePath is null
            ? ContentTestSupport.OpenSeededContentDatabase(Root)
            : OpenReadOnly(referencePath);
        using var committed = OpenReadOnly(dbPath);
        Assert.Equal(SchemaObjects(seeded), SchemaObjects(committed));

        foreach (string table in Tables(seeded))
        {
            Assert.True(Rows(seeded, table).SequenceEqual(Rows(committed, table)),
                $"game_data.db table '{table}' differs from data/seed: run `dotnet run --project tools/DataBuilder`.");
        }
    }

    [Fact]
    public void Committed_heightfield_was_built_from_the_current_maps()
    {
        string worldDir = Path.Combine(Root, "Content", "World");
        string meta = Path.Combine(worldDir, "terrain_height.json");
        string binary = Path.Combine(worldDir, "terrain_height.r16");
        Assert.True(File.Exists(meta) && File.Exists(binary),
            "terrain_height.r16/.json missing: run `python3 tools/build_heightmap.py`.");

        using var doc = JsonDocument.Parse(File.ReadAllText(meta));
        using var samples = File.OpenRead(binary);
        Assert.Equal(doc.RootElement.GetProperty("r16_sha256").GetString(),
            Convert.ToHexStringLower(SHA256.HashData(samples)));
        string recorded = doc.RootElement.GetProperty("sources_sha256").GetString() ?? "";
        Assert.True(recorded == SourcesHash(worldDir),
            "Maps changed after the heightfield was built: run `python3 tools/build_heightmap.py`.");
    }

    /// <summary>Same digest as tools/build_heightmap.py: relative path + bytes of the .world and region maps.</summary>
    private static string SourcesHash(string worldDir)
    {
        var files = new List<string> { "amazonia.world" };
        files.AddRange(Directory.GetFiles(Path.Combine(worldDir, "Regions"), "*.tmj").Select(f => "Regions/" + Path.GetFileName(f)));
        files.Sort(StringComparer.Ordinal);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string rel in files)
        {
            sha.AppendData(Encoding.UTF8.GetBytes(rel));
            sha.AppendData(File.ReadAllBytes(Path.Combine(worldDir, rel.Replace('/', Path.DirectorySeparatorChar))));
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static SqliteConnection OpenReadOnly(string path)
    {
        var options = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        };
        var connection = new SqliteConnection(options.ToString());
        connection.Open();
        return connection;
    }

    private static List<(string Type, string Name, string Sql)> SchemaObjects(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT type, name, sql FROM sqlite_master
            WHERE type IN ('table', 'index') AND sql IS NOT NULL AND name NOT LIKE 'sqlite_%'
            ORDER BY type, name
            """;
        using var reader = cmd.ExecuteReader();
        var objects = new List<(string, string, string)>();
        while (reader.Read())
            objects.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2).ReplaceLineEndings("\n")));
        return objects;
    }

    private static List<string> Tables(SqliteConnection db)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
        using var r = cmd.ExecuteReader();
        var names = new List<string>();
        while (r.Read())
            names.Add(r.GetString(0));
        return names;
    }

    /// <summary>Every row as text, sorted, so insertion order does not matter.</summary>
    private static List<string> Rows(SqliteConnection db, string table)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = $"SELECT * FROM \"{table}\"";
        using var r = cmd.ExecuteReader();
        var rows = new List<string>();
        while (r.Read())
        {
            var cells = new string[r.FieldCount];
            for (int i = 0; i < r.FieldCount; i++)
                cells[i] = r.IsDBNull(i) ? "NULL" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            rows.Add(string.Join("\u001f", cells));
        }
        rows.Sort(StringComparer.Ordinal);
        return rows;
    }
}
