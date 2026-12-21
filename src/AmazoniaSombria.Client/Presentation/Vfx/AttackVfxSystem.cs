using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Core.Combat;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>
/// Pre-allocated geometric attack VFX owned by <see cref="Feedback.FeedbackDirector"/> (§4.4, §8.26): tilted slash
/// arcs, three-claw rakes, thrust beams, staff launch vortices, tapered projectile ribbons and arrival bursts. Looks come
/// from <see cref="VfxProfileRegistry"/> styles and their colours from the public <see cref="AttackVfxPresets"/> table
/// (shared with the Totem demo, V24); melee geometry is scaled so its tip lands at the weapon's real reach (R8-05). The staff windup ages on simulated time, everything else on the clamped real time (R8-14).
/// </summary>
public sealed partial class AttackVfxSystem : IDisposable
{
    private const int EffectCapacity = 96;
    private const int TrailPoolCapacity = 24;
    private const int TrailMaxPoints = 10;

    private enum EffectKind : byte
    {
        SlashArc = 0,
        ClawMarks = 1,
        ThrustBeam = 2,
        StormVortex = 3,
        GroundBurst = 4,
        WindupCharge = 5,
    }

    private struct ActiveEffect
    {
        public EffectKind Kind;
        public Vector3 Origin;
        public Vector3 Direction;
        public float Delay;
        public float Age;
        public float Life;
        public float LengthStart;
        public float LengthEnd;
        public float WidthStart;
        public float WidthEnd;
        public float ForwardOffset;
        public float HeightOffset;
        public float TiltRadians;   // Roll angle around attack forward axis (e.g. diagonal / or \ for claw X)
        public float PitchRadians;  // Pitch toward camera for top-down legibility
        public float SpinRate;
        public float SweepSign;     // +1 or -1 for sweep direction / mirror
        public Color OuterColor;
        public Color CoreColor;
        public float OuterAlpha;
        public float CoreAlpha;
        public bool Alive;
    }

    private sealed class ProjectileTrail
    {
        public int ProjectileId;
        public RangedVfxStyle Style;
        public readonly Vector3[] Points = new Vector3[TrailMaxPoints];
        public int Count;
        public float SampleTimer;
        public float FadeAge;
        public float FadeDuration;
        public bool Detached;
        public bool Active;
    }

    private readonly ActiveEffect[] _effects = new ActiveEffect[EffectCapacity];
    private readonly ProjectileTrail[] _trails = new ProjectileTrail[TrailPoolCapacity];
    private int _effectCursor;

    private readonly Texture2D _slashArcTex;
    private readonly Texture2D _clawMarksTex;
    private readonly Texture2D _thrustBeamTex;
    private readonly Texture2D _stormVortexTex;
    private readonly Texture2D _stormOrbTex;
    private readonly Texture2D _thornDartTex;
    private readonly Texture2D _trailRibbonTex;
    private readonly Texture2D _impactCrackTex;
    private readonly VfxProfileRegistry _profiles;

    public AttackVfxSystem(GraphicsDevice device, VfxProfileRegistry profiles)
    {
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        for (int i = 0; i < _trails.Length; i++)
            _trails[i] = new ProjectileTrail();

        _slashArcTex = BuildSlashArcTexture(device, 256);
        _clawMarksTex = BuildClawMarksTexture(device, 256);
        _thrustBeamTex = BuildThrustBeamTexture(device, 256, 128);
        _stormVortexTex = BuildStormVortexTexture(device, 256);
        _stormOrbTex = BuildStormOrbTexture(device, 128);
        _thornDartTex = BuildThornDartTexture(device, 128, 64);
        _trailRibbonTex = BuildTrailRibbonTexture(device, 128, 32);
        _impactCrackTex = BuildImpactCrackTexture(device, 256);
    }

    /// <summary>Spawns the brief charge glow of a ranged staff windup.</summary>
    public void SpawnWindupCharge(Vector3 origin, Vector3 direction, in VfxProfile profile, float windupSeconds)
    {
        if (profile.Kind != VfxProfileKind.Ranged || profile.Ranged != RangedVfxStyle.StormBolt || windupSeconds <= 0.02f)
            return;

        Vector3 dir = SafeHorizontal(direction);
        Spawn(new ActiveEffect
        {
            Kind = EffectKind.WindupCharge,
            Origin = origin,
            Direction = dir,
            Life = MathF.Max(0.10f, windupSeconds),
            LengthStart = 0.95f,
            LengthEnd = 0.24f,
            WidthStart = 0.95f,
            WidthEnd = 0.24f,
            ForwardOffset = 0.68f,
            HeightOffset = 1.06f,
            SpinRate = 11.5f,
            OuterColor = new Color(64, 174, 244),
            CoreColor = new Color(196, 252, 255),
            OuterAlpha = 0.55f,
            CoreAlpha = 0.92f,
        });
    }

    /// <summary>
    /// Spawns the weapon's melee geometry at the impact frame (I-18), scaled so its tip reaches
    /// <paramref name="reachMeters"/>, the same reach the hit test uses (R8-05).
    /// </summary>
    public void SpawnMeleeAttack(Vector3 origin, Vector3 direction, in VfxProfile profile, int variationSeed, bool hitAny, float reachMeters)
    {
        Vector3 dir = SafeHorizontal(direction);
        int variant = Math.Abs(variationSeed) % 4;
        float hitBoost = hitAny ? 1.16f : 1.0f;
        float sizeJitter = 0.92f + Hash01(variationSeed, 11) * 0.20f;
        float tiltJitter = (Hash01(variationSeed, 23) - 0.5f) * 0.22f;
        float colorShift = Hash01(variationSeed, 37) * 0.42f;
        _spawnScale = VfxProfileRegistry.MeleeScale(profile, reachMeters);
        var preset = AttackVfxPresets.ForMelee(profile.Melee);
        Color dynamicOuter = Color.Lerp(preset.Outer, preset.Glow, colorShift);
        Color dynamicCore = Color.Lerp(preset.Core, Color.White, 0.15f + Hash01(variationSeed, 41) * 0.25f);

        switch (profile.Melee)
        {
            case MeleeVfxStyle.Claws:
                SpawnBoneClawVariations(origin, dir, variant, hitBoost * sizeJitter, preset, variationSeed);
                break;

            case MeleeVfxStyle.Blade:
            {
                float sign = (variant & 1) == 0 ? 1f : -1f;
                float wideMult = variant == 3 ? 1.18f : 1.0f;
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.SlashArc,
                    Origin = origin,
                    Direction = dir,
                    Life = 0.24f,
                    LengthStart = 1.65f * hitBoost * sizeJitter * wideMult,
                    LengthEnd = 2.55f * hitBoost * sizeJitter * wideMult,
                    WidthStart = 1.22f * hitBoost * sizeJitter,
                    WidthEnd = 1.85f * hitBoost * sizeJitter,
                    ForwardOffset = 0.94f,
                    HeightOffset = 1.00f,
                    TiltRadians = sign * 0.28f + tiltJitter,
                    PitchRadians = 0.24f,
                    SweepSign = sign,
                    OuterColor = dynamicOuter,
                    CoreColor = dynamicCore,
                    OuterAlpha = 0.92f,
                    CoreAlpha = 1.0f,
                });
                // Spectral secondary flourish: double cross-slash on variant 2, glowing crescent echo otherwise.
                if (variant == 2)
                {
                    Spawn(new ActiveEffect
                    {
                        Kind = EffectKind.SlashArc,
                        Origin = origin,
                        Direction = dir,
                        Delay = 0.045f,
                        Life = 0.22f,
                        LengthStart = 1.45f * hitBoost * sizeJitter,
                        LengthEnd = 2.35f * hitBoost * sizeJitter,
                        WidthStart = 1.05f * hitBoost * sizeJitter,
                        WidthEnd = 1.65f * hitBoost * sizeJitter,
                        ForwardOffset = 1.04f,
                        HeightOffset = 1.04f,
                        TiltRadians = -sign * 0.34f - tiltJitter * 0.6f,
                        PitchRadians = 0.28f,
                        SweepSign = -sign,
                        OuterColor = preset.SecondaryOuter,
                        CoreColor = preset.SecondaryCore,
                        OuterAlpha = 0.88f,
                        CoreAlpha = 0.98f,
                    });
                }
                else
                {
                    Spawn(new ActiveEffect
                    {
                        Kind = EffectKind.StormVortex,
                        Origin = origin,
                        Direction = dir,
                        Delay = 0.025f,
                        Life = 0.22f,
                        LengthStart = 0.35f,
                        LengthEnd = 1.35f * hitBoost * sizeJitter,
                        WidthStart = 0.35f,
                        WidthEnd = 1.35f * hitBoost * sizeJitter,
                        ForwardOffset = 1.32f,
                        HeightOffset = 0.98f,
                        SpinRate = sign * (6.5f + Hash01(variationSeed, 53) * 3.5f),
                        OuterColor = preset.SecondaryOuter,
                        CoreColor = preset.Glow,
                        OuterAlpha = 0.56f,
                        CoreAlpha = 0.88f,
                    });
                }
                break;
            }

            case MeleeVfxStyle.Spear:
            {
                float spinSign = (variant & 1) == 0 ? 1f : -1f;
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.ThrustBeam,
                    Origin = origin,
                    Direction = dir,
                    Life = 0.26f,
                    LengthStart = 1.95f * sizeJitter,
                    LengthEnd = 3.55f * hitBoost * sizeJitter,
                    WidthStart = 0.82f * sizeJitter,
                    WidthEnd = 0.44f,
                    ForwardOffset = 1.68f,
                    HeightOffset = 0.96f,
                    TiltRadians = tiltJitter * 0.5f,
                    OuterColor = dynamicOuter,
                    CoreColor = dynamicCore,
                    OuterAlpha = 0.86f,
                    CoreAlpha = 1.0f,
                });
                // Crisp pressure ring at the spear tip with randomized spin & colour accent.
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.StormVortex,
                    Origin = origin,
                    Direction = dir,
                    Delay = 0.025f,
                    Life = 0.24f,
                    LengthStart = 0.34f,
                    LengthEnd = 1.35f * hitBoost * sizeJitter,
                    WidthStart = 0.34f,
                    WidthEnd = 1.35f * hitBoost * sizeJitter,
                    ForwardOffset = 2.48f,
                    HeightOffset = 0.96f,
                    SpinRate = spinSign * (7.2f + Hash01(variationSeed, 59) * 3.2f),
                    OuterColor = preset.SecondaryOuter,
                    CoreColor = preset.SecondaryCore,
                    OuterAlpha = 0.62f,
                    CoreAlpha = 0.94f,
                });
                if (variant >= 2)
                {
                    // Dynamic bonus: trailing emerald-gold shock echo along the shaft or sweeping crescent tip.
                    Spawn(new ActiveEffect
                    {
                        Kind = variant == 3 ? EffectKind.SlashArc : EffectKind.ThrustBeam,
                        Origin = origin,
                        Direction = dir,
                        Delay = 0.045f,
                        Life = 0.20f,
                        LengthStart = 1.35f * sizeJitter,
                        LengthEnd = 2.45f * hitBoost * sizeJitter,
                        WidthStart = 0.65f,
                        WidthEnd = 0.95f,
                        ForwardOffset = 1.85f,
                        HeightOffset = 0.98f,
                        TiltRadians = spinSign * 0.22f,
                        PitchRadians = 0.22f,
                        SweepSign = spinSign,
                        OuterColor = preset.Glow,
                        CoreColor = preset.Core,
                        OuterAlpha = 0.72f,
                        CoreAlpha = 0.92f,
                    });
                }
                break;
            }

            case MeleeVfxStyle.Maul:
            {
                float sign = (variant & 1) == 0 ? 1f : -1f;
                float overheadBoost = variant == 2 ? 1.15f : 1.0f;
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.SlashArc,
                    Origin = origin,
                    Direction = dir,
                    Life = 0.30f,
                    LengthStart = 2.25f * hitBoost * sizeJitter * overheadBoost,
                    LengthEnd = 3.20f * hitBoost * sizeJitter * overheadBoost,
                    WidthStart = 1.85f * hitBoost * sizeJitter,
                    WidthEnd = 2.50f * hitBoost * sizeJitter,
                    ForwardOffset = 1.06f,
                    HeightOffset = 0.88f,
                    TiltRadians = (variant == 2 ? 0.04f : sign * 0.18f) + tiltJitter,
                    PitchRadians = 0.30f,
                    SweepSign = sign,
                    OuterColor = dynamicOuter,
                    CoreColor = dynamicCore,
                    OuterAlpha = 0.92f,
                    CoreAlpha = 1.0f,
                });
                Vector3 burstOrigin = origin + dir * (1.68f * _spawnScale);
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.GroundBurst,
                    Origin = burstOrigin,
                    Direction = dir,
                    Delay = 0.035f,
                    Life = 0.52f,
                    LengthStart = 0.78f,
                    LengthEnd = 2.55f * hitBoost * sizeJitter,
                    WidthStart = 0.78f,
                    WidthEnd = 2.55f * hitBoost * sizeJitter,
                    HeightOffset = 0.06f,
                    SpinRate = sign * 2.4f,
                    OuterColor = preset.SecondaryOuter,
                    CoreColor = preset.SecondaryCore,
                    OuterAlpha = 0.86f,
                    CoreAlpha = 0.88f,
                });
                // Molten shock collar rising from the smash point.
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.StormVortex,
                    Origin = burstOrigin + Vector3.Up * 0.25f,
                    Direction = dir,
                    Delay = 0.05f,
                    Life = 0.30f,
                    LengthStart = 0.45f,
                    LengthEnd = 1.85f * hitBoost * sizeJitter,
                    WidthStart = 0.45f,
                    WidthEnd = 1.85f * hitBoost * sizeJitter,
                    HeightOffset = 0.22f,
                    SpinRate = -sign * 7.4f,
                    OuterColor = preset.Glow,
                    CoreColor = preset.Core,
                    OuterAlpha = 0.64f,
                    CoreAlpha = 0.92f,
                });
                break;
            }

            case MeleeVfxStyle.Club:
            {
                float sign = (variant & 1) == 0 ? 1f : -1f;
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.SlashArc,
                    Origin = origin,
                    Direction = dir,
                    Life = 0.27f,
                    LengthStart = 1.98f * hitBoost * sizeJitter,
                    LengthEnd = 2.82f * hitBoost * sizeJitter,
                    WidthStart = 1.58f * hitBoost * sizeJitter,
                    WidthEnd = 2.18f * hitBoost * sizeJitter,
                    ForwardOffset = 1.00f,
                    HeightOffset = 0.90f,
                    TiltRadians = sign * 0.20f + tiltJitter,
                    PitchRadians = 0.28f,
                    SweepSign = sign,
                    OuterColor = dynamicOuter,
                    CoreColor = dynamicCore,
                    OuterAlpha = 0.88f,
                    CoreAlpha = 0.94f,
                });
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.GroundBurst,
                    Origin = origin + dir * (1.50f * _spawnScale),
                    Direction = dir,
                    Delay = 0.035f,
                    Life = 0.42f,
                    LengthStart = 0.58f,
                    LengthEnd = 1.92f * hitBoost * sizeJitter,
                    WidthStart = 0.58f,
                    WidthEnd = 1.92f * hitBoost * sizeJitter,
                    HeightOffset = 0.06f,
                    SpinRate = sign * 1.9f,
                    OuterColor = preset.SecondaryOuter,
                    CoreColor = preset.SecondaryCore,
                    OuterAlpha = 0.74f,
                    CoreAlpha = 0.72f,
                });
                if (variant == 2 || hitAny)
                {
                    Spawn(new ActiveEffect
                    {
                        Kind = EffectKind.StormVortex,
                        Origin = origin + dir * (1.42f * _spawnScale),
                        Direction = dir,
                        Delay = 0.045f,
                        Life = 0.24f,
                        LengthStart = 0.35f,
                        LengthEnd = 1.45f * hitBoost * sizeJitter,
                        WidthStart = 0.35f,
                        WidthEnd = 1.45f * hitBoost * sizeJitter,
                        HeightOffset = 0.52f,
                        SpinRate = -sign * 6.2f,
                        OuterColor = preset.Glow,
                        CoreColor = preset.Core,
                        OuterAlpha = 0.54f,
                        CoreAlpha = 0.84f,
                    });
                }
                break;
            }

            default:
            {
                // Unarmed strike: snappy luminous emerald-ivory kinetic burst with alternating left/right variation.
                float sign = (variant & 1) == 0 ? 1f : -1f;
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.ThrustBeam,
                    Origin = origin,
                    Direction = dir,
                    Life = 0.18f,
                    LengthStart = 0.88f * sizeJitter,
                    LengthEnd = 1.62f * hitBoost * sizeJitter,
                    WidthStart = 0.64f * sizeJitter,
                    WidthEnd = 0.38f,
                    ForwardOffset = 0.98f,
                    HeightOffset = 0.98f,
                    TiltRadians = sign * 0.18f + tiltJitter,
                    OuterColor = dynamicOuter,
                    CoreColor = dynamicCore,
                    OuterAlpha = 0.74f,
                    CoreAlpha = 0.92f,
                });
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.StormVortex,
                    Origin = origin,
                    Direction = dir,
                    Delay = 0.02f,
                    Life = 0.18f,
                    LengthStart = 0.25f,
                    LengthEnd = 0.98f * hitBoost * sizeJitter,
                    WidthStart = 0.25f,
                    WidthEnd = 0.98f * hitBoost * sizeJitter,
                    ForwardOffset = 1.24f,
                    HeightOffset = 0.98f,
                    SpinRate = sign * 7.8f,
                    OuterColor = preset.SecondaryOuter,
                    CoreColor = preset.SecondaryCore,
                    OuterAlpha = 0.52f,
                    CoreAlpha = 0.82f,
                });
                break;
            }
        }
        _spawnScale = 1f;
    }

    private void SpawnBoneClawVariations(Vector3 origin, Vector3 dir, int variant, float hitBoost, AttackVfxPreset preset, int variationSeed)
    {
        float tintShift = Hash01(variationSeed, 67) * 0.45f;
        float tiltNudge = (Hash01(variationSeed, 71) - 0.5f) * 0.16f;
        Color outerCrimson = Color.Lerp(preset.Outer, preset.Glow, tintShift);
        Color coreAmber = Color.Lerp(preset.Core, Color.White, 0.12f + Hash01(variationSeed, 79) * 0.22f);

        void EmitThreeClawStroke(float tiltRad, float sweepSign, float delay, float widthScale, float lengthScale, float fwdOffset, Color outer)
        {
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.ClawMarks,
                Origin = origin,
                Direction = dir,
                Delay = delay,
                Life = 0.27f,
                LengthStart = 1.42f * lengthScale * hitBoost,
                LengthEnd = 2.28f * lengthScale * hitBoost,
                WidthStart = 1.12f * widthScale * hitBoost,
                WidthEnd = 1.48f * widthScale * hitBoost,
                ForwardOffset = fwdOffset,
                HeightOffset = 1.02f,
                TiltRadians = tiltRad + tiltNudge,
                PitchRadians = 0.34f,
                SweepSign = sweepSign,
                OuterColor = outer,
                CoreColor = coreAmber,
                OuterAlpha = 0.95f,
                CoreAlpha = 1.0f,
            });
        }

        switch (variant)
        {
            case 0:
                // Diagonal slash /// (top-left to bottom-right)
                EmitThreeClawStroke(tiltRad: 0.64f, sweepSign: 1f, delay: 0f, widthScale: 1.06f, lengthScale: 1.06f, fwdOffset: 1.25f, outerCrimson);
                break;

            case 1:
                // Reverse diagonal slash \\\ (top-right to bottom-left)
                EmitThreeClawStroke(tiltRad: -0.64f, sweepSign: -1f, delay: 0f, widthScale: 1.06f, lengthScale: 1.06f, fwdOffset: 1.25f, outerCrimson);
                break;

            case 2:
                // Classic feral X-cross: 3 parallel marks + counter-diagonal 3 parallel marks + bright flash ring!
                EmitThreeClawStroke(tiltRad: 0.68f, sweepSign: 1f, delay: 0f, widthScale: 1.04f, lengthScale: 1.08f, fwdOffset: 1.28f, outerCrimson);
                EmitThreeClawStroke(tiltRad: -0.68f, sweepSign: -1f, delay: 0.050f, widthScale: 1.04f, lengthScale: 1.08f, fwdOffset: 1.34f, preset.SecondaryOuter);
                Spawn(new ActiveEffect
                {
                    Kind = EffectKind.StormVortex,
                    Origin = origin,
                    Direction = dir,
                    Delay = 0.045f,
                    Life = 0.22f,
                    LengthStart = 0.32f,
                    LengthEnd = 1.38f * hitBoost,
                    WidthStart = 0.32f,
                    WidthEnd = 1.38f * hitBoost,
                    ForwardOffset = 1.32f,
                    HeightOffset = 1.00f,
                    SpinRate = 9.2f,
                    OuterColor = preset.Glow,
                    CoreColor = preset.Core,
                    OuterAlpha = 0.56f,
                    CoreAlpha = 0.88f,
                });
                break;

            default:
                // Inverted wide X-rake: quick right-to-left rip crossed by a wider low-angle left-to-right tear.
                EmitThreeClawStroke(tiltRad: -0.56f, sweepSign: -1f, delay: 0f, widthScale: 0.98f, lengthScale: 1.04f, fwdOffset: 1.22f, outerCrimson);
                EmitThreeClawStroke(tiltRad: 0.44f, sweepSign: 1f, delay: 0.055f, widthScale: 1.14f, lengthScale: 1.14f, fwdOffset: 1.36f, preset.Glow);
                break;
        }
    }

    private static float Hash01(int seed, int salt)
    {
        uint h = (uint)(seed * 747796405 + salt * 2891336453u);
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xFFFFu) / 65535f;
    }

    /// <summary>Spawns the muzzle or staff-tip launch VFX and allocates a live ribbon trail.</summary>
    public void SpawnProjectileLaunch(int projectileId, Vector3 origin, Vector3 direction, in VfxProfile profile)
    {
        Vector3 dir = SafeHorizontal(direction);
        RegisterTrail(projectileId, profile.Ranged, origin);
        var preset = AttackVfxPresets.ForRanged(profile.Ranged);
        float spinSign = (projectileId & 1) == 0 ? 1f : -1f;
        float sizeJitter = 0.92f + Hash01(projectileId, 83) * 0.22f;
        Color dynamicOuter = Color.Lerp(preset.Outer, preset.Glow, Hash01(projectileId, 89) * 0.45f);

        if (profile.Ranged == RangedVfxStyle.StormBolt)
        {
            // Special Storm Staff departure burst: spinning wind vortex ring + electric flash at the staff tip.
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.StormVortex,
                Origin = origin,
                Direction = dir,
                Life = 0.32f,
                LengthStart = 0.44f * sizeJitter,
                LengthEnd = 1.82f * sizeJitter,
                WidthStart = 0.44f * sizeJitter,
                WidthEnd = 1.82f * sizeJitter,
                ForwardOffset = 0.12f,
                HeightOffset = 0f,
                SpinRate = spinSign * (10.5f + Hash01(projectileId, 97) * 3.5f),
                OuterColor = dynamicOuter,
                CoreColor = preset.Core,
                OuterAlpha = 0.78f,
                CoreAlpha = 1.0f,
            });
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.ThrustBeam,
                Origin = origin,
                Direction = dir,
                Life = 0.20f,
                LengthStart = 0.72f * sizeJitter,
                LengthEnd = 1.85f * sizeJitter,
                WidthStart = 0.78f * sizeJitter,
                WidthEnd = 0.30f,
                ForwardOffset = 0.56f,
                HeightOffset = 0f,
                OuterColor = preset.SecondaryOuter,
                CoreColor = Color.White,
                OuterAlpha = 0.74f,
                CoreAlpha = 0.98f,
            });
        }
        else
        {
            // Blowgun launch: vibrant neon-emerald & orchid-magenta floral snap burst + forward dart jet.
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.ThrustBeam,
                Origin = origin,
                Direction = dir,
                Life = 0.18f,
                LengthStart = 0.55f * sizeJitter,
                LengthEnd = 1.45f * sizeJitter,
                WidthStart = 0.52f * sizeJitter,
                WidthEnd = 0.24f,
                ForwardOffset = 0.42f,
                HeightOffset = 0f,
                OuterColor = dynamicOuter,
                CoreColor = preset.Core,
                OuterAlpha = 0.78f,
                CoreAlpha = 0.94f,
            });
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.StormVortex,
                Origin = origin,
                Direction = dir,
                Life = 0.22f,
                LengthStart = 0.24f,
                LengthEnd = 1.15f * sizeJitter,
                WidthStart = 0.24f,
                WidthEnd = 1.15f * sizeJitter,
                ForwardOffset = 0.22f,
                HeightOffset = 0f,
                SpinRate = spinSign * 8.4f,
                OuterColor = preset.Glow,
                CoreColor = preset.Core,
                OuterAlpha = 0.62f,
                CoreAlpha = 0.88f,
            });
        }
    }

    /// <summary>Spawns the projectile's arrival VFX and detaches its ribbon trail so it fades out smoothly.</summary>
    public void SpawnProjectileImpact(int projectileId, Vector3 position, Vector3 direction, in VfxProfile profile, bool hitTarget)
    {
        DetachTrail(projectileId, position);
        Vector3 dir = SafeHorizontal(direction);
        float scale = (hitTarget ? 1.22f : 0.95f) * (0.94f + Hash01(projectileId, 101) * 0.16f);
        float spinSign = (projectileId & 1) == 0 ? -1f : 1f;
        var preset = AttackVfxPresets.ForRanged(profile.Ranged);

        if (profile.Ranged == RangedVfxStyle.StormBolt)
        {
            // Special Storm Staff arrival burst: expanding ground shockwave + spinning vertical electric storm vortex.
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.GroundBurst,
                Origin = new Vector3(position.X, position.Y - 0.95f, position.Z),
                Direction = dir,
                Life = 0.46f,
                LengthStart = 0.52f,
                LengthEnd = 2.75f * scale,
                WidthStart = 0.52f,
                WidthEnd = 2.75f * scale,
                HeightOffset = 0.08f,
                SpinRate = spinSign * 3.8f,
                OuterColor = preset.Outer,
                CoreColor = preset.Core,
                OuterAlpha = 0.78f,
                CoreAlpha = 0.96f,
            });
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.StormVortex,
                Origin = position,
                Direction = dir,
                Life = 0.38f,
                LengthStart = 0.58f,
                LengthEnd = 2.38f * scale,
                WidthStart = 0.58f,
                WidthEnd = 2.38f * scale,
                SpinRate = -spinSign * 11.5f,
                OuterColor = preset.SecondaryOuter,
                CoreColor = preset.SecondaryCore,
                OuterAlpha = 0.82f,
                CoreAlpha = 1.0f,
            });
        }
        else
        {
            // Blowgun dart impact: vivid neon-emerald + orchid-pink spore shock ring & splash burst.
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.StormVortex,
                Origin = position,
                Direction = dir,
                Life = 0.30f,
                LengthStart = 0.32f,
                LengthEnd = 1.62f * scale,
                WidthStart = 0.32f,
                WidthEnd = 1.62f * scale,
                SpinRate = spinSign * 7.6f,
                OuterColor = preset.Glow,
                CoreColor = preset.Core,
                OuterAlpha = 0.78f,
                CoreAlpha = 0.95f,
            });
            Spawn(new ActiveEffect
            {
                Kind = EffectKind.GroundBurst,
                Origin = new Vector3(position.X, position.Y - 0.90f, position.Z),
                Direction = dir,
                Life = 0.32f,
                LengthStart = 0.35f,
                LengthEnd = 1.55f * scale,
                WidthStart = 0.35f,
                WidthEnd = 1.55f * scale,
                HeightOffset = 0.06f,
                SpinRate = -spinSign * 2.5f,
                OuterColor = preset.SecondaryOuter,
                CoreColor = preset.SecondaryCore,
                OuterAlpha = 0.68f,
                CoreAlpha = 0.82f,
            });
        }
    }

    /// <summary>
    /// Ages the effects and samples live projectile trails. The staff windup follows <paramref name="simulatedDt"/>, so a
    /// hit-stop holds it with the windup it shows; the rest follows <paramref name="dt"/> (clamped real time). Trails are
    /// sampled where the projectiles are drawn this frame, between their last two steps (<paramref name="interpolationAlpha"/>,
    /// §6.1), so the ribbon head stays on the bolt.
    /// </summary>
    public void Update(float dt, float simulatedDt, float interpolationAlpha, IReadOnlyList<PlayerProjectile>? liveProjectiles = null)
    {
        for (int i = 0; i < _effects.Length; i++)
        {
            ref var e = ref _effects[i];
            if (!e.Alive)
                continue;

            if (e.Kind == EffectKind.WindupCharge)
            {
                e.Age += simulatedDt;
                if (e.Age >= e.Life)
                    e.Alive = false;
                continue;
            }

            if (e.Delay > 0f)
            {
                e.Delay -= dt;
                continue;
            }

            e.Age += dt;
            if (e.Age >= e.Life)
                e.Alive = false;
        }

        if (liveProjectiles is not null)
        {
            for (int p = 0; p < liveProjectiles.Count; p++)
            {
                var proj = liveProjectiles[p];
                var trail = FindTrail(proj.Id);
                if (trail is null)
                    continue;

                Vector3 drawnAt = proj.GetInterpolatedPosition(interpolationAlpha);
                trail.SampleTimer += dt;
                if (trail.Count == 0)
                {
                    trail.Points[0] = drawnAt;
                    trail.Count = 1;
                }
                else
                {
                    // Always keep head locked to the drawn position and shift history every ~18ms for smooth ribbons.
                    if (trail.SampleTimer >= 0.018f)
                    {
                        trail.SampleTimer = 0f;
                        int maxShift = Math.Min(trail.Count, TrailMaxPoints - 1);
                        for (int k = maxShift; k >= 1; k--)
                            trail.Points[k] = trail.Points[k - 1];
                        if (trail.Count < TrailMaxPoints)
                            trail.Count++;
                    }
                    trail.Points[0] = drawnAt;
                }
            }
        }

        for (int i = 0; i < _trails.Length; i++)
        {
            var t = _trails[i];
            if (!t.Active || !t.Detached)
                continue;

            t.FadeAge += dt;
            if (t.FadeAge >= t.FadeDuration)
                t.Active = false;
        }
    }

    public void QueueGroundDecals(IBillboardSink batch, TopDownCamera cam)
    {
        for (int i = 0; i < _effects.Length; i++)
        {
            ref readonly var e = ref _effects[i];
            if (!e.Alive || e.Delay > 0f || e.Kind != EffectKind.GroundBurst)
                continue;

            float t = Math.Clamp(e.Age / e.Life, 0f, 1f);
            float easeOut = 1f - (1f - t) * (1f - t);
            float fade = MathF.Sin(MathF.Min(1f, t * 4f) * MathF.PI * 0.5f) * (1f - t) * (1f - t);
            float rad = MathHelper.Lerp(e.LengthStart, e.LengthEnd, easeOut) * 0.5f;
            float rot = e.SpinRate * e.Age;
            Vector3 center = e.Origin + Vector3.Up * e.HeightOffset;

            batch.AddGroundDecal(_impactCrackTex, center, rad, rad, e.OuterColor * (e.OuterAlpha * fade), cam, rot, additive: false);
            batch.AddGroundDecal(_stormVortexTex, center + Vector3.Up * 0.01f, rad * 0.92f, rad * 0.92f, e.CoreColor * (e.CoreAlpha * fade), cam, -rot * 1.4f, additive: true);
        }
    }

    /// <summary>Alpha layer; live projectiles are drawn at their interpolated position (<paramref name="interpolationAlpha"/>, §6.1).</summary>
    public void QueueAlpha(IBillboardSink batch, TopDownCamera cam, float interpolationAlpha,
        IReadOnlyList<PlayerProjectile>? liveProjectiles = null)
    {
        QueueEffectsPass(batch, cam, additive: false);
        QueueTrailsPass(batch, cam, additive: false);
        QueueProjectilesPass(batch, cam, liveProjectiles, interpolationAlpha, additive: false);
    }

    /// <summary>Additive layer; live projectiles are drawn at their interpolated position (<paramref name="interpolationAlpha"/>, §6.1).</summary>
    public void QueueAdditive(IBillboardSink batch, TopDownCamera cam, float interpolationAlpha,
        IReadOnlyList<PlayerProjectile>? liveProjectiles = null)
    {
        QueueEffectsPass(batch, cam, additive: true);
        QueueTrailsPass(batch, cam, additive: true);
        QueueProjectilesPass(batch, cam, liveProjectiles, interpolationAlpha, additive: true);
    }

    private void QueueEffectsPass(IBillboardSink batch, TopDownCamera cam, bool additive)
    {
        for (int i = 0; i < _effects.Length; i++)
        {
            ref readonly var e = ref _effects[i];
            if (!e.Alive || e.Delay > 0f || e.Kind == EffectKind.GroundBurst)
                continue;

            float t = Math.Clamp(e.Age / e.Life, 0f, 1f);
            float easeOut = 1f - (1f - t) * (1f - t);
            float popIn = Math.Clamp(t * 7f, 0f, 1f);
            float fadeOut = MathF.Pow(1f - t, additive ? 1.55f : 1.25f);
            float alpha = popIn * fadeOut * (additive ? e.CoreAlpha : e.OuterAlpha);
            if (alpha <= 0.01f)
                continue;

            Color col = (additive ? e.CoreColor : e.OuterColor) * alpha;
            float length = MathHelper.Lerp(e.LengthStart, e.LengthEnd, easeOut);
            float width = MathHelper.Lerp(e.WidthStart, e.WidthEnd, easeOut);

            Vector3 fwd = e.Direction;
            Vector3 side = new(-fwd.Z, 0f, fwd.X); // horizontal right perpendicular to fwd
            Vector3 center = e.Origin + fwd * e.ForwardOffset + Vector3.Up * e.HeightOffset;

            switch (e.Kind)
            {
                case EffectKind.SlashArc:
                {
                    // Horizontal-tilted plane in front of the player, rolled slightly for dynamic 3D cut feel.
                    float cosRoll = MathF.Cos(e.TiltRadians);
                    float sinRoll = MathF.Sin(e.TiltRadians);
                    Vector3 axisRight = side * cosRoll + Vector3.Up * sinRoll;
                    Vector3 axisFwd = Vector3.Normalize(fwd * MathF.Cos(e.PitchRadians) + Vector3.Up * MathF.Sin(e.PitchRadians));
                    float layerScale = additive ? 0.94f : 1.06f;
                    Vector3 lift = additive ? Vector3.Up * 0.03f : Vector3.Zero;

                    batch.AddOrientedQuad(
                        _slashArcTex,
                        center + lift,
                        axisRight * (length * 0.5f * layerScale),
                        axisFwd * (width * 0.5f * layerScale),
                        col,
                        cam,
                        additive: additive,
                        flipX: e.SweepSign < 0f);
                    break;
                }

                case EffectKind.ClawMarks:
                {
                    // True 3D angled claw slash plane facing upward-toward-camera and rolled into diagonal / or \ for X strikes!
                    float cosRoll = MathF.Cos(e.TiltRadians);
                    float sinRoll = MathF.Sin(e.TiltRadians);
                    Vector3 slashUp = Vector3.Normalize(Vector3.Up * MathF.Cos(e.PitchRadians) + fwd * MathF.Sin(e.PitchRadians));
                    Vector3 axisRight = side * cosRoll + slashUp * sinRoll;
                    Vector3 axisUp = -side * sinRoll + slashUp * cosRoll;

                    // Rapid extension from strike start toward tip so the 3 claw marks look like they rip through air.
                    float stretch = 0.58f + 0.42f * easeOut;
                    float layerScale = additive ? 0.92f : 1.08f;
                    Vector3 lift = additive ? Vector3.Up * 0.025f : Vector3.Zero;

                    batch.AddOrientedQuad(
                        _clawMarksTex,
                        center + lift,
                        axisRight * (length * 0.5f * stretch * layerScale),
                        axisUp * (width * 0.5f * layerScale),
                        col,
                        cam,
                        additive: additive,
                        flipX: e.SweepSign < 0f);
                    break;
                }

                case EffectKind.ThrustBeam:
                {
                    // Elongated forward lunge beam aligned along attack forward + tilted toward camera.
                    float layerScale = additive ? 0.86f : 1.12f;
                    Vector3 upAxis = Vector3.Normalize(side * 0.55f + cam.Up * 0.84f);
                    batch.AddOrientedQuad(
                        _thrustBeamTex,
                        center + fwd * (0.20f * easeOut),
                        fwd * (length * 0.5f * layerScale),
                        upAxis * (width * 0.5f * layerScale),
                        col,
                        cam,
                        additive: additive);
                    // Cross-plane for volumetric spear-thrust look from top-down camera.
                    batch.AddOrientedQuad(
                        _thrustBeamTex,
                        center + fwd * (0.20f * easeOut),
                        fwd * (length * 0.5f * layerScale),
                        side * (width * 0.48f * layerScale),
                        col * 0.85f,
                        cam,
                        additive: additive);
                    break;
                }

                case EffectKind.StormVortex:
                case EffectKind.WindupCharge:
                {
                    float rot = e.SpinRate * e.Age;
                    float layerScale = additive ? 0.92f : 1.10f;
                    batch.AddBillboard(
                        _stormVortexTex,
                        src: null,
                        center,
                        length * layerScale,
                        width * layerScale,
                        col,
                        cam,
                        rotation: rot,
                        additive: additive);
                    break;
                }
            }
        }
    }

    private void QueueTrailsPass(IBillboardSink batch, TopDownCamera cam, bool additive)
    {
        for (int i = 0; i < _trails.Length; i++)
        {
            var trail = _trails[i];
            if (!trail.Active || trail.Count < 2)
                continue;

            bool isStorm = trail.Style == RangedVfxStyle.StormBolt;
            float detachFade = trail.Detached
                ? Math.Clamp(1f - trail.FadeAge / MathF.Max(0.05f, trail.FadeDuration), 0f, 1f)
                : 1f;

            float baseWidth = isStorm
                ? (additive ? 0.34f : 0.52f)
                : (additive ? 0.14f : 0.22f);
            Color baseColor = additive
                ? AttackVfxPresets.ForRanged(trail.Style).Glow
                : isStorm ? new Color(54, 128, 224) : new Color(56, 114, 42);
            float baseAlpha = (isStorm ? (additive ? 0.88f : 0.52f) : (additive ? 0.82f : 0.62f)) * detachFade;

            for (int seg = 0; seg < trail.Count - 1; seg++)
            {
                Vector3 a = trail.Points[seg];
                Vector3 b = trail.Points[seg + 1];
                Vector3 diff = a - b;
                if (diff.LengthSquared() < 1e-6f)
                    continue;

                Vector3 viewDir = Vector3.Normalize(cam.Position - (a + b) * 0.5f);
                Vector3 perp = Vector3.Cross(diff, viewDir);
                if (perp.LengthSquared() < 1e-6f)
                    perp = cam.Up;
                else
                    perp.Normalize();

                float u0 = seg / (float)(trail.Count - 1);
                float u1 = (seg + 1) / (float)(trail.Count - 1);
                float w0 = baseWidth * (1f - u0 * 0.88f);
                float w1 = baseWidth * (1f - u1 * 0.88f);
                float segAlpha = baseAlpha * (1f - u0 * 0.80f);

                batch.AddQuad3D(
                    _trailRibbonTex,
                    a + perp * w0,
                    b + perp * w1,
                    b - perp * w1,
                    a - perp * w0,
                    new Vector2(u0, 0f),
                    new Vector2(u1, 0f),
                    new Vector2(u1, 1f),
                    new Vector2(u0, 1f),
                    baseColor * segAlpha,
                    cam,
                    additive: additive);
            }
        }
    }

    private void QueueProjectilesPass(IBillboardSink batch, TopDownCamera cam, IReadOnlyList<PlayerProjectile>? liveProjectiles,
        float interpolationAlpha, bool additive)
    {
        if (liveProjectiles is null || liveProjectiles.Count == 0)
            return;

        for (int i = 0; i < liveProjectiles.Count; i++)
        {
            var proj = liveProjectiles[i];
            // Presentation only: the hit test keeps the raw step position.
            Vector3 at = proj.GetInterpolatedPosition(interpolationAlpha);
            bool isStorm = _profiles.Resolve(proj.VfxProfile, VfxProfileKind.Ranged).Ranged == RangedVfxStyle.StormBolt;

            if (isStorm)
            {
                float spin = proj.AgeSeconds * 13f;
                float pulse = 1f + 0.14f * MathF.Sin(proj.AgeSeconds * 28f);
                if (additive)
                {
                    batch.AddBillboard(_stormVortexTex, null, at, 0.86f * pulse, 0.86f * pulse,
                        new Color(128, 242, 255) * 0.86f, cam, rotation: spin, additive: true);
                    batch.AddBillboard(_stormOrbTex, null, at, 0.56f * pulse, 0.56f * pulse,
                        Color.White * 0.98f, cam, rotation: -spin * 0.7f, additive: true);
                }
                else
                {
                    batch.AddBillboard(_stormVortexTex, null, at, 0.92f, 0.92f,
                        new Color(44, 118, 214) * 0.58f, cam, rotation: -spin * 0.6f, additive: false);
                }
            }
            else
            {
                // Blowgun thorn dart oriented strictly along its flight direction in 3D.
                Vector3 fwd = proj.Direction;
                Vector3 side = new(-fwd.Z, 0f, fwd.X);
                Vector3 upTilt = Vector3.Normalize(cam.Up * 0.72f + side * 0.69f);
                if (additive)
                {
                    batch.AddOrientedQuad(_thornDartTex, at, fwd * 0.44f, upTilt * 0.19f,
                        new Color(188, 255, 112) * 0.85f, cam, additive: true);
                }
                else
                {
                    batch.AddOrientedQuad(_thornDartTex, at, fwd * 0.48f, upTilt * 0.22f,
                        new Color(92, 162, 62) * 0.96f, cam, additive: false);
                }
            }
        }
    }

    // Melee geometry scale for the swing being spawned (1 outside SpawnMeleeAttack).
    private float _spawnScale = 1f;

    private void Spawn(in ActiveEffect effect)
    {
        var copy = effect;
        if (_spawnScale != 1f)
        {
            copy.LengthStart *= _spawnScale;
            copy.LengthEnd *= _spawnScale;
            copy.WidthStart *= _spawnScale;
            copy.WidthEnd *= _spawnScale;
            copy.ForwardOffset *= _spawnScale;
        }
        copy.Alive = true;
        _effects[_effectCursor] = copy;
        _effectCursor = (_effectCursor + 1) % _effects.Length;
    }

    private void RegisterTrail(int projectileId, RangedVfxStyle style, Vector3 origin)
    {
        ProjectileTrail? slot = null;
        for (int i = 0; i < _trails.Length; i++)
        {
            if (!_trails[i].Active)
            {
                slot = _trails[i];
                break;
            }
        }
        slot ??= _trails[0];
        slot.ProjectileId = projectileId;
        slot.Style = style;
        slot.Points[0] = origin;
        slot.Count = 1;
        slot.SampleTimer = 0f;
        slot.FadeAge = 0f;
        slot.FadeDuration = style == RangedVfxStyle.StormBolt ? 0.24f : 0.14f;
        slot.Detached = false;
        slot.Active = true;
    }

    private void DetachTrail(int projectileId, Vector3 finalPosition)
    {
        var trail = FindTrail(projectileId);
        if (trail is null)
            return;

        trail.Points[0] = finalPosition;
        trail.Detached = true;
        trail.FadeAge = 0f;
    }

    private ProjectileTrail? FindTrail(int projectileId)
    {
        for (int i = 0; i < _trails.Length; i++)
        {
            if (_trails[i].Active && !_trails[i].Detached && _trails[i].ProjectileId == projectileId)
                return _trails[i];
        }
        return null;
    }

    private static Vector3 SafeHorizontal(Vector3 dir)
    {
        var flat = new Vector3(dir.X, 0f, dir.Z);
        return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitZ;
    }

    /// <summary>Removes every effect and trail (save loaded).</summary>
    public void Clear()
    {
        Array.Clear(_effects);
        foreach (var trail in _trails)
            trail.Active = false;
    }

    /// <summary>Removes every effect and trail farther than <paramref name="keepRadiusMeters"/> from <paramref name="center"/> (teleport).</summary>
    public void ClearAwayFrom(Vector3 center, float keepRadiusMeters)
    {
        float keepSq = keepRadiusMeters * keepRadiusMeters;
        for (int i = 0; i < _effects.Length; i++)
        {
            if (_effects[i].Alive && Vector3.DistanceSquared(_effects[i].Origin, center) > keepSq)
                _effects[i].Alive = false;
        }
        foreach (var trail in _trails)
        {
            if (trail.Active && trail.Count > 0 && Vector3.DistanceSquared(trail.Points[0], center) > keepSq)
                trail.Active = false;
        }
    }

    public void Dispose()
    {
        _slashArcTex.Dispose();
        _clawMarksTex.Dispose();
        _thrustBeamTex.Dispose();
        _stormVortexTex.Dispose();
        _stormOrbTex.Dispose();
        _thornDartTex.Dispose();
        _trailRibbonTex.Dispose();
        _impactCrackTex.Dispose();
    }
}
