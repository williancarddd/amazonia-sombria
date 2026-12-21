using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>What a ground zone keeps emitting while it is alive.</summary>
public enum ZoneAmbient : byte
{
    /// <summary>Slanted rain and bursting bubbles: the conductive wet look, shown only for <c>zone_tag</c> "wet".</summary>
    RainAndBubbles,

    /// <summary>Rising elemental sparks.</summary>
    Sparks,

    /// <summary>Drifting vapour wisps and pale motes: the untagged seasons zones (Névoa Cega), which conduct nothing (R8-03).</summary>
    Mist,

    /// <summary>
    /// Wind streaks sweeping round the ring, with leaves and a fine spray whirled up in them: the <c>zone_tag</c> "gust"
    /// zone (Dádiva das Estações, V73). No puddle, rain or bubbles, since it conducts nothing.
    /// </summary>
    Gust,
}

/// <summary>
/// Elemental skill VFX presets (D16: presets in C#). Styles are keyed only by data-declared tags (element id and
/// <c>zone_tag</c>, see <see cref="ElementVfxPalette"/>), never by skill ids (I-12), and pale orange stays reserved for
/// the Dead Lights.
/// </summary>
public static class SkillVfxPresets
{
    public readonly record struct GroundZoneStyle(
        Color SurfaceDark,
        float SurfaceOpacity,
        Color SurfaceMid,
        float CellularStrength,
        Color SurfaceHot,
        float PulseSpeed,
        float GlowBoost,
        float DistortStrength,
        float NoiseScale,
        float RimWidth,
        Vector4 ScrollParams,
        Color RingDark,
        Color RingMid,
        Color RingHot,
        float RingOpacity,
        float RingSpinSpeed,
        Color BubbleColor,
        Color RainColor,
        Color SplashColor,
        Color ConductHot,
        Color ConductGold,
        ZoneAmbient Ambient,
        string SurfaceMaskId,
        string RingMaskId,
        float SurfaceSpinSpeed = SkillVfxPresets.DefaultSurfaceSpinSpeed);

    /// <summary>How fast a zone's surface mask turns, in radians per second, unless its style says otherwise.</summary>
    public const float DefaultSurfaceSpinSpeed = 0.06f;

    public readonly record struct LineStrikeStyle(
        Color CoreColor,
        Color InnerHaloColor,
        Color OuterGlowColor,
        Color ForkAccentColor,
        Color PillarDark,
        Color PillarMid,
        Color PillarHot,
        Color ShockRingMid,
        Color ShockRingHot,
        Color ScorchDark,
        Color ScorchMid,
        Color ScorchHot,
        Color SmokeColor,
        Color SparkColor,
        Color TelegraphMid,
        Color TelegraphHot);

    internal static readonly GroundZoneStyle SeasonsWetZone = new(
        SurfaceDark: new Color(10, 26, 48),
        SurfaceOpacity: 0.90f,
        SurfaceMid: new Color(18, 136, 128),
        CellularStrength: 0.62f,
        SurfaceHot: new Color(128, 248, 255),
        PulseSpeed: 2.6f,
        GlowBoost: 0.62f,
        DistortStrength: 0.085f,
        NoiseScale: 2.45f,
        RimWidth: 0.14f,
        ScrollParams: new Vector4(0.11f, -0.08f, -0.09f, 0.14f),
        RingDark: new Color(10, 58, 76),
        RingMid: new Color(56, 238, 212),
        RingHot: new Color(195, 255, 252),
        RingOpacity: 0.92f,
        RingSpinSpeed: 0.48f,
        BubbleColor: new Color(138, 246, 238),
        RainColor: new Color(164, 242, 255),
        SplashColor: new Color(132, 248, 242),
        ConductHot: new Color(220, 255, 255),
        ConductGold: new Color(255, 218, 92),
        Ambient: ZoneAmbient.RainAndBubbles,
        SurfaceMaskId: "puddle_mask",
        RingMaskId: "tribal_ring");

    /// <summary>
    /// Névoa Cega (a seasons zone without a tag): a slow swirl of pale grey-blue humid vapour hugging the ground, no
    /// puddle, no rain and no bubbles, so nothing promises the conduction that only "wet" zones carry (R8-03, V21).
    /// </summary>
    internal static readonly GroundZoneStyle SeasonsMistZone = new(
        SurfaceDark: new Color(64, 84, 104),
        SurfaceOpacity: 0.46f,
        SurfaceMid: new Color(150, 186, 206),
        CellularStrength: 0.38f,
        SurfaceHot: new Color(226, 240, 248),
        PulseSpeed: 1.1f,
        GlowBoost: 0.34f,
        DistortStrength: 0.11f,
        NoiseScale: 1.7f,
        RimWidth: 0.22f,
        ScrollParams: new Vector4(0.16f, 0.05f, -0.12f, -0.07f),
        RingDark: new Color(72, 96, 116),
        RingMid: new Color(168, 204, 222),
        RingHot: new Color(232, 246, 252),
        RingOpacity: 0.42f,
        RingSpinSpeed: 0.85f,
        BubbleColor: new Color(214, 232, 242),
        RainColor: new Color(214, 232, 242),
        SplashColor: new Color(196, 220, 234),
        ConductHot: new Color(232, 246, 252),
        ConductGold: new Color(206, 226, 238),
        Ambient: ZoneAmbient.Mist,
        SurfaceMaskId: "vortex_spiral",
        RingMaskId: "ripple_ring");

    /// <summary>
    /// Dádiva das Estações (<c>zone_tag</c> "gust", V73): the Igapó's humid wind as a whirl. A faint pale water-green
    /// vortex turning fast, a quick spinning rim, and wind streaks, leaves and spray swept round it; no puddle, rain or
    /// bubbles (those belong to the conductive "wet" zones), and a different tint, pace and motion from the mist.
    /// </summary>
    internal static readonly GroundZoneStyle SeasonsGustZone = new(
        SurfaceDark: new Color(30, 74, 66),
        SurfaceOpacity: 0.30f,
        SurfaceMid: new Color(124, 214, 188),
        CellularStrength: 0.30f,
        SurfaceHot: new Color(218, 252, 238),
        PulseSpeed: 2.0f,
        GlowBoost: 0.46f,
        DistortStrength: 0.16f,
        NoiseScale: 1.4f,
        RimWidth: 0.26f,
        ScrollParams: new Vector4(0.34f, 0.12f, -0.28f, -0.16f),
        RingDark: new Color(34, 92, 80),
        RingMid: new Color(150, 232, 206),
        RingHot: new Color(232, 255, 246),
        RingOpacity: 0.58f,
        RingSpinSpeed: 2.3f,
        BubbleColor: new Color(196, 244, 226),
        RainColor: new Color(206, 248, 232),
        SplashColor: new Color(170, 236, 214),
        ConductHot: new Color(232, 255, 246),
        ConductGold: new Color(200, 246, 228),
        Ambient: ZoneAmbient.Gust,
        SurfaceMaskId: "vortex_spiral",
        RingMaskId: "ripple_ring",
        SurfaceSpinSpeed: 1.5f);

    internal static readonly GroundZoneStyle StoneZone = new(
        SurfaceDark: new Color(32, 28, 26),
        SurfaceOpacity: 0.88f,
        SurfaceMid: new Color(146, 128, 92),
        CellularStrength: 0.85f,
        SurfaceHot: new Color(238, 226, 182),
        PulseSpeed: 1.6f,
        GlowBoost: 0.85f,
        DistortStrength: 0.045f,
        NoiseScale: 2.8f,
        RimWidth: 0.12f,
        ScrollParams: new Vector4(0.03f, 0.02f, -0.02f, 0.03f),
        RingDark: new Color(68, 56, 42),
        RingMid: new Color(196, 174, 122),
        RingHot: new Color(248, 240, 206),
        RingOpacity: 0.82f,
        RingSpinSpeed: 0.22f,
        BubbleColor: new Color(214, 198, 154),
        RainColor: new Color(224, 212, 176),
        SplashColor: new Color(226, 214, 168),
        ConductHot: new Color(250, 244, 214),
        ConductGold: new Color(246, 208, 112),
        Ambient: ZoneAmbient.Sparks,
        SurfaceMaskId: "puddle_mask",
        RingMaskId: "tribal_ring");

    internal static readonly GroundZoneStyle FloraZone = new(
        SurfaceDark: new Color(12, 46, 26),
        SurfaceOpacity: 0.85f,
        SurfaceMid: new Color(54, 212, 112),
        CellularStrength: 1.05f,
        SurfaceHot: new Color(178, 255, 164),
        PulseSpeed: 2.2f,
        GlowBoost: 1.05f,
        DistortStrength: 0.065f,
        NoiseScale: 2.5f,
        RimWidth: 0.14f,
        ScrollParams: new Vector4(0.06f, 0.05f, -0.07f, 0.06f),
        RingDark: new Color(22, 84, 44),
        RingMid: new Color(84, 236, 134),
        RingHot: new Color(208, 255, 188),
        RingOpacity: 0.86f,
        RingSpinSpeed: 0.36f,
        BubbleColor: new Color(156, 248, 168),
        RainColor: new Color(174, 255, 186),
        SplashColor: new Color(142, 242, 158),
        ConductHot: new Color(220, 255, 206),
        ConductGold: new Color(238, 246, 118),
        Ambient: ZoneAmbient.Sparks,
        SurfaceMaskId: "puddle_mask",
        RingMaskId: "tribal_ring");

    internal static readonly GroundZoneStyle DeadZone = new(
        SurfaceDark: new Color(22, 14, 48),
        SurfaceOpacity: 0.86f,
        SurfaceMid: new Color(124, 86, 224),
        CellularStrength: 1.10f,
        SurfaceHot: new Color(206, 192, 255),
        PulseSpeed: 2.4f,
        GlowBoost: 1.10f,
        DistortStrength: 0.075f,
        NoiseScale: 2.2f,
        RimWidth: 0.15f,
        ScrollParams: new Vector4(-0.07f, 0.09f, 0.08f, -0.06f),
        RingDark: new Color(46, 28, 92),
        RingMid: new Color(156, 118, 246),
        RingHot: new Color(228, 214, 255),
        RingOpacity: 0.88f,
        RingSpinSpeed: -0.40f,
        BubbleColor: new Color(186, 164, 252),
        RainColor: new Color(196, 182, 255),
        SplashColor: new Color(176, 154, 248),
        ConductHot: new Color(236, 226, 255),
        ConductGold: new Color(162, 236, 255),
        Ambient: ZoneAmbient.Sparks,
        SurfaceMaskId: "puddle_mask",
        RingMaskId: "tribal_ring");

    internal static readonly GroundZoneStyle AnimalsZone = new(
        SurfaceDark: new Color(48, 14, 18),
        SurfaceOpacity: 0.84f,
        SurfaceMid: new Color(208, 56, 68),
        CellularStrength: 0.95f,
        SurfaceHot: new Color(255, 218, 148),
        PulseSpeed: 3.1f,
        GlowBoost: 1.08f,
        DistortStrength: 0.070f,
        NoiseScale: 2.4f,
        RimWidth: 0.13f,
        ScrollParams: new Vector4(0.10f, -0.06f, -0.08f, -0.10f),
        RingDark: new Color(84, 22, 28),
        RingMid: new Color(232, 74, 84),
        RingHot: new Color(255, 224, 162),
        RingOpacity: 0.86f,
        RingSpinSpeed: 0.56f,
        BubbleColor: new Color(248, 128, 122),
        RainColor: new Color(255, 198, 146),
        SplashColor: new Color(242, 112, 108),
        ConductHot: new Color(255, 242, 214),
        ConductGold: new Color(255, 214, 98),
        Ambient: ZoneAmbient.Sparks,
        SurfaceMaskId: "puddle_mask",
        RingMaskId: "tribal_ring");

    internal static readonly LineStrikeStyle SeasonsLine = new(
        CoreColor: new Color(250, 255, 255),
        InnerHaloColor: new Color(92, 238, 255),
        OuterGlowColor: new Color(118, 152, 255),
        ForkAccentColor: new Color(255, 214, 88),
        PillarDark: new Color(36, 76, 178),
        PillarMid: new Color(92, 238, 255),
        PillarHot: new Color(250, 255, 255),
        ShockRingMid: new Color(92, 238, 255),
        ShockRingHot: new Color(255, 218, 92),
        ScorchDark: new Color(16, 22, 36),
        ScorchMid: new Color(96, 216, 255),
        ScorchHot: new Color(255, 196, 78),
        SmokeColor: new Color(138, 178, 206),
        SparkColor: new Color(255, 226, 118),
        TelegraphMid: new Color(82, 228, 255),
        TelegraphHot: new Color(235, 255, 255));

    internal static readonly LineStrikeStyle StoneLine = new(
        CoreColor: new Color(252, 248, 232),
        InnerHaloColor: new Color(216, 194, 134),
        OuterGlowColor: new Color(132, 112, 78),
        ForkAccentColor: new Color(246, 226, 154),
        PillarDark: new Color(58, 48, 36),
        PillarMid: new Color(192, 168, 114),
        PillarHot: new Color(252, 246, 220),
        ShockRingMid: new Color(204, 182, 126),
        ShockRingHot: new Color(252, 244, 208),
        ScorchDark: new Color(26, 22, 18),
        ScorchMid: new Color(156, 138, 98),
        ScorchHot: new Color(242, 222, 158),
        SmokeColor: new Color(156, 146, 128),
        SparkColor: new Color(246, 228, 162),
        TelegraphMid: new Color(198, 176, 122),
        TelegraphHot: new Color(250, 244, 214));

    internal static readonly LineStrikeStyle FloraLine = new(
        CoreColor: new Color(236, 255, 238),
        InnerHaloColor: new Color(72, 238, 132),
        OuterGlowColor: new Color(28, 154, 78),
        ForkAccentColor: new Color(204, 255, 132),
        PillarDark: new Color(16, 74, 38),
        PillarMid: new Color(68, 232, 128),
        PillarHot: new Color(224, 255, 216),
        ShockRingMid: new Color(76, 236, 136),
        ShockRingHot: new Color(212, 255, 168),
        ScorchDark: new Color(14, 34, 20),
        ScorchMid: new Color(58, 206, 112),
        ScorchHot: new Color(194, 255, 148),
        SmokeColor: new Color(118, 198, 142),
        SparkColor: new Color(196, 255, 154),
        TelegraphMid: new Color(68, 228, 124),
        TelegraphHot: new Color(218, 255, 204));

    internal static readonly LineStrikeStyle DeadLine = new(
        CoreColor: new Color(246, 238, 255),
        InnerHaloColor: new Color(158, 118, 252),
        OuterGlowColor: new Color(84, 58, 182),
        ForkAccentColor: new Color(142, 228, 255),
        PillarDark: new Color(36, 22, 86),
        PillarMid: new Color(148, 108, 246),
        PillarHot: new Color(238, 228, 255),
        ShockRingMid: new Color(152, 114, 248),
        ShockRingHot: new Color(224, 212, 255),
        ScorchDark: new Color(18, 14, 36),
        ScorchMid: new Color(126, 92, 224),
        ScorchHot: new Color(194, 218, 255),
        SmokeColor: new Color(142, 128, 196),
        SparkColor: new Color(212, 196, 255),
        TelegraphMid: new Color(144, 104, 244),
        TelegraphHot: new Color(234, 224, 255));

    internal static readonly LineStrikeStyle AnimalsLine = new(
        CoreColor: new Color(255, 248, 236),
        InnerHaloColor: new Color(238, 72, 82),
        OuterGlowColor: new Color(142, 26, 38),
        ForkAccentColor: new Color(255, 216, 114),
        PillarDark: new Color(76, 16, 24),
        PillarMid: new Color(228, 66, 76),
        PillarHot: new Color(255, 236, 198),
        ShockRingMid: new Color(232, 76, 84),
        ShockRingHot: new Color(255, 224, 146),
        ScorchDark: new Color(32, 14, 16),
        ScorchMid: new Color(198, 56, 66),
        ScorchHot: new Color(255, 206, 116),
        SmokeColor: new Color(172, 112, 114),
        SparkColor: new Color(255, 218, 134),
        TelegraphMid: new Color(226, 68, 78),
        TelegraphHot: new Color(255, 232, 182));

    public static Vector4 ToShaderVec4(Color color, float w) =>
        new(color.R * (1f / 255f), color.G * (1f / 255f), color.B * (1f / 255f), w);
}
