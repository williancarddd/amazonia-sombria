namespace AmazoniaSombria.Client.Assets;

/// <summary>
/// Tracks IDisposable GPU/audio resources for a lifetime scope (Global or Scene) and disposes them together (I-10).
/// Resources loaded through <see cref="GetOrCreate{T}"/> are also cached by key, so a file used by several models or
/// layers of the same scope is decoded and uploaded once (R6-16).
/// </summary>
public sealed class AssetScope : IDisposable
{
    private readonly List<IDisposable> _owned = new();
    private readonly Dictionary<string, IDisposable> _cache = new(StringComparer.Ordinal);
    private bool _disposed;

    public string Name { get; }

    public AssetScope(string name)
    {
        Name = name;
    }

    public T Track<T>(T resource) where T : IDisposable
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _owned.Add(resource);
        return resource;
    }

    /// <summary>
    /// Returns the resource cached under <paramref name="key"/>, creating and tracking it on first use. Keys should name
    /// both the source (usually a file path) and how it was processed, since one file can be loaded two ways.
    /// </summary>
    public T GetOrCreate<T>(string key, Func<T> create) where T : class, IDisposable
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(create);

        if (_cache.TryGetValue(key, out var cached))
        {
            return cached as T
                ?? throw new InvalidOperationException($"Asset cache key '{key}' of scope '{Name}' holds a {cached.GetType().Name}, not a {typeof(T).Name}.");
        }

        var created = create();
        _owned.Add(created);
        _cache[key] = created;
        return created;
    }

    /// <summary>Disposes one tracked resource now instead of at scope end (e.g., an unequipped paper-doll layer, NFR-12).</summary>
    public void Release(IDisposable resource)
    {
        if (_disposed) return;
        if (!_owned.Remove(resource))
            return;

        foreach (var (key, cached) in _cache)
        {
            if (ReferenceEquals(cached, resource))
            {
                _cache.Remove(key);
                break;
            }
        }
        resource.Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        for (int i = _owned.Count - 1; i >= 0; i--)
            _owned[i].Dispose();
        _owned.Clear();
        _cache.Clear();
    }
}
