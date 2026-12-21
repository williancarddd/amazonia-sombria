using AmazoniaSombria.Core.Abilities;

namespace AmazoniaSombria.Client.UI.Presenters;

/// <summary>
/// What the skill screens show about a skill's effect: its behaviour archetype plus the modifiers the tooltips list.
/// Read from the typed records of <see cref="SkillEffectCatalog"/> (parsed and validated once at load), never from
/// <c>effect_json</c>, so a screen can only show what gameplay will really do.
/// </summary>
public sealed record SkillEffectInfo(
    string? Behavior,
    float? ShieldAmount,
    float? SlowRatio,
    float? StaggerSeconds,
    bool IgnoreFrontalArmor,
    bool GuaranteedCritWhenUndetected,
    float? BonusDamageMult,
    float? BonusAreaMult,
    float? BonusRangeMult,
    float? BonusDurationMult,
    float? BonusShieldMult,
    float? SapCostMult,
    float? CooldownMult,
    float? BonusDashRangeMeters,
    float? BonusStealthCritMult,
    string? ZoneTag,
    string? ConductsZoneTag = null,
    float? AttackSpeedBonus = null)
{
    private static readonly string[] NoTargets = [];

    /// <summary>A skill with no typed effect (unknown id, or disabled by lenient content validation in Release).</summary>
    public static readonly SkillEffectInfo None = new(null, null, null, null, false, false, null, null, null, null, null, null, null, null, null, null);

    /// <summary>Skills a modifier changes (V61 package A); empty for actives and global passives.</summary>
    public IReadOnlyList<string> TargetSkillIds { get; init; } = NoTargets;

    /// <summary>True for a modifier: its multipliers reach only <see cref="TargetSkillIds"/>.</summary>
    public bool IsModifier => TargetSkillIds.Count > 0;

    /// <summary>The view of an active skill, from its archetype's typed parameters.</summary>
    public static SkillEffectInfo From(AbilityCastDefinition cast)
    {
        ArgumentNullException.ThrowIfNull(cast);
        var view = None with { Behavior = cast.BehaviorKey };
        return cast.Parameters switch
        {
            AreaSlamParameters p => view with
            {
                IgnoreFrontalArmor = p.IgnoreFrontalArmor,
                StaggerSeconds = p.StaggerSeconds > 0f ? p.StaggerSeconds : null,
            },
            LineFissureParameters p => view with { IgnoreFrontalArmor = p.IgnoreFrontalArmor, ConductsZoneTag = p.ConductsZoneTag, SlowRatio = p.SlowRatio > 0f ? p.SlowRatio : null },
            SelfShieldParameters p => view with { ShieldAmount = p.ShieldAmount },
            ProjectileParameters p => view with { GuaranteedCritWhenUndetected = p.GuaranteedCritWhenUndetected },
            DashStrikeParameters p => view with { GuaranteedCritWhenUndetected = p.GuaranteedCritWhenUndetected },
            GroundZoneParameters p => view with { SlowRatio = p.SlowRatio, ZoneTag = p.ZoneTag },
            _ => view,
        };
    }

    /// <summary>The view of a passive or modifier skill: identity multipliers stay hidden; a modifier keeps its targets.</summary>
    public static SkillEffectInfo From(PassiveSkillEffect passive) => None with
    {
        TargetSkillIds = passive.TargetSkillIds,
        BonusDamageMult = passive.DamageMult,
        BonusAreaMult = passive.AreaMult,
        BonusRangeMult = passive.RangeMult,
        BonusDurationMult = passive.DurationMult,
        BonusShieldMult = passive.ShieldMult,
        SapCostMult = passive.SapCostMult,
        CooldownMult = passive.CooldownMult,
        BonusDashRangeMeters = passive.BonusDashRangeMeters,
        BonusStealthCritMult = passive.BonusStealthCritMult,
        AttackSpeedBonus = passive.AttackSpeedBonus,
    };
}

/// <summary>
/// <see cref="SkillEffectInfo"/> of every skill, projected once per session from the loaded
/// <see cref="SkillEffectCatalog"/>, so the Raízes do Caminho and the Totem never build them while drawing.
/// </summary>
public sealed class SkillEffectViews
{
    private readonly Dictionary<string, SkillEffectInfo> _views = new(StringComparer.Ordinal);

    public SkillEffectViews(SkillEffectCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        foreach (var (skillId, cast) in catalog.Active)
            _views[skillId] = SkillEffectInfo.From(cast);
        foreach (var (skillId, passive) in catalog.Passives)
            _views[skillId] = SkillEffectInfo.From(passive);
    }

    public SkillEffectInfo Get(string skillId) => _views.TryGetValue(skillId, out var view) ? view : SkillEffectInfo.None;
}
