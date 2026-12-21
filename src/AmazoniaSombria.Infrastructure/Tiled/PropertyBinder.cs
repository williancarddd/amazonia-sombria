using System.Text.Json;
using DotTiled;

namespace AmazoniaSombria.Infrastructure.Tiled;

/// <summary>
/// Custom types of the Tiled project (content-src/tiled/amazonia.tiled-project, §8.20.6): hands DotTiled the type
/// definitions and merges each class's default member values under the values an object or map overrides.
/// Tiled only stores overridden values in the maps, so the defaults must come from the project.
/// </summary>
public sealed class PropertyBinder
{
    private readonly Dictionary<string, Dictionary<string, object>> _defaults = new(StringComparer.Ordinal);

    public PropertyBinder(string projectFile)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(projectFile));
        var definitions = new List<ICustomTypeDefinition>();
        foreach (var t in doc.RootElement.GetProperty("propertyTypes").EnumerateArray())
        {
            string name = t.GetProperty("name").GetString()!;
            uint id = t.GetProperty("id").GetUInt32();
            if (t.GetProperty("type").GetString() == "enum")
            {
                definitions.Add(new CustomEnumDefinition
                {
                    ID = id,
                    Name = name,
                    StorageType = CustomEnumStorageType.String,
                    Values = t.GetProperty("values").EnumerateArray().Select(v => v.GetString()!).ToList(),
                    ValueAsFlags = t.GetProperty("valuesAsFlags").GetBoolean(),
                });
                continue;
            }

            var members = new List<IProperty>();
            var defaults = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var m in t.GetProperty("members").EnumerateArray())
            {
                string member = m.GetProperty("name").GetString()!;
                var value = m.GetProperty("value");
                if (m.TryGetProperty("propertyType", out var enumType))
                {
                    string text = value.GetString() ?? "";
                    members.Add(new EnumProperty
                    {
                        Name = member,
                        PropertyType = enumType.GetString()!,
                        Value = new HashSet<string>(text.Split(',', StringSplitOptions.RemoveEmptyEntries)),
                    });
                    defaults[member] = text;
                    continue;
                }
                switch (m.GetProperty("type").GetString())
                {
                    case "int":
                        members.Add(new IntProperty { Name = member, Value = value.GetInt32() });
                        defaults[member] = value.GetInt32();
                        break;
                    case "float":
                        members.Add(new FloatProperty { Name = member, Value = value.GetSingle() });
                        defaults[member] = value.GetSingle();
                        break;
                    case "bool":
                        members.Add(new BoolProperty { Name = member, Value = value.GetBoolean() });
                        defaults[member] = value.GetBoolean();
                        break;
                    default:
                        members.Add(new StringProperty { Name = member, Value = value.GetString() ?? "" });
                        defaults[member] = value.GetString() ?? "";
                        break;
                }
            }
            definitions.Add(new CustomClassDefinition { ID = id, Name = name, Members = members });
            _defaults[name] = defaults;
        }
        Definitions = definitions;
    }

    public IReadOnlyList<ICustomTypeDefinition> Definitions { get; }

    /// <summary>Class defaults overlaid with the given properties (object, map or tile).</summary>
    public BoundProperties Bind(string className, IEnumerable<IProperty> properties)
    {
        var values = _defaults.TryGetValue(className, out var defaults)
            ? new Dictionary<string, object>(defaults, StringComparer.Ordinal)
            : new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var p in properties)
        {
            object? value = p switch
            {
                StringProperty s => s.Value,
                EnumProperty e => string.Join(',', e.Value),
                IntProperty i => i.Value,
                FloatProperty f => f.Value,
                BoolProperty b => b.Value,
                _ => null,
            };
            if (value is not null)
                values[p.Name] = value;
        }
        return new BoundProperties(className, values);
    }
}
