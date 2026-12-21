using System.Text.Json;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.PostFx;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Rendering.Water;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.Time;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Settings;
using AmazoniaSombria.Infrastructure.Terrain;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class GameplayScene
{
    /// <summary>Fixed-step pipeline: the order lives in <see cref="GameSimulation"/> (§6.2, I-7), the phases below.</summary>
    private StepPipeline<FixedStepPhase>? _fixedStepPipeline;

    // State handed from one phase of the current fixed step to the next (set by FixedStep, read by the phases).
    private InputFrame _stepInput;
    private float _stepBaseSpeed;
    private bool _stepControllable;
    private bool _stepMovementLocked;
    private Vector2 _stepMoveIntent;
    private bool _stepSprinting;
    private Vector3? _stepTeleportTarget;

    private StepPipeline<FixedStepPhase> CreateFixedStepPipeline()
    {
        var pipeline = GameSimulation.CreateFixedStep()
            .Bind(FixedStepPhase.BeginInterpolation, StepBeginInterpolation)
            .Bind(FixedStepPhase.WorldClock, StepWorldClock)
            .Bind(FixedStepPhase.MovementIntent, StepMovementIntent)
            .Bind(FixedStepPhase.JumpAndDodge, StepJumpAndDodge)
            .Bind(FixedStepPhase.PlayerKinematics, StepPlayerKinematics)
            .Bind(FixedStepPhase.SessionStep, StepSession)
            .Bind(FixedStepPhase.MissionClock, StepMissionClock)
            .Bind(FixedStepPhase.PendingTeleport, StepPendingTeleport)
            .Bind(FixedStepPhase.FootContact, StepFootContact)
            .Bind(FixedStepPhase.SurfaceState, StepSurfaceState)
            .Bind(FixedStepPhase.FloraRegrowth, StepFloraRegrowth)
            .Bind(FixedStepPhase.SeasonCycle, StepSeasonCycle)
            .Bind(FixedStepPhase.Rainfall, ApplyRainfall);
        pipeline.EnsureComplete();
        return pipeline;
    }

    private void FixedStep(float dt, in InputFrame input, float baseSpeed)
    {
        _stepInput = input;
        _stepBaseSpeed = baseSpeed;
        _stepTeleportTarget = null;
        _fixedStepPipeline ??= CreateFixedStepPipeline();
        _fixedStepPipeline.Run(dt, hasSession: _rpg is not null);
    }

    /// <summary>Phase 0: views draw between the previous and the current step (§6.1): remember where everything starts this step.</summary>
    private void StepBeginInterpolation(float dt)
    {
        _rpg!.Actors.BeginFixedStep();
        var enemyProjectiles = _rpg.Projectiles;
        for (int i = 0; i < enemyProjectiles.Count; i++)
            enemyProjectiles[i].BeginFixedStep();
    }

    /// <summary>Phase 1: time of day and the atmosphere at the player's point.</summary>
    private void StepWorldClock(float dt)
    {
        _timeOfDay.Update(dt);
        _atmosphere.Update(_player.Position, dt);
        _timeOfDay.Atmosphere = _atmosphere.Current;
    }

    /// <summary>Phase 2: movement intent and the walk to a clicked target.</summary>
    private void StepMovementIntent(float dt)
    {
        var input = _stepInput;
        bool controllable = !IsPlayerDying;
        bool movementLocked = _rpg?.IsActionMovementLocked == true;
        Vector2 moveIntent = controllable && !movementLocked ? input.Move : Vector2.Zero;
        if (movementLocked || moveIntent.LengthSquared() > 0.01f)
            _moveDestination = null;

        if (!movementLocked && moveIntent.LengthSquared() <= 0.01f && _moveDestination is { } dest)
        {
            Vector2 toDest = new(dest.X - _player.Position.X, dest.Z - _player.Position.Z);
            float dist = toDest.Length();
            if (dist <= 0.28f)
            {
                _moveDestination = null;
            }
            else
            {
                moveIntent = toDest / dist;
            }
        }

        _stepControllable = controllable;
        _stepMovementLocked = movementLocked;
        _stepMoveIntent = moveIntent;
    }

    /// <summary>Phase 3: jump and dodge starts.</summary>
    private void StepJumpAndDodge(float dt)
    {
        var input = _stepInput;
        bool controllable = _stepControllable;
        Vector2 moveIntent = _stepMoveIntent;

        if (controllable && input.IsPressed(GameAction.Jump))
        {
            // Diablo-style leap: jump along active movement input, or toward the ground cursor when standing still.
            Vector2 jumpDir = input.Move.LengthSquared() > 1e-4f
                ? input.Move
                : moveIntent.LengthSquared() > 1e-4f
                    ? moveIntent
                    : new Vector2(_aimWorldPoint.X - _player.Position.X, _aimWorldPoint.Z - _player.Position.Z);
            if (_player.TryStartJump(jumpDir))
            {
                _moveDestination = null;
                _rpg?.ClearMovementLock();
                _rpg?.NotifyJumpStarted();
                _events.Publish(new ActorJumped(
                    _player.Position,
                    new Vector3(MathF.Sin(_player.YawRadians), 0f, MathF.Cos(_player.YawRadians))));
            }
        }

        if (controllable && input.IsPressed(GameAction.Dodge) && _player.TryStartDodge(input.Move.LengthSquared() > 1e-4f ? input.Move : moveIntent))
        {
            _moveDestination = null;
            _rpg?.ClearMovementLock();
            _rpg?.NotifyDodgeStarted(_player.Tuning.DodgeIFramesSeconds);
            Vector2 dodgeInput = input.Move.LengthSquared() > 1e-4f ? input.Move : moveIntent;
            _events.Publish(new ActorDodged(_player.Position, new Vector3(dodgeInput.X, 0f, dodgeInput.Y)));
        }
    }

    /// <summary>Phase 4: the player's kinematic step (sprint and the ranged-shot slowdown are decided here).</summary>
    private void StepPlayerKinematics(float dt)
    {
        var input = _stepInput;
        bool rangedSlow = _rpg?.IsRangedMovingShotActive == true;
        bool sprinting = _stepControllable && !_stepMovementLocked && !rangedSlow && input.IsHeld(GameAction.Sprint);
        float effectiveSpeed = rangedSlow ? _stepBaseSpeed * (_rpg?.RangedAttackMoveSpeedMult ?? 0.60f) : _stepBaseSpeed;
        _player.Step(dt, _stepMoveIntent, sprinting, effectiveSpeed);
        _stepSprinting = sprinting;
    }

    /// <summary>Phase 5: the session step (<c>RpgSessionController.Update</c>, itself a <see cref="SessionStepPhase"/> pipeline).</summary>
    private void StepSession(float dt)
    {
        _rpg!.Update(dt, _player.Position, _player.YawRadians, out Vector3? teleportTarget, _stepSprinting);
        _stepTeleportTarget = teleportTarget;
    }

    /// <summary>Phase 6: the local period a mission imposes (V103).</summary>
    private void StepMissionClock(float dt)
    {
        if (_rpg!.ConsumePendingForcedTimeOfDay() is { } forcedTod)
            ApplyForcedTimeOfDay(forcedTod);
    }

    /// <summary>Phase 7: the teleport the session asked for (campfire, Rito das Cinzas, respawn).</summary>
    private void StepPendingTeleport(float dt)
    {
        if (_stepTeleportTarget is not { } teleportTarget)
            return;

        _moveDestination = null;
        _player.Teleport(teleportTarget);
        _camera.SnapTo(_player.Position, _device.Viewport.AspectRatio);
        _feedback.ClearTransientEffects(_player.Position);
        _waterSim.Reset();
        _footMud.Reset();
    }

    /// <summary>Phase 8: landing, entering water, footprints and mud on the boots.</summary>
    private void StepFootContact(float dt)
    {
        bool sprinting = _stepSprinting;
        float speedHoriz = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        var surface = _terrain.GetSurfaceAt(_player.Position);

        bool inWater = surface is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater;
        if (_player.JustLanded)
        {
            _events.Publish(new ActorLanded(_player.Position, surface, _player.Tuning.JumpHeightMeters));
            if (inWater)
            {
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    _player.Position.X, _player.Position.Z,
                    _player.Velocity.X * 0.65f, _player.Velocity.Z * 0.65f,
                    RadiusMeters: 0.85f,
                    WaveStrength: -0.85f,
                    FoamStrength: 0.45f,
                    SedimentStrength: 0.35f));
            }
            else
            {
                MarkFootstepOnGround(_player.Position, surface);
            }
        }
        else if (inWater && !_wasInWater && !_player.IsJumping)
        {
            _events.Publish(new ActorEnteredWater(_player.Position, speedHoriz));
            float splashScale = Math.Clamp(0.45f + speedHoriz * 0.16f, 0.45f, 1.35f);
            _waterSim.EnqueueDisturber(new WaterDisturber(
                _player.Position.X, _player.Position.Z,
                _player.Velocity.X * 0.65f, _player.Velocity.Z * 0.65f,
                RadiusMeters: 0.65f,
                WaveStrength: -0.65f * splashScale,
                FoamStrength: 0.35f * splashScale,
                SedimentStrength: 0.25f * splashScale));
        }
        _wasInWater = inWater && !_player.IsJumping;

        if (speedHoriz > 0.8f && !_player.IsDodging && !_player.IsJumping)
        {
            _stepAccumulator += speedHoriz * dt;
            float stride = sprinting ? 2.4f : 1.9f;
            if (_stepAccumulator >= stride)
            {
                _stepAccumulator = 0f;
                // The ground write happens first so the event can report how dirty the boot was.
                float mudOnBoot = MarkFootstepOnGround(_player.Position, surface);
                if (inWater)
                {
                    _waterSim.EnqueueDisturber(new WaterDisturber(
                        _player.Position.X, _player.Position.Z,
                        _player.Velocity.X * 0.45f, _player.Velocity.Z * 0.45f,
                        RadiusMeters: sprinting ? 0.55f : 0.42f,
                        WaveStrength: sprinting ? -0.55f : -0.38f,
                        FoamStrength: sprinting ? 0.25f : 0.15f,
                        SedimentStrength: sprinting ? 0.20f : 0.12f));
                }
                _events.Publish(new ActorFootstep(
                    _player.Position, surface, sprinting, _player.YawRadians, mudOnBoot));
            }
        }
    }

    // Phases 9 to 12 are simulation: they advance by the fixed step, so hit-stop and time scale freeze them like
    // everything else that changes movement (mud slows the player).

    /// <summary>Phase 9: the live ground layer.</summary>
    private void StepSurfaceState(float dt) => _surfaceState.Update(dt);

    /// <summary>Phase 10: flora regrowth.</summary>
    private void StepFloraRegrowth(float dt) => _flora.Update(dt);

    /// <summary>Phase 11: season and water level.</summary>
    private void StepSeasonCycle(float dt) => _season.Update(dt);

    /// <summary>
    /// Soaks the ground around the player while it rains. Applied in bursts rather than every frame
    /// because one burst already stamps a disc of several thousand cells, and the wetness channel decays
    /// slowly enough that the gaps are invisible.
    /// </summary>
    private void ApplyRainfall(float dt)
    {
        float intensity = _season.RainIntensity;
        if (intensity <= 0.01f)
        {
            _rainAccumulator = 0f;
            return;
        }

        const float BurstSeconds = 0.5f;
        const float BurstRadiusMetres = 14f;

        _rainAccumulator += dt;
        if (_rainAccumulator < BurstSeconds)
            return;

        float soaked = _season.RainWetnessPerSecond * intensity * _rainAccumulator;
        _rainAccumulator = 0f;
        _surfaceState.Deposit(
            SurfaceChannel.Wetness, _player.Position.X, _player.Position.Z, soaked, BurstRadiusMetres);
    }

    /// <summary>
    /// Writes one footstep into the live ground layer. Every step flattens ground cover a little, which is
    /// how a walked path wears into a visible trail, and a step taken in water or mud leaves the ground wet.
    /// Carrying that mud back out onto dry litter is Etapa 2 (dirty feet).
    /// </summary>
    /// <returns>Mud on the boot as it pressed down, for the footstep event to carry.</returns>
    private float MarkFootstepOnGround(Vector3 position, SurfaceMaterial surface)
    {
        _surfaceState.Deposit(
            SurfaceChannel.Trample, position.X, position.Z,
            _surfaceFootstep.TrampleGain, _surfaceFootstep.TrampleRadiusMetres);

        if (surface is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater or SurfaceMaterial.Mud)
        {
            _surfaceState.Deposit(
                SurfaceChannel.Wetness, position.X, position.Z,
                _surfaceFootstep.WetnessGain, _surfaceFootstep.WetnessRadiusMetres);
        }

        // Dirty feet: the creek loads the boot up and the following steps trail that mud across the floor.
        float loadOnTouchdown = _footMud.Load;
        var mark = _footMud.Step(surface, position.X, position.Z, _surfaceState);

        // A step into mud dirties the boot that pressed down, so take whichever reading describes it.
        return mark.LeavesPrint ? MathF.Max(loadOnTouchdown, mark.LoadAfter) : 0f;
    }

    /// <param name="dt">Real frame time (rain feed of the water sim, which runs on real time).</param>
    /// <param name="simulatedDeltaSeconds">Simulated time of this frame. Actors only move in fixed steps, so the
    /// continuous wading and wake disturbers are queued once per frame that ran a step: the water sim also steps at
    /// 1/60 s, so a display faster than that does not stamp the same wave two or three times (W7 review).</param>
    private void FeedWaterSimulation(float dt, float simulatedDeltaSeconds)
    {
        _waterSim.EnqueueRainfall(dt, _season.RainIntensity);
        if (simulatedDeltaSeconds <= 1e-4f)
            return;

        var pos = _player.Position;
        float depth = _terrain.GetWaterDepth(pos.X, pos.Z);
        if (depth > 0.02f && !_player.IsJumping)
        {
            float vx = _player.Velocity.X;
            float vz = _player.Velocity.Z;
            float speed = MathF.Sqrt(vx * vx + vz * vz);
            float shallowFactor = 1f - Math.Clamp(depth / 1.2f, 0f, 1f);

            if (_player.IsDodging)
            {
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    pos.X, pos.Z, vx * 0.85f, vz * 0.85f,
                    RadiusMeters: 0.78f,
                    WaveStrength: -0.78f,
                    FoamStrength: 0.72f,
                    SedimentStrength: 0.45f * (0.35f + shallowFactor * 0.65f)));
            }
            else if (speed > 0.25f)
            {
                float moveFactor = Math.Clamp(speed / 6.5f, 0.15f, 1.3f);
                // Continuous wading bow-wave, swirling wake velocity, trailing foam and stirred riverbed mud
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    pos.X, pos.Z, vx * 0.65f, vz * 0.65f,
                    RadiusMeters: 0.50f + moveFactor * 0.18f,
                    WaveStrength: -0.42f * moveFactor,
                    FoamStrength: 0.24f * moveFactor,
                    SedimentStrength: 0.26f * moveFactor * (0.3f + shallowFactor * 0.7f)));
            }
            else
            {
                // Subtle standing breathing/bobbing ripple without accumulating artificial foam
                float idlePulse = MathF.Sin(_world.WorldTime * 3.4f) * 0.06f;
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    pos.X, pos.Z, 0f, 0f,
                    RadiusMeters: 0.42f,
                    WaveStrength: idlePulse,
                    FoamStrength: 0f,
                    SedimentStrength: 0f));
            }
        }

        if (_rpg is not null)
        {
            // Velocity over the last fixed step (Actor.PreviousPosition is captured at the start of every step).
            const float invDt = 1f / GameClock.FixedDeltaSeconds;
            var enemies = _rpg.Enemies;
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e.Actor.Health is not { IsAlive: true })
                    continue;
                var ep = e.Actor.Position;
                if (_terrain.GetWaterDepth(ep.X, ep.Z) <= 0.03f)
                    continue;

                var prevPos = e.Actor.PreviousPosition;
                float evx = (ep.X - prevPos.X) * invDt;
                float evz = (ep.Z - prevPos.Z) * invDt;
                float es = MathF.Sqrt(evx * evx + evz * evz);
                if (es > 0.2f && es < 25f)
                {
                    float f = Math.Clamp(es / 6f, 0.2f, 1.1f);
                    _waterSim.EnqueueDisturber(new WaterDisturber(
                        ep.X, ep.Z, evx * 0.55f, evz * 0.55f,
                        RadiusMeters: MathF.Max(0.45f, e.Actor.RadiusMeters * 1.1f),
                        WaveStrength: -0.30f * f,
                        FoamStrength: 0.20f * f,
                        SedimentStrength: 0.18f * f));
                }
            }
        }
    }
}
