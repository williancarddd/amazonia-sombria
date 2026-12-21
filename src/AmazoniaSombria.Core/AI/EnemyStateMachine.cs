using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Navigation;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.AI;

/// <summary>
/// Global enemy AI and attack tuning from <c>balance_constants</c> (§8.13): state speeds and reach radii, the ranged
/// backstep give-up rule, path replanning cadence, the melee/lunge/projectile reach shared by the hit test and the
/// attack telegraph, and how long a body stays after death. Every number is read from the database; a missing row
/// throws <see cref="KeyNotFoundException"/> and an out-of-range one <see cref="InvalidDataException"/>.
/// </summary>
public sealed record EnemyAiTuning(
    float IdleBeforePatrolSeconds,
    float PatrolSpeedMultiplier,
    float AlertSpeedMultiplier,
    float BackstepSpeedMultiplier,
    float ReturnSpeedMultiplier,
    float WaypointReachMeters,
    float AlertReachMeters,
    float HomeReachMeters,
    float ReengageLeashRatio,
    float AlertHoldSeconds,
    float BackstepTimeoutSeconds,
    float CorneredCheckSeconds,
    float CorneredMinProgressMeters,
    float PathReplanSeconds,
    float MeleeReachPadMeters,
    float MeleeHeightToleranceMeters,
    float FastLungeMeters,
    float ProjectileRangeBonusMeters,
    float ProjectileMinRangeMeters,
    float EscortHunterDetectionBonusMeters,
    float CorpseSeconds,
    float ReturnHealRatePerSecond = 0.25f)
{
    public const string MeleeHeightToleranceKey = "enemy_melee_height_tolerance_m";
    public const string CorpseSecondsKey = "enemy_corpse_s";

    public static EnemyAiTuning FromBalance(GameDataSet data)
    {
        ArgumentNullException.ThrowIfNull(data);
        float Read(string key, float min, float max = float.MaxValue)
        {
            float value = data.GetConstant(key);
            return value >= min && value <= max
                ? value
                : throw new InvalidDataException($"Balance constant '{key}' = {value} is outside [{min}, {max}].");
        }

        return new EnemyAiTuning(
            IdleBeforePatrolSeconds: Read("enemy_idle_before_patrol_s", 0f),
            PatrolSpeedMultiplier: Read("enemy_patrol_speed_mult", 0.01f),
            AlertSpeedMultiplier: Read("enemy_alert_speed_mult", 0.01f),
            BackstepSpeedMultiplier: Read("enemy_backstep_speed_mult", 0.01f),
            ReturnSpeedMultiplier: Read("enemy_return_speed_mult", 0.01f),
            WaypointReachMeters: Read("enemy_waypoint_reach_m", 0.01f),
            AlertReachMeters: Read("enemy_alert_reach_m", 0.01f),
            HomeReachMeters: Read("enemy_home_reach_m", 0.01f),
            ReengageLeashRatio: Read("enemy_reengage_leash_ratio", 0.01f, 1f),
            AlertHoldSeconds: Read("enemy_alert_hold_s", 0f),
            BackstepTimeoutSeconds: Read("enemy_backstep_timeout_s", 0.01f),
            CorneredCheckSeconds: Read("enemy_cornered_check_s", 0.01f),
            CorneredMinProgressMeters: Read("enemy_cornered_min_progress_m", 0f),
            PathReplanSeconds: Read("enemy_path_replan_s", 0.01f),
            MeleeReachPadMeters: Read("enemy_melee_reach_pad_m", 0f),
            MeleeHeightToleranceMeters: Read(MeleeHeightToleranceKey, 0.01f),
            FastLungeMeters: Read("enemy_fast_lunge_m", 0f),
            ProjectileRangeBonusMeters: Read("enemy_projectile_range_bonus_m", 0f),
            ProjectileMinRangeMeters: Read("enemy_projectile_min_range_m", 0.1f),
            EscortHunterDetectionBonusMeters: Read("escort_hunter_detection_bonus_m", 0f),
            CorpseSeconds: Read(CorpseSecondsKey, 0f),
            ReturnHealRatePerSecond: Read(BalanceKeys.EnemyReturnHealRatePerSecond, 0f, 2f));
    }
}

public enum EnemyStateId
{
    Idle,
    Patrol,
    Alert,
    Chase,
    Attack,
    Recover,
    Return,
    Dead,
}

public sealed class EnemyBrainContext
{
    public Actor Self { get; }
    public Actor? Target { get; set; }
    public Vector3 HomePosition { get; }
    public IReadOnlyList<Vector3> PatrolWaypoints { get; }
    public int PatrolIndex { get; set; }

    // Combat numbers start from the enemy's behavior_json; a boss phase rescales the windup and recovery.
    public float AttackRangeMeters { get; set; }
    public float PreferredMinRangeMeters { get; set; }
    public float LeashRadiusMeters { get; set; }
    public float AttackWindupSeconds { get; set; }
    public float RecoverSeconds { get; set; }

    /// <summary>A melee striker (not a spitter/shooter): it only starts a strike on a target within its height reach.</summary>
    public bool IsMelee { get; }

    /// <summary>Global AI tuning (speeds, reach radii, backstep give-up) from the database.</summary>
    public EnemyAiTuning Tuning { get; }

    /// <summary>
    /// Path steering (§8.9). When null (tests, no navigation) the brain walks straight at its goal.
    /// </summary>
    public PathFollower? Navigator { get; set; }

    public bool TargetVisible { get; set; }

    /// <summary>
    /// False while the target is not the player (the M3 escort): seeing it never counts as having detected the
    /// player, so stealth crits keep working against an enemy busy with the escort (R1-07).
    /// </summary>
    public bool TargetIsPlayer { get; set; } = true;

    /// <summary>
    /// Seconds the enemy keeps tracking an attacker after being hit, even outside its vision cone (§8.13 provocation).
    /// </summary>
    public float ProvokedSecondsRemaining { get; internal set; }
    public bool IsProvoked => ProvokedSecondsRemaining > 0f;

    /// <summary>True when the enemy either perceives the target or was recently provoked by it.</summary>
    public bool TargetKnown => Target is not null && (TargetVisible || IsProvoked);

    public Vector3 LastKnownTargetPosition { get; set; }
    public float StateElapsedSeconds { get; internal set; }
    public bool AttackTriggeredThisCycle { get; internal set; }
    // The renderer may observe several fixed steps at once, so these persist across updates.
    public int AttackSequence { get; internal set; }
    public int AttackImpactSequence { get; internal set; }
    public Vector3 DesiredMoveDirection { get; internal set; }
    public float MoveSpeedMultiplier { get; internal set; } = 1f;

    /// <summary>Seconds the ranged enemy has been backing off in the current engagement (R1-03).</summary>
    public float BackstepSeconds { get; internal set; }

    /// <summary>True when the last backstep gave up (no progress or timeout) and the enemy attacks at close range.</summary>
    public bool IsCornered { get; internal set; }

    internal Vector3 BackstepAnchor { get; set; }
    internal float BackstepWindowSeconds { get; set; }

    public EnemyBrainContext(
        Actor self,
        Vector3 homePosition,
        in EnemyBehaviorProfile profile,
        EnemyAiTuning tuning,
        IReadOnlyList<Vector3>? patrolWaypoints = null)
    {
        Self = self ?? throw new ArgumentNullException(nameof(self));
        Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        HomePosition = homePosition;
        PatrolWaypoints = patrolWaypoints ?? Array.Empty<Vector3>();
        AttackRangeMeters = profile.AttackRangeMeters;
        PreferredMinRangeMeters = profile.PreferredMinRangeMeters;
        LeashRadiusMeters = profile.LeashRadiusMeters;
        AttackWindupSeconds = profile.WindupSeconds;
        RecoverSeconds = profile.RecoverSeconds;
        IsMelee = !profile.IsRanged;
    }

    public float HorizontalDistanceTo(Vector3 point)
    {
        float dx = point.X - Self.Position.X;
        float dz = point.Z - Self.Position.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    public Vector3 HorizontalDirectionTo(Vector3 point)
    {
        Vector3 delta = new(point.X - Self.Position.X, 0f, point.Z - Self.Position.Z);
        float lenSq = delta.LengthSquared();
        return lenSq > 0.0001f ? delta / MathF.Sqrt(lenSq) : Vector3.Zero;
    }

    /// <summary>Direction toward <paramref name="goal"/>: along an A* route when the straight line is blocked (§8.9).</summary>
    public Vector3 SteerTowards(Vector3 goal, float deltaSeconds) =>
        Navigator?.Steer(Self.Position, goal, deltaSeconds) ?? HorizontalDirectionTo(goal);
}

/// <summary>
/// Standard 8-state enemy AI FSM (§8.13: Idle, Patrol, Alert, Chase, Attack, Recover, Return, Dead).
/// </summary>
public sealed class EnemyStateMachine
{
    public EnemyBrainContext Context { get; }
    public EnemyStateId CurrentStateId { get; private set; }

    /// <summary>Seconds since the enemy died (0 while alive), so presentation timing can retire the body.</summary>
    public float DeadSeconds => CurrentStateId == EnemyStateId.Dead ? Context.StateElapsedSeconds : 0f;

    public EnemyStateMachine(EnemyBrainContext context)
    {
        Context = context ?? throw new ArgumentNullException(nameof(context));
        CurrentStateId = context.PatrolWaypoints.Count > 0 ? EnemyStateId.Patrol : EnemyStateId.Idle;
    }

    public void Update(float dt)
    {
        Context.AttackTriggeredThisCycle = false;
        Context.DesiredMoveDirection = Vector3.Zero;
        Context.MoveSpeedMultiplier = 1f;

        if (Context.Self.Health is { IsAlive: false } || CurrentStateId == EnemyStateId.Dead)
        {
            if (CurrentStateId == EnemyStateId.Dead)
                Context.StateElapsedSeconds += dt;
            else
                TransitionTo(EnemyStateId.Dead);
            return;
        }

        if (Context.ProvokedSecondsRemaining > 0f)
            Context.ProvokedSecondsRemaining = MathF.Max(0f, Context.ProvokedSecondsRemaining - dt);

        if (Context.Self.StatusEffects.Has(StatusEffectKind.Stun))
            return;

        Context.StateElapsedSeconds += dt;

        if (Context.TargetKnown)
        {
            Context.LastKnownTargetPosition = Context.Target!.Position;
            if (Context.TargetIsPlayer)
                Context.Self.HasDetectedPlayer = true;
        }

        switch (CurrentStateId)
        {
            case EnemyStateId.Idle:
                UpdateIdle();
                break;
            case EnemyStateId.Patrol:
                UpdatePatrol(dt);
                break;
            case EnemyStateId.Alert:
                UpdateAlert(dt);
                break;
            case EnemyStateId.Chase:
                UpdateChase(dt);
                break;
            case EnemyStateId.Attack:
                UpdateAttack();
                break;
            case EnemyStateId.Recover:
                UpdateRecover();
                break;
            case EnemyStateId.Return:
                UpdateReturn(dt);
                break;
        }
    }

    /// <summary>
    /// Damage stimulus (§8.13): being hit makes the enemy aware of the attacker and chase it for
    /// <paramref name="memorySeconds"/>, even when the hit came from outside its vision cone or detection radius.
    /// </summary>
    public void Provoke(Vector3 attackerPosition, float memorySeconds)
    {
        if (CurrentStateId == EnemyStateId.Dead || Context.Self.Health is { IsAlive: false })
            return;

        Context.LastKnownTargetPosition = attackerPosition;
        Context.ProvokedSecondsRemaining = MathF.Max(Context.ProvokedSecondsRemaining, MathF.Max(0f, memorySeconds));
        Context.Self.HasDetectedPlayer = true;

        if (CurrentStateId is EnemyStateId.Idle or EnemyStateId.Patrol or EnemyStateId.Alert or EnemyStateId.Return)
            TransitionTo(EnemyStateId.Chase);
    }

    /// <summary>Forgets a pending provocation (smoke/invisibility breaks pursuit; leashing gives up the chase).</summary>
    public void ClearProvocation() => Context.ProvokedSecondsRemaining = 0f;

    private void UpdateIdle()
    {
        if (Context.TargetKnown)
        {
            TransitionTo(EnemyStateId.Chase);
            return;
        }

        if (Context.PatrolWaypoints.Count > 0 && Context.StateElapsedSeconds >= Context.Tuning.IdleBeforePatrolSeconds)
            TransitionTo(EnemyStateId.Patrol);
    }

    private void UpdatePatrol(float dt)
    {
        if (Context.TargetKnown)
        {
            TransitionTo(EnemyStateId.Chase);
            return;
        }

        if (Context.PatrolWaypoints.Count == 0)
        {
            TransitionTo(EnemyStateId.Idle);
            return;
        }

        Vector3 wp = Context.PatrolWaypoints[Context.PatrolIndex % Context.PatrolWaypoints.Count];
        if (Context.HorizontalDistanceTo(wp) <= Context.Tuning.WaypointReachMeters)
        {
            Context.PatrolIndex = (Context.PatrolIndex + 1) % Context.PatrolWaypoints.Count;
            TransitionTo(EnemyStateId.Idle);
            return;
        }

        Context.DesiredMoveDirection = Context.SteerTowards(wp, dt);
        Context.MoveSpeedMultiplier = Context.Tuning.PatrolSpeedMultiplier;
    }

    private void UpdateAlert(float dt)
    {
        if (Context.TargetKnown)
        {
            TransitionTo(EnemyStateId.Chase);
            return;
        }

        // Investigate the last known spot, around walls when the straight line is blocked (§8.9).
        if (Context.HorizontalDistanceTo(Context.LastKnownTargetPosition) > Context.Tuning.AlertReachMeters)
        {
            Context.DesiredMoveDirection = Context.SteerTowards(Context.LastKnownTargetPosition, dt);
            Context.MoveSpeedMultiplier = Context.Tuning.AlertSpeedMultiplier;
        }

        if (Context.StateElapsedSeconds >= Context.Tuning.AlertHoldSeconds)
            TransitionTo(EnemyStateId.Return);
    }

    private void UpdateChase(float dt)
    {
        if (Context.HorizontalDistanceTo(Context.HomePosition) > Context.LeashRadiusMeters)
        {
            ClearProvocation();
            TransitionTo(EnemyStateId.Return);
            return;
        }

        if (!Context.TargetKnown || Context.Target!.Health is { IsAlive: false })
        {
            TransitionTo(EnemyStateId.Alert);
            return;
        }

        float dist = Context.HorizontalDistanceTo(Context.Target.Position);
        if (Context.PreferredMinRangeMeters > 0.1f && dist < Context.PreferredMinRangeMeters)
        {
            // Ranged enemies step back when crowded, but a backstep that makes no progress or runs too long means
            // they are cornered: they fire point-blank instead of fleeing forever (R1-03).
            if (!BackstepGivesUp(dt))
            {
                Context.DesiredMoveDirection = -Context.HorizontalDirectionTo(Context.Target.Position);
                Context.MoveSpeedMultiplier = Context.Tuning.BackstepSpeedMultiplier;
                return;
            }
        }
        else
        {
            ResetBackstep();
        }

        // A melee striker never winds up at a target out of its height reach (a player on a bridge or ledge above):
        // the strike could not connect, so it keeps closing in below instead of whiffing in a loop (R2-B review S3).
        bool heightReachable = !Context.IsMelee ||
                               MathF.Abs(Context.Target.Position.Y - Context.Self.Position.Y) <= Context.Tuning.MeleeHeightToleranceMeters;
        if (dist <= Context.AttackRangeMeters && heightReachable)
        {
            TransitionTo(EnemyStateId.Attack);
            return;
        }

        Context.DesiredMoveDirection = Context.SteerTowards(Context.Target.Position, dt);
        Context.MoveSpeedMultiplier = 1f;
    }

    private bool BackstepGivesUp(float dt)
    {
        var tuning = Context.Tuning;
        if (Context.BackstepSeconds <= 0f)
        {
            Context.BackstepAnchor = Context.Self.Position;
            Context.BackstepWindowSeconds = 0f;
        }

        Context.BackstepSeconds += dt;
        Context.BackstepWindowSeconds += dt;
        if (Context.BackstepSeconds >= tuning.BackstepTimeoutSeconds)
            return Context.IsCornered = true;

        if (Context.BackstepWindowSeconds >= tuning.CorneredCheckSeconds)
        {
            var anchor = Context.BackstepAnchor;
            float dx = Context.Self.Position.X - anchor.X, dz = Context.Self.Position.Z - anchor.Z;
            bool stuck = dx * dx + dz * dz < tuning.CorneredMinProgressMeters * tuning.CorneredMinProgressMeters;
            Context.BackstepAnchor = Context.Self.Position;
            Context.BackstepWindowSeconds = 0f;
            if (stuck)
                return Context.IsCornered = true;
        }

        return false;
    }

    private void ResetBackstep()
    {
        Context.BackstepSeconds = 0f;
        Context.BackstepWindowSeconds = 0f;
        Context.IsCornered = false;
    }

    private void UpdateAttack()
    {
        if (Context.StateElapsedSeconds >= Context.AttackWindupSeconds)
        {
            Context.AttackTriggeredThisCycle = true;
            Context.AttackImpactSequence = Context.AttackSequence;
            TransitionTo(EnemyStateId.Recover);
        }
    }

    private void UpdateRecover()
    {
        if (Context.StateElapsedSeconds >= Context.RecoverSeconds)
        {
            if (Context.TargetKnown && Context.Target is { Health.IsAlive: true })
                TransitionTo(EnemyStateId.Chase);
            else
                TransitionTo(EnemyStateId.Alert);
        }
    }

    private void UpdateReturn(float dt)
    {
        // Walking home while still watching the player keeps the player detected (no free stealth crit, R1-07).
        Context.Self.HasDetectedPlayer = Context.TargetVisible && Context.TargetIsPlayer;

        // Regenerate health while returning home after leashing to prevent leash cheesing.
        if (Context.Self.Health is { IsAlive: true } hp && hp.Current < hp.Max && Context.Tuning.ReturnHealRatePerSecond > 0f)
            hp.Restore(hp.Max * Context.Tuning.ReturnHealRatePerSecond * dt);

        if (Context.TargetKnown &&
            Context.HorizontalDistanceTo(Context.HomePosition) < Context.LeashRadiusMeters * Context.Tuning.ReengageLeashRatio)
        {
            TransitionTo(EnemyStateId.Chase);
            return;
        }

        if (Context.HorizontalDistanceTo(Context.HomePosition) <= Context.Tuning.HomeReachMeters)
        {
            TransitionTo(Context.PatrolWaypoints.Count > 0 ? EnemyStateId.Patrol : EnemyStateId.Idle);
            return;
        }

        Context.DesiredMoveDirection = Context.SteerTowards(Context.HomePosition, dt);
        Context.MoveSpeedMultiplier = Context.Tuning.ReturnSpeedMultiplier;
    }

    private void TransitionTo(EnemyStateId next)
    {
        if (CurrentStateId == next)
            return;

        CurrentStateId = next;
        Context.StateElapsedSeconds = 0f;
        if (next == EnemyStateId.Attack)
        {
            Context.AttackSequence++;
            ResetBackstep();
        }
    }
}

/// <summary>Reinforcements a boss phase summons once, on entering it (data: <c>phases[].adds</c>).</summary>
public sealed record BossAddWave(string EnemyId, int Count, float SpreadMeters, float OffsetZMeters, float PatrolRadiusMeters);

/// <summary>
/// One phase of a boss (§8.13), from <c>behavior_json.phases</c>. <see cref="EnterBelowHealthRatio"/> null means the
/// phase is entered only by a scripted event (<see cref="BossPhaseMachine.ForcePhase"/>), never by health.
/// <see cref="AttackPattern"/> is the ordered cycle of special attacks the phase's pattern machine fires.
/// </summary>
public sealed record BossPhaseDefinition(
    int PhaseIndex,
    string Name,
    float? EnterBelowHealthRatio,
    IReadOnlyList<string> AttackPattern,
    float AggressionMultiplier = 1f,
    string? Stage = null,
    string? Form = null,
    int MistBolts = 0,
    BossAddWave? Adds = null,
    string? ToastKey = null);

/// <summary>
/// Hierarchical boss controller (§8.13): the top level is the phase (entered by crossing a health threshold or by a
/// scripted event, forward only); each phase owns an attack-pattern machine that cycles its special attacks on a
/// cooldown scaled by the phase aggression. It also owns the health gate (V62, <see cref="GateHealth"/>): no hit takes
/// the boss past its next threshold, so every health phase is entered in order. Serves M4 (<c>voice_echo</c>) and M8
/// (<c>master_kaue</c> → <c>void_anhanga</c> with its 2A forms and 2B), all built from <c>enemies.behavior_json</c>.
/// </summary>
public sealed class BossPhaseMachine
{
    private readonly BossPhaseDefinition[] _phases;
    private readonly List<int> _transitionHistory = new();
    private int _currentArrayIndex;
    private float _patternCooldown;
    private int _patternStep;

    public BossPhaseDefinition CurrentPhase => _phases[_currentArrayIndex];
    public IReadOnlyList<BossPhaseDefinition> Phases => _phases;
    public IReadOnlyList<int> TransitionHistory => _transitionHistory;
    public bool IsFinalPhase => _currentArrayIndex == _phases.Length - 1;
    public float PatternCooldownRemaining => _patternCooldown;

    public BossPhaseMachine(IEnumerable<BossPhaseDefinition> phases)
    {
        ArgumentNullException.ThrowIfNull(phases);
        _phases = phases.OrderBy(p => p.PhaseIndex).ToArray();
        if (_phases.Length == 0)
            throw new ArgumentException("BossPhaseMachine requires at least one phase.", nameof(phases));

        _currentArrayIndex = 0;
        _transitionHistory.Add(_phases[0].PhaseIndex);
    }

    /// <summary>
    /// Enters the next health phase once health is at or below its threshold, raised by
    /// <paramref name="thresholdLeadRatio"/> (V56: the Lanterna de Copaíba near the Anhangá-Vazio breaks each form
    /// 10 % of health earlier). One phase per evaluation, so the forms always come in order (V62); scripted phases
    /// (no threshold) are skipped by health. Then moves the health gate with the same lead (<see cref="GateHealth"/>).
    /// Returns true on a transition.
    /// </summary>
    public bool EvaluateHealth(HealthComponent health, float thresholdLeadRatio = 0f)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentOutOfRangeException.ThrowIfNegative(thresholdLeadRatio);
        if (!health.IsAlive)
            return false;

        int next = NextHealthPhaseIndex();
        // Health resting on the gate also enters: a hit stopped there with the lantern lead must not lose its overflow
        // when the boss leaves the light (or the lead drops) before this evaluation (R4-A review S1).
        bool atGate = health.DamageFloor > 0f && health.Current <= health.DamageFloor;
        bool entered = next >= 0 && (atGate || health.Current <= EntryHealth(next, health.Max, thresholdLeadRatio));
        if (entered)
            Enter(next);

        GateHealth(health, thresholdLeadRatio);
        return entered;
    }

    /// <summary>
    /// Health gate (V62, "o dano que passa do limiar se perde: cada forma sempre aparece"): damage cannot take the boss
    /// below the entry health of its next health phase (threshold plus <paramref name="thresholdLeadRatio"/>) until
    /// that phase is entered, so the overflow of a big hit is lost and only the last phase can fall. Scripted phases
    /// set no gate. The owner of the rule: the session calls it at spawn and <see cref="EvaluateHealth"/> after every
    /// evaluation; <c>CombatResolver</c> honours the floor through <see cref="HealthComponent.DamageFloor"/>.
    /// </summary>
    public void GateHealth(HealthComponent health, float thresholdLeadRatio = 0f)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentOutOfRangeException.ThrowIfNegative(thresholdLeadRatio);
        int next = NextHealthPhaseIndex();
        health.SetDamageFloor(next >= 0 ? EntryHealth(next, health.Max, thresholdLeadRatio) : 0f);
    }

    /// <summary>Array index of the first later phase entered by health, or -1 when only scripted phases (or none) remain.</summary>
    private int NextHealthPhaseIndex()
    {
        for (int i = _currentArrayIndex + 1; i < _phases.Length; i++)
        {
            if (_phases[i].EnterBelowHealthRatio is not null)
                return i;
        }
        return -1;
    }

    /// <summary>
    /// Health at which a phase begins. The same number is the damage floor and the entry test, so a hit stopped at the
    /// gate always enters the phase on the next evaluation with the same lead.
    /// </summary>
    private float EntryHealth(int arrayIndex, float maxHealth, float thresholdLeadRatio) =>
        (_phases[arrayIndex].EnterBelowHealthRatio!.Value + thresholdLeadRatio) * maxHealth;

    /// <summary>Scripted phase change (roteiro event). Forward only: an earlier or current phase is refused.</summary>
    public bool ForcePhase(int phaseIndex)
    {
        for (int i = _currentArrayIndex + 1; i < _phases.Length; i++)
        {
            if (_phases[i].PhaseIndex == phaseIndex)
            {
                Enter(i);
                return true;
            }
        }
        return false;
    }

    /// <summary>Sets the delay before the first special attack of the current phase.</summary>
    public void PrimePattern(float seconds) => _patternCooldown = MathF.Max(0f, seconds);

    /// <summary>
    /// Advances the current phase's attack-pattern machine while the boss is engaged. Returns the special attack to
    /// fire this step, or null. The cooldown between attacks is <paramref name="baseCooldownSeconds"/> divided by
    /// the phase aggression.
    /// </summary>
    public string? TickPattern(float deltaSeconds, bool engaged, float baseCooldownSeconds)
    {
        var pattern = CurrentPhase.AttackPattern;
        if (pattern.Count == 0 || !engaged)
            return null;

        _patternCooldown -= deltaSeconds;
        if (_patternCooldown > 0f)
            return null;

        _patternCooldown = baseCooldownSeconds / MathF.Max(1f, CurrentPhase.AggressionMultiplier);
        string attack = pattern[_patternStep % pattern.Count];
        _patternStep++;
        return attack;
    }

    private void Enter(int arrayIndex)
    {
        _currentArrayIndex = arrayIndex;
        _patternStep = 0;
        _transitionHistory.Add(_phases[arrayIndex].PhaseIndex);
    }
}

/// <summary>What an enemy's current attack windup threatens, from the same numbers the hit test uses (R8-02).</summary>
public enum EnemyThreatKind
{
    None,
    /// <summary>Melee: every point within <see cref="EnemyThreatShape.RadiusMeters"/> of the origin is hit.</summary>
    Disc,
    /// <summary>Ranged: a projectile lane from the origin to <see cref="EnemyThreatShape.LaneEnd"/>.</summary>
    Lane,
}

/// <param name="Progress">Windup progress in [0, 1]; the strike lands at 1.</param>
public readonly record struct EnemyThreatShape(
    EnemyThreatKind Kind,
    Vector3 Origin,
    float RadiusMeters,
    Vector3 LaneEnd,
    float LaneHalfWidthMeters,
    float Progress)
{
    public static EnemyThreatShape None => default;
}

/// <summary>
/// Reach of an enemy's basic attack, shared by the simulation's hit test and the telegraph drawing (R8-02, V20).
/// </summary>
public static class EnemyAttackGeometry
{
    /// <summary>Horizontal distance at which the melee strike connects (attack range plus the reach pad).</summary>
    public static float MeleeHitRangeMeters(EnemyBrainContext context) =>
        context.AttackRangeMeters + context.Tuning.MeleeReachPadMeters;

    /// <summary>
    /// True when <paramref name="targetFeet"/> is inside the melee reach: horizontally within
    /// <see cref="MeleeHitRangeMeters"/> and with the feet at most <c>enemy_melee_height_tolerance_m</c> apart
    /// vertically, so a target on a ledge or bridge above (or below) is out of reach.
    /// </summary>
    public static bool IsInMeleeReach(EnemyBrainContext context, Vector3 targetFeet)
    {
        ArgumentNullException.ThrowIfNull(context);
        var self = context.Self.Position;
        if (MathF.Abs(targetFeet.Y - self.Y) > context.Tuning.MeleeHeightToleranceMeters)
            return false;
        float range = MeleeHitRangeMeters(context);
        float dx = targetFeet.X - self.X, dz = targetFeet.Z - self.Z;
        return dx * dx + dz * dz <= range * range;
    }

    /// <summary>Furthest a melee strike can land from where the windup started (adds the lunge of fast enemies).</summary>
    public static float MeleeThreatRadiusMeters(EnemyBrainContext context, in EnemyBehaviorProfile profile) =>
        MeleeHitRangeMeters(context) + (profile.IsFastLunge ? context.Tuning.FastLungeMeters : 0f);

    /// <summary>Travel distance of a ranged enemy's projectile.</summary>
    public static float ProjectileRangeMeters(in EnemyBehaviorProfile profile, EnemyAiTuning tuning) =>
        MathF.Max(profile.AttackRangeMeters + tuning.ProjectileRangeBonusMeters, tuning.ProjectileMinRangeMeters);

    /// <summary>The shape the current windup threatens, or <see cref="EnemyThreatShape.None"/> outside Attack.</summary>
    public static EnemyThreatShape Compute(
        EnemyStateMachine brain, in EnemyBehaviorProfile profile, float projectileHitRadiusMeters)
    {
        ArgumentNullException.ThrowIfNull(brain);
        var ctx = brain.Context;
        if (brain.CurrentStateId != EnemyStateId.Attack || ctx.Self.Health is { IsAlive: false })
            return EnemyThreatShape.None;

        float progress = Math.Clamp(ctx.StateElapsedSeconds / MathF.Max(0.05f, ctx.AttackWindupSeconds), 0f, 1f);
        var origin = ctx.Self.Position;
        if (!profile.IsRanged)
            return new EnemyThreatShape(EnemyThreatKind.Disc, origin, MeleeThreatRadiusMeters(ctx, profile), origin, 0f, progress);

        var dir = ctx.Target is { } target ? ctx.HorizontalDirectionTo(target.Position) : Vector3.Zero;
        if (dir == Vector3.Zero)
            dir = ctx.Self.Forward;
        var end = origin + dir * ProjectileRangeMeters(profile, ctx.Tuning);
        return new EnemyThreatShape(EnemyThreatKind.Lane, origin, 0f, end, projectileHitRadiusMeters, progress);
    }
}
