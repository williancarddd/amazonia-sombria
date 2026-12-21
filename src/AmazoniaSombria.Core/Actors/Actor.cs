using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Actors;

public readonly record struct ActorId(int Index, int Generation)
{
    public static ActorId Invalid => new(-1, 0);
    public bool IsValid => Index >= 0 && Generation > 0;
}

public enum Faction
{
    Player,
    Hostile,
    Neutral,
}

public enum StatusEffectKind
{
    HealHealthOverTime,
    HealSapOverTime,
    Slow,
    Stun,
    Invisible,
    Shield,
    Marked,
    Shocked,

    /// <summary>The afflicted actor deals less damage (Dardo de Timbó, V06); magnitude is unused.</summary>
    Weakened,

    /// <summary>Hits do not push the actor (NPC ability <c>knockback_immunity</c>, V51); magnitude is unused.</summary>
    KnockbackImmune,

    /// <summary>
    /// The actor's next strike is an ambush: its damage is multiplied by the magnitude, and that strike spends the status
    /// (NPC ability <c>voice_lure</c>, V70). The duration is the ambush window.
    /// </summary>
    Ambush,

    /// <summary>Periodic Vitalidade loss while walking through a poisonous ground patch.</summary>
    Poisoned,
}

public readonly record struct PeriodicStatusDamage(ActorId Source, float Amount);

public sealed class ActiveStatusEffect
{
    public StatusEffectKind Kind { get; }
    public float RemainingSeconds { get; private set; }
    public float TotalDurationSeconds { get; }
    public float Magnitude { get; internal set; }
    public string? SourceId { get; }
    public ActorId? DamageSourceActorId { get; }
    public float PeriodicTickIntervalSeconds { get; }
    private float _periodicTickElapsedSeconds;

    public ActiveStatusEffect(
        StatusEffectKind kind,
        float durationSeconds,
        float magnitude,
        string? sourceId = null,
        float periodicTickIntervalSeconds = 0f,
        ActorId? damageSourceActorId = null)
    {
        Kind = kind;
        TotalDurationSeconds = MathF.Max(0.01f, durationSeconds);
        RemainingSeconds = TotalDurationSeconds;
        Magnitude = magnitude;
        SourceId = sourceId;
        PeriodicTickIntervalSeconds = MathF.Max(0f, periodicTickIntervalSeconds);
        DamageSourceActorId = damageSourceActorId;
    }

    internal int AdvancePeriodicTicks(float dt)
    {
        if (PeriodicTickIntervalSeconds <= 0f || dt <= 0f)
            return 0;
        _periodicTickElapsedSeconds += MathF.Min(dt, MathF.Max(0f, RemainingSeconds));
        int ticks = 0;
        while (_periodicTickElapsedSeconds + 1e-6f >= PeriodicTickIntervalSeconds)
        {
            _periodicTickElapsedSeconds -= PeriodicTickIntervalSeconds;
            ticks++;
        }
        return ticks;
    }

    public bool Tick(float dt)
    {
        RemainingSeconds -= dt;
        return RemainingSeconds <= 0f;
    }
}

public sealed class HealthComponent
{
    public float Current { get; private set; }
    public float Max { get; private set; }
    public double InvulnerableUntilSeconds { get; private set; }
    public bool IsAlive => Current > 0f;

    public HealthComponent(float maxHealth)
    {
        Max = MathF.Max(1f, maxHealth);
        Current = Max;
    }

    public bool IsInvulnerable(double simulatedSeconds) => simulatedSeconds < InvulnerableUntilSeconds;

    public void GrantInvulnerabilityUntil(double untilSeconds)
    {
        if (untilSeconds > InvulnerableUntilSeconds)
            InvulnerableUntilSeconds = untilSeconds;
    }

    public void ResizeMax(float newMax, bool healDelta = false)
    {
        newMax = MathF.Max(1f, newMax);
        float delta = newMax - Max;
        Max = newMax;
        if (healDelta && delta > 0f)
            Current = MathF.Min(Max, Current + delta);
        else
            Current = MathF.Min(Current, Max);
    }

    public void Restore(float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        Current = MathF.Min(Max, Current + amount);
    }

    public void ResetFull() => Current = Max;

    public void RestoreCurrent(float current) => Current = Math.Clamp(current, 1f, Max);

    /// <summary>
    /// Health that damage cannot take this actor below (V62; 0 = none). A boss's phase machine keeps it at the entry
    /// health of its next health phase (<see cref="AmazoniaSombria.Core.AI.BossPhaseMachine.GateHealth"/>), so the
    /// overflow of a big hit is lost and every form appears; the last phase has no floor, so only it can fall.
    /// Healing and restores ignore it.
    /// </summary>
    public float DamageFloor { get; private set; }

    internal void SetDamageFloor(float health) => DamageFloor = Math.Clamp(health, 0f, Max);

    /// <summary>
    /// Takes <paramref name="amount"/> of health and returns how much of it counted (single place the
    /// <see cref="DamageFloor"/> is honoured, through <c>CombatResolver</c>): all of it, a killing blow included, or,
    /// against a floor, only what reaches the floor (nothing when health already sits at or below it).
    /// </summary>
    internal float ApplyDamageInternal(float amount)
    {
        if (amount <= 0f)
            return 0f;
        if (DamageFloor > 0f && Current - amount < DamageFloor)
        {
            float dealt = MathF.Max(0f, Current - DamageFloor);
            Current = MathF.Min(Current, DamageFloor);
            return dealt;
        }
        Current = MathF.Max(0f, Current - amount);
        return amount;
    }
}

public sealed class SapPoolComponent
{
    public float Current { get; private set; }
    public float Max { get; private set; }
    public float RegenDelayRemaining { get; private set; }

    /// <summary>All Seiva ever gained from passive regeneration, so feedback can tell it apart from other recoveries.</summary>
    public double PassiveRegenTotal { get; private set; }

    public SapPoolComponent(float maxSap)
    {
        Max = MathF.Max(0f, maxSap);
        Current = Max;
    }

    public void ResizeMax(float newMax)
    {
        Max = MathF.Max(0f, newMax);
        Current = MathF.Min(Current, Max);
    }

    public bool CanSpend(float cost) => Current >= cost;

    public bool TrySpend(float cost, float regenDelaySeconds)
    {
        if (cost < 0f || Current < cost)
            return false;

        Current -= cost;
        if (cost > 0f)
            RegenDelayRemaining = MathF.Max(RegenDelayRemaining, regenDelaySeconds);
        return true;
    }

    public void Restore(float amount)
    {
        if (amount <= 0f) return;
        Current = MathF.Min(Max, Current + amount);
    }

    public void RestoreCurrent(float current) => Current = Math.Clamp(current, 0f, Max);

    public void TickRegen(float dt, float regenPerSecond)
    {
        if (RegenDelayRemaining > 0f)
        {
            RegenDelayRemaining = MathF.Max(0f, RegenDelayRemaining - dt);
            return;
        }

        if (Current < Max && regenPerSecond > 0f)
        {
            float before = Current;
            Current = MathF.Min(Max, Current + regenPerSecond * dt);
            PassiveRegenTotal += Current - before;
        }
    }
}

public sealed class AttributesComponent
{
    public int BaseStrength { get; set; }
    public int BaseDexterity { get; set; }
    public int BaseVitality { get; set; }
    public int BaseSpirit { get; set; }

    public int BonusStrength { get; set; }
    public int BonusDexterity { get; set; }
    public int BonusVitality { get; set; }
    public int BonusSpirit { get; set; }

    public int TotalStrength => BaseStrength + BonusStrength;
    public int TotalDexterity => BaseDexterity + BonusDexterity;
    public int TotalVitality => BaseVitality + BonusVitality;
    public int TotalSpirit => BaseSpirit + BonusSpirit;

    public AttributesComponent(int str, int dex, int vit, int spi)
    {
        BaseStrength = str;
        BaseDexterity = dex;
        BaseVitality = vit;
        BaseSpirit = spi;
    }

    public float ComputeClassPower(ClassDefinition cls) =>
        cls.PowerWeightStrength * TotalStrength +
        cls.PowerWeightDexterity * TotalDexterity +
        cls.PowerWeightVitality * TotalVitality +
        cls.PowerWeightSpirit * TotalSpirit;
}

public sealed class AbilitySetComponent
{
    /// <summary>
    /// Keyboard hotbar slots: the HUD, the save (<c>player_unlocked_skills.hotbar_slot</c> 1..7) and
    /// this component agree on seven.
    /// </summary>
    public const int HotbarSize = 7;

    private readonly HashSet<string> _unlocked = new(StringComparer.Ordinal);
    private readonly string?[] _hotbar = new string?[HotbarSize];
    private readonly Dictionary<string, float> _cooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _cooldownDurations = new(StringComparer.Ordinal);
    private readonly List<string> _cooldownKeys = new();

    public IReadOnlyCollection<string> UnlockedSkills => _unlocked;
    public IReadOnlyList<string?> Hotbar => _hotbar;

    public void Unlock(string skillId) => _unlocked.Add(skillId);

    public bool IsUnlocked(string skillId) => _unlocked.Contains(skillId);

    public bool EquipToSlot(int slotIndex, string skillId)
    {
        if (slotIndex < 0 || slotIndex >= HotbarSize || !_unlocked.Contains(skillId))
            return false;

        // Keep each skill in at most one hotbar slot: swap when already equipped elsewhere.
        int existingSlot = FindHotbarSlot(skillId);
        if (existingSlot >= 0 && existingSlot != slotIndex)
        {
            _hotbar[existingSlot] = _hotbar[slotIndex];
        }

        _hotbar[slotIndex] = skillId;
        return true;
    }

    public int FindHotbarSlot(string skillId)
    {
        for (int i = 0; i < HotbarSize; i++)
        {
            if (string.Equals(_hotbar[i], skillId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    public bool IsEquipped(string skillId) => FindHotbarSlot(skillId) >= 0;

    public float GetCooldownRemaining(string skillId) =>
        _cooldowns.TryGetValue(skillId, out float rem) ? rem : 0f;

    /// <summary>
    /// Length the running cooldown of <paramref name="skillId"/> started with (after modifiers), or 0 when none runs;
    /// the HUD draws the remaining fraction against it, not against the base cooldown.
    /// </summary>
    public float GetCooldownDuration(string skillId) =>
        _cooldowns.ContainsKey(skillId) && _cooldownDurations.TryGetValue(skillId, out float total) ? total : 0f;

    public void StartCooldown(string skillId, float seconds)
    {
        if (seconds <= 0f)
            return;
        _cooldowns[skillId] = seconds;
        _cooldownDurations[skillId] = seconds;
    }

    public void TickCooldowns(float dt)
    {
        if (_cooldowns.Count == 0) return;
        _cooldownKeys.AddRange(_cooldowns.Keys);
        foreach (string key in _cooldownKeys)
        {
            float next = _cooldowns[key] - dt;
            if (next <= 0f) _cooldowns.Remove(key);
            else _cooldowns[key] = next;
        }
        _cooldownKeys.Clear();
    }

    public void ClearUnlocked()
    {
        _unlocked.Clear();
        Array.Clear(_hotbar);
        _cooldowns.Clear();
        _cooldownDurations.Clear();
    }
}

public sealed class StatusEffectsComponent
{
    private readonly List<ActiveStatusEffect> _effects = new();

    public IReadOnlyList<ActiveStatusEffect> Active => _effects;

    public void Add(ActiveStatusEffect effect) => _effects.Add(effect);

    public void RefreshOrAdd(ActiveStatusEffect effect)
    {
        for (int i = 0; i < _effects.Count; i++)
        {
            var existing = _effects[i];
            if (existing.Kind == effect.Kind &&
                string.Equals(existing.SourceId, effect.SourceId, StringComparison.Ordinal))
            {
                float rem = MathF.Max(existing.RemainingSeconds, effect.RemainingSeconds);
                float mag = MathF.Max(existing.Magnitude, effect.Magnitude);
                _effects[i] = new ActiveStatusEffect(
                    effect.Kind, rem, mag, effect.SourceId,
                    effect.PeriodicTickIntervalSeconds, effect.DamageSourceActorId);
                return;
            }
        }
        _effects.Add(effect);
    }

    public float GetMaxMagnitude(StatusEffectKind kind)
    {
        float max = 0f;
        for (int i = 0; i < _effects.Count; i++)
        {
            if (_effects[i].Kind == kind && _effects[i].Magnitude > max)
                max = _effects[i].Magnitude;
        }
        return max;
    }

    public bool Has(StatusEffectKind kind)
    {
        for (int i = 0; i < _effects.Count; i++)
        {
            if (_effects[i].Kind == kind)
                return true;
        }
        return false;
    }

    /// <summary>Removes every active status effect of <paramref name="kind"/>; returns true if any was removed.</summary>
    public bool RemoveKind(StatusEffectKind kind)
    {
        bool removed = false;
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            if (_effects[i].Kind == kind)
            {
                _effects.RemoveAt(i);
                removed = true;
            }
        }
        return removed;
    }

    /// <summary>
    /// Spends a one-shot status: removes every effect of <paramref name="kind"/> and returns the strongest magnitude
    /// among them (e.g. <see cref="StatusEffectKind.Ambush"/>). False, with a magnitude of 0, when there was none.
    /// </summary>
    public bool TryConsume(StatusEffectKind kind, out float magnitude)
    {
        magnitude = 0f;
        bool found = false;
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            if (_effects[i].Kind != kind)
                continue;
            magnitude = found ? MathF.Max(magnitude, _effects[i].Magnitude) : _effects[i].Magnitude;
            found = true;
            _effects.RemoveAt(i);
        }
        return found;
    }

    /// <summary>
    /// Movement multiplier under slows (V14): the strongest slow wins (slows never multiply together) and the
    /// result never drops below <paramref name="floorMultiplier"/> (<c>slow_move_speed_floor</c>).
    /// </summary>
    public float GetMoveSpeedMultiplier(float floorMultiplier)
    {
        float strongest = GetMaxMagnitude(StatusEffectKind.Slow);
        if (strongest <= 0f)
            return 1f;
        return Math.Clamp(1f - strongest, Math.Clamp(floorMultiplier, 0f, 1f), 1f);
    }

    public float AbsorbShieldDamage(float incomingDamage)
    {
        float remaining = incomingDamage;
        for (int i = _effects.Count - 1; i >= 0 && remaining > 0f; i--)
        {
            if (_effects[i].Kind != StatusEffectKind.Shield) continue;
            float absorbed = MathF.Min(_effects[i].Magnitude, remaining);
            _effects[i].Magnitude -= absorbed;
            remaining -= absorbed;
            if (_effects[i].Magnitude <= 0.001f)
                _effects.RemoveAt(i);
        }
        return remaining;
    }

    public void Tick(float dt, HealthComponent? health, SapPoolComponent? sap)
    {
        for (int i = _effects.Count - 1; i >= 0; i--)
        {
            var fx = _effects[i];
            float slice = MathF.Min(dt, MathF.Max(0f, fx.RemainingSeconds));

            if (fx.Kind == StatusEffectKind.HealHealthOverTime && health is not null)
                health.Restore(fx.Magnitude * (slice / fx.TotalDurationSeconds));
            else if (fx.Kind == StatusEffectKind.HealSapOverTime && sap is not null)
                sap.Restore(fx.Magnitude * (slice / fx.TotalDurationSeconds));

            if (fx.Tick(dt))
                _effects.RemoveAt(i);
        }
    }

    /// <summary>Advances Poisoned ticks before status expiry; callers route the result through CombatResolver (§8.12).</summary>
    public PeriodicStatusDamage? AdvancePoisonDamage(float dt)
    {
        float damage = 0f;
        ActorId source = ActorId.Invalid;
        for (int i = 0; i < _effects.Count; i++)
        {
            var effect = _effects[i];
            if (effect.Kind != StatusEffectKind.Poisoned || effect.DamageSourceActorId is not { IsValid: true } damageSource)
                continue;
            int ticks = effect.AdvancePeriodicTicks(dt);
            if (ticks <= 0)
                continue;
            damage += ticks * effect.Magnitude;
            source = damageSource;
        }
        return damage > 0f ? new PeriodicStatusDamage(source, damage) : null;
    }
}

public sealed class InteractableComponent
{
    public string Kind { get; }
    public string TargetId { get; }
    public float RadiusMeters { get; }

    public InteractableComponent(string kind, string targetId, float radiusMeters = 2.5f)
    {
        Kind = kind;
        TargetId = targetId;
        RadiusMeters = radiusMeters;
    }
}

/// <summary>
/// Unified composed game actor (player, enemy, boss, NPC, destructible prop) with compile-time typed components (§8.6).
/// </summary>
public sealed class Actor
{
    /// <summary>
    /// A move longer than this within one fixed step is a teleport (respawn, reset, travel), not motion: views snap to
    /// the new position instead of sliding across the gap.
    /// </summary>
    public const float InterpolationSnapDistanceMeters = 6f;

    public ActorId Id { get; internal set; }
    public string DefinitionId { get; }
    public Faction Faction { get; }
    public Vector3 Position { get; set; }

    /// <summary>
    /// <see cref="Position"/> at the start of the current fixed step (§6.1), captured by <see cref="BeginFixedStep"/>.
    /// Views draw <see cref="GetInterpolatedPosition"/> so motion stays smooth on displays faster than the step rate.
    /// </summary>
    public Vector3 PreviousPosition { get; private set; }
    public float YawRadians { get; set; }
    public float RadiusMeters { get; }
    public float FrontalArmorArcCos { get; set; } = -1f;
    public float FrontalDamageMult { get; set; } = 1f;
    public bool HasDetectedPlayer { get; set; }
    public bool IsActive { get; internal set; } = true;

    public HealthComponent? Health { get; init; }
    public SapPoolComponent? Sap { get; init; }
    public AttributesComponent? Attributes { get; init; }
    public AbilitySetComponent? Abilities { get; init; }
    public StatusEffectsComponent StatusEffects { get; } = new();
    public InteractableComponent? Interactable { get; init; }
    public ClassDefinition? ClassDef { get; init; }
    public EnemyDefinition? EnemyDef { get; init; }

    public Vector3 Forward => new(MathF.Sin(YawRadians), 0f, MathF.Cos(YawRadians));

    public Actor(string definitionId, Faction faction, Vector3 position, float radiusMeters = 0.45f)
    {
        DefinitionId = definitionId;
        Faction = faction;
        Position = position;
        PreviousPosition = position;
        RadiusMeters = radiusMeters;
    }

    /// <summary>Called once at the start of every fixed step, before anything moves the actor.</summary>
    public void BeginFixedStep() => PreviousPosition = Position;

    /// <summary>
    /// The drawn position between the previous and the current step, <paramref name="alpha"/> in [0, 1]
    /// (<c>GameClock.InterpolationAlpha</c>); a teleport within the step snaps to <see cref="Position"/>.
    /// </summary>
    public Vector3 GetInterpolatedPosition(float alpha)
    {
        if (Vector3.DistanceSquared(PreviousPosition, Position) > InterpolationSnapDistanceMeters * InterpolationSnapDistanceMeters)
            return Position;
        return Vector3.Lerp(PreviousPosition, Position, Math.Clamp(alpha, 0f, 1f));
    }

    /// <summary>True when the actor moved horizontally during the last fixed step (more than <paramref name="epsilonMeters"/>).</summary>
    public bool MovedLastStep(float epsilonMeters = 0.01f)
    {
        float dx = Position.X - PreviousPosition.X;
        float dz = Position.Z - PreviousPosition.Z;
        return dx * dx + dz * dz > epsilonMeters * epsilonMeters;
    }
}

/// <summary>
/// Generational registry of actors preventing stale references after removal (§8.6).
/// </summary>
public sealed class ActorRegistry
{
    private readonly List<Actor?> _slots = new();
    private readonly List<int> _generations = new();
    private readonly Queue<int> _freeIndices = new();
    private readonly List<Actor> _aliveCache = new();

    public IReadOnlyList<Actor> All => _aliveCache;

    /// <summary>Starts a fixed step for every registered actor (captures the positions views interpolate from, §6.1).</summary>
    public void BeginFixedStep()
    {
        for (int i = 0; i < _aliveCache.Count; i++)
            _aliveCache[i].BeginFixedStep();
    }

    public Actor Register(Actor actor)
    {
        int idx;
        if (_freeIndices.Count > 0)
        {
            idx = _freeIndices.Dequeue();
            _generations[idx]++;
            _slots[idx] = actor;
        }
        else
        {
            idx = _slots.Count;
            _slots.Add(actor);
            _generations.Add(1);
        }

        actor.Id = new ActorId(idx, _generations[idx]);
        _aliveCache.Add(actor);
        return actor;
    }

    public Actor? TryGet(ActorId id)
    {
        if (!id.IsValid || id.Index >= _slots.Count)
            return null;
        if (_generations[id.Index] != id.Generation)
            return null;
        return _slots[id.Index];
    }

    public bool Remove(ActorId id)
    {
        var actor = TryGet(id);
        if (actor is null)
            return false;

        _slots[id.Index] = null;
        _generations[id.Index]++;
        _freeIndices.Enqueue(id.Index);
        _aliveCache.Remove(actor);
        return true;
    }
}
