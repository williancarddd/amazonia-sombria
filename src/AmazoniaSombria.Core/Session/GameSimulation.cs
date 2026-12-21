namespace AmazoniaSombria.Core.Session;

/// <summary>
/// The phases of one fixed simulation step, in the only order they may run (spec §6.2, invariant I-7). The enum value
/// order IS the execution order: <see cref="GameSimulation.FixedStepOrder"/> reads it, a test pins it, and changing it
/// takes a decision row in §18.1. Each member names the numbered row of the §6.2 table it implements.
/// </summary>
public enum FixedStepPhase
{
    /// <summary>0. Remember where every actor and enemy projectile starts the step (interpolation, §6.1). Needs a session.</summary>
    BeginInterpolation,

    /// <summary>1. Time of day and the atmosphere at the player's point.</summary>
    WorldClock,

    /// <summary>2. Movement intent (zeroed while dying or locked into an attack) and the walk to a clicked target.</summary>
    MovementIntent,

    /// <summary>3. Jump and dodge starts (they clear the attack lock and publish their events).</summary>
    JumpAndDodge,

    /// <summary>4. The player's kinematic step (sprint and the ranged-shot slowdown are decided here).</summary>
    PlayerKinematics,

    /// <summary>5. The session step (<see cref="SessionStepPhase"/>). Needs a session.</summary>
    SessionStep,

    /// <summary>6. Mission clock: the local period a mission imposes on the view and the encounter rules (V103). Needs a session.</summary>
    MissionClock,

    /// <summary>7. A teleport the session asked for (campfire, Rito das Cinzas, respawn). Needs a session.</summary>
    PendingTeleport,

    /// <summary>8. Landing, entering water, footprints and mud on the boots.</summary>
    FootContact,

    /// <summary>9. The live ground layer (wetness, trampling, scars).</summary>
    SurfaceState,

    /// <summary>10. Flora regrowth.</summary>
    FloraRegrowth,

    /// <summary>11. Season and water level.</summary>
    SeasonCycle,

    /// <summary>12. Rain on the ground.</summary>
    Rainfall,
}

/// <summary>
/// The phases of the session step (<c>RpgSessionController.Update</c>, the body of <see cref="FixedStepPhase.SessionStep"/>),
/// in execution order (§6.2, I-7). The session always has all of them: none is optional.
/// </summary>
public enum SessionStepPhase
{
    /// <summary>Played and simulated time advance; the periodic autosave is checked (D39).</summary>
    Clocks,

    /// <summary>Cooldowns, warnings, the toast countdown, the basic attack cooldown and the action movement lock.</summary>
    Cooldowns,

    /// <summary>The player's position, zone, campfire recovery, cover and the validity of the marked target.</summary>
    PlayerPlacement,

    /// <summary>Collectibles, dynamic mission content and boss arenas.</summary>
    WorldContent,

    /// <summary>The pending basic attack: re-aim, windup, hit.</summary>
    PendingBasicAttack,

    /// <summary>Derived vitals and mission rewards waiting to be delivered.</summary>
    VitalsAndRewards,

    /// <summary>The player's status effects and damage over time.</summary>
    PlayerStatus,

    /// <summary>Skill cooldowns, Sap and ability instances of every actor.</summary>
    Abilities,

    /// <summary>Re-reads the player's position when an ability moved them.</summary>
    DisplacementSync,

    /// <summary>Cover concealment of the player.</summary>
    CoverConcealment,

    /// <summary>Enemies: spawns, status, abilities, vision, boss mechanics, state machine, movement, attack, bodies.</summary>
    Enemies,

    /// <summary>Enemy projectiles and the player's projectiles.</summary>
    Projectiles,

    /// <summary>The escort mission companion.</summary>
    Escort,

    /// <summary>The <c>reach</c> and <c>stealth</c> objectives.</summary>
    Objectives,

    /// <summary>Death detection: starts the death sequence when the player's Health ran out.</summary>
    DeathDetection,

    /// <summary>Hands the pending teleport to the scene (<see cref="FixedStepPhase.PendingTeleport"/>).</summary>
    TeleportHandoff,

    /// <summary>The death-sequence countdown and the respawn when it elapses.</summary>
    DeathCountdown,
}

internal static class PhaseOrder
{
    /// <summary>The members of a phase enum sorted by value: the order the phases run in.</summary>
    internal static TPhase[] Of<TPhase>() where TPhase : struct, Enum =>
        Enum.GetValues<TPhase>().OrderBy(p => Convert.ToInt32(p)).ToArray();
}

/// <summary>
/// Runs an ordered set of named phases. The order is the enum's order and cannot be changed by whoever binds the
/// phases; the binder only supplies the implementation of each (a delegate), so the order is an invariant of the
/// <c>Core</c> that a test can check without MonoGame (I-7).
/// </summary>
/// <typeparam name="TPhase">The phase enum; its value order is the execution order.</typeparam>
public sealed class StepPipeline<TPhase> where TPhase : struct, Enum
{
    private static readonly TPhase[] Phases = PhaseOrder.Of<TPhase>();

    private readonly Action<float>?[] _handlers = new Action<float>?[Phases.Length];
    private readonly bool[] _needsSession = new bool[Phases.Length];

    internal StepPipeline(IReadOnlySet<TPhase> sessionBoundPhases)
    {
        for (int i = 0; i < Phases.Length; i++)
            _needsSession[i] = sessionBoundPhases.Contains(Phases[i]);
    }

    /// <summary>Every phase, in the order they run.</summary>
    public IReadOnlyList<TPhase> Order => Phases;

    /// <summary>Supplies the implementation of <paramref name="phase"/>; a phase has exactly one.</summary>
    public StepPipeline<TPhase> Bind(TPhase phase, Action<float> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        int index = IndexOf(phase);
        if (_handlers[index] is not null)
            throw new InvalidOperationException($"Phase {phase} is already bound.");
        _handlers[index] = run;
        return this;
    }

    /// <summary>True when <paramref name="phase"/> is skipped while there is no session (the only skip the spec allows).</summary>
    public bool IsSessionBound(TPhase phase) => _needsSession[IndexOf(phase)];

    /// <summary>Fails when a phase that would run has no implementation (a wiring mistake, caught at startup).</summary>
    public void EnsureComplete(bool hasSession = true)
    {
        for (int i = 0; i < Phases.Length; i++)
        {
            if (_handlers[i] is null && (hasSession || !_needsSession[i]))
                throw new InvalidOperationException($"Phase {Phases[i]} has no implementation bound.");
        }
    }

    /// <summary>
    /// Runs one step: each bound phase once, in enum order. With no session the session-bound phases are skipped and
    /// every other phase still runs.
    /// </summary>
    public void Run(float deltaSeconds, bool hasSession = true)
    {
        for (int i = 0; i < Phases.Length; i++)
        {
            if (!hasSession && _needsSession[i])
                continue;
            var handler = _handlers[i]
                ?? throw new InvalidOperationException($"Phase {Phases[i]} has no implementation bound.");
            handler(deltaSeconds);
        }
    }

    private static int IndexOf(TPhase phase)
    {
        int index = Array.IndexOf(Phases, phase);
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(phase));
        return index;
    }
}

/// <summary>
/// The fixed-step order of the simulation (§6.2, I-7) as pipelines the Client binds its implementations to. The
/// <c>GameplayScene</c> runs the <see cref="FixedStepPhase"/> pipeline once per fixed step and the
/// <c>RpgSessionController</c> runs the <see cref="SessionStepPhase"/> pipeline as that step's
/// <see cref="FixedStepPhase.SessionStep"/>; neither can reorder, skip or repeat a phase.
/// </summary>
public static class GameSimulation
{
    private static readonly HashSet<FixedStepPhase> FixedStepSessionBound =
    [
        FixedStepPhase.BeginInterpolation,
        FixedStepPhase.SessionStep,
        FixedStepPhase.MissionClock,
        FixedStepPhase.PendingTeleport,
    ];

    /// <summary>The order the phases of one fixed step run in.</summary>
    public static IReadOnlyList<FixedStepPhase> FixedStepOrder { get; } = PhaseOrder.Of<FixedStepPhase>();

    /// <summary>The order the phases of the session step run in.</summary>
    public static IReadOnlyList<SessionStepPhase> SessionStepOrder { get; } = PhaseOrder.Of<SessionStepPhase>();

    /// <summary>The phases that need a session: the only ones skipped, and only while there is none.</summary>
    public static IReadOnlySet<FixedStepPhase> SessionBoundFixedStepPhases => FixedStepSessionBound;

    /// <summary>An empty fixed-step pipeline to bind the scene's implementations to.</summary>
    public static StepPipeline<FixedStepPhase> CreateFixedStep() => new(FixedStepSessionBound);

    /// <summary>An empty session-step pipeline to bind the controller's implementations to (no phase is optional).</summary>
    public static StepPipeline<SessionStepPhase> CreateSessionStep() => new(new HashSet<SessionStepPhase>());
}
