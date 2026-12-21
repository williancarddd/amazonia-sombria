using System.Text.Json;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.AI;

/// <summary>
/// Combat and perception profile of one enemy, parsed from <see cref="EnemyDefinition.BehaviorJson"/> (§8.10, §8.13).
/// Required keys: <c>attack_range_m</c>, <c>windup_s</c>, <c>recover_s</c>, <c>fov_deg</c> and <c>leash_radius_m</c>.
/// Optional keys switch a feature on: <c>preferred_min_range_ratio</c> (ranged backstep), the
/// <c>frontal_armor_arc_cos</c> + <c>frontal_damage_mult</c> pair (armored front) and an own <c>light_mult</c> (m_luz);
/// absent, the feature is off. Enemy abilities (the Eco-Faminto's voice lure, a boss's knockback immunity) are entries of
/// <c>abilities</c>, parsed by the NPC ability pack (V51, V70).
/// </summary>
public readonly record struct EnemyBehaviorProfile(
    float AttackRangeMeters,
    float WindupSeconds,
    float RecoverSeconds,
    float FrontalArmorArcCos,
    float FrontalDamageMult,
    bool IsRanged,
    bool IsFastLunge,
    float FieldOfViewDegrees,
    float LeashRadiusMeters,
    float PreferredMinRangeMeters,
    float? LightMultiplier,
    PaletteTint? PaletteTint = null)
{
    /// <summary>An arc cosine of -1 with a multiplier of 1: no armored front.</summary>
    public const float NoArmorArcCos = -1f;

    /// <summary>Strict parse of one row (see <see cref="EnemyBehaviorCatalog.Parse"/>).</summary>
    public static EnemyBehaviorProfile FromDefinition(EnemyDefinition def) =>
        EnemyBehaviorCatalog.Parse(def, ContentValidationMode.Strict).Profile;

    internal static EnemyBehaviorProfile Read(EnemyDefinition def, BehaviorJsonReader json)
    {
        float attackRange = json.RequireFloat("attack_range_m", 0.1f);
        float minRangeRatio = json.OptionalFloat("preferred_min_range_ratio", 0f, 0.95f) ?? 0f;
        bool hasArmor = json.Has("frontal_armor_arc_cos") || json.Has("frontal_damage_mult");
        float armorArcCos = hasArmor ? json.RequireFloat("frontal_armor_arc_cos", -1f, 1f) : NoArmorArcCos;
        float armorMult = hasArmor ? json.RequireFloat("frontal_damage_mult", 0.05f, 1f) : 1f;
        float leash = json.RequireFloat("leash_radius_m", 0.1f);
        if (leash <= attackRange)
            throw json.Error("'leash_radius_m' must exceed 'attack_range_m'.");

        return new EnemyBehaviorProfile(
            AttackRangeMeters: attackRange,
            WindupSeconds: json.RequireFloat("windup_s", 0.01f),
            RecoverSeconds: json.RequireFloat("recover_s", 0.01f),
            FrontalArmorArcCos: armorArcCos,
            FrontalDamageMult: armorMult,
            IsRanged: string.Equals(def.Archetype, "ranged", StringComparison.OrdinalIgnoreCase),
            IsFastLunge: string.Equals(def.Archetype, "fast", StringComparison.OrdinalIgnoreCase),
            FieldOfViewDegrees: json.RequireFloat("fov_deg", 1f, 360f),
            LeashRadiusMeters: leash,
            PreferredMinRangeMeters: attackRange * minRangeRatio,
            LightMultiplier: json.OptionalFloat("light_mult", 0.1f, 1f),
            PaletteTint: json.OptionalObject("palette_tint") is { } tint
                ? new PaletteTint(tint.RequireFloat("r", 0f, 1f), tint.RequireFloat("g", 0f, 1f), tint.RequireFloat("b", 0f, 1f))
                : null);
    }
}

/// <summary>
/// Colour the enemy's sprite is multiplied by (<c>behavior_json.palette_tint</c>, 0 to 1 per channel): the palette swap of
/// an elite that reuses its archetype's spritesheet (V107).
/// </summary>
public readonly record struct PaletteTint(float R, float G, float B);

/// <summary>One enemy row parsed at load: its combat profile and, for a boss, its encounter (§8.13).</summary>
public sealed record EnemyBehavior(EnemyBehaviorProfile Profile, BossEncounterProfile? Boss);

/// <summary>
/// Every <c>enemies.behavior_json</c> parsed once into typed records (§8.5, R1-10, V36), so a broken row fails when
/// the session starts, never when the enemy first spawns. In <see cref="ContentValidationMode.Strict"/> (DEBUG,
/// content tests) an unknown key, a missing required key or an out-of-range value throws
/// <see cref="ContentValidationException"/>. In <see cref="ContentValidationMode.Lenient"/> (Release) an unknown key
/// is logged and ignored; a missing or invalid required value still throws, because an enemy cannot be simulated
/// without it and no code default may stand in for a data value.
/// </summary>
public sealed class EnemyBehaviorCatalog
{
    /// <summary>
    /// Key of the NPC ability pack (V51), parsed by its own owner: known here so the strict check does not reject it.
    /// </summary>
    public const string NpcAbilitiesKey = "abilities";

    private readonly Dictionary<string, EnemyBehavior> _rows;

    private EnemyBehaviorCatalog(Dictionary<string, EnemyBehavior> rows, IReadOnlyList<string> ignoredKeys)
    {
        _rows = rows;
        IgnoredKeys = ignoredKeys;
    }

    /// <summary>Strict in DEBUG builds, lenient in Release (V36), like <c>SkillEffectCatalog</c>.</summary>
    public static ContentValidationMode DefaultMode =>
#if DEBUG
        ContentValidationMode.Strict;
#else
        ContentValidationMode.Lenient;
#endif

    public IReadOnlyDictionary<string, EnemyBehavior> Rows => _rows;

    /// <summary>Unknown keys ignored in lenient mode, as "enemy: path" (always empty in strict mode).</summary>
    public IReadOnlyList<string> IgnoredKeys { get; }

    public static EnemyBehaviorCatalog Build(GameDataSet data, ContentValidationMode mode, ILog? log = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        var rows = new Dictionary<string, EnemyBehavior>(StringComparer.Ordinal);
        var ignored = new List<string>();
        var rowIgnored = new List<string>();
        foreach (var enemy in data.Enemies.Values.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            rowIgnored.Clear();
            rows.Add(enemy.Id, Parse(enemy, mode, rowIgnored));
            foreach (string path in rowIgnored)
            {
                ignored.Add($"{enemy.Id}: {path}");
                log?.Error("AI", $"Enemy '{enemy.Id}' has the unknown key '{path}'; it was ignored.");
            }
        }

        foreach (var (id, row) in rows)
        {
            if (row.Boss is not { } boss)
                continue;
            foreach (string addId in boss.ReinforcementIds)
            {
                if (!data.Enemies.ContainsKey(addId))
                    throw new ContentValidationException(id, $"phase adds name unknown enemy '{addId}'.");
            }
            if (boss.SucceededById is { } next && !(data.Enemies.TryGetValue(next, out var successor) && successor.IsBoss))
                throw new ContentValidationException(id, $"succeeded_by names '{next}', which is not a boss.");
            ValidateBossDialogue(data, id, "intro_dialogue_id", boss.IntroDialogueId);
            ValidateBossDialogue(data, id, "defeat_dialogue_id", boss.DefeatDialogueId);
        }

        return new EnemyBehaviorCatalog(rows, ignored.ToArray());
    }

    /// <summary>
    /// A boss scene named by a boss row must exist, be a <see cref="DialogueDefinition.BossPhaseTrigger"/> dialogue with
    /// lines, and belong to a mission whose <c>boss</c> objective targets that boss (so it plays inside its own story).
    /// </summary>
    private static void ValidateBossDialogue(GameDataSet data, string bossId, string key, string? dialogueId)
    {
        if (dialogueId is null)
            return;
        if (!data.Dialogues.TryGetValue(dialogueId, out var dialogue))
            throw new ContentValidationException(bossId, $"{key} names '{dialogueId}', which does not exist.");
        if (!dialogue.IsBossPhase)
            throw new ContentValidationException(bossId, $"{key} names '{dialogueId}', whose trigger_type is '{dialogue.TriggerType}', not '{DialogueDefinition.BossPhaseTrigger}'.");
        if (dialogue.Lines.Count == 0)
            throw new ContentValidationException(bossId, $"{key} names '{dialogueId}', which has no lines.");
        bool belongs = dialogue.MissionId is not null &&
            data.Missions.TryGetValue(dialogue.MissionId, out var mission) &&
            mission.Objectives.Any(o => string.Equals(o.ObjectiveType, "boss", StringComparison.OrdinalIgnoreCase) &&
                                        string.Equals(o.TargetId, bossId, StringComparison.Ordinal));
        if (!belongs)
            throw new ContentValidationException(bossId, $"{key} names '{dialogueId}', which is not a dialogue of the mission that fights this boss.");
    }

    /// <summary>
    /// Parses one row: the profile of every enemy plus the encounter of a boss. Unknown keys throw in strict mode and
    /// are appended to <paramref name="ignoredKeys"/> in lenient mode.
    /// </summary>
    public static EnemyBehavior Parse(EnemyDefinition enemy, ContentValidationMode mode, List<string>? ignoredKeys = null)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        var json = BehaviorJsonReader.Open(enemy.Id, enemy.BehaviorJson, out JsonDocument document);
        using (document)
        {
            var profile = EnemyBehaviorProfile.Read(enemy, json);
            var boss = enemy.IsBoss ? BossEncounterProfile.Read(enemy, json) : null;
            json.Claim(NpcAbilitiesKey);

            var unknown = new List<string>();
            json.CollectUnknownKeys(unknown);
            if (unknown.Count > 0)
            {
                if (mode == ContentValidationMode.Strict)
                    throw new ContentValidationException(enemy.Id, $"unknown key '{unknown[0]}'.");
                ignoredKeys?.AddRange(unknown);
            }

            return new EnemyBehavior(profile, boss);
        }
    }

    public EnemyBehaviorProfile ProfileOf(string enemyId) =>
        _rows.TryGetValue(enemyId, out var row)
            ? row.Profile
            : throw new KeyNotFoundException($"Enemy '{enemyId}' is not in the behavior catalog.");
}
