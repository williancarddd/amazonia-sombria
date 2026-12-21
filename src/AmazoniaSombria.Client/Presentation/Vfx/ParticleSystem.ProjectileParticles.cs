using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Weapon presets: melee swing debris and ranged launch, trail and arrival, by <see cref="VfxProfileRegistry"/> style.</summary>
public sealed partial class ParticleSystem
{
    /// <summary>
    /// Debris of a melee swing at its one impact point (R8-05): <paramref name="strikePoint"/> is where the hit is shown
    /// landing, on the ground under the swing's reach, and the same point the scene marks the ground and water with.
    /// </summary>
    public void EmitWeaponSwingParticles(Vector3 strikePoint, Vector3 direction, MeleeVfxStyle style, Color groundTint)
    {
        var fwd = direction.LengthSquared() > 1e-4f ? Vector3.Normalize(new Vector3(direction.X, 0f, direction.Z)) : Vector3.UnitZ;
        var strikePos = strikePoint + Vector3.Up * VfxProfileRegistry.StrikePointHeightMeters;
        var groundPos = strikePoint + Vector3.Up * 0.10f;
        var preset = AttackVfxPresets.ForMelee(style);
        float popScale = NextRange(0.88f, 1.24f);
        Color dynamicPrimary = Color.Lerp(preset.Core, preset.Glow, NextRange(0.10f, 0.55f));
        Color dynamicAccent = Color.Lerp(preset.Outer, preset.SecondaryOuter, NextRange(0.0f, 0.65f));

        // Every swing pops with a crisp, randomized luminous flash at the strike point.
        SpawnStarPop(strikePos,
            new StarPop(SizeStart: 0.28f * popScale, SizeEnd: 1.25f * popScale, LifeSeconds: NextRange(0.16f, 0.24f)),
            preset.Core, dynamicPrimary);

        switch (style)
        {
            case MeleeVfxStyle.Claws:
                EmitSparkFan(strikePos, fwd,
                    new SparkFan(Count: _rng.Next(13, 18), SpeedMin: 2.8f, SpeedMax: 7.4f, Spread: 0.78f, LifeSeconds: NextRange(0.24f, 0.34f), Size: 0.28f),
                    dynamicPrimary, dynamicAccent);
                EmitRadial(strikePos,
                    new RadialBurst(Count: _rng.Next(6, 10), SpeedMin: 1.8f, SpeedMax: 4.8f, UpMin: 0.6f, UpMax: 2.4f, SizeStart: 0.22f, SizeEnd: 0.06f, LifeSeconds: 0.36f,
                        Sprite: ParticleSprite.Shard, Additive: true, Gravity: 6.2f, Drag: 2.0f, Alpha: 0.94f, Aspect: 2.1f),
                    preset.Glow, preset.Outer);
                EmitRadial(groundPos,
                    new RadialBurst(Count: 4, SpeedMin: 0.6f, SpeedMax: 2.0f, UpMin: 0.4f, UpMax: 1.2f, SizeStart: 0.22f, SizeEnd: 0.58f, LifeSeconds: 0.36f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.4f, Drag: 3.2f, Alpha: 0.44f),
                    groundTint, new Color(84, 72, 58));
                break;

            case MeleeVfxStyle.Blade:
                EmitSparkFan(strikePos, fwd,
                    new SparkFan(Count: _rng.Next(12, 17), SpeedMin: 3.2f, SpeedMax: 7.8f, Spread: 0.68f, LifeSeconds: NextRange(0.22f, 0.32f), Size: 0.26f),
                    preset.Core, dynamicAccent);
                EmitRadial(strikePos,
                    new RadialBurst(Count: _rng.Next(7, 11), SpeedMin: 0.8f, SpeedMax: 2.8f, UpMin: 0.3f, UpMax: 1.8f, SizeStart: 0.20f, SizeEnd: 0.05f, LifeSeconds: 0.54f,
                        Sprite: _rng.NextDouble() < 0.45 ? ParticleSprite.ElectricArc : ParticleSprite.Mote, Additive: true, Gravity: -0.45f, Drag: 2.1f, Alpha: 0.92f),
                    preset.Glow, preset.SecondaryOuter);
                SpawnGroundPulse(groundPos, new GroundPulse(0.28f, 1.55f * popScale, 0.28f, true, 0.72f),
                    preset.Glow, preset.Outer);
                break;

            case MeleeVfxStyle.Spear:
                EmitSparkFan(strikePos, fwd,
                    new SparkFan(Count: _rng.Next(13, 18), SpeedMin: 3.6f, SpeedMax: 8.4f, Spread: 0.42f, LifeSeconds: NextRange(0.24f, 0.34f), Size: 0.30f),
                    preset.Core, dynamicPrimary);
                EmitRadial(strikePos + fwd * 0.28f,
                    new RadialBurst(Count: _rng.Next(7, 11), SpeedMin: 0.8f, SpeedMax: 2.6f, UpMin: 0.4f, UpMax: 1.8f, SizeStart: 0.22f, SizeEnd: 0.05f, LifeSeconds: 0.48f,
                        Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.45f, Drag: 2.0f, Alpha: 0.94f),
                    preset.Glow, preset.Outer);
                SpawnGroundPulse(groundPos + fwd * 0.35f, new GroundPulse(0.26f, 1.65f * popScale, 0.26f, true, 0.76f),
                    preset.SecondaryCore, preset.SecondaryOuter);
                break;

            case MeleeVfxStyle.Maul:
                SpawnGroundPulse(groundPos, new GroundPulse(0.38f, 2.35f * popScale, 0.38f, true, 0.90f),
                    preset.Core, dynamicAccent);
                EmitRadial(groundPos,
                    new RadialBurst(Count: 10, SpeedMin: 1.3f, SpeedMax: 4.2f, UpMin: 0.5f, UpMax: 2.0f, SizeStart: 0.32f, SizeEnd: 1.04f, LifeSeconds: 0.54f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.4f, Drag: 3.1f, Alpha: 0.60f),
                    groundTint, new Color(76, 62, 52));
                EmitRadial(groundPos + Vector3.Up * 0.12f,
                    new RadialBurst(Count: _rng.Next(10, 14), SpeedMin: 1.8f, SpeedMax: 5.2f, UpMin: 2.0f, UpMax: 4.6f, SizeStart: 0.26f, SizeEnd: 0.12f, LifeSeconds: 0.58f,
                        Sprite: ParticleSprite.Shard, Additive: true, Gravity: 9.8f, Drag: 1.3f, Alpha: 0.96f),
                    dynamicPrimary, preset.Outer);
                EmitSparkFan(strikePos, fwd,
                    new SparkFan(Count: _rng.Next(12, 16), SpeedMin: 2.6f, SpeedMax: 6.4f, Spread: 0.90f, LifeSeconds: 0.34f, Size: 0.30f),
                    preset.Core, preset.Glow);
                break;

            case MeleeVfxStyle.Club:
                SpawnGroundPulse(groundPos, new GroundPulse(0.32f, 1.90f * popScale, 0.34f, true, 0.84f),
                    preset.Core, dynamicAccent);
                EmitRadial(groundPos,
                    new RadialBurst(Count: 7, SpeedMin: 1.0f, SpeedMax: 3.1f, UpMin: 0.4f, UpMax: 1.4f, SizeStart: 0.26f, SizeEnd: 0.82f, LifeSeconds: 0.46f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.4f, Drag: 3.1f, Alpha: 0.54f),
                    groundTint, new Color(84, 70, 56));
                for (int i = 0; i < _rng.Next(5, 8); i++)
                {
                    Spawn(ParticleCategory.Combat, new Particle
                    {
                        Pos = groundPos + RandomSphere(0.38f),
                        Vel = fwd * NextRange(1.2f, 3.2f) + RandomHorizontal(0.4f, 1.8f, 1.2f, 2.8f),
                        Life = NextRange(0.45f, 0.78f),
                        SizeStart = 0.22f,
                        SizeEnd = 0.12f,
                        Aspect = 1.0f,
                        Rotation = NextAngle(),
                        Spin = NextSigned(8.2f),
                        Gravity = 3.0f,
                        Drag = 2.0f,
                        AlphaScale = 0.90f,
                        ColorStart = new Color(128, 224, 92),
                        ColorEnd = new Color(52, 118, 44),
                        Sprite = ParticleSprite.Leaf,
                    });
                }
                EmitSparkFan(strikePos, fwd,
                    new SparkFan(Count: _rng.Next(10, 14), SpeedMin: 2.2f, SpeedMax: 5.4f, Spread: 0.84f, LifeSeconds: 0.30f, Size: 0.27f),
                    preset.Core, dynamicAccent);
                break;

            default:
                SpawnGroundPulse(groundPos, new GroundPulse(0.24f, 1.25f * popScale, 0.24f, true, 0.72f),
                    preset.Core, preset.Outer);
                EmitSparkFan(strikePos, fwd,
                    new SparkFan(Count: _rng.Next(8, 12), SpeedMin: 2.4f, SpeedMax: 5.8f, Spread: 0.62f, LifeSeconds: 0.22f, Size: 0.22f),
                    preset.Core, preset.Outer);
                EmitRadial(strikePos,
                    new RadialBurst(Count: 4, SpeedMin: 0.6f, SpeedMax: 2.0f, UpMin: 0.2f, UpMax: 1.0f, SizeStart: 0.18f, SizeEnd: 0.48f, LifeSeconds: 0.30f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.3f, Drag: 3.4f, Alpha: 0.42f),
                    groundTint, new Color(96, 86, 72));
                break;
        }
    }

    public void EmitProjectileLaunchParticles(Vector3 origin, Vector3 direction, RangedVfxStyle style)
    {
        var fwd = direction.LengthSquared() > 1e-4f ? Vector3.Normalize(new Vector3(direction.X, 0f, direction.Z)) : Vector3.UnitZ;
        var preset = AttackVfxPresets.ForRanged(style);
        float popScale = NextRange(0.90f, 1.20f);
        Color dynamicAccent = Color.Lerp(preset.Outer, preset.Glow, NextRange(0.15f, 0.65f));

        if (style == RangedVfxStyle.StormBolt)
        {
            // Special Storm Staff release: electric starburst + randomized cyan/violet lightning fan + swirling mist.
            SpawnStarPop(origin, new StarPop(SizeStart: 0.38f * popScale, SizeEnd: 1.55f * popScale, LifeSeconds: 0.24f), Color.White, dynamicAccent);
            EmitSparkFan(origin, fwd,
                new SparkFan(Count: _rng.Next(15, 20), SpeedMin: 3.6f, SpeedMax: 8.8f, Spread: 0.66f, LifeSeconds: 0.32f, Size: 0.30f),
                preset.Core, dynamicAccent);
            EmitRadial(origin,
                new RadialBurst(Count: 6, SpeedMin: 0.6f, SpeedMax: 2.2f, UpMin: 0.2f, UpMax: 1.2f, SizeStart: 0.24f, SizeEnd: 0.72f, LifeSeconds: 0.40f,
                    Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.2f, Drag: 3.2f, Alpha: 0.48f),
                new Color(152, 232, 252), new Color(56, 126, 206));
            EmitRadial(origin,
                new RadialBurst(Count: _rng.Next(7, 11), SpeedMin: 0.9f, SpeedMax: 2.8f, UpMin: 0.4f, UpMax: 1.8f, SizeStart: 0.22f, SizeEnd: 0.06f, LifeSeconds: 0.56f,
                    Sprite: _rng.NextDouble() < 0.5 ? ParticleSprite.ElectricArc : ParticleSprite.Mote, Additive: true, Gravity: -0.4f, Drag: 2.2f, Alpha: 0.94f),
                preset.Core, preset.SecondaryOuter);
        }
        else
        {
            // Blowgun launch: vibrant neon-emerald & orchid-pink spore burst + bright snap flash!
            SpawnStarPop(origin, new StarPop(SizeStart: 0.26f * popScale, SizeEnd: 1.12f * popScale, LifeSeconds: 0.20f), preset.Core, dynamicAccent);
            EmitSparkFan(origin, fwd,
                new SparkFan(Count: _rng.Next(10, 14), SpeedMin: 3.2f, SpeedMax: 7.4f, Spread: 0.46f, LifeSeconds: 0.24f, Size: 0.22f),
                preset.Core, dynamicAccent);
            EmitRadial(origin + fwd * 0.20f,
                new RadialBurst(Count: _rng.Next(5, 8), SpeedMin: 0.8f, SpeedMax: 2.4f, UpMin: 0.2f, UpMax: 1.2f, SizeStart: 0.18f, SizeEnd: 0.06f, LifeSeconds: 0.42f,
                    Sprite: ParticleSprite.Petal, Additive: true, Gravity: 0.8f, Drag: 2.4f, Alpha: 0.90f),
                preset.Glow, preset.Outer);
            EmitRadial(origin + fwd * 0.18f,
                new RadialBurst(Count: 4, SpeedMin: 0.6f, SpeedMax: 1.8f, UpMin: 0.1f, UpMax: 0.7f, SizeStart: 0.18f, SizeEnd: 0.52f, LifeSeconds: 0.32f,
                    Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.15f, Drag: 3.8f, Alpha: 0.45f),
                new Color(172, 242, 128), new Color(72, 124, 58));
        }
    }

    public void EmitProjectileTrailMote(Vector3 position, Vector3 direction, RangedVfxStyle style)
    {
        var back = direction.LengthSquared() > 1e-4f ? -Vector3.Normalize(direction) : -Vector3.UnitZ;
        var preset = AttackVfxPresets.ForRanged(style);
        if (style == RangedVfxStyle.StormBolt)
        {
            Color trailEnd = _rng.NextDouble() < 0.45 ? preset.SecondaryOuter : preset.Outer;
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + RandomSphere(0.15f),
                Vel = back * NextRange(0.6f, 2.0f) + RandomHorizontal(0.2f, 1.0f, -0.2f, 0.9f),
                Life = NextRange(0.24f, 0.42f),
                SizeStart = NextRange(0.20f, 0.28f),
                SizeEnd = 0.05f,
                Aspect = 1.8f,
                Rotation = NextAngle(),
                Spin = NextSigned(7f),
                Gravity = 0.3f,
                Drag = 2.4f,
                AlphaScale = 0.92f,
                ColorStart = preset.Core,
                ColorEnd = trailEnd,
                Sprite = _rng.NextDouble() < 0.55 ? ParticleSprite.Spark : ParticleSprite.ElectricArc,
                Additive = true,
            });
        }
        else
        {
            Color trailStart = _rng.NextDouble() < 0.35 ? preset.Glow : preset.Core;
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position + RandomSphere(0.10f),
                Vel = back * NextRange(0.4f, 1.3f) + RandomHorizontal(0.15f, 0.7f, 0.1f, 0.6f),
                Life = NextRange(0.22f, 0.36f),
                SizeStart = NextRange(0.15f, 0.22f),
                SizeEnd = 0.04f,
                Aspect = 1.3f,
                Rotation = NextAngle(),
                Spin = NextSigned(6f),
                Gravity = 0.5f,
                Drag = 2.6f,
                AlphaScale = 0.88f,
                ColorStart = trailStart,
                ColorEnd = preset.Outer,
                Sprite = _rng.NextDouble() < 0.45 ? ParticleSprite.Spark : ParticleSprite.Mote,
                Additive = true,
            });
        }
    }

    public void EmitProjectileImpactParticles(Vector3 position, RangedVfxStyle style, bool hitTarget)
    {
        var preset = AttackVfxPresets.ForRanged(style);
        float mult = (hitTarget ? 1.18f : 0.92f) * NextRange(0.92f, 1.14f);
        Color dynamicEnd = Color.Lerp(preset.Outer, preset.SecondaryOuter, NextRange(0.0f, 0.75f));

        if (style == RangedVfxStyle.StormBolt)
        {
            // Special Storm Staff arrival explosion: electric core flash + turquoise/violet ring + rain spray + mist!
            SpawnStarPop(position,
                new StarPop(SizeStart: 0.48f * mult, SizeEnd: 2.38f * mult, LifeSeconds: 0.30f),
                Color.White, preset.Glow);
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position,
                Vel = Vector3.Zero,
                Life = 0.36f,
                SizeStart = 0.40f * mult,
                SizeEnd = 2.58f * mult,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(5.2f),
                Gravity = 0f,
                Drag = 0f,
                AlphaScale = 0.95f,
                ColorStart = preset.Core,
                ColorEnd = dynamicEnd,
                Sprite = ParticleSprite.Ring,
                Additive = true,
            });
            EmitRadial(position,
                new RadialBurst(Count: hitTarget ? _rng.Next(18, 24) : 13, SpeedMin: 2.4f, SpeedMax: 6.8f, UpMin: 0.6f, UpMax: 3.6f, SizeStart: 0.32f, SizeEnd: 0.07f, LifeSeconds: 0.44f,
                    Sprite: ParticleSprite.Spark, Additive: true, Gravity: 5.5f, Drag: 2.2f, Alpha: 0.98f, Aspect: 2.3f),
                preset.Core, dynamicEnd);
            EmitRadial(position,
                new RadialBurst(Count: hitTarget ? 8 : 5, SpeedMin: 0.8f, SpeedMax: 2.8f, UpMin: 0.4f, UpMax: 1.6f, SizeStart: 0.28f, SizeEnd: 0.95f, LifeSeconds: 0.48f,
                    Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.3f, Drag: 3.0f, Alpha: 0.56f),
                new Color(152, 226, 248), new Color(52, 108, 184));
            EmitRadial(position,
                new RadialBurst(Count: 10, SpeedMin: 0.6f, SpeedMax: 2.4f, UpMin: 0.8f, UpMax: 2.6f, SizeStart: 0.26f, SizeEnd: 0.06f, LifeSeconds: 0.74f,
                    Sprite: _rng.NextDouble() < 0.5 ? ParticleSprite.ElectricArc : ParticleSprite.Mote, Additive: true, Gravity: -0.6f, Drag: 1.8f, Alpha: 0.94f),
                preset.Glow, preset.SecondaryOuter);
        }
        else
        {
            // Blowgun dart arrival: vivid neon-emerald & orchid-pink spore burst + thorn splinters + glowing ring!
            SpawnStarPop(position,
                new StarPop(SizeStart: 0.34f * mult, SizeEnd: 1.55f * mult, LifeSeconds: 0.24f),
                preset.Core, preset.Glow);
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = position,
                Vel = Vector3.Zero,
                Life = 0.30f,
                SizeStart = 0.30f * mult,
                SizeEnd = 1.85f * mult,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(5.8f),
                Gravity = 0f,
                Drag = 0f,
                AlphaScale = 0.92f,
                ColorStart = preset.Core,
                ColorEnd = preset.Glow,
                Sprite = ParticleSprite.Ring,
                Additive = true,
            });
            EmitRadial(position,
                new RadialBurst(Count: hitTarget ? _rng.Next(13, 18) : 9, SpeedMin: 1.8f, SpeedMax: 5.2f, UpMin: 0.6f, UpMax: 2.8f, SizeStart: 0.26f, SizeEnd: 0.06f, LifeSeconds: 0.36f,
                    Sprite: ParticleSprite.Spark, Additive: true, Gravity: 4.8f, Drag: 2.2f, Alpha: 0.96f, Aspect: 2.1f),
                preset.Core, preset.Glow);
            EmitRadial(position,
                new RadialBurst(Count: 7, SpeedMin: 0.8f, SpeedMax: 2.6f, UpMin: 0.5f, UpMax: 1.8f, SizeStart: 0.24f, SizeEnd: 0.08f, LifeSeconds: 0.52f,
                    Sprite: ParticleSprite.Petal, Additive: true, Gravity: 1.4f, Drag: 2.2f, Alpha: 0.92f),
                preset.Glow, preset.Outer);
            EmitRadial(position,
                new RadialBurst(Count: 6, SpeedMin: 1.4f, SpeedMax: 3.6f, UpMin: 0.9f, UpMax: 2.4f, SizeStart: 0.20f, SizeEnd: 0.10f, LifeSeconds: 0.42f,
                    Sprite: ParticleSprite.Shard, Additive: true, Gravity: 7.4f, Drag: 1.6f, Alpha: 0.92f),
                preset.SecondaryCore, preset.Outer);
        }
    }
}
