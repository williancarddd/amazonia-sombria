using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

/// <summary>Tracks the actors inside the simulation radius, with a wider threshold for leaving it.</summary>
public sealed class ActivitySet(float radiusMeters, float hysteresisMeters)
{
    private readonly HashSet<ActorId> _active = new();

    public bool IsActive(ActorId id) => _active.Contains(id);

    public bool Update(Actor actor, Vector3 center, bool alwaysActive = false)
    {
        float radius = IsActive(actor.Id) ? radiusMeters + hysteresisMeters : radiusMeters;
        float dx = actor.Position.X - center.X;
        float dz = actor.Position.Z - center.Z;
        actor.IsActive = alwaysActive || dx * dx + dz * dz <= radius * radius;
        if (actor.IsActive)
        {
            _active.Add(actor.Id);
            return true;
        }

        Forget(actor.Id);
        return false;
    }

    public void MarkInactive(Actor actor)
    {
        actor.IsActive = false;
        Forget(actor.Id);
    }

    public void Forget(ActorId id) => _active.Remove(id);

    public void Clear() => _active.Clear();
}
