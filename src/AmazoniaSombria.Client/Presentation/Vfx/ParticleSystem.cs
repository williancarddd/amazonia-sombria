using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Who a particle belongs to. Each category has its own slice of the pool, so a gust of leaves or a busy
/// fire can never starve the combat sparks (and the reverse).</summary>
public enum ParticleCategory : byte
{
    Combat,
    Skill,
    Campfire,
    Leaves,
}

/// <summary>Every sprite a particle can show, across the impact atlas and the skill atlas.</summary>
public enum ParticleSprite : byte
{
    Puff,
    Spark,
    Leaf,
    Shard,
    Ring,
    StarFlash,
    Mote,
    Petal,
    Bubble,
    RainStreak,
    WaterRipple,
    OzoneSmoke,
    ElectricArc,
    GlowCore,
    SoftGlow,
}

public enum ParticleOrientation : byte
{
    /// <summary>Faces the camera; width = size × aspect.</summary>
    Billboard,

    /// <summary>Lies flat on the ground (rings, ripples).</summary>
    Ground,

    /// <summary>Stretched along its velocity (rain streaks); length = size × aspect.</summary>
    VelocityStreak,
}

/// <summary>Opacity over a particle's life.</summary>
public enum ParticleFade : byte
{
    /// <summary>Quick 10% fade-in, then a quadratic fade-out.</summary>
    Standard,

    /// <summary>Full at birth, 1 − t².</summary>
    Quadratic,

    /// <summary>Full at birth, 1 − t.</summary>
    Linear,

    Bubble,
    Rain,
    Smoke,

    /// <summary>Fade-in over the first 8% and out over the last 22% (falling leaves).</summary>
    Leaf,
}

/// <summary>How the colour is written: premultiplied (RGBA × alpha) or as additive light (RGB × alpha, opaque).</summary>
public enum ParticleColorMode : byte
{
    Premultiplied,
    Light,
}

/// <summary>What happens when a particle reaches <see cref="Particle.GroundY"/>.</summary>
public enum ParticleGroundContact : byte
{
    None,
    Kill,

    /// <summary>Dies and leaves a small expanding water ripple (rain on a puddle).</summary>
    Ripple,
}

/// <summary>
/// State of one particle. Emitters fill one in and hand it to <see cref="ParticleSystem.Spawn"/>; the pool owns it from
/// then on. Internal so only presentation code builds particles.
/// </summary>
internal struct Particle
{
    public Vector3 Pos;
    public Vector3 Vel;
    public float Life;
    public float SizeStart;
    public float SizeEnd;
    public float Aspect;
    public float Rotation;
    public float Spin;
    public float Gravity;
    public float Drag;
    public float AlphaScale;
    public Color ColorStart;
    public Color ColorEnd;
    public ParticleSprite Sprite;
    public bool Additive;
    public ParticleOrientation Orientation;
    public ParticleFade Fade;
    public ParticleColorMode ColorMode;
    public ParticleGroundContact GroundContact;
    public float GroundY;

    /// <summary>Sideways wobble, in m/s² (rising campfire sparks).</summary>
    public float Turbulence;

    /// <summary>How hard the map wind carries the particle, in m/s at a full gust (falling leaves).</summary>
    public float WindCarry;

    public Vector3 FlutterAxis;
    public float FlutterMeters;
    public float FlutterHz;
    public float FlutterPhase;

    internal float Age;
    internal bool Alive;
    internal short Owner;
}

/// <summary>
/// The one pooled CPU particle integrator of the presentation (§8.26, R8-11): combat bursts, skill bubbles/rain/smoke,
/// campfire sparks and falling leaves all live here, each category in its own fixed slice with its own budget, and all
/// move with the same integrator. Agent-like effects (fireflies, footprints) stay separate.
/// </summary>
/// <remarks>
/// Pure CPU: textures come from <see cref="ParticleSheets"/>, so the pool, its budgets and its routing into the alpha or
/// additive list are testable headless. Presets live in C# (D16) as named emitter descriptors
/// (<see cref="RadialBurst"/>, <see cref="SparkFan"/>, <see cref="GroundPulse"/>, <see cref="StarPop"/>).
/// </remarks>
public sealed partial class ParticleSystem
{
    /// <summary>Most particles alive per category.</summary>
    public const int CombatCapacity = 960; // 768 combat + the 192 of the former status pool (status VFX share this ring)
    public const int SkillCapacity = 256;
    public const int CampfireCapacity = 192;
    public const int LeavesCapacity = 224;

    /// <summary>Owners (e.g. one per campfire) whose live particles are counted for a per-owner budget.</summary>
    public const int MaxOwners = 64;

    private const float LeafGroundClearanceMeters = 0.04f;

    private readonly Particle[] _pool;
    private readonly int[] _start = new int[4];
    private readonly int[] _capacity = new int[4];
    private readonly int[] _cursor = new int[4];
    private readonly int[] _live = new int[4];
    private readonly bool[] _overwriteWhenFull = new bool[4];
    private readonly int[] _ownerLive = new int[MaxOwners];
    private readonly ParticleSheets _sheets;
    private readonly Random _rng;
    private readonly float[] _time = new float[4];
    private Vector3 _wind;

    public ParticleSystem(ParticleSheets sheets, int seed = 99)
    {
        _sheets = sheets ?? throw new ArgumentNullException(nameof(sheets));
        _rng = new Random(seed);

        Configure(ParticleCategory.Combat, CombatCapacity, overwrite: true);
        Configure(ParticleCategory.Skill, SkillCapacity, overwrite: true);
        // Ambient emitters keep their oldest particles: a full pool simply sheds nothing more this frame.
        Configure(ParticleCategory.Campfire, CampfireCapacity, overwrite: false);
        Configure(ParticleCategory.Leaves, LeavesCapacity, overwrite: false);

        int total = 0;
        for (int c = 0; c < _start.Length; c++)
        {
            _start[c] = total;
            total += _capacity[c];
        }
        _pool = new Particle[total];
    }

    public ParticleSheets Sheets => _sheets;

    /// <summary>Particles alive in <paramref name="category"/>.</summary>
    public int CountAlive(ParticleCategory category) => _live[(int)category];

    /// <summary>Particles alive that belong to <paramref name="owner"/>.</summary>
    public int CountOwned(int owner) => (uint)owner < MaxOwners ? _ownerLive[owner] : 0;

    /// <summary>The map wind (metres per second at a full gust, scaled by its strength) that carries leaves.</summary>
    public void SetWind(Vector3 windVelocity) => _wind = windVelocity;

    internal Random Rng => _rng;

    private void Configure(ParticleCategory category, int capacity, bool overwrite)
    {
        _capacity[(int)category] = capacity;
        _overwriteWhenFull[(int)category] = overwrite;
    }

    /// <summary>
    /// Adds a particle to <paramref name="category"/>. Returns false when the category (or the owner's
    /// <paramref name="ownerBudget"/>) is full and the category keeps its oldest particles.
    /// </summary>
    internal bool Spawn(ParticleCategory category, in Particle particle, int owner = -1, int ownerBudget = int.MaxValue)
    {
        int c = (int)category;
        if (owner >= MaxOwners)
            owner = -1;
        if (owner >= 0 && _ownerLive[owner] >= ownerBudget)
            return false;

        int slot = FindSlot(c);
        if (slot < 0)
            return false;

        ref var p = ref _pool[slot];
        if (p.Alive)
            Retire(ref p, c);

        p = particle;
        p.Age = 0f;
        p.Alive = true;
        p.Owner = (short)owner;
        if (p.Aspect <= 0f)
            p.Aspect = 1f;
        _live[c]++;
        if (owner >= 0)
            _ownerLive[owner]++;
        return true;
    }

    private int FindSlot(int c)
    {
        int start = _start[c];
        int capacity = _capacity[c];
        if (_overwriteWhenFull[c])
        {
            int idx = start + _cursor[c];
            _cursor[c] = (_cursor[c] + 1) % capacity;
            return idx;
        }

        if (_live[c] >= capacity)
            return -1;
        for (int n = 0; n < capacity; n++)
        {
            int idx = start + _cursor[c];
            _cursor[c] = (_cursor[c] + 1) % capacity;
            if (!_pool[idx].Alive)
                return idx;
        }
        return -1;
    }

    private void Retire(ref Particle p, int category)
    {
        p.Alive = false;
        _live[category]--;
        if (p.Owner >= 0)
            _ownerLive[p.Owner]--;
    }

    /// <summary>Moves every category by <paramref name="dt"/>.</summary>
    public void Update(float dt)
    {
        for (int c = 0; c < _start.Length; c++)
            Update(dt, (ParticleCategory)c);
    }

    /// <summary>
    /// Moves one category. Ambient categories (campfire, leaves) keep moving while a dialogue is open; combat and skill
    /// particles freeze with the gameplay that spawned them.
    /// </summary>
    public void Update(float dt, ParticleCategory category)
    {
        if (dt <= 0f)
            return;

        int c = (int)category;
        _time[c] += dt;
        float time = _time[c];
        int end = _start[c] + _capacity[c];
        for (int i = _start[c]; i < end; i++)
        {
            ref var p = ref _pool[i];
            if (!p.Alive)
                continue;

            p.Age += dt;
            if (p.Age >= p.Life)
            {
                Retire(ref p, c);
                continue;
            }

            // One integrator for every category: gravity, then position, then closed-form drag (§7.3).
            if (p.Gravity != 0f)
                p.Vel.Y -= p.Gravity * dt;
            if (p.Turbulence != 0f)
            {
                p.Vel.X += MathF.Sin(time * 3.1f + i) * p.Turbulence * dt;
                p.Vel.Z += MathF.Cos(time * 2.7f + i) * p.Turbulence * dt;
            }
            p.Pos += p.Vel * dt;
            if (p.WindCarry != 0f)
            {
                float flutter = MathF.Cos(p.FlutterPhase + p.Age * MathHelper.TwoPi * p.FlutterHz) * p.FlutterMeters * p.FlutterHz;
                p.Pos += (_wind * p.WindCarry + p.FlutterAxis * flutter) * dt;
            }
            if (p.Drag > 0f)
                p.Vel *= MathF.Exp(-p.Drag * dt);
            p.Rotation += p.Spin * dt;

            if (p.GroundContact != ParticleGroundContact.None && p.Pos.Y <= p.GroundY)
            {
                var contact = p.GroundContact;
                var landing = new Vector3(p.Pos.X, p.GroundY, p.Pos.Z);
                Color tint = p.ColorStart;
                Retire(ref p, c);
                if (contact == ParticleGroundContact.Ripple)
                    SpawnRipple(category, landing, tint);
            }
        }
    }

    private void SpawnRipple(ParticleCategory category, Vector3 position, Color tint) =>
        Spawn(category, new Particle
        {
            Pos = position,
            Life = NextRange(0.32f, 0.48f),
            SizeStart = 0.18f,
            SizeEnd = NextRange(0.68f, 1.05f),
            Rotation = NextAngle(),
            Spin = NextSigned(0.5f),
            AlphaScale = 0.62f,
            ColorStart = tint,
            ColorEnd = tint * 0.7f,
            Sprite = ParticleSprite.WaterRipple,
            Additive = true,
            Orientation = ParticleOrientation.Ground,
            Fade = ParticleFade.Quadratic,
        });

    /// <summary>Queues the alpha-blended particles of every category (TransparentSorted pass).</summary>
    public void QueueBillboards(IBillboardSink sink, TopDownCamera cam) => QueuePass(sink, cam, additivePass: false);

    /// <summary>Queues the additive particles of every category (Additive pass).</summary>
    public void QueueAdditiveBillboards(IBillboardSink sink, TopDownCamera cam) => QueuePass(sink, cam, additivePass: true);

    private void QueuePass(IBillboardSink sink, TopDownCamera cam, bool additivePass)
    {
        for (int i = 0; i < _pool.Length; i++)
        {
            ref readonly var p = ref _pool[i];
            if (!p.Alive || p.Additive != additivePass)
                continue;

            float t = Math.Clamp(p.Age / p.Life, 0f, 1f);
            float alpha = FadeAt(p.Fade, t) * p.AlphaScale;
            if (alpha <= 0.01f)
                continue;
            if (!_sheets.TryResolve(p.Sprite, t, out var tex, out var src))
                continue;

            float size = MathHelper.Lerp(p.SizeStart, p.SizeEnd, t);
            Color lerped = Color.Lerp(p.ColorStart, p.ColorEnd, t);
            Color tint = p.ColorMode == ParticleColorMode.Light ? VfxColor.Light(lerped, alpha) : lerped * alpha;

            switch (p.Orientation)
            {
                case ParticleOrientation.Ground:
                    sink.AddGroundDecal(tex, p.Pos, size * 0.5f, size * 0.5f, tint, cam, p.Rotation, additive: p.Additive, src: src);
                    break;

                case ParticleOrientation.VelocityStreak:
                {
                    Vector3 dir = p.Vel;
                    float speedSq = dir.LengthSquared();
                    dir = speedSq > 1e-4f ? dir / MathF.Sqrt(speedSq) : -Vector3.UnitY;
                    Vector3 side = Vector3.Cross(dir, cam.Forward);
                    side = side.LengthSquared() < 1e-5f ? cam.Right : Vector3.Normalize(side);
                    sink.AddOrientedQuad(tex, p.Pos, side * (size * 0.5f), -dir * (size * p.Aspect * 0.5f), tint, cam,
                        additive: p.Additive, src: src);
                    break;
                }

                default:
                    sink.AddBillboard(tex, src, p.Pos, size * p.Aspect, size, tint, cam, p.Rotation, additive: p.Additive);
                    break;
            }
        }
    }

    internal static float FadeAt(ParticleFade fade, float t) => fade switch
    {
        ParticleFade.Quadratic => 1f - t * t,
        ParticleFade.Linear => 1f - t,
        ParticleFade.Bubble => t < 0.15f ? t / 0.15f : 1f - Math.Clamp((t - 0.72f) / 0.28f, 0f, 1f),
        ParticleFade.Rain => t < 0.12f ? t / 0.12f : 1f,
        ParticleFade.Smoke => (t < 0.22f ? t / 0.22f : 1f) * (1f - t),
        ParticleFade.Leaf => t < 0.08f ? t / 0.08f : t > 0.78f ? Math.Clamp((1f - t) / 0.22f, 0f, 1f) : 1f,
        _ => MathF.Min(1f, t / 0.10f) * (1f - t) * (1f - t),
    };

    /// <summary>Removes every particle of every category (save loaded, scene reset).</summary>
    public void Clear()
    {
        Array.Clear(_pool);
        Array.Clear(_live);
        Array.Clear(_ownerLive);
        Array.Clear(_cursor);
    }

    /// <summary>Removes every particle farther than <paramref name="keepRadiusMeters"/> from <paramref name="center"/> (teleport).</summary>
    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        float keepSq = keepRadiusMeters * keepRadiusMeters;
        for (int c = 0; c < _start.Length; c++)
        {
            int end = _start[c] + _capacity[c];
            for (int i = _start[c]; i < end; i++)
            {
                ref var p = ref _pool[i];
                if (!p.Alive)
                    continue;
                float dx = p.Pos.X - center.X;
                float dz = p.Pos.Z - center.Z;
                if (dx * dx + dz * dz > keepSq)
                    Retire(ref p, c);
            }
        }
    }

    internal float NextRange(float min, float max) => MathHelper.Lerp(min, max, (float)_rng.NextDouble());
    internal float NextSigned(float amp) => ((float)_rng.NextDouble() * 2f - 1f) * amp;
    internal float NextAngle() => (float)_rng.NextDouble() * MathHelper.TwoPi;

    internal Vector3 RandomHorizontal(float speedMin, float speedMax, float upMin, float upMax)
    {
        float ang = NextAngle();
        float spd = NextRange(speedMin, speedMax);
        return new Vector3(MathF.Cos(ang) * spd, NextRange(upMin, upMax), MathF.Sin(ang) * spd);
    }

    internal Vector3 RandomSphere(float radius) =>
        new(NextSigned(radius), NextSigned(radius * 0.7f), NextSigned(radius));
}

/// <summary>
/// The textures and cells particles draw from: the impact atlas (<c>vfx_impact_particles</c>), the skill atlas
/// (<c>vfx_five_elements</c>) and a soft glow. Cells are looked up by the sprite ids the sheets' JSON declares.
/// </summary>
public sealed class ParticleSheets
{
    /// <summary>Cell id in the sheet JSON for each sprite (asset metadata ids, not content ids).</summary>
    internal static readonly IReadOnlyDictionary<ParticleSprite, string> CellIds = new Dictionary<ParticleSprite, string>
    {
        [ParticleSprite.Puff] = "puff",
        [ParticleSprite.Spark] = "spark",
        [ParticleSprite.Leaf] = "leaf",
        [ParticleSprite.Shard] = "shard",
        [ParticleSprite.Ring] = "ring",
        [ParticleSprite.StarFlash] = "star_flash",
        [ParticleSprite.Mote] = "mote",
        [ParticleSprite.Petal] = "petal",
        [ParticleSprite.RainStreak] = "rain_streak",
        [ParticleSprite.WaterRipple] = "ripple_ring",
        [ParticleSprite.OzoneSmoke] = "ozone_smoke",
        [ParticleSprite.ElectricArc] = "electric_arc",
        [ParticleSprite.GlowCore] = "glow_core",
    };

    /// <summary>Bubble frames by life share: forming, swelling, stretching, popped.</summary>
    internal static readonly string[] BubbleFrameIds = ["bubble_0", "bubble_1", "bubble_2", "bubble_3"];

    private static readonly int SpriteCount = Enum.GetValues<ParticleSprite>().Length;

    private readonly Texture2D?[] _textures = new Texture2D?[SpriteCount];
    private readonly Rectangle?[] _cells = new Rectangle?[SpriteCount];
    private readonly Rectangle[] _bubbleFrames = new Rectangle[4];
    private Texture2D? _bubbleTexture;

    internal void Assign(ParticleSprite sprite, Texture2D texture, Rectangle? cell)
    {
        _textures[(int)sprite] = texture;
        _cells[(int)sprite] = cell;
    }

    internal void AssignBubbleFrames(Texture2D texture, ReadOnlySpan<Rectangle> frames)
    {
        _bubbleTexture = texture;
        for (int i = 0; i < _bubbleFrames.Length; i++)
            _bubbleFrames[i] = frames[Math.Min(i, frames.Length - 1)];
        _textures[(int)ParticleSprite.Bubble] = texture;
    }

    /// <summary>True when <paramref name="sprite"/> has a texture; false means its sheet is missing and it is skipped.</summary>
    public bool Has(ParticleSprite sprite) => _textures[(int)sprite] is not null;

    internal bool TryResolve(ParticleSprite sprite, float lifeShare, out Texture2D texture, out Rectangle? cell)
    {
        if (sprite == ParticleSprite.Bubble && _bubbleTexture is not null)
        {
            texture = _bubbleTexture;
            int frame = lifeShare < 0.28f ? 0 : lifeShare < 0.56f ? 1 : lifeShare < 0.80f ? 2 : 3;
            cell = _bubbleFrames[frame];
            return true;
        }

        var tex = _textures[(int)sprite];
        if (tex is null)
        {
            texture = null!;
            cell = null;
            return false;
        }
        texture = tex;
        cell = _cells[(int)sprite];
        return true;
    }
}
