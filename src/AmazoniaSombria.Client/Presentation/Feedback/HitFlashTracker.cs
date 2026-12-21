using AmazoniaSombria.Core.Actors;

namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>How long each actor's sprite still flashes white after a hit that hurt (§8.26).</summary>
public sealed class HitFlashTracker
{
    public const float FlashSeconds = 0.14f;

    private readonly Dictionary<ActorId, float> _remaining = new();
    private readonly List<ActorId> _keys = new(8);

    public int Count => _remaining.Count;

    public void Flash(ActorId actor) => _remaining[actor] = FlashSeconds;

    public float Remaining(ActorId actor) => _remaining.TryGetValue(actor, out float rem) ? rem : 0f;

    public void Update(float dt)
    {
        if (_remaining.Count == 0)
            return;

        // Walk a reused key list so the dictionary is never changed while it is enumerated (and nothing allocates).
        _keys.Clear();
        _keys.AddRange(_remaining.Keys);
        foreach (var actor in _keys)
        {
            float next = _remaining[actor] - dt;
            if (next <= 0f)
                _remaining.Remove(actor);
            else
                _remaining[actor] = next;
        }
    }

    public void Clear() => _remaining.Clear();
}
