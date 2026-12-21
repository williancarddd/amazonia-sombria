using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.World;

/// <summary>
/// Sole owner of the wind (§4.4, D42): one heading and one gust strength for the whole map, and the single source
/// of how vegetation answers it (sway speed, per-position phase, canopy lean, flutter and pivot, bush lean). The
/// vegetation shader receives these values as uniforms and the matrix fallback reads them here, so both paths move
/// a tree the same way (R7-11). Also read by the falling-leaf emitter, so the leaves drift where the canopies lean.
/// </summary>
/// <remarks>
/// The heading turns slowly and never snaps; the strength is two slow sines of incommensurable
/// frequency beating against each other, so gusts swell and die without a cycle the player can read.
/// <see cref="SwayAt"/> folds in a per-position phase, so a stand of trees never moves in lockstep.
/// Values are visual, not gameplay, so they live here as constants rather than in <c>balance_constants</c>.
/// </remarks>
public sealed class WindField
{
    /// <summary>How fast the wind heading drifts, in radians per second.</summary>
    private const float HeadingDriftRadPerS = 0.031f;

    /// <summary>The two gust frequencies, in Hz. Deliberately not multiples of one another.</summary>
    private const float GustSlowHz = 0.067f;
    private const float GustFastHz = 0.173f;

    /// <summary>Strength floor and gust span, as a fraction of full strength.</summary>
    private const float CalmFraction = 0.34f;
    private const float GustFraction = 0.66f;

    /// <summary>How fast a canopy oscillates, in radians of phase per second (shader uniform <c>Shape.y</c>).</summary>
    public const float SwaySpeedRadPerS = 1.60f;

    /// <summary>How fast a whole bush rocks, in radians of phase per second: small plants answer faster than crowns.</summary>
    public const float BushSwaySpeedRadPerS = 2.10f;

    /// <summary>Per-metre phase offsets (radians per metre), so neighbouring plants are never in step.</summary>
    public const float PhasePerMetreX = 0.11f;
    public const float PhasePerMetreZ = 0.14f;

    /// <summary>How far a crown leans at a full gust, in radians (~5.1°; D42 as calibrated, +45% wind response).</summary>
    public const float CanopyLeanRadians = 0.089f;

    /// <summary>Cross-wind flutter at the leaf tips at a full gust, in model metres.</summary>
    public const float CanopyFlutterMetres = 0.167f;

    /// <summary>Share of the tree height where the crown starts bending (the trunk below it stays planted).</summary>
    public const float CanopyPivotFraction = 0.38f;

    /// <summary>How far a whole bush leans at a full gust, in radians (~1.7°).</summary>
    public const float BushLeanRadians = 0.030f;

    /// <summary>
    /// The shader's flutter is the sum of three displacements (0.75 cross-wind, 0.55 down-wind, 0.25 leaf curl);
    /// their combined horizontal reach, as a multiple of <see cref="CanopyFlutterMetres"/>.
    /// </summary>
    private const float FlutterReach = 0.75f + 0.55f + 0.25f;

    /// <summary>The shader also lifts leaf tips by up to this share of the flutter.</summary>
    private const float FlutterLift = 0.35f;

    /// <summary>Primary and secondary harmonic of the sway, mirrored in <c>vegetation_wind.mgfx</c>.</summary>
    private const float PrimaryHarmonic = 0.86f;
    private const float SecondaryHarmonic = 0.14f;
    private const float SecondaryRate = 1.6f;
    private const float SecondaryPhase = 0.8f;

    private float _time;
    private float _heading;

    public WindField(float initialHeadingRadians = 0.7f) => _heading = initialHeadingRadians;

    /// <summary>Seconds of wind simulated so far.</summary>
    public float Time => _time;

    /// <summary>Unit heading on the ground plane (XZ); Y is always zero.</summary>
    public Vector3 Direction { get; private set; } = Vector3.UnitX;

    /// <summary>Current gust strength in [0, 1], where 0 is dead calm and 1 is the strongest gust.</summary>
    public float Strength { get; private set; } = CalmFraction;

    /// <summary>Wind push on the ground plane: <see cref="Direction"/> scaled by <see cref="Strength"/>.</summary>
    public Vector3 Velocity => Direction * Strength;

    public void Update(float dt)
    {
        if (dt <= 0f) return;
        _time += dt;

        // The heading wanders rather than spins: a slow sine on top of a very slow drift.
        _heading += HeadingDriftRadPerS * dt * (0.35f + 0.65f * MathF.Sin(_time * 0.047f));
        Direction = new Vector3(MathF.Cos(_heading), 0f, MathF.Sin(_heading));

        float slow = MathF.Sin(_time * MathHelper.TwoPi * GustSlowHz);
        float fast = MathF.Sin(_time * MathHelper.TwoPi * GustFastHz + 1.7f);
        // Average the two into [0, 1] so neither alone can reach a full gust.
        float gust = (slow * 0.62f + fast * 0.38f) * 0.5f + 0.5f;
        Strength = CalmFraction + GustFraction * gust;
    }

    /// <summary>
    /// Signed oscillation in roughly [-1, 1] for a canopy standing at <paramref name="worldPos"/>, already scaled by the
    /// current gust: the same curve the vegetation shader evaluates at the crown's pivot. Multiply by a lean to get an angle.
    /// </summary>
    public float SwayAt(Vector3 worldPos) => SwayAt(worldPos, SwaySpeedRadPerS);

    /// <summary>Same as <see cref="SwayAt(Vector3)"/> for a plant that oscillates at <paramref name="speedRadPerS"/>.</summary>
    public float SwayAt(Vector3 worldPos, float speedRadPerS)
    {
        float phase = _time * speedRadPerS
                      + worldPos.X * PhasePerMetreX
                      + worldPos.Z * PhasePerMetreZ;
        float wave = MathF.Sin(phase) * PrimaryHarmonic + MathF.Sin(phase * SecondaryRate + SecondaryPhase) * SecondaryHarmonic;
        return wave * Strength;
    }

    /// <summary>
    /// Largest distance, in model units, a canopy vertex can move at a full gust: the crown lean over its height plus
    /// the leaf flutter. Culling bounds grow by this (times the instance scale) so a swaying crown never pops (R7-07).
    /// </summary>
    public static Vector3 MaxCanopyDisplacement(float crownHeight)
    {
        float horizontal = CanopyLeanRadians * MathF.Max(crownHeight, 0f) + CanopyFlutterMetres * FlutterReach;
        return new Vector3(horizontal, CanopyFlutterMetres * FlutterLift, horizontal);
    }

    /// <summary>Largest horizontal distance, in model units, the top of a bush of <paramref name="height"/> leans.</summary>
    public static Vector3 MaxBushDisplacement(float height)
    {
        float horizontal = BushLeanRadians * MathF.Max(height, 0f);
        return new Vector3(horizontal, 0f, horizontal);
    }
}
