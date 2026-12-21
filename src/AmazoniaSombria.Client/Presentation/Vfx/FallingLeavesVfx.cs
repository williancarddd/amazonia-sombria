using AmazoniaSombria.Client.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Ambient leaf fall under the forest canopy (D42): reads the crowns the <see cref="WorldBuilder"/> reports near the
/// player and the map's <see cref="WindField"/>, and sheds leaves that drift the way those crowns lean.
/// </summary>
/// <remarks>
/// The leaves are particles of the leaves slice of the shared <see cref="ParticleSystem"/> (its own budget, so a gust
/// never starves combat effects), drawn with the impact atlas leaf sprite as alpha-blended billboards in the
/// TransparentSorted pass (R8-01). Leaves are visual, so their numbers are constants here (D16).
/// </remarks>
public sealed class FallingLeavesVfx
{
    /// <summary>Leaves shed per crown per second at a full gust; calm sheds a fraction of this.</summary>
    private const float ShedPerCanopyPerSecond = 0.22f;

    /// <summary>How fast a leaf settles, in metres per second, before flutter and wind.</summary>
    private const float FallSpeedMin = 0.55f;
    private const float FallSpeedMax = 0.95f;

    /// <summary>How hard the wind carries a leaf sideways, in metres per second at a full gust (+45% cumulative wind response).</summary>
    private const float WindCarryMetresPerSecond = 3.95f;

    /// <summary>Side-to-side flutter, in metres of excursion and oscillations per second (+45% cumulative wind response).</summary>
    private const float FlutterMetres = 0.64f;
    private const float FlutterHzMin = 0.7f;
    private const float FlutterHzMax = 1.5f;

    private const float LeafSizeMin = 0.13f;
    private const float LeafSizeMax = 0.24f;

    /// <summary>A leaf touching the floor stops being airborne this far above it instead of sinking through.</summary>
    private const float GroundClearanceMetres = 0.04f;

    private static readonly Color[] LeafTints =
    [
        new(104, 132, 58),
        new(126, 148, 64),
        new(150, 142, 62),
        new(168, 128, 52),
        new(88, 116, 54),
    ];

    private readonly ParticleSystem _particles;
    private readonly Random _rng;
    private float _spawnCredit;

    public FallingLeavesVfx(ParticleSystem particles, int seed = 4242)
    {
        _particles = particles ?? throw new ArgumentNullException(nameof(particles));
        _rng = new Random(seed);
    }

    /// <summary>Leaves currently in the air (for the debug overlay).</summary>
    public int LiveCount => _particles.CountAlive(ParticleCategory.Leaves);

    /// <summary>Sheds new leaves from <paramref name="canopies"/>; the pool settles the ones already falling.</summary>
    public void Update(float dt, WindField wind, IReadOnlyList<WorldBuilder.Canopy> canopies)
    {
        ArgumentNullException.ThrowIfNull(wind);
        ArgumentNullException.ThrowIfNull(canopies);
        _particles.SetWind(wind.Velocity);
        if (dt <= 0f || canopies.Count == 0)
            return;

        _spawnCredit += canopies.Count * ShedPerCanopyPerSecond * wind.Strength * dt;
        int toSpawn = (int)_spawnCredit;
        if (toSpawn <= 0)
            return;
        _spawnCredit -= toSpawn;

        for (int n = 0; n < toSpawn; n++)
        {
            if (!Spawn(canopies[_rng.Next(canopies.Count)]))
                break; // pool full: the gust simply sheds nothing more this frame
        }
    }

    private bool Spawn(WorldBuilder.Canopy crown)
    {
        // Uniform point in the crown's disc: sqrt keeps it from clumping at the centre.
        float a = (float)(_rng.NextDouble() * Math.Tau);
        float r = crown.Radius * MathF.Sqrt((float)_rng.NextDouble());
        var pos = new Vector3(
            crown.Centre.X + MathF.Cos(a) * r,
            crown.Centre.Y + Lerp(-0.6f, 0.5f, (float)_rng.NextDouble()),
            crown.Centre.Z + MathF.Sin(a) * r);

        float sideAngle = (float)(_rng.NextDouble() * Math.Tau);
        float fall = Lerp(FallSpeedMin, FallSpeedMax, (float)_rng.NextDouble());
        float size = Lerp(LeafSizeMin, LeafSizeMax, (float)_rng.NextDouble());
        var tint = LeafTints[_rng.Next(LeafTints.Length)];

        return _particles.Spawn(ParticleCategory.Leaves, new Particle
        {
            Pos = pos,
            Vel = new Vector3(0f, -fall, 0f),
            // Long enough to reach the floor from the crown, with a margin for the wind carrying it.
            Life = (pos.Y - crown.GroundY) / fall + 1.5f,
            SizeStart = size,
            SizeEnd = size,
            Rotation = (float)(_rng.NextDouble() * Math.Tau),
            Spin = Lerp(-2.4f, 2.4f, (float)_rng.NextDouble()),
            AlphaScale = 1f,
            ColorStart = tint,
            ColorEnd = tint,
            Sprite = ParticleSprite.Leaf,
            Fade = ParticleFade.Leaf,
            WindCarry = WindCarryMetresPerSecond,
            FlutterAxis = new Vector3(MathF.Cos(sideAngle), 0f, MathF.Sin(sideAngle)),
            FlutterMeters = FlutterMetres,
            FlutterHz = Lerp(FlutterHzMin, FlutterHzMax, (float)_rng.NextDouble()),
            FlutterPhase = (float)(_rng.NextDouble() * Math.Tau),
            GroundY = crown.GroundY + GroundClearanceMetres,
            GroundContact = ParticleGroundContact.Kill,
        });
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
