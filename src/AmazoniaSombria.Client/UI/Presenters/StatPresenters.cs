using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Client.UI.Presenters;

/// <summary>Colour family of a stat line; screens map it to their palette.</summary>
public enum StatTone
{
    Damage,
    Time,
    Reach,
    Bonus,
    /// <summary>A change that makes the skill worse (the drawback of a Grau 14 apex, V61): never drawn as a bonus.</summary>
    Penalty,
    Highlight,
    Attack,
    Defense,
    Strength,
    Dexterity,
    Vitality,
    Spirit,
}

/// <summary>One displayable stat: formatted value (may be empty for flags), its <c>pt-BR.json</c> label key and tone.</summary>
public readonly record struct StatLine(string ValueText, string LabelKey, StatTone Tone);

/// <summary>One equipment bonus with its delta against the worn item of the same slot (null without a comparison).</summary>
public readonly record struct ItemStatLine(string ValueText, string LabelKey, StatTone Tone, bool IsZero, float? Delta);

/// <summary>
/// The one source of equipment stat lines, used by every item tooltip (Bornal, Cabana de Troca, Totem), so the same
/// bonus always reads the same way ("+2 Força") wherever it is shown.
/// </summary>
public static class ItemStatsPresenter
{
    private const float Epsilon = 0.01f;

    public static void Collect(
        ItemDefinition item,
        bool broken,
        ItemDefinition? compared,
        bool comparedBroken,
        List<ItemStatLine> into)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (!string.Equals(item.ItemType, "equipment", StringComparison.OrdinalIgnoreCase))
            return;

        Add(into, "ui.stat.attack", StatTone.Attack, item.BonusAttackPower, compared?.BonusAttackPower ?? 0f, broken, compared is not null, comparedBroken);
        AddPercent(into, "ui.stat.attack_speed", StatTone.Dexterity,
            WeaponCombatProfile.ReadAttackSpeedBonus(item) * 100f,
            WeaponCombatProfile.ReadAttackSpeedBonus(compared) * 100f,
            broken, compared is not null, comparedBroken);
        Add(into, "ui.stat.defense", StatTone.Defense, item.BonusDefense, compared?.BonusDefense ?? 0f, broken, compared is not null, comparedBroken);
        Add(into, "ui.attr.strength", StatTone.Strength, item.BonusStrength, compared?.BonusStrength ?? 0f, broken, compared is not null, comparedBroken);
        Add(into, "ui.attr.dexterity", StatTone.Dexterity, item.BonusDexterity, compared?.BonusDexterity ?? 0f, broken, compared is not null, comparedBroken);
        Add(into, "ui.attr.vitality", StatTone.Vitality, item.BonusVitality, compared?.BonusVitality ?? 0f, broken, compared is not null, comparedBroken);
        Add(into, "ui.attr.spirit", StatTone.Spirit, item.BonusSpirit, compared?.BonusSpirit ?? 0f, broken, compared is not null, comparedBroken);
    }

    private static void Add(
        List<ItemStatLine> into,
        string labelKey,
        StatTone tone,
        float value,
        float comparedValue,
        bool broken,
        bool hasComparison,
        bool comparedBroken)
    {
        if (MathF.Abs(value) < Epsilon && MathF.Abs(comparedValue) < Epsilon)
            return;

        // A broken piece gives nothing (R-11), so the comparison uses what each piece really grants.
        float effective = broken ? 0f : value;
        float effectiveCompared = comparedBroken ? 0f : comparedValue;
        float? delta = null;
        if (hasComparison && MathF.Abs(effective - effectiveCompared) >= Epsilon)
            delta = effective - effectiveCompared;

        // A penalty reads as one ("-3"); only a bonus of exactly nothing reads as 0.
        bool zero = MathF.Abs(value) < Epsilon;
        string text = zero ? UiNumberFormat.Integer(0) : UiNumberFormat.Signed(value);
        into.Add(new ItemStatLine(text, labelKey, tone, zero, delta));
    }

    private static void AddPercent(
        List<ItemStatLine> into,
        string labelKey,
        StatTone tone,
        float percentValue,
        float comparedPercentValue,
        bool broken,
        bool hasComparison,
        bool comparedBroken)
    {
        if (MathF.Abs(percentValue) < Epsilon && MathF.Abs(comparedPercentValue) < Epsilon)
            return;

        float effective = broken ? 0f : percentValue;
        float effectiveCompared = comparedBroken ? 0f : comparedPercentValue;
        float? delta = null;
        if (hasComparison && MathF.Abs(effective - effectiveCompared) >= Epsilon)
            delta = effective - effectiveCompared;

        bool zero = MathF.Abs(percentValue) < Epsilon;
        string text = zero ? "0%" : $"{UiNumberFormat.Signed(MathF.Round(percentValue))}%";
        into.Add(new ItemStatLine(text, labelKey, tone, zero, delta));
    }
}

/// <summary>
/// The one source of skill stat lines, used by the Raízes do Caminho tooltip and the Totem dossier tooltip. A passive or
/// modifier change that makes skills worse (an apex drawback) gets <see cref="StatTone.Penalty"/>.
/// </summary>
public static class SkillStatsPresenter
{
    public static void Collect(
        SkillDefinition skill,
        SkillEffectInfo effect,
        bool isActive,
        UiNumberFormat format,
        List<StatLine> into,
        float? estimatedDamage = null)
    {
        ArgumentNullException.ThrowIfNull(skill);
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();

        if (isActive)
        {
            if (skill.BaseDamage > 0f)
                into.Add(new StatLine(UiNumberFormat.Whole(skill.BaseDamage), "ui.skill.stat_damage", StatTone.Damage));
            if (estimatedDamage is > 0f and var est)
                into.Add(new StatLine(UiNumberFormat.Whole(est), "ui.skill.stat_estimated_damage", StatTone.Highlight));
            if (skill.CooldownSeconds > 0f)
                into.Add(new StatLine(format.Seconds(skill.CooldownSeconds), "ui.skill.stat_cooldown", StatTone.Time));
            if (skill.RangeMeters > 0f)
                into.Add(new StatLine(format.Meters(skill.RangeMeters), "ui.skill.stat_range", StatTone.Reach));
            if (skill.AreaRadiusMeters > 0f)
                into.Add(new StatLine(format.Meters(skill.AreaRadiusMeters), "ui.skill.stat_area", StatTone.Reach));
            if (skill.DurationSeconds > 0f)
                into.Add(new StatLine(format.Seconds(skill.DurationSeconds), "ui.skill.stat_duration", StatTone.Time));
            if (effect.ShieldAmount is > 0f and var shield)
                into.Add(new StatLine(UiNumberFormat.Whole(shield), "ui.skill.stat_shield", StatTone.Bonus));
            if (effect.SlowRatio is > 0f and var slow)
                into.Add(new StatLine(format.SignedPercent(-(int)MathF.Round(slow * 100f)), "ui.skill.stat_slow", StatTone.Time));
            if (effect.StaggerSeconds is > 0f and var stagger)
                into.Add(new StatLine(format.Seconds(stagger), "ui.skill.stat_stagger", StatTone.Highlight));
            if (string.Equals(effect.ConductsZoneTag, "wet", StringComparison.OrdinalIgnoreCase))
                into.Add(new StatLine(string.Empty, "ui.skill.stat_conducts_wet", StatTone.Highlight));
            if (effect.IgnoreFrontalArmor)
                into.Add(new StatLine(string.Empty, "ui.skill.stat_armor_pierce", StatTone.Highlight));
            if (effect.GuaranteedCritWhenUndetected)
                into.Add(new StatLine(string.Empty, "ui.skill.stat_stealth_crit", StatTone.Highlight));
            return;
        }

        // Higher is better for these: a multiplier below 1 is a penalty.
        AddMultiplier(into, format, effect.BonusDamageMult, "ui.skill.passive_damage", StatTone.Bonus, higherIsBetter: true);
        AddMultiplier(into, format, effect.BonusAreaMult, "ui.skill.passive_area", StatTone.Bonus, higherIsBetter: true);
        AddMultiplier(into, format, effect.BonusRangeMult, "ui.skill.passive_range", StatTone.Bonus, higherIsBetter: true);
        AddMultiplier(into, format, effect.BonusDurationMult, "ui.skill.passive_duration", StatTone.Bonus, higherIsBetter: true);
        AddMultiplier(into, format, effect.BonusShieldMult, "ui.skill.passive_shield", StatTone.Bonus, higherIsBetter: true);
        // Lower is better for cost and cooldown: a multiplier above 1 is a penalty.
        AddMultiplier(into, format, effect.SapCostMult, "ui.skill.passive_sap_cost", StatTone.Time, higherIsBetter: false);
        AddMultiplier(into, format, effect.CooldownMult, "ui.skill.passive_cooldown", StatTone.Time, higherIsBetter: false);
        if (effect.BonusDashRangeMeters is { } dash && MathF.Abs(dash) > 0.01f)
            into.Add(new StatLine((dash >= 0f ? "+" : string.Empty) + format.Meters(dash), "ui.skill.passive_dash", StatTone.Bonus));
        if (effect.BonusStealthCritMult is { } crit && MathF.Abs(crit) > 0.01f)
            into.Add(new StatLine(format.SignedPercent((int)MathF.Round(crit * 100f)), "ui.skill.passive_stealth_crit", StatTone.Bonus));
        if (effect.AttackSpeedBonus is { } atkSpd && MathF.Abs(atkSpd) > 0.005f)
            into.Add(new StatLine(format.SignedPercent((int)MathF.Round(atkSpd * 100f)), "ui.stat.attack_speed", StatTone.Bonus));
    }

    private static void AddMultiplier(
        List<StatLine> into,
        UiNumberFormat format,
        float? multiplier,
        string labelKey,
        StatTone gainTone,
        bool higherIsBetter)
    {
        if (multiplier is not { } m || MathF.Abs(m - 1f) < 0.005f)
            return;
        bool penalty = higherIsBetter ? m < 1f : m > 1f;
        into.Add(new StatLine(format.SignedPercent((int)MathF.Round((m - 1f) * 100f)), labelKey, penalty ? StatTone.Penalty : gainTone));
    }
}
