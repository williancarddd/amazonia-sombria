using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// World presets (§8.26): consumables, level up, rituals, root seals, tool smoke, seal stones and boss phases.
/// Every number is a named field of an emitter descriptor (D16), and every effect uses the one shared pool.
/// </summary>
public sealed partial class ParticleSystem
{
    public void EmitExtractConsume(Vector3 feetPos, bool isSap)
    {
        var primary = isSap ? new Color(72, 246, 232) : new Color(255, 86, 124);
        var secondary = isSap ? new Color(118, 255, 176) : new Color(255, 206, 112);

        SpawnGroundPulse(feetPos + Vector3.Up * 0.09f,
            new GroundPulse(SizeStart: 0.35f, SizeEnd: 2.6f, LifeSeconds: 0.56f, Additive: true, Alpha: 0.90f),
            primary, secondary);
        SpawnStarPop(feetPos + Vector3.Up * 0.95f, new StarPop(SizeStart: 0.35f, SizeEnd: 1.65f, LifeSeconds: 0.30f), Color.White, primary);

        // Rising double-helix of glowing motes and shimmering petals.
        for (int i = 0; i < 20; i++)
        {
            float ang = i * 0.62f;
            float rad = 0.28f + (i % 4) * 0.14f;
            var colStart = i % 2 == 0 ? primary : secondary;
            var colEnd = i % 2 == 0 ? secondary : Color.White;
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = feetPos + new Vector3(MathF.Cos(ang) * rad, 0.18f + (i % 5) * 0.14f, MathF.Sin(ang) * rad),
                Vel = new Vector3(MathF.Cos(ang + 1.2f) * 0.9f, NextRange(1.4f, 3.0f), MathF.Sin(ang + 1.2f) * 0.9f),
                Life = NextRange(0.68f, 1.12f),
                SizeStart = NextRange(0.22f, 0.34f),
                SizeEnd = 0.06f,
                Aspect = 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(4.0f),
                Gravity = -0.8f,
                Drag = 1.5f,
                AlphaScale = 0.95f,
                ColorStart = colStart,
                ColorEnd = colEnd,
                Sprite = i % 4 == 0 ? ParticleSprite.Spark : ParticleSprite.Mote,
                Additive = true,
            });
        }

        EmitRadial(feetPos + Vector3.Up * 0.70f,
            new RadialBurst(Count: 8, SpeedMin: 0.7f, SpeedMax: 2.0f, UpMin: 1.0f, UpMax: 2.4f, SizeStart: 0.24f, SizeEnd: 0.12f, LifeSeconds: 0.85f,
                Sprite: ParticleSprite.Petal, Additive: false, Gravity: 1.2f, Drag: 1.8f, Alpha: 0.90f),
            primary, secondary);
    }

    public void EmitLevelUp(Vector3 feetPos)
    {
        var ground = feetPos + Vector3.Up * 0.10f;
        var center = feetPos + Vector3.Up * 1.05f;
        SpawnGroundPulse(ground,
            new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.6f, LifeSeconds: 0.72f, Additive: true, Alpha: 0.98f),
            new Color(255, 238, 126), new Color(82, 242, 186));
        SpawnGroundPulse(ground + Vector3.Up * 0.04f,
            new GroundPulse(SizeStart: 0.30f, SizeEnd: 3.2f, LifeSeconds: 0.52f, Additive: true, Alpha: 0.92f),
            Color.White, new Color(255, 168, 72));
        SpawnStarPop(center, new StarPop(SizeStart: 0.65f, SizeEnd: 2.9f, LifeSeconds: 0.42f), Color.White, new Color(255, 218, 92));

        Color[] festival =
        [
            new(255, 232, 92),  // sun gold
            new(86, 248, 164),  // emerald jade
            new(92, 238, 255),  // river cyan
            new(255, 118, 198), // orchid pink
            new(255, 152, 68),  // warm amber
        ];

        for (int i = 0; i < 30; i++)
        {
            float ang = NextAngle();
            float spd = NextRange(1.0f, 3.8f);
            var c0 = festival[i % festival.Length];
            var c1 = festival[(i + 2) % festival.Length];
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = feetPos + new Vector3(MathF.Cos(ang) * 0.35f, NextRange(0.2f, 1.2f), MathF.Sin(ang) * 0.35f),
                Vel = new Vector3(MathF.Cos(ang) * spd, NextRange(2.0f, 4.8f), MathF.Sin(ang) * spd),
                Life = NextRange(0.85f, 1.45f),
                SizeStart = NextRange(0.24f, 0.40f),
                SizeEnd = 0.07f,
                Aspect = i % 3 == 0 ? 2.1f : 1.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(5.0f),
                Gravity = 1.6f,
                Drag = 1.5f,
                AlphaScale = 0.96f,
                ColorStart = c0,
                ColorEnd = c1,
                Sprite = i % 3 == 0 ? ParticleSprite.Spark : i % 3 == 1 ? ParticleSprite.Mote : ParticleSprite.Petal,
                Additive = i % 3 != 2,
            });
        }
    }

    /// <summary>Grand colorful elemental spiral and campfire blaze for Rito da Muda (R-7).</summary>
    public void EmitRitualMolt(Vector3 playerFeetPos, Vector3 campfirePos, Color elementTint)
    {
        var emberGold = new Color(255, 192, 78);
        var ashTint = Color.Lerp(new Color(196, 178, 152), elementTint, 0.55f);

        SpawnGroundPulse(playerFeetPos + Vector3.Up * 0.10f,
            new GroundPulse(SizeStart: 0.45f, SizeEnd: 3.8f, LifeSeconds: 0.85f, Additive: true, Alpha: 0.95f),
            elementTint, emberGold);
        SpawnGroundPulse(campfirePos + Vector3.Up * 0.10f,
            new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.2f, LifeSeconds: 0.92f, Additive: true, Alpha: 0.95f),
            emberGold, elementTint);
        SpawnStarPop(playerFeetPos + Vector3.Up * 1.0f, new StarPop(SizeStart: 0.50f, SizeEnd: 2.5f, LifeSeconds: 0.42f), Color.White, elementTint);
        SpawnStarPop(campfirePos + Vector3.Up * 0.75f, new StarPop(SizeStart: 0.55f, SizeEnd: 2.7f, LifeSeconds: 0.46f), Color.White, emberGold);

        EmitRadial(playerFeetPos + Vector3.Up * 0.40f,
            new RadialBurst(Count: 14, SpeedMin: 0.7f, SpeedMax: 2.1f, UpMin: 0.7f, UpMax: 2.0f, SizeStart: 0.28f, SizeEnd: 0.95f, LifeSeconds: 1.20f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: -0.2f, Drag: 2.2f, Alpha: 0.56f),
            ashTint, new Color(96, 82, 72));

        EmitRadial(playerFeetPos + Vector3.Up * 0.65f,
            new RadialBurst(Count: 16, SpeedMin: 0.9f, SpeedMax: 2.8f, UpMin: 1.2f, UpMax: 3.4f, SizeStart: 0.30f, SizeEnd: 0.12f, LifeSeconds: 1.25f,
                Sprite: ParticleSprite.Petal, Additive: false, Gravity: 0.8f, Drag: 1.6f, Alpha: 0.95f),
            elementTint, emberGold);

        EmitRadial(campfirePos + Vector3.Up * 0.55f,
            new RadialBurst(Count: 22, SpeedMin: 0.8f, SpeedMax: 3.0f, UpMin: 1.8f, UpMax: 4.4f, SizeStart: 0.32f, SizeEnd: 0.08f, LifeSeconds: 1.30f,
                Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.6f, Drag: 1.5f, Alpha: 0.96f),
            emberGold, elementTint);

        // Stream of glowing sparks flowing from protagonist into the campfire.
        var toFire = campfirePos - playerFeetPos;
        for (int i = 0; i < 16; i++)
        {
            float t = i / 15f;
            var pos = Vector3.Lerp(playerFeetPos + Vector3.Up * 0.7f, campfirePos + Vector3.Up * 0.5f, t) + RandomSphere(0.35f);
            var vel = (toFire.LengthSquared() > 1e-4f ? Vector3.Normalize(toFire) : Vector3.UnitX) * NextRange(1.4f, 3.2f)
                      + Vector3.Up * NextRange(0.9f, 2.2f);
            Spawn(ParticleCategory.Combat, new Particle
            {
                Pos = pos,
                Vel = vel,
                Life = NextRange(0.75f, 1.25f),
                SizeStart = NextRange(0.24f, 0.36f),
                SizeEnd = 0.07f,
                Aspect = 2.0f,
                Rotation = NextAngle(),
                Spin = NextSigned(3.5f),
                Gravity = -0.3f,
                Drag = 1.4f,
                AlphaScale = 0.96f,
                ColorStart = Color.Lerp(elementTint, Color.White, 0.30f),
                ColorEnd = emberGold,
                Sprite = ParticleSprite.Spark,
                Additive = true,
            });
        }
    }

    public void EmitRootSealOpened(Vector3 position)
    {
        var ground = position + Vector3.Up * 0.12f;
        var mid = position + Vector3.Up * 1.20f;
        var jade = new Color(118, 248, 198);
        var gold = new Color(255, 220, 108);

        SpawnGroundPulse(ground, new GroundPulse(SizeStart: 0.6f, SizeEnd: 5.4f, LifeSeconds: 0.75f, Additive: true, Alpha: 0.98f), jade, gold);
        SpawnGroundPulse(ground + Vector3.Up * 0.05f,
            new GroundPulse(SizeStart: 0.4f, SizeEnd: 3.6f, LifeSeconds: 0.56f, Additive: true, Alpha: 0.90f),
            Color.White, jade);
        SpawnStarPop(mid, new StarPop(SizeStart: 0.70f, SizeEnd: 3.1f, LifeSeconds: 0.42f), Color.White, jade);

        EmitRadial(mid,
            new RadialBurst(Count: 18, SpeedMin: 2.2f, SpeedMax: 6.2f, UpMin: 2.0f, UpMax: 5.2f, SizeStart: 0.38f, SizeEnd: 0.18f, LifeSeconds: 0.85f,
                Sprite: ParticleSprite.Shard, Additive: false, Gravity: 10.5f, Drag: 1.2f, Alpha: 0.96f),
            new Color(122, 92, 76), new Color(48, 34, 38));
        EmitRadial(mid,
            new RadialBurst(Count: 16, SpeedMin: 1.6f, SpeedMax: 4.8f, UpMin: 1.5f, UpMax: 3.8f, SizeStart: 0.34f, SizeEnd: 0.16f, LifeSeconds: 1.05f,
                Sprite: ParticleSprite.Leaf, Additive: false, Gravity: 2.2f, Drag: 1.7f, Alpha: 0.95f),
            new Color(98, 228, 114), new Color(46, 152, 72));
        EmitRadial(mid,
            new RadialBurst(Count: 24, SpeedMin: 1.4f, SpeedMax: 5.4f, UpMin: 1.2f, UpMax: 4.2f, SizeStart: 0.34f, SizeEnd: 0.08f, LifeSeconds: 1.10f,
                Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.7f, Drag: 1.6f, Alpha: 0.98f),
            jade, gold);
    }

    /// <summary>A thick spore-smoke cloud (a tool whose effect hides the player).</summary>
    public void EmitSmokeBurst(Vector3 position)
    {
        var ground = position + Vector3.Up * 0.10f;
        var chest = position + Vector3.Up * 0.80f;
        var sporeJade = new Color(126, 242, 186);
        var mistViolet = new Color(166, 114, 248);

        SpawnGroundPulse(ground,
            new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.4f, LifeSeconds: 0.62f, Additive: true, Alpha: 0.92f),
            sporeJade, mistViolet);
        SpawnStarPop(chest, new StarPop(SizeStart: 0.40f, SizeEnd: 1.9f, LifeSeconds: 0.28f), Color.White, sporeJade);

        // Dense swirling spore-smoke cloud.
        EmitRadial(chest,
            new RadialBurst(Count: 20, SpeedMin: 0.8f, SpeedMax: 3.2f, UpMin: 0.4f, UpMax: 2.1f, SizeStart: 0.55f, SizeEnd: 1.85f, LifeSeconds: 1.35f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: -0.15f, Drag: 2.1f, Alpha: 0.72f),
            new Color(142, 168, 156), new Color(58, 52, 78));
        EmitRadial(chest,
            new RadialBurst(Count: 22, SpeedMin: 0.9f, SpeedMax: 3.8f, UpMin: 0.8f, UpMax: 3.0f, SizeStart: 0.26f, SizeEnd: 0.08f, LifeSeconds: 1.40f,
                Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.5f, Drag: 1.6f, Alpha: 0.94f),
            sporeJade, mistViolet);
        EmitRadial(chest,
            new RadialBurst(Count: 10, SpeedMin: 1.2f, SpeedMax: 3.6f, UpMin: 1.0f, UpMax: 2.6f, SizeStart: 0.26f, SizeEnd: 0.14f, LifeSeconds: 0.95f,
                Sprite: ParticleSprite.Leaf, Additive: false, Gravity: 1.8f, Drag: 1.9f, Alpha: 0.90f),
            new Color(118, 224, 132), new Color(68, 132, 82));
    }

    public void EmitSealStoneAligned(Vector3 position)
    {
        var ground = position + Vector3.Up * 0.12f;
        var top = position + Vector3.Up * 1.15f;
        var cyan = new Color(112, 242, 255);
        var gold = new Color(255, 226, 118);

        SpawnGroundPulse(ground, new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.6f, LifeSeconds: 0.68f, Additive: true, Alpha: 0.96f), cyan, gold);
        SpawnGroundPulse(ground + Vector3.Up * 0.04f,
            new GroundPulse(SizeStart: 0.30f, SizeEnd: 3.0f, LifeSeconds: 0.48f, Additive: true, Alpha: 0.90f),
            Color.White, cyan);
        SpawnStarPop(top, new StarPop(SizeStart: 0.55f, SizeEnd: 2.6f, LifeSeconds: 0.40f), Color.White, cyan);

        EmitRadial(top,
            new RadialBurst(Count: 22, SpeedMin: 0.8f, SpeedMax: 3.2f, UpMin: 1.6f, UpMax: 4.2f, SizeStart: 0.30f, SizeEnd: 0.08f, LifeSeconds: 1.25f,
                Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.7f, Drag: 1.5f, Alpha: 0.96f),
            cyan, gold);
        EmitRadial(top,
            new RadialBurst(Count: 12, SpeedMin: 1.8f, SpeedMax: 4.8f, UpMin: 1.4f, UpMax: 3.6f, SizeStart: 0.28f, SizeEnd: 0.08f, LifeSeconds: 0.55f,
                Sprite: ParticleSprite.Spark, Additive: true, Gravity: 2.8f, Drag: 1.9f, Alpha: 0.96f, Aspect: 2.2f),
            gold, cyan);
    }

    /// <summary>The grit a Pedra-Selo grinds out of the ground while it turns into place (V100).</summary>
    public void EmitStoneGrind(Vector3 position)
    {
        EmitRadial(position + Vector3.Up * 0.20f,
            new RadialBurst(Count: 18, SpeedMin: 0.5f, SpeedMax: 1.8f, UpMin: 0.2f, UpMax: 0.9f, SizeStart: 0.35f, SizeEnd: 1.10f, LifeSeconds: 1.50f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: 0.2f, Drag: 2.0f, Alpha: 0.70f),
            new Color(126, 114, 92), new Color(78, 74, 66));
    }

    public void EmitBossPhaseBurst(Vector3 position)
    {
        var ground = position + Vector3.Up * 0.14f;
        var center = position + Vector3.Up * 1.30f;
        var coldMist = new Color(148, 246, 255);
        var voidViolet = new Color(168, 86, 255);

        SpawnGroundPulse(ground,
            new GroundPulse(SizeStart: 0.60f, SizeEnd: 6.2f, LifeSeconds: 0.78f, Additive: true, Alpha: 0.98f),
            coldMist, voidViolet);
        SpawnGroundPulse(ground + Vector3.Up * 0.06f,
            new GroundPulse(SizeStart: 0.40f, SizeEnd: 4.2f, LifeSeconds: 0.58f, Additive: true, Alpha: 0.92f),
            Color.White, coldMist);
        SpawnStarPop(center, new StarPop(SizeStart: 0.85f, SizeEnd: 3.6f, LifeSeconds: 0.48f), Color.White, voidViolet);

        EmitRadial(center,
            new RadialBurst(Count: 26, SpeedMin: 2.4f, SpeedMax: 7.6f, UpMin: 1.2f, UpMax: 4.6f, SizeStart: 0.36f, SizeEnd: 0.09f, LifeSeconds: 0.72f,
                Sprite: ParticleSprite.Spark, Additive: true, Gravity: 3.0f, Drag: 1.8f, Alpha: 0.98f, Aspect: 2.6f),
            coldMist, voidViolet);
        EmitRadial(center,
            new RadialBurst(Count: 20, SpeedMin: 1.2f, SpeedMax: 4.2f, UpMin: 1.0f, UpMax: 3.6f, SizeStart: 0.34f, SizeEnd: 0.09f, LifeSeconds: 1.20f,
                Sprite: ParticleSprite.Mote, Additive: true, Gravity: -0.8f, Drag: 1.5f, Alpha: 0.96f),
            voidViolet, coldMist);
        EmitRadial(center,
            new RadialBurst(Count: 12, SpeedMin: 1.0f, SpeedMax: 3.4f, UpMin: 0.6f, UpMax: 2.0f, SizeStart: 0.50f, SizeEnd: 1.65f, LifeSeconds: 0.95f,
                Sprite: ParticleSprite.Puff, Additive: false, Gravity: -0.2f, Drag: 2.2f, Alpha: 0.62f),
            new Color(108, 126, 178), new Color(42, 34, 72));
    }

    public void EmitBossThornBurst(Vector3 position)
    {
        var ground = position + Vector3.Up * 0.16f;
        var center = position + Vector3.Up * 0.38f;
        var livingGreen = new Color(155, 202, 68);
        var barkBrown = new Color(96, 66, 42);
        SpawnGroundPulse(ground,
            new GroundPulse(SizeStart: 0.45f, SizeEnd: 4.4f, LifeSeconds: 0.46f, Additive: false, Alpha: 0.76f),
            livingGreen, barkBrown);
        EmitRadial(center,
            new RadialBurst(Count: 22, SpeedMin: 1.8f, SpeedMax: 5.6f, UpMin: 1.2f, UpMax: 3.8f,
                SizeStart: 0.34f, SizeEnd: 0.08f, LifeSeconds: 0.70f,
                Sprite: ParticleSprite.Shard, Additive: false, Gravity: 8.5f, Drag: 1.4f, Alpha: 0.96f, Aspect: 2.4f),
            new Color(193, 211, 104), barkBrown);
    }
}
