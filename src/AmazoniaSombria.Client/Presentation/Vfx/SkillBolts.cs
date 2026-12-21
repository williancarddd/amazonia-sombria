using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Jagged multi-layer lightning ribbons (outer glow, plasma halo, white core, crackling forks) whose shape re-rolls a
/// few times per second so the bolt flickers.
/// </summary>
internal sealed class SkillBolts
{
    private const int Capacity = 32;
    private const float JitterIntervalSeconds = 0.04f;

    private struct Entry
    {
        public bool Alive;
        public Vector3 Start;
        public Vector3 End;
        public float Age;
        public float Duration;
        public float CoreWidth;
        public float HaloWidth;
        public float OuterWidth;
        public float JitterAmplitude;
        public float SeedTimer;
        public int Seed;
        public int Segments;
        public Color CoreColor;
        public Color HaloColor;
        public Color OuterColor;
    }

    /// <summary>Widths and colours of one bolt.</summary>
    public readonly record struct BoltLook(
        float CoreWidth,
        float HaloWidth,
        float OuterWidth,
        float JitterAmplitude,
        int Segments,
        Color CoreColor,
        Color HaloColor,
        Color OuterColor);

    private readonly SkillVfxContext _ctx;
    private readonly Entry[] _entries = new Entry[Capacity];
    private int _cursor;

    public SkillBolts(SkillVfxContext ctx) => _ctx = ctx;

    public void Spawn(Vector3 start, Vector3 end, float duration, in BoltLook look)
    {
        ref var bolt = ref SkillVfxContext.AllocSlot(_entries, ref _cursor);
        bolt = new Entry
        {
            Alive = true,
            Start = start,
            End = end,
            Duration = duration,
            CoreWidth = look.CoreWidth,
            HaloWidth = look.HaloWidth,
            OuterWidth = look.OuterWidth,
            JitterAmplitude = look.JitterAmplitude,
            Seed = _ctx.Rng.Next(1, int.MaxValue),
            Segments = look.Segments,
            CoreColor = look.CoreColor,
            HaloColor = look.HaloColor,
            OuterColor = look.OuterColor,
        };
    }

    public void Update(float dt)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var b = ref _entries[i];
            if (!b.Alive)
                continue;

            b.Age += dt;
            if (b.Age >= b.Duration)
            {
                b.Alive = false;
                continue;
            }

            b.SeedTimer += dt;
            if (b.SeedTimer >= JitterIntervalSeconds)
            {
                b.SeedTimer -= JitterIntervalSeconds;
                b.Seed = unchecked(b.Seed * 1664525 + 1013904223);
            }
        }
    }

    public void QueueAdditive(IBillboardSink batch, TopDownCamera cam, Texture2D tex)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref readonly var b = ref _entries[i];
            if (b.Alive)
                QueueBolt(batch, cam, tex, in b);
        }
    }

    private void QueueBolt(IBillboardSink batch, TopDownCamera cam, Texture2D tex, in Entry b)
    {
        float tLife = Math.Clamp(b.Age / b.Duration, 0f, 1f);
        // Full brightness at once, violent flicker, then a clean snap out.
        float flicker = 0.80f + 0.20f * HashSigned(b.Seed, 97);
        float alpha = MathF.Pow(1f - tLife, 0.72f) * flicker;
        if (alpha <= 0.02f)
            return;

        Vector3 delta = b.End - b.Start;
        float totalLen = delta.Length();
        if (totalLen < 0.05f)
            return;

        Vector3 dir = delta / totalLen;
        Vector3 perp1 = Vector3.Cross(dir, Vector3.Up);
        perp1 = perp1.LengthSquared() < 1e-4f ? Vector3.UnitX : Vector3.Normalize(perp1);
        Vector3 perp2 = Vector3.Normalize(Vector3.Cross(perp1, dir));

        int segs = Math.Clamp(b.Segments, 2, 16);
        float widthScale = MathHelper.Lerp(1.18f, 0.52f, tLife);

        Vector4 beam = _ctx.UvPlasmaBeam;
        Vector4 fork = _ctx.UvLightningBolt;

        Color outerTint = b.OuterColor * (alpha * 0.72f);
        Color haloTint = b.HaloColor * (alpha * 0.95f);
        Color coreTint = b.CoreColor * alpha;

        Vector3 prevPt = b.Start;
        for (int s = 1; s <= segs; s++)
        {
            float frac = (float)s / segs;
            Vector3 currPt = Vector3.Lerp(b.Start, b.End, frac);
            if (s < segs)
            {
                float env = MathF.Sin(frac * MathF.PI);
                float j1 = HashSigned(b.Seed, s * 13 + 3) * b.JitterAmplitude * env;
                float j2 = HashSigned(b.Seed, s * 29 + 7) * (b.JitterAmplitude * 0.58f) * env;
                currPt += perp1 * j1 + perp2 * j2;
            }

            Vector3 segDir = currPt - prevPt;
            if (segDir.LengthSquared() > 1e-6f)
            {
                Vector3 side = Vector3.Cross(segDir, cam.Forward);
                side = side.LengthSquared() < 1e-6f ? cam.Right : Vector3.Normalize(side);

                float u0 = beam.X + ((float)(s - 1) / segs) * beam.Z;
                float u1 = beam.X + frac * beam.Z;
                var uv0 = new Vector2(u0, beam.Y);
                var uv1 = new Vector2(u1, beam.Y);
                var uv2 = new Vector2(u1, beam.Y + beam.W);
                var uv3 = new Vector2(u0, beam.Y + beam.W);

                float bu0 = fork.X + ((float)(s - 1) / segs) * fork.Z;
                float bu1 = fork.X + frac * fork.Z;
                var buv0 = new Vector2(bu0, fork.Y);
                var buv1 = new Vector2(bu1, fork.Y);
                var buv2 = new Vector2(bu1, fork.Y + fork.W);
                var buv3 = new Vector2(bu0, fork.Y + fork.W);

                AddRibbonSegment(batch, cam, tex, prevPt, currPt, side * (b.OuterWidth * 0.65f * widthScale), uv0, uv1, uv2, uv3, outerTint);
                AddRibbonSegment(batch, cam, tex, prevPt, currPt, side * (b.HaloWidth * 0.68f * widthScale), uv0, uv1, uv2, uv3, haloTint);
                AddRibbonSegment(batch, cam, tex, prevPt, currPt, side * (b.CoreWidth * 0.72f * widthScale), uv0, uv1, uv2, uv3, coreTint);
                AddRibbonSegment(batch, cam, tex, prevPt, currPt, side * (b.OuterWidth * 0.85f * widthScale), buv0, buv1, buv2, buv3, coreTint);
            }

            prevPt = currPt;
        }
    }

    private static void AddRibbonSegment(IBillboardSink batch, TopDownCamera cam, Texture2D tex, Vector3 a, Vector3 b,
        Vector3 halfSide, Vector2 uv0, Vector2 uv1, Vector2 uv2, Vector2 uv3, Color color) =>
        batch.AddQuad3D(tex, a + halfSide, b + halfSide, b - halfSide, a - halfSide, uv0, uv1, uv2, uv3, color, cam, additive: true);

    private static float HashSigned(int seed, int salt)
    {
        unchecked
        {
            uint h = (uint)(seed ^ (salt * 374761393));
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return ((h & 0xFFFFu) / 32767.5f) - 1f;
        }
    }

    public void Clear() => Array.Clear(_entries);

    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Alive && Vector3.DistanceSquared(_entries[i].Start, center) > keepRadiusMeters * keepRadiusMeters)
                _entries[i].Alive = false;
        }
    }
}
