using System.Text.Json;
using System.Text.Json.Serialization;
using AmazoniaSombria.Core.Abstractions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Rendering.Camera;

public sealed record CameraConfig(
    [property: JsonPropertyName("pitch_deg")] float PitchDegrees = 40f,
    [property: JsonPropertyName("yaw_deg")] float YawDegrees = 0f,
    [property: JsonPropertyName("distance_m")] float DistanceMeters = 16f,
    [property: JsonPropertyName("min_distance_m")] float MinDistanceMeters = 10.5f,
    [property: JsonPropertyName("fov_deg")] float FovDegrees = 42f,
    [property: JsonPropertyName("follow_k")] float FollowRate = 8.5f,
    [property: JsonPropertyName("look_ahead_m")] float LookAheadMeters = 1.4f,
    [property: JsonPropertyName("billboard_tilt_fraction")] float BillboardTiltFraction = 0.5f)
{
    public static CameraConfig Load(string jsonPath)
    {
        if (!File.Exists(jsonPath))
            return new CameraConfig();

        return JsonSerializer.Deserialize<CameraConfig>(File.ReadAllText(jsonPath)) ?? new CameraConfig();
    }

    /// <summary>Invariant I-24: apparent sprite height must remain >= 90% of world height.</summary>
    public float ApparentSpriteHeightRatio()
    {
        float pitchRad = MathHelper.ToRadians(PitchDegrees);
        return MathF.Cos((1f - BillboardTiltFraction) * pitchRad);
    }
}

/// <summary>
/// Fixed-angle top-down perspective camera (D15: constant pitch and yaw, no player rotation) with one-way
/// scroll zoom inward onto the player (from default distance down to <c>min_distance_m</c>).
/// Provides exponential follow smoothing, trauma shake, terrain cursor raycast, and tilted billboard basis vectors.
/// </summary>
public sealed class TopDownCamera
{
    private const float ZoomMetersPerWheelNotch = 2.0f;
    private const float ZoomSmoothRate = 10f;

    /// <summary>The camera looks at this height above the actor's feet, in metres (chest height).</summary>
    private const float FocusHeightMetres = 0.9f;

    /// <summary>Cursor look-ahead starts past this distance from the actor and is full this far beyond it, in metres.</summary>
    private const float LookAheadDeadZoneMetres = 0.5f;
    private const float LookAheadRampMetres = 10f;

    /// <summary>Trauma lost per second (linear decay, Eiserloh) and the directional kick's decay rate, per second.</summary>
    private const float TraumaDecayPerSecond = 2.2f;
    private const float KickDecayPerSecond = 14f;

    /// <summary>Largest single directional kick and largest accumulated kick, in metres.</summary>
    private const float MaxKickMetres = 0.35f;
    private const float MaxAccumulatedKickMetres = 0.38f;

    /// <summary>Shake offset at full trauma, in metres, its two noise rates (rad/s) and the vertical share.</summary>
    private const float MaxShakeMetres = 0.45f;
    private const float ShakeRateX = 37.1f;
    private const float ShakeRateY = 43.7f;
    private const float ShakeVerticalShare = 0.7f;

    /// <summary>Near and far clip planes, in metres.</summary>
    private const float NearPlaneMetres = 0.35f;
    private const float FarPlaneMetres = 360f;
    private const float MinAspectRatio = 0.2f;

    private readonly CameraConfig _config;
    private readonly float _pitchRadians;
    private readonly float _yawRadians;
    private readonly float _fovRadians;
    private readonly Vector3 _armDirection;
    private readonly float _minDistance;
    private readonly float _maxDistance;
    private readonly Vector3 _forwardHorizontal;

    private float _targetDistance;
    private float _currentDistance;
    private Vector3 _smoothedFocus;
    private Vector3 _directionalKick;
    private float _trauma;
    private float _shakeClock;

    public Vector3 Position { get; private set; }
    public Vector3 Target { get; private set; }
    public Matrix View { get; private set; }
    public Matrix Projection { get; private set; }
    public BoundingFrustum Frustum { get; } = new(Matrix.Identity);

    public Vector3 Right { get; private set; } = Vector3.Right;
    public Vector3 Up { get; private set; } = Vector3.Up;
    public Vector3 Forward { get; private set; } = Vector3.Forward;

    /// <summary>Precomputed constant tilted billboard up axis (D15): up' = cos(lambda*phi)*Y + sin(lambda*phi)*c_fwd_xz.</summary>
    public Vector3 BillboardTiltedUp { get; }
    public Vector3 BillboardRight { get; }

    public CameraConfig Config => _config;
    public float TargetDistanceMeters => _targetDistance;
    public float MinDistanceMeters => _minDistance;

    /// <summary>0 at default distance, 1 at maximum zoom-in on the player.</summary>
    public float ZoomFraction => _maxDistance > _minDistance + 1e-4f
        ? Math.Clamp((_maxDistance - _currentDistance) / (_maxDistance - _minDistance), 0f, 1f)
        : 0f;

    public TopDownCamera(CameraConfig config, Vector3 initialFocus)
    {
        _config = config;
        _pitchRadians = MathHelper.ToRadians(config.PitchDegrees);
        _yawRadians = MathHelper.ToRadians(config.YawDegrees);
        _fovRadians = MathHelper.ToRadians(config.FovDegrees);

        // With yaw=0 the camera looks toward -Z (Tiled north = screen up).
        _forwardHorizontal = Vector3.Normalize(new Vector3(MathF.Sin(_yawRadians), 0f, -MathF.Cos(_yawRadians)));
        var rightHorizontal = Vector3.Normalize(Vector3.Cross(_forwardHorizontal, Vector3.Up));

        _maxDistance = MathF.Max(4f, config.DistanceMeters);
        _minDistance = Math.Clamp(config.MinDistanceMeters, 4f, _maxDistance);
        _targetDistance = _maxDistance;
        _currentDistance = _maxDistance;

        _armDirection = Vector3.Normalize(-_forwardHorizontal * MathF.Cos(_pitchRadians) + Vector3.Up * MathF.Sin(_pitchRadians));

        float tilt = config.BillboardTiltFraction * _pitchRadians;
        BillboardRight = rightHorizontal;
        BillboardTiltedUp = Vector3.Normalize(Vector3.Up * MathF.Cos(tilt) + _forwardHorizontal * MathF.Sin(tilt));

        _smoothedFocus = initialFocus;
        UpdateMatrices(aspectRatio: 16f / 9f);
    }

    /// <summary>
    /// Adjusts zoom along the fixed camera arm: positive scroll (up) zooms in closer to the player,
    /// negative scroll (down) returns back out only up to the default distance (never further out).
    /// </summary>
    public void AdjustZoom(int scrollWheelDelta)
    {
        if (scrollWheelDelta == 0)
            return;

        float notches = scrollWheelDelta / 120f;
        _targetDistance = Math.Clamp(_targetDistance - notches * ZoomMetersPerWheelNotch, _minDistance, _maxDistance);
    }

    public void AddTrauma(float amount) => _trauma = Math.Clamp(_trauma + amount, 0f, 1f);

    /// <summary>Adds a short horizontal camera nudge along a combat swing or impact direction.</summary>
    public void AddDirectionalKick(Vector3 worldDirection, float strengthMeters)
    {
        var flat = new Vector3(worldDirection.X, 0f, worldDirection.Z);
        if (flat.LengthSquared() < 1e-6f || strengthMeters <= 0f)
            return;

        _directionalKick += Vector3.Normalize(flat) * Math.Clamp(strengthMeters, 0f, MaxKickMetres);
        if (_directionalKick.LengthSquared() > MaxAccumulatedKickMetres * MaxAccumulatedKickMetres)
            _directionalKick = Vector3.Normalize(_directionalKick) * MaxAccumulatedKickMetres;
    }

    public void SnapTo(Vector3 focus, float aspectRatio)
    {
        _smoothedFocus = focus;
        UpdateMatrices(aspectRatio);
    }

    public void Update(float realDeltaSeconds, Vector3 actorPosition, Vector3? aimWorldPoint, float aspectRatio)
    {
        float zoomBlend = 1f - MathF.Exp(-ZoomSmoothRate * realDeltaSeconds);
        _currentDistance += (_targetDistance - _currentDistance) * zoomBlend;

        Vector3 desiredFocus = actorPosition + Vector3.Up * FocusHeightMetres;

        // Reduce cursor look-ahead as the camera zooms in so zoom always centers strictly on the player.
        float effectiveLookAhead = _config.LookAheadMeters * (1f - ZoomFraction);
        if (aimWorldPoint is { } aim && effectiveLookAhead > 1e-3f)
        {
            var toAim = aim - actorPosition;
            toAim.Y = 0f;
            float len = toAim.Length();
            if (len > LookAheadDeadZoneMetres)
            {
                float weight = Math.Clamp((len - LookAheadDeadZoneMetres) / LookAheadRampMetres, 0f, 1f);
                desiredFocus += (toAim / len) * (effectiveLookAhead * weight);
            }
        }

        // Frame-rate independent exponential smoothing (§7.3).
        float blend = 1f - MathF.Exp(-_config.FollowRate * realDeltaSeconds);
        _smoothedFocus += (desiredFocus - _smoothedFocus) * blend;

        _shakeClock += realDeltaSeconds;
        _trauma = MathF.Max(0f, _trauma - realDeltaSeconds * TraumaDecayPerSecond);
        _directionalKick *= MathF.Exp(-KickDecayPerSecond * realDeltaSeconds);
        if (_directionalKick.LengthSquared() < 1e-6f)
            _directionalKick = Vector3.Zero;

        UpdateMatrices(aspectRatio);
    }

    public Ray ScreenPointToRay(Point screenPoint, Viewport viewport)
    {
        var near = viewport.Unproject(new Vector3(screenPoint.X, screenPoint.Y, 0f), Projection, View, Matrix.Identity);
        var far = viewport.Unproject(new Vector3(screenPoint.X, screenPoint.Y, 1f), Projection, View, Matrix.Identity);
        var dir = far - near;
        if (dir.LengthSquared() > 1e-6f)
            dir.Normalize();
        return new Ray(near, dir);
    }

    public bool TryWorldToScreen(Vector3 worldPosition, Viewport viewport, out Vector2 screenPoint)
    {
        Vector3 projected = viewport.Project(worldPosition, Projection, View, Matrix.Identity);
        if (projected.Z < 0f || projected.Z > 1f)
        {
            screenPoint = default;
            return false;
        }

        screenPoint = new Vector2(projected.X, projected.Y);
        return true;
    }

    /// <summary>
    /// Intersects the cursor ray with terrain height using 0.5m marching + 8-iteration bisection (§8.23).
    /// </summary>
    public Vector3 RaycastTerrain(Ray ray, ITerrainQuery terrain, float fallbackPlaneY)
    {
        const float step = 0.5f;      // metres per march step (§8.23)
        const float maxDist = 120f;   // metres

        float prevS = 0f;
        for (float s = step; s <= maxDist; s += step)
        {
            var p = ray.Position + ray.Direction * s;
            if (p.Y <= terrain.GetHeight(p.X, p.Z))
            {
                float lo = prevS;
                float hi = s;
                for (int i = 0; i < 8; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    var pm = ray.Position + ray.Direction * mid;
                    if (pm.Y <= terrain.GetHeight(pm.X, pm.Z)) hi = mid;
                    else lo = mid;
                }
                var hit = ray.Position + ray.Direction * hi;
                hit.Y = terrain.GetHeight(hit.X, hit.Z);
                return hit;
            }
            prevS = s;
        }

        // Fallback intersection with horizontal plane y = fallbackPlaneY.
        if (MathF.Abs(ray.Direction.Y) > 1e-4f)
        {
            float t = (fallbackPlaneY - ray.Position.Y) / ray.Direction.Y;
            if (t > 0f)
                return ray.Position + ray.Direction * t;
        }

        return _smoothedFocus;
    }

    private void UpdateMatrices(float aspectRatio)
    {
        Vector3 shakeOffset = Vector3.Zero;
        if (_trauma > 1e-3f)
        {
            float shake = _trauma * _trauma * MaxShakeMetres;
            float sx = MathF.Sin(_shakeClock * ShakeRateX) * shake;
            float sy = MathF.Cos(_shakeClock * ShakeRateY) * shake * ShakeVerticalShare;
            shakeOffset = BillboardRight * sx + Vector3.Up * sy;
        }

        Target = _smoothedFocus + shakeOffset + _directionalKick;
        Position = Target + _armDirection * _currentDistance;
        View = Matrix.CreateLookAt(Position, Target, Vector3.Up);
        Projection = Matrix.CreatePerspectiveFieldOfView(_fovRadians, MathF.Max(MinAspectRatio, aspectRatio), NearPlaneMetres, FarPlaneMetres);
        Frustum.Matrix = View * Projection;

        Forward = Vector3.Normalize(Target - Position);
        Right = Vector3.Normalize(Vector3.Cross(Forward, Vector3.Up));
        Up = Vector3.Normalize(Vector3.Cross(Right, Forward));
    }
}
