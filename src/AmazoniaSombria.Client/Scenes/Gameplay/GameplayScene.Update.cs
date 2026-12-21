using System.Text.Json;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.UI.Hud;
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
    private CursorState _cursorState;

    // Holds Jump/Dodge pressed on frames that run no fixed step (hit-stop, displays above 60 Hz) for the next step.
    private readonly FixedStepInputBuffer _fixedStepInput = new();

    public CursorState Cursor => _cursorState;

    public void Update(in FrameTime time, in InputFrame input)
    {
        UpdateCombatMusicHold(time.RealDeltaSeconds);
        _cursorState = CursorState.Default;
        _lastInputFrame = input;
        _virtualCursor = input.VirtualCursor;

        // Presentation that follows simulated time (it freezes with hit-stop) advances by the smooth drawn-time delta, so
        // it keeps moving on frames that run no step (displays above 60 Hz) instead of stuttering in 1/60 s jumps.
        float presentationDt = _presentationClock.Advance(in time);

        // NPCs keep animating (and talking) while dialogue or shop modals are open.
        if (!_paused)
        {
            UpdateNpcViews(presentationDt);
            _questPickupGlow?.Update(presentationDt);
            _fearTraceGlow.Update(presentationDt);
            _sealStones.Update(presentationDt, _isSealStoneAligned ??= IsSealStoneAligned, _setStructurePose ??= _world.SetStructurePose);
            UpdateAmbientVfx(presentationDt);
            _firefliesVfx.Swarm.Update(presentationDt, _camera.Target, _player.Position, _player.Velocity, _walkSpeedMps,
                _world.Wind.Velocity, _timeOfDay.NightFactor);
        }

        // Modal panels capture input before pause or gameplay movement.
        if (_rpg is not null && _hud is not null && _rpg.ActiveModal != RpgModalKind.None)
        {
            CancelSkillAim(playFeedback: false);
            _fixedStepInput.Clear();
            _moveDestination = null;
            _pendingClickInteractable = null;
            _hud.HandleModalInput(_rpg, in input, time.RealDeltaSeconds);
            float modalDt = MathF.Min(time.RealDeltaSeconds, MaxPresentationDeltaSeconds);
            if (_rpg.ActiveModal == RpgModalKind.ClassSelection)
                _hud.UpdateTotemAnimation(modalDt, _rpg);
            else if (_rpg.ActiveModal == RpgModalKind.SkillTree)
                _hud.UpdateSkillTreeScroll(modalDt);
            UpdateEnemyViews(0f);
            SyncPlayerAppearance();
            UpdateBagPreview(modalDt);
            UpdateTotemPreview(modalDt);
            _cursorState = _hud.GetModalCursor(_rpg, input.VirtualCursor);
            return;
        }

        if (_totemAppliedBodyVariant is not null)
            ReleaseTotemPreviewSheets();

        if (input.IsPressed(GameAction.Pause))
        {
            if (!_paused && _aimingSkillSlot >= 0)
            {
                // Esc only cancels the aim: presses held back for the next fixed step are dropped with it.
                CancelSkillAim(playFeedback: true);
                _fixedStepInput.Clear();
                return;
            }

            CancelSkillAim(playFeedback: false);
            _fixedStepInput.Clear();
            _moveDestination = null;
            _paused = !_paused;
            _pauseSelectedIndex = 0;
            _audio.Paused = _paused;
            _events.Publish(new UiFeedback(_paused ? UiSound.Select : UiSound.Back));
            return;
        }

        if (_paused)
        {
            // Mouse hover & click on the carved pause buttons: the HUD hit-tests the same rectangles it draws. A pointer
            // resting on a button does not steal the keyboard selection; only moving or clicking it does (V26).
            int hoveredButton = _hud?.HitTestPauseButton(input.VirtualCursor) ?? -1;
            if (hoveredButton >= 0)
            {
                _cursorState = CursorState.Hover;
                if (input.PointerMoved || input.IsPressed(GameAction.UiClick))
                    _pauseSelectedIndex = hoveredButton;
                if (input.IsPressed(GameAction.UiClick))
                {
                    ExecutePauseAction();
                    return;
                }
            }

            // Menu keys are the fixed UI ones (arrows and W/S always, V26), not the rebindable movement.
            if (input.IsPressed(GameAction.NavigateDown))
            {
                _pauseSelectedIndex = (_pauseSelectedIndex + 1) % 3;
                _events.Publish(new UiFeedback(UiSound.Click));
            }
            else if (input.IsPressed(GameAction.NavigateUp))
            {
                _pauseSelectedIndex = (_pauseSelectedIndex + 2) % 3;
                _events.Publish(new UiFeedback(UiSound.Click));
            }
            else if (input.IsPressed(GameAction.Confirm))
            {
                ExecutePauseAction();
            }
            return;
        }

        // The campaign's last story mission was won: after a short beat the epilogue takes the screen (§8.4).
        if (_rpg is not null && !IsPlayerDying && _rpg.TickEpilogueDue(time.RealDeltaSeconds))
            _onShowEpilogue?.Invoke();

        // Raycast cursor onto terrain before processing combat or click-to-move so targeting has zero frame lag.
        var ray = _camera.ScreenPointToRay(input.CursorPosition, _device.Viewport);
        _aimWorldPoint = _camera.RaycastTerrain(ray, _terrain, _player.Position.Y);
        _cursorState = WorldCursorAt(_aimWorldPoint);

        if (IsPlayerDying)
        {
            CancelSkillAim(playFeedback: false);
            _moveDestination = null; // the death sequence ignores gameplay input until respawn
            _pendingClickInteractable = null;
        }
        else
        {
            if (input.ScrollDelta != 0)
                _camera.AdjustZoom(input.ScrollDelta);

            bool movementLocked = _rpg?.IsActionMovementLocked == true;
            if (movementLocked)
            {
                _moveDestination = null;
            }
            else if (input.Move.LengthSquared() > 0.01f)
            {
                _moveDestination = null;
                _pendingClickInteractable = null;
            }

            if (_pendingClickInteractable is { } pendingKey && _rpg is not null)
            {
                var pendingTarget = _rpg.ResolveInteraction(pendingKey);
                if (pendingTarget is null || _rpg.IsInteractionInRange(pendingTarget))
                {
                    _pendingClickInteractable = null;
                    _moveDestination = null;
                    if (pendingTarget is not null && _rpg.TryInteractWith(pendingKey)
                        && _rpg.ActiveModal != RpgModalKind.None)
                        return;
                }
            }

            HandleRpgShortcuts(in input, MathF.Min(time.RealDeltaSeconds, MaxPresentationDeltaSeconds));
            if (_aimingSkillSlot >= 0)
                _cursorState = CursorState.Attack;
#if DEBUG
            RunDebugCombat(time.RealDeltaSeconds);
            RunDebugTeleport();
            RunDebugModal();
#endif
        }

        // Without a content database the scene runs on placeholders; with one, a missing constant fails fast.
        float baseSpeed = _gameData?.GetConstant(BalanceKeys.PlayerMoveSpeedMps) ?? KinematicController.DefaultMoveSpeedMps;

        _drawAlpha = time.InterpolationAlpha;

        // The first step also sees presses that arrived on earlier frames with no step (R4-02); later steps see none.
        var stepInput = _fixedStepInput.ForFirstStep(in input, time.FixedSteps);
        for (int s = 0; s < time.FixedSteps; s++)
        {
            FixedStep(time.FixedDeltaSeconds, in stepInput, baseSpeed);
            stepInput = stepInput.ConsumeOneShot();
        }

        float simulatedDeltaSeconds = time.FixedSteps * time.FixedDeltaSeconds;
        UpdateEnemyViews(presentationDt);
        UpdateAmbientFauna(presentationDt);
        UpdatePlayerView(presentationDt, baseSpeed);

        // Real time for camera, VFX and ambience, clamped so one long frame (a stall, a window drag) is not one jump.
        float dt = MathF.Min(time.RealDeltaSeconds, MaxPresentationDeltaSeconds);
        _moveClickPulse += dt;
        // Effects that follow the player anchor where the player is drawn this frame, not one step ahead of it.
        Vector3 drawnPlayerPosition = _player.GetInterpolatedPosition(_drawAlpha);
        _feedback.SetActorPosition(drawnPlayerPosition, _terrain.GetSurfaceAt(_player.Position));
        _feedback.SetToolsWorldState(drawnPlayerPosition,
            _rpg?.Tools.Has("copaiba_lantern") == true,
            string.Equals(_rpg?.CurrentZoneId, "lights_crater", StringComparison.Ordinal));
        _feedback.Update(presentationDt, dt, _drawAlpha, _rpg?.PlayerProjectiles, _rpg?.Actors.All,
            _rpg?.IsPlayerUnderAttack == true);

        // Active wet ground zones keep nearby creeks/igapós gently rippling while alive. Zones live in simulated
        // time, so the pulse does too (it pauses with hit-stop like the zone itself).
        if (_rpg is not null && _rpg.AbilityCaster.ActiveZones.Count > 0)
        {
            _zoneWaterPulseAccum += simulatedDeltaSeconds;
            if (_zoneWaterPulseAccum >= 0.36f)
            {
                _zoneWaterPulseAccum = 0f;
                var zones = _rpg.AbilityCaster.ActiveZones;
                for (int i = 0; i < zones.Count; i++)
                {
                    var z = zones[i];
                    if (string.Equals(z.ZoneTag, ElementVfxPalette.WetZoneTag, StringComparison.OrdinalIgnoreCase))
                        DisturbWaterDisc(z.Center, z.RadiusMeters, waveStrength: -0.32f, foamStrength: 0.25f, sedimentStrength: 0.20f);
                }
            }
        }

        // Storm bolts skimming across creeks and igapós leave subtle live ripples in the water fluid sim (once per frame
        // that moved them, like every continuous disturber).
        if (_rpg is not null && _rpg.PlayerProjectiles.Count > 0 && time.FixedSteps > 0)
        {
            for (int i = 0; i < _rpg.PlayerProjectiles.Count; i++)
            {
                var proj = _rpg.PlayerProjectiles[i];
                if (_feedback.Profiles.Resolve(proj.VfxProfile, VfxProfileKind.Ranged).HeavyProjectile &&
                    _terrain.GetSurfaceAt(proj.Position) is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
                {
                    _waterSim.EnqueueDisturber(new WaterDisturber(
                        proj.Position.X, proj.Position.Z,
                        proj.Direction.X * 1.4f, proj.Direction.Z * 1.4f,
                        RadiusMeters: 0.65f,
                        WaveStrength: -0.42f,
                        FoamStrength: 0.38f,
                        SedimentStrength: 0.15f));
                }
            }
        }

        // Ground, flora regrowth, season and rain advance inside FixedStep (I-6, R4-12); the forest only catches up
        // visually here.
        _world.ApplyFloraChanges();
        FeedWaterSimulation(dt, simulatedDeltaSeconds);
        _waterSim.AdvanceTime(dt); // the steps run at the next Draw, in whole 1/60 s steps (R7-05)

        // One terrain chunk per frame catches up with the live ground layer, so mud and worn trails
        // show on the ground itself and not only on the decals.
        _world.RefreshGroundColoursNear(_player.Position, GroundRefreshRadiusMetres);
        _world.Update(dt);

        _camera.Update(dt, drawnPlayerPosition, _aimWorldPoint, _device.Viewport.AspectRatio);

        // The listener velocity only feeds the Doppler term; ambience cues keep it disabled.
        _audio.SetListener(_player.Position, _camera.BillboardRight, _player.Velocity);

        float waterProx = _terrain.WaterProximity(_player.Position.X, _player.Position.Z);
        float altFactor = Math.Clamp(_player.Position.Y / 18f, 0f, 1f);
        var audioSnapshot = new AudioSnapshot(_timeOfDay.NightFactor, waterProx, altFactor, SilenceDuck: 0f, Beds: _atmosphere.Beds);
        _loopMixer.Update(in audioSnapshot);
        _ambientSound?.Update(dt, in audioSnapshot);

    }

    /// <summary>Longest real-time step fed to camera, VFX, ambience and modal previews in one frame, in seconds.</summary>
    private const float MaxPresentationDeltaSeconds = PresentationClock.MaxDeltaSeconds;

    /// <summary>Shown simulated time (S + α·Δ, §6.1) driving the views and ambient effects.</summary>
    private readonly PresentationClock _presentationClock = new();

    /// <summary>
    /// Interpolation alpha every actor is drawn at (§6.1): the clock's alpha on frames that take the simulation path,
    /// frozen while the game is paused or a modal is open. The clock keeps stepping then, but no FixedStep moves
    /// anyone, so its cycling alpha would swing each actor between its last two positions (R2-E review B1).
    /// </summary>
    private float _drawAlpha = 1f;

    private void HandleRpgShortcuts(in InputFrame input, float realDeltaSeconds)
    {
        if (_rpg is null)
            return;

        if (input.IsPressed(GameAction.Interact))
        {
            CancelSkillAim(playFeedback: false);
            _rpg.TryInteractWithNearest();
            return;
        }
        if (input.IsPressed(GameAction.ToggleBag))
        {
            CancelSkillAim(playFeedback: false);
            OpenModal(RpgModalKind.Bag);
            return;
        }
        if (input.IsPressed(GameAction.ToggleMap))
        {
            CancelSkillAim(playFeedback: false);
            OpenModal(RpgModalKind.WorldMap);
            return;
        }
        if (input.IsPressed(GameAction.ToggleSkillTree))
        {
            CancelSkillAim(playFeedback: false);
            OpenModal(RpgModalKind.SkillTree);
            return;
        }
        if (input.IsPressed(GameAction.ToggleJournal))
        {
            CancelSkillAim(playFeedback: false);
            OpenModal(RpgModalKind.Journal);
            return;
        }
        if (input.IsPressed(GameAction.RiteOfAshes))
        {
            CancelSkillAim(playFeedback: false);
            _rpg.TryOpenAshRiteFromScroll();
            return;
        }
        if (input.IsPressed(GameAction.QuickSave))
        {
            _rpg.SaveAtCampfire();
            return;
        }
        if (input.IsPressed(GameAction.QuickHealHealth))
        {
            _rpg.TryQuickConsume(QuickSlotKind.Health);
            return;
        }
        if (input.IsPressed(GameAction.QuickHealSap))
        {
            _rpg.TryQuickConsume(QuickSlotKind.Sap);
            return;
        }
        if (input.IsPressed(GameAction.UseTool))
        {
            _rpg.TryUseActiveTool();
            return;
        }
        if (input.IsPressed(GameAction.MarkTarget))
        {
            _rpg.ToggleMarkTarget(_aimWorldPoint);
            return;
        }

        // Skill casting (1..7 = Hotbar slots 0..6) with Diablo-style Smart Cast.
        if (HandleSkillCasting(in input, realDeltaSeconds))
            return;

        // M1 (MoveClick): interact with hovered target or click/hold to move toward the cursor.
        if (input.IsPressed(GameAction.MoveClick))
        {
            if (_cursorState == CursorState.Interact
                && _rpg.FindInteractableAt(_aimWorldPoint, CursorInteractRadiusMeters + 0.35f) is { } clickedTarget)
            {
                if (_rpg.IsInteractionInRange(clickedTarget))
                {
                    _moveDestination = null;
                    _pendingClickInteractable = null;
                    _rpg.TryInteractWith(clickedTarget.Key);
                }
                else
                {
                    _moveDestination = clickedTarget.Position;
                    _pendingClickInteractable = clickedTarget.Key;
                    _moveClickPulse = 0f;
                }
                return;
            }

            _pendingClickInteractable = null;
            _moveDestination = _aimWorldPoint;
            _moveClickPulse = 0f;
            if (_rpg.IsEquippedWeaponMelee)
                _rpg.DisengageAutoAttack();
        }
        else if (input.IsHeld(GameAction.MoveClick) && _pendingClickInteractable is null)
        {
            _moveDestination = _aimWorldPoint;
        }

        // M2 (Attack): basic weapon attack (click engages auto-attack on enemy; hold or engaged target continues attacking).
        if (input.IsPressed(GameAction.Attack))
        {
            _pendingClickInteractable = null;
            if (_rpg.TryBasicAttack(_aimWorldPoint) && _rpg.IsActionMovementLocked)
            {
                _moveDestination = null;
                _player.FaceDirection(new Vector2(_rpg.LastBasicAttackDirection.X, _rpg.LastBasicAttackDirection.Z));
            }
        }
        else if (input.IsHeld(GameAction.Attack))
        {
            if (_rpg.TryBasicAttack(_aimWorldPoint) && _rpg.IsActionMovementLocked)
            {
                _moveDestination = null;
                _player.FaceDirection(new Vector2(_rpg.LastBasicAttackDirection.X, _rpg.LastBasicAttackDirection.Z));
            }
        }
        else if (_rpg.IsAutoAttackEngaged)
        {
            if (input.Move.LengthSquared() > 0.01f && _rpg.IsEquippedWeaponMelee)
            {
                _rpg.DisengageAutoAttack();
            }
            else if (_rpg.TryAutoAttackMarkedTarget() && _rpg.IsActionMovementLocked)
            {
                _moveDestination = null;
                _player.FaceDirection(new Vector2(_rpg.LastBasicAttackDirection.X, _rpg.LastBasicAttackDirection.Z));
            }
        }
    }

    /// <summary>
    /// Handles Diablo-style skill casting:
    /// - Skill1..7 cast Hotbar slots 0..6.
    /// - In "instant" mode, pressing fires immediately toward the cursor.
    /// - In "hold_to_aim" mode (default), self-buffs fire immediately while targeted/directional skills project
    ///   a live ground indicator while held, fire on release, and cancel on M1, M2 or Esc.
    /// Returns true when the aiming state consumed click input for this frame.
    /// </summary>
    private bool HandleSkillCasting(in InputFrame input, float realDeltaSeconds)
    {
        if (_rpg is null)
            return false;

        bool instantMode = string.Equals(_getSettings().SkillCastMode, UserSettings.CastModeInstant, StringComparison.Ordinal);

        // If currently holding a skill to aim, check cancel, slot switch, or release.
        if (_aimingSkillSlot >= 0)
        {
            if (instantMode || !_rpg.CanCastHotbarSlot(_aimingSkillSlot, out _))
            {
                CancelSkillAim(playFeedback: false);
            }
            else
            {
                // M1 or M2 cancels aiming without moving or firing a basic attack.
                if (input.IsPressed(GameAction.MoveClick) || input.IsPressed(GameAction.Attack))
                {
                    CancelSkillAim(playFeedback: true);
                    return true;
                }

                // Pressing a different hotbar slot switches aim (or casts immediately if instant self-buff).
                int switchedSlot = HotbarModel.PressedSkillSlot(in input);
                if (switchedSlot >= 0 && switchedSlot != _aimingSkillSlot)
                {
                    CancelSkillAim(playFeedback: false);
                    BeginOrCastSkillSlot(switchedSlot, instantMode);
                    return true;
                }

                if (input.IsHeld(HotbarModel.SkillAction(_aimingSkillSlot)))
                {
                    _aimingHeldSeconds += realDeltaSeconds;
                    return false;
                }

                // Released -> cast at live cursor point!
                int slotToCast = _aimingSkillSlot;
                CancelSkillAim(playFeedback: false);
                TryCastSkillSlot(slotToCast);
                return true;
            }
        }

        int pressedSlot = HotbarModel.PressedSkillSlot(in input);
        if (pressedSlot < 0)
            return false;

        BeginOrCastSkillSlot(pressedSlot, instantMode);
        return false;
    }

    private void BeginOrCastSkillSlot(int slotIndex, bool instantMode)
    {
        if (_rpg is null)
            return;

        if (!_rpg.CanCastHotbarSlot(slotIndex, out var skill) || skill is null)
        {
            if (_rpg.PlayerActor.Abilities?.Hotbar[slotIndex] is not null)
                _events.Publish(new UiFeedback(UiSound.Error));
            return;
        }

        if (instantMode || IsSelfInstantSkill(skill))
        {
            TryCastSkillSlot(slotIndex);
            return;
        }

        _aimingSkillSlot = slotIndex;
        _aimingHeldSeconds = 0f;
    }

    private void CancelSkillAim(bool playFeedback)
    {
        if (playFeedback && _aimingSkillSlot >= 0 && _aimingHeldSeconds >= 0.08f)
            _events.Publish(new UiFeedback(UiSound.Back));
        _aimingSkillSlot = -1;
        _aimingHeldSeconds = 0f;
    }

    /// <summary>Self-centred archetypes cast on press without a ground aim; read from the typed definition parsed at load.</summary>
    private bool IsSelfInstantSkill(SkillDefinition skill) =>
        _rpg is not null &&
        _rpg.AbilityCaster.TryGetCastDefinition(skill.Id, out var definition) &&
        definition.Parameters is SelfShieldParameters or StealthVeilParameters;

    private float _zoneWaterPulseAccum;

    private void TryCastSkillSlot(int slotIndex)
    {
        if (_rpg is null || !_rpg.TryCastHotbarSlot(slotIndex, _aimWorldPoint))
            return;

        Vector2 aimDelta = new(_aimWorldPoint.X - _player.Position.X, _aimWorldPoint.Z - _player.Position.Z);
        if (aimDelta.LengthSquared() > 1e-4f)
            _player.FaceDirection(aimDelta);
    }

    private void DisturbWaterDisc(Vector3 center, float radiusMeters, float waveStrength, float foamStrength, float sedimentStrength)
    {
        float sampleOffset = radiusMeters * 0.55f;
        ReadOnlySpan<Vector2> offsets =
        [
            Vector2.Zero,
            new(sampleOffset, 0f),
            new(-sampleOffset, 0f),
            new(0f, sampleOffset),
            new(0f, -sampleOffset),
        ];

        for (int i = 0; i < offsets.Length; i++)
        {
            float sx = center.X + offsets[i].X;
            float sz = center.Z + offsets[i].Y;
            var samplePos = new Vector3(sx, _terrain.GetHeight(sx, sz), sz);
            if (_terrain.GetSurfaceAt(samplePos) is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
            {
                Vector2 radial = offsets[i].LengthSquared() > 1e-4f ? Vector2.Normalize(offsets[i]) : Vector2.Zero;
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    sx, sz,
                    radial.X * 1.6f, radial.Y * 1.6f,
                    RadiusMeters: MathF.Max(0.85f, radiusMeters * 0.48f),
                    WaveStrength: waveStrength,
                    FoamStrength: foamStrength,
                    SedimentStrength: sedimentStrength));
            }
        }
    }

    private void ExecutePauseAction()
    {
        _events.Publish(new UiFeedback(UiSound.Confirm));
        if (_pauseSelectedIndex == 0)
        {
            _paused = false;
            _audio.Paused = false;
        }
        else if (_pauseSelectedIndex == 1)
        {
            _onOpenSettings();
        }
        else
        {
            _onReturnToMenu();
        }
    }

    private void UpdatePlayerView(float simulatedDeltaSeconds, float runReferenceSpeed)
    {
        if (_playerView is null)
            return;

        if (_rpg is not null)
            _playerView.SetActorId(_rpg.PlayerActor.Id);
        SyncPlayerAppearance();
        _playerView.Update(simulatedDeltaSeconds, new ActorMotionState(
            _player.YawRadians,
            new Vector2(_player.Velocity.X, _player.Velocity.Z).Length(),
            runReferenceSpeed,
            _player.IsDodging,
            _player.Tuning.DodgeDurationSeconds,
            IsAlive: !IsPlayerDying && _rpg?.PlayerActor.Health is not { IsAlive: false },
            IsJumping: _player.IsJumping,
            JumpDurationSeconds: _player.Tuning.JumpDurationSeconds));
    }

    /// <summary>
    /// Plays the Bornal character preview in place (idle, facing the HUD turntable yaw) on real time, since the
    /// simulation clock does not advance while a modal is open.
    /// </summary>
    private void UpdateBagPreview(float realDeltaSeconds)
    {
        if (_bagPreviewView is null || _hud is null || _rpg?.ActiveModal != RpgModalKind.Bag)
            return;

        _bagPreviewView.FaceYaw(_hud.CharacterPreviewYaw);
        _bagPreviewView.Update(realDeltaSeconds, new ActorMotionState(
            _hud.CharacterPreviewYaw,
            HorizontalSpeed: 0f,
            RunReferenceSpeed: 0f,
            IsDodging: false,
            DodgeDurationSeconds: 0f,
            IsAlive: true));
    }

    /// <summary>
    /// Updates the Totem dos Cinco Caminhos live animated showcase on real time, syncing the previewed class body,
    /// weapon/outfit/talisman layers, facing yaw, and interactive attack/cast demonstration clips.
    /// </summary>
    private void UpdateTotemPreview(float realDeltaSeconds)
    {
        if (_totemPreviewView is null || _hud is null || _rpg is null)
            return;

        if (_rpg.ActiveModal != RpgModalKind.ClassSelection)
        {
            if (_totemAppliedBodyVariant is not null)
                ReleaseTotemPreviewSheets();
            return;
        }

        var req = _hud.GetTotemPreviewRequest(_rpg);

        if (!string.Equals(req.BodyVariant, _totemAppliedBodyVariant, StringComparison.Ordinal))
        {
            var body = GetProtagonistBodyPair(req.BodyVariant);
            if (body.Base is not null)
                _totemPreviewView.SetBody(body.Base, body.Action);
            _totemAppliedBodyVariant = req.BodyVariant;
            ReleaseUnusedSheets(_protagonistBodyCache, [_appliedBodyVariant, _totemAppliedBodyVariant]);
        }

        if (!string.Equals(req.OutfitItemId, _totemAppliedOutfitId, StringComparison.Ordinal)
            || !string.Equals(req.TalismanItemId, _totemAppliedTalismanId, StringComparison.Ordinal)
            || !string.Equals(req.WeaponItemId, _totemAppliedWeaponId, StringComparison.Ordinal))
        {
            var outfit = GetProtagonistItemPair(req.OutfitItemId);
            var talisman = GetProtagonistItemPair(req.TalismanItemId);
            var weapon = GetProtagonistItemPair(req.WeaponItemId);
            _totemPreviewView.SetLayers(outfit, talisman, weapon);
            _totemAppliedOutfitId = req.OutfitItemId;
            _totemAppliedTalismanId = req.TalismanItemId;
            _totemAppliedWeaponId = req.WeaponItemId;
            ReleaseUnusedSheets(_protagonistItemCache,
                [_appliedOutfitId, _appliedTalismanId, _appliedWeaponId, _totemAppliedOutfitId, _totemAppliedTalismanId, _totemAppliedWeaponId]);
        }

        _totemPreviewView.FaceYaw(req.YawRadians);
        if (req.ActionTriggerVersion != _totemLastActionVersion)
        {
            _totemLastActionVersion = req.ActionTriggerVersion;
            _totemPreviewView.PlayPreviewAction(req.ActionIsCast, req.ActionCombatRange);
        }

        _totemPreviewView.Update(realDeltaSeconds, new ActorMotionState(
            req.YawRadians,
            HorizontalSpeed: req.IsRunning ? 5.6f : 0f,
            RunReferenceSpeed: 6.0f,
            IsDodging: false,
            DodgeDurationSeconds: 0f,
            IsAlive: true));
    }

    private void ReleaseTotemPreviewSheets()
    {
        if (_totemPreviewView is not null && _appliedBodyVariant is not null
            && _protagonistBodyCache.TryGetValue(_appliedBodyVariant, out var playerBody)
            && playerBody.Base is not null)
        {
            _totemPreviewView.ClearPreviewAction();
            _totemPreviewView.SetBody(playerBody.Base, playerBody.Action);
            _totemPreviewView.SetLayers(default, default, default);
        }
        _totemAppliedBodyVariant = null;
        _totemAppliedOutfitId = null;
        _totemAppliedTalismanId = null;
        _totemAppliedWeaponId = null;
        ReleaseUnusedSheets(_protagonistBodyCache, [_appliedBodyVariant]);
        ReleaseUnusedSheets(_protagonistItemCache, [_appliedOutfitId, _appliedTalismanId, _appliedWeaponId]);
    }

    private bool IsPlayerDying => _rpg?.IsPlayerDying == true;
}
