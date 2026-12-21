using AmazoniaSombria.Core.Actors;

namespace AmazoniaSombria.Client.Presentation.Feedback;

public enum RegenResource
{
    Health,
    Sap,
}

/// <summary>
/// Notices every recovery of Vitalidade or Seiva on any actor (extracts, campfire, passive Sap, anything added later)
/// by watching the pools between frames, and reports it in readable chunks. Pure CPU, no game rules: a recovery is
/// simply a pool going up. A change of maximum (equipment, level, path) is a new baseline, not a recovery.
/// </summary>
public sealed class RegenTracker
{
    /// <summary>Gains are added up for this long before one number is shown.</summary>
    public const float ReportIntervalSeconds = 0.5f;

    /// <summary>
    /// The longer sum for passive Seiva alone, which runs after every skill and would otherwise never stop popping.
    /// Anything else arriving in the same sum (extract, campfire) is shown at the normal pace.
    /// </summary>
    public const float PassiveReportIntervalSeconds = 1.5f;

    private const float Epsilon = 0.001f;

    private struct Pool
    {
        public float Current;
        public float Max;
        public float Pending;
        public float Elapsed;
        public float SinceGain;
        public bool Seen;
        public double PassiveTotal;
        public bool Boosted;
    }

    private sealed class State
    {
        public Pool Health;
        public Pool Sap;
    }

    private readonly Dictionary<ActorId, State> _states = [];

    /// <summary>Forgets every baseline, so a respawn or teleport refill is not shown as a recovery.</summary>
    public void Clear() => _states.Clear();

    public void Update(float dt, IReadOnlyList<Actor> actors, Action<Actor, RegenResource, int> report)
    {
        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (actor.Health is { IsAlive: false })
            {
                _states.Remove(actor.Id);
                continue;
            }
            if (actor.Health is null && actor.Sap is null)
                continue;

            if (!_states.TryGetValue(actor.Id, out var state))
                _states[actor.Id] = state = new State();

            if (actor.Health is { } health)
                Track(ref state.Health, health.Current, health.Max, 0d, dt, actor, RegenResource.Health, report);
            if (actor.Sap is { } sap)
                Track(ref state.Sap, sap.Current, sap.Max, sap.PassiveRegenTotal, dt, actor, RegenResource.Sap, report);
        }
    }

    private static void Track(ref Pool pool, float current, float max, double passiveTotal, float dt, Actor actor,
        RegenResource resource, Action<Actor, RegenResource, int> report)
    {
        float gain = pool.Seen && max == pool.Max ? current - pool.Current : 0f;
        float passive = (float)(passiveTotal - pool.PassiveTotal);
        pool.PassiveTotal = passiveTotal;
        pool.Current = current;
        pool.Max = max;
        pool.Seen = true;

        pool.SinceGain += dt;
        if (gain > 0f)
        {
            pool.Pending += gain;
            pool.SinceGain = 0f;
            pool.Boosted |= gain - passive > Epsilon;
        }
        if (pool.Pending <= 0f)
            return;

        float interval = pool.Boosted ? ReportIntervalSeconds : PassiveReportIntervalSeconds;
        pool.Elapsed += dt;
        if (pool.Elapsed < interval)
            return;

        int whole = (int)(pool.Pending + Epsilon);
        if (whole >= 1)
        {
            report(actor, resource, whole);
            pool.Pending = MathF.Max(0f, pool.Pending - whole);
            pool.Elapsed = 0f;
            pool.Boosted = false;
        }
        else if (pool.SinceGain >= interval)
        {
            // The recovery stopped short of a whole point: show what rounds up, drop the rest.
            if (pool.Pending >= 0.5f)
                report(actor, resource, 1);
            pool.Pending = 0f;
            pool.Elapsed = 0f;
            pool.Boosted = false;
        }
    }
}
