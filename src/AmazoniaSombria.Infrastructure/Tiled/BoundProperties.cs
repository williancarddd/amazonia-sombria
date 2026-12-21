using System.Globalization;

namespace AmazoniaSombria.Infrastructure.Tiled;

/// <summary>Resolved property values of one Tiled object, map or tile, with typed accessors.</summary>
public sealed class BoundProperties
{
    private readonly Dictionary<string, object> _values;

    public BoundProperties(string className, Dictionary<string, object> values)
    {
        ClassName = className;
        _values = values;
    }

    public string ClassName { get; }

    public string GetString(string name) =>
        _values.TryGetValue(name, out var v) ? Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" : "";

    public float GetFloat(string name) =>
        _values.TryGetValue(name, out var v) ? Convert.ToSingle(v, CultureInfo.InvariantCulture) : 0f;

    public int GetInt(string name) =>
        _values.TryGetValue(name, out var v) ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : 0;

    public bool GetBool(string name) => _values.TryGetValue(name, out var v) && v is true;

    public IReadOnlyList<string> GetList(string name) =>
        GetString(name).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
