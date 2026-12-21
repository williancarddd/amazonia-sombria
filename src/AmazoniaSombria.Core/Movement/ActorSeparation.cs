using AmazoniaSombria.Core.Actors;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Movement;

/// <summary>
/// Keeps actor bodies from overlapping on the ground plane (§4.4: actor collision resolution belongs to
/// Core/Movement). Movable actors are pushed apart symmetrically; an optional fixed body (the player, whose position
/// only its KinematicController writes) never moves — overlapping actors are pushed out of it instead.
/// Only X and Z change; the caller re-snaps heights to the terrain.
/// </summary>
public sealed class ActorSeparation
{
    private const float MinDistance = 1e-4f;

    private readonly List<Bounds> _bounds = new();

    private readonly record struct Bounds(int Index, float MinX, float MaxX, float MinZ, float MaxZ);

    public static void Resolve(IReadOnlyList<Actor> movers, Actor? fixedBody = null, float padding = 0.1f, int iterations = 3) =>
        new ActorSeparation().Separate(movers, fixedBody, padding, iterations);

    /// <summary>Separates nearby discs by sweeping their bounds along X, rebuilding after each relaxation pass.</summary>
    public void Separate(IReadOnlyList<Actor> movers, Actor? fixedBody = null, float padding = 0.1f,
        int iterations = 3, Func<Actor, Vector3, Vector3>? resolveMove = null)
    {
        for (int pass = 0; pass < iterations; pass++)
        {
            _bounds.Clear();
            for (int i = 0; i < movers.Count; i++)
            {
                var actor = movers[i];
                float extent = actor.RadiusMeters + padding * 0.5f;
                var p = actor.Position;
                _bounds.Add(new Bounds(i, p.X - extent, p.X + extent, p.Z - extent, p.Z + extent));
            }
            _bounds.Sort(static (a, b) => a.MinX != b.MinX ? a.MinX.CompareTo(b.MinX) : a.Index.CompareTo(b.Index));

            for (int i = 0; i < _bounds.Count; i++)
            {
                var left = _bounds[i];
                var a = movers[left.Index];
                for (int j = i + 1; j < _bounds.Count; j++)
                {
                    var right = _bounds[j];
                    if (right.MinX > left.MaxX)
                        break;
                    if (right.MinZ > left.MaxZ || right.MaxZ < left.MinZ)
                        continue;

                    var b = movers[right.Index];
                    if (TryGetOverlap(a.Position, b.Position, a.RadiusMeters + b.RadiusMeters + padding,
                            left.Index, right.Index, out var normal, out float overlap))
                    {
                        var push = new Vector3(normal.X, 0f, normal.Y) * (overlap * 0.5f);
                        Vector3 nextA = a.Position - push;
                        Vector3 nextB = b.Position + push;
                        a.Position = resolveMove?.Invoke(a, nextA) ?? nextA;
                        b.Position = resolveMove?.Invoke(b, nextB) ?? nextB;
                    }
                }
            }

            if (fixedBody is null)
                continue;

            for (int i = 0; i < movers.Count; i++)
            {
                var actor = movers[i];
                if (TryGetOverlap(fixedBody.Position, actor.Position, fixedBody.RadiusMeters + actor.RadiusMeters + padding,
                        -1, i, out var normal, out float overlap))
                {
                    var next = actor.Position + new Vector3(normal.X, 0f, normal.Y) * overlap;
                    actor.Position = resolveMove?.Invoke(actor, next) ?? next;
                }
            }
        }
    }

    /// <summary>Overlap of two discs; <paramref name="normal"/> points from the first centre to the second.</summary>
    private static bool TryGetOverlap(Vector3 from, Vector3 to, float minDistance, int i, int j, out Vector2 normal, out float overlap)
    {
        var delta = new Vector2(to.X - from.X, to.Z - from.Z);
        float distSq = delta.LengthSquared();
        if (distSq >= minDistance * minDistance)
        {
            normal = Vector2.Zero;
            overlap = 0f;
            return false;
        }

        float dist = MathF.Sqrt(distSq);
        // Coincident centres: pick a deterministic direction from the pair indices so results are reproducible.
        normal = dist > MinDistance ? delta / dist : AngleToVector((i * 7 + j * 13) * 2.39996f);
        overlap = minDistance - dist;
        return true;
    }

    private static Vector2 AngleToVector(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));
}
