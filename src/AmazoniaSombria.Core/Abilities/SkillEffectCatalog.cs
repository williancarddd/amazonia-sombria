using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Abilities;

/// <summary>An active skill bound to its archetype and its typed, validated parameters.</summary>
public sealed record AbilityCastDefinition(
    SkillDefinition Skill,
    IAbilityBehavior Behavior,
    IAbilityParameters Parameters,
    string? VfxProfile = null)
{
    public string BehaviorKey => Behavior.Key;
}

/// <summary>
/// Every <c>skills.effect_json</c> parsed once at load into typed records (§8.5: never parsed in the game loop).
/// Active skills resolve to an <see cref="AbilityCastDefinition"/>, passive/modifier skills to a
/// <see cref="PassiveSkillEffect"/>. A modifier must name its <c>target_skill_ids</c> (existing active skills); a
/// passive must not (V61 package A). An invalid row throws in <see cref="ContentValidationMode.Strict"/>
/// (DEBUG, content tests) or is logged and disabled in <see cref="ContentValidationMode.Lenient"/> (Release).
/// </summary>
public sealed class SkillEffectCatalog
{
    public const string ActiveKind = "active";
    public const string PassiveKind = "passive";
    public const string ModifierKind = "modifier";
    private const string BehaviorKey = "behavior";
    private const string VfxProfileKey = "vfx_profile";
    private const string TargetSkillIdsKey = "target_skill_ids";

    private readonly Dictionary<string, AbilityCastDefinition> _active = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PassiveSkillEffect> _passives = new(StringComparer.Ordinal);
    private readonly List<string> _disabled = new();

    private SkillEffectCatalog()
    {
    }

    /// <summary>Strict in DEBUG builds, lenient in Release (V36).</summary>
    public static ContentValidationMode DefaultMode =>
#if DEBUG
        ContentValidationMode.Strict;
#else
        ContentValidationMode.Lenient;
#endif

    public IReadOnlyDictionary<string, AbilityCastDefinition> Active => _active;
    public IReadOnlyDictionary<string, PassiveSkillEffect> Passives => _passives;

    /// <summary>Skills rejected in lenient mode (always empty in strict mode, which throws instead).</summary>
    public IReadOnlyList<string> DisabledSkillIds => _disabled;

    public static SkillEffectCatalog Build(GameDataSet data, AbilityRegistry registry, ContentValidationMode mode, ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(registry);

        var catalog = new SkillEffectCatalog();
        foreach (var skill in data.Skills.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            try
            {
                catalog.Add(skill, registry, data);
            }
            catch (ContentValidationException ex) when (mode == ContentValidationMode.Lenient)
            {
                catalog._disabled.Add(skill.Id);
                log?.Error("Ability", $"Skill '{skill.Id}' was disabled: {ex.Message}");
            }
        }

        return catalog;
    }

    public bool TryGetActive(string skillId, out AbilityCastDefinition definition) =>
        _active.TryGetValue(skillId, out definition!);

    public bool TryGetPassive(string skillId, out PassiveSkillEffect effect) =>
        _passives.TryGetValue(skillId, out effect);

    private void Add(SkillDefinition skill, AbilityRegistry registry, GameDataSet data)
    {
        using var json = EffectJsonReader.Open(skill.Id, skill.EffectJson);
        if (string.Equals(skill.SkillKind, ActiveKind, StringComparison.Ordinal))
        {
            string key = json.RequireString(BehaviorKey);
            if (!registry.TryGet(key, out var behavior))
                throw json.Error($"unknown behavior '{key}'.");

            var parameters = behavior.Parse(skill, json);
            string? vfxProfile = json.OptionalString(VfxProfileKey);
            json.RejectUnknownKeys();
            _active.Add(skill.Id, new AbilityCastDefinition(skill, behavior, parameters, vfxProfile));
            return;
        }

        if (string.Equals(skill.SkillKind, PassiveKind, StringComparison.Ordinal))
        {
            if (json.Has(TargetSkillIdsKey))
                throw json.Error($"'{TargetSkillIdsKey}' is only allowed on modifier skills (a passive is global).");

            var effect = PassiveSkillEffect.Read(json);
            json.RejectUnknownKeys();
            _passives.Add(skill.Id, effect);
            return;
        }

        if (string.Equals(skill.SkillKind, ModifierKind, StringComparison.Ordinal))
        {
            string[] targets = json.RequireStringArray(TargetSkillIdsKey);
            foreach (string target in targets)
            {
                if (!data.Skills.TryGetValue(target, out var targetSkill))
                    throw json.Error($"'{TargetSkillIdsKey}' names unknown skill '{target}'.");
                if (!string.Equals(targetSkill.SkillKind, ActiveKind, StringComparison.Ordinal))
                    throw json.Error($"'{TargetSkillIdsKey}' names '{target}', which is not an active skill.");
            }

            var effect = PassiveSkillEffect.Read(json) with { TargetSkillIds = targets };
            json.RejectUnknownKeys();
            _passives.Add(skill.Id, effect);
            return;
        }

        throw json.Error($"unknown skill_kind '{skill.SkillKind}'.");
    }
}
