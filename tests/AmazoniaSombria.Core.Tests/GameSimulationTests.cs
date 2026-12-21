using AmazoniaSombria.Core.Session;
using Xunit;

namespace AmazoniaSombria.Core.Tests;

/// <summary>Pins the fixed-step order of spec §6.2 (invariant I-7): changing it must fail here, and be logged in §18.1.</summary>
public sealed class GameSimulationTests
{
    [Fact]
    public void FixedStepOrder_IsTheOneOfTheSpecTable()
    {
        Assert.Equal(
            [
                FixedStepPhase.BeginInterpolation,
                FixedStepPhase.WorldClock,
                FixedStepPhase.MovementIntent,
                FixedStepPhase.JumpAndDodge,
                FixedStepPhase.PlayerKinematics,
                FixedStepPhase.SessionStep,
                FixedStepPhase.MissionClock,
                FixedStepPhase.PendingTeleport,
                FixedStepPhase.FootContact,
                FixedStepPhase.SurfaceState,
                FixedStepPhase.FloraRegrowth,
                FixedStepPhase.SeasonCycle,
                FixedStepPhase.Rainfall,
            ],
            GameSimulation.FixedStepOrder);
        Assert.Equal(13, GameSimulation.FixedStepOrder.Count);
    }

    [Fact]
    public void SessionStepOrder_IsTheOneOfTheSpecText()
    {
        Assert.Equal(
            [
                SessionStepPhase.Clocks,
                SessionStepPhase.Cooldowns,
                SessionStepPhase.PlayerPlacement,
                SessionStepPhase.WorldContent,
                SessionStepPhase.PendingBasicAttack,
                SessionStepPhase.VitalsAndRewards,
                SessionStepPhase.PlayerStatus,
                SessionStepPhase.Abilities,
                SessionStepPhase.DisplacementSync,
                SessionStepPhase.CoverConcealment,
                SessionStepPhase.Enemies,
                SessionStepPhase.Projectiles,
                SessionStepPhase.Escort,
                SessionStepPhase.Objectives,
                SessionStepPhase.DeathDetection,
                SessionStepPhase.TeleportHandoff,
                SessionStepPhase.DeathCountdown,
            ],
            GameSimulation.SessionStepOrder);
    }

    [Fact]
    public void Run_ExecutesEveryBoundPhaseOnceInOrderRegardlessOfBindingOrder()
    {
        var ran = new List<FixedStepPhase>();
        var pipeline = GameSimulation.CreateFixedStep();
        foreach (var phase in GameSimulation.FixedStepOrder.Reverse())
        {
            var captured = phase;
            pipeline.Bind(captured, _ => ran.Add(captured));
        }

        pipeline.Run(1f / 60f);

        Assert.Equal(GameSimulation.FixedStepOrder, ran);
    }

    [Fact]
    public void Run_PassesTheFixedStepToEveryPhase()
    {
        var seen = new List<float>();
        var pipeline = BindAll(GameSimulation.CreateSessionStep(), GameSimulation.SessionStepOrder, (_, dt) => seen.Add(dt));

        pipeline.Run(0.25f);

        Assert.Equal(GameSimulation.SessionStepOrder.Count, seen.Count);
        Assert.All(seen, dt => Assert.Equal(0.25f, dt));
    }

    [Fact]
    public void Run_WithoutASessionSkipsOnlyTheSessionBoundPhases()
    {
        var ran = new List<FixedStepPhase>();
        var pipeline = BindAll(GameSimulation.CreateFixedStep(), GameSimulation.FixedStepOrder, (p, _) => ran.Add(p));

        pipeline.Run(1f / 60f, hasSession: false);

        var skipped = GameSimulation.FixedStepOrder.Except(ran).ToHashSet();
        Assert.Equal(
            new HashSet<FixedStepPhase>
            {
                FixedStepPhase.BeginInterpolation,
                FixedStepPhase.SessionStep,
                FixedStepPhase.MissionClock,
                FixedStepPhase.PendingTeleport,
            },
            skipped);
        Assert.Equal(GameSimulation.SessionBoundFixedStepPhases.ToHashSet(), skipped);
        // The phases that did run kept their relative order.
        Assert.Equal(GameSimulation.FixedStepOrder.Where(p => !skipped.Contains(p)), ran);
    }

    [Fact]
    public void SessionStep_HasNoPhaseThatMayBeSkipped()
    {
        var pipeline = GameSimulation.CreateSessionStep();

        Assert.All(GameSimulation.SessionStepOrder, phase => Assert.False(pipeline.IsSessionBound(phase)));
    }

    [Fact]
    public void Run_FailsWhenAPhaseThatWouldRunHasNoImplementation()
    {
        var pipeline = GameSimulation.CreateFixedStep();
        foreach (var phase in GameSimulation.FixedStepOrder.Where(p => p != FixedStepPhase.FloraRegrowth))
            pipeline.Bind(phase, _ => { });

        Assert.Throws<InvalidOperationException>(() => pipeline.Run(1f / 60f));
        Assert.Throws<InvalidOperationException>(() => pipeline.EnsureComplete());
    }

    [Fact]
    public void EnsureComplete_WithoutASessionOnlyDemandsThePhasesThatRun()
    {
        var pipeline = GameSimulation.CreateFixedStep();
        foreach (var phase in GameSimulation.FixedStepOrder.Where(p => !GameSimulation.SessionBoundFixedStepPhases.Contains(p)))
            pipeline.Bind(phase, _ => { });

        pipeline.EnsureComplete(hasSession: false);
        Assert.Throws<InvalidOperationException>(() => pipeline.EnsureComplete(hasSession: true));
    }

    [Fact]
    public void Bind_RejectsABoundPhaseAndANullImplementation()
    {
        var pipeline = GameSimulation.CreateFixedStep().Bind(FixedStepPhase.WorldClock, _ => { });

        Assert.Throws<InvalidOperationException>(() => pipeline.Bind(FixedStepPhase.WorldClock, _ => { }));
        Assert.Throws<ArgumentNullException>(() => pipeline.Bind(FixedStepPhase.Rainfall, null!));
    }

    private static StepPipeline<TPhase> BindAll<TPhase>(
        StepPipeline<TPhase> pipeline, IReadOnlyList<TPhase> order, Action<TPhase, float> run)
        where TPhase : struct, Enum
    {
        foreach (var phase in order)
        {
            var captured = phase;
            pipeline.Bind(captured, dt => run(captured, dt));
        }
        return pipeline;
    }
}
