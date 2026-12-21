using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.Infrastructure.Sqlite;

/// <summary>
/// Reads the rows of a query by column name (R3-15): inserting or reordering a column in a SELECT cannot shift a value
/// into the wrong field. Each name is resolved to its ordinal once per reader; an unknown name throws.
/// </summary>
internal sealed class SqliteRow
{
    private readonly SqliteDataReader _reader;
    private readonly Dictionary<string, int> _ordinals = new(StringComparer.Ordinal);

    public SqliteRow(SqliteDataReader reader)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    }

    public bool Read() => _reader.Read();

    public string Text(string column) => _reader.GetString(Ordinal(column));

    public string? TextOrNull(string column)
    {
        int i = Ordinal(column);
        return _reader.IsDBNull(i) ? null : _reader.GetString(i);
    }

    public int Int(string column) => _reader.GetInt32(Ordinal(column));

    public int? IntOrNull(string column)
    {
        int i = Ordinal(column);
        return _reader.IsDBNull(i) ? null : _reader.GetInt32(i);
    }

    public float Real(string column) => (float)_reader.GetDouble(Ordinal(column));

    public float? RealOrNull(string column)
    {
        int i = Ordinal(column);
        return _reader.IsDBNull(i) ? null : (float)_reader.GetDouble(i);
    }

    /// <summary>An INTEGER 0/1 column.</summary>
    public bool Flag(string column) => _reader.GetInt32(Ordinal(column)) != 0;

    private int Ordinal(string column)
    {
        if (!_ordinals.TryGetValue(column, out int ordinal))
        {
            ordinal = _reader.GetOrdinal(column);
            _ordinals.Add(column, ordinal);
        }
        return ordinal;
    }
}
