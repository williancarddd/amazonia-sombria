using Microsoft.Xna.Framework;
using static AmazoniaSombria.Client.Presentation.Vfx.SkillVfxPresets;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Animated execution geometry played when a skill is cast or unleashed.</summary>
public enum SkillExecutionPattern : byte
{
    ShockwaveBurst,
    SpiralVortex,
    FissureCrack,
    RazorArc,
    LungeTrail,
    VeilShroud,
    SigilCast,
    MeteorDrop,
    ThornVolley,
    OrbitingShield,
}

/// <summary>Animated impact signature played on every target hit by a skill.</summary>
public enum SkillTargetImpactPattern : byte
{
    RadialBurst,
    CrossSlash,
    UpwardSpire,
    SplashRing,
    ThornCluster,
    SoulSiphon,
    ClawRift,
    MarkSigil,
}

/// <summary>
/// Rich per-skill visual identity keyed by <c>skills.effect_json.vfx_profile</c> (D16/D35/I-12: no skill IDs in C#).
/// Declares both the execution look (cast/area/line/dash) and the target-hit impact look, with explicit durations and
/// vibrant colours that keep pale orange reserved for the Dead Lights.
/// </summary>
public sealed record SkillVfxProfile(
    string Id,
    string ElementId,
    Color CoreColor,
    Color MidColor,
    Color GlowAccentColor,
    SkillExecutionPattern ExecutionPattern,
    ParticleSprite ExecutionSprite,
    ParticleSprite AccentSprite,
    float CastDurationSeconds,
    float PeakDurationSeconds,
    float LingerDurationSeconds,
    float SpinSpeed,
    float PulseSpeed,
    float ScaleMultiplier,
    int ExecutionParticleCount,
    SkillTargetImpactPattern TargetImpactPattern,
    ParticleSprite TargetImpactSprite,
    Color TargetImpactPrimary,
    Color TargetImpactAccent,
    float TargetImpactDurationSeconds,
    int TargetImpactParticleCount,
    bool UsePillarOnStrike = false)
{
    /// <summary>
    /// Tints and animates a ground zone style with this skill's unique colours and motion while preserving the zone's
    /// semantic <see cref="ZoneAmbient"/> and masks (so <c>wet</c>, <c>gust</c> and untagged mist stay unmistakable).
    /// </summary>
    public GroundZoneStyle ApplyToZoneStyle(in GroundZoneStyle baseStyle)
    {
        Color dark = Color.Lerp(baseStyle.SurfaceDark, MidColor, 0.22f);
        Color ringDark = Color.Lerp(baseStyle.RingDark, MidColor, 0.28f);
        float spinSign = SpinSpeed < 0f ? -1f : 1f;
        float spinMag = Math.Clamp(MathF.Abs(SpinSpeed) * 0.22f, 0.22f, 1.45f);

        return baseStyle with
        {
            SurfaceDark = dark,
            SurfaceMid = Color.Lerp(baseStyle.SurfaceMid, MidColor, 0.65f),
            SurfaceHot = Color.Lerp(baseStyle.SurfaceHot, CoreColor, 0.72f),
            PulseSpeed = Math.Clamp(PulseSpeed, 1.0f, 5.2f),
            GlowBoost = Math.Clamp(baseStyle.GlowBoost + 0.12f, 0.35f, 0.95f),
            RingDark = ringDark,
            RingMid = Color.Lerp(baseStyle.RingMid, GlowAccentColor, 0.68f),
            RingHot = Color.Lerp(baseStyle.RingHot, CoreColor, 0.75f),
            RingSpinSpeed = spinSign * spinMag,
            BubbleColor = Color.Lerp(baseStyle.BubbleColor, CoreColor, 0.55f),
            RainColor = Color.Lerp(baseStyle.RainColor, GlowAccentColor, 0.45f),
            SplashColor = Color.Lerp(baseStyle.SplashColor, CoreColor, 0.60f),
        };
    }

    /// <summary>Applies this skill's unique palette to a line strike (bolt, pillars, shock rings, scorch, sparks).</summary>
    public LineStrikeStyle ApplyToLineStyle(in LineStrikeStyle baseStyle)
    {
        Color dark = Color.Lerp(baseStyle.PillarDark, MidColor, 0.26f);
        return baseStyle with
        {
            CoreColor = CoreColor,
            InnerHaloColor = MidColor,
            OuterGlowColor = GlowAccentColor,
            ForkAccentColor = TargetImpactAccent,
            PillarDark = dark,
            PillarMid = MidColor,
            PillarHot = CoreColor,
            ShockRingMid = GlowAccentColor,
            ShockRingHot = CoreColor,
            ScorchDark = dark,
            ScorchMid = MidColor,
            ScorchHot = GlowAccentColor,
            SparkColor = TargetImpactPrimary,
            TelegraphMid = MidColor,
            TelegraphHot = CoreColor,
        };
    }

    /// <summary>
    /// True when <paramref name="c"/> falls inside the pale-orange hue/saturation band reserved exclusively for the
    /// Dead Lights (As Luzes Mortas).
    /// </summary>
    public static bool IsDeadLightsPaleOrange(Color c)
    {
        RgbToHsv(c, out float h, out float s, out float v);
        // Pale orange: warm orange hue (22..40 deg), low-to-medium washed saturation (0.20..0.58), bright value (>= 0.72).
        return h is >= 22f and <= 40f && s is >= 0.20f and <= 0.58f && v >= 0.72f;
    }

    /// <summary>Perceptual RGB distance in [0..441] used by validation tests to ensure distinct palettes.</summary>
    public static float ColorDistance(Color a, Color b)
    {
        float dr = a.R - b.R;
        float dg = a.G - b.G;
        float db = a.B - b.B;
        return MathF.Sqrt(dr * dr + dg * dg + db * db);
    }

    /// <summary>Relative luminance in [0..1].</summary>
    public static float Luminance(Color c) =>
        (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;

    private static void RgbToHsv(Color c, out float h, out float s, out float v)
    {
        float r = c.R / 255f;
        float g = c.G / 255f;
        float b = c.B / 255f;
        float max = MathF.Max(r, MathF.Max(g, b));
        float min = MathF.Min(r, MathF.Min(g, b));
        float delta = max - min;

        v = max;
        s = max <= 1e-5f ? 0f : delta / max;

        if (delta <= 1e-5f)
        {
            h = 0f;
        }
        else if (MathF.Abs(max - r) < 1e-5f)
        {
            h = 60f * (((g - b) / delta) % 6f);
        }
        else if (MathF.Abs(max - g) < 1e-5f)
        {
            h = 60f * ((b - r) / delta + 2f);
        }
        else
        {
            h = 60f * ((r - g) / delta + 4f);
        }

        if (h < 0f)
            h += 360f;
    }
}
