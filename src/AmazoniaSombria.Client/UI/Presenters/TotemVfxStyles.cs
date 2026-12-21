using AmazoniaSombria.Client.Presentation.Vfx;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.UI.Presenters;

/// <summary>Shape family of a Totem stage demo; mirrors the in-game effect kinds.</summary>
public enum TotemVfxShape
{
    Shockwave,
    GroundZone,
    LineFissure,
    Projectile,
    Claws,
    Slash,
    SlashWithBurst,
    Thrust,
    Shield,
    Veil,
    Mark,
}

/// <summary>Resolved look of one Totem demo: shape, main stroke, bright core and glow.</summary>
public readonly record struct TotemVfxStyle(TotemVfxShape Shape, Color Primary, Color Core, Color Glow, int ProjectileCount);

/// <summary>
/// Look of the Totem dos Cinco Caminhos attack/skill demos, taken from the same sources as the game (decision V24):
/// skills use the element presets of <see cref="ElementVfxPalette"/> (a ground zone its zone look, every other shape the
/// element's area palette, as <c>SkillVfxSystem</c> draws them in the world) and the skill's behaviour archetype; weapons
/// resolve their <c>effect_json.vfx_profile</c> through <see cref="VfxProfileRegistry"/> and read the shape and colours
/// of the public <see cref="AttackVfxPresets"/> table that <c>AttackVfxSystem</c> draws from, falling back to the
/// bare-hands thrust for an unknown profile, exactly like the game.
/// </summary>
public static class TotemVfxStyles
{
    public static TotemVfxStyle ForSkill(ElementVfxPalette palette, string? behavior, string? elementId, string? zoneTag)
    {
        ArgumentNullException.ThrowIfNull(palette);
        string? key = behavior?.ToLowerInvariant();
        var zone = key == "ground_zone" ? palette.ResolveGroundZone(elementId, zoneTag) : palette.ResolveElementZone(elementId);
        var line = palette.ResolveLineStrike(elementId);
        return key switch
        {
            "ground_zone" => new TotemVfxStyle(TotemVfxShape.GroundZone, zone.SurfaceMid, zone.RingHot, zone.SurfaceHot, 0),
            "line_fissure" => new TotemVfxStyle(TotemVfxShape.LineFissure, line.InnerHaloColor, line.CoreColor, line.OuterGlowColor, 0),
            "projectile" => new TotemVfxStyle(TotemVfxShape.Projectile, line.InnerHaloColor, line.CoreColor, line.OuterGlowColor, 3),
            "dash_strike" => new TotemVfxStyle(TotemVfxShape.Slash, zone.RingMid, zone.RingHot, zone.SurfaceMid, 0),
            "self_shield" => new TotemVfxStyle(TotemVfxShape.Shield, zone.RingMid, zone.RingHot, zone.SurfaceMid, 0),
            "stealth_veil" => new TotemVfxStyle(TotemVfxShape.Veil, zone.SurfaceMid, zone.RingHot, zone.SurfaceDark, 0),
            "mark_target" => new TotemVfxStyle(TotemVfxShape.Mark, line.TelegraphMid, line.TelegraphHot, line.OuterGlowColor, 0),
            _ => new TotemVfxStyle(TotemVfxShape.Shockwave, zone.RingMid, zone.RingHot, zone.SurfaceMid, 0),
        };
    }

    public static TotemVfxStyle ForWeapon(string? vfxProfile)
    {
        var profile = vfxProfile is not null && VfxProfileRegistry.Definitions.TryGetValue(vfxProfile, out var known)
            ? known
            : VfxProfileRegistry.Unarmed;
        var preset = AttackVfxPresets.For(profile);
        var shape = preset.Shape switch
        {
            AttackVfxShape.Claws => TotemVfxShape.Claws,
            AttackVfxShape.Slash => TotemVfxShape.Slash,
            AttackVfxShape.SlashWithBurst => TotemVfxShape.SlashWithBurst,
            AttackVfxShape.Projectile => TotemVfxShape.Projectile,
            _ => TotemVfxShape.Thrust,
        };
        return new TotemVfxStyle(shape, preset.Outer, preset.Core, preset.Glow, shape == TotemVfxShape.Projectile ? 1 : 0);
    }
}
