using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Presentation.Vfx;

/// <summary>Shape family of a weapon's basic-attack effect, as <see cref="AttackVfxSystem"/> draws it.</summary>
public enum AttackVfxShape : byte
{
    /// <summary>A straight beam along the strike (spear, bare hands).</summary>
    Thrust,

    /// <summary>A tilted slash arc (blade).</summary>
    Slash,

    /// <summary>A heavy arc followed by a ground burst (club, maul).</summary>
    SlashWithBurst,

    /// <summary>Three parallel claw rakes.</summary>
    Claws,

    /// <summary>A launched projectile with its ribbon trail (blowgun, staff).</summary>
    Projectile,
}

/// <summary>
/// The look of one weapon style: its shape, the outer and core colours of its main stroke (the arc, rake, beam or the
/// launch burst), its glow (spark accent or trail light) and the colours of its second piece (the spear's pressure
/// ring, the club's and maul's ground burst; equal to the main stroke when there is none).
/// </summary>
public readonly record struct AttackVfxPreset(
    AttackVfxShape Shape,
    Color Outer,
    Color Core,
    Color Glow,
    Color SecondaryOuter,
    Color SecondaryCore);

/// <summary>
/// The public preset table of the basic-attack VFX (D16 presets in C#, V24): <see cref="AttackVfxSystem"/> and the
/// melee swing particles draw from it, and the Totem dos Cinco Caminhos demo reads the same entries, so the preview
/// and the game can never drift apart. Keyed by the <see cref="VfxProfileRegistry"/> styles, never by item ids.
/// </summary>
public static class AttackVfxPresets
{
    public static AttackVfxPreset Unarmed { get; } = new(AttackVfxShape.Thrust,
        new Color(116, 224, 176), new Color(242, 255, 234), new Color(168, 246, 214),
        new Color(82, 194, 148), new Color(224, 255, 238));

    /// <summary>Melee looks by swing style.</summary>
    public static IReadOnlyDictionary<MeleeVfxStyle, AttackVfxPreset> Melee { get; } = new Dictionary<MeleeVfxStyle, AttackVfxPreset>
    {
        [MeleeVfxStyle.Unarmed] = Unarmed,
        [MeleeVfxStyle.Club] = new(AttackVfxShape.SlashWithBurst,
            new Color(224, 96, 36), new Color(255, 232, 128), new Color(255, 192, 54),
            new Color(196, 78, 32), new Color(255, 218, 96)),
        [MeleeVfxStyle.Maul] = new(AttackVfxShape.SlashWithBurst,
            new Color(218, 48, 38), new Color(255, 224, 92), new Color(255, 142, 42),
            new Color(184, 34, 46), new Color(255, 206, 72)),
        [MeleeVfxStyle.Blade] = new(AttackVfxShape.Slash,
            new Color(108, 72, 224), new Color(224, 250, 255), new Color(132, 214, 255),
            new Color(156, 84, 242), new Color(204, 246, 255)),
        [MeleeVfxStyle.Claws] = new(AttackVfxShape.Claws,
            new Color(234, 42, 68), new Color(255, 238, 118), new Color(255, 92, 124),
            new Color(214, 32, 78), new Color(255, 224, 88)),
        [MeleeVfxStyle.Spear] = new(AttackVfxShape.Thrust,
            new Color(238, 184, 38), new Color(255, 252, 208), new Color(118, 246, 178),
            new Color(62, 214, 152), new Color(242, 255, 218)),
    };

    /// <summary>Ranged looks by projectile style: the launch burst's colours and the trail's light.</summary>
    public static IReadOnlyDictionary<RangedVfxStyle, AttackVfxPreset> Ranged { get; } = new Dictionary<RangedVfxStyle, AttackVfxPreset>
    {
        [RangedVfxStyle.Dart] = new(AttackVfxShape.Projectile,
            new Color(52, 224, 96), new Color(232, 255, 148), new Color(232, 86, 198),
            new Color(38, 196, 112), new Color(216, 255, 122)),
        [RangedVfxStyle.StormBolt] = new(AttackVfxShape.Projectile,
            new Color(44, 152, 255), new Color(218, 254, 255), new Color(118, 248, 255),
            new Color(128, 102, 255), new Color(232, 254, 255)),
    };

    /// <summary>The preset of a weapon look: its ranged style for a ranged profile, its swing style otherwise.</summary>
    public static AttackVfxPreset For(in VfxProfile profile) =>
        profile.Kind == VfxProfileKind.Ranged ? ForRanged(profile.Ranged) : ForMelee(profile.Melee);

    public static AttackVfxPreset ForMelee(MeleeVfxStyle style) => Melee.TryGetValue(style, out var preset) ? preset : Unarmed;

    public static AttackVfxPreset ForRanged(RangedVfxStyle style) => Ranged.TryGetValue(style, out var preset) ? preset : Ranged[RangedVfxStyle.Dart];
}
