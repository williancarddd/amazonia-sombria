using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Client.Presentation.Vfx.Profiles;

/// <summary>
/// Single catalog of per-skill VFX profiles (§8.26, D16/D35/I-12). Resolves <c>skillId → effect_json.vfx_profile →
/// SkillVfxProfile</c> once at session load so runtime lookups are O(1) with zero JSON parsing in the game loop (§8.5).
/// </summary>
public sealed class SkillVfxProfileCatalog
{
    private const string VfxProfileJsonKey = "vfx_profile";

    public static IReadOnlyDictionary<string, SkillVfxProfile> Definitions { get; } = BuildDefinitions();

    private readonly Dictionary<string, SkillVfxProfile> _bySkillId = new(StringComparer.Ordinal);

    public SkillVfxProfileCatalog(GameDataSet? data, ILog? log = null)
    {
        if (data is null)
            return;

        foreach (var skill in data.Skills.Values)
        {
            string? profileId = TryReadProfileId(skill.EffectJson);
            if (string.IsNullOrWhiteSpace(profileId))
                continue;

            if (Definitions.TryGetValue(profileId, out var profile))
            {
                _bySkillId[skill.Id] = profile;
            }
            else
            {
                log?.Warn("Vfx", $"Skill '{skill.Id}' declares unknown vfx_profile '{profileId}'; falling back to element palette.");
            }
        }
    }

    public bool TryResolveForSkill(string? skillId, out SkillVfxProfile profile)
    {
        if (!string.IsNullOrEmpty(skillId) && _bySkillId.TryGetValue(skillId, out profile!))
            return true;

        profile = default!;
        return false;
    }

    public static string? TryReadProfileId(string? effectJson)
    {
        if (string.IsNullOrWhiteSpace(effectJson))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(effectJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(VfxProfileJsonKey, out var prop)
                && prop.ValueKind == JsonValueKind.String)
            {
                string? value = prop.GetString();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }
        catch (JsonException)
        {
            // Strict validation is handled by SkillEffectCatalog at load.
        }

        return null;
    }

    private static Dictionary<string, SkillVfxProfile> BuildDefinitions()
    {
        var map = new Dictionary<string, SkillVfxProfile>(StringComparer.Ordinal);
        IEnumerable<SkillVfxProfile> all = StoneSkillVfxProfiles.All
            .Concat(SeasonsSkillVfxProfiles.All)
            .Concat(FloraSkillVfxProfiles.All)
            .Concat(DeadSkillVfxProfiles.All)
            .Concat(AnimalsSkillVfxProfiles.All);

        foreach (var profile in all)
            map.Add(profile.Id, profile);

        return map;
    }
}
