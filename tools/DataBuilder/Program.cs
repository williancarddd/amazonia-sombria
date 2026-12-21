using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.DataBuilder;

internal static class Program
{
    private static int Main(string[] args)
    {
        string? output = null;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--output" && output is null && i + 1 < args.Length)
                output = args[++i];
            else if (!args[i].StartsWith('-') && root is null)
                root = args[i];
            else
            {
                Console.Error.WriteLine("Usage: DataBuilder [repo-root] [--output path]");
                return 1;
            }
        }

        string repoRoot = root is null ? FindRepoRoot() : Path.GetFullPath(root);
        string schemaPath = Path.Combine(repoRoot, "docs", "database_schema.sql");
        string seedDir = Path.Combine(repoRoot, "data", "seed");
        string outputPath = output is null
            ? Path.Combine(repoRoot, "Content", "Data", "game_data.db")
            : Path.GetFullPath(output);

        if (!File.Exists(schemaPath))
        {
            Console.Error.WriteLine($"Schema file not found: {schemaPath}");
            return 1;
        }

        string fullSchema = File.ReadAllText(schemaPath);
        var (contentSchemaSql, _) = SchemaBootstrap.SplitSchemaSql(fullSchema);

        string? outDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outDir))
            Directory.CreateDirectory(outDir);

        string tempPath = $"{outputPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            var csb = new SqliteConnectionStringBuilder
            {
                DataSource = tempPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
            };

            using (var conn = new SqliteConnection(csb.ToString()))
            {
                conn.Open();
                SchemaBootstrap.ExecuteNonQuery(conn, "PRAGMA foreign_keys = ON;");
                SchemaBootstrap.ExecuteNonQuery(conn, contentSchemaSql);

                if (Directory.Exists(seedDir))
                {
                    var seedFiles = Directory.GetFiles(seedDir, "*.sql")
                        .OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal)
                        .ToArray();

                    foreach (string seedFile in seedFiles)
                    {
                        Console.WriteLine($"[DataBuilder] Applying seed: {Path.GetFileName(seedFile)}");
                        SchemaBootstrap.ExecuteNonQuery(conn, File.ReadAllText(seedFile));
                    }
                }

                // Validate foreign keys and database integrity.
                using (var fkCmd = conn.CreateCommand())
                {
                    fkCmd.CommandText = "PRAGMA foreign_key_check;";
                    using var reader = fkCmd.ExecuteReader();
                    int violations = 0;
                    while (reader.Read())
                    {
                        violations++;
                        Console.Error.WriteLine($"FK violation: table={reader.GetString(0)} rowid={reader.GetInt64(1)} parent={reader.GetString(2)}");
                    }
                    if (violations > 0)
                        return 2;
                }

                using (var intCmd = conn.CreateCommand())
                {
                    intCmd.CommandText = "PRAGMA integrity_check;";
                    string? status = intCmd.ExecuteScalar() as string;
                    if (!string.Equals(status, "ok", StringComparison.OrdinalIgnoreCase))
                    {
                        Console.Error.WriteLine($"Integrity check failed: {status}");
                        return 3;
                    }
                }
            }

            File.Move(tempPath, outputPath, overwrite: true);
            Console.WriteLine($"[DataBuilder] Generated {outputPath}");
            return 0;
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AmazoniaSombria.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }
}
