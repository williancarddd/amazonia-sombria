using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Living fire of every Fogueira de Pedra (the 3D model only has the stones, logs, ash and coals): a bonfire sized to
/// the ~2.4 m stone ring and 1.3 m log teepee (D41) with flickering flame tongues, a hot core, a halo, glowing embers,
/// rising sparks and a warm light pool that reads stronger at night. Drawn as additive quads in the Additive pass.
/// </summary>
/// <remarks>
/// Only fires within <see cref="CullRadiusMeters"/> of the camera focus are simulated and drawn (R8-15). Sparks live in
/// the campfire slice of the shared <see cref="ParticleSystem"/> with a budget per fire, so a far fire never takes a
/// near one's sparks; a ritual surge boosts only the fire it happens at.
/// </remarks>
public sealed class CampfireVfx
{
    /// <summary>Beyond this distance from the camera focus a fire is neither simulated nor drawn (it is off screen).</summary>
    public const float CullRadiusMeters = 48f;

    /// <summary>Most live sparks per fire, and for the fire of a ritual surge.</summary>
    public const int SparkBudgetPerFire = 36;
    public const int SurgeSparkBudget = 84;

    private const int FlameTongues = 7;
    private const float SparksPerSecondPerFire = 18f;
    private const float SurgeRateMultiplier = 2.4f;

    /// <summary>
    /// How far from a fire, on the ground plane, a ritual still names that fire, in metres. Larger than the 2 m the Rito
    /// das Cinzas arrival stands in front of its campfire (AshRiteService.ResolveArrivalPosition), and still well
    /// inside the spacing of two fires.
    /// </summary>
    public const float SurgeMatchRadiusMeters = 3f;

    private static readonly Color EmberTint = new(255, 190, 100);

    private readonly List<Vector3> _fires = [];
    private readonly List<float> _spawnAccumulators = [];
    private readonly ParticleSystem _particles;
    private readonly Random _rng = new(7);
    private float _time;
    private int _surgeFire = -1;
    private float _surgeRemaining;
    private float _surgeDuration;
    private Color _surgeAccent = EmberTint;
    private Vector3 _focus;

    public CampfireVfx(ParticleSystem particles) =>
        _particles = particles ?? throw new ArgumentNullException(nameof(particles));

    /// <summary>Fires the last update found within <see cref="CullRadiusMeters"/> of the focus.</summary>
    public int ActiveFireCount { get; private set; }

    public void AddFire(Vector3 groundPosition)
    {
        _fires.Add(groundPosition);
        _spawnAccumulators.Add(0f);
    }

    public void ClearFires()
    {
        _fires.Clear();
        _spawnAccumulators.Clear();
        _surgeFire = -1;
        _surgeRemaining = 0f;
    }

    /// <summary>
    /// Flares the fire at <paramref name="campfirePosition"/> (Rito da Muda) or the one the traveller arrived next to
    /// (Rito das Cinzas), matched on the ground plane so a slope between the fire and the point cannot miss it; no other
    /// fire changes.
    /// </summary>
    public void TriggerSurge(Vector3 campfirePosition, Color accentColor, float durationSeconds = 1.9f)
    {
        int fire = NearestFire(campfirePosition, SurgeMatchRadiusMeters);
        if (fire < 0)
            return;

        _surgeFire = fire;
        _surgeAccent = accentColor;
        _surgeDuration = MathF.Max(0.25f, durationSeconds);
        _surgeRemaining = _surgeDuration;
        for (int i = 0; i < 24; i++)
            SpawnSpark(fire, surge: true, tint: (i % 2 == 0) ? accentColor : new Color(255, 206, 118));
    }

    /// <summary>Animates the flames and sheds sparks from the fires near <paramref name="focus"/>.</summary>
    public void Update(float dt, Vector3 focus)
    {
        _focus = focus;
        _time += dt;
        if (_surgeRemaining > 0f)
            _surgeRemaining = MathF.Max(0f, _surgeRemaining - dt);

        int active = 0;
        for (int f = 0; f < _fires.Count; f++)
        {
            if (!IsNear(_fires[f]))
            {
                _spawnAccumulators[f] = 0f;
                continue;
            }
            active++;

            bool surging = IsSurging(f);
            float acc = _spawnAccumulators[f] + dt * SparksPerSecondPerFire * (surging ? SurgeRateMultiplier : 1f);
            while (acc >= 1f)
            {
                acc -= 1f;
                SpawnSpark(f, surging, surging && _rng.NextDouble() < 0.45 ? _surgeAccent : EmberTint);
            }
            _spawnAccumulators[f] = acc;
        }
        ActiveFireCount = active;
    }

    public void Queue(IBillboardSink batch, Texture2D glow, TopDownCamera cam, float nightFactor)
    {
        float night = 0.55f + 0.45f * nightFactor;
        // Flame plane offset toward the camera (ground plane), so the near logs only hide the flame roots.
        var flatToCamera = new Vector3(-cam.Forward.X, 0f, -cam.Forward.Z);
        var towardCamera = flatToCamera.LengthSquared() > 1e-6f ? Vector3.Normalize(flatToCamera) * 0.35f : Vector3.Zero;
        for (int f = 0; f < _fires.Count; f++)
        {
            var fire = _fires[f];
            if (!IsNear(fire))
                continue;

            float phase = f * 1.7f;
            float surgeBoost = SurgeStrength(f);
            float flicker = 0.86f + 0.08f * MathF.Sin(_time * 13.1f + phase) + 0.06f * MathF.Sin(_time * 23.7f + phase * 2f);
            float heightScale = 1f + 0.85f * surgeBoost;
            var groundTint = Color.Lerp(new Color(255, 130, 50), _surgeAccent, surgeBoost * 0.45f);
            var outerFlameTint = Color.Lerp(new Color(255, 100, 25), _surgeAccent, surgeBoost * 0.35f);

            // Wide, faint spill that warms the trees, huts and ground around the fire.
            float spill = (6.5f + 1.5f * surgeBoost) * flicker;
            batch.AddGroundDecal(glow, fire + Vector3.Up * 0.04f, spill, spill,
                VfxColor.Light(groundTint, (0.12f + 0.12f * surgeBoost) * flicker * night), cam, additive: true);

            // Warm light pool on the ground around the stones.
            float pool = (3.8f + 1.4f * surgeBoost) * flicker;
            batch.AddGroundDecal(glow, fire + Vector3.Up * 0.05f, pool, pool,
                VfxColor.Light(groundTint, (0.34f + 0.28f * surgeBoost) * flicker * night), cam, additive: true);

            // Embers (brasas) breathing on the ash bed between the logs: slow pulse, independent of the flames.
            float embers = 0.82f + 0.18f * MathF.Sin(_time * 1.7f + phase);
            batch.AddGroundDecal(glow, fire + Vector3.Up * 0.16f, 1.05f * embers, 1.05f * embers,
                VfxColor.Light(new Color(255, 58, 8), 0.55f * embers), cam, additive: true);

            // Luminous halo around the whole bonfire.
            batch.AddBillboard(glow, null, fire + Vector3.Up * (1.1f + 0.3f * surgeBoost), 3.8f + 0.8f * surgeBoost, 3.8f * heightScale,
                VfxColor.Light(new Color(255, 118, 40), (0.14f + 0.16f * surgeBoost) * flicker * night), cam, additive: true);

            // Hot core inside the teepee.
            batch.AddBillboard(glow, null, fire + Vector3.Up * (0.45f + 0.14f * surgeBoost), 1.6f + 0.4f * surgeBoost, 1.1f * heightScale,
                VfxColor.Light(new Color(255, 130, 55), (0.66f + 0.32f * surgeBoost) * flicker), cam, additive: true);

            // Flame tongues engulfing the 1.3 m teepee (up to ~2.3 m); the middle ones are tallest. The glow texture
            // only lights its centre, so each tongue stacks four glows that narrow and redden upward (wide base,
            // body, licking tip, pale core) to read as one tapering flame instead of an oval.
            for (int k = 0; k < FlameTongues; k++)
            {
                float offset = k - (FlameTongues - 1) * 0.5f;
                float centreBias = 1f - 0.1f * MathF.Abs(offset);
                float height = (1.85f + 0.45f * MathF.Sin(_time * (7.5f + k) + k * 1.9f + phase)) * centreBias * flicker * heightScale;
                float sway = MathF.Sin(_time * 4.6f + k * 2.3f + phase) * 0.08f;
                float lick = MathF.Sin(_time * (11f + 1.3f * k) + k * 0.7f + phase) * 0.06f;
                var root = fire + towardCamera + cam.Right * (offset * 0.16f + sway) + Vector3.Up * 0.12f;
                var tipRoot = root + cam.Right * (sway * 1.5f);
                batch.AddBillboard(glow, null, root + Vector3.Up * (height * 0.28f), 0.66f + 0.14f * surgeBoost, height * 0.56f,
                    VfxColor.Light(outerFlameTint, 0.62f + 0.28f * surgeBoost), cam, additive: true);
                batch.AddBillboard(glow, null, root + Vector3.Up * (height * 0.55f), 0.44f + 0.1f * surgeBoost, height * 0.5f,
                    VfxColor.Light(outerFlameTint, 0.55f + 0.25f * surgeBoost), cam, additive: true);
                batch.AddBillboard(glow, null, tipRoot + Vector3.Up * (height * (0.8f + lick)), 0.22f + 0.06f * surgeBoost, height * 0.36f,
                    VfxColor.Light(new Color(255, 72, 16), 0.5f + 0.25f * surgeBoost), cam, additive: true);
                batch.AddBillboard(glow, null, root + Vector3.Up * (height * 0.25f), 0.3f + 0.08f * surgeBoost, height * 0.42f,
                    VfxColor.Light(new Color(255, 224, 148), 0.62f + 0.30f * surgeBoost), cam, additive: true);
            }
        }
    }

    private bool IsNear(Vector3 fire)
    {
        float dx = fire.X - _focus.X;
        float dz = fire.Z - _focus.Z;
        return dx * dx + dz * dz <= CullRadiusMeters * CullRadiusMeters;
    }

    private bool IsSurging(int fire) => fire == _surgeFire && _surgeRemaining > 0f;

    private float SurgeStrength(int fire)
    {
        if (!IsSurging(fire) || _surgeDuration <= 0f)
            return 0f;
        float progress = 1f - _surgeRemaining / _surgeDuration;
        // Quick rise over the first 15%, smooth ember decay over the remainder.
        return progress < 0.15f
            ? progress / 0.15f
            : MathF.Pow(1f - (progress - 0.15f) / 0.85f, 1.5f);
    }

    private int NearestFire(Vector3 position, float maxDistance)
    {
        int best = -1;
        float bestSq = maxDistance * maxDistance;
        for (int f = 0; f < _fires.Count; f++)
        {
            float dx = _fires[f].X - position.X;
            float dz = _fires[f].Z - position.Z;
            float dsq = dx * dx + dz * dz;
            if (dsq <= bestSq)
            {
                bestSq = dsq;
                best = f;
            }
        }
        return best;
    }

    private void SpawnSpark(int fire, bool surge, Color tint)
    {
        float spread = surge ? 0.5f : 0.35f;
        float radial = surge ? 0.7f : 0.25f;
        float size = Range(0.05f, 0.1f);
        _particles.Spawn(ParticleCategory.Campfire, new Particle
        {
            Pos = _fires[fire] + new Vector3(Range(-spread, spread), Range(0.5f, 0.9f), Range(-spread, spread)),
            Vel = new Vector3(Range(-radial, radial), surge ? Range(2.0f, 3.6f) : Range(1.3f, 2.6f), Range(-radial, radial)),
            Life = surge ? Range(1.2f, 2.3f) : Range(1.1f, 2.3f),
            SizeStart = size,
            SizeEnd = size,
            AlphaScale = 1f,
            ColorStart = tint,
            ColorEnd = tint,
            Sprite = ParticleSprite.SoftGlow,
            Additive = true,
            Fade = ParticleFade.Linear,
            ColorMode = ParticleColorMode.Light,
            Turbulence = 0.9f,
        }, owner: fire, ownerBudget: surge ? SurgeSparkBudget : SparkBudgetPerFire);
    }

    private float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
}
