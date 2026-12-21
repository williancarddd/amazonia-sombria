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
using AmazoniaSombria.Client.Rendering.Lighting;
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
    public void Draw(RenderContext context)
    {
        // Frozen while paused or behind a modal, so nothing shakes between its last two steps (see _drawAlpha).
        context.InterpolationAlpha = _drawAlpha;
        context.Camera = _camera;
        context.TimeOfDay = _timeOfDay;
        context.Lighting = LightingState.From(_timeOfDay);
        context.ClearColor = new Color(context.Lighting.FogColor);
        // Only the water refraction samples the scene: without it the world draws straight into the backbuffer.
        _pipeline.OffscreenSceneEnabled = _waterRenderer.RefractionEnabled;

        // Runs the whole fixed water steps owed by Update time (R7-05), before the scene target is bound.
        if (!_paused)
            _waterSim.StepGpu(_camera.Target, _season.WaterLevelOffsetMetres);

        _billboards.BeginFrame(_camera, context.Lighting);
        _vignette.DamageIntensity = _feedback.DamageVignetteIntensity;
        _pipeline.Execute(context);
    }

    private void DrawOpaquePass(RenderContext ctx)
    {
        _world.TerrainRenderer.Draw(_camera, ctx.Lighting, _world.Terrain.Chunks, _world.Scenery.Solids);
        _world.VegetationRenderer.Draw(_camera, ctx.Lighting, _world.Wind, _world.Scenery.Batches);
    }

    /// <summary>
    /// Interactables whose figure is not drawn by the interactable loops: pickups (SpriteProps), Fear Traces (the trace
    /// scene's own props) and the escorted ally (drawn from <c>ActiveEscort</c>; a second, generic figure on the same spot
    /// would fight with its sprite).
    /// </summary>
    private static bool IsDrawnElsewhere(string kind) =>
        kind is "pickup" or "clue" or "escort" or "loot" or RpgSessionController.NatureInteractableKind;

    private Func<PropPlacement, bool>? _isSealStoneAligned;
    private Action<int, Vector3, float, float>? _setStructurePose;

    private bool IsSealStoneAligned(PropPlacement prop) => _rpg?.IsSealStoneAligned(prop) == true;

    private void DrawDecalsPass(RenderContext ctx)
    {
        _world.Scenery.Shadows.Draw(_camera, ctx.Lighting);
        _feedback.QueueGroundDecals(_billboards, _camera, ctx.InterpolationAlpha, _rpg?.Actors.All);
        _combatFeedback?.QueueBossPoisonTrails(_billboards, _shadowTex, _camera, _rpg, GroundHeightSampler);
        var pos = _player.GetInterpolatedPosition(ctx.InterpolationAlpha);
        float jumpHeight = _player.GetInterpolatedJumpHeight(ctx.InterpolationAlpha);
        float airNorm = Math.Clamp(jumpHeight / MathF.Max(0.25f, _player.Tuning.JumpHeightMeters), 0f, 1f);
        float shadowScale = MathHelper.Lerp(1f, 0.70f, airNorm);
        float shadowAlpha = MathHelper.Lerp(0.55f, 0.30f, airNorm);
        _billboards.AddGroundDecal(_shadowTex, pos + Vector3.Up * 0.04f, 0.65f * shadowScale, 0.55f * shadowScale, Color.Black * shadowAlpha, _camera);
        _billboards.AddGroundDecal(_shadowTex, _aimWorldPoint + Vector3.Up * 0.05f, 0.35f, 0.35f, new Color(220, 180, 95) * 0.45f, _camera);
        if (_moveDestination is { } moveDest)
        {
            float pulseScale = 0.48f + 0.14f * MathF.Sin(_moveClickPulse * 7f);
            _billboards.AddGroundDecal(_shadowTex, moveDest + Vector3.Up * 0.06f, pulseScale, pulseScale, new Color(122, 224, 152) * 0.65f, _camera);
        }

        if (_rpg is not null)
        {
            foreach (var item in _rpg.Interactables)
            {
                if (_structureInteractables.Contains(item.Id))
                {
                    // Contact shadow under the 3D structure (the campfire's warm light pool comes from CampfireVfx).
                    _billboards.AddGroundDecal(_shadowTex, item.Position + Vector3.Up * 0.04f, 0.95f, 0.85f, Color.Black * 0.4f, _camera);
                    continue;
                }
                if (IsDrawnElsewhere(item.Kind))
                    continue;
                if (_npcViews.ContainsKey(item.Id))
                    _billboards.AddGroundDecal(_shadowTex, item.Position + Vector3.Up * 0.04f, 0.65f, 0.55f, Color.Black * 0.55f, _camera);
                else
                    _billboards.AddGroundDecal(_shadowTex, item.Position + Vector3.Up * 0.04f, 0.7f, 0.6f, item.PlaceholderColor * 0.45f, _camera);
            }
            for (int i = 0; i < _rpg.Enemies.Count; i++)
            {
                var e = _rpg.Enemies[i];
                if (e.Actor.Health is { IsAlive: true })
                    _billboards.AddGroundDecal(_shadowTex, e.Actor.GetInterpolatedPosition(ctx.InterpolationAlpha) + Vector3.Up * 0.04f,
                        0.6f, 0.5f, new Color(180, 35, 35) * 0.50f, _camera);
            }

            if (_fauna is not null && _faunaView is not null)
                _faunaView.QueueShadows(_billboards, _camera, _fauna.Animals, GroundHeightSampler, _shadowTex);

            // Pulsing amber-crimson ground marker on the locked/marked target (ranged kiting target).
            if (_rpg.GetMarkedTarget() is { } markedTarget)
            {
                float pulse = 0.92f + 0.12f * MathF.Sin((float)_rpg.PlayedSeconds * 6.5f);
                float baseDiameter = MathF.Max(1.35f, markedTarget.RadiusMeters * 2.6f) * pulse;
                Vector3 markedAt = markedTarget.GetInterpolatedPosition(ctx.InterpolationAlpha);
                _billboards.AddGroundDecal(_shadowTex, markedAt + Vector3.Up * 0.055f,
                    baseDiameter, baseDiameter * 0.88f, new Color(242, 76, 48) * 0.62f, _camera);
                _billboards.AddGroundDecal(_shadowTex, markedAt + Vector3.Up * 0.065f,
                    baseDiameter * 0.62f, baseDiameter * 0.54f, new Color(252, 214, 112) * 0.72f, _camera);
            }

            float rangedAttackRange = _getSettings().ShowRangedAttackIndicator
                ? _rpg.GetRangedBasicAttackRangeMeters()
                : 0f;
            if (rangedAttackRange > 0f)
            {
                Vector3 aimPoint = _rpg.GetMarkedTarget()?.GetInterpolatedPosition(ctx.InterpolationAlpha) ?? _aimWorldPoint;
                Vector3 direction = aimPoint - pos;
                direction.Y = 0f;
                if (direction.LengthSquared() > 1e-4f)
                    direction.Normalize();
                else
                    direction = _rpg.PlayerActor.Forward;

                Vector3 lineMidpoint = pos + direction * (rangedAttackRange * 0.5f);
                lineMidpoint.Y = _terrain.GetHeight(lineMidpoint.X, lineMidpoint.Z);
                float lineRotation = MathF.Atan2(-direction.X, direction.Z);
                _billboards.AddTerrainGroundDecal(
                    _aimLaneTex,
                    lineMidpoint,
                    0.065f,
                    rangedAttackRange * 0.5f,
                    TargetingPreviewStyle.Path,
                    _camera,
                    GroundHeightSampler,
                    liftY: 0.11f,
                    rotation: lineRotation,
                    gridCols: 2,
                    gridRows: 24);
            }
        }

        _combatFeedback?.QueueEnemyAttackTelegraphs(_billboards, _aimRingTex, _aimLaneTex, _camera, _rpg, GroundHeightSampler,
            ctx.InterpolationAlpha);
        QueueHeldSkillAimTelegraph(pos);
        _spriteProps?.QueueDecals(_billboards, _camera, _pickupVisible ??= IsPickupVisible);
        // Every billboard pass flushes both lists it may have filled (R8-08): additive ground decals (burst vortex) are
        // drawn here with their crack, not after the water.
        _billboards.FlushAlpha();
        _billboards.FlushAdditive();
        _feedback.DrawSkillSurfaceGround(_camera);
    }

    /// <summary>
    /// Projects the live terrain-conforming ground aiming preview (AoE circle, directional lane, dash landing zone,
    /// or range ring) while the player holds a skill key or Right Mouse Button in Smart Cast ("hold_to_aim") mode.
    /// </summary>
    private void QueueHeldSkillAimTelegraph(Vector3 playerPos)
    {
        if (_aimingSkillSlot < 0 || _rpg is null || _gameData is null)
            return;

        if (!_rpg.CanCastHotbarSlot(_aimingSkillSlot, out var skill) || skill is null ||
            !_rpg.AbilityCaster.TryGetCastDefinition(skill.Id, out var definition))
            return;

        // Same typed definition, tuning and blocker clamps as the real cast, so the indicator matches the impact.
        var caster = _rpg.AbilityCaster;
        var tuning = caster.Tuning;
        var passives = caster.GetPassives(_rpg.PlayerActor, skill.Id);
        string behavior = definition.BehaviorKey;
        float pulse = TargetingPreviewStyle.Pulse((float)_rpg.PlayedSeconds);
        Func<float, float, float> groundY = GroundHeightSampler;

        Vector3 dir = _aimWorldPoint - playerPos;
        dir.Y = 0f;
        if (dir.LengthSquared() > 1e-4f)
            dir.Normalize();
        else
            dir = _rpg.PlayerActor.Forward;
        float laneRotation = MathF.Atan2(-dir.X, dir.Z);

        switch (behavior)
        {
            case "area_slam":
            case "ground_zone":
            {
                float radius = skill.AreaRadiusMeters * passives.AreaMult;
                float maxRange = skill.RangeMeters * passives.RangeMult;
                Vector3 center = caster.ResolveImpactPoint(playerPos, _aimWorldPoint, maxRange, groundY);

                if (maxRange > 0f)
                {
                    // Outer range ring hugs the terrain so the full max-distance boundary stays visible on slopes.
                    _billboards.AddTerrainGroundDecal(_aimRingTex, playerPos, maxRange, maxRange, TargetingPreviewStyle.RangeBoundary, _camera, groundY, liftY: 0.11f, gridCols: 12, gridRows: 12);
                }

                _billboards.AddTerrainGroundDecal(_aimRingTex, center, radius, radius, TargetingPreviewStyle.Destination * pulse, _camera, groundY, liftY: 0.14f, gridCols: 10, gridRows: 10);
                _billboards.AddGroundDecal(_shadowTex, center + Vector3.Up * 0.15f, 0.36f, 0.36f, TargetingPreviewStyle.Destination, _camera);
                break;
            }
            case "line_fissure":
            {
                float maxRange = skill.RangeMeters * passives.RangeMult;
                float aimedLength = AbilityTargeting.ResolveRelativeRange(playerPos, _aimWorldPoint, tuning.MinLineRangeMeters, maxRange);
                float length = caster.ResolveStrikeReach(playerPos, dir, aimedLength);
                float halfWidth = definition.Parameters is LineFissureParameters line
                    ? line.HalfWidthMeters * passives.AreaMult
                    : 0f;
                Vector3 mid = playerPos + dir * (length * 0.5f);
                mid.Y = groundY(mid.X, mid.Z);
                Vector3 tip = playerPos + dir * length;
                tip.Y = groundY(tip.X, tip.Z);

                _billboards.AddTerrainGroundDecal(_aimRingTex, playerPos, maxRange, maxRange, TargetingPreviewStyle.RangeBoundary, _camera, groundY, liftY: 0.11f, gridCols: 12, gridRows: 12);
                _billboards.AddTerrainGroundDecal(_aimLaneTex, mid, halfWidth, length * 0.5f, TargetingPreviewStyle.Path * pulse, _camera, groundY, liftY: 0.14f, rotation: laneRotation, gridCols: 4, gridRows: 10);
                _billboards.AddGroundDecal(_shadowTex, tip + Vector3.Up * 0.15f, 0.38f, 0.38f, TargetingPreviewStyle.Destination, _camera);
                break;
            }
            case "projectile":
            {
                float maxRange = skill.RangeMeters * passives.RangeMult;
                float previewRange = caster.ResolveStrikeReach(playerPos, dir,
                    AbilityTargeting.ResolveRelativeRange(playerPos, _aimWorldPoint, tuning.MinLineRangeMeters, maxRange));
                const float halfWidth = 0.52f;
                Vector3 mid = playerPos + dir * (previewRange * 0.5f);
                mid.Y = groundY(mid.X, mid.Z);
                Vector3 tip = playerPos + dir * previewRange;
                tip.Y = groundY(tip.X, tip.Z);

                _billboards.AddTerrainGroundDecal(_aimRingTex, playerPos, maxRange, maxRange, TargetingPreviewStyle.RangeBoundary, _camera, groundY, liftY: 0.11f, gridCols: 12, gridRows: 12);
                _billboards.AddTerrainGroundDecal(_aimLaneTex, mid, halfWidth, previewRange * 0.5f, TargetingPreviewStyle.Path * pulse, _camera, groundY, liftY: 0.14f, rotation: laneRotation, gridCols: 3, gridRows: 10);
                _billboards.AddGroundDecal(_shadowTex, tip + Vector3.Up * 0.15f, 0.34f, 0.34f, TargetingPreviewStyle.Destination, _camera);
                break;
            }
            case "dash_strike":
            {
                float maxDist = skill.RangeMeters * passives.RangeMult + passives.BonusDashRangeMeters;
                float dist = AbilityTargeting.ResolveRelativeRange(playerPos, _aimWorldPoint, tuning.MinDashDistanceMeters, maxDist);
                float hitRadius = skill.AreaRadiusMeters * passives.AreaMult;
                Vector3 mid = playerPos + dir * (dist * 0.5f);
                mid.Y = groundY(mid.X, mid.Z);
                Vector3 landing = playerPos + dir * dist;
                landing.Y = groundY(landing.X, landing.Z);

                _billboards.AddTerrainGroundDecal(_aimRingTex, playerPos, maxDist, maxDist, TargetingPreviewStyle.RangeBoundary, _camera, groundY, liftY: 0.11f, gridCols: 12, gridRows: 12);
                _billboards.AddTerrainGroundDecal(_aimLaneTex, mid, 0.55f, dist * 0.5f, TargetingPreviewStyle.Path * pulse, _camera, groundY, liftY: 0.13f, rotation: laneRotation, gridCols: 3, gridRows: 8);
                _billboards.AddTerrainGroundDecal(_aimRingTex, landing, hitRadius, hitRadius, TargetingPreviewStyle.Destination * pulse, _camera, groundY, liftY: 0.145f, gridCols: 8, gridRows: 8);
                break;
            }
            case "mark_target":
            {
                float range = skill.RangeMeters * passives.RangeMult;
                _billboards.AddTerrainGroundDecal(_aimRingTex, playerPos, range, range, TargetingPreviewStyle.RangeBoundary, _camera, groundY, liftY: 0.12f, gridCols: 12, gridRows: 12);
                if (AbilityTargeting.FindBestMarkTarget(_rpg.PlayerActor, _rpg.Actors, range, _aimWorldPoint, caster.CanStrikeQuery) is { } bestTarget)
                {
                    float r = MathF.Max(0.95f, bestTarget.RadiusMeters * 1.85f);
                    _billboards.AddTerrainGroundDecal(_aimRingTex, bestTarget.Position, r, r, TargetingPreviewStyle.Destination * pulse, _camera, groundY, liftY: 0.145f, gridCols: 6, gridRows: 6);
                }
                break;
            }
            default:
            {
                float radius = MathF.Max(1.5f, skill.AreaRadiusMeters * passives.AreaMult);
                _billboards.AddTerrainGroundDecal(_aimRingTex, playerPos, radius, radius, TargetingPreviewStyle.Destination * pulse, _camera, groundY, liftY: 0.13f, gridCols: 10, gridRows: 10);
                break;
            }
        }
    }

    // Created once: passing the method group every frame would allocate a delegate per call (R7-15).
    private Func<PickupPlacement, bool>? _pickupVisible;
    private Func<string, string?>? _propVariantOverride;
    private Func<float, float, float>? _groundHeightSampler;

    /// <summary>Terrain height at (x, z), as one cached delegate for the decal and telegraph builders.</summary>
    private Func<float, float, float> GroundHeightSampler => _groundHeightSampler ??= _terrain.GetHeight;

    /// <summary>A map pickup is drawn only while it is on the ground (taken, regrowing or out of its mission: hidden).</summary>
    private bool IsPickupVisible(PickupPlacement pickup) =>
        _rpg is null || _rpg.Collectibles.IsAvailable(pickup, _rpg.MissionStatusOf);

    /// <summary>A pickup glows when its item is a quest item or the pickup belongs to a mission.</summary>
    private bool IsQuestPickup(PickupPlacement pickup) =>
        pickup.MissionId is not null ||
        (_gameData?.Items.TryGetValue(pickup.ItemId, out var item) == true &&
         string.Equals(item.ItemType, "quest", StringComparison.Ordinal));

    private string? ResolvePropVariant(string propName) =>
        _rpg?.GetDestructiblePropVariant(propName);

    /// <summary>The scene's clock at <paramref name="startHour"/>, with the travel speed of mission periods from the data (V103).</summary>
    private TimeOfDay CreateTimeOfDay(float startHour)
    {
        var clock = new TimeOfDay(startHour);
        if (_gameData is not null)
            clock.LocalBlendHoursPerSecond = _gameData.GetConstant(BalanceKeys.TimeOfDayLocalBlendHoursPerSecond);
        return clock;
    }

    /// <summary>
    /// A mission period change (V03, V103): the hours and the rule live in Core (TimeOfDayPeriods, MissionClock); the
    /// world clock is untouched and only this player's view and encounter rules follow it. In DEBUG,
    /// AMAZONIA_DEBUG_TOD=&lt;hour&gt; wins over mission periods so visual captures can show any hour.
    /// </summary>
    private void ApplyForcedTimeOfDay(in TimeOfDayRequest request)
    {
#if DEBUG
        if (float.TryParse(Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_TOD"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
            return;
#endif
        _timeOfDay.Apply(request);
    }

#if DEBUG
    private TimeOfDayPeriods? _debugPeriods;

    /// <summary>
    /// Debug showcases jump to a named period. The jump leaves any mission period as it is (TimeOfDay.SetHour), so an
    /// active mission period is not silently ended while MissionClock still believes it is imposed.
    /// </summary>
    private void ApplyForcedTimeOfDay(string period)
    {
        if (_gameData is null)
            return;
        _debugPeriods ??= TimeOfDayPeriods.FromBalance(_gameData);
        _timeOfDay.SetHour(_debugPeriods.HourOf(period));
    }
#endif

    private void DrawSpritesCutoutPass(RenderContext ctx)
    {
        var pos = _player.GetInterpolatedVisualPosition(ctx.InterpolationAlpha);
        var lightTint = new Color(ctx.Lighting.SpriteTint);
        bool playerFlashing = _rpg is not null && _feedback.GetHitFlash(_rpg.PlayerActor.Id) > 0f;
        float playerStealthOpacity = _rpg is not null && _rpg.PlayerIsInvisible ? 0.36f
            : _rpg is not null && _rpg.PlayerIsInCover ? 0.68f
            : 1.0f;
        bool playerTranslucent = playerStealthOpacity < 0.99f;

        if (_playerView is { VisibleLayers.Count: > 0 })
        {
            var tint = (playerFlashing ? Color.White : lightTint) * playerStealthOpacity;
            var layers = _playerView.VisibleLayers;
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i];
                _billboards.AddTiltedActorSprite(
                    layer.Texture,
                    layer.SourceRectangle,
                    feetWorldPos: pos,
                    widthMeters: layer.WidthMeters,
                    heightMeters: layer.HeightMeters,
                    tint: tint,
                    cam: _camera,
                    flipX: _playerView.FlipX,
                    translucent: playerTranslucent,
                    layerIndex: i);
            }
        }
        else
        {
            // Placeholder when the protagonist spritesheet is missing
            _billboards.AddTiltedActorSprite(
                _actorTex,
                src: null,
                feetWorldPos: pos,
                widthMeters: 1.15f,
                heightMeters: KinematicController.DefaultHeightMeters,
                tint: (playerFlashing ? Color.White : lightTint) * playerStealthOpacity,
                cam: _camera,
                flipX: MathF.Sin(_player.YawRadians) < -0.1f,
                translucent: playerTranslucent);
        }

        // Spritesheet scenery and pickups (D28), lit like the actors.
        _spriteProps?.QueueSprites(
            _billboards,
            _camera,
            lightTint,
            _pickupVisible ??= IsPickupVisible,
            _propVariantOverride ??= ResolvePropVariant);

        // Interactable & enemy placeholders (swapped seamlessly for spritesheets when art arrives — D2)
        if (_rpg is not null)
        {
            foreach (var item in _rpg.Interactables)
            {
                if (IsDrawnElsewhere(item.Kind))
                    continue;
                if (_npcViews.TryGetValue(item.Id, out var npcView) && npcView.HasFrame)
                {
                    _billboards.AddTiltedActorSprite(
                        npcView.Texture,
                        npcView.SourceRectangle,
                        feetWorldPos: item.Position,
                        widthMeters: npcView.WidthMeters,
                        heightMeters: npcView.HeightMeters,
                        tint: lightTint,
                        cam: _camera,
                        flipX: npcView.FlipX,
                        translucent: false);
                    continue;
                }

                // A seal stone is already drawn by SpriteProps: only its ground disc marks it, never a standing figure.
                if (_structureInteractables.Contains(item.Id) || item.Kind == "seal_stone")
                    continue;

                float h = item.Kind == "campfire" ? 1.0f : 1.75f;
                _billboards.AddTiltedActorSprite(
                    _actorTex,
                    src: null,
                    feetWorldPos: item.Position,
                    widthMeters: 1.05f,
                    heightMeters: h,
                    tint: item.PlaceholderColor,
                    cam: _camera,
                    flipX: false,
                    translucent: false);
            }

            if (_rpg.ActiveEscort is { } escort)
            {
                Vector3 escortAt = escort.Actor.GetInterpolatedPosition(ctx.InterpolationAlpha);
                _billboards.AddGroundDecal(_shadowTex, escortAt + Vector3.Up * 0.06f, 0.72f, 0.65f, new Color(92, 236, 146) * 0.55f, _camera);
                if (_escortView is { HasFrame: true } escortView)
                {
                    _billboards.AddTiltedActorSprite(escortView.Texture, escortView.SourceRectangle, escortAt,
                        escortView.WidthMeters, escortView.HeightMeters, lightTint, _camera, flipX: escortView.FlipX, translucent: false);
                }
                else if (escort.Actor.Health is { IsAlive: true })
                {
                    _billboards.AddTiltedActorSprite(_actorTex, null, escortAt, 1.0f, 1.68f,
                        new Color(132, 226, 152), _camera, flipX: false, translucent: false);
                }
            }

            if (_fauna is not null && _faunaView is not null)
                _faunaView.Queue(_billboards, _camera, _fauna.Animals, GroundHeightSampler, lightTint);

            for (int i = 0; i < _rpg.Enemies.Count; i++)
            {
                var e = _rpg.Enemies[i];
                Vector3 enemyAt = e.Actor.GetInterpolatedPosition(ctx.InterpolationAlpha);
                bool enemyFlashing = _feedback.GetHitFlash(e.Actor.Id) > 0f;
                if (_enemyViews.TryGetValue(e.Actor.Id, out var enemyView) && enemyView.HasFrame)
                {
                    enemyView.KeepsCorpse = _rpg.IsBossBody(e.Actor.Id);
                    if (!enemyView.IsVisible)
                        continue;
                    float opacity = enemyView.Opacity; // the corpse fades out after the death animation
                    _billboards.AddTiltedActorSprite(
                        enemyView.Texture,
                        enemyView.SourceRectangle,
                        feetWorldPos: enemyAt + enemyView.VisualOffsetMeters,
                        widthMeters: enemyView.WidthMeters * enemyView.ScaleX,
                        heightMeters: enemyView.HeightMeters * enemyView.ScaleY,
                        tint: enemyView.ComputeTint(lightTint, enemyFlashing),
                        cam: _camera,
                        flipX: enemyView.FlipX,
                        translucent: opacity < 1f);
                    continue;
                }

                if (e.Actor.Health is not { IsAlive: true })
                {
                    // A boss without art yet still leaves a body: a dark shape on the ground (V102).
                    if (_rpg.IsBossBody(e.Actor.Id))
                        _billboards.AddGroundDecal(_shadowTex, enemyAt + Vector3.Up * 0.07f, 1.4f, 0.9f, Color.Black * 0.85f, _camera);
                    continue;
                }
                Color fallbackTint = enemyFlashing ? Color.White
                    : e.Actor.StatusEffects.Has(StatusEffectKind.Shocked) ? new Color(145, 245, 255)
                    : e.Actor.StatusEffects.Has(StatusEffectKind.Slow) ? new Color(86, 178, 192)
                    : new Color(210, 72, 72);
                float placeholderHeight = e.Definition.IsBoss
                    ? string.Equals(e.Definition.Archetype, "mini_boss", StringComparison.Ordinal) ? 3.5f : 8f
                    : 1.7f;
                float placeholderWidth = placeholderHeight > 2f ? placeholderHeight * 0.44f : 1.1f;
                _billboards.AddTiltedActorSprite(
                    _actorTex,
                    src: null,
                    feetWorldPos: enemyAt,
                    widthMeters: placeholderWidth,
                    heightMeters: placeholderHeight,
                    tint: fallbackTint,
                    cam: _camera,
                    flipX: MathF.Sin(e.Actor.YawRadians) < -0.1f,
                    translucent: false);
            }
        }

        _billboards.FlushCutout();
    }

    private void DrawWaterPass(RenderContext ctx)
    {
        // The full-screen copy is only made when some water is on screen (W8 review N4).
        var refraction = _waterRenderer.RefractionEnabled && WaterRenderer.AnyVisible(_world.WaterMeshes, _camera)
            ? ctx.SceneTarget?.CopyForSampling(ctx.SpriteBatch)
            : null;
        _waterRenderer.DrawWater(
            _world.WaterMeshes,
            _camera,
            ctx.Lighting,
            _waterSim,
            refraction,
            _world.WorldTime,
            _season.WaterLevelOffsetMetres,
            _season.MaxWaterOffsetMetres,
            _season.RainIntensity);
    }

    private void DrawPostProcessPass(RenderContext ctx)
    {
        // The pipeline has already resolved the scene target to the backbuffer before this pass (RenderPipeline).
    }

    private void DrawTransparentPass(RenderContext ctx)
    {
        // Alpha particles of every category, falling leaves included (R8-01: they used to be queued into a list the
        // additive pass never flushed).
        _feedback.QueueParticles(_billboards, _camera, ctx.InterpolationAlpha, _rpg?.PlayerProjectiles, _rpg?.Actors.All);
        if (_rpg is not null)
        {
            // The projectile's hit body (V8 N1): a ring as wide as the simulation's hit radius around the bright core,
            // so a spit that visibly misses really misses.
            float hitDiameter = _rpg.EnemyProjectileHitRadiusMeters * 2f;
            var projectiles = _rpg.Projectiles;
            for (int i = 0; i < projectiles.Count; i++)
            {
                var proj = projectiles[i];
                Vector3 at = proj.GetInterpolatedPosition(ctx.InterpolationAlpha);
                if (proj.IsMistBolt)
                {
                    _billboards.AddBillboard(_aimRingTex, null, at, hitDiameter, hitDiameter, new Color(72, 118, 224) * 0.9f, _camera);
                    _billboards.AddBillboard(_shadowTex, null, at, hitDiameter, hitDiameter, new Color(72, 118, 224) * 0.6f, _camera);
                    _billboards.AddBillboard(_shadowTex, null, at, 0.34f, 0.34f, new Color(172, 248, 255) * 0.98f, _camera);
                }
                else
                {
                    if (proj.IsToxicSap)
                    {
                        _billboards.AddBillboard(_aimRingTex, null, at, hitDiameter, hitDiameter, new Color(120, 190, 54) * 0.9f, _camera);
                        _feedback.QueueToxicSap(_billboards, _camera, at);
                    }
                    else
                    {
                        _billboards.AddBillboard(_aimRingTex, null, at, hitDiameter, hitDiameter, new Color(120, 190, 54) * 0.9f, _camera);
                        _billboards.AddBillboard(_shadowTex, null, at, hitDiameter, hitDiameter, new Color(40, 72, 22) * 0.6f, _camera);
                        _billboards.AddBillboard(_shadowTex, null, at, 0.28f, 0.28f, new Color(172, 236, 72) * 0.98f, _camera);
                    }
                }
            }
        }
        _billboards.FlushAlpha();
        _billboards.FlushAdditive();
    }

    private void DrawCustomEffectsPass(RenderContext ctx)
    {
        _feedback.DrawSkillSurfaceVolumetric(_camera);
    }

    private void DrawAdditivePass(RenderContext ctx)
    {
        _feedback.QueueFireflies(_billboards, _camera, _firefliesVfx.Swarm);
        _questPickupGlow?.Queue(_billboards, _shadowTex, _camera, _pickupVisible ??= IsPickupVisible);
        if (_rpg is not null)
        {
            var interactables = _rpg.Interactables;
            for (int i = 0; i < interactables.Count; i++)
            {
                var item = interactables[i];
                if (item.Kind == "clue" && _rpg.IsClueHighlighted(item.Id))
                    _fearTraceGlow.Queue(_billboards, _shadowTex, _camera, item.Position);
            }
        }
        _sealStones.Queue(_billboards, _shadowTex, _camera);
        if (_rpg is not null)
        {
            // A body with loot glows until the last item is taken (V102).
            float pulse = 0.82f + 0.18f * MathF.Sin((float)_rpg.PlayedSeconds * 4f);
            for (int i = 0; i < _rpg.Enemies.Count; i++)
            {
                var body = _rpg.Enemies[i].Actor;
                if (!_rpg.HasBossLoot(body.Id))
                    continue;
                _billboards.AddGroundDecal(_shadowTex, body.Position + Vector3.Up * 0.08f, 1.9f * pulse, 1.9f * pulse,
                    new Color(255, 196, 80) * 0.85f, _camera, additive: true);
                _billboards.AddBillboard(_shadowTex, null, body.Position + Vector3.Up * 0.6f, 2.0f * pulse, 2.0f * pulse,
                    new Color(255, 210, 110) * 0.55f, _camera, additive: true, throughGeometry: true);
            }
        }
        _feedback.QueueAdditiveParticles(_billboards, _camera, _timeOfDay.NightFactor, ctx.InterpolationAlpha,
            _rpg?.PlayerProjectiles, _rpg?.Actors.All);
        _billboards.FlushAlpha();
        _billboards.FlushAdditive();
    }

    private void DrawHudPass(RenderContext ctx)
    {
        if (_rpg is not null && _hud is not null)
        {
            _hud.Draw(
                ctx,
                _rpg,
                _timeOfDay,
                _paused,
                _pauseSelectedIndex,
                _combatFeedback,
                _camera,
                _virtualCursor,
                showNpcNames: _getSettings().ShowNpcNames,
                npcViews: _npcViews,
                characterPreview: _rpg.ActiveModal == RpgModalKind.ClassSelection ? _totemPreviewView : _bagPreviewView,
                aimingHotbarSlot: _aimingSkillSlot,
                input: _lastInputFrame,
                season: _season,
                enemyViews: _enemyViews,
                aimWorldPoint: _aimWorldPoint);
            return;
        }

        var sb = ctx.SpriteBatch;
        var display = ctx.Display;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, null, null, display.UiTransform);
        string zoneName = _text.Get("ui.zone.master_clearing");
        _font.Draw(sb, $"{zoneName} - {_timeOfDay.FormattedTime}", new Vector2(20f, 16f), new Color(236, 224, 192), 0.72f);
        sb.End();
    }

    private sealed class DelegateRenderable(RenderPass pass, Action<RenderContext> draw) : IRenderable
    {
        public RenderPass Pass { get; } = pass;
        public void Draw(RenderContext context) => draw(context);
    }
}
