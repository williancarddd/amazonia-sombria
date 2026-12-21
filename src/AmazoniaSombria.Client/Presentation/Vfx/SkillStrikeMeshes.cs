using AmazoniaSombria.Client.Rendering.Camera;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Volumetric strike meshes drawn with the surface shader in the CustomEffects pass: tall spinning lightning pillars
/// (<c>vfx_pillar.obj</c>, base radius 0.5, height 1) and expanding bevelled shockwave collars (<c>vfx_ring.obj</c>,
/// outer radius 1, height 0.12).
/// </summary>
internal sealed class SkillStrikeMeshes
{
    private const int PillarCapacity = 24;
    private const int RingCapacity = 24;

    private struct Pillar
    {
        public bool Alive;
        public Vector3 Position;
        public float Age;
        public float Duration;
        public float RadiusStart;
        public float RadiusEnd;
        public float Height;
        public float Yaw;
        public float SpinSpeed;
        public Color ColorDark;
        public Color ColorMid;
        public Color ColorHot;
    }

    private struct ShockRing
    {
        public bool Alive;
        public Vector3 Center;
        public float Age;
        public float Duration;
        public float RadiusStart;
        public float RadiusEnd;
        public float HeightScale;
        public float Yaw;
        public float SpinSpeed;
        public Color ColorDark;
        public Color ColorMid;
        public Color ColorHot;
    }

    private readonly SkillVfxContext _ctx;
    private readonly Pillar[] _pillars = new Pillar[PillarCapacity];
    private readonly ShockRing[] _rings = new ShockRing[RingCapacity];
    private int _pillarCursor;
    private int _ringCursor;

    public SkillStrikeMeshes(SkillVfxContext ctx) => _ctx = ctx;

    public void SpawnPillar(Vector3 position, float height, float radiusStart, float radiusEnd, Color dark, Color mid, Color hot)
    {
        ref var pillar = ref SkillVfxContext.AllocSlot(_pillars, ref _pillarCursor);
        pillar = new Pillar
        {
            Alive = true,
            Position = position,
            Duration = 0.42f,
            RadiusStart = radiusStart,
            RadiusEnd = radiusEnd,
            Height = height,
            Yaw = _ctx.NextFloat(0f, MathF.Tau),
            SpinSpeed = _ctx.NextFloat(4.5f, 7.2f) * (_ctx.Rng.Next(2) == 0 ? 1f : -1f),
            ColorDark = dark,
            ColorMid = mid,
            ColorHot = hot,
        };
    }

    public void SpawnShockRing(Vector3 center, float radiusStart, float radiusEnd, float heightScale, float duration,
        float spinSpeed, Color dark, Color mid, Color hot)
    {
        ref var ring = ref SkillVfxContext.AllocSlot(_rings, ref _ringCursor);
        ring = new ShockRing
        {
            Alive = true,
            Center = center,
            Duration = duration,
            RadiusStart = radiusStart,
            RadiusEnd = radiusEnd,
            HeightScale = heightScale,
            Yaw = _ctx.NextFloat(0f, MathF.Tau),
            SpinSpeed = spinSpeed,
            ColorDark = dark,
            ColorMid = mid,
            ColorHot = hot,
        };
    }

    public void Update(float dt)
    {
        for (int i = 0; i < _pillars.Length; i++)
        {
            ref var p = ref _pillars[i];
            if (!p.Alive)
                continue;
            p.Age += dt;
            p.Yaw += p.SpinSpeed * dt;
            if (p.Age >= p.Duration)
                p.Alive = false;
        }

        for (int i = 0; i < _rings.Length; i++)
        {
            ref var r = ref _rings[i];
            if (!r.Alive)
                continue;
            r.Age += dt;
            r.Yaw += r.SpinSpeed * dt;
            if (r.Age >= r.Duration)
                r.Alive = false;
        }
    }

    public void DrawVolumetric(TopDownCamera cam, Texture2D mask, Texture2D? noise)
    {
        float clock = _ctx.Clock;
        if (_ctx.Atlas.PillarMesh is { } pillarMesh)
        {
            for (int i = 0; i < _pillars.Length; i++)
            {
                ref readonly var p = ref _pillars[i];
                if (!p.Alive)
                    continue;

                float t = Math.Clamp(p.Age / p.Duration, 0f, 1f);
                float punch = t < 0.15f ? MathHelper.Lerp(1.25f, 1.0f, t / 0.15f) : 1f;
                float radius = MathHelper.Lerp(p.RadiusStart, p.RadiusEnd, t) * punch;
                float fade = 1f - t * t;
                float dissolve = t > 0.30f ? MathHelper.Lerp(0.04f, 0.88f, (t - 0.30f) / 0.70f) : 0.04f;
                float xzScale = radius * 2.0f;
                Matrix world =
                    Matrix.CreateScale(xzScale, p.Height, xzScale) *
                    Matrix.CreateRotationY(p.Yaw) *
                    Matrix.CreateTranslation(p.Position + Vector3.Up * 0.04f);

                var drawParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
                {
                    MaskTexture = mask,
                    NoiseTexture = noise,
                    MaskUvRect = _ctx.UvLightningPillar,
                    Time = clock + i * 0.43f,
                    Dissolve = dissolve,
                    EdgeSoftness = 0.09f,
                    GlowBoost = 1.65f * fade + 0.35f,
                    ScrollParams = new Vector4(0.25f, -3.6f, -0.35f, -2.4f),
                    DistortStrength = 0.065f,
                    NoiseScale = 2.4f,
                    RimWidth = 0.12f,
                    Additive = true,
                    ColorDark = SkillVfxPresets.ToShaderVec4(p.ColorDark, fade),
                    ColorMid = SkillVfxPresets.ToShaderVec4(p.ColorMid, 1.15f),
                    ColorHot = SkillVfxPresets.ToShaderVec4(p.ColorHot, 10.0f),
                };
                _ctx.Surface.DrawMesh(cam, pillarMesh, world, in drawParams);
            }
        }

        if (_ctx.Atlas.RingMesh is { } ringMesh)
        {
            for (int i = 0; i < _rings.Length; i++)
            {
                ref readonly var r = ref _rings[i];
                if (!r.Alive)
                    continue;

                float t = Math.Clamp(r.Age / r.Duration, 0f, 1f);
                float ease = 1f - (1f - t) * (1f - t);
                float radius = MathHelper.Lerp(r.RadiusStart, r.RadiusEnd, ease);
                float heightScale = r.HeightScale * MathHelper.Lerp(1.15f, 0.55f, t);
                float fade = (1f - t) * (1f - t * 0.4f);
                Matrix world =
                    Matrix.CreateScale(radius, heightScale, radius) *
                    Matrix.CreateRotationY(r.Yaw) *
                    Matrix.CreateTranslation(r.Center);

                var drawParams = new SkillVfxSurfaceRenderer.SurfaceDrawParams
                {
                    MaskTexture = mask,
                    NoiseTexture = noise,
                    MaskUvRect = _ctx.UvPlasmaBeam,
                    Time = clock + i * 0.67f,
                    Dissolve = MathHelper.Lerp(0.06f, 0.86f, t * t),
                    EdgeSoftness = 0.10f,
                    GlowBoost = 1.40f * fade + 0.25f,
                    ScrollParams = new Vector4(1.4f, 0.2f, -1.1f, -0.3f),
                    DistortStrength = 0.055f,
                    NoiseScale = 2.6f,
                    RimWidth = 0.14f,
                    Additive = true,
                    ColorDark = SkillVfxPresets.ToShaderVec4(r.ColorDark, fade),
                    ColorMid = SkillVfxPresets.ToShaderVec4(r.ColorMid, 1.10f),
                    ColorHot = SkillVfxPresets.ToShaderVec4(r.ColorHot, 8.5f),
                };
                _ctx.Surface.DrawMesh(cam, ringMesh, world, in drawParams);
            }
        }
    }

    public void Clear()
    {
        Array.Clear(_pillars);
        Array.Clear(_rings);
    }

    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        float keepSq = keepRadiusMeters * keepRadiusMeters;
        for (int i = 0; i < _pillars.Length; i++)
        {
            if (_pillars[i].Alive && Vector3.DistanceSquared(_pillars[i].Position, center) > keepSq)
                _pillars[i].Alive = false;
        }
        for (int i = 0; i < _rings.Length; i++)
        {
            if (_rings[i].Alive && Vector3.DistanceSquared(_rings[i].Center, center) > keepSq)
                _rings[i].Alive = false;
        }
    }
}
