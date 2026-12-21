using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// What every skill effect family shares: the atlas and surface renderer, the ground height, one random source and the
/// skill slice of the shared <see cref="ParticleSystem"/> (bubbles, rain, smoke, sparks, arcs and flashes).
/// </summary>
internal sealed class SkillVfxContext
{
    // Distinct ground offsets keep zones, scorches, rings and telegraphs from z-fighting terrain, water and footprints.
    public const float ZoneSurfaceOffsetY = 0.08f;
    public const float ScorchOffsetY = 0.09f;
    public const float ZoneRingOffsetY = 0.10f;
    public const float TelegraphOffsetY = 0.11f;
    public const float RippleAndShockOffsetY = 0.12f;
    public const float BubbleOffsetY = 0.15f;

    private readonly Func<float, float, float>? _groundHeight;

    public SkillVfxContext(
        SkillVfxAtlas atlas,
        SkillVfxSurfaceRenderer surface,
        ParticleSystem particles,
        Func<float, float, float>? groundHeight,
        int seed)
    {
        Atlas = atlas;
        Surface = surface;
        Particles = particles;
        _groundHeight = groundHeight;
        Rng = new Random(seed);

        UvPuddleMask = atlas.GetUvRect("puddle_mask");
        UvTribalRing = atlas.GetUvRect("tribal_ring");
        UvScorchTrail = atlas.GetUvRect("scorch_trail");
        UvPlasmaBeam = atlas.GetUvRect("plasma_beam");
        UvLightningBolt = atlas.GetUvRect("lightning_bolt");
        UvLightningPillar = atlas.GetUvRect("lightning_pillar");
        UvRippleRing = atlas.GetUvRect("ripple_ring");
        RectGlowCore = atlas.GetSourceRect("glow_core");
        RectElectricArc = atlas.GetSourceRect("electric_arc");
    }

    public SkillVfxAtlas Atlas { get; }
    public SkillVfxSurfaceRenderer Surface { get; }
    public ParticleSystem Particles { get; }
    public Random Rng { get; }

    /// <summary>Shader clock in real seconds (scrolling noise keeps flowing through a hit-stop).</summary>
    public float Clock { get; private set; }

    /// <summary>The ground surfaces and meshes need both the atlas and the shader.</summary>
    public bool CanDrawSurfaces => Surface.IsAvailable && Atlas.AtlasTexture is not null;

    public Vector4 UvPuddleMask { get; }
    public Vector4 UvTribalRing { get; }
    public Vector4 UvScorchTrail { get; }
    public Vector4 UvPlasmaBeam { get; }
    public Vector4 UvLightningBolt { get; }
    public Vector4 UvLightningPillar { get; }
    public Vector4 UvRippleRing { get; }
    public Rectangle RectGlowCore { get; }
    public Rectangle RectElectricArc { get; }

    public void Advance(float realDt) => Clock += realDt;

    public float NextFloat(float min, float max) => min + (float)Rng.NextDouble() * (max - min);

    public float GroundY(float x, float z, float fallback) => _groundHeight?.Invoke(x, z) ?? fallback;

    public Vector3 RandomPointInCircle(Vector3 center, float radius)
    {
        float ang = NextFloat(0f, MathF.Tau);
        float r = MathF.Sqrt((float)Rng.NextDouble()) * radius;
        float x = center.X + MathF.Cos(ang) * r;
        float z = center.Z + MathF.Sin(ang) * r;
        return new Vector3(x, GroundY(x, z, center.Y), z);
    }

    public static Vector3 SafeHorizontal(Vector3 v)
    {
        var flat = new Vector3(v.X, 0f, v.Z);
        float lenSq = flat.LengthSquared();
        return lenSq > 1e-6f ? flat / MathF.Sqrt(lenSq) : Vector3.UnitZ;
    }

    public static ref T AllocSlot<T>(T[] pool, ref int cursor) where T : struct
    {
        int idx = cursor;
        cursor = (cursor + 1) % pool.Length;
        return ref pool[idx];
    }

    // --- skill particles (all in the Skill slice of the shared pool) ---

    public void SpawnBubble(Vector3 pos, Color color, float size, float life) =>
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = new Vector3(0f, NextFloat(0.08f, 0.18f), 0f),
            Life = life,
            SizeStart = size * 0.72f,
            SizeEnd = size * 1.22f,
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(-0.6f, 0.6f),
            Drag = 1.5f,
            AlphaScale = 0.88f,
            ColorStart = color,
            ColorEnd = Color.White,
            Sprite = ParticleSprite.Bubble,
            Fade = ParticleFade.Bubble,
        });

    /// <summary>A slanted raindrop that dies on the puddle surface at <paramref name="groundY"/>, leaving a ripple.</summary>
    public void SpawnRainStreak(Vector3 pos, Vector3 vel, float groundY, Color color, float life)
    {
        float size = NextFloat(0.11f, 0.17f);
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = vel,
            GroundY = groundY,
            Life = life,
            SizeStart = size,
            SizeEnd = size,
            Aspect = NextFloat(4.8f, 6.8f),
            AlphaScale = NextFloat(0.55f, 0.85f),
            ColorStart = color,
            ColorEnd = color,
            Sprite = ParticleSprite.RainStreak,
            Additive = true,
            Orientation = ParticleOrientation.VelocityStreak,
            Fade = ParticleFade.Rain,
            GroundContact = ParticleGroundContact.Ripple,
        });
    }

    public void SpawnOzoneSmoke(Vector3 pos, Color color) =>
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = new Vector3(NextFloat(-0.28f, 0.28f), NextFloat(0.55f, 1.05f), NextFloat(-0.28f, 0.28f)),
            Life = NextFloat(0.95f, 1.45f),
            SizeStart = NextFloat(0.45f, 0.72f),
            SizeEnd = NextFloat(1.35f, 1.95f),
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(-0.75f, 0.75f),
            Drag = 0.8f,
            AlphaScale = 0.42f,
            ColorStart = color,
            ColorEnd = new Color(56, 68, 84),
            Sprite = ParticleSprite.OzoneSmoke,
            Fade = ParticleFade.Smoke,
        });

    /// <summary>A low wisp of vapour that creeps across a mist zone (R8-03).</summary>
    public void SpawnMistWisp(Vector3 pos, Color color) =>
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = new Vector3(NextFloat(-0.55f, 0.55f), NextFloat(0.10f, 0.32f), NextFloat(-0.55f, 0.55f)),
            Life = NextFloat(1.4f, 2.2f),
            SizeStart = NextFloat(0.85f, 1.25f),
            SizeEnd = NextFloat(1.9f, 2.6f),
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(-0.45f, 0.45f),
            Drag = 0.6f,
            AlphaScale = 0.30f,
            ColorStart = color,
            ColorEnd = new Color(120, 146, 162),
            Sprite = ParticleSprite.OzoneSmoke,
            Fade = ParticleFade.Smoke,
        });

    /// <summary>
    /// The horizontal direction a point at <paramref name="offset"/> from a zone centre moves when the zone turns at a
    /// positive spin (the same handedness as the ground disc yaw), unit length; +X for a point at the centre.
    /// </summary>
    public static Vector3 SpinTangent(Vector3 offset)
    {
        var tangent = new Vector3(offset.Z, 0f, -offset.X);
        float lenSq = tangent.LengthSquared();
        return lenSq > 1e-6f ? tangent / MathF.Sqrt(lenSq) : Vector3.UnitX;
    }

    /// <summary>A thin wind streak sweeping round a gust zone (V73); it never lands, so it leaves no ripple.</summary>
    public void SpawnWindStreak(Vector3 pos, Vector3 vel, Color color, float life)
    {
        float size = NextFloat(0.15f, 0.22f);
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = vel,
            Life = life,
            SizeStart = size,
            SizeEnd = size * 0.7f,
            Aspect = NextFloat(5.5f, 8f),
            Drag = 0.9f,
            AlphaScale = NextFloat(0.70f, 1.00f),
            ColorStart = color,
            ColorEnd = color,
            Sprite = ParticleSprite.RainStreak,
            Additive = true,
            Orientation = ParticleOrientation.VelocityStreak,
            Fade = ParticleFade.Leaf,
        });
    }

    /// <summary>
    /// A soft swoosh of humid air sweeping round a gust zone (V73): a vapour puff stretched along its motion, wider and
    /// fainter than a <see cref="SpawnWindStreak"/>, so the whirl reads at gameplay zoom.
    /// </summary>
    public void SpawnWindSwoosh(Vector3 pos, Vector3 vel, Color color, float life)
    {
        float size = NextFloat(0.34f, 0.52f);
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = vel,
            Life = life,
            SizeStart = size * 0.8f,
            SizeEnd = size,
            Aspect = NextFloat(3.0f, 4.4f),
            Drag = 0.7f,
            AlphaScale = NextFloat(0.42f, 0.62f),
            ColorStart = color,
            ColorEnd = color,
            Sprite = ParticleSprite.OzoneSmoke,
            Additive = true,
            Orientation = ParticleOrientation.VelocityStreak,
            Fade = ParticleFade.Smoke,
        });
    }

    /// <summary>A leaf whirled up by a gust zone (V73): it rides the wind round the ring, tumbling, and sinks back.</summary>
    public void SpawnWhirlLeaf(Vector3 pos, Vector3 vel, Color color)
    {
        float size = NextFloat(0.20f, 0.32f);
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = vel,
            Life = NextFloat(0.75f, 1.15f),
            SizeStart = size,
            SizeEnd = size,
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(5.5f, 9.5f) * (Rng.NextDouble() < 0.5 ? -1f : 1f),
            Gravity = 2.4f,
            Drag = 1.1f,
            Turbulence = 2.6f,
            AlphaScale = 0.95f,
            ColorStart = color,
            ColorEnd = color,
            Sprite = ParticleSprite.Leaf,
            Fade = ParticleFade.Leaf,
        });
    }

    public void SpawnSpark(Vector3 pos, Vector3 vel, Color startColor, Color endColor, float size, float life) =>
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = vel,
            Life = life,
            SizeStart = size,
            SizeEnd = size * 0.18f,
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(-7f, 7f),
            Gravity = 8.5f,
            Drag = 2.6f,
            AlphaScale = 0.95f,
            ColorStart = startColor,
            ColorEnd = endColor,
            Sprite = ParticleSprite.GlowCore,
            Additive = true,
            Fade = ParticleFade.Quadratic,
        });

    public void SpawnArcFlash(Vector3 pos, Color startColor, Color endColor, float sizeStart, float sizeEnd, float life) =>
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Vel = new Vector3(0f, NextFloat(0.15f, 0.45f), 0f),
            Life = life,
            SizeStart = sizeStart,
            SizeEnd = sizeEnd,
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(-5f, 5f),
            Drag = 2.0f,
            AlphaScale = 0.92f,
            ColorStart = startColor,
            ColorEnd = endColor,
            Sprite = ParticleSprite.ElectricArc,
            Additive = true,
            Fade = ParticleFade.Quadratic,
        });

    public void SpawnCoreFlash(Vector3 pos, Color startColor, Color endColor, float sizeStart, float sizeEnd, float life) =>
        Particles.Spawn(ParticleCategory.Skill, new Particle
        {
            Pos = pos,
            Life = life,
            SizeStart = sizeStart,
            SizeEnd = sizeEnd,
            Rotation = NextFloat(0f, MathF.Tau),
            Spin = NextFloat(-3f, 3f),
            AlphaScale = 1.0f,
            ColorStart = startColor,
            ColorEnd = endColor,
            Sprite = ParticleSprite.GlowCore,
            Additive = true,
            Fade = ParticleFade.Quadratic,
        });

    public void EmitRadialSparks(Vector3 origin, int count, Color startCol, Color endCol, float speedMin, float speedMax)
    {
        for (int i = 0; i < count; i++)
        {
            float ang = NextFloat(0f, MathF.Tau);
            float spd = NextFloat(speedMin, speedMax);
            var vel = new Vector3(MathF.Cos(ang) * spd, NextFloat(2.2f, 5.4f), MathF.Sin(ang) * spd);
            SpawnSpark(origin, vel, startCol, endCol, NextFloat(0.16f, 0.30f), NextFloat(0.28f, 0.56f));
        }
    }
}
