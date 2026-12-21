using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Rendering.Lighting;

/// <summary>
/// The single per-frame lighting state (§8.21, V38): computed once from <see cref="TimeOfDay"/> and read by every
/// renderer (terrain, 3D props and foliage, wind shader, HD-2D billboards, water, ground shadows). The scale factors
/// that used to be copied into each renderer live here and nowhere else, so a palette retune in <c>TimeOfDay</c>
/// reaches 2D and 3D through the same curve.
/// </summary>
/// <remarks>
/// <para><b>Light direction convention.</b> <see cref="LightDirection"/> points <em>towards</em> the sun or moon
/// (the <c>TimeOfDay</c> convention), so the Lambert term of a surface is <c>max(dot(N, L), 0)</c>. The custom
/// shaders (terrain, vegetation wind, water) take <see cref="ShaderLightDirection"/>, which is that same vector;
/// <c>BasicEffect</c> lights with the negation of its <c>DirectionalLight0.Direction</c>, so it takes
/// <see cref="BasicEffectLightDirection"/>. Mixing the two up is what left flat ground unlit (R7-01).</para>
/// </remarks>
public readonly record struct LightingState
{
    /// <summary>Share of the ambient palette colour every lit surface receives.</summary>
    public const float AmbientScale = 0.65f;

    /// <summary>Share of the sun/moon colour a surface facing the light receives.</summary>
    public const float SunScale = 0.85f;

    /// <summary>Foliage is pre-lit (no per-pixel normal): this much ambient plus this much sun.</summary>
    public const float LeafAmbientScale = 0.66f;
    public const float LeafSunScale = 0.56f;

    /// <summary>HD-2D sprites: the ambient colour pulled this far towards white, so actors stay readable.</summary>
    public const float SpriteTintLift = 0.42f;

    /// <summary>Water specular strength by day and at deep night.</summary>
    public const float WaterSunStrengthDay = 1.20f;
    public const float WaterSunStrengthNight = 0.48f;

    /// <summary>How much of the blob-shadow opacity fades out at deep night (the moon casts softer shadows).</summary>
    public const float ShadowNightFade = 0.35f;

    /// <summary>Props stay drawn this far past the fog end, in metres, so nothing pops while still faintly visible.</summary>
    public const float DrawDistancePastFogMetres = 22f;

    public required Vector3 Ambient { get; init; }
    public required Vector3 Sun { get; init; }
    public required Vector3 LightDirection { get; init; }
    public required Vector3 LeafLight { get; init; }
    public required Vector3 SpriteTint { get; init; }
    public required float WaterSunStrength { get; init; }
    public required float ShadowOpacity { get; init; }
    public required Vector3 FogColor { get; init; }
    public required float FogStart { get; init; }
    public required float FogEnd { get; init; }
    public required float NightFactor { get; init; }
    public required Vector3 SkyTop { get; init; }
    public required Vector3 SkyBottom { get; init; }
    public required Vector3 RawAmbient { get; init; }
    public required Vector3 RawSun { get; init; }

    /// <summary>The direction custom shaders expect: towards the light, so flat ground at noon has a positive N·L.</summary>
    public Vector3 ShaderLightDirection => LightDirection;

    /// <summary>The direction <c>BasicEffect.DirectionalLight0</c> expects: the way the light travels.</summary>
    public Vector3 BasicEffectLightDirection => -LightDirection;

    /// <summary>Props farther than this from the camera are not drawn.</summary>
    public float MaxDrawDistance => FogEnd + DrawDistancePastFogMetres;

    /// <summary>Lambert term of a surface with unit normal <paramref name="normal"/>.</summary>
    public float Lambert(Vector3 normal) => MathF.Max(Vector3.Dot(normal, ShaderLightDirection), 0f);

    /// <summary>Light reaching a surface with unit normal <paramref name="normal"/>, before albedo and fog.</summary>
    public Vector3 Irradiance(Vector3 normal) => Ambient + Sun * Lambert(normal);

    public static LightingState From(TimeOfDay time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var light = time.LightDirection;
        light = light.LengthSquared() > 1e-8f ? Vector3.Normalize(light) : Vector3.Up;
        return new LightingState
        {
            Ambient = time.AmbientColor * AmbientScale,
            Sun = time.SunLightColor * SunScale,
            LightDirection = light,
            LeafLight = time.AmbientColor * LeafAmbientScale + time.SunLightColor * LeafSunScale,
            SpriteTint = Vector3.Lerp(time.AmbientColor, Vector3.One, SpriteTintLift),
            WaterSunStrength = MathHelper.Lerp(WaterSunStrengthDay, WaterSunStrengthNight, time.NightFactor),
            ShadowOpacity = 1f - time.NightFactor * ShadowNightFade,
            FogColor = time.FogColor,
            FogStart = time.FogStart,
            FogEnd = time.FogEnd,
            NightFactor = time.NightFactor,
            SkyTop = time.SkyTopColor,
            SkyBottom = time.SkyBottomColor,
            RawAmbient = time.AmbientColor,
            RawSun = time.SunLightColor,
        };
    }
}
