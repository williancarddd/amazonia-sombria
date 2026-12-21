using System.Text;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Session;
using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.Infrastructure.Tests;

/// <summary>A unique temporary folder for one test's save files, deleted afterwards.</summary>
internal sealed class TempSaveDirectory : IDisposable
{
    public TempSaveDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"amazonia_save_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string SaveFile => System.IO.Path.Combine(Path, "save_profiles.db");

    /// <summary>Every file of the folder except the live save file (quarantined copies, journals).</summary>
    public string[] OtherFiles() => Directory.GetFiles(Path)
        .Where(f => !string.Equals(f, SaveFile, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .ToArray();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp folder is harmless; never fail a test on cleanup.
        }
    }
}

/// <summary>Collects log lines so tests can assert what was reported.</summary>
internal sealed class ListLog : ILog
{
    private readonly Lock _sync = new();
    private readonly List<(LogLevel Level, string Category, string Message)> _entries = [];

    public IReadOnlyList<(LogLevel Level, string Category, string Message)> Entries
    {
        get { lock (_sync) return _entries.ToArray(); }
    }

    public IEnumerable<string> At(LogLevel level) => Entries.Where(e => e.Level == level).Select(e => e.Message);

    public void Write(LogLevel level, string category, string message)
    {
        lock (_sync)
            _entries.Add((level, category, message));
    }
}

internal static class SaveTestSupport
{
    /// <summary>A profile with every field and every collection of the current save filled with distinct values.</summary>
    public static SessionSnapshot FullSnapshot(int slotIndex = 1) => new(
        SlotIndex: slotIndex,
        ProfileName: "Tainã",
        ClassId: "stone_warden",
        DifficultyId: "hard",
        Level: 6,
        CurrentXp: 1234,
        UnspentAttributePts: 2,
        UnspentSkillPts: 1,
        CurrentHealth: 181.5f,
        CurrentSap: 74.25f,
        AmberBalance: 95,
        CurrentZoneId: "jaguar_village",
        LastCampfireId: "campfire_jaguar_village",
        WorldX: 231.5f,
        WorldY: 2.75f,
        WorldZ: 401.25f,
        TimeOfDayHours: 21.75f,
        PlayedSeconds: 5400,
        LastRespecPlayedSec: 3600,
        DeathCount: 3,
        GameVersion: "0.1.0",
        Attributes: new AttributeBlock(12, 4, 8, 5),
        Inventory:
        [
            new InventorySlotSnapshot(0, "dragonblood_extract", 3, 0),
            new InventorySlotSnapshot(7, "fiber_cloak", 1, 55),
        ],
        Equipment:
        [
            new EquipmentSlotSnapshot("outfit", "fiber_cloak", 40),
            new EquipmentSlotSnapshot("weapon", "itauba_club", 70),
        ],
        UnlockedZones: ["jaguar_village", "master_clearing"],
        DiscoveredCampfires: ["campfire_jaguar_village", "campfire_master_clearing"],
        UnlockedSkills:
        [
            new UnlockedSkillSnapshot("basalt_stomp", "skill_tree", "stone_lv1_root", 1),
            new UnlockedSkillSnapshot("gift_animals_pounce", "village_gift", null, null),
        ],
        Tools: ["smoke_gourd"],
        ShopPurchases: [new ShopPurchaseSnapshot("shop_jaguar_village", "fiber_cloak", 2)],
        Missions:
        [
            new MissionProgressSnapshot("m1_clearing", "completed"),
            new MissionProgressSnapshot("m2_riverbank", "active"),
        ],
        Objectives:
        [
            new ObjectiveProgressSnapshot("m1_obj4", 1, true),
            new ObjectiveProgressSnapshot("m2_obj2", 2, false),
        ],
        DiscoveredClues: ["clue_m2_camp", "dlg_m1_outro"],
        CollectedPickups: ["jaguar_village:412", "thorn_village:7"],
        AlignedSealStones: ["thorn_village:seal_stone_2"],
        PendingMissionRewards: ["m1_clearing"],
        SeasonNormalizedYear: 0.6875f,
        LastAshRitePlayedSec: 4800);

    /// <summary>Runs a SQL script into a new file (a save written by an older build).</summary>
    public static void CreateFileFromScript(string path, string script)
    {
        using var conn = Open(path);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = script;
        cmd.ExecuteNonQuery();
    }

    public static SqliteConnection Open(string path)
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());
        conn.Open();
        return conn;
    }

    public static int UserVersion(string path)
    {
        using var conn = Open(path);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The layout of every table and index (columns with type, NOT NULL, default and key; foreign keys; indexes and
    /// their columns) plus the normalized CREATE text SQLite stores for each (<see cref="NormalizeSql"/>), so CHECK
    /// constraints, which no PRAGMA reports, are compared too. Comparable between a new file and an upgraded one
    /// whatever the comments and spacing of the CREATE text.
    /// </summary>
    public static List<string> SchemaShape(SqliteConnection conn)
    {
        var shape = new List<string>();
        foreach (string table in Names(conn, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name"))
        {
            shape.Add($"table {table}");
            shape.Add($"  sql {NormalizeSql(StoredSql(conn, table))}");
            shape.AddRange(Rows(conn, $"PRAGMA table_xinfo(\"{table}\")").Select(r => $"  column {r}"));
            shape.AddRange(Rows(conn, $"PRAGMA foreign_key_list(\"{table}\")").Select(r => $"  fk {r}"));
            foreach (string index in Rows(conn, $"PRAGMA index_list(\"{table}\")").Order(StringComparer.Ordinal))
                shape.Add($"  index {index}");
        }
        foreach (string index in Names(conn, "SELECT name FROM sqlite_master WHERE type = 'index' AND name NOT LIKE 'sqlite_%' ORDER BY name"))
        {
            shape.Add($"index {index} on ({string.Join(", ", Rows(conn, $"PRAGMA index_info(\"{index}\")"))})");
            shape.Add($"  sql {NormalizeSql(StoredSql(conn, index))}");
        }
        return shape;
    }

    /// <summary>
    /// A CREATE statement reduced to what defines the object: comments removed, identifier quotes dropped, keywords and
    /// identifiers lower-cased (string literals keep their case), whitespace collapsed and removed around
    /// <c>( ) ,</c>. Two statements that differ only in layout normalize to the same text; a different CHECK does not.
    /// </summary>
    public static string NormalizeSql(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var sb = new StringBuilder(sql.Length);
        int i = 0;
        while (i < sql.Length)
        {
            char c = sql[i];
            if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                int eol = sql.IndexOf('\n', i);
                i = eol < 0 ? sql.Length : eol;
            }
            else if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                int close = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? sql.Length : close + 2;
                sb.Append(' ');
            }
            else if (c == '\'')
            {
                int end = i + 1;
                while (end < sql.Length && !(sql[end] == '\'' && (end + 1 >= sql.Length || sql[end + 1] != '\'')))
                    end += sql[end] == '\'' ? 2 : 1;
                end = Math.Min(end + 1, sql.Length);
                sb.Append(sql, i, end - i);
                i = end;
            }
            else if (c is '"' or '`')
            {
                i++; // identifier quotes carry no meaning here
            }
            else if (char.IsWhiteSpace(c))
            {
                sb.Append(' ');
                i++;
            }
            else
            {
                sb.Append(char.ToLowerInvariant(c));
                i++;
            }
        }

        // Collapse whitespace outside literals, then drop it next to punctuation.
        var collapsed = new StringBuilder(sb.Length);
        bool inLiteral = false;
        for (int k = 0; k < sb.Length; k++)
        {
            char c = sb[k];
            if (c == '\'')
                inLiteral = !inLiteral;
            if (!inLiteral && c == ' ')
            {
                char prev = collapsed.Length > 0 ? collapsed[^1] : '(';
                char next = k + 1 < sb.Length ? sb[k + 1] : ')';
                if (prev is ' ' or '(' or ',' || next is ' ' or '(' or ')' or ',')
                    continue;
            }
            collapsed.Append(c);
        }
        return collapsed.ToString().Trim();
    }

    /// <summary>Number of rows of every table of the file.</summary>
    public static Dictionary<string, long> RowCounts(SqliteConnection conn)
    {
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (string table in Names(conn, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'"))
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
            counts[table] = (long)cmd.ExecuteScalar()!;
        }
        return counts;
    }

    public static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(System.IO.Path.Combine(dir.FullName, "AmazoniaSombria.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing AmazoniaSombria.sln.");
    }

    private static string StoredSql(SqliteConnection conn, string name)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT sql FROM sqlite_master WHERE name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        return cmd.ExecuteScalar() as string ?? "";
    }

    private static List<string> Names(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var names = new List<string>();
        while (r.Read())
            names.Add(r.GetString(0));
        return names;
    }

    public static List<string> Rows(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var rows = new List<string>();
        while (r.Read())
        {
            var cells = new string[r.FieldCount];
            for (int i = 0; i < r.FieldCount; i++)
                cells[i] = r.IsDBNull(i) ? "NULL" : Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            rows.Add(string.Join("|", cells));
        }
        return rows;
    }
}
