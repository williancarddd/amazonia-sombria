using AmazoniaSombria.Core.Actors;

namespace AmazoniaSombria.Core.World;

/// <summary>What one arena holds right now.</summary>
public sealed class BossArena(BossArenaLayout layout)
{
    public BossArenaLayout Layout { get; } = layout;

    /// <summary>The free-roam boss standing here, if any (a mission's own boss is not one).</summary>
    public ActorId? Living { get; internal set; }

    /// <summary>The body lying while the respawn counts down.</summary>
    public ActorId? Corpse { get; internal set; }

    public float RespawnSeconds { get; internal set; }
}

/// <summary>
/// Every boss is always there to be fought (V102): each arena keeps its boss standing, and after a death waits the
/// respawn time, with the body left on the ground, before raising it again. While a mission's own boss of the same
/// kind is in play, the arena stays empty so there are never two.
/// </summary>
public sealed class BossArenaDirector
{
    private readonly BossArena[] _arenas;
    private readonly float _respawnSeconds;

    public BossArenaDirector(IReadOnlyList<BossArenaLayout> arenas, float respawnSeconds)
    {
        ArgumentNullException.ThrowIfNull(arenas);
        _arenas = arenas.Select(a => new BossArena(a)).ToArray();
        _respawnSeconds = respawnSeconds;
    }

    public IReadOnlyList<BossArena> Arenas => _arenas;

    public bool IsFreeBoss(ActorId id)
    {
        foreach (var arena in _arenas)
            if (arena.Living == id)
                return true;
        return false;
    }

    public bool IsCurrentCorpse(ActorId id)
    {
        foreach (var arena in _arenas)
            if (arena.Corpse == id)
                return true;
        return false;
    }

    /// <summary>
    /// A boss of this kind fell: its body stays and the respawn starts. Returns the older body it replaces, if any.
    /// </summary>
    public ActorId? NotifyKilled(ActorId id, string enemyId)
    {
        foreach (var arena in _arenas)
        {
            if (arena.Layout.EnemyId != enemyId)
                continue;
            var replaced = arena.Corpse;
            if (arena.Living == id)
                arena.Living = null;
            arena.Corpse = id;
            arena.RespawnSeconds = _respawnSeconds;
            return replaced == id ? null : replaced;
        }
        return null;
    }

    /// <param name="heldByMission">True while a mission's own boss of that enemy id is the objective.</param>
    /// <param name="exists">True while the actor is still in the world.</param>
    /// <param name="keepBody">True for a body that must stay although its boss returns (uncollected loot).</param>
    public void Update(float dt, Func<string, bool> heldByMission, Func<ActorId, bool> exists,
        Func<BossArenaLayout, ActorId?> spawn, Action<ActorId> remove, Func<ActorId, bool> keepBody)
    {
        foreach (var arena in _arenas)
        {
            if (arena.RespawnSeconds > 0f)
                arena.RespawnSeconds = MathF.Max(0f, arena.RespawnSeconds - dt);

            if (heldByMission(arena.Layout.EnemyId))
            {
                if (arena.Living is { } standing)
                {
                    arena.Living = null;
                    remove(standing);
                }
                continue;
            }

            if (arena.RespawnSeconds > 0f || (arena.Living is { } living && exists(living)))
                continue;

            if (arena.Corpse is { } body)
            {
                arena.Corpse = null;
                if (!keepBody(body))
                    remove(body);
            }
            arena.Living = spawn(arena.Layout);
        }
    }
}
