using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Combat;

namespace AmazoniaSombria.Client.Presentation.Vfx;

public enum VfxProfileKind : byte
{
    Melee,
    Ranged,
}

/// <summary>Shape family of a melee swing; each one is a set of geometry ratios, scaled by the weapon's real reach.</summary>
public enum MeleeVfxStyle : byte
{
    Unarmed,
    Club,
    Maul,
    Blade,
    Claws,
    Spear,
}

/// <summary>Look of a ranged basic-attack projectile, its launch and its arrival.</summary>
public enum RangedVfxStyle : byte
{
    Dart,
    StormBolt,
}

/// <summary>
/// One weapon look, keyed by the <c>vfx_profile</c> tag that <c>items.effect_json</c> declares (D35).
/// <paramref name="DesignReachMeters"/> is how far the authored melee geometry reaches at scale 1: the swing is scaled
/// so its tip lands at the weapon's real reach. <paramref name="HeavyProjectile"/> marks the projectile whose launch and
/// arrival kick the camera and the water harder.
/// </summary>
public readonly record struct VfxProfile(
    string Id,
    VfxProfileKind Kind,
    MeleeVfxStyle Melee,
    RangedVfxStyle Ranged,
    float DesignReachMeters,
    bool HeavyProjectile);

/// <summary>
/// The single table of weapon looks (R8-13): every <c>vfx_profile</c> literal lives here and nowhere else, and a content
/// test checks it against <c>008_items.sql</c>. An unknown tag is reported once and drawn with the neutral look of its
/// kind instead of silently borrowing another weapon's visuals.
/// </summary>
public sealed class VfxProfileRegistry
{
    /// <summary>Share of the reach where a melee hit is shown landing (particles, scar, ripples).</summary>
    public const float StrikePointReachFraction = 0.62f;

    /// <summary>Height of the visible strike above the attacker's feet, in metres.</summary>
    public const float StrikePointHeightMeters = 0.92f;

    private static readonly VfxProfile UnarmedProfile =
        new(WeaponCombatProfile.DefaultUnarmedProfile, VfxProfileKind.Melee, MeleeVfxStyle.Unarmed, RangedVfxStyle.Dart, 1.90f, false);

    private static readonly VfxProfile NeutralRangedProfile =
        new("neutral_ranged", VfxProfileKind.Ranged, MeleeVfxStyle.Unarmed, RangedVfxStyle.Dart, 0f, false);

    /// <summary>Every known look, by <c>vfx_profile</c>.</summary>
    public static IReadOnlyDictionary<string, VfxProfile> Definitions { get; } = new Dictionary<string, VfxProfile>(StringComparer.Ordinal)
    {
        [UnarmedProfile.Id] = UnarmedProfile,
        ["heavy_club"] = new("heavy_club", VfxProfileKind.Melee, MeleeVfxStyle.Club, RangedVfxStyle.Dart, 2.05f, false),
        ["basalt_maul"] = new("basalt_maul", VfxProfileKind.Melee, MeleeVfxStyle.Maul, RangedVfxStyle.Dart, 2.25f, false),
        ["obsidian_blade"] = new("obsidian_blade", VfxProfileKind.Melee, MeleeVfxStyle.Blade, RangedVfxStyle.Dart, 1.80f, false),
        ["bone_claws"] = new("bone_claws", VfxProfileKind.Melee, MeleeVfxStyle.Claws, RangedVfxStyle.Dart, 1.60f, false),
        ["relic_spear"] = new("relic_spear", VfxProfileKind.Melee, MeleeVfxStyle.Spear, RangedVfxStyle.Dart, 3.70f, false),
        ["thorn_dart"] = new("thorn_dart", VfxProfileKind.Ranged, MeleeVfxStyle.Unarmed, RangedVfxStyle.Dart, 0f, false),
        ["storm_bolt"] = new("storm_bolt", VfxProfileKind.Ranged, MeleeVfxStyle.Unarmed, RangedVfxStyle.StormBolt, 0f, true),
        ["igapo_bolt"] = new("igapo_bolt", VfxProfileKind.Ranged, MeleeVfxStyle.Unarmed, RangedVfxStyle.StormBolt, 0f, true),
        ["paxiuba_dart"] = new("paxiuba_dart", VfxProfileKind.Ranged, MeleeVfxStyle.Unarmed, RangedVfxStyle.Dart, 0f, false),
        ["cold_ash_blade"] = new("cold_ash_blade", VfxProfileKind.Melee, MeleeVfxStyle.Blade, RangedVfxStyle.Dart, 1.90f, false),
        ["harpia_claws"] = new("harpia_claws", VfxProfileKind.Melee, MeleeVfxStyle.Claws, RangedVfxStyle.Dart, 1.75f, false),
        ["relic_rod"] = new("relic_rod", VfxProfileKind.Ranged, MeleeVfxStyle.Unarmed, RangedVfxStyle.StormBolt, 0f, true),
    };

    /// <summary>The bare-hands look, which every unknown melee profile falls back to.</summary>
    public static VfxProfile Unarmed => UnarmedProfile;

    private readonly ILog? _log;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    public VfxProfileRegistry(ILog? log = null) => _log = log;

    /// <summary>The look for <paramref name="profileId"/>, or the neutral look of <paramref name="expected"/> kind.</summary>
    public VfxProfile Resolve(string? profileId, VfxProfileKind expected)
    {
        if (profileId is not null && Definitions.TryGetValue(profileId, out var profile) && profile.Kind == expected)
            return profile;

        string key = profileId ?? "(none)";
        if (_reported.Add(key))
            _log?.Warn("Vfx", $"vfx_profile '{key}' has no {expected} look in VfxProfileRegistry; drawing the neutral {expected} look.");
        return expected == VfxProfileKind.Melee ? UnarmedProfile : NeutralRangedProfile;
    }

    /// <summary>Geometry scale that puts a swing's tip at <paramref name="reachMeters"/> (clamped so no swing turns absurd).</summary>
    public static float MeleeScale(in VfxProfile profile, float reachMeters) =>
        profile.DesignReachMeters > 0f ? Math.Clamp(reachMeters / profile.DesignReachMeters, 0.6f, 1.8f) : 1f;
}
