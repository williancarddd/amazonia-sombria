using AmazoniaSombria.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AmazoniaSombria.Infrastructure.Tests;

/// <summary>docs/database_schema.sql as the single schema (D8, V32) and its statement-by-statement split (R3-14).</summary>
public sealed class SchemaBootstrapTests
{
    [Fact]
    public void Compiled_in_schema_is_the_docs_file()
    {
        string onDisk = File.ReadAllText(Path.Combine(SaveTestSupport.FindRepoRoot(), "docs", "database_schema.sql"));
        Assert.Equal(onDisk.ReplaceLineEndings("\n"), SchemaBootstrap.FullSchemaSql.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Split_puts_every_table_and_index_in_its_own_database()
    {
        var (contentSql, saveSql) = SchemaBootstrap.SplitSchemaSql(SchemaBootstrap.FullSchemaSql);
        using var content = Execute(contentSql);
        using var save = Execute(saveSql);

        var contentTables = Names(content, "table");
        var saveTables = Names(save, "table");
        Assert.Equal(19, contentTables.Count);
        Assert.Equal(15, saveTables.Count);
        Assert.Contains("save_profiles", saveTables);
        Assert.All(saveTables, t => Assert.True(t == "save_profiles" || t.StartsWith("player_", StringComparison.Ordinal), t));
        Assert.DoesNotContain(contentTables, t => t == "save_profiles" || t.StartsWith("player_", StringComparison.Ordinal));
        Assert.Equal(["idx_player_inventory_item", "idx_save_missions_status"], Names(save, "index"));
        Assert.Equal(7, Names(content, "index").Count);
        Assert.Equal(SchemaBootstrap.SaveSchemaSql, saveSql);
    }

    [Fact]
    public void Split_keeps_multi_line_indexes_triggers_and_semicolons_inside_literals_and_comments()
    {
        const string schema = """
            PRAGMA foreign_keys = ON;
            -- PART 1: content; a comment with a ; semicolon
            CREATE TABLE items (
                id   TEXT PRIMARY KEY,
                note TEXT NOT NULL DEFAULT 'a;b' /* block ; comment */
            );
            -- PART 2: PLAYER SAVE DATABASE (test)
            CREATE TABLE save_profiles (slot_index INTEGER PRIMARY KEY, profile_name TEXT NOT NULL);
            CREATE TABLE player_notes (
                slot_index INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
                text       TEXT NOT NULL,
                hidden     INTEGER NOT NULL DEFAULT 0
            );
            -- INDEXES
            CREATE INDEX idx_items_note ON items(note);
            CREATE INDEX idx_player_notes_visible
                ON player_notes(slot_index)
                WHERE hidden = 0;
            CREATE TRIGGER trg_profiles_name AFTER UPDATE OF profile_name ON save_profiles
            BEGIN
                UPDATE player_notes SET text = 'renamed;' WHERE slot_index = NEW.slot_index;
                DELETE FROM player_notes WHERE hidden = 1;
            END;
            """;

        var (contentSql, saveSql) = SchemaBootstrap.SplitSchemaSql(schema);
        using var content = Execute(contentSql);
        using var save = Execute(saveSql);

        Assert.Equal(["items"], Names(content, "table"));
        Assert.Equal(["idx_items_note"], Names(content, "index"));
        Assert.Equal(["player_notes", "save_profiles"], Names(save, "table"));
        Assert.Equal(["idx_player_notes_visible"], Names(save, "index"));
        Assert.Equal(["trg_profiles_name"], Names(save, "trigger"));
        Assert.Contains("WHERE hidden = 0", SqlOf(save, "idx_player_notes_visible"), StringComparison.Ordinal);
        Assert.Contains("'a;b'", SqlOf(content, "items"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CREATE VIEW v_profiles AS SELECT slot_index FROM save_profiles;")]
    [InlineData("CREATE INDEX idx_missing ON nowhere(id);")]
    public void Split_fails_loudly_on_a_statement_it_cannot_place(string statement)
    {
        string schema = $"""
            CREATE TABLE items (id TEXT PRIMARY KEY);
            -- PART 2: PLAYER SAVE DATABASE
            CREATE TABLE save_profiles (slot_index INTEGER PRIMARY KEY);
            -- INDEXES
            {statement}
            """;
        Assert.Throws<InvalidDataException>(() => SchemaBootstrap.SplitSchemaSql(schema));
    }

    private static SqliteConnection Execute(string sql)
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        conn.Open();
        SchemaBootstrap.ExecuteNonQuery(conn, sql);
        return conn;
    }

    private static List<string> Names(SqliteConnection conn, string type)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = $type AND name NOT LIKE 'sqlite_%' ORDER BY name";
        cmd.Parameters.AddWithValue("$type", type);
        using var r = cmd.ExecuteReader();
        var names = new List<string>();
        while (r.Read())
            names.Add(r.GetString(0));
        return names;
    }

    private static string SqlOf(SqliteConnection conn, string name)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT sql FROM sqlite_master WHERE name = $name";
        cmd.Parameters.AddWithValue("$name", name);
        return (string)cmd.ExecuteScalar()!;
    }
}
