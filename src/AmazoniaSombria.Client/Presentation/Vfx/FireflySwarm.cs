using System.Text.Json;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>A firefly colony: where it lives, how far its fireflies roam and which slice of the swarm it owns.</summary>
public readonly record struct SwarmHabitat(Vector3 Center, float Radius, int StartIndex, int Count);

/// <summary>Props that host a colony (from <c>Content/Rendering/fireflies.json</c>): data, not code (I-12, V43).</summary>
public sealed record FireflyHabitatTable(IReadOnlyList<FireflyHabitatTable.PropHabitat> PropHabitats)
{
    /// <summary>A prop asset whose placements host a colony of <paramref name="Count"/> fireflies within <paramref name="RadiusMeters"/>.</summary>
    public sealed record PropHabitat(string PropAssetId, float RadiusMeters, int Count);

    public static FireflyHabitatTable Empty { get; } = new([]);

    /// <summary>
    /// Reads the table. Throws <see cref="InvalidDataException"/> — and only that — when the file is missing, is not
    /// JSON, or has a value of the wrong kind anywhere (the caller reports it and keeps the other colonies; no crash in
    /// Release).
    /// </summary>
    public static FireflyHabitatTable Load(string jsonPath)
    {
        if (!File.Exists(jsonPath))
            throw new InvalidDataException($"Firefly habitat table '{jsonPath}' is missing.");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("prop_habitats", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"Firefly habitat table '{jsonPath}' has no 'prop_habitats' array.");
            }

            var habitats = new List<PropHabitat>();
            foreach (var entry in list.EnumerateArray())
            {
                string? id = ReadString(entry, "prop_asset_id");
                float radius = ReadNumber(entry, "radius_m", out float rv) ? rv : 0f;
                int count = entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("count", out var c) &&
                            c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out int cv) ? cv : 0;
                if (string.IsNullOrWhiteSpace(id) || !(radius > 0f) || !float.IsFinite(radius) || count <= 0)
                    throw new InvalidDataException($"Firefly habitat table '{jsonPath}' has an entry without prop_asset_id, radius_m > 0 and count > 0.");
                habitats.Add(new PropHabitat(id, radius, count));
            }
            return new FireflyHabitatTable(habitats);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Firefly habitat table '{jsonPath}' is not valid JSON: {ex.Message}", ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException($"Firefly habitat table '{jsonPath}' could not be read: {ex.Message}", ex);
        }
    }

    private static string? ReadString(JsonElement entry, string key) =>
        entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool ReadNumber(JsonElement entry, string key, out float number)
    {
        number = 0f;
        return entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty(key, out var value) &&
               value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out number);
    }
}

/// <summary>
/// Simulation of the firefly colonies of D46 (pure CPU; <see cref="FirefliesVfx"/> draws it). Each firefly is tethered
/// to its colony and hovers 0.40–1.40 m over the ground (up to 2.20 m while fleeing). A protagonist who runs or moves
/// fast within 3.4 m startles them: an alarm pulse, a zig-zag flight away from her and upward. Standing or walking
/// leaves them calm. They glow only at night, breathe with a dark interval, and fade in and out smoothly with their
/// distance to the camera focus, so nothing pops at the screen edge.
/// </summary>
public sealed class FireflySwarm
{
    /// <summary>D46 (b): closer than this, a running protagonist startles the fireflies.</summary>
    public const float ScareRadiusMeters = 3.4f;

    /// <summary>
    /// D46 (b): "running or moving fast" means faster than walking. Walking is the base move speed
    /// (<c>player_move_speed_mps</c>); sprinting ("Correr") and dodging are well above this share of it.
    /// </summary>
    public const float StartleSpeedOverWalk = 1.15f;

    /// <summary>D46 (a): hover band over the ground, and the ceiling while fleeing.</summary>
    public const float MinHoverMeters = 0.40f;
    public const float MaxCalmHoverMeters = 1.40f;
    public const float MaxFleeHoverMeters = 2.20f;

    /// <summary>
    /// Fade band measured from the camera focus. With the default camera the farthest visible ground point is about
    /// 40 m from the focus, so colonies fade in inside the band instead of popping in at the top of the screen.
    /// </summary>
    public const float FadeStartMeters = 32f;
    public const float FadeEndMeters = 46f;

    /// <summary>Night factor where fireflies start to show and where they glow fully (they are night-only, D46).</summary>
    public const float NightOnsetFactor = 0.15f;
    public const float FullNightFactor = 0.60f;

    private const float CalmHoverMinMeters = 0.45f;
    private const float CalmHoverMaxMeters = 1.15f;
    private const float FleeLiftMeters = 0.75f;

    private struct Firefly
    {
        public Vector3 Pos;
        public Vector3 Vel;
        public float HoverOffset;
        public float PulseTimer;
        public float PulsePeriod;
        public float PulseDuration;
        public float StartleTimer;
        public float AgitatedPulse;
        public float WanderPhase;
        public float JitterPhase;
        public float Glow;
    }

    private readonly List<SwarmHabitat> _habitats;
    private readonly float[] _colonyFade;
    private readonly Firefly[] _fireflies;
    private readonly Func<float, float, float> _groundHeight;
    private readonly Random _rng;
    private float _nightVisibility;

    public FireflySwarm(IEnumerable<(Vector2 CenterXZ, float Radius, int Count)> colonies, Func<float, float, float> groundHeight, int seed = 7331)
    {
        ArgumentNullException.ThrowIfNull(colonies);
        _groundHeight = groundHeight ?? throw new ArgumentNullException(nameof(groundHeight));
        _rng = new Random(seed);

        _habitats = [];
        var flies = new List<Firefly>();
        foreach (var (xz, radius, count) in colonies)
        {
            // Colonies closer than 8 m merge into the first one.
            bool tooClose = false;
            foreach (var h in _habitats)
            {
                float dx = h.Center.X - xz.X, dz = h.Center.Z - xz.Y;
                if (dx * dx + dz * dz < 8f * 8f) { tooClose = true; break; }
            }
            if (tooClose)
                continue;

            var center = new Vector3(xz.X, groundHeight(xz.X, xz.Y), xz.Y);
            int start = flies.Count;
            for (int i = 0; i < count; i++)
            {
                float az = Rand(0f, MathHelper.TwoPi);
                float dist = Rand(0.5f, radius * 0.95f);
                float fx = xz.X + MathF.Cos(az) * dist;
                float fz = xz.Y + MathF.Sin(az) * dist;
                float hover = Rand(CalmHoverMinMeters, CalmHoverMaxMeters);
                flies.Add(new Firefly
                {
                    Pos = new Vector3(fx, groundHeight(fx, fz) + hover, fz),
                    Vel = new Vector3(Rand(-0.2f, 0.2f), 0f, Rand(-0.2f, 0.2f)),
                    HoverOffset = hover,
                    PulsePeriod = Rand(1.8f, 3.4f),
                    PulseDuration = Rand(0.9f, 1.6f),
                    PulseTimer = Rand(0f, 3.4f),
                    WanderPhase = Rand(0f, MathHelper.TwoPi),
                    JitterPhase = Rand(0f, MathHelper.TwoPi),
                });
            }
            _habitats.Add(new SwarmHabitat(center, radius, start, count));
        }

        _fireflies = flies.ToArray();
        _colonyFade = new float[_habitats.Count];
    }

    public IReadOnlyList<SwarmHabitat> Habitats => _habitats;

    public int FireflyCount => _fireflies.Length;

    /// <summary>How visible the swarm is at the current hour, in [0, 1]: zero in daylight.</summary>
    public float NightVisibility => _nightVisibility;

    /// <summary>Colony distance fade in [0, 1] from the last update.</summary>
    public float ColonyFade(int habitat) => _colonyFade[habitat];

    public Vector3 PositionOf(int firefly) => _fireflies[firefly].Pos;

    public bool IsStartled(int firefly) => _fireflies[firefly].StartleTimer > 0f;

    /// <summary>Final brightness of a firefly in [0, 1]: its breathing pulse × the night × its colony's distance fade.</summary>
    public float IntensityOf(int habitat, int firefly) => _fireflies[firefly].Glow * _nightVisibility * _colonyFade[habitat];

    /// <summary>Night-only gate of D46: a smooth ramp from <see cref="NightOnsetFactor"/> to <see cref="FullNightFactor"/>.</summary>
    public static float VisibilityAtNight(float nightFactor) => SmoothStep(NightOnsetFactor, FullNightFactor, nightFactor);

    /// <summary>Distance fade from the camera focus: 1 up to <see cref="FadeStartMeters"/>, 0 from <see cref="FadeEndMeters"/>.</summary>
    public static float DistanceFade(float distanceMeters) => 1f - SmoothStep(FadeStartMeters, FadeEndMeters, distanceMeters);

    /// <summary>D46 (b): whether a protagonist moving at <paramref name="speedMps"/> startles fireflies (walking does not).</summary>
    public static bool StartlesAtSpeed(float speedMps, float walkSpeedMps) => speedMps > walkSpeedMps * StartleSpeedOverWalk;

    /// <param name="focus">Camera focus: fade and simulation range are measured from what the camera looks at.</param>
    /// <param name="walkSpeedMps">The protagonist's base (walking) speed, <c>player_move_speed_mps</c>.</param>
    public void Update(float dt, Vector3 focus, Vector3 playerPos, Vector3 playerVel, float walkSpeedMps,
        Vector3 windVelocity, float nightFactor)
    {
        _nightVisibility = VisibilityAtNight(nightFactor);
        if (dt <= 0f || _habitats.Count == 0)
            return;

        float playerSpeed = new Vector2(playerVel.X, playerVel.Z).Length();
        bool running = StartlesAtSpeed(playerSpeed, walkSpeedMps);

        for (int h = 0; h < _habitats.Count; h++)
        {
            var colony = _habitats[h];
            float fdx = colony.Center.X - focus.X;
            float fdz = colony.Center.Z - focus.Z;
            _colonyFade[h] = DistanceFade(MathF.Sqrt(fdx * fdx + fdz * fdz));
            if (_colonyFade[h] <= 0f)
                continue; // out of view: not simulated

            int end = colony.StartIndex + colony.Count;
            for (int i = colony.StartIndex; i < end; i++)
                StepFirefly(ref _fireflies[i], i, end, colony, dt, playerPos, playerVel, running, windVelocity);
        }
    }

    private void StepFirefly(ref Firefly f, int index, int end, SwarmHabitat colony, float dt, Vector3 playerPos,
        Vector3 playerVel, bool running, Vector3 windVelocity)
    {
        // 1. Tether to the home colony: fireflies never follow the player away.
        float toHomeX = colony.Center.X - f.Pos.X;
        float toHomeZ = colony.Center.Z - f.Pos.Z;
        float distHome = MathF.Sqrt(toHomeX * toHomeX + toHomeZ * toHomeZ);
        if (distHome > colony.Radius)
        {
            float pull = (distHome - colony.Radius) * 2.8f;
            f.Vel.X += (toHomeX / distHome) * pull * dt;
            f.Vel.Z += (toHomeZ / distHome) * pull * dt;
        }

        // 2. Gentle separation from neighbours of the same colony.
        for (int j = index + 1; j < end; j++)
        {
            float sepX = f.Pos.X - _fireflies[j].Pos.X;
            float sepZ = f.Pos.Z - _fireflies[j].Pos.Z;
            float sepDistSq = sepX * sepX + sepZ * sepZ;
            if (sepDistSq > 0.001f && sepDistSq < 0.65f * 0.65f)
            {
                float sepDist = MathF.Sqrt(sepDistSq);
                float push = (0.65f - sepDist) * 1.5f * dt;
                f.Vel.X += (sepX / sepDist) * push;
                f.Vel.Z += (sepZ / sepDist) * push;
                _fireflies[j].Vel.X -= (sepX / sepDist) * push;
                _fireflies[j].Vel.Z -= (sepZ / sepDist) * push;
            }
        }

        // 3. The protagonist: running close startles them; standing or walking only makes them sidestep her.
        float pdx = f.Pos.X - playerPos.X;
        float pdz = f.Pos.Z - playerPos.Z;
        float pdistSq = pdx * pdx + pdz * pdz;
        if (pdistSq < ScareRadiusMeters * ScareRadiusMeters)
        {
            float pdist = MathF.Sqrt(pdistSq);
            if (running)
            {
                f.StartleTimer = MathF.Max(f.StartleTimer, 1.30f);
                f.AgitatedPulse = 1.0f;

                var away = pdist > 0.01f
                    ? new Vector2(pdx / pdist, pdz / pdist)
                    : new Vector2(MathF.Cos(f.WanderPhase), MathF.Sin(f.WanderPhase));
                var flee = away + new Vector2(playerVel.X, playerVel.Z) * 0.35f;
                if (flee.LengthSquared() > 0.001f)
                    flee = Vector2.Normalize(flee);

                float urgency = 1.0f - (pdist / ScareRadiusMeters);
                f.Vel.X += flee.X * (8.0f + 4.0f * urgency) * dt;
                f.Vel.Z += flee.Y * (8.0f + 4.0f * urgency) * dt;
                f.Vel.Y += (4.0f + 2.5f * urgency) * dt;
            }
            else if (pdist < 0.85f)
            {
                var away = pdist > 0.01f ? new Vector2(pdx / pdist, pdz / pdist) : Vector2.UnitX;
                f.Vel.X += away.X * 1.5f * dt;
                f.Vel.Z += away.Y * 1.5f * dt;
            }
        }

        // 4. Flight: erratic zig-zag while startled, calm wandering with the breeze otherwise.
        if (f.StartleTimer > 0f)
        {
            f.StartleTimer -= dt;
            f.JitterPhase += dt * 18.0f;
            f.Vel.X += MathF.Sin(f.JitterPhase) * 2.8f * dt;
            f.Vel.Z += MathF.Cos(f.JitterPhase * 1.3f) * 2.8f * dt;
            float damp = MathF.Pow(0.86f, dt * 60f);
            f.Vel.X *= damp;
            f.Vel.Z *= damp;

            float hSpeedSq = f.Vel.X * f.Vel.X + f.Vel.Z * f.Vel.Z;
            if (hSpeedSq > 3.4f * 3.4f)
            {
                float factor = 3.4f / MathF.Sqrt(hSpeedSq);
                f.Vel.X *= factor;
                f.Vel.Z *= factor;
            }
            f.AgitatedPulse = MathF.Max(0f, f.AgitatedPulse - dt * 2.0f);
        }
        else
        {
            f.WanderPhase += dt * 1.3f;
            f.Vel.X += MathF.Sin(f.WanderPhase) * 0.55f * dt + windVelocity.X * 0.18f * dt;
            f.Vel.Z += MathF.Cos(f.WanderPhase * 0.77f) * 0.55f * dt + windVelocity.Z * 0.18f * dt;
            float damp = MathF.Pow(0.78f, dt * 60f);
            f.Vel.X *= damp;
            f.Vel.Z *= damp;
        }

        // 5. Height over the terrain: the calm band, lifted while fleeing, clamped to D46's 0.40–2.20 m.
        float groundY = _groundHeight(f.Pos.X, f.Pos.Z);
        float targetY = groundY + f.HoverOffset + (f.StartleTimer > 0f ? FleeLiftMeters : 0f);
        f.Vel.Y += (targetY - f.Pos.Y) * 4.0f * dt;
        f.Vel.Y *= MathF.Pow(0.78f, dt * 60f);
        f.Pos += f.Vel * dt;

        groundY = _groundHeight(f.Pos.X, f.Pos.Z);
        if (f.Pos.Y < groundY + MinHoverMeters)
        {
            f.Pos.Y = groundY + MinHoverMeters;
            f.Vel.Y = MathF.Max(f.Vel.Y, 0.4f);
        }
        if (f.Pos.Y > groundY + MaxFleeHoverMeters)
        {
            f.Pos.Y = groundY + MaxFleeHoverMeters;
            f.Vel.Y = MathF.Min(f.Vel.Y, -0.4f);
        }
        else if (f.StartleTimer <= 0f && f.Pos.Y > groundY + MaxCalmHoverMeters)
        {
            // Calm again after fleeing: sink back into the understorey band instead of snapping down.
            f.Vel.Y = MathF.Min(f.Vel.Y, -0.4f);
        }

        // 6. Breathing: a lit window, then a dark interval; the alarm pulse overrides it.
        f.PulseTimer += dt;
        if (f.PulseTimer >= f.PulsePeriod)
            f.PulseTimer -= f.PulsePeriod;

        float pulse = 0f;
        if (f.PulseTimer < f.PulseDuration)
            pulse = MathF.Sin(f.PulseTimer / f.PulseDuration * MathF.PI);
        if (f.AgitatedPulse > 0f)
            pulse = MathF.Max(pulse, f.AgitatedPulse);
        if (f.StartleTimer > 0f)
            pulse = MathF.Max(pulse, 0.65f + 0.35f * MathF.Sin(f.JitterPhase * 0.8f));
        f.Glow = pulse;
    }

    /// <summary>
    /// Colony anchors from the map: props listed in <paramref name="table"/>, the river banks, the water bodies, and two
    /// clearings next to each player start when the map has few of those.
    /// </summary>
    public static List<(Vector2 CenterXZ, float Radius, int Count)> CollectColonies(WorldLayout layout, FireflyHabitatTable table)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(table);
        var colonies = new List<(Vector2, float, int)>();

        foreach (var prop in layout.Props)
        {
            foreach (var habitat in table.PropHabitats)
            {
                if (string.Equals(prop.AssetId, habitat.PropAssetId, StringComparison.Ordinal))
                {
                    colonies.Add((prop.Position, habitat.RadiusMeters, habitat.Count));
                    break;
                }
            }
        }

        // Humid water margins, where Amazonian fireflies thrive.
        foreach (var river in layout.Rivers)
        {
            for (int i = 0; i < river.Points.Count; i += 3)
                colonies.Add((river.Points[i].Position, 4.5f, 6));
        }
        foreach (var wb in layout.WaterBodies)
        {
            if (wb.Shape.Outline.Count > 0)
                colonies.Add((wb.Shape.Outline[0], 5.0f, 7));
        }

        if (colonies.Count < 5)
        {
            foreach (var start in layout.PlayerStarts)
            {
                colonies.Add((new Vector2(start.Position.X + 8f, start.Position.Y + 6f), 4.5f, 8));
                colonies.Add((new Vector2(start.Position.X - 10f, start.Position.Y - 8f), 4.5f, 8));
            }
        }
        return colonies;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private float Rand(float a, float b) => a + (float)_rng.NextDouble() * (b - a);
}
