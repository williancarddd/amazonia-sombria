using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Living ground zones: a shader surface (puddle, mist swirl, ember bed…) with a spinning perimeter ring, plus what the
/// zone keeps emitting (<see cref="ZoneAmbient"/>). A zone's life follows simulated time, like the gameplay zone it
/// shows; its emitters follow real time so a hit-stop never makes them burst afterwards.
/// </summary>
internal sealed class SkillZones
{
    public const float RevealSeconds = 0.28f;
    public const float FadeOutSeconds = 0.75f;
    public const float ConductFlashSeconds = 1.15f;

    private const int Capacity = 16;

    /// <summary>Forest-floor leaf tones the gust whirls up, nudged toward its water-green by the style.</summary>
    private static readonly Color[] GustLeafTints =
    [
        new(104, 132, 58),
        new(126, 148, 64),
        new(88, 116, 54),
        new(150, 142, 62),
    ];

    private struct Entry
    {
        public bool Alive;
        public bool Expiring;
        public int ZoneId;
        public Vector3 Center;
        public float RadiusMeters;
        public float Age;
        public float Duration;
        public float FadeOutAge;
        public float ConductFlashRemaining;
        public float BubbleEmitAccum;
        public float RainEmitAccum;
        public float AmbientEmitAccum;
        public float RandomYaw;
        public Vector4 SurfaceUv;
        public Vector4 RingUv;
        public SkillVfxPresets.GroundZoneStyle Style;
    }

    private readonly SkillVfxContext _ctx;
    private readonly Entry[] _entries = new Entry[Capacity];
    private int _cursor;

    public SkillZones(SkillVfxContext ctx) => _ctx = ctx;

    /// <summary>Shows zone <paramref name="zoneId"/> (re-using its slot when the same zone is re-cast) and returns its ground centre.</summary>
    public Vector3 Spawn(int zoneId, Vector3 center, float radiusMeters, float durationSeconds, in SkillVfxPresets.GroundZoneStyle style)
    {
        int slot = -1;
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Alive && _entries[i].ZoneId == zoneId)
            {
                slot = i;
                break;
            }
        }
        if (slot < 0)
            slot = FindFreeOrNext();

        center.Y = _ctx.GroundY(center.X, center.Z, center.Y);
        _entries[slot] = new Entry
        {
            Alive = true,
            ZoneId = zoneId,
            Center = center,
            RadiusMeters = MathF.Max(0.5f, radiusMeters),
            Duration = MathF.Max(0.25f, durationSeconds),
            RandomYaw = _ctx.NextFloat(0f, MathF.Tau),
            SurfaceUv = _ctx.Atlas.GetUvRect(style.SurfaceMaskId),
            RingUv = _ctx.Atlas.GetUvRect(style.RingMaskId),
            Style = style,
        };
        return center;
    }

    public void Expire(int zoneId)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var z = ref _entries[i];
            if (z.Alive && z.ZoneId == zoneId)
            {
                if (!z.Expiring)
                {
                    z.Expiring = true;
                    z.FadeOutAge = 0f;
                }
                return;
            }
        }
    }

    /// <summary>Electrifies zone <paramref name="zoneId"/>; returns its style, or false when it is not shown.</summary>
    public bool TryConduct(int zoneId, out SkillVfxPresets.GroundZoneStyle style)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var z = ref _entries[i];
            if (z.Alive && z.ZoneId == zoneId)
            {
                z.ConductFlashRemaining = ConductFlashSeconds;
                style = z.Style;
                return true;
            }
        }
        style = default;
        return false;
    }

    public void Update(float simulatedDt, float realDt, bool emit)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            ref var z = ref _entries[i];
            if (!z.Alive)
                continue;

            z.Age += simulatedDt;
            if (z.ConductFlashRemaining > 0f)
                z.ConductFlashRemaining = MathF.Max(0f, z.ConductFlashRemaining - realDt);

            if (!z.Expiring && z.Age >= z.Duration)
            {
                z.Expiring = true;
                z.FadeOutAge = 0f;
            }

            if (z.Expiring)
            {
                z.FadeOutAge += realDt;
                if (z.FadeOutAge >= FadeOutSeconds)
                    z.Alive = false;
                continue;
            }

            if (emit)
                Emit(ref z, realDt);
        }
    }

    private void Emit(ref Entry z, float dt)
    {
        switch (z.Style.Ambient)
        {
            case ZoneAmbient.RainAndBubbles:
                EmitWet(ref z, dt);
                break;

            case ZoneAmbient.Mist:
            {
                // Low vapour wisps creeping over the zone and a few pale motes: humid, but nothing to conduct.
                z.AmbientEmitAccum += dt;
                const float wispInterval = 0.12f;
                while (z.AmbientEmitAccum >= wispInterval)
                {
                    z.AmbientEmitAccum -= wispInterval;
                    Vector3 pt = _ctx.RandomPointInCircle(z.Center, z.RadiusMeters * 0.92f) + Vector3.Up * _ctx.NextFloat(0.10f, 0.45f);
                    _ctx.SpawnMistWisp(pt, z.Style.SurfaceMid);
                    if (_ctx.Rng.NextDouble() < 0.25)
                    {
                        _ctx.SpawnSpark(pt + Vector3.Up * 0.3f,
                            new Vector3(_ctx.NextFloat(-0.25f, 0.25f), _ctx.NextFloat(0.3f, 0.7f), _ctx.NextFloat(-0.25f, 0.25f)),
                            z.Style.SurfaceHot, z.Style.SurfaceMid, _ctx.NextFloat(0.10f, 0.18f), _ctx.NextFloat(0.6f, 1.0f));
                    }
                }
                break;
            }

            case ZoneAmbient.Gust:
                EmitGust(ref z, dt);
                break;

            default:
            {
                // Rising elemental motes.
                z.AmbientEmitAccum += dt;
                if (z.AmbientEmitAccum >= 0.16f)
                {
                    z.AmbientEmitAccum -= 0.16f;
                    Vector3 pt = _ctx.RandomPointInCircle(z.Center, z.RadiusMeters * 0.88f) + Vector3.Up * 0.16f;
                    _ctx.SpawnSpark(pt,
                        new Vector3(_ctx.NextFloat(-0.35f, 0.35f), _ctx.NextFloat(0.8f, 1.8f), _ctx.NextFloat(-0.35f, 0.35f)),
                        z.Style.SurfaceHot, z.Style.SurfaceMid, _ctx.NextFloat(0.16f, 0.32f), _ctx.NextFloat(0.55f, 0.95f));
                }
                break;
            }
        }
    }

    /// <summary>
    /// The gust whirl (V73): wind streaks and soft swooshes along three arms that sweep round with the rim, leaves riding
    /// them and a fine spray flung off the edge, all turning the way the ring spins. Nothing lands as a ripple and
    /// nothing falls as rain.
    /// </summary>
    private void EmitGust(ref Entry z, float dt)
    {
        // A gust has no rain or bubbles, so their accumulators pace the streaks and the leaves.
        const float streakInterval = 0.034f; // ~29 streaks per second
        const int arms = 3;
        float spinSign = z.Style.RingSpinSpeed < 0f ? -1f : 1f;
        float sweep = z.RandomYaw + z.Age * z.Style.RingSpinSpeed;

        z.RainEmitAccum += dt;
        while (z.RainEmitAccum >= streakInterval)
        {
            z.RainEmitAccum -= streakInterval;
            int arm = _ctx.Rng.Next(arms);
            float r = z.RadiusMeters * _ctx.NextFloat(0.35f, 0.95f);
            // Inner points lag behind on their arm, so the streaks trace a spiral rather than spokes. The angle grows the
            // way the disc yaw turns (+X toward -Z), so the arms sweep with the rim and the vortex.
            float angle = sweep + arm * (MathF.Tau / arms) - (r / z.RadiusMeters) * 0.9f * spinSign + _ctx.NextFloat(-0.35f, 0.35f);
            var offset = new Vector3(MathF.Cos(angle) * r, 0f, -MathF.Sin(angle) * r);
            Vector3 tangent = SkillVfxContext.SpinTangent(offset) * spinSign;
            Vector3 inward = -offset / MathF.Max(r, 0.01f);
            Vector3 pos = z.Center + offset;
            pos.Y = _ctx.GroundY(pos.X, pos.Z, z.Center.Y) + _ctx.NextFloat(0.15f, 0.95f);
            Vector3 vel = tangent * _ctx.NextFloat(5.5f, 8.5f) + inward * _ctx.NextFloat(0.4f, 1.2f) + Vector3.Up * _ctx.NextFloat(0.1f, 0.5f);
            Color col = Color.Lerp(z.Style.SurfaceHot, z.Style.RingMid, _ctx.NextFloat(0f, 0.45f));
            if (_ctx.Rng.NextDouble() < 0.45)
                _ctx.SpawnWindSwoosh(pos, vel * 0.85f, z.Style.RingMid, _ctx.NextFloat(0.30f, 0.45f));
            else
                _ctx.SpawnWindStreak(pos, vel, col, _ctx.NextFloat(0.16f, 0.28f));
        }

        const float leafInterval = 0.15f; // ~7 leaves per second
        z.BubbleEmitAccum += dt;
        while (z.BubbleEmitAccum >= leafInterval)
        {
            z.BubbleEmitAccum -= leafInterval;
            Vector3 pt = _ctx.RandomPointInCircle(z.Center, z.RadiusMeters * 0.85f);
            Vector3 offset = pt - z.Center;
            offset.Y = 0f;
            Vector3 tangent = SkillVfxContext.SpinTangent(offset) * spinSign;
            Vector3 vel = tangent * _ctx.NextFloat(3.0f, 4.6f) + Vector3.Up * _ctx.NextFloat(1.0f, 1.8f);
            Color leaf = Color.Lerp(GustLeafTints[_ctx.Rng.Next(GustLeafTints.Length)], z.Style.SurfaceMid, 0.25f);
            _ctx.SpawnWhirlLeaf(pt + Vector3.Up * _ctx.NextFloat(0.10f, 0.35f), vel, leaf);
        }

        const float sprayInterval = 0.15f; // ~7 droplets per second, flung off the rim
        z.AmbientEmitAccum += dt;
        while (z.AmbientEmitAccum >= sprayInterval)
        {
            z.AmbientEmitAccum -= sprayInterval;
            float angle = _ctx.NextFloat(0f, MathF.Tau);
            var offset = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * (z.RadiusMeters * _ctx.NextFloat(0.75f, 0.98f));
            Vector3 tangent = SkillVfxContext.SpinTangent(offset) * spinSign;
            Vector3 outward = offset / MathF.Max(offset.Length(), 0.01f);
            Vector3 pos = z.Center + offset;
            pos.Y = _ctx.GroundY(pos.X, pos.Z, z.Center.Y) + _ctx.NextFloat(0.2f, 0.6f);
            Vector3 vel = tangent * _ctx.NextFloat(2.4f, 3.6f) + outward * _ctx.NextFloat(0.8f, 1.6f) + Vector3.Up * _ctx.NextFloat(1.2f, 2.2f);
            _ctx.SpawnSpark(pos, vel, z.Style.RingHot, z.Style.SurfaceMid, _ctx.NextFloat(0.10f, 0.16f), _ctx.NextFloat(0.35f, 0.6f));
        }
    }

    private void EmitWet(ref Entry z, float dt)
    {
        // ~10.5 bursting bubbles per second.
        z.BubbleEmitAccum += dt;
        const float bubbleInterval = 0.095f;
        while (z.BubbleEmitAccum >= bubbleInterval)
        {
            z.BubbleEmitAccum -= bubbleInterval;
            Vector3 pt = _ctx.RandomPointInCircle(z.Center, z.RadiusMeters * 0.88f);
            Color bubbleCol = z.ConductFlashRemaining > 0f ? Color.Lerp(z.Style.BubbleColor, z.Style.ConductHot, 0.7f) : z.Style.BubbleColor;
            _ctx.SpawnBubble(pt + Vector3.Up * SkillVfxContext.BubbleOffsetY, bubbleCol, _ctx.NextFloat(0.24f, 0.54f), _ctx.NextFloat(0.42f, 0.58f));
        }

        // ~24 slanted rain streaks per second falling into the circle.
        z.RainEmitAccum += dt;
        const float rainInterval = 0.042f;
        while (z.RainEmitAccum >= rainInterval)
        {
            z.RainEmitAccum -= rainInterval;
            Vector3 landing = _ctx.RandomPointInCircle(z.Center, z.RadiusMeters * 0.94f);
            float dropHeight = _ctx.NextFloat(3.2f, 4.5f);
            var rainVel = new Vector3(_ctx.NextFloat(0.85f, 1.35f), _ctx.NextFloat(-12.5f, -10.5f), _ctx.NextFloat(0.35f, 0.75f));
            float fallTime = dropHeight / MathF.Abs(rainVel.Y);
            var spawnPos = new Vector3(landing.X - rainVel.X * fallTime, z.Center.Y + dropHeight, landing.Z - rainVel.Z * fallTime);
            Color rainCol = z.ConductFlashRemaining > 0f ? Color.Lerp(z.Style.RainColor, z.Style.ConductHot, 0.6f) : z.Style.RainColor;
            _ctx.SpawnRainStreak(spawnPos, rainVel, z.Center.Y + SkillVfxContext.RippleAndShockOffsetY, rainCol, fallTime + 0.08f);
        }

        // Crackling residual arcs while electrified.
        if (z.ConductFlashRemaining > 0.05f)
        {
            z.AmbientEmitAccum += dt;
            if (z.AmbientEmitAccum >= 0.065f)
            {
                z.AmbientEmitAccum = 0f;
                Vector3 pt = _ctx.RandomPointInCircle(z.Center, z.RadiusMeters * 0.90f) + Vector3.Up * _ctx.NextFloat(0.18f, 0.55f);
                _ctx.SpawnArcFlash(pt, z.Style.ConductHot, z.Style.ConductGold, 0.36f, 0.72f, 0.22f);
            }
        }
    }

    public void DrawGround(TopDownCamera cam, Texture2D mask, Texture2D? noise)
    {
        float clock = _ctx.Clock;
        for (int i = 0; i < _entries.Length; i++)
        {
            ref readonly var z = ref _entries[i];
            if (!z.Alive)
                continue;

            float revealT = Math.Clamp(z.Age / RevealSeconds, 0f, 1f);
            float revealEase = 1f - (1f - revealT) * (1f - revealT);
            float fadeT = z.Expiring ? Math.Clamp(z.FadeOutAge / FadeOutSeconds, 0f, 1f) : 0f;
            float fadeOut = 1f - fadeT;
            float conductT = z.ConductFlashRemaining > 0f ? Math.Clamp(z.ConductFlashRemaining / ConductFlashSeconds, 0f, 1f) : 0f;

            float dissolve = z.Expiring ? MathHelper.Lerp(0.02f, 0.92f, fadeT * fadeT) : MathHelper.Lerp(0.85f, 0.02f, revealEase);
            float rimWidth = z.Expiring ? MathHelper.Lerp(z.Style.RimWidth, 0.24f, fadeT) : MathHelper.Lerp(0.24f, z.Style.RimWidth, revealEase);

            Color surfaceMid = conductT > 0f ? Color.Lerp(z.Style.SurfaceMid, z.Style.ConductHot, conductT * 0.58f) : z.Style.SurfaceMid;
            Color surfaceHot = conductT > 0f ? Color.Lerp(z.Style.SurfaceHot, z.Style.ConductGold, conductT * 0.65f) : z.Style.SurfaceHot;
            Vector4 scroll = conductT > 0f ? z.Style.ScrollParams * (1f + conductT * 1.9f) : z.Style.ScrollParams;

            var surfaceParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
            {
                MaskTexture = mask,
                NoiseTexture = noise,
                MaskUvRect = z.SurfaceUv,
                Time = clock + z.ZoneId * 1.37f,
                Dissolve = dissolve,
                EdgeSoftness = 0.09f,
                GlowBoost = z.Style.GlowBoost + conductT * 1.15f,
                ScrollParams = scroll,
                DistortStrength = z.Style.DistortStrength * (1f + conductT * 0.45f),
                NoiseScale = z.Style.NoiseScale,
                RimWidth = rimWidth + conductT * 0.08f,
                Additive = false,
                ColorDark = SkillVfxPresets.ToShaderVec4(z.Style.SurfaceDark, z.Style.SurfaceOpacity * fadeOut),
                ColorMid = SkillVfxPresets.ToShaderVec4(surfaceMid, z.Style.CellularStrength + conductT * 0.65f),
                ColorHot = SkillVfxPresets.ToShaderVec4(surfaceHot, z.Style.PulseSpeed + conductT * 6.0f),
            };

            float discRadius = z.RadiusMeters * 1.08f * MathHelper.Lerp(0.86f, 1f, revealEase);
            _ctx.Surface.DrawGroundDisc(cam, z.Center + Vector3.Up * SkillVfxContext.ZoneSurfaceOffsetY, discRadius,
                z.RandomYaw + z.Age * z.Style.SurfaceSpinSpeed, in surfaceParams);

            // Spinning perimeter ring.
            Color ringMid = conductT > 0f ? Color.Lerp(z.Style.RingMid, z.Style.ConductGold, conductT * 0.82f) : z.Style.RingMid;
            Color ringHot = conductT > 0f ? Color.Lerp(z.Style.RingHot, z.Style.ConductHot, conductT) : z.Style.RingHot;
            float ringSpin = z.Style.RingSpinSpeed * (1f + conductT * 2.8f);
            float ringAlpha = z.Style.RingOpacity * revealEase * (fadeOut * fadeOut) * (0.85f + 0.15f * MathF.Sin(z.Age * 3.4f));

            var ringParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
            {
                MaskTexture = mask,
                NoiseTexture = noise,
                MaskUvRect = z.RingUv,
                Time = clock + z.ZoneId * 0.71f,
                Dissolve = MathHelper.Lerp(0.45f, 0.06f, revealEase) + fadeT * 0.65f,
                EdgeSoftness = 0.08f,
                GlowBoost = 0.95f + conductT * 1.25f,
                ScrollParams = new Vector4(0.14f, -0.10f, -0.12f, 0.16f),
                DistortStrength = 0.022f + conductT * 0.020f,
                NoiseScale = 2.1f,
                RimWidth = 0.08f,
                Additive = true,
                ColorDark = SkillVfxPresets.ToShaderVec4(z.Style.RingDark, ringAlpha),
                ColorMid = SkillVfxPresets.ToShaderVec4(ringMid, 0.65f + conductT * 0.75f),
                ColorHot = SkillVfxPresets.ToShaderVec4(ringHot, 3.6f + conductT * 7.5f),
            };

            _ctx.Surface.DrawGroundDisc(cam, z.Center + Vector3.Up * SkillVfxContext.ZoneRingOffsetY, z.RadiusMeters * 1.03f,
                z.RandomYaw + z.Age * ringSpin, in ringParams);
        }
    }

    public void Clear() => Array.Clear(_entries);

    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Alive && Vector3.DistanceSquared(_entries[i].Center, center) > keepRadiusMeters * keepRadiusMeters)
                _entries[i].Alive = false;
        }
    }

    private int FindFreeOrNext()
    {
        for (int i = 0; i < _entries.Length; i++)
        {
            if (!_entries[i].Alive)
                return i;
        }
        int idx = _cursor;
        _cursor = (_cursor + 1) % _entries.Length;
        return idx;
    }
}
