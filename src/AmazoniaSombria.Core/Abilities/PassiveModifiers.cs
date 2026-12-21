using AmazoniaSombria.Core.Actors;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>
/// Aggregated multipliers and bonuses that apply to one skill being cast or previewed: every unlocked passive (tree
/// passives, same-element village masteries: global) times every unlocked modifier that targets that skill (V61
/// package A). Built from the typed <see cref="SkillEffectCatalog"/>, so no JSON is read while playing.
/// </summary>
public readonly record struct PassiveModifiers(
    float SapCostMult,
    float CooldownMult,
    float DamageMult,
    float RangeMult,
    float AreaMult,
    float DurationMult,
    float ShieldMult,
    float BonusDashRangeMeters,
    float BonusStealthCritMult,
    float AttackSpeedBonus = 0f)
{
    public static PassiveModifiers Identity => new(1f, 1f, 1f, 1f, 1f, 1f, 1f, 0f, 0f, 0f);

    /// <param name="skillId">The skill being cast or previewed: modifiers that do not target it are skipped.</param>
    public static PassiveModifiers Compute(Actor actor, SkillEffectCatalog catalog, string skillId)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(skillId);
        if (actor.Abilities is null || actor.Abilities.UnlockedSkills.Count == 0)
            return Identity;

        return Compute(actor.Abilities.UnlockedSkills, catalog, skillId);
    }

    /// <summary>Aggregates passive/modifier effects for a set of unlocked skill IDs.</summary>
    public static PassiveModifiers Compute(IReadOnlyCollection<string> unlockedSkills, SkillEffectCatalog catalog, string skillId)
    {
        ArgumentNullException.ThrowIfNull(unlockedSkills);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(skillId);
        if (unlockedSkills.Count == 0)
            return Identity;

        float sapCost = 1f;
        float cooldown = 1f;
        float damage = 1f;
        float range = 1f;
        float area = 1f;
        float duration = 1f;
        float shield = 1f;
        float bonusDash = 0f;
        float bonusStealthCrit = 0f;
        float attackSpeedBonus = 0f;

        foreach (string unlockedId in unlockedSkills)
        {
            if (!catalog.TryGetPassive(unlockedId, out var effect) || !effect.AppliesTo(skillId))
                continue;

            sapCost *= effect.SapCostMult;
            cooldown *= effect.CooldownMult;
            damage *= effect.DamageMult;
            range *= effect.RangeMult;
            area *= effect.AreaMult;
            duration *= effect.DurationMult;
            shield *= effect.ShieldMult;
            bonusDash += effect.BonusDashRangeMeters;
            bonusStealthCrit += effect.BonusStealthCritMult;
            attackSpeedBonus += effect.AttackSpeedBonus;
        }

        return new PassiveModifiers(sapCost, cooldown, damage, range, area, duration, shield, bonusDash, bonusStealthCrit, attackSpeedBonus);
    }
}
