namespace AmazoniaSombria.Core.World;

/// <summary>
/// Health and life stage of every piece of standing flora in the world. Damage walks a plant down from
/// <see cref="FloraStage.Intact"/> to a felled stump; time walks it back up through sprout and sapling.
/// A wound that nobody finishes closes over on its own.
/// </summary>
/// <remarks>
/// <para>Holds no geometry and no rendering: it answers which stage each plant is in, and the client
/// mirrors that onto the instance's scale and its spatial blocker. Stage changes are queued and drained
/// by the caller, so the client only touches the handful of instances that actually moved.</para>
///
/// <para>Timers advance only for plants not in <see cref="FloraStage.Intact"/>, so an untouched forest
/// costs one integer compare per plant per update and nothing else.</para>
/// </remarks>
public sealed class FloraRegistry
{
    private struct Node
    {
        public float Health;
        public float MaxHealth;
        public FloraStage Stage;
        public float StageSeconds;
        public bool Destructible;
    }

    private readonly List<Node> _nodes = new(256);
    private readonly List<FloraId> _changed = new(32);
    private readonly FloraProfile _profile;

    public FloraRegistry(FloraProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
    }

    /// <summary>The timings and per-species health this registry was built with.</summary>
    public FloraProfile Profile => _profile;

    /// <summary>Plants registered.</summary>
    public int Count => _nodes.Count;

    /// <summary>Plants not currently <see cref="FloraStage.Intact"/>: the ones whose timers run.</summary>
    public int DamagedCount { get; private set; }

    /// <summary>
    /// Registers one plant. A plant with <paramref name="destructible"/> false never changes stage,
    /// which is how a landmark such as the Samaúma of the Master's Clearing stays untouchable.
    /// </summary>
    public FloraId Register(float maxHealth, bool destructible)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxHealth, 0f);

        _nodes.Add(new Node
        {
            Health = maxHealth,
            MaxHealth = maxHealth,
            Stage = FloraStage.Intact,
            StageSeconds = 0f,
            Destructible = destructible,
        });

        return new FloraId(_nodes.Count - 1);
    }

    public FloraStage StageOf(FloraId id)
    {
        ValidateId(id);
        return _nodes[id.Value].Stage;
    }

    public float HealthFractionOf(FloraId id)
    {
        ValidateId(id);
        var node = _nodes[id.Value];
        return node.MaxHealth > 0f ? node.Health / node.MaxHealth : 0f;
    }

    /// <summary>
    /// Damages one plant. Taking it below the scar threshold wounds it; taking it to zero fells it.
    /// Damage to an already felled plant is ignored, so hacking at a stump does not reset its regrowth.
    /// </summary>
    public FloraDamageResult ApplyDamage(FloraId id, float amount)
    {
        ValidateId(id);
        var node = _nodes[id.Value];

        if (!node.Destructible || amount <= 0f || node.Stage is FloraStage.Broken or FloraStage.Sprout)
            return new FloraDamageResult(false, false, node.Stage, node.MaxHealth > 0f ? node.Health / node.MaxHealth : 0f);

        var before = node.Stage;
        node.Health = MathF.Max(0f, node.Health - amount);
        float fraction = node.Health / node.MaxHealth;

        // Only a whole plant scars: a damaged sapling stays a sapling (its scale and blocker keep their size)
        // until it is felled, so regrowth is never skipped by a stray hit.
        if (node.Health <= 0f)
            node.Stage = FloraStage.Broken;
        else if (before == FloraStage.Intact && fraction <= _profile.ScarredAtHealthFraction)
            node.Stage = FloraStage.Scarred;

        bool changed = node.Stage != before;
        if (changed)
        {
            node.StageSeconds = 0f;
            if (before == FloraStage.Intact)
                DamagedCount++;
        }

        _nodes[id.Value] = node;
        if (changed)
            _changed.Add(id);

        return new FloraDamageResult(true, changed, node.Stage, fraction);
    }

    /// <summary>
    /// Advances the regrowth timers. Call once per frame; plants that are whole cost nothing.
    /// Stage changes land in <see cref="DrainChanged"/>.
    /// </summary>
    public void Update(float deltaSeconds)
    {
        if (deltaSeconds <= 0f || DamagedCount == 0)
            return;

        for (int i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            if (node.Stage == FloraStage.Intact)
                continue;

            node.StageSeconds += deltaSeconds;
            float dwell = _profile.DwellSeconds(node.Stage);
            if (dwell <= 0f || node.StageSeconds < dwell)
            {
                _nodes[i] = node;
                continue;
            }

            node.Stage = NextStage(node.Stage);
            node.StageSeconds = 0f;

            // Health comes back with the stage, so a regrown plant can be felled again.
            node.Health = node.Stage switch
            {
                FloraStage.Intact => node.MaxHealth,
                FloraStage.Sapling => node.MaxHealth * _profile.SaplingHealthFraction,
                FloraStage.Sprout => node.MaxHealth * _profile.SproutHealthFraction,
                _ => node.Health,
            };

            if (node.Stage == FloraStage.Intact)
                DamagedCount--;

            _nodes[i] = node;
            _changed.Add(new FloraId(i));
        }
    }

    /// <summary>
    /// Returns the plants whose stage changed since the last call and clears the queue. The client uses
    /// this to update only the instances that moved instead of walking the whole forest.
    /// </summary>
    public IReadOnlyList<FloraId> DrainChanged() => _changed;

    /// <summary>Clears the change queue after the caller has applied it.</summary>
    public void ClearChanged() => _changed.Clear();

    /// <summary>Puts every plant back to whole, for a loaded save or a region reset.</summary>
    public void RestoreAll()
    {
        for (int i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            if (node.Stage == FloraStage.Intact)
                continue;

            node.Stage = FloraStage.Intact;
            node.Health = node.MaxHealth;
            node.StageSeconds = 0f;
            _nodes[i] = node;
            _changed.Add(new FloraId(i));
        }

        DamagedCount = 0;
    }

    private static FloraStage NextStage(FloraStage stage) => stage switch
    {
        // A wound nobody finished closes over.
        FloraStage.Scarred => FloraStage.Intact,
        FloraStage.Broken => FloraStage.Sprout,
        FloraStage.Sprout => FloraStage.Sapling,
        FloraStage.Sapling => FloraStage.Intact,
        _ => FloraStage.Intact,
    };

    private void ValidateId(FloraId id)
    {
        if ((uint)id.Value >= (uint)_nodes.Count)
            throw new ArgumentOutOfRangeException(nameof(id), id.Value, $"No flora with id {id.Value}.");
    }
}
