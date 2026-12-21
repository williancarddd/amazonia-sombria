using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.Movement;

/// <summary>
/// Data-driven movement tuning loaded from <c>balance_constants</c> (dodge, directional leap arc, sprint, slopes).
/// </summary>
public readonly record struct KinematicTuning(
    float DodgeDistanceMeters,
    float DodgeDurationSeconds,
    float DodgeIFramesSeconds,
    float DodgeCooldownSeconds,
    float JumpDistanceMeters,
    float JumpHeightMeters,
    float JumpDurationSeconds,
    float JumpCooldownSeconds,
    float SprintMultiplier = KinematicController.DefaultSprintMultiplier,
    float SteepSlideSpeedMps = KinematicController.DefaultSteepSlideSpeedMps,
    float UphillMinSpeedMultiplier = KinematicController.DefaultUphillMinSpeedMultiplier)
{
    public const string SprintMultiplierKey = "player_sprint_mult";
    public const string SteepSlideSpeedKey = "steep_slope_slide_speed_mps";
    public const string UphillMinSpeedKey = "uphill_min_speed_mult";

    /// <summary>
    /// No-database fallback for tests and tools; the game always reads <see cref="FromBalance"/>. A Core test keeps it
    /// equal to <see cref="FromBalance"/> over the seed, so it can never drift from <c>balance_constants</c>.
    /// </summary>
    public static KinematicTuning Default { get; } = new(
        DodgeDistanceMeters: KinematicController.DefaultDodgeDistanceMeters,
        DodgeDurationSeconds: KinematicController.DefaultDodgeDurationSeconds,
        DodgeIFramesSeconds: KinematicController.DefaultDodgeIFramesSeconds,
        DodgeCooldownSeconds: KinematicController.DefaultDodgeCooldownSeconds,
        JumpDistanceMeters: KinematicController.DefaultJumpDistanceMeters,
        JumpHeightMeters: KinematicController.DefaultJumpHeightMeters,
        JumpDurationSeconds: KinematicController.DefaultJumpDurationSeconds,
        JumpCooldownSeconds: KinematicController.DefaultJumpCooldownSeconds);

    /// <summary>Reads every movement number from <c>balance_constants</c>; a missing row fails fast.</summary>
    public static KinematicTuning FromBalance(IReadOnlyDictionary<string, BalanceConstantDefinition> balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        float Get(string key) => balance.TryGetValue(key, out var def)
            ? def.Value
            : throw new KeyNotFoundException($"Missing balance constant '{key}' in game_data.db.");

        return new KinematicTuning(
            DodgeDistanceMeters: MathF.Max(0.5f, Get("dodge_distance_m")),
            DodgeDurationSeconds: MathF.Max(0.05f, Get("dodge_duration_s")),
            DodgeIFramesSeconds: MathF.Max(0f, Get("dodge_iframes_s")),
            DodgeCooldownSeconds: MathF.Max(0f, Get("dodge_cooldown_s")),
            JumpDistanceMeters: MathF.Max(0f, Get("jump_distance_m")),
            JumpHeightMeters: MathF.Max(0.25f, Get("jump_height_m")),
            JumpDurationSeconds: MathF.Max(0.10f, Get("jump_duration_s")),
            JumpCooldownSeconds: MathF.Max(0f, Get("jump_cooldown_s")),
            SprintMultiplier: MathF.Max(1f, Get(SprintMultiplierKey)),
            SteepSlideSpeedMps: MathF.Max(0f, Get(SteepSlideSpeedKey)),
            UphillMinSpeedMultiplier: Math.Clamp(Get(UphillMinSpeedKey), 0f, 1f));
    }
}

/// <summary>
/// 2.5D kinematic actor movement (XZ plane + terrain height + parabolic leap arc, D32).
/// Handles running, dodge/dash with invulnerability frames, directional Diablo-style leap arcs,
/// slope hysteresis, and obstacle sliding.
/// </summary>
public sealed class KinematicController
{
    public const float DefaultMoveSpeedMps = 6.0f;
    public const float DefaultSprintMultiplier = 1.45f;
    public const float DefaultSteepSlideSpeedMps = 4.5f;
    public const float DefaultUphillMinSpeedMultiplier = 0.35f;
    public const float DefaultDodgeDistanceMeters = 4.0f;
    public const float DefaultDodgeDurationSeconds = 0.30f;
    public const float DefaultDodgeIFramesSeconds = 0.20f;
    public const float DefaultDodgeCooldownSeconds = 1.05f;
    public const float DefaultJumpDistanceMeters = 3.5f;
    public const float DefaultJumpHeightMeters = 1.65f;
    public const float DefaultJumpDurationSeconds = 0.48f;
    public const float DefaultJumpCooldownSeconds = 1.00f;
    public const float DefaultRadiusMeters = 0.42f;
    public const float DefaultHeightMeters = 1.75f;

    private const int CollisionIterations = 4;
    private const float MaxVerticalStepMeters = 0.65f;
    private const float MaxStepSlopeRatio = 1.15f;
    public const float MaxStepUpMeters = 0.55f;
    public const float JumpLandClearanceMeters = 0.22f;

    /// <summary>Safety-net margin every actor keeps inside the terrain domain (§8.7 step 7).</summary>
    public const float WorldMarginMeters = 2f;
    private const float SteepEscapeProbeNearMeters = 1.0f;
    private const float SteepEscapeProbeFarMeters = 2.5f;
    private static readonly float[] DownhillProbeDistances = [0.5f, 1.1f, 1.8f];

    // Precomputed deflection angles for tangential sliding along diagonal shorelines and angled bridge railings (zero allocations).
    private static readonly (float Cos, float Sin)[] SlideFan =
    [
        (MathF.Cos(MathHelper.ToRadians(15f)), MathF.Sin(MathHelper.ToRadians(15f))),
        (MathF.Cos(MathHelper.ToRadians(-15f)), MathF.Sin(MathHelper.ToRadians(-15f))),
        (MathF.Cos(MathHelper.ToRadians(30f)), MathF.Sin(MathHelper.ToRadians(30f))),
        (MathF.Cos(MathHelper.ToRadians(-30f)), MathF.Sin(MathHelper.ToRadians(-30f))),
        (MathF.Cos(MathHelper.ToRadians(45f)), MathF.Sin(MathHelper.ToRadians(45f))),
        (MathF.Cos(MathHelper.ToRadians(-45f)), MathF.Sin(MathHelper.ToRadians(-45f))),
        (MathF.Cos(MathHelper.ToRadians(60f)), MathF.Sin(MathHelper.ToRadians(60f))),
        (MathF.Cos(MathHelper.ToRadians(-60f)), MathF.Sin(MathHelper.ToRadians(-60f))),
        (MathF.Cos(MathHelper.ToRadians(75f)), MathF.Sin(MathHelper.ToRadians(75f))),
        (MathF.Cos(MathHelper.ToRadians(-75f)), MathF.Sin(MathHelper.ToRadians(-75f))),
    ];

    private readonly ITerrainQuery _terrain;
    private readonly ISpatialQuery _spatial;
    private readonly SurfaceSpeedProfile _surfaceSpeed;
    private readonly KinematicTuning _tuning;

    public Vector3 Position { get; private set; }
    public Vector3 PreviousPosition { get; private set; }
    public Vector3 Velocity { get; private set; }
    public float YawRadians { get; private set; }
    public float PreviousYawRadians { get; private set; }
    public float RadiusMeters { get; }
    public float HeightMeters { get; }
    public KinematicTuning Tuning => _tuning;

    /// <summary>Footing multiplier of the ground under the actor right now, for HUD and diagnostics.</summary>
    public float SurfaceSpeedMultiplier { get; private set; } = 1f;

    public bool IsOnSteepSlope { get; private set; }
    public bool IsDodging => _dodgeRemaining > 0f;
    public bool IsJumping => _jumpRemaining > 0f;
    public bool JustLanded { get; private set; }
    public bool IsInvulnerable => _invulnerableRemaining > 0f;
    public float JumpHeightMeters { get; private set; }
    public float PreviousJumpHeightMeters { get; private set; }

    /// <summary>Deep-water blocking rules from balance_constants; null disables deep-water blocking.</summary>
    public WaterWadingRules? Wading { get; set; }

    private float _dodgeRemaining;
    private float _dodgeCooldown;
    private float _invulnerableRemaining;
    private Vector2 _dodgeDirection;
    private float _jumpRemaining;
    private float _jumpTotalDuration;
    private float _jumpPeakHeight;
    private float _jumpBaseY;
    private float _jumpCooldown;
    private Vector2 _jumpDirection;

    /// <param name="surfaceSpeed">
    /// Footing per ground material. Defaults to the no-database fallback profile.
    /// </param>
    public KinematicController(
        ITerrainQuery terrain,
        ISpatialQuery spatial,
        Vector3 startPosition,
        float radiusMeters = DefaultRadiusMeters,
        float heightMeters = DefaultHeightMeters,
        SurfaceSpeedProfile? surfaceSpeed = null,
        KinematicTuning? tuning = null)
    {
        _terrain = terrain;
        _spatial = spatial;
        _surfaceSpeed = surfaceSpeed ?? SurfaceSpeedProfile.Default;
        _tuning = tuning ?? KinematicTuning.Default;
        RadiusMeters = radiusMeters;
        HeightMeters = heightMeters;
        Teleport(startPosition);
    }

    public Vector3 ApplyAbilityDisplacement(Vector3 displacement)
    {
        Position = ResolveGroundMovement(Position, Position + displacement, RadiusMeters, _terrain, _spatial, Wading);
        return Position;
    }

    public void Teleport(Vector3 position)
    {
        position.Y = _terrain.GetHeight(position.X, position.Z);
        Position = position;
        PreviousPosition = position;
        Velocity = Vector3.Zero;
        IsOnSteepSlope = false;
        _dodgeRemaining = 0f;
        _jumpRemaining = 0f;
        _jumpTotalDuration = 0f;
        _jumpPeakHeight = 0f;
        _jumpBaseY = position.Y;
        JumpHeightMeters = 0f;
        PreviousJumpHeightMeters = 0f;
        JustLanded = false;
    }

    /// <summary>Rotates the actor immediately to face a horizontal direction without translating.</summary>
    public void FaceDirection(Vector2 direction)
    {
        if (direction.LengthSquared() < 1e-6f)
            return;
        YawRadians = MathF.Atan2(direction.X, direction.Y);
    }

    public bool TryStartDodge(Vector2 direction)
    {
        if (_dodgeRemaining > 0f || _jumpRemaining > 0f || _dodgeCooldown > 0f || IsOnSteepSlope)
            return false;

        if (direction.LengthSquared() < 1e-4f)
            direction = new Vector2(MathF.Sin(YawRadians), MathF.Cos(YawRadians));
        else
            direction.Normalize();

        _dodgeDirection = direction;
        _dodgeRemaining = _tuning.DodgeDurationSeconds;
        _invulnerableRemaining = _tuning.DodgeIFramesSeconds;
        _dodgeCooldown = _tuning.DodgeCooldownSeconds;
        YawRadians = MathF.Atan2(direction.X, direction.Y);
        return true;
    }

    /// <summary>
    /// Starts a Diablo-style directional parabolic leap arc in <paramref name="direction"/>
    /// (falls back to current facing when zero). Respects all 2.5D terrain and blocker barriers.
    /// </summary>
    public bool TryStartJump(Vector2 direction)
    {
        if (_jumpRemaining > 0f || _dodgeRemaining > 0f || _jumpCooldown > 0f || IsOnSteepSlope)
            return false;

        if (direction.LengthSquared() < 1e-4f)
            direction = new Vector2(MathF.Sin(YawRadians), MathF.Cos(YawRadians));
        else
            direction.Normalize();

        _jumpDirection = direction;
        _jumpTotalDuration = _tuning.JumpDurationSeconds;
        _jumpRemaining = _jumpTotalDuration;
        _jumpPeakHeight = _tuning.JumpHeightMeters;
        _jumpBaseY = Position.Y;
        _jumpCooldown = _tuning.JumpCooldownSeconds;
        JumpHeightMeters = 0f;
        PreviousJumpHeightMeters = 0f;
        JustLanded = false;
        YawRadians = MathF.Atan2(direction.X, direction.Y);
        return true;
    }

    public void Step(float deltaSeconds, Vector2 moveIntent, bool sprint, float baseSpeedMps = DefaultMoveSpeedMps)
    {
        PreviousPosition = Position;
        PreviousYawRadians = YawRadians;
        PreviousJumpHeightMeters = JumpHeightMeters;
        JustLanded = false;

        if (_dodgeCooldown > 0f)
            _dodgeCooldown = MathF.Max(0f, _dodgeCooldown - deltaSeconds);
        if (_jumpCooldown > 0f)
            _jumpCooldown = MathF.Max(0f, _jumpCooldown - deltaSeconds);
        if (_invulnerableRemaining > 0f)
            _invulnerableRemaining = MathF.Max(0f, _invulnerableRemaining - deltaSeconds);

        var normal = _terrain.GetNormal(Position.X, Position.Z);
        if (IsOnSteepSlope)
        {
            if (SlopeRules.CanRegainFooting(normal))
                IsOnSteepSlope = false;
        }
        else if (!SlopeRules.IsWalkable(normal))
        {
            IsOnSteepSlope = true;
        }

        // If a steep bank drops directly into blocking deep water or a blocker (e.g. a steep lake shore), sliding
        // downhill would jam the actor against the barrier while uphill stripping locks them out. Clear the slide lock
        // when walkable ground is reachable uphill (a narrow shore rim), or suppress the downhill jam on a sheer cliff.
        bool downhillBlocked = IsOnSteepSlope && IsDownhillBlocked(Position, normal);
        bool canEscapeRimUphill = downhillBlocked && CanReachWalkableUphill(Position, normal);
        if (canEscapeRimUphill)
            IsOnSteepSlope = false;

        Vector2 desiredHorizontal;
        bool jumping = _jumpRemaining > 0f;
        float jumpProgress = 0f;
        float rawJumpArc = 0f;
        if (jumping)
        {
            _jumpRemaining = MathF.Max(0f, _jumpRemaining - deltaSeconds);
            jumpProgress = _jumpTotalDuration > 1e-4f
                ? Math.Clamp(1f - _jumpRemaining / _jumpTotalDuration, 0f, 1f)
                : 1f;
            // Smooth parabolic Diablo-style leap arc: 0 -> peakHeight -> 0.
            rawJumpArc = _jumpRemaining > 0f ? 4f * _jumpPeakHeight * jumpProgress * (1f - jumpProgress) : 0f;
            JumpHeightMeters = rawJumpArc;
            if (_jumpRemaining <= 0f)
                JustLanded = true;

            float leapSpeed = _tuning.JumpDistanceMeters / _jumpTotalDuration;
            desiredHorizontal = _jumpDirection * leapSpeed;
        }
        else if (_dodgeRemaining > 0f)
        {
            JumpHeightMeters = 0f;
            _dodgeRemaining = MathF.Max(0f, _dodgeRemaining - deltaSeconds);
            float dodgeSpeed = _tuning.DodgeDistanceMeters / _tuning.DodgeDurationSeconds;
            desiredHorizontal = _dodgeDirection * dodgeSpeed;
        }
        else
        {
            JumpHeightMeters = 0f;
            float intentLen = moveIntent.Length();
            if (intentLen > 1f)
                moveIntent /= intentLen;

            float speed = baseSpeedMps * (sprint ? _tuning.SprintMultiplier : 1f);

            // Footing: mud drags and a packed trail runs a little faster than loose litter; water never slows movement.
            var footing = _terrain.GetSurfaceAt(Position);
            bool inWater = footing is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater;
            SurfaceSpeedMultiplier = inWater ? 1f : _surfaceSpeed.MultiplierFor(footing);
            speed *= SurfaceSpeedMultiplier;

            if (intentLen > 1e-3f)
            {
                var moveDir = moveIntent / MathF.Min(intentLen, 1f);
                speed *= SlopeRules.UphillSpeedMultiplier(normal, moveDir, _tuning.UphillMinSpeedMultiplier);
                YawRadians = MathF.Atan2(moveDir.X, moveDir.Y);
            }

            desiredHorizontal = moveIntent * speed;
        }

        if (IsOnSteepSlope)
        {
            var downhill = new Vector2(normal.X, normal.Z);
            if (downhill.LengthSquared() > 1e-5f)
            {
                downhill.Normalize();
                // Strip any uphill component so steep cliffs remain unclimbable.
                float uphill = Vector2.Dot(desiredHorizontal, -downhill);
                if (uphill > 0f)
                    desiredHorizontal += downhill * uphill;
                // Only apply downhill slide when downhill is open; never jam the actor into deep water or a wall.
                if (!downhillBlocked)
                    desiredHorizontal += downhill * _tuning.SteepSlideSpeedMps;
            }
        }

        var next = Position + new Vector3(desiredHorizontal.X * deltaSeconds, 0f, desiredHorizontal.Y * deltaSeconds);
        float arcY = _jumpBaseY + rawJumpArc;
        float effectiveFootY = jumping ? arcY : Position.Y;

        // Resolve horizontal penetration against static AABB blockers.
        ResolveHorizontalCollisions(ref next, _spatial, RadiusMeters, HeightMeters, effectiveFootY, jumping);
        var afterInitialBlockers = next;

        // Prevent stepping uphill onto unwalkable slopes from flat ground (except when escaping a water-blocked shore rim).
        if (!IsOnSteepSlope && !canEscapeRimUphill)
        {
            var nextNormal = _terrain.GetNormal(next.X, next.Z);
            if (!SlopeRules.IsWalkable(nextNormal)
                && !(IsDownhillBlocked(next, nextNormal) && CanReachWalkableUphill(next, nextNormal)))
            {
                var downhill = new Vector2(nextNormal.X, nextNormal.Z);
                if (downhill.LengthSquared() > 1e-5f)
                {
                    downhill.Normalize();
                    var delta = new Vector2(next.X - Position.X, next.Z - Position.Z);
                    float uphill = Vector2.Dot(delta, -downhill);
                    if (uphill > 0f)
                    {
                        delta += downhill * uphill;
                        next.X = Position.X + delta.X;
                        next.Z = Position.Z + delta.Y;
                    }
                }
            }
        }

        // Deep water and sheer vertical ledges (such as elevated bridge sides) block like walls with tangential sliding.
        ResolveTerrainBarriers(ref next);

        // Re-enforce static blockers if slope or barrier sliding redirected the step.
        if (next.X != afterInitialBlockers.X || next.Z != afterInitialBlockers.Z)
        {
            var beforeReCheck = next;
            ResolveHorizontalCollisions(ref next, _spatial, RadiusMeters, HeightMeters, effectiveFootY, jumping);
            if ((next.X != beforeReCheck.X || next.Z != beforeReCheck.Z) && IsTerrainBarrier(Position, next.X, next.Z))
            {
                // Pinched between a static blocker and a water/ledge barrier: stay safely at the previous position.
                next.X = Position.X;
                next.Z = Position.Z;
            }
        }

        // Soft boundary safety net inside world terrain domain (2 m margin).
        ClampToWorld(ref next, _terrain);
        float terrainY = _terrain.GetHeight(next.X, next.Z);
        float supportY = FindWalkableSupportY(next.X, next.Z, terrainY, effectiveFootY, jumping);

        if (jumping && _jumpRemaining > 0f)
        {
            if (jumpProgress >= 0.35f && supportY > terrainY && arcY <= supportY + 0.08f)
            {
                next.Y = supportY;
                _jumpRemaining = 0f;
                JumpHeightMeters = 0f;
                JustLanded = true;
            }
            else
            {
                next.Y = terrainY;
                JumpHeightMeters = MathF.Max(0f, arcY - terrainY);
            }
        }
        else
        {
            next.Y = supportY;
        }

        Velocity = deltaSeconds > 1e-5f ? (next - Position) / deltaSeconds : Vector3.Zero;
        Position = next;
    }

    public Vector3 GetInterpolatedPosition(float alpha) => Vector3.Lerp(PreviousPosition, Position, alpha);

    public float GetInterpolatedJumpHeight(float alpha) =>
        MathHelper.Lerp(PreviousJumpHeightMeters, JumpHeightMeters, alpha);

    public Vector3 GetInterpolatedVisualPosition(float alpha) =>
        GetInterpolatedPosition(alpha) + Vector3.Up * GetInterpolatedJumpHeight(alpha);

    private void ResolveTerrainBarriers(ref Vector3 next)
    {
        if (!IsTerrainBarrier(Position, next.X, next.Z))
            return;

        var move = new Vector2(next.X - Position.X, next.Z - Position.Z);
        float moveLenSq = move.LengthSquared();
        if (moveLenSq < 1e-8f)
        {
            next.X = Position.X;
            next.Z = Position.Z;
            return;
        }

        float moveLen = MathF.Sqrt(moveLenSq);
        var moveDir = move / moveLen;

        bool found = false;
        float bestProj = 1e-5f;
        float bestX = Position.X;
        float bestZ = Position.Z;

        void Consider(float cx, float cz)
        {
            if (IsTerrainBarrier(Position, cx, cz))
                return;
            float proj = (cx - Position.X) * moveDir.X + (cz - Position.Z) * moveDir.Y;
            if (proj > bestProj)
            {
                bestProj = proj;
                bestX = cx;
                bestZ = cz;
                found = true;
            }
        }

        // Try axis-aligned slides first (exact match for axis-aligned banks) and a deflection fan for diagonal banks/bridges.
        Consider(next.X, Position.Z);
        Consider(Position.X, next.Z);

        for (int i = 0; i < SlideFan.Length; i++)
        {
            var (cos, sin) = SlideFan[i];
            float rx = moveDir.X * cos - moveDir.Y * sin;
            float rz = moveDir.X * sin + moveDir.Y * cos;
            float slideDist = moveLen * cos; // cos > 0 for all angles in SlideFan
            Consider(Position.X + rx * slideDist, Position.Z + rz * slideDist);
        }

        if (found)
        {
            next.X = bestX;
            next.Z = bestZ;
        }
        else
        {
            next.X = Position.X;
            next.Z = Position.Z;
        }
    }

    private bool IsTerrainBarrier(Vector3 from, float x, float z) => IsTerrainBarrier(_terrain, Wading, from, x, z);

    /// <summary>
    /// The single lateral barrier rule shared by the player (<see cref="Step"/>), every scripted or AI-driven actor
    /// (<see cref="ResolveGroundMovement"/>) and the navigation grid: deep water, terrain-owned railings
    /// (<see cref="ITerrainQuery.BlocksHorizontalTransition"/>) and sheer vertical steps such as a deck edge.
    /// </summary>
    public static bool IsTerrainBarrier(ITerrainQuery terrain, WaterWadingRules? wading, Vector3 from, float x, float z)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        if (wading is { } rules)
        {
            float nextDepth = terrain.GetBlockingWaterDepth(x, z);
            if (rules.Blocks(nextDepth))
            {
                float currDepth = terrain.GetBlockingWaterDepth(from.X, from.Z);
                // If already standing in deep water (e.g. spawned there), allow moving to shallower or equal depth,
                // never deeper; otherwise deep water blocks like a wall.
                if (!rules.Blocks(currDepth) || nextDepth > currDepth + 1e-3f)
                    return true;
            }
        }

        if (terrain.BlocksHorizontalTransition(from.X, from.Z, x, z))
            return true;

        // Sheer vertical discontinuity (such as clipping sideways through an elevated deck).
        float dx = x - from.X;
        float dz = z - from.Z;
        float horizDist = MathF.Sqrt(dx * dx + dz * dz);
        return IsSheerStep(terrain.GetHeight(from.X, from.Z), terrain.GetHeight(x, z), horizDist);
    }

    /// <summary>The vertical half of the barrier rule: a height jump no actor can step over in that distance.</summary>
    public static bool IsSheerStep(float fromHeight, float toHeight, float horizontalDistance) =>
        MathF.Abs(toHeight - fromHeight) > MaxVerticalStepMeters + horizontalDistance * MaxStepSlopeRatio;

    /// <summary>Keeps a point <see cref="WorldMarginMeters"/> inside the terrain domain (§8.7 step 7).</summary>
    public static void ClampToWorld(ref Vector3 position, ITerrainQuery terrain)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var min = terrain.WorldMin;
        var max = terrain.WorldMax;
        position.X = Math.Clamp(position.X, min.X + WorldMarginMeters, max.X - WorldMarginMeters);
        position.Z = Math.Clamp(position.Z, min.Y + WorldMarginMeters, max.Y - WorldMarginMeters);
    }

    private bool IsDownhillBlocked(Vector3 pos, Vector3 normal)
    {
        var downhill = new Vector2(normal.X, normal.Z);
        if (downhill.LengthSquared() <= 1e-5f)
            return false;
        downhill.Normalize();

        var min = _terrain.WorldMin;
        var max = _terrain.WorldMax;
        float posY = _terrain.GetHeight(pos.X, pos.Z);
        for (int i = 0; i < DownhillProbeDistances.Length; i++)
        {
            float dist = DownhillProbeDistances[i];
            float px = pos.X + downhill.X * dist;
            float pz = pos.Z + downhill.Y * dist;

            if (px <= min.X + WorldMarginMeters || px >= max.X - WorldMarginMeters ||
                pz <= min.Y + WorldMarginMeters || pz >= max.Y - WorldMarginMeters)
                return true;

            if (Wading is { } rules && rules.Blocks(_terrain.GetBlockingWaterDepth(px, pz)))
                return true;

            float probeY = _terrain.GetHeight(px, pz);
            if (MathF.Abs(probeY - posY) > MaxVerticalStepMeters + dist * MaxStepSlopeRatio)
                return true;

            var probe = new Vector3(px, pos.Y, pz);
            ResolveHorizontalCollisions(ref probe);
            if ((probe.X - px) * downhill.X + (probe.Z - pz) * downhill.Y < -0.05f)
                return true;
        }

        return false;
    }

    private bool CanReachWalkableUphill(Vector3 pos, Vector3 normal)
    {
        var downhill = new Vector2(normal.X, normal.Z);
        if (downhill.LengthSquared() <= 1e-5f)
            return false;
        downhill.Normalize();

        var uphill = -downhill;
        float x1 = pos.X + uphill.X * SteepEscapeProbeNearMeters;
        float z1 = pos.Z + uphill.Y * SteepEscapeProbeNearMeters;
        if (SlopeRules.IsWalkable(_terrain.GetNormal(x1, z1)))
            return true;

        float x2 = pos.X + uphill.X * SteepEscapeProbeFarMeters;
        float z2 = pos.Z + uphill.Y * SteepEscapeProbeFarMeters;
        return SlopeRules.IsWalkable(_terrain.GetNormal(x2, z2));
    }

    private void ResolveHorizontalCollisions(ref Vector3 pos) =>
        ResolveHorizontalCollisions(ref pos, _spatial, RadiusMeters, HeightMeters);

    /// <summary>
    /// Resolves scripted and AI grounded motion (NPCs, escort, lunges, knockback, separation) with the same body
    /// collision, lateral barriers (<see cref="IsTerrainBarrier(ITerrainQuery, WaterWadingRules?, Vector3, float, float)"/>),
    /// uphill slope limit and world clamp as player movement. A blocked sub-step slides along whichever axis stays open.
    /// </summary>
    public static Vector3 ResolveGroundMovement(
        Vector3 from,
        Vector3 destination,
        float radiusMeters,
        ITerrainQuery terrain,
        ISpatialQuery spatial,
        WaterWadingRules? wading)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(spatial);

        var delta = new Vector2(destination.X - from.X, destination.Z - from.Z);
        int steps = Math.Max(1, (int)MathF.Ceiling(delta.Length() / MathF.Max(0.05f, radiusMeters * 0.5f)));
        var position = from;
        var step = delta / steps;
        for (int i = 0; i < steps; i++)
        {
            if (TryGroundStep(position, step, radiusMeters, terrain, spatial, wading, out var next) ||
                TryGroundStep(position, new Vector2(step.X, 0f), radiusMeters, terrain, spatial, wading, out next) ||
                TryGroundStep(position, new Vector2(0f, step.Y), radiusMeters, terrain, spatial, wading, out next))
            {
                position = next;
                continue;
            }
            break;
        }
        return position;
    }

    private static bool TryGroundStep(
        Vector3 position, Vector2 step, float radiusMeters, ITerrainQuery terrain, ISpatialQuery spatial,
        WaterWadingRules? wading, out Vector3 next)
    {
        next = position;
        if (step.LengthSquared() < 1e-10f)
            return false;

        var candidate = position + new Vector3(step.X, 0f, step.Y);
        candidate.Y = terrain.GetHeight(candidate.X, candidate.Z);
        ResolveHorizontalCollisions(ref candidate, spatial, radiusMeters, DefaultHeightMeters);
        ClampToWorld(ref candidate, terrain);
        float nextHeight = terrain.GetHeight(candidate.X, candidate.Z);
        if (IsTerrainBarrier(terrain, wading, position, candidate.X, candidate.Z) ||
            (nextHeight > position.Y && !SlopeRules.IsWalkable(terrain.GetNormal(candidate.X, candidate.Z))))
            return false;

        if (candidate.X == position.X && candidate.Z == position.Z)
            return false;

        candidate.Y = nextHeight;
        next = candidate;
        return true;
    }

    private float FindWalkableSupportY(float x, float z, float terrainY, float effectiveFootY, bool jumping)
    {
        float bestY = terrainY;
        float clearance = jumping ? JumpLandClearanceMeters : MaxStepUpMeters;
        float pad = RadiusMeters * 0.35f;
        var nearby = _spatial.QueryStaticBlockerEntriesNear(x, z, RadiusMeters + 1.5f);
        for (int i = 0; i < nearby.Count; i++)
        {
            var entry = nearby[i];
            if (!entry.WalkableTop)
                continue;
            var box = entry.Bounds;
            if (box.Max.Y <= bestY || box.Max.Y > effectiveFootY + clearance)
                continue;
            if (x >= box.Min.X - pad && x <= box.Max.X + pad &&
                z >= box.Min.Z - pad && z <= box.Max.Z + pad)
            {
                bestY = box.Max.Y;
            }
        }
        return bestY;
    }

    private static void ResolveHorizontalCollisions(
        ref Vector3 pos, ISpatialQuery spatial, float radiusMeters, float heightMeters,
        float effectiveFootY = float.NaN, bool jumping = false)
    {
        float footY = float.IsNaN(effectiveFootY) ? pos.Y : effectiveFootY;
        var nearby = spatial.QueryStaticBlockerEntriesNear(pos.X, pos.Z, radiusMeters + 1.5f);
        for (int iter = 0; iter < CollisionIterations; iter++)
        {
            bool pushed = false;
            for (int i = 0; i < nearby.Count; i++)
            {
                var entry = nearby[i];
                var box = entry.Bounds;
                if (entry.WalkableTop && !float.IsNaN(effectiveFootY))
                {
                    float clearance = jumping ? JumpLandClearanceMeters : MaxStepUpMeters;
                    if (footY + clearance >= box.Max.Y)
                        continue;
                }
                else
                {
                    if (pos.Y >= box.Max.Y || pos.Y + heightMeters <= box.Min.Y)
                        continue;
                }

                float closestX = Math.Clamp(pos.X, box.Min.X, box.Max.X);
                float closestZ = Math.Clamp(pos.Z, box.Min.Z, box.Max.Z);
                float dx = pos.X - closestX;
                float dz = pos.Z - closestZ;
                float distSq = dx * dx + dz * dz;

                if (distSq >= radiusMeters * radiusMeters)
                    continue;

                if (distSq > 1e-6f)
                {
                    float dist = MathF.Sqrt(distSq);
                    float push = radiusMeters - dist;
                    pos.X += (dx / dist) * push;
                    pos.Z += (dz / dist) * push;
                }
                else
                {
                    // Center inside box: push out along nearest horizontal edge.
                    float left = MathF.Abs(pos.X - box.Min.X);
                    float right = MathF.Abs(box.Max.X - pos.X);
                    float back = MathF.Abs(pos.Z - box.Min.Z);
                    float front = MathF.Abs(box.Max.Z - pos.Z);
                    float minEdge = MathF.Min(MathF.Min(left, right), MathF.Min(back, front));

                    if (minEdge == left) pos.X = box.Min.X - radiusMeters;
                    else if (minEdge == right) pos.X = box.Max.X + radiusMeters;
                    else if (minEdge == back) pos.Z = box.Min.Z - radiusMeters;
                    else pos.Z = box.Max.Z + radiusMeters;
                }
                pushed = true;
            }
            if (!pushed) break;
        }
    }
}
