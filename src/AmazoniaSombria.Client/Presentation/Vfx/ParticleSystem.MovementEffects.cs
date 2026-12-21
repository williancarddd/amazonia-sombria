using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Movement presets (§8.26): footsteps, splashes, dodges, jumps, landings and knockback skids.
/// Every number is a named field of an emitter descriptor (D16), and every effect uses the one shared pool.
/// </summary>
public sealed partial class ParticleSystem
{
    public void EmitFootstepDust(Vector3 feetPos, Color tint)
    {
        EmitRadial(feetPos + Vector3.Up * 0.08f,
            new RadialBurst(Count: 2, SpeedMin: 0.35f, SpeedMax: 1.05f, UpMin: 0.3f, UpMax: 0.65f, SizeStart: 0.22f, SizeEnd: 0.58f, LifeSeconds: 0.42f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.4f, Drag: 3.4f, Alpha: 0.55f),
            tint, tint * 0.85f);

        if (_rng.NextDouble() < 0.35)
        {
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = feetPos + Vector3.Up * 0.10f,
                Vel = RandomHorizontal(0.5f, 1.3f, 0.7f, 1.3f),
                Life = 0.55f,
                SizeStart = 0.16f,
                SizeEnd = 0.13f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(5.5f),
                Gravity = 2.8f,
                Drag = 1.8f,
                AlphaScale = 0.85f,
                ColorStart = new Color(92, 168, 72),
                ColorEnd = new Color(54, 108, 44),
                Sprite = ParticleSprite.Leaf,
            });
        }
    }

    public void EmitWaterSplash(Vector3 pos, bool hard)
    {
        var basePos = pos + Vector3.Up * 0.08f;
        var ringColor = new Color(118, 232, 240);
        SpawnGroundPulse(basePos,
            new GroundPulse(SizeStart: 0.35f, SizeEnd: hard ? 2.4f : 1.4f, LifeSeconds: hard ? 0.52f : 0.36f, Additive: true, Alpha: hard ? 0.82f : 0.60f),
            ringColor, new Color(46, 152, 198));

        EmitRadial(basePos + Vector3.Up * 0.12f,
            new RadialBurst(Count: hard ? 12 : 6, SpeedMin: 0.9f, SpeedMax: hard ? 3.4f : 2.1f, UpMin: 1.4f, UpMax: hard ? 3.6f : 2.2f, SizeStart: 0.18f, SizeEnd: 0.08f, LifeSeconds: hard ? 0.52f : 0.36f,
                Sprite: ParticleSprite.Spark, Additive: true, Gravity: 7.5f, Drag: 1.6f, Alpha: 0.92f, Aspect: 1.9f),
            new Color(210, 250, 255), new Color(72, 196, 224));

        EmitRadial(basePos + Vector3.Up * 0.15f,
            new RadialBurst(Count: hard ? 7 : 3, SpeedMin: 0.5f, SpeedMax: 1.8f, UpMin: 0.6f, UpMax: 1.4f, SizeStart: 0.24f, SizeEnd: 0.72f, LifeSeconds: 0.48f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.8f, Drag: 2.8f, Alpha: 0.52f),
            new Color(164, 224, 230), new Color(92, 162, 180));
    }

    public void EmitDodgeBurst(Vector3 feetPos, Vector3 direction, Color tint)
    {
        var origin = feetPos + Vector3.Up * 0.16f;
        var back = direction.LengthSquared() > 1e-4f ? -Vector3.Normalize(direction) : Vector3.UnitZ;

        SpawnGroundPulse(feetPos + Vector3.Up * 0.08f,
            new GroundPulse(SizeStart: 0.4f, SizeEnd: 1.9f, LifeSeconds: 0.34f, Additive: true, Alpha: 0.58f),
            new Color(238, 212, 148), new Color(138, 218, 128));

        EmitRadial(origin,
            new RadialBurst(Count: 8, SpeedMin: 1.1f, SpeedMax: 2.9f, UpMin: 0.4f, UpMax: 1.3f, SizeStart: 0.32f, SizeEnd: 0.98f, LifeSeconds: 0.52f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.4f, Drag: 3.1f, Alpha: 0.62f),
            tint, new Color(108, 96, 78));

        // Swirling forest leaves and bright slipstream sparks trailing opposite to dash direction.
        for (int i = 0; i < 9; i++)
        {
            var leafColor = i % 3 == 0 ? new Color(118, 224, 86) : i % 3 == 1 ? new Color(246, 204, 84) : new Color(56, 178, 92);
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = origin + RandomSphere(0.32f),
                Vel = back * NextRange(1.6f, 4.0f) + RandomHorizontal(0.4f, 1.4f, 0.8f, 2.2f),
                Life = NextRange(0.48f, 0.82f),
                SizeStart = NextRange(0.20f, 0.30f),
                SizeEnd = 0.14f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(7.5f),
                Gravity = 2.6f,
                Drag = 2.1f,
                AlphaScale = 0.92f,
                ColorStart = leafColor,
                ColorEnd = Color.Lerp(leafColor, new Color(36, 84, 38), 0.55f),
                Sprite = i % 4 == 0 ? ParticleSprite.Petal : ParticleSprite.Leaf,
            });
        }

        EmitSparkFan(origin + Vector3.Up * 0.25f, back,
            new SparkFan(Count: 8, SpeedMin: 2.2f, SpeedMax: 5.2f, Spread: 0.65f, LifeSeconds: 0.30f, Size: 0.26f),
            new Color(255, 242, 186), new Color(242, 166, 62));
    }

    public void EmitJumpTakeoff(Vector3 feetPos, Vector3 direction, Color tint)
    {
        var origin = feetPos + Vector3.Up * 0.12f;
        var back = direction.LengthSquared() > 1e-4f ? -Vector3.Normalize(direction) : Vector3.UnitZ;

        SpawnGroundPulse(feetPos + Vector3.Up * 0.07f,
            new GroundPulse(SizeStart: 0.30f, SizeEnd: 1.25f, LifeSeconds: 0.26f, Additive: false, Alpha: 0.50f),
            new Color(224, 206, 162), new Color(138, 124, 98));

        EmitRadial(origin,
            new RadialBurst(Count: 5, SpeedMin: 0.7f, SpeedMax: 2.0f, UpMin: 0.4f, UpMax: 1.2f, SizeStart: 0.24f, SizeEnd: 0.74f, LifeSeconds: 0.40f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.6f, Drag: 3.0f, Alpha: 0.52f),
            tint, new Color(102, 92, 74));

        for (int i = 0; i < 4; i++)
        {
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = origin + RandomSphere(0.24f),
                Vel = back * NextRange(0.9f, 2.2f) + RandomHorizontal(0.3f, 1.0f, 0.9f, 1.8f),
                Life = NextRange(0.42f, 0.68f),
                SizeStart = 0.18f,
                SizeEnd = 0.12f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(6.5f),
                Gravity = 2.8f,
                Drag = 2.0f,
                AlphaScale = 0.85f,
                ColorStart = new Color(102, 182, 76),
                ColorEnd = new Color(52, 104, 42),
                Sprite = ParticleSprite.Leaf,
            });
        }
    }

    public void EmitJumpLanding(Vector3 feetPos, Color tint)
    {
        var origin = feetPos + Vector3.Up * 0.14f;

        // Ground impact shockwave ring + radial dust burst for Diablo-style landing weight.
        SpawnGroundPulse(feetPos + Vector3.Up * 0.08f,
            new GroundPulse(SizeStart: 0.42f, SizeEnd: 2.35f, LifeSeconds: 0.36f, Additive: true, Alpha: 0.62f),
            new Color(242, 212, 146), new Color(148, 126, 92));

        EmitRadial(origin,
            new RadialBurst(Count: 11, SpeedMin: 1.4f, SpeedMax: 3.6f, UpMin: 0.35f, UpMax: 1.35f, SizeStart: 0.34f, SizeEnd: 1.12f, LifeSeconds: 0.54f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.5f, Drag: 3.2f, Alpha: 0.66f),
            tint, new Color(104, 92, 74));

        for (int i = 0; i < 8; i++)
        {
            var leafColor = i % 2 == 0 ? new Color(112, 198, 82) : new Color(196, 168, 92);
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = origin + RandomSphere(0.30f),
                Vel = RandomHorizontal(1.2f, 3.0f, 1.0f, 2.4f),
                Life = NextRange(0.48f, 0.80f),
                SizeStart = 0.21f,
                SizeEnd = 0.13f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(7.5f),
                Gravity = 3.2f,
                Drag = 2.0f,
                AlphaScale = 0.88f,
                ColorStart = leafColor,
                ColorEnd = new Color(46, 86, 38),
                Sprite = ParticleSprite.Leaf,
            });
        }
    }

    /// <summary>
    /// Dust skidding off an actor's feet as a blow shoves it back (knockback, V12 "garantir vfx"). Ready for the
    /// knockback event: <see cref="Feedback.FeedbackDirector"/> plugs it in with the push direction.
    /// </summary>
    public void EmitKnockbackSkid(Vector3 feetPosition, Vector3 pushDirection, Color dust)
    {
        var flat = new Vector3(pushDirection.X, 0f, pushDirection.Z);
        var back = flat.LengthSquared() > 1e-4f ? -Vector3.Normalize(flat) : Vector3.UnitZ;
        var origin = feetPosition + Vector3.Up * 0.10f;

        SpawnGroundPulse(feetPosition + Vector3.Up * 0.07f,
            new GroundPulse(SizeStart: 0.30f, SizeEnd: 1.30f, LifeSeconds: 0.30f, Additive: false, Alpha: 0.45f),
            dust, VfxColor.Darken(dust, 0.35f));
        for (int i = 0; i < 6; i++)
        {
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = origin + RandomSphere(0.22f),
                Vel = back * NextRange(1.2f, 2.8f) + RandomHorizontal(0.2f, 0.8f, 0.3f, 0.9f),
                Life = NextRange(0.34f, 0.56f),
                SizeStart = NextRange(0.22f, 0.32f),
                SizeEnd = NextRange(0.60f, 0.90f),
                Rotation = NextAngle(),
                Spin = NextSigned(2.2f),
                Gravity = 0.4f,
                Drag = 3.2f,
                AlphaScale = 0.55f,
                ColorStart = dust,
                ColorEnd = VfxColor.Darken(dust, 0.3f),
                Sprite = ParticleSprite.Puff,
            });
        }
    }
}
