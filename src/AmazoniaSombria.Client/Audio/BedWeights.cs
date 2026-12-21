namespace AmazoniaSombria.Client.Audio;

/// <summary>
/// How much of each non-directional bed the place calls for (§8.20.11): the atmosphere areas around the player
/// blend their presets' day and night beds, and <see cref="LoopMixer"/> crossfades by these weights. Filled in place
/// every frame by the atmosphere, so reading it allocates nothing.
/// </summary>
public sealed class BedWeights
{
    private readonly Dictionary<string, float> _day = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _night = new(StringComparer.Ordinal);

    /// <summary>The classic forest bed (forest by day, crickets by night), used when no atmosphere drives the mix.</summary>
    public static BedWeights Classic { get; } = CreateClassic();

    public float Day(string cueId) => _day.TryGetValue(cueId, out float w) ? w : 0f;

    public float Night(string cueId) => _night.TryGetValue(cueId, out float w) ? w : 0f;

    public void Clear()
    {
        foreach (var key in _day.Keys)
            _day[key] = 0f;
        foreach (var key in _night.Keys)
            _night[key] = 0f;
    }

    public void AddDay(string? cueId, float weight)
    {
        if (!string.IsNullOrEmpty(cueId))
            _day[cueId] = (_day.TryGetValue(cueId, out float w) ? w : 0f) + weight;
    }

    public void AddNight(string? cueId, float weight)
    {
        if (!string.IsNullOrEmpty(cueId))
            _night[cueId] = (_night.TryGetValue(cueId, out float w) ? w : 0f) + weight;
    }

    private static BedWeights CreateClassic()
    {
        var weights = new BedWeights();
        weights.AddDay(Cues.AmbForestDay, 1f);
        weights.AddNight(Cues.AmbCrickets, 1f);
        return weights;
    }
}
