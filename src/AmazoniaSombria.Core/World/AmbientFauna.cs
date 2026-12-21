using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Core.World;

public enum FaunaSpecies
{
    Jaguar,
    HarpyEagle,
    KingVulture,
    BarnOwl,
}

/// <summary>
/// Numbers of the ambient fauna (<c>balance_constants</c>, V110; PROVISIONAL, tune in playtest). Distances in meters,
/// speeds in meters per second, times in seconds.
/// </summary>
public sealed record AmbientFaunaTuning(
    float SpawnIntervalSeconds,
    float FlyoverAltitudeMeters,
    float FlyoverSpeedMps,
    float GroundSpawnRadiusMeters,
    float DespawnRadiusMeters,
    float JaguarFleeRadiusMeters,
    float JaguarFleeSpeedMps,
    float OwlWatchRadiusMeters,
    float OwlFlyAwayRadiusMeters);

/// <summary>
/// One non-hostile animal of the forest. The simulation owns its position and its animation request: <see cref="Clip"/>
/// is the engine clip base name (the view adds the direction), <see cref="ClipSequence"/> grows each time the clip changes.
/// </summary>
public sealed class FaunaAnimal
{
    internal FaunaAnimal(int id, FaunaSpecies species, Vector2 position, float altitude, string clip)
    {
        Id = id;
        Species = species;
        Position = position;
        Altitude = altitude;
        Clip = clip;
    }

    public int Id { get; }
    public FaunaSpecies Species { get; }
    /// <summary>Ground position (X, Z).</summary>
    public Vector2 Position { get; internal set; }
    /// <summary>Height above the ground; 0 for an animal on the ground.</summary>
    public float Altitude { get; internal set; }
    /// <summary>Heading in radians, 0 = toward +Z (south, the camera), the same convention as actors.</summary>
    public float Yaw { get; internal set; }
    public string Clip { get; private set; }
    public int ClipSequence { get; private set; }
    public float AgeSeconds { get; internal set; }
    internal Vector2 Velocity { get; set; }
    internal FaunaPhase Phase { get; set; }
    /// <summary>Centre of the circle a vulture flies.</summary>
    public Vector2 Anchor { get; internal set; }
    internal float PhaseSeconds { get; set; }

    internal void SetClip(string clip)
    {
        if (string.Equals(Clip, clip, StringComparison.Ordinal))
            return;
        Clip = clip;
        ClipSequence++;
    }
}

internal enum FaunaPhase
{
    Resting,
    Watching,
    Leaving,
    Passing,
}

/// <summary>
/// The animals that give the forest life and mark tension (V110): a harpy eagle crossing the canopy and a king vulture
/// circling by day, a jaguar that watches from afar and bounds away when the player comes close, and a barn owl that
/// perches at night, turns its head and flies off. They never attack, never block and are never saved: each is raised
/// near the player after a timer, and removed once it is far from them. At most one of each species exists at a time.
/// </summary>
public sealed class AmbientFaunaSimulation
{
    private const float VultureCircleRadiusMeters = 7f;
    private const float VultureLifetimeSeconds = 40f;
    private const float VultureAltitudeShare = 0.85f;
    private const float FleeLimitSeconds = 20f;
    private const float OwlLeaveSeconds = 5f;
    private const float OwlClimbSpeedMps = 3f;
    private const float OwlLeaveSpeedMps = 2.5f;
    private const float HarpyFlapSeconds = 3f;
    private const float HarpyFlapPeriodSeconds = 9f;
    private const float NightOwlFrom = 0.5f;
    private const float NightJaguarUntil = 0.65f;
    private const float NightFlyersUntil = 0.5f;
    private const int SpawnAttempts = 12;

    private static readonly float[] FleeTurns = [0f, 0.8f, -0.8f, 1.6f, -1.6f];
    private static readonly FaunaSpecies[] Species = Enum.GetValues<FaunaSpecies>();

    private readonly AmbientFaunaTuning _tuning;
    private readonly Random _random;
    private readonly Func<float, float, bool> _isOpenGround;
    private readonly List<FaunaAnimal> _animals = new();
    private readonly float[] _timers = new float[4];
    private int _nextId = 1;

    /// <param name="isOpenGround">True for a ground point inside a region and out of deep water (an animal stands there).</param>
    public AmbientFaunaSimulation(AmbientFaunaTuning tuning, int seed, Func<float, float, bool> isOpenGround)
    {
        _tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
        _isOpenGround = isOpenGround ?? throw new ArgumentNullException(nameof(isOpenGround));
        _random = new Random(seed);
        foreach (var species in Species)
            _timers[(int)species] = _tuning.SpawnIntervalSeconds * SpawnFactor(species) * 0.3f;
    }

    public IReadOnlyList<FaunaAnimal> Animals => _animals;

    /// <param name="quiet">True while the player fights or a modal is open: nothing new is raised.</param>
    public void Update(float dt, Vector2 player, float nightFactor, bool quiet)
    {
        for (int i = _animals.Count - 1; i >= 0; i--)
        {
            var animal = _animals[i];
            animal.AgeSeconds += dt;
            if (!Step(animal, dt, player, nightFactor))
                _animals.RemoveAt(i);
        }

        if (quiet)
            return;
        foreach (var species in Species)
        {
            if (_animals.Any(a => a.Species == species) || !IsInSeason(species, nightFactor))
                continue;
            ref float timer = ref _timers[(int)species];
            timer -= dt;
            if (timer > 0f)
                continue;
            if (TrySpawn(species, player))
                timer = _tuning.SpawnIntervalSeconds * SpawnFactor(species);
            else
                timer = 2f; // no open ground found around the player: look again shortly
        }
    }

    private static float SpawnFactor(FaunaSpecies species) => species switch
    {
        FaunaSpecies.HarpyEagle => 1f,
        FaunaSpecies.KingVulture => 1.4f,
        FaunaSpecies.Jaguar => 2f,
        _ => 1.2f,
    };

    private static bool IsInSeason(FaunaSpecies species, float night) => species switch
    {
        FaunaSpecies.HarpyEagle or FaunaSpecies.KingVulture => night < NightFlyersUntil,
        FaunaSpecies.Jaguar => night < NightJaguarUntil,
        _ => night >= NightOwlFrom,
    };

    private bool TrySpawn(FaunaSpecies species, Vector2 player)
    {
        float angle = _random.NextSingle() * MathHelper.TwoPi;
        var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        switch (species)
        {
            case FaunaSpecies.HarpyEagle:
            {
                // Crosses the sky from the rim of the activity radius to a point near the player and beyond.
                var start = player + direction * (_tuning.DespawnRadiusMeters * 0.8f);
                var side = new Vector2(-direction.Y, direction.X) * ((_random.NextSingle() - 0.5f) * 16f);
                var heading = player + side - start;
                var toward = heading.LengthSquared() > 0.01f ? Vector2.Normalize(heading) : -direction;
                var bird = new FaunaAnimal(_nextId++, species, start, _tuning.FlyoverAltitudeMeters, "glide")
                {
                    Velocity = toward * _tuning.FlyoverSpeedMps,
                    Phase = FaunaPhase.Passing,
                    Yaw = MathF.Atan2(toward.X, toward.Y),
                };
                _animals.Add(bird);
                return true;
            }
            case FaunaSpecies.KingVulture:
            {
                var centre = player + direction * (_tuning.GroundSpawnRadiusMeters * 1.1f);
                var bird = new FaunaAnimal(_nextId++, species, centre + new Vector2(VultureCircleRadiusMeters, 0f),
                    _tuning.FlyoverAltitudeMeters * VultureAltitudeShare, "circle")
                {
                    Anchor = centre,
                    Phase = FaunaPhase.Passing,
                };
                _animals.Add(bird);
                return true;
            }
            default:
            {
                for (int attempt = 0; attempt < SpawnAttempts; attempt++)
                {
                    float a = _random.NextSingle() * MathHelper.TwoPi;
                    float radius = _tuning.GroundSpawnRadiusMeters * (species == FaunaSpecies.BarnOwl ? 0.7f : 1f);
                    var spot = player + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
                    if (!_isOpenGround(spot.X, spot.Y))
                        continue;
                    var toPlayer = player - spot;
                    _animals.Add(new FaunaAnimal(_nextId++, species, spot, 0f, "idle")
                    {
                        Phase = FaunaPhase.Resting,
                        Yaw = MathF.Atan2(toPlayer.X, toPlayer.Y),
                    });
                    return true;
                }
                return false;
            }
        }
    }

    /// <summary>Advances one animal; false when it must be removed.</summary>
    private bool Step(FaunaAnimal animal, float dt, Vector2 player, float night)
    {
        float distance = Vector2.Distance(animal.Position, player);
        switch (animal.Species)
        {
            case FaunaSpecies.HarpyEagle:
                animal.Position += animal.Velocity * dt;
                bool flapping = animal.AgeSeconds % HarpyFlapPeriodSeconds < HarpyFlapSeconds;
                animal.SetClip(flapping ? "flap" : "glide");
                return !(animal.AgeSeconds > 3f && distance > _tuning.DespawnRadiusMeters);

            case FaunaSpecies.KingVulture:
                animal.PhaseSeconds += dt;
                if (animal.PhaseSeconds > VultureLifetimeSeconds)
                {
                    // Drifts off, away from the player, once its time is up.
                    var away = animal.Anchor - player;
                    animal.Anchor += (away.LengthSquared() > 0.01f ? Vector2.Normalize(away) : Vector2.UnitX) * _tuning.FlyoverSpeedMps * dt;
                }
                float turn = animal.PhaseSeconds * (_tuning.FlyoverSpeedMps * 0.5f / VultureCircleRadiusMeters);
                animal.Position = animal.Anchor + new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * VultureCircleRadiusMeters;
                return distance <= _tuning.DespawnRadiusMeters;

            case FaunaSpecies.Jaguar:
                return StepJaguar(animal, dt, player, distance, night);

            default:
                return StepOwl(animal, dt, player, distance, night);
        }
    }

    private bool StepJaguar(FaunaAnimal jaguar, float dt, Vector2 player, float distance, float night)
    {
        if (jaguar.Phase == FaunaPhase.Resting)
        {
            if (distance > _tuning.DespawnRadiusMeters || night >= NightJaguarUntil)
                return false;
            var look = player - jaguar.Position;
            if (look.LengthSquared() > 0.01f)
                jaguar.Yaw = MathF.Atan2(look.X, look.Y);
            if (distance > _tuning.JaguarFleeRadiusMeters)
                return true;
            jaguar.Phase = FaunaPhase.Leaving;
            jaguar.PhaseSeconds = 0f;
            jaguar.SetClip("flee");
        }

        jaguar.PhaseSeconds += dt;
        if (jaguar.PhaseSeconds > FleeLimitSeconds)
            return false; // it has run long enough: gone from sight

        // Bounds away from the player; turns aside when the way is closed and gives up (vanishes) if it is boxed in.
        var run = jaguar.Position - player;
        float heading = run.LengthSquared() > 0.01f ? MathF.Atan2(run.X, run.Y) : jaguar.Yaw;
        foreach (float turn in FleeTurns)
        {
            var step = new Vector2(MathF.Sin(heading + turn), MathF.Cos(heading + turn)) * (_tuning.JaguarFleeSpeedMps * dt);
            var next = jaguar.Position + step;
            if (!_isOpenGround(next.X, next.Y))
                continue;
            jaguar.Position = next;
            jaguar.Yaw = heading + turn;
            return distance < _tuning.DespawnRadiusMeters;
        }
        return false;
    }

    private bool StepOwl(FaunaAnimal owl, float dt, Vector2 player, float distance, float night)
    {
        switch (owl.Phase)
        {
            case FaunaPhase.Resting or FaunaPhase.Watching:
                if (distance > _tuning.DespawnRadiusMeters || night < 0.3f)
                    return false;
                var look = player - owl.Position;
                if (look.LengthSquared() > 0.01f)
                    owl.Yaw = MathF.Atan2(look.X, look.Y);
                if (distance <= _tuning.OwlFlyAwayRadiusMeters)
                {
                    owl.Phase = FaunaPhase.Leaving;
                    owl.PhaseSeconds = 0f;
                    owl.SetClip("fly_away");
                    var away = -look;
                    owl.Velocity = (away.LengthSquared() > 0.01f ? Vector2.Normalize(away) : Vector2.UnitX) * OwlLeaveSpeedMps;
                }
                else if (distance <= _tuning.OwlWatchRadiusMeters)
                {
                    owl.Phase = FaunaPhase.Watching;
                    owl.SetClip("head_turn");
                }
                else if (owl.Phase == FaunaPhase.Watching)
                {
                    owl.Phase = FaunaPhase.Resting;
                    owl.SetClip("idle");
                }
                return true;

            default:
                owl.PhaseSeconds += dt;
                owl.Altitude += OwlClimbSpeedMps * dt;
                owl.Position += owl.Velocity * dt;
                return owl.PhaseSeconds < OwlLeaveSeconds;
        }
    }
}
