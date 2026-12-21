using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Xna.Framework;
using static AmazoniaSombria.Client.Presentation.Vfx.SkillVfxPresets;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Which hand-tuned cast signature an element plays (the shapes differ per path, not only the colours).</summary>
public enum ElementCastRecipe : byte
{
    Stone,
    Seasons,
    Flora,
    Dead,
    Animals,
    Neutral,
}

/// <summary>
/// Every colour an element's skills use: hit sparks, cast signature, the element's area palette (<paramref name="Zone"/>:
/// telegraphs, dash impacts, the ground zones), the line strike, and optionally the look of a ground zone that carries
/// no <c>zone_tag</c> (<paramref name="UntaggedZone"/>, when it differs from the element's area palette).
/// </summary>
public readonly record struct ElementVfxStyle(
    Color HitPrimary,
    Color HitAccent,
    ElementCastRecipe Cast,
    GroundZoneStyle Zone,
    LineStrikeStyle Line,
    GroundZoneStyle? UntaggedZone = null);

/// <summary>Colours of one status overlay: a dark base, a body colour, a bright highlight and an accent.</summary>
public readonly record struct StatusVfxStyle(Color Base, Color Mid, Color Hot, Color Accent);

/// <summary>
/// The one element palette of the presentation (R8-09): styles are keyed by the data-declared <c>elements.id</c> and
/// <c>zone_tag</c> (checked against the seed by a content test), never by skill or item ids (I-12). An element the
/// table does not know is drawn from its <c>elements.color_hex</c> and reported once; so is an unknown zone tag.
/// </summary>
public sealed class ElementVfxPalette
{
    /// <summary>The look of a zone is decided by its tag first: only "wet" zones conduct, so only they look wet.</summary>
    public const string WetZoneTag = "wet";

    /// <summary>
    /// The Dádiva das Estações' wind whirl (V73). A look only: no rule reads it (conduction needs "wet"), so a gust
    /// zone slows like any ground zone and nothing more.
    /// </summary>
    public const string GustZoneTag = "gust";

    private static readonly Color NeutralHitPrimary = new(255, 128, 72);
    private static readonly Color NeutralHitAccent = new(242, 62, 68);
    private static readonly Color CritHitPrimary = new(255, 224, 96);
    private static readonly Color CritHitAccent = new(255, 84, 142);
    private static readonly Color FallbackElementColor = new(214, 158, 72);

    /// <summary>
    /// Styles of the five paths, by element id. The five <c>elements.id</c> values are stable game tags, the one kind of
    /// id this table may name (decision V57); the content test <c>EveryElementAndZoneTagOfTheSeed_HasItsOwnPreset</c>
    /// keeps the table and the seed in step.
    /// </summary>
    public static IReadOnlyDictionary<string, ElementVfxStyle> Styles { get; } = new Dictionary<string, ElementVfxStyle>(StringComparer.Ordinal)
    {
        ["stone"] = new(new Color(255, 198, 76), new Color(236, 98, 42), ElementCastRecipe.Stone, StoneZone, StoneLine),
        // The seasons telegraphs and dashes keep the path's water palette; a seasons ground zone without a tag (the
        // mist) is drawn as mist, and the wet puddle and gust whirl looks come from their tags alone.
        ["seasons"] = new(new Color(128, 248, 255), new Color(68, 134, 255), ElementCastRecipe.Seasons, SeasonsWetZone, SeasonsLine,
            UntaggedZone: SeasonsMistZone),
        ["flora"] = new(new Color(142, 255, 108), new Color(255, 118, 206), ElementCastRecipe.Flora, FloraZone, FloraLine),
        ["dead"] = new(new Color(162, 244, 255), new Color(156, 84, 248), ElementCastRecipe.Dead, DeadZone, DeadLine),
        ["animals"] = new(new Color(255, 224, 92), new Color(242, 58, 52), ElementCastRecipe.Animals, AnimalsZone, AnimalsLine),
    };

    /// <summary>Zone looks decided by <c>zone_tag</c>, which wins over the element.</summary>
    public static IReadOnlyDictionary<string, GroundZoneStyle> ZoneTagStyles { get; } = new Dictionary<string, GroundZoneStyle>(StringComparer.Ordinal)
    {
        [WetZoneTag] = SeasonsWetZone,
        [GustZoneTag] = SeasonsGustZone,
    };

    /// <summary>
    /// Status overlay colours, by <see cref="StatusEffectKind"/> (a rule enum, not a content id). A status that is the
    /// visible trace of a path's mechanic takes that path's preset: the shock is the storm line, the mire is the wet
    /// zone, and the knockback-immunity aura of a boss (V51) is the stone path's rooted, unmovable earth.
    /// </summary>
    public static IReadOnlyDictionary<StatusEffectKind, StatusVfxStyle> StatusStyles { get; } = new Dictionary<StatusEffectKind, StatusVfxStyle>
    {
        [StatusEffectKind.Slow] = new(SeasonsWetZone.RingDark, SeasonsWetZone.SurfaceMid, SeasonsWetZone.BubbleColor, SeasonsWetZone.RingMid),
        [StatusEffectKind.Shocked] = new(SeasonsLine.SmokeColor, SeasonsLine.InnerHaloColor, SeasonsLine.CoreColor, SeasonsLine.ShockRingHot),
        [StatusEffectKind.Stun] = new(new Color(255, 224, 118), new Color(255, 224, 118), new Color(255, 224, 118), new Color(166, 246, 255)),
        [StatusEffectKind.Marked] = new(new Color(236, 68, 56), new Color(236, 68, 56), new Color(255, 198, 92), new Color(255, 198, 92)),
        [StatusEffectKind.Shield] = new(new Color(120, 232, 220), new Color(120, 232, 220), new Color(176, 248, 240), new Color(176, 248, 240)),
        [StatusEffectKind.Weakened] = new(new Color(64, 96, 22), new Color(150, 196, 52), new Color(198, 232, 96), new Color(98, 132, 34)),
        [StatusEffectKind.Poisoned] = new(new Color(28, 66, 18), new Color(100, 166, 42), new Color(176, 224, 88), new Color(132, 194, 48)),
        [StatusEffectKind.KnockbackImmune] = new(StoneZone.RingDark, StoneZone.SurfaceMid, StoneZone.RingHot, StoneZone.ConductGold),
    };

    /// <summary>The atlas cell of the knockback-immunity ring: the stone path's own ring mask.</summary>
    public static string RootedRingMaskId => StoneZone.RingMaskId;

    /// <summary>The atlas cell of the mire puddle under a slowed actor: the wet zone's own surface mask.</summary>
    public static string MirePuddleMaskId => SeasonsWetZone.SurfaceMaskId;

    private readonly GameDataSet? _data;
    private readonly ILog? _log;
    private readonly Dictionary<string, ElementVfxStyle> _derived = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reportedTags = new(StringComparer.Ordinal);

    public ElementVfxPalette(GameDataSet? data, ILog? log = null)
    {
        _data = data;
        _log = log;
    }

    /// <summary>The element's style; an element missing from <see cref="Styles"/> gets one derived from its colour.</summary>
    public ElementVfxStyle Resolve(string? elementId)
    {
        if (elementId is not null && Styles.TryGetValue(elementId, out var style))
            return style;

        string key = elementId ?? "(none)";
        if (_derived.TryGetValue(key, out var derived))
            return derived;

        _log?.Warn("Vfx", $"Element '{key}' has no VFX preset in ElementVfxPalette; deriving one from elements.color_hex.");
        derived = Derive(ResolveElementColor(elementId));
        _derived[key] = derived;
        return derived;
    }

    /// <summary>Hit spark colours: the element's palette for skills, the neutral (or critical) pair for basic attacks.</summary>
    public (Color Primary, Color Accent) ResolveHitColors(string? elementId, bool critical)
    {
        if (elementId is null)
            return critical ? (CritHitPrimary, CritHitAccent) : (NeutralHitPrimary, NeutralHitAccent);

        var style = Resolve(elementId);
        return (style.HitPrimary, style.HitAccent);
    }

    public ElementCastRecipe ResolveCastRecipe(string? elementId) =>
        elementId is null ? ElementCastRecipe.Neutral : Resolve(elementId).Cast;

    /// <summary>
    /// The look of a ground zone: its tag first (only "wet" looks wet, "gust" whirls), then its element's untagged-zone
    /// look (mist for the seasons path), then the element's area palette.
    /// </summary>
    public GroundZoneStyle ResolveGroundZone(string? elementId, string? zoneTag)
    {
        if (!string.IsNullOrEmpty(zoneTag))
        {
            if (ZoneTagStyles.TryGetValue(zoneTag, out var tagged))
                return tagged;
            if (_reportedTags.Add(zoneTag))
                _log?.Warn("Vfx", $"zone_tag '{zoneTag}' has no VFX preset in ElementVfxPalette; drawing its element's zone.");
        }

        var style = Resolve(elementId);
        return style.UntaggedZone ?? style.Zone;
    }

    /// <summary>The element's area palette, for what is not a ground zone: telegraphs, dash impacts, shields.</summary>
    public GroundZoneStyle ResolveElementZone(string? elementId) => Resolve(elementId).Zone;

    /// <summary>The overlay colours of <paramref name="kind"/>; a status without a preset is drawn in the neutral warm tone.</summary>
    public static StatusVfxStyle ResolveStatus(StatusEffectKind kind) =>
        StatusStyles.TryGetValue(kind, out var style)
            ? style
            : new StatusVfxStyle(FallbackElementColor, FallbackElementColor, FallbackElementColor, FallbackElementColor);

    public LineStrikeStyle ResolveLineStrike(string? elementId) => Resolve(elementId).Line;

    /// <summary>The element's data colour (<c>elements.color_hex</c>), or a warm neutral when it has none.</summary>
    public Color ResolveElementColor(string? elementId)
    {
        if (elementId is not null && _data is not null &&
            _data.Elements.TryGetValue(elementId, out var element) &&
            VfxColor.TryParseHex(element.ColorHex, out var parsed))
        {
            return parsed;
        }
        return FallbackElementColor;
    }

    /// <summary>A full style built from one data colour, for an element added to the database before its preset.</summary>
    internal static ElementVfxStyle Derive(Color baseColor)
    {
        Color dark = VfxColor.Darken(baseColor, 0.78f);
        Color deep = VfxColor.Darken(baseColor, 0.55f);
        Color mid = VfxColor.Brighten(baseColor, 0.20f);
        Color hot = VfxColor.Brighten(baseColor, 0.62f);
        Color white = VfxColor.Brighten(baseColor, 0.86f);

        var zone = StoneZone with
        {
            SurfaceDark = dark,
            SurfaceMid = mid,
            SurfaceHot = hot,
            RingDark = deep,
            RingMid = mid,
            RingHot = white,
            BubbleColor = hot,
            RainColor = hot,
            SplashColor = mid,
            ConductHot = white,
            ConductGold = hot,
            Ambient = ZoneAmbient.Sparks,
        };
        var line = StoneLine with
        {
            CoreColor = white,
            InnerHaloColor = mid,
            OuterGlowColor = deep,
            ForkAccentColor = hot,
            PillarDark = dark,
            PillarMid = mid,
            PillarHot = white,
            ShockRingMid = mid,
            ShockRingHot = white,
            ScorchDark = dark,
            ScorchMid = deep,
            ScorchHot = hot,
            SmokeColor = VfxColor.Darken(mid, 0.35f),
            SparkColor = hot,
            TelegraphMid = mid,
            TelegraphHot = white,
        };
        return new ElementVfxStyle(hot, mid, ElementCastRecipe.Neutral, zone, line);
    }
}
