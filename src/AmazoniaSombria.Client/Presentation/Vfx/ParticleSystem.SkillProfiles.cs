using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Per-skill execution and target-impact VFX driven by <see cref="SkillVfxProfile"/> (§8.26, D16/D35/I-12).
/// Every active skill plays both a bright, animated execution signature and a distinct impact signature on every hit target.
/// </summary>
public sealed partial class ParticleSystem
{
    public void EmitSkillProfileExecution(Vector3 origin, Vector3 direction, SkillVfxProfile profile)
    {
        var ground = origin + Vector3.Up * 0.10f;
        var chest = origin + Vector3.Up * 0.96f;
        var fwd = direction.LengthSquared() > 1e-4f ? Vector3.Normalize(new Vector3(direction.X, 0f, direction.Z)) : Vector3.UnitZ;
        if (fwd.LengthSquared() < 1e-4f)
            fwd = Vector3.UnitZ;
        var right = new Vector3(-fwd.Z, 0f, fwd.X);

        float scale = profile.ScaleMultiplier;
        float castLife = profile.CastDurationSeconds;
        float peakLife = profile.PeakDurationSeconds;
        float lingerLife = profile.LingerDurationSeconds;
        int primaryCount = profile.ExecutionParticleCount;
        int accentCount = Math.Max(6, primaryCount / 2);

        // Bright core pop at the moment of execution so every cast reads immediately against the dark forest.
        Spawn(ParticleCategory.Combat, new Particle
        {
            Pos = chest,
            Vel = Vector3.Up * 0.35f,
            Life = castLife,
            SizeStart = 0.42f * scale,
            SizeEnd = 1.85f * scale,
            Aspect = 1.0f,
            Rotation = NextAngle(),
            Spin = profile.SpinSpeed * 0.85f,
            Gravity = 0f,
            Drag = 0f,
            AlphaScale = 0.96f,
            ColorStart = profile.CoreColor,
            ColorEnd = profile.MidColor,
            Sprite = ParticleSprite.StarFlash,
            Additive = true,
        });

        switch (profile.ExecutionPattern)
        {
            case SkillExecutionPattern.ShockwaveBurst:
                SpawnGroundPulse(ground, new GroundPulse(0.45f * scale, 4.1f * scale, peakLife + 0.14f, true, 0.95f),
                    profile.CoreColor, profile.MidColor);
                SpawnGroundPulse(ground + Vector3.Up * 0.03f, new GroundPulse(0.25f * scale, 3.2f * scale, lingerLife, true, 0.78f),
                    profile.GlowAccentColor, profile.MidColor);
                EmitRadial(ground + Vector3.Up * 0.18f,
                    new RadialBurst(primaryCount, 2.4f, 6.2f * scale, 1.4f, 4.4f, 0.30f * scale, 0.08f, peakLife + 0.18f,
                        profile.ExecutionSprite, true, 6.5f, 1.8f, 0.96f, Aspect: 1.8f),
                    profile.CoreColor, profile.MidColor);
                EmitRadial(chest,
                    new RadialBurst(accentCount, 0.9f, 2.8f, 0.8f, 2.8f, 0.24f * scale, 0.06f, lingerLife,
                        profile.AccentSprite, true, -0.5f, 1.6f, 0.88f),
                    profile.GlowAccentColor, profile.CoreColor);
                break;

            case SkillExecutionPattern.SpiralVortex:
                SpawnGroundPulse(ground, new GroundPulse(0.35f * scale, 3.6f * scale, lingerLife, true, 0.90f),
                    profile.MidColor, profile.GlowAccentColor);
                for (int i = 0; i < primaryCount; i++)
                {
                    float ang = i * (MathF.Tau / primaryCount) + NextRange(-0.12f, 0.12f);
                    float radius = NextRange(0.45f, 1.75f) * scale;
                    var radial = new Vector3(MathF.Cos(ang), 0f, MathF.Sin(ang));
                    var tangent = new Vector3(-radial.Z, 0f, radial.X) * (profile.SpinSpeed >= 0f ? 1f : -1f);
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = ground + radial * radius + Vector3.Up * NextRange(0.15f, 1.25f),
                        Vel = tangent * NextRange(3.2f, 5.6f) + radial * 0.8f + Vector3.Up * NextRange(1.2f, 2.9f),
                        Life = NextRange(peakLife, lingerLife),
                        SizeStart = 0.28f * scale,
                        SizeEnd = 0.07f,
                        Aspect = 1.9f,
                        Rotation = ang,
                        Spin = profile.SpinSpeed * 1.4f,
                        Gravity = -0.35f,
                        Drag = 1.6f,
                        AlphaScale = 0.94f,
                        ColorStart = i % 2 == 0 ? profile.CoreColor : profile.MidColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = i % 3 == 0 ? profile.AccentSprite : profile.ExecutionSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillExecutionPattern.FissureCrack:
                SpawnGroundPulse(ground, new GroundPulse(0.35f * scale, 2.6f * scale, castLife + 0.12f, true, 0.88f),
                    profile.CoreColor, profile.MidColor);
                for (int i = 0; i < primaryCount; i++)
                {
                    float t = (i + 1f) / (primaryCount + 1f);
                    float jitter = NextSigned(0.55f * scale);
                    Vector3 pt = ground + fwd * (0.7f + t * 4.8f * scale) + right * jitter;
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = pt + Vector3.Up * 0.08f,
                        Vel = fwd * NextRange(1.4f, 3.6f) + Vector3.Up * NextRange(1.8f, 4.6f),
                        Life = NextRange(peakLife, lingerLife),
                        SizeStart = 0.30f * scale,
                        SizeEnd = 0.08f,
                        Aspect = 2.1f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = 5.4f,
                        Drag = 1.9f,
                        AlphaScale = 0.95f,
                        ColorStart = i % 2 == 0 ? profile.CoreColor : profile.MidColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = i % 3 == 0 ? profile.AccentSprite : profile.ExecutionSprite,
                        Additive = true,
                    });
                }
                EmitSparkFan(chest, fwd, new SparkFan(accentCount, 4.0f, 8.2f, 0.32f, peakLife + 0.14f, 0.28f * scale),
                    profile.CoreColor, profile.GlowAccentColor);
                break;

            case SkillExecutionPattern.RazorArc:
                for (int i = 0; i < primaryCount; i++)
                {
                    float frac = primaryCount <= 1 ? 0f : (i / (float)(primaryCount - 1)) - 0.5f;
                    float arcAngle = frac * 1.9f;
                    var dir = Vector3.Normalize(fwd * MathF.Cos(arcAngle) + right * MathF.Sin(arcAngle));
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = chest + dir * (0.65f * scale),
                        Vel = dir * NextRange(5.2f, 8.6f) + Vector3.Up * NextRange(-0.2f, 0.7f),
                        Life = NextRange(castLife, peakLife + 0.12f),
                        SizeStart = 0.34f * scale,
                        SizeEnd = 0.08f,
                        Aspect = 2.6f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed * 1.3f,
                        Gravity = 0.4f,
                        Drag = 2.5f,
                        AlphaScale = 0.98f,
                        ColorStart = profile.CoreColor,
                        ColorEnd = i % 2 == 0 ? profile.MidColor : profile.GlowAccentColor,
                        Sprite = profile.ExecutionSprite,
                        Additive = true,
                    });
                }
                EmitRadial(chest + fwd * 0.9f,
                    new RadialBurst(accentCount, 1.4f, 3.6f, 0.4f, 2.0f, 0.22f * scale, 0.06f, lingerLife,
                        profile.AccentSprite, true, -0.3f, 1.8f, 0.86f),
                    profile.GlowAccentColor, profile.MidColor);
                break;

            case SkillExecutionPattern.LungeTrail:
                SpawnGroundPulse(ground, new GroundPulse(0.30f * scale, 2.9f * scale, castLife + 0.10f, true, 0.92f),
                    profile.CoreColor, profile.GlowAccentColor);
                EmitSparkFan(chest, fwd, new SparkFan(primaryCount, 5.5f, 10.5f, 0.38f, peakLife + 0.16f, 0.30f * scale),
                    profile.CoreColor, profile.MidColor);
                for (int i = 0; i < accentCount; i++)
                {
                    float back = i * 0.42f;
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = chest - fwd * back + right * NextSigned(0.35f),
                        Vel = -fwd * NextRange(0.8f, 2.2f) + Vector3.Up * NextRange(0.5f, 1.8f),
                        Life = lingerLife,
                        SizeStart = 0.36f * scale,
                        SizeEnd = 0.09f,
                        Aspect = 1.6f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = -0.4f,
                        Drag = 2.0f,
                        AlphaScale = 0.88f,
                        ColorStart = profile.MidColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = profile.AccentSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillExecutionPattern.VeilShroud:
                SpawnGroundPulse(ground, new GroundPulse(0.40f * scale, 3.1f * scale, lingerLife, true, 0.86f),
                    profile.MidColor, profile.GlowAccentColor);
                for (int i = 0; i < primaryCount; i++)
                {
                    float ang = NextAngle();
                    float rad = NextRange(0.35f, 1.35f) * scale;
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = ground + new Vector3(MathF.Cos(ang) * rad, NextRange(0.1f, 0.5f), MathF.Sin(ang) * rad),
                        Vel = new Vector3(-MathF.Sin(ang) * 1.4f, NextRange(1.4f, 3.2f), MathF.Cos(ang) * 1.4f),
                        Life = NextRange(peakLife, lingerLife + 0.18f),
                        SizeStart = 0.34f * scale,
                        SizeEnd = 0.92f * scale,
                        Aspect = 1.2f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed * 0.7f,
                        Gravity = -0.6f,
                        Drag = 1.8f,
                        AlphaScale = 0.82f,
                        ColorStart = i % 2 == 0 ? profile.CoreColor : profile.MidColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = i % 3 == 0 ? profile.AccentSprite : profile.ExecutionSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillExecutionPattern.SigilCast:
                SpawnGroundPulse(ground, new GroundPulse(0.55f * scale, 2.8f * scale, lingerLife, true, 0.95f),
                    profile.CoreColor, profile.GlowAccentColor);
                Spawn(ParticleCategory.Combat, new Particle
                {
                    Pos = ground + Vector3.Up * 0.04f,
                    Vel = Vector3.Zero,
                    Life = lingerLife,
                    SizeStart = 1.9f * scale,
                    SizeEnd = 2.5f * scale,
                    Aspect = 1.0f,
                    Rotation = NextAngle(),
                    Spin = profile.SpinSpeed,
                    Gravity = 0f,
                    Drag = 0f,
                    AlphaScale = 0.90f,
                    ColorStart = profile.MidColor,
                    ColorEnd = profile.GlowAccentColor,
                    Sprite = ParticleSprite.Ring,
                    Additive = true,
                    Orientation = ParticleOrientation.Ground,
                });
                for (int i = 0; i < primaryCount; i++)
                {
                    float ang = i * (MathF.Tau / primaryCount);
                    float rad = 1.1f * scale;
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = ground + new Vector3(MathF.Cos(ang) * rad, 0.15f, MathF.Sin(ang) * rad),
                        Vel = Vector3.Up * NextRange(2.0f, 4.4f) + fwd * NextRange(0.4f, 1.4f),
                        Life = NextRange(peakLife, lingerLife),
                        SizeStart = 0.24f * scale,
                        SizeEnd = 0.06f,
                        Aspect = 1.8f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = -0.5f,
                        Drag = 1.2f,
                        AlphaScale = 0.94f,
                        ColorStart = profile.CoreColor,
                        ColorEnd = profile.MidColor,
                        Sprite = i % 2 == 0 ? profile.ExecutionSprite : profile.AccentSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillExecutionPattern.MeteorDrop:
                SpawnGroundPulse(ground, new GroundPulse(0.50f * scale, 4.4f * scale, lingerLife, true, 0.96f),
                    profile.CoreColor, profile.MidColor);
                for (int i = 0; i < primaryCount; i++)
                {
                    float ang = NextAngle();
                    float rad = NextRange(0.2f, 2.4f) * scale;
                    Vector3 skyPos = ground + new Vector3(MathF.Cos(ang) * rad, NextRange(3.2f, 5.4f), MathF.Sin(ang) * rad);
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = skyPos,
                        Vel = new Vector3(NextSigned(0.7f), -NextRange(7.5f, 11.5f), NextSigned(0.7f)),
                        Life = NextRange(castLife, peakLife + 0.16f),
                        SizeStart = 0.36f * scale,
                        SizeEnd = 0.14f * scale,
                        Aspect = 2.5f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = 6.0f,
                        Drag = 0.4f,
                        AlphaScale = 0.96f,
                        ColorStart = profile.CoreColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = profile.ExecutionSprite,
                        Additive = true,
                    });
                }
                EmitRadial(ground + Vector3.Up * 0.22f,
                    new RadialBurst(accentCount, 1.8f, 4.6f, 1.0f, 3.4f, 0.26f * scale, 0.08f, lingerLife,
                        profile.AccentSprite, true, 5.0f, 2.0f, 0.90f),
                    profile.MidColor, profile.GlowAccentColor);
                break;

            case SkillExecutionPattern.ThornVolley:
                EmitSparkFan(chest, fwd, new SparkFan(primaryCount, 5.0f, 9.4f, 0.52f, peakLife + 0.16f, 0.28f * scale),
                    profile.CoreColor, profile.MidColor);
                for (int i = 0; i < accentCount; i++)
                {
                    float spread = NextSigned(0.65f);
                    var dir = Vector3.Normalize(fwd + right * spread + Vector3.Up * NextRange(0.05f, 0.38f));
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = chest + dir * 0.45f,
                        Vel = dir * NextRange(4.2f, 8.2f),
                        Life = NextRange(peakLife, lingerLife),
                        SizeStart = 0.28f * scale,
                        SizeEnd = 0.08f,
                        Aspect = 2.2f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed * 1.4f,
                        Gravity = 2.6f,
                        Drag = 1.4f,
                        AlphaScale = 0.95f,
                        ColorStart = profile.MidColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = profile.AccentSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillExecutionPattern.OrbitingShield:
                SpawnGroundPulse(ground, new GroundPulse(0.75f * scale, 3.2f * scale, lingerLife, true, 0.94f),
                    profile.CoreColor, profile.GlowAccentColor);
                for (int ring = 0; ring < 3; ring++)
                {
                    float yOff = 0.25f + ring * 0.68f;
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = ground + Vector3.Up * yOff,
                        Vel = Vector3.Up * 0.22f,
                        Life = lingerLife,
                        SizeStart = (2.05f + ring * 0.22f) * scale,
                        SizeEnd = (2.95f + ring * 0.28f) * scale,
                        Aspect = 1.0f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed * (ring % 2 == 0 ? 1.25f : -1.25f),
                        Gravity = 0f,
                        Drag = 0f,
                        AlphaScale = 0.92f,
                        ColorStart = ring == 1 ? profile.CoreColor : profile.MidColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = ParticleSprite.Ring,
                        Additive = true,
                        Orientation = ParticleOrientation.Ground,
                    });
                }
                for (int i = 0; i < primaryCount; i++)
                {
                    float ang = i * (MathF.Tau / primaryCount);
                    var radial = new Vector3(MathF.Cos(ang), 0f, MathF.Sin(ang));
                    var tangent = new Vector3(-radial.Z, 0f, radial.X);
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = ground + radial * (1.28f * scale) + Vector3.Up * NextRange(0.25f, 1.75f),
                        Vel = tangent * 3.1f + Vector3.Up * NextRange(0.15f, 1.2f),
                        Life = NextRange(peakLife, lingerLife),
                        SizeStart = 0.26f * scale,
                        SizeEnd = 0.07f,
                        Aspect = 1.5f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = -0.2f,
                        Drag = 1.3f,
                        AlphaScale = 0.95f,
                        ColorStart = profile.CoreColor,
                        ColorEnd = profile.GlowAccentColor,
                        Sprite = i % 2 == 0 ? profile.ExecutionSprite : profile.AccentSprite,
                        Additive = true,
                    });
                }
                break;
        }
    }

    public void EmitSkillProfileTargetImpact(Vector3 hitPos, SkillVfxProfile profile, bool critical)
    {
        var center = hitPos + Vector3.Up * 0.92f;
        var ground = hitPos + Vector3.Up * 0.09f;
        float critScale = critical ? 1.32f : 1.0f;
        float life = profile.TargetImpactDurationSeconds * (critical ? 1.2f : 1.0f);
        int count = critical ? profile.TargetImpactParticleCount + 6 : profile.TargetImpactParticleCount;

        // Bright core flash at the exact hit location on the target.
        Spawn(ParticleCategory.Combat, new Particle
        {
            Pos = center,
            Vel = Vector3.Zero,
            Life = life * 0.65f,
            SizeStart = 0.42f * critScale,
            SizeEnd = 1.75f * critScale,
            Aspect = 1.0f,
            Rotation = NextAngle(),
            Spin = profile.SpinSpeed * 1.1f,
            Gravity = 0f,
            Drag = 0f,
            AlphaScale = 1.0f,
            ColorStart = profile.CoreColor,
            ColorEnd = profile.TargetImpactPrimary,
            Sprite = ParticleSprite.StarFlash,
            Additive = true,
        });

        switch (profile.TargetImpactPattern)
        {
            case SkillTargetImpactPattern.RadialBurst:
                Spawn(ParticleCategory.Combat, new Particle
                {
                    Pos = center,
                    Vel = Vector3.Zero,
                    Life = life,
                    SizeStart = 0.35f * critScale,
                    SizeEnd = 2.35f * critScale,
                    Aspect = 1.0f,
                    Rotation = NextAngle(),
                    Spin = 2.6f,
                    Gravity = 0f,
                    Drag = 0f,
                    AlphaScale = 0.94f,
                    ColorStart = profile.TargetImpactPrimary,
                    ColorEnd = profile.TargetImpactAccent,
                    Sprite = ParticleSprite.Ring,
                    Additive = true,
                });
                EmitRadial(center,
                    new RadialBurst(count, 2.2f, 5.8f * critScale, 0.8f, 3.4f, 0.28f * critScale, 0.06f, life,
                        profile.TargetImpactSprite, true, 4.8f, 2.0f, 0.96f, Aspect: 2.2f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                break;

            case SkillTargetImpactPattern.CrossSlash:
                for (int s = 0; s < 2; s++)
                {
                    float angle = (s == 0 ? 0.72f : -0.72f) + NextSigned(0.15f);
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = center,
                        Vel = Vector3.Zero,
                        Life = life * 0.78f,
                        SizeStart = 0.55f * critScale,
                        SizeEnd = 2.40f * critScale,
                        Aspect = 4.2f,
                        Rotation = angle,
                        Spin = s == 0 ? 1.2f : -1.2f,
                        Gravity = 0f,
                        Drag = 0f,
                        AlphaScale = 0.98f,
                        ColorStart = profile.CoreColor,
                        ColorEnd = s == 0 ? profile.TargetImpactPrimary : profile.TargetImpactAccent,
                        Sprite = ParticleSprite.Spark,
                        Additive = true,
                    });
                }
                EmitRadial(center,
                    new RadialBurst(count, 2.0f, 5.2f * critScale, 0.4f, 2.4f, 0.24f * critScale, 0.05f, life,
                        profile.TargetImpactSprite, true, 3.2f, 2.2f, 0.94f, Aspect: 2.4f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                break;

            case SkillTargetImpactPattern.UpwardSpire:
                SpawnGroundPulse(ground, new GroundPulse(0.28f * critScale, 2.15f * critScale, life, true, 0.92f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                for (int i = 0; i < count; i++)
                {
                    float ang = NextAngle();
                    float rad = NextRange(0.08f, 0.65f);
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = ground + new Vector3(MathF.Cos(ang) * rad, NextRange(0.1f, 0.4f), MathF.Sin(ang) * rad),
                        Vel = new Vector3(MathF.Cos(ang) * 0.9f, NextRange(3.2f, 6.8f * critScale), MathF.Sin(ang) * 0.9f),
                        Life = life * NextRange(0.85f, 1.20f),
                        SizeStart = 0.28f * critScale,
                        SizeEnd = 0.06f,
                        Aspect = 2.5f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = 1.4f,
                        Drag = 1.5f,
                        AlphaScale = 0.96f,
                        ColorStart = i % 2 == 0 ? profile.CoreColor : profile.TargetImpactPrimary,
                        ColorEnd = profile.TargetImpactAccent,
                        Sprite = profile.TargetImpactSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillTargetImpactPattern.SplashRing:
                SpawnGroundPulse(ground, new GroundPulse(0.30f * critScale, 2.65f * critScale, life * 1.15f, true, 0.92f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                EmitRadial(center,
                    new RadialBurst(count, 1.8f, 4.6f * critScale, 1.4f, 4.2f, 0.28f * critScale, 0.08f, life,
                        profile.TargetImpactSprite, true, 7.2f, 1.6f, 0.94f, Aspect: 1.4f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                break;

            case SkillTargetImpactPattern.ThornCluster:
                EmitRadial(center,
                    new RadialBurst(count, 2.4f, 5.6f * critScale, 0.9f, 3.2f, 0.26f * critScale, 0.09f, life * 1.1f,
                        ParticleSprite.Shard, true, 6.4f, 1.6f, 0.96f, Aspect: 2.0f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                EmitRadial(center,
                    new RadialBurst(Math.Max(5, count / 2), 0.7f, 2.2f, 0.6f, 2.2f, 0.24f * critScale, 0.06f, life * 1.25f,
                        profile.TargetImpactSprite, true, -0.4f, 1.9f, 0.90f),
                    profile.CoreColor, profile.TargetImpactAccent);
                break;

            case SkillTargetImpactPattern.SoulSiphon:
                SpawnGroundPulse(ground, new GroundPulse(1.9f * critScale, 0.35f, life, true, 0.88f),
                    profile.TargetImpactAccent, profile.TargetImpactPrimary);
                for (int i = 0; i < count; i++)
                {
                    float ang = i * (MathF.Tau / count) + NextRange(-0.2f, 0.2f);
                    float dist = NextRange(1.1f, 2.1f) * critScale;
                    var offset = new Vector3(MathF.Cos(ang) * dist, NextRange(-0.2f, 1.1f), MathF.Sin(ang) * dist);
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = center + offset,
                        Vel = -offset * 2.2f + Vector3.Up * NextRange(0.5f, 1.5f),
                        Life = life * NextRange(0.85f, 1.15f),
                        SizeStart = 0.26f * critScale,
                        SizeEnd = 0.06f,
                        Aspect = 1.7f,
                        Rotation = NextAngle(),
                        Spin = profile.SpinSpeed,
                        Gravity = -0.4f,
                        Drag = 1.4f,
                        AlphaScale = 0.92f,
                        ColorStart = profile.TargetImpactPrimary,
                        ColorEnd = profile.TargetImpactAccent,
                        Sprite = profile.TargetImpactSprite,
                        Additive = true,
                    });
                }
                break;

            case SkillTargetImpactPattern.ClawRift:
                for (int c = -1; c <= 1; c++)
                {
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = center + new Vector3(c * 0.22f, c * 0.14f, 0f),
                        Vel = new Vector3(c * 0.8f, 0.3f, 0f),
                        Life = life * 0.85f,
                        SizeStart = 0.48f * critScale,
                        SizeEnd = 2.15f * critScale,
                        Aspect = 3.8f,
                        Rotation = 0.58f + c * 0.08f,
                        Spin = 0.6f,
                        Gravity = 0f,
                        Drag = 0f,
                        AlphaScale = 0.98f,
                        ColorStart = profile.CoreColor,
                        ColorEnd = profile.TargetImpactPrimary,
                        Sprite = ParticleSprite.Spark,
                        Additive = true,
                    });
                }
                EmitRadial(center,
                    new RadialBurst(count, 2.2f, 5.4f * critScale, 0.6f, 2.8f, 0.25f * critScale, 0.06f, life,
                        profile.TargetImpactSprite, true, 5.2f, 2.1f, 0.94f, Aspect: 2.0f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                break;

            case SkillTargetImpactPattern.MarkSigil:
                Spawn(ParticleCategory.Combat, new Particle
                {
                    Pos = center + Vector3.Up * 0.45f,
                    Vel = Vector3.Up * 0.25f,
                    Life = life * 1.25f,
                    SizeStart = 0.55f * critScale,
                    SizeEnd = 2.25f * critScale,
                    Aspect = 1.0f,
                    Rotation = NextAngle(),
                    Spin = profile.SpinSpeed * 1.5f,
                    Gravity = 0f,
                    Drag = 0f,
                    AlphaScale = 0.96f,
                    ColorStart = profile.CoreColor,
                    ColorEnd = profile.TargetImpactPrimary,
                    Sprite = ParticleSprite.Ring,
                    Additive = true,
                });
                EmitRadial(center + Vector3.Up * 0.25f,
                    new RadialBurst(count, 1.1f, 3.2f * critScale, 1.0f, 3.0f, 0.22f * critScale, 0.05f, life * 1.2f,
                        profile.TargetImpactSprite, true, -0.5f, 1.5f, 0.94f),
                    profile.TargetImpactPrimary, profile.TargetImpactAccent);
                break;
        }
    }
}
