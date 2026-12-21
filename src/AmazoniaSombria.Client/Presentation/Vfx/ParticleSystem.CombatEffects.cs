using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Combat presets (§8.26): hit sparks, elemental casts, shield glints and death bursts.
/// Every number is a named field of an emitter descriptor (D16), and every effect uses the one shared pool.
/// </summary>
public sealed partial class ParticleSystem
{
    public void EmitHitImpact(Vector3 hitPos, Color primary, Color accent, bool critical)
    {
        var center = hitPos + Vector3.Up * 0.88f;

        // Dazzling starburst flash at the exact impact point.
        Spawn(ParticleCategory.Combat, new Particle
        {
            Pos = center,
            Vel = Vector3.Zero,
            Life = critical ? 0.28f : 0.18f,
            SizeStart = critical ? 0.55f : 0.35f,
            SizeEnd = critical ? 2.10f : 1.15f,
            Aspect = 1.0f,
            Rotation = NextAngle(),
            Spin = critical ? 4.2f : 2.2f,
            Gravity = 0f,
            Drag = 0f,
            AlphaScale = 1.0f,
            ColorStart = Color.White,
            ColorEnd = primary,
            Sprite = ParticleSprite.StarFlash,
            Additive = true,
        });

        if (critical)
        {
            // Secondary cross-rotated crimson/magenta starburst + expanding shockwave ring.
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = center,
                Vel = Vector3.Zero,
                Life = 0.34f,
                SizeStart = 0.45f,
                SizeEnd = 2.55f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = -3.4f,
                Gravity = 0f,
                Drag = 0f,
                AlphaScale = 0.88f,
                ColorStart = accent,
                ColorEnd = new Color(255, 76, 132),
                Sprite = ParticleSprite.StarFlash,
                Additive = true,
            });

            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = center,
                Vel = Vector3.Zero,
                Life = 0.36f,
                SizeStart = 0.35f,
                SizeEnd = 2.85f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = 1.8f,
                Gravity = 0f,
                Drag = 0f,
                AlphaScale = 0.92f,
                ColorStart = new Color(255, 232, 120),
                ColorEnd = primary,
                Sprite = ParticleSprite.Ring,
                Additive = true,
            });
        }

        // High-energy glowing spark shower.
        EmitRadial(center,
            new RadialBurst(Count: critical ? 18 : 9, SpeedMin: critical ? 2.8f : 1.8f, SpeedMax: critical ? 6.8f : 4.2f, UpMin: 0.6f, UpMax: critical ? 3.8f : 2.2f, SizeStart: critical ? 0.34f : 0.24f, SizeEnd: 0.08f, LifeSeconds: critical ? 0.46f : 0.30f,
                Sprite: ParticleSprite.Spark, Additive: true, Gravity: 6.2f, Drag: 2.2f, Alpha: 0.98f, Aspect: 2.4f),
            Color.Lerp(Color.White, primary, 0.35f), accent);

        // Angular flying splinters / bark shards.
        EmitRadial(center,
            new RadialBurst(Count: critical ? 9 : 4, SpeedMin: 1.6f, SpeedMax: critical ? 4.8f : 3.0f, UpMin: 1.0f, UpMax: 3.2f, SizeStart: critical ? 0.26f : 0.19f, SizeEnd: 0.12f, LifeSeconds: critical ? 0.55f : 0.42f,
                Sprite: ParticleSprite.Shard, Additive: false, Gravity: 8.5f, Drag: 1.4f, Alpha: 0.94f),
            Color.Lerp(primary, new Color(235, 210, 175), 0.45f), new Color(72, 52, 46));

        // Soft impact smoke puff + lingering luminous motes on crit.
        EmitRadial(center,
            new RadialBurst(Count: critical ? 6 : 4, SpeedMin: 0.6f, SpeedMax: 2.0f, UpMin: 0.3f, UpMax: 1.1f, SizeStart: 0.26f, SizeEnd: critical ? 0.96f : 0.65f, LifeSeconds: 0.42f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.2f, Drag: 3.5f, Alpha: 0.52f),
            Color.Lerp(primary, new Color(215, 198, 178), 0.55f), new Color(84, 72, 66));

        if (critical)
        {
            EmitRadial(center,
                new RadialBurst(Count: 10, SpeedMin: 0.6f, SpeedMax: 2.4f, UpMin: 0.8f, UpMax: 2.4f, SizeStart: 0.24f, SizeEnd: 0.06f, LifeSeconds: 0.78f,
                    Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.6f, Drag: 1.9f, Alpha: 0.92f),
                new Color(255, 240, 148), accent);
        }
    }

    /// <summary>
    /// Multi-layered elemental cast signature of each of the five paths, chosen by <see cref="ElementVfxPalette"/>
    /// (and a bright amber signature for a neutral or unknown cast).
    /// </summary>
    public void EmitAbilityCast(Vector3 origin, Vector3 direction, ElementCastRecipe recipe)
    {
        var ground = origin + Vector3.Up * 0.09f;
        var chest = origin + Vector3.Up * 0.95f;
        var fwd = direction.LengthSquared() > 1e-4f ? Vector3.Normalize(direction) : Vector3.UnitZ;

        switch (recipe)
        {
            case ElementCastRecipe.Stone:
                // Volcanic basalt shards + blazing ochre/amber-gold ground shockwave + fiery magma sparks.
                SpawnGroundPulse(ground,
                    new GroundPulse(SizeStart: 0.45f, SizeEnd: 3.8f, LifeSeconds: 0.46f, Additive: true, Alpha: 0.95f),
                    new Color(255, 212, 92), new Color(224, 96, 36));
                SpawnGroundPulse(ground + Vector3.Up * 0.02f,
                    new GroundPulse(SizeStart: 0.30f, SizeEnd: 2.5f, LifeSeconds: 0.34f, Additive: true, Alpha: 0.85f),
                    Color.White, new Color(255, 174, 58));
                SpawnStarPop(chest,
                    new StarPop(SizeStart: 0.5f, SizeEnd: 2.2f, LifeSeconds: 0.28f),
                    new Color(255, 232, 132), new Color(236, 118, 42));
                EmitRadial(ground + Vector3.Up * 0.15f,
                    new RadialBurst(Count: 14, SpeedMin: 1.8f, SpeedMax: 5.2f, UpMin: 2.4f, UpMax: 5.4f, SizeStart: 0.34f, SizeEnd: 0.16f, LifeSeconds: 0.72f,
                        Sprite: ParticleSprite.Shard, Additive: false, Gravity: 11.5f, Drag: 1.1f, Alpha: 0.96f),
                    new Color(222, 152, 76), new Color(64, 54, 52));
                EmitRadial(chest,
                    new RadialBurst(Count: 18, SpeedMin: 2.0f, SpeedMax: 5.8f, UpMin: 1.2f, UpMax: 4.0f, SizeStart: 0.32f, SizeEnd: 0.09f, LifeSeconds: 0.54f,
                        Sprite: ParticleSprite.Spark, Additive: true, Gravity: 4.5f, Drag: 2.0f, Alpha: 0.98f, Aspect: 2.3f),
                    new Color(255, 244, 168), new Color(242, 92, 34));
                EmitRadial(ground + Vector3.Up * 0.20f,
                    new RadialBurst(Count: 8, SpeedMin: 1.0f, SpeedMax: 3.0f, UpMin: 0.4f, UpMax: 1.2f, SizeStart: 0.42f, SizeEnd: 1.25f, LifeSeconds: 0.65f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.3f, Drag: 2.9f, Alpha: 0.58f),
                    new Color(188, 134, 82), new Color(78, 62, 52));
                break;

            case ElementCastRecipe.Seasons:
                // Electric turquoise/cyan flood ring + lightning starburst + sapphire water arcs + aurora motes.
                SpawnGroundPulse(ground,
                    new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.1f, LifeSeconds: 0.52f, Additive: true, Alpha: 0.95f),
                    new Color(142, 252, 255), new Color(56, 128, 255));
                SpawnGroundPulse(ground + Vector3.Up * 0.03f,
                    new GroundPulse(SizeStart: 0.30f, SizeEnd: 2.7f, LifeSeconds: 0.38f, Additive: true, Alpha: 0.85f),
                    new Color(255, 246, 164), new Color(64, 224, 245));
                SpawnStarPop(chest,
                    new StarPop(SizeStart: 0.55f, SizeEnd: 2.4f, LifeSeconds: 0.30f),
                    new Color(214, 255, 255), new Color(72, 188, 255));
                EmitSparkFan(chest, fwd,
                    new SparkFan(Count: 14, SpeedMin: 3.2f, SpeedMax: 7.6f, Spread: 0.85f, LifeSeconds: 0.42f, Size: 0.34f),
                    new Color(186, 255, 255), new Color(58, 136, 255));
                EmitRadial(chest,
                    new RadialBurst(Count: 16, SpeedMin: 0.9f, SpeedMax: 3.2f, UpMin: 0.9f, UpMax: 3.0f, SizeStart: 0.30f, SizeEnd: 0.08f, LifeSeconds: 0.95f,
                        Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.5f, Drag: 1.7f, Alpha: 0.95f),
                    new Color(128, 248, 240), new Color(138, 112, 255));
                EmitRadial(ground + Vector3.Up * 0.25f,
                    new RadialBurst(Count: 8, SpeedMin: 1.1f, SpeedMax: 2.8f, UpMin: 0.5f, UpMax: 1.6f, SizeStart: 0.36f, SizeEnd: 1.15f, LifeSeconds: 0.68f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.2f, Drag: 2.6f, Alpha: 0.48f),
                    new Color(156, 232, 246), new Color(72, 134, 198));
                break;

            case ElementCastRecipe.Flora:
                // Lush emerald & neon-lime shockwave + tornado of tropical leaves & orchid-magenta/coral blossoms + golden pollen.
                SpawnGroundPulse(ground,
                    new GroundPulse(SizeStart: 0.40f, SizeEnd: 3.8f, LifeSeconds: 0.50f, Additive: true, Alpha: 0.92f),
                    new Color(156, 255, 118), new Color(42, 212, 112));
                SpawnStarPop(chest,
                    new StarPop(SizeStart: 0.45f, SizeEnd: 2.1f, LifeSeconds: 0.28f),
                    new Color(236, 255, 168), new Color(86, 238, 112));
                EmitRadial(chest,
                    new RadialBurst(Count: 14, SpeedMin: 1.6f, SpeedMax: 4.6f, UpMin: 1.4f, UpMax: 3.6f, SizeStart: 0.34f, SizeEnd: 0.18f, LifeSeconds: 0.88f,
                        Sprite: ParticleSprite.Leaf, Additive: false, Gravity: 2.4f, Drag: 1.9f, Alpha: 0.96f),
                    new Color(124, 242, 92), new Color(36, 152, 68));
                EmitRadial(chest,
                    new RadialBurst(Count: 12, SpeedMin: 1.2f, SpeedMax: 3.8f, UpMin: 1.2f, UpMax: 3.4f, SizeStart: 0.30f, SizeEnd: 0.16f, LifeSeconds: 0.96f,
                        Sprite: ParticleSprite.Petal, Additive: false, Gravity: 1.8f, Drag: 1.7f, Alpha: 0.96f),
                    new Color(255, 114, 206), new Color(255, 202, 86));
                EmitRadial(chest,
                    new RadialBurst(Count: 16, SpeedMin: 0.8f, SpeedMax: 2.9f, UpMin: 0.8f, UpMax: 2.6f, SizeStart: 0.28f, SizeEnd: 0.08f, LifeSeconds: 1.05f,
                        Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.7f, Drag: 1.6f, Alpha: 0.94f),
                    new Color(242, 255, 134), new Color(64, 242, 156));
                break;

            case ElementCastRecipe.Dead:
                // Spectral ice-cyan & amethyst-violet shockwave + ghostly lunar star + rising spirit wisps + violet mist.
                SpawnGroundPulse(ground,
                    new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.0f, LifeSeconds: 0.54f, Additive: true, Alpha: 0.94f),
                    new Color(164, 244, 255), new Color(138, 72, 236));
                SpawnGroundPulse(ground + Vector3.Up * 0.03f,
                    new GroundPulse(SizeStart: 0.25f, SizeEnd: 2.4f, LifeSeconds: 0.40f, Additive: true, Alpha: 0.80f),
                    new Color(220, 172, 255), new Color(72, 198, 224));
                SpawnStarPop(chest,
                    new StarPop(SizeStart: 0.50f, SizeEnd: 2.3f, LifeSeconds: 0.32f),
                    new Color(224, 248, 255), new Color(156, 92, 255));
                EmitRadial(chest,
                    new RadialBurst(Count: 18, SpeedMin: 0.9f, SpeedMax: 3.4f, UpMin: 1.0f, UpMax: 3.4f, SizeStart: 0.34f, SizeEnd: 0.09f, LifeSeconds: 1.08f,
                        Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.8f, Drag: 1.6f, Alpha: 0.96f),
                    new Color(148, 246, 255), new Color(152, 74, 242));
                EmitSparkFan(chest, fwd,
                    new SparkFan(Count: 12, SpeedMin: 2.8f, SpeedMax: 6.8f, Spread: 0.70f, LifeSeconds: 0.40f, Size: 0.30f),
                    new Color(212, 244, 255), new Color(148, 86, 248));
                EmitRadial(ground + Vector3.Up * 0.30f,
                    new RadialBurst(Count: 9, SpeedMin: 0.9f, SpeedMax: 2.6f, UpMin: 0.5f, UpMax: 1.7f, SizeStart: 0.40f, SizeEnd: 1.30f, LifeSeconds: 0.76f,
                        Sprite: ParticleSprite.Puff, Additive: false, Gravity: -0.3f, Drag: 2.5f, Alpha: 0.56f),
                    new Color(108, 72, 168), new Color(46, 38, 86));
                break;

            case ElementCastRecipe.Animals:
                // Blazing sun-gold & urucum-crimson predatory slash sparks + fiery shockwave + crimson petals + wild amber motes.
                SpawnGroundPulse(ground,
                    new GroundPulse(SizeStart: 0.42f, SizeEnd: 3.7f, LifeSeconds: 0.44f, Additive: true, Alpha: 0.95f),
                    new Color(255, 220, 86), new Color(238, 56, 48));
                SpawnStarPop(chest,
                    new StarPop(SizeStart: 0.52f, SizeEnd: 2.35f, LifeSeconds: 0.26f),
                    new Color(255, 246, 162), new Color(246, 72, 54));
                EmitSparkFan(chest, fwd,
                    new SparkFan(Count: 18, SpeedMin: 3.8f, SpeedMax: 8.6f, Spread: 0.75f, LifeSeconds: 0.38f, Size: 0.38f),
                    new Color(255, 238, 124), new Color(238, 52, 42));
                EmitRadial(chest,
                    new RadialBurst(Count: 12, SpeedMin: 1.4f, SpeedMax: 4.4f, UpMin: 1.0f, UpMax: 3.0f, SizeStart: 0.30f, SizeEnd: 0.14f, LifeSeconds: 0.76f,
                        Sprite: ParticleSprite.Petal, Additive: false, Gravity: 2.6f, Drag: 1.8f, Alpha: 0.95f),
                    new Color(248, 82, 58), new Color(255, 198, 66));
                EmitRadial(chest,
                    new RadialBurst(Count: 14, SpeedMin: 0.9f, SpeedMax: 3.2f, UpMin: 0.9f, UpMax: 2.8f, SizeStart: 0.28f, SizeEnd: 0.08f, LifeSeconds: 0.88f,
                        Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.6f, Drag: 1.8f, Alpha: 0.95f),
                    new Color(255, 224, 96), new Color(236, 76, 42));
                break;

            default:
                SpawnGroundPulse(ground,
                    new GroundPulse(SizeStart: 0.4f, SizeEnd: 3.0f, LifeSeconds: 0.40f, Additive: true, Alpha: 0.85f),
                    new Color(255, 226, 132), new Color(224, 152, 68));
                SpawnStarPop(chest, new StarPop(SizeStart: 0.4f, SizeEnd: 1.8f, LifeSeconds: 0.24f), Color.White, new Color(255, 206, 102));
                EmitSparkFan(chest, fwd,
                    new SparkFan(Count: 12, SpeedMin: 2.6f, SpeedMax: 6.2f, Spread: 0.8f, LifeSeconds: 0.36f, Size: 0.30f),
                    new Color(255, 242, 178), new Color(240, 158, 64));
                break;
        }
    }

    /// <summary>
    /// A hit fully soaked by a shield (V8 N2): a pale glint and a thin ring where the blow landed, instead of the red
    /// number, the hurt flash and the screen shake of a hit that hurt.
    /// </summary>
    public void EmitShieldAbsorb(Vector3 hitPosition)
    {
        var center = hitPosition + Vector3.Up * 0.95f;
        var glint = new Color(236, 244, 255);
        var rim = new Color(176, 206, 236);

        SpawnStarPop(center, new StarPop(SizeStart: 0.30f, SizeEnd: 1.10f, LifeSeconds: 0.20f), Color.White, rim);
        Spawn(ParticleCategory.Combat, new Particle
        {
            Pos = center,
            Life = 0.30f,
            SizeStart = 0.45f,
            SizeEnd = 1.65f,
            Rotation = NextAngle(),
            Spin = 2.2f,
            AlphaScale = 0.85f,
            ColorStart = glint,
            ColorEnd = rim,
            Sprite = ParticleSprite.Ring,
            Additive = true,
        });
        EmitRadial(center,
            new RadialBurst(Count: 6, SpeedMin: 1.2f, SpeedMax: 3.0f, UpMin: 0.4f, UpMax: 1.6f, SizeStart: 0.16f, SizeEnd: 0.05f, LifeSeconds: 0.26f,
                Sprite: ParticleSprite.Spark, Additive: true, Gravity: 3.0f, Drag: 2.6f, Alpha: 0.90f, Aspect: 1.8f),
            glint, rim);
    }

    /// <summary>
    /// A boss held at its health gate (V62) took a hit that dealt nothing: "the form resists" (Q-20). The reverse of the
    /// shield glint, so the player does not look for a shield to break: a dark ring closing in and ash-violet motes
    /// pulled into the body, no white flash.
    /// </summary>
    public void EmitGateResist(Vector3 hitPosition)
    {
        var center = hitPosition + Vector3.Up * 0.95f;
        var core = new Color(58, 34, 72);
        var rim = new Color(122, 92, 138);

        Spawn(ParticleCategory.Combat, new Particle
        {
            Pos = center,
            Life = 0.34f,
            SizeStart = 1.90f,
            SizeEnd = 0.35f,
            Rotation = NextAngle(),
            Spin = -1.6f,
            AlphaScale = 0.80f,
            ColorStart = rim,
            ColorEnd = core,
            Sprite = ParticleSprite.Ring,
            Additive = false,
        });
        const int motes = 8;
        const float startRadius = 0.85f;
        const float life = 0.30f;
        for (int i = 0; i < motes; i++)
        {
            float angle = NextAngle();
            var outward = new Vector3(MathF.Cos(angle), NextRange(-0.35f, 0.45f), MathF.Sin(angle));
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = center + outward * startRadius,
                Vel = -outward * (startRadius / life),
                Life = life,
                SizeStart = 0.14f,
                SizeEnd = 0.05f,
                AlphaScale = 0.90f,
                ColorStart = rim,
                ColorEnd = core,
                Sprite = ParticleSprite.Mote,
                Additive = false,
            });
        }
    }

    /// <summary>Death burst of a hostile: a spirit dissolving, or a toxic spray for a ranged spitter (R8-17).</summary>
    public void EmitHostileDeath(Vector3 position, bool toxic)
    {
        var center = position + Vector3.Up * 0.90f;
        var c0 = toxic ? new Color(188, 255, 76) : new Color(168, 126, 255);
        var c1 = toxic ? new Color(64, 198, 72) : new Color(92, 224, 238);

        SpawnGroundPulse(position + Vector3.Up * 0.09f,
            new GroundPulse(SizeStart: 0.35f, SizeEnd: 2.8f, LifeSeconds: 0.48f, Additive: true, Alpha: 0.88f),
            c0, c1);
        SpawnStarPop(center, new StarPop(SizeStart: 0.45f, SizeEnd: 2.0f, LifeSeconds: 0.28f), Color.White, c0);
        EmitRadial(center,
            new RadialBurst(Count: 16, SpeedMin: 1.4f, SpeedMax: 4.6f, UpMin: 1.2f, UpMax: 3.4f, SizeStart: 0.30f, SizeEnd: 0.08f, LifeSeconds: 0.72f,
                Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.5f, Drag: 1.9f, Alpha: 0.95f),
            c0, c1);
        EmitRadial(center,
            new RadialBurst(Count: 10, SpeedMin: 1.5f, SpeedMax: 4.2f, UpMin: 1.0f, UpMax: 2.8f, SizeStart: 0.28f, SizeEnd: 0.14f, LifeSeconds: 0.68f,
                Sprite: toxic ? ParticleSprite.Leaf : ParticleSprite.Shard, Additive: false, Gravity: 5.2f, Drag: 1.8f, Alpha: 0.92f),
            toxic ? new Color(122, 212, 68) : new Color(118, 92, 164), new Color(42, 34, 48));
        EmitRadial(center,
            new RadialBurst(Count: 7, SpeedMin: 0.6f, SpeedMax: 2.0f, UpMin: 0.4f, UpMax: 1.4f, SizeStart: 0.34f, SizeEnd: 1.15f, LifeSeconds: 0.64f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: -0.2f, Drag: 2.6f, Alpha: 0.56f),
            Color.Lerp(c0, new Color(72, 62, 82), 0.55f), new Color(36, 30, 44));
    }

    public void EmitVineFibers(Vector3 position) =>
        EmitRadial(position + Vector3.Up * 0.83f,
            new RadialBurst(Count: 5, SpeedMin: 1.2f, SpeedMax: 2.6f, UpMin: 0.6f, UpMax: 1.6f,
                SizeStart: 0.18f, SizeEnd: 0.06f, LifeSeconds: 0.25f, Sprite: ParticleSprite.Shard,
                Additive: false, Gravity: 5f, Drag: 1.2f, Alpha: 0.9f),
            new Color(191, 168, 91), new Color(103, 116, 56));

    /// <summary>
    /// A wooden prop (training post) breaking: bark splinters and dust, no spirit, because nothing living dies (R8-17).
    /// </summary>
    public void EmitSplinterBurst(Vector3 position)
    {
        var center = position + Vector3.Up * 0.80f;
        var bark = new Color(142, 104, 66);
        var dust = new Color(150, 132, 104);

        SpawnGroundPulse(position + Vector3.Up * 0.08f,
            new GroundPulse(SizeStart: 0.35f, SizeEnd: 1.9f, LifeSeconds: 0.40f, Additive: false, Alpha: 0.55f),
            dust, new Color(96, 82, 62));
        EmitRadial(center,
            new RadialBurst(Count: 14, SpeedMin: 1.6f, SpeedMax: 4.6f, UpMin: 1.2f, UpMax: 3.6f, SizeStart: 0.26f, SizeEnd: 0.14f, LifeSeconds: 0.70f,
                Sprite: ParticleSprite.Shard, Additive: false, Gravity: 9.5f, Drag: 1.3f, Alpha: 0.95f),
            bark, new Color(72, 52, 36));
        EmitRadial(center,
            new RadialBurst(Count: 7, SpeedMin: 0.6f, SpeedMax: 2.0f, UpMin: 0.3f, UpMax: 1.2f, SizeStart: 0.30f, SizeEnd: 0.95f, LifeSeconds: 0.55f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.3f, Drag: 3.0f, Alpha: 0.55f),
            dust, new Color(84, 72, 58));
    }
}
