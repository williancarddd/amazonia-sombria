using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>A ring of particles thrown outward and up from one point (dust, sparks, shards, motes).</summary>
public readonly record struct RadialBurst(
    int Count,
    float SpeedMin,
    float SpeedMax,
    float UpMin,
    float UpMax,
    float SizeStart,
    float SizeEnd,
    float LifeSeconds,
    ParticleSprite Sprite,
    bool Additive,
    float Gravity,
    float Drag,
    float Alpha,
    float Aspect = 1f);

/// <summary>A fan of glowing streak sparks thrown along a direction.</summary>
public readonly record struct SparkFan(
    int Count,
    float SpeedMin,
    float SpeedMax,
    float Spread,
    float LifeSeconds,
    float Size);

/// <summary>A flat expanding ring on the ground (shockwave, splash, arrival).</summary>
public readonly record struct GroundPulse(
    float SizeStart,
    float SizeEnd,
    float LifeSeconds,
    bool Additive,
    float Alpha);

/// <summary>A bright spinning star flash at one point.</summary>
public readonly record struct StarPop(
    float SizeStart,
    float SizeEnd,
    float LifeSeconds);

public sealed partial class ParticleSystem
{
    /// <summary>Emits <paramref name="burst"/> from <paramref name="origin"/> into the combat category.</summary>
    public void EmitRadial(Vector3 origin, in RadialBurst burst, Color colorStart, Color colorEnd,
        ParticleCategory category = ParticleCategory.Combat)
    {
        bool tumbles = burst.Sprite is ParticleSprite.Leaf or ParticleSprite.Shard or ParticleSprite.Petal;
        for (int i = 0; i < burst.Count; i++)
        {
            float ang = NextAngle();
            float spd = NextRange(burst.SpeedMin, burst.SpeedMax);
            Spawn(category, new Particle
            {
                Pos = origin + new Vector3(MathF.Cos(ang) * 0.16f, NextRange(-0.08f, 0.12f), MathF.Sin(ang) * 0.16f),
                Vel = new Vector3(MathF.Cos(ang) * spd, NextRange(burst.UpMin, burst.UpMax), MathF.Sin(ang) * spd),
                Life = burst.LifeSeconds * NextRange(0.78f, 1.24f),
                SizeStart = burst.SizeStart * NextRange(0.82f, 1.18f),
                SizeEnd = burst.SizeEnd * NextRange(0.82f, 1.18f),
                Aspect = burst.Aspect,
                Rotation = NextAngle(),
                Spin = NextSigned(tumbles ? 6.5f : 2.8f),
                Gravity = burst.Gravity,
                Drag = burst.Drag,
                AlphaScale = burst.Alpha,
                ColorStart = colorStart,
                ColorEnd = colorEnd,
                Sprite = burst.Sprite,
                Additive = burst.Additive,
            });
        }
    }

    /// <summary>Emits a fan of additive streak sparks along <paramref name="direction"/>.</summary>
    public void EmitSparkFan(Vector3 origin, Vector3 direction, in SparkFan fan, Color colorStart, Color colorEnd,
        ParticleCategory category = ParticleCategory.Combat)
    {
        var dir = direction.LengthSquared() > 1e-4f ? Vector3.Normalize(direction) : Vector3.UnitZ;
        var right = Vector3.Cross(dir, Vector3.Up);
        right = right.LengthSquared() < 1e-4f ? Vector3.UnitX : Vector3.Normalize(right);

        for (int i = 0; i < fan.Count; i++)
        {
            var velocity = dir + right * NextSigned(fan.Spread) + Vector3.Up * NextRange(-0.15f, 0.55f);
            if (velocity.LengthSquared() > 1e-4f)
                velocity.Normalize();
            velocity *= NextRange(fan.SpeedMin, fan.SpeedMax);

            Spawn(category, new Particle
            {
                Pos = origin + RandomSphere(0.18f),
                Vel = velocity,
                Life = fan.LifeSeconds * NextRange(0.75f, 1.25f),
                SizeStart = fan.Size * NextRange(0.8f, 1.25f),
                SizeEnd = fan.Size * 0.25f,
                Aspect = 2.5f,
                Rotation = NextAngle(),
                Spin = NextSigned(4.0f),
                Gravity = 3.2f,
                Drag = 2.4f,
                AlphaScale = 0.98f,
                ColorStart = colorStart,
                ColorEnd = colorEnd,
                Sprite = ParticleSprite.Spark,
                Additive = true,
            });
        }
    }

    /// <summary>Spawns one flat expanding ring lying on the ground.</summary>
    public void SpawnGroundPulse(Vector3 position, in GroundPulse pulse, Color colorStart, Color colorEnd,
        ParticleCategory category = ParticleCategory.Combat) =>
        Spawn(category, new Particle
        {
            Pos = position,
            Life = pulse.LifeSeconds,
            SizeStart = pulse.SizeStart,
            SizeEnd = pulse.SizeEnd,
            Rotation = NextAngle(),
            Spin = NextSigned(1.4f),
            AlphaScale = pulse.Alpha,
            ColorStart = colorStart,
            ColorEnd = colorEnd,
            Sprite = ParticleSprite.Ring,
            Additive = pulse.Additive,
            Orientation = ParticleOrientation.Ground,
        });

    /// <summary>Spawns one bright spinning star flash.</summary>
    public void SpawnStarPop(Vector3 position, in StarPop pop, Color colorStart, Color colorEnd,
        ParticleCategory category = ParticleCategory.Combat) =>
        Spawn(category, new Particle
        {
            Pos = position,
            Life = pop.LifeSeconds,
            SizeStart = pop.SizeStart,
            SizeEnd = pop.SizeEnd,
            Rotation = NextAngle(),
            Spin = 3.2f,
            AlphaScale = 1.0f,
            ColorStart = colorStart,
            ColorEnd = colorEnd,
            Sprite = ParticleSprite.StarFlash,
            Additive = true,
        });
}
