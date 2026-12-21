using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.Infrastructure.Sqlite;

/// <summary>
/// The single authoritative schema file, docs/database_schema.sql (D8/D16), split into Part 1 (content database, built by
/// tools/DataBuilder) and Part 2 (save database). The file is compiled into this assembly, so Part 2 is exactly what a
/// new save file is created with (V32); there is no hand-copied save DDL.
/// </summary>
public static partial class SchemaBootstrap
{
    /// <summary>
    /// <c>PRAGMA user_version</c> of a save file written by this build. Raising it requires a new step in
    /// <see cref="SaveSchemaMigrations"/> (one step per version, V33).
    /// </summary>
    public const int CurrentSaveSchemaVersion = 9;

    private const string EmbeddedSchemaResource = "AmazoniaSombria.Infrastructure.Sqlite.database_schema.sql";
    private const string Part2Marker = "-- PART 2: PLAYER SAVE DATABASE";
    private const string IndexesMarker = "-- INDEXES";

    private static readonly Lazy<string> EmbeddedSchema = new(LoadEmbeddedSchema);
    private static readonly Lazy<string> EmbeddedSaveSchema = new(() => SplitSchemaSql(EmbeddedSchema.Value).SaveSchemaSql);

    /// <summary>The compiled-in copy of docs/database_schema.sql.</summary>
    public static string FullSchemaSql => EmbeddedSchema.Value;

    /// <summary>Part 2 of the compiled-in schema: every save table and index, as a new save file gets them.</summary>
    public static string SaveSchemaSql => EmbeddedSaveSchema.Value;

    /// <summary>
    /// Splits the schema into the content and the save database scripts, statement by statement. Statements above the
    /// Part 2 marker go to the content script and those between it and the INDEXES marker to the save script. Each
    /// statement of the INDEXES section goes to the database that owns the table it targets (<c>ON table</c>); a
    /// statement whose table cannot be told fails loudly instead of being dropped (R3-14).
    /// </summary>
    public static (string ContentSchemaSql, string SaveSchemaSql) SplitSchemaSql(string fullSchemaSql)
    {
        ArgumentNullException.ThrowIfNull(fullSchemaSql);
        int part2Idx = fullSchemaSql.IndexOf(Part2Marker, StringComparison.Ordinal);
        if (part2Idx < 0)
            throw new InvalidDataException($"Schema marker '{Part2Marker}' not found in database_schema.sql.");

        int indexesIdx = fullSchemaSql.IndexOf(IndexesMarker, part2Idx, StringComparison.Ordinal);
        if (indexesIdx < 0)
            indexesIdx = fullSchemaSql.Length;

        var statements = SplitStatements(fullSchemaSql);
        var content = new List<string>();
        var save = new List<string>();
        var trailing = new List<(int Offset, string Text)>();
        foreach (var (offset, text) in statements)
        {
            if (offset < part2Idx)
                content.Add(text);
            else if (offset < indexesIdx)
                save.Add(text);
            else
                trailing.Add((offset, text));
        }

        var contentTables = CreatedTables(content);
        var saveTables = CreatedTables(save);
        foreach (var (_, text) in trailing)
        {
            string table = TargetTable(text)
                ?? throw new InvalidDataException(
                    $"database_schema.sql: cannot tell which database this statement belongs to (no 'ON <table>'): {Head(text)}");
            if (saveTables.Contains(table))
                save.Add(text);
            else if (contentTables.Contains(table))
                content.Add(text);
            else
                throw new InvalidDataException($"database_schema.sql: statement targets unknown table '{table}': {Head(text)}");
        }

        return (Join(content), Join(save));
    }

    /// <summary>
    /// Splits a SQL script at its top-level semicolons, ignoring those inside quotes and comments. Each statement keeps
    /// its original text (comments included) and the offset of its first character in <paramref name="script"/>;
    /// statements that hold nothing but comments and whitespace are dropped.
    /// </summary>
    internal static List<(int Offset, string Text)> SplitStatements(string script)
    {
        var result = new List<(int, string)>();
        int start = 0;
        int i = 0;
        while (i < script.Length)
        {
            char c = script[i];
            if (c == '-' && i + 1 < script.Length && script[i + 1] == '-')
            {
                int eol = script.IndexOf('\n', i);
                i = eol < 0 ? script.Length : eol + 1;
            }
            else if (c == '/' && i + 1 < script.Length && script[i + 1] == '*')
            {
                int close = script.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? script.Length : close + 2;
            }
            else if (c is '\'' or '"' or '`')
            {
                i = SkipQuoted(script, i, c);
            }
            else if (c == '[')
            {
                int close = script.IndexOf(']', i + 1);
                i = close < 0 ? script.Length : close + 1;
            }
            else if (c == ';' && !IsInsideTriggerBody(script, start, i))
            {
                AddStatement(result, script, start, i);
                start = ++i;
            }
            else
            {
                i++;
            }
        }

        AddStatement(result, script, start, script.Length);
        return result;
    }

    public static void ExecuteNonQuery(SqliteConnection connection, string sql)
    {
        ArgumentNullException.ThrowIfNull(connection);
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public static void ApplyStandardSavePragmas(SqliteConnection connection)
    {
        ExecuteNonQuery(connection, "PRAGMA foreign_keys = ON; PRAGMA journal_mode = DELETE; PRAGMA synchronous = FULL;");
    }

    private static void AddStatement(List<(int, string)> result, string script, int start, int end)
    {
        string text = script[start..end];
        int trivia = LeadingTriviaLength(text);
        if (text.AsSpan(trivia).IsWhiteSpace())
            return;
        // Offset of the statement's first keyword, so a comment banner (e.g. a part marker) before it does not decide its part.
        result.Add((start + trivia, text.Trim()));
    }

    /// <summary>
    /// A <c>CREATE TRIGGER</c> body holds its own semicolons; like <c>sqlite3_complete</c>, the statement only ends at a
    /// semicolon that follows the keyword <c>END</c>.
    /// </summary>
    private static bool IsInsideTriggerBody(string script, int start, int semicolonAt)
    {
        string text = script[start..semicolonAt];
        if (!TriggerPattern().IsMatch(text[LeadingTriviaLength(text)..]))
            return false;
        return !TriggerEndPattern().IsMatch(text);
    }

    private static int SkipQuoted(string script, int openAt, char quote)
    {
        int i = openAt + 1;
        while (i < script.Length)
        {
            if (script[i] == quote)
            {
                // A doubled quote is an escaped quote inside the literal.
                if (i + 1 < script.Length && script[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }
                return i + 1;
            }
            i++;
        }
        return script.Length;
    }

    /// <summary>The statement without its leading comments and whitespace (keeps everything from the first keyword on).</summary>
    private static string StripLeadingComments(string text) => text[LeadingTriviaLength(text)..].TrimEnd();

    /// <summary>Length of the whitespace and comments before the first keyword of <paramref name="text"/>.</summary>
    private static int LeadingTriviaLength(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
            }
            else if (text[i] == '-' && i + 1 < text.Length && text[i + 1] == '-')
            {
                int eol = text.IndexOf('\n', i);
                i = eol < 0 ? text.Length : eol + 1;
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? text.Length : close + 2;
            }
            else
            {
                break;
            }
        }
        return i;
    }

    private static HashSet<string> CreatedTables(IEnumerable<string> statements)
    {
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string statement in statements)
        {
            var match = CreateTablePattern().Match(StripLeadingComments(statement));
            if (match.Success)
                tables.Add(match.Groups["table"].Value);
        }
        return tables;
    }

    private static string? TargetTable(string statement)
    {
        var match = TargetTablePattern().Match(StripLeadingComments(statement));
        return match.Success ? match.Groups["table"].Value : null;
    }

    private static string Head(string statement)
    {
        string head = StripLeadingComments(statement);
        int eol = head.IndexOf('\n');
        return eol < 0 ? head : head[..eol];
    }

    private static string Join(List<string> statements)
    {
        var sb = new StringBuilder();
        foreach (string statement in statements)
            sb.Append(statement).Append(";\n");
        return sb.ToString();
    }

    private static string LoadEmbeddedSchema()
    {
        using var stream = typeof(SchemaBootstrap).Assembly.GetManifestResourceStream(EmbeddedSchemaResource)
            ?? throw new InvalidOperationException($"Embedded resource '{EmbeddedSchemaResource}' is missing from the build.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"^CREATE\s+(?:TEMP(?:ORARY)?\s+)?TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?[""`\[]?(?<table>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateTablePattern();

    [GeneratedRegex(@"\bON\s+[""`\[]?(?<table>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.IgnoreCase)]
    private static partial Regex TargetTablePattern();

    [GeneratedRegex(@"^CREATE\s+(?:TEMP(?:ORARY)?\s+)?TRIGGER\b", RegexOptions.IgnoreCase)]
    private static partial Regex TriggerPattern();

    [GeneratedRegex(@"\bEND\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TriggerEndPattern();
}
