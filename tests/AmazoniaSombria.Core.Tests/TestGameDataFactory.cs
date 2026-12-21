using System.Globalization;
using System.Text.RegularExpressions;
using AmazoniaSombria.Core.Definitions;

namespace AmazoniaSombria.Core.Tests;

/// <summary>
/// Core test dataset (R1-20). Classes, items, skills, tree nodes, shops and difficulties use the official English ids
/// and the rows of <c>data/seed</c>; every <c>balance_constants</c> row is read from
/// <c>data/seed/004_balance_constants.sql</c>, so a seed edit or formula regression shows up in Core.Tests.
/// Zones, campfires, NPCs, missions, dialogues and enemies are small synthetic fixtures for the systems that use them.
/// </summary>
internal static class TestGameDataFactory
{
    private static readonly Lazy<BalanceConstantDefinition[]> SeedConstants = new(LoadSeedBalanceConstants);

    public static DifficultyPresetDefinition StandardDifficulty =>
        new("normal", "Normal", 1.0f, 1.0f, 1.0f, 1.0f, 0.25f);

    public static DifficultyPresetDefinition DarkDifficulty =>
        new("hard", "Difícil", 1.35f, 1.35f, 0.90f, 0.95f, 0.35f);

    /// <summary>The seed rows of <c>balance_constants</c>, exactly as the content database gets them.</summary>
    public static IReadOnlyList<BalanceConstantDefinition> BalanceConstants => SeedConstants.Value;

    public static float Constant(string id) => SeedConstants.Value.Single(c => c.Id == id).Value;

    public static GameDataSet CreateDefault() => Create(SeedConstants.Value, Skills);

    /// <summary>Builds the dataset with replaced constants and/or skills (other tables unchanged).</summary>
    public static GameDataSet Create(
        IEnumerable<BalanceConstantDefinition> constants,
        IEnumerable<SkillDefinition> skills) =>
        new(
            Elements,
            Classes,
            Zones,
            Campfires,
            [StandardDifficulty, DarkDifficulty],
            Levels,
            constants,
            Items,
            skills,
            TreeNodes,
            Npcs,
            Missions,
            Dialogues,
            Shops,
            Enemies);

    /// <summary>Default dataset with the given constants overridden (by id).</summary>
    public static GameDataSet WithConstants(params (string Id, float Value)[] overrides)
    {
        var map = overrides.ToDictionary(o => o.Id, o => o.Value, StringComparer.Ordinal);
        var constants = SeedConstants.Value
            .Select(c => map.TryGetValue(c.Id, out float v) ? c with { Value = v } : c)
            .ToArray();
        return Create(constants, Skills);
    }

    /// <summary>Default dataset with the given constants removed, to prove a reader fails fast on a missing row.</summary>
    public static GameDataSet WithoutConstants(params string[] ids) =>
        Create(SeedConstants.Value.Where(c => !ids.Contains(c.Id, StringComparer.Ordinal)), Skills);

    /// <summary>Default dataset plus extra skills.</summary>
    public static GameDataSet WithExtraSkills(params SkillDefinition[] extra) =>
        Create(SeedConstants.Value, Skills.Concat(extra));

    /// <summary>Crit chance forced to zero so damage assertions are exact.</summary>
    public static GameDataSet CreateNoCrit() =>
        WithConstants((BalanceKeys.CritBase, 0f), (BalanceKeys.CritPerDexterity, 0f));

    private static ElementDefinition[] Elements =>
    [
        new("stone", "Pedra", "Força telúrica da serra.", "#8B6A3E", null),
        new("seasons", "Estações", "Cheia, vazante e tormenta.", "#3E7FA8", null),
        new("dead", "Mortos", "Cinza, véu e sussurro.", "#6E6A78", null),
    ];

    // Mirrors 006_classes.sql. The Estações path is disabled here only so R-1 can test a disabled class.
    private static ClassDefinition[] Classes =>
    [
        new("stone_warden", "stone", "aoe_damage", "Caminho da Pedra", "Quebro o chão sob vários inimigos de uma vez.",
            120, 60, 10, 4, 8, 4, "itauba_club", "stone_ochre", 1.0f, 0.0f, 0.0f, 0.0f, true),
        new("ash_stalker", "dead", "stealth", "Caminho dos Mortos", "Desapareço na cinza e finalizo pelas costas.",
            95, 70, 5, 10, 5, 6, "obsidian_blade", "dead_ash", 0.0f, 1.0f, 0.0f, 0.0f, true),
        new("season_shaman", "seasons", "control", "Caminho das Estações", "Dobro chuva, vento e névoa para ditar o ritmo da luta.",
            95, 90, 4, 6, 6, 10, "storm_staff", "seasons_blue", 0.0f, 0.0f, 0.0f, 1.0f, false),
    ];

    // Mirrors 008_items.sql.
    private static ItemDefinition[] Items =>
    [
        new("dragonblood_extract", "Extrato de Sangue-de-Dragão", "Seiva rubra que restaura Vitalidade aos poucos em 3 segundos.",
            "consumable", null, "common", 5, 18, 6, 0, 45f, 0f, 3f, 0, 0, 0, 0, 0f, 0f, "{}", null),
        new("guarana_broth", "Caldo de Guaraná", "Infusão amarga que restaura Seiva aos poucos em 3 segundos.",
            "consumable", null, "common", 5, 20, 7, 0, 0f, 35f, 3f, 0, 0, 0, 0, 0f, 0f, "{}", null),
        new("repair_scroll", "Pergaminho de Benzedura", "Resina e reza antiga que restaura a durabilidade total de um equipamento.",
            "repair", null, "common", 5, 35, 12, 0, 0f, 0f, 0f, 0, 0, 0, 0, 0f, 0f, "{}", null),
        new("itauba_club", "Bordoana de Itaúba", "Madeira pesada e escura feita para abrir fendas no solo.",
            "equipment", "weapon", "common", 1, 45, 18, 100, 0f, 0f, 0f, 2, 0, 1, 0, 8f, 0f,
            """{"vfx_profile":"heavy_club","hit_weight":"heavy"}""", null, RequiredClassId: "stone_warden", CombatRange: "melee"),
        new("obsidian_blade", "Lâmina de Obsidiana", "Fio negro silencioso moldado para golpes pelas costas.",
            "equipment", "weapon", "common", 1, 45, 18, 100, 0f, 0f, 0f, 1, 2, 0, 0, 8f, 0f,
            """{"vfx_profile":"obsidian_blade","hit_weight":"light"}""", null, RequiredClassId: "ash_stalker", CombatRange: "melee"),
        new("storm_staff", "Cajado de Tormenta", "Galho retorcido por raio que canaliza vento e enxurrada.",
            "equipment", "weapon", "common", 1, 45, 18, 100, 0f, 0f, 0f, 0, 0, 0, 3, 7f, 0f,
            """{"vfx_profile":"storm_bolt","hit_weight":"medium","projectile_speed_key":"ranged_staff_speed_mps","projectile_range_key":"ranged_staff_range_m"}""",
            null, RequiredClassId: "season_shaman", CombatRange: "ranged"),
        new("basalt_maul", "Malho de Basalto", "Arma forjada nas serras da Pedreira das Águas.",
            "equipment", "weapon", "rare", 1, 120, 48, 120, 0f, 0f, 0f, 4, 0, 2, 0, 16f, 2f,
            """{"vfx_profile":"basalt_maul","hit_weight":"heavy"}""", null, RequiredClassId: "stone_warden", CombatRange: "melee"),
        new("fiber_cloak", "Manto de Fibra", "Tecido de entrecasca leve que protege sem travar os passos.",
            "equipment", "outfit", "common", 1, 55, 22, 100, 0f, 0f, 0f, 0, 1, 2, 0, 0f, 8f, "{}", null),
        new("samauma_seed", "Semente de Samaúma", "Relíquia antiga que amplia a reserva de Seiva e Vitalidade.",
            "equipment", "talisman", "rare", 1, 140, 55, 100, 0f, 0f, 0f, 1, 1, 3, 3, 3f, 8f, "{}", null),
        new("bone_vine_amulet", "Amuleto de Osso-e-Cipó", "Símbolo entregue pelo Ancião Kauê a quem aprende na Clareira.",
            "quest", null, "common", 1, 0, 0, 0, 0f, 0f, 0f, 0, 0, 0, 0, 0f, 0f, "{}", null),
    ];

    private static SkillDefinition Skill(string id, string element, string name, string kind, string source,
        float sap, float cooldown, float damage, float range, float area, float duration, string json) =>
        new(id, element, name, "", kind, source, sap, cooldown, damage, range, area, duration, json, null, null, null);

    // Mirrors 009_skills.sql (same numbers and effect_json).
    internal static SkillDefinition[] Skills =>
    [
        Skill("vine_whip", "flora", "Chicote de Cipó", "active", "skill_tree", 18f, 5f, 34f, 6.5f, 0f, 2f,
            """{"behavior":"line_fissure","slow_ratio":0.80,"windup_s":0.14,"active_s":0.10,"recovery_s":0.22,"half_width_m":1.0,"knockback_m":1.5,"ignore_frontal_armor":true}"""),
        Skill("basalt_stomp", "stone", "Pisada de Basalto", "active", "skill_tree", 14f, 3.5f, 26f, 4.5f, 3.2f, 0f,
            """{"behavior":"area_slam","windup_s":0.22,"active_s":0.10,"recovery_s":0.32,"knockback_m":2.4,"stagger_s":0.5,"ignore_frontal_armor":true}"""),
        Skill("ridge_fissure", "stone", "Fenda da Serra", "active", "skill_tree", 18f, 5f, 34f, 6.5f, 0f, 0f,
            """{"behavior":"line_fissure","windup_s":0.20,"active_s":0.12,"recovery_s":0.30,"half_width_m":1.2,"knockback_m":1.5,"ignore_frontal_armor":true}"""),
        Skill("rock_shell", "stone", "Casca de Rocha", "active", "skill_tree", 16f, 8f, 0f, 0f, 0f, 5f,
            """{"behavior":"self_shield","windup_s":0.10,"active_s":0.05,"recovery_s":0.15,"shield_amount":45.0}"""),
        Skill("slab_rain", "stone", "Chuva de Laje", "active", "skill_tree", 22f, 7f, 42f, 6.5f, 4.2f, 0f,
            """{"behavior":"area_slam","windup_s":0.28,"active_s":0.12,"recovery_s":0.35,"knockback_m":3.0,"stagger_s":0.7,"ignore_frontal_armor":true}"""),
        Skill("seismic_rupture", "stone", "Ruptura Sísmica", "active", "skill_tree", 24f, 8.5f, 48f, 8f, 0f, 0f,
            """{"behavior":"line_fissure","windup_s":0.24,"active_s":0.12,"recovery_s":0.35,"half_width_m":1.5,"knockback_m":1.5,"ignore_frontal_armor":true}"""),
        // Pedra, even Graus 6..14 (V61).
        Skill("deep_stomp", "stone", "Pisada Funda", "modifier", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"target_skill_ids":["basalt_stomp"],"bonus_area_mult":1.15}"""),
        Skill("crushing_stomp", "stone", "Pisada Esmagadora", "modifier", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"target_skill_ids":["basalt_stomp"],"bonus_damage_mult":1.15}"""),
        Skill("shard_burst", "stone", "Estouro de Estilhaços", "active", "skill_tree", 20f, 7f, 36f, 0f, 3.6f, 0f,
            """{"behavior":"area_slam","windup_s":0.20,"active_s":0.10,"recovery_s":0.32,"knockback_m":3.0,"stagger_s":0.4,"ignore_frontal_armor":true}"""),
        Skill("living_basalt", "stone", "Basalto Vivo", "passive", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_damage_mult":1.08}"""),
        Skill("thick_vein", "stone", "Veio Grosso", "modifier", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"target_skill_ids":["ridge_fissure","rock_shell"],"bonus_area_mult":1.20,"bonus_shield_mult":1.20}"""),
        Skill("quick_vein", "stone", "Veio Ligeiro", "modifier", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"target_skill_ids":["ridge_fissure","rock_shell"],"cooldown_mult":0.80}"""),
        Skill("patient_rock", "stone", "Rocha Paciente", "passive", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"sap_cost_mult":0.92}"""),
        Skill("landslide", "stone", "Desabamento", "active", "skill_tree", 28f, 10f, 56f, 7f, 4.6f, 0f,
            """{"behavior":"area_slam","windup_s":0.34,"active_s":0.12,"recovery_s":0.40,"knockback_m":3.5,"stagger_s":0.9,"ignore_frontal_armor":true}"""),
        Skill("ridge_weight", "stone", "Peso da Serra", "passive", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_damage_mult":1.10,"bonus_area_mult":1.08,"cooldown_mult":1.10}"""),
        Skill("unyielding_ridge", "stone", "Serra Inabalável", "passive", "skill_tree", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_shield_mult":1.12,"bonus_duration_mult":1.08,"sap_cost_mult":1.10}"""),
        Skill("gift_stone_wave", "stone", "Dádiva da Pedreira", "active", "village_gift", 14f, 5.5f, 22f, 4.5f, 2.8f, 0f,
            """{"behavior":"area_slam","windup_s":0.20,"active_s":0.10,"recovery_s":0.25,"knockback_m":2.0,"stagger_s":0.4,"ignore_frontal_armor":true}"""),
        Skill("mastery_stone_heart", "stone", "Maestria do Basalto", "passive", "village_mastery", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_area_mult":1.15,"bonus_shield_mult":1.20}"""),
        Skill("flood_mire", "seasons", "Atoleiro da Cheia", "active", "skill_tree", 14f, 4.5f, 16f, 6.5f, 3.6f, 4.0f,
            """{"behavior":"ground_zone","windup_s":0.15,"active_s":0.10,"recovery_s":0.22,"slow_ratio":0.45,"zone_tag":"wet"}"""),
        Skill("storm_crack", "seasons", "Estalo de Tormenta", "active", "skill_tree", 20f, 6f, 38f, 7.5f, 0f, 0f,
            """{"behavior":"line_fissure","windup_s":0.16,"active_s":0.10,"recovery_s":0.24,"half_width_m":1.0,"knockback_m":1.5,"ignore_frontal_armor":true,"shock_s":1.05,"conducts_zone_tag":"wet"}"""),
        Skill("blinding_mist", "seasons", "Névoa Cega", "active", "skill_tree", 16f, 7.5f, 10f, 6f, 3.8f, 4.5f,
            """{"behavior":"ground_zone","windup_s":0.14,"active_s":0.10,"recovery_s":0.20,"slow_ratio":0.55}"""),
        Skill("thorn_burst", "flora", "Rajada de Espinhos", "active", "skill_tree", 12f, 2.8f, 24f, 8.5f, 0f, 0f,
            """{"behavior":"projectile","windup_s":0.10,"active_s":0.05,"recovery_s":0.16,"knockback_m":1.0}"""),
        Skill("timbo_dart", "flora", "Dardo de Timbó", "active", "skill_tree", 15f, 4.5f, 29f, 9f, 0f, 4f,
            """{"behavior":"projectile","windup_s":0.12,"active_s":0.05,"recovery_s":0.18,"knockback_m":1.0,"apply_marked":true,"apply_weakened":true}"""),
        Skill("whisper_blade", "dead", "Lâmina do Sussurro", "active", "skill_tree", 14f, 4f, 30f, 4.5f, 1.5f, 0f,
            """{"behavior":"dash_strike","windup_s":0.08,"active_s":0.12,"recovery_s":0.18,"knockback_m":2.0,"guaranteed_crit_when_undetected":true}"""),
        Skill("ash_veil", "dead", "Véu de Cinza", "active", "skill_tree", 16f, 8.5f, 0f, 0f, 0f, 3.5f,
            """{"behavior":"stealth_veil","windup_s":0.05,"active_s":0.05,"recovery_s":0.10}"""),
        Skill("grave_mark", "dead", "Marca do Túmulo", "active", "skill_tree", 12f, 6f, 0f, 7f, 0f, 6f,
            """{"behavior":"mark_target","windup_s":0.08,"active_s":0.05,"recovery_s":0.12}"""),
        Skill("gift_dead_veil", "dead", "Dádiva dos Mortos", "active", "village_gift", 15f, 9f, 0f, 0f, 0f, 2.8f,
            """{"behavior":"stealth_veil","windup_s":0.05,"active_s":0.05,"recovery_s":0.10}"""),
        Skill("mastery_dead_silence", "dead", "Maestria dos Sem-Volta", "passive", "village_mastery", 0f, 0f, 0f, 0f, 0f, 0f,
            """{"bonus_stealth_crit_mult":0.35}"""),
        Skill("jaguar_pounce", "animals", "Bote da Onça", "active", "skill_tree", 13f, 3.5f, 28f, 4.8f, 1.8f, 0f,
            """{"behavior":"dash_strike","windup_s":0.08,"active_s":0.14,"recovery_s":0.18,"knockback_m":2.0}"""),
    ];

    // Mirrors the stone_warden rows of 010_skill_tree_nodes.sql (V61: parent = root, the Grau 14 apex costs 2).
    internal static SkillTreeNodeDefinition[] TreeNodes =>
    [
        new("stone_lv1_root", "stone_warden", 1, "root", "basalt_stomp", null),
        new("stone_lv2_left", "stone_warden", 2, "left", "ridge_fissure", "stone_lv1_root"),
        new("stone_lv2_right", "stone_warden", 2, "right", "rock_shell", "stone_lv1_root"),
        new("stone_lv4_left", "stone_warden", 4, "left", "slab_rain", "stone_lv1_root"),
        new("stone_lv4_right", "stone_warden", 4, "right", "seismic_rupture", "stone_lv1_root"),
        new("stone_lv6_left", "stone_warden", 6, "left", "deep_stomp", "stone_lv1_root"),
        new("stone_lv6_right", "stone_warden", 6, "right", "crushing_stomp", "stone_lv1_root"),
        new("stone_lv8_left", "stone_warden", 8, "left", "shard_burst", "stone_lv1_root"),
        new("stone_lv8_right", "stone_warden", 8, "right", "living_basalt", "stone_lv1_root"),
        new("stone_lv10_left", "stone_warden", 10, "left", "thick_vein", "stone_lv1_root"),
        new("stone_lv10_right", "stone_warden", 10, "right", "quick_vein", "stone_lv1_root"),
        new("stone_lv12_left", "stone_warden", 12, "left", "patient_rock", "stone_lv1_root"),
        new("stone_lv12_right", "stone_warden", 12, "right", "landslide", "stone_lv1_root"),
        new("stone_lv14_left", "stone_warden", 14, "left", "ridge_weight", "stone_lv1_root", PointCost: 2),
        new("stone_lv14_right", "stone_warden", 14, "right", "unyielding_ridge", "stone_lv1_root", PointCost: 2),
    ];

    private static ZoneDefinition[] Zones =>
    [
        new("zona_vila", "Vila da Clareira", "Base segura.", "stone", 0, 1, 1.0f, false, true, null),
        new("zona_mata_densa", "Mata Densa", "Selada inicialmente.", "dead", 1, 2, 1.25f, false, false, null),
    ];

    private static CampfireDefinition[] Campfires =>
    [
        new("fogueira_vila", "zona_vila", "Fogueira da Vila", 0f, 0f, 0f, true),
        new("fogueira_trilha", "zona_mata_densa", "Fogueira da Trilha", 10f, 0f, 10f, false),
    ];

    private static NpcDefinition[] Npcs =>
    [
        new("anciao_terra", "Ancião Kuarup", "Guardião da Pedra", "elder", "zona_vila", "stone",
            "gift_stone_wave", "mastery_stone_heart", null, null, null),
        new("anciao_ar", "Anciã Yara", "Guardiã dos Mortos", "elder", "zona_mata_densa", "dead",
            "gift_dead_veil", "mastery_dead_silence", null, null, null),
    ];

    private static MissionDefinition[] Missions =>
    [
        new("m1_teste", 1, true, "A Primeira Trilha", "Fale e limpe o caminho.", "zona_vila", "anciao_terra",
            1, null, 15, 250, 40, "dragonblood_extract", null, "zona_mata_densa", null,
            [
                new MissionObjectiveDefinition("m1_obj1", "m1_teste", 1, "talk", "Falar com o Ancião", "dlg_intro", 1),
                new MissionObjectiveDefinition("m1_obj2", "m1_teste", 2, "eliminate", "Derrotar rastreadores", "rastreador", 2),
            ]),
        new("m2_teste", 2, true, "Além das Raízes", "Explore a Mata Densa.", "zona_mata_densa", "anciao_ar",
            3, null, 20, 400, 60, null, null, null, "m1_teste",
            [
                new MissionObjectiveDefinition("m2_obj1", "m2_teste", 1, "reach", "Alcançar o marco", null, 1, 12f, 8f),
            ]),
    ];

    private static DialogueDefinition[] Dialogues =>
    [
        new("dlg_intro", "m1_teste", "mission_start", "O Mestre evitou mencionar o pacto de 50 anos.",
            [
                new DialogueLineDefinition(2, "anciao_terra", "serious", "A mata escurece antes da hora.", null),
                new DialogueLineDefinition(1, "anciao_terra", "neutral", "Ouça o vento entre as raízes.", null),
            ]),
    ];

    private static ShopDefinition[] Shops =>
    [
        new("shop_jaguar_village", "zona_vila", "anciao_terra", "Cabana da Margem",
            [
                new ShopInventoryEntry("shop_jaguar_village", "dragonblood_extract", 12, null, null),
                new ShopInventoryEntry("shop_jaguar_village", "samauma_seed", null, "m1_teste", 1),
                new ShopInventoryEntry("shop_jaguar_village", "itauba_club", null, null, null),
                new ShopInventoryEntry("shop_jaguar_village", "basalt_maul", null, null, 1),
            ]),
    ];

    private static EnemyDefinition[] Enemies =>
    [
        new("rastreador", "Rastreador", "stalker", 1, false, false, 60f, 14f, 4.5f, 10f, 50, 5, 10, "{}", null),
        new("voice_echo", "O Eco da Voz", "mini_boss", 2, true, false, 400f, 26f, 4.0f, 14f, 300, 50, 80, "{}", null),
    ];

    private static LevelProgressionDefinition[] Levels =>
        Enumerable.Range(1, 15)
            .Select(lvl => new LevelProgressionDefinition(
                lvl,
                lvl == 1 ? 0 : (lvl - 1) * (lvl - 1) * 100,
                lvl == 1 ? 0 : 2,
                lvl == 1 ? 0 : 1))
            .ToArray();

    private static BalanceConstantDefinition[] LoadSeedBalanceConstants()
    {
        string path = Path.Combine(FindRepoRoot(), "data", "seed", "004_balance_constants.sql");
        var row = new Regex(@"\(\s*'(?<id>[a-z0-9_]+)'\s*,\s*(?<value>-?[0-9]+(?:\.[0-9]+)?)\s*,\s*'(?<unit>[^']*)'\s*,\s*'(?<desc>(?:[^']|'')*)'\s*\)");
        var constants = row.Matches(File.ReadAllText(path))
            .Select(m => new BalanceConstantDefinition(
                m.Groups["id"].Value,
                float.Parse(m.Groups["value"].Value, CultureInfo.InvariantCulture),
                m.Groups["unit"].Value,
                m.Groups["desc"].Value))
            .ToArray();
        if (constants.Length == 0)
            throw new InvalidDataException($"No balance constants parsed from {path}.");
        return constants;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AmazoniaSombria.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root (AmazoniaSombria.sln).");
    }
}
