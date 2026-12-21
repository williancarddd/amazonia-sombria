using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Definitions;
using Microsoft.Data.Sqlite;

namespace AmazoniaSombria.Infrastructure.Sqlite;

/// <summary>
/// Read-only loader for Content/Data/game_data.db into an immutable GameDataSet.
/// Loads all 19 static content tables of docs/database_schema.sql Part 1. Every column is read by name and passed to
/// the definition by parameter name (R3-15), so a reordered SELECT cannot shift a value into the wrong field.
/// </summary>
public sealed class SqliteGameDataSource : IGameDataSource
{
    private readonly string _databasePath;

    public SqliteGameDataSource(string databasePath)
    {
        _databasePath = databasePath;
    }

    public GameDataSet Load()
    {
        if (!File.Exists(_databasePath))
            throw new FileNotFoundException($"Content database not found: {_databasePath}", _databasePath);

        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadOnly,
            // Read once at boot: a pooled connection would keep the file open (and, on Windows, locked) afterwards.
            Pooling = false,
        };

        using var conn = new SqliteConnection(csb.ToString());
        conn.Open();

        var elements = ReadElements(conn);
        var items = ReadItems(conn);
        var classes = ReadClasses(conn);
        var skills = ReadSkills(conn);
        var treeNodes = ReadSkillTreeNodes(conn);
        var zones = ReadZones(conn);
        var campfires = ReadCampfires(conn);
        var npcs = ReadNpcs(conn);
        var missions = ReadMissions(conn);
        var dialogues = ReadDialogues(conn);
        var shops = ReadShops(conn);
        var enemies = ReadEnemies(conn);
        var difficulties = ReadDifficultyPresets(conn);
        var levels = ReadLevelProgression(conn);
        var constants = ReadBalanceConstants(conn);

        return new GameDataSet(
            elements, classes, zones, campfires, difficulties, levels, constants,
            items, skills, treeNodes, npcs, missions, dialogues, shops, enemies);
    }

    /// <summary>Runs <paramref name="sql"/> and maps every row with <paramref name="map"/>.</summary>
    private static List<T> Query<T>(SqliteConnection conn, string sql, Func<SqliteRow, T> map)
    {
        var list = new List<T>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var row = new SqliteRow(reader);
        while (row.Read())
            list.Add(map(row));
        return list;
    }

    private static List<ElementDefinition> ReadElements(SqliteConnection conn) => Query(conn,
        "SELECT id, display_name, description, color_hex, emblem_asset_id FROM elements ORDER BY id",
        r => new ElementDefinition(
            Id: r.Text("id"),
            DisplayName: r.Text("display_name"),
            Description: r.Text("description"),
            ColorHex: r.Text("color_hex"),
            EmblemAssetId: r.TextOrNull("emblem_asset_id")));

    private static List<ItemDefinition> ReadItems(SqliteConnection conn) => Query(conn,
        """
        SELECT id, display_name, description, item_type, equipment_slot, rarity, max_stack,
               buy_price_amber, sell_price_amber, max_durability,
               heal_health_amount, heal_sap_amount, heal_duration_seconds,
               bonus_strength, bonus_dexterity, bonus_vitality, bonus_spirit,
               bonus_attack_power, bonus_defense, effect_json, icon_asset_id, world_sprite_asset_id,
               required_class_id, combat_range, tier
        FROM items ORDER BY id
        """,
        r => new ItemDefinition(
            Id: r.Text("id"),
            DisplayName: r.Text("display_name"),
            Description: r.Text("description"),
            ItemType: r.Text("item_type"),
            EquipmentSlot: r.TextOrNull("equipment_slot"),
            Rarity: r.Text("rarity"),
            MaxStack: r.Int("max_stack"),
            BuyPriceAmber: r.Int("buy_price_amber"),
            SellPriceAmber: r.Int("sell_price_amber"),
            MaxDurability: r.Int("max_durability"),
            HealHealthAmount: r.Real("heal_health_amount"),
            HealSapAmount: r.Real("heal_sap_amount"),
            HealDurationSeconds: r.Real("heal_duration_seconds"),
            BonusStrength: r.Int("bonus_strength"),
            BonusDexterity: r.Int("bonus_dexterity"),
            BonusVitality: r.Int("bonus_vitality"),
            BonusSpirit: r.Int("bonus_spirit"),
            BonusAttackPower: r.Real("bonus_attack_power"),
            BonusDefense: r.Real("bonus_defense"),
            EffectJson: r.Text("effect_json"),
            IconAssetId: r.TextOrNull("icon_asset_id"),
            WorldSpriteAssetId: r.TextOrNull("world_sprite_asset_id"),
            RequiredClassId: r.TextOrNull("required_class_id"),
            CombatRange: r.TextOrNull("combat_range"),
            Tier: r.IntOrNull("tier")));

    private static List<ClassDefinition> ReadClasses(SqliteConnection conn) => Query(conn,
        """
        SELECT id, element_id, role, display_name, fantasy_summary,
               base_health, base_sap, base_strength, base_dexterity, base_vitality, base_spirit,
               starting_weapon_id, palette_variant,
               power_weight_strength, power_weight_dexterity, power_weight_vitality, power_weight_spirit,
               is_enabled
        FROM classes ORDER BY id
        """,
        r => new ClassDefinition(
            Id: r.Text("id"),
            ElementId: r.Text("element_id"),
            Role: r.Text("role"),
            DisplayName: r.Text("display_name"),
            FantasySummary: r.Text("fantasy_summary"),
            BaseHealth: r.Int("base_health"),
            BaseSap: r.Int("base_sap"),
            BaseStrength: r.Int("base_strength"),
            BaseDexterity: r.Int("base_dexterity"),
            BaseVitality: r.Int("base_vitality"),
            BaseSpirit: r.Int("base_spirit"),
            StartingWeaponId: r.TextOrNull("starting_weapon_id"),
            PaletteVariant: r.Text("palette_variant"),
            PowerWeightStrength: r.Real("power_weight_strength"),
            PowerWeightDexterity: r.Real("power_weight_dexterity"),
            PowerWeightVitality: r.Real("power_weight_vitality"),
            PowerWeightSpirit: r.Real("power_weight_spirit"),
            IsEnabled: r.Flag("is_enabled")));

    private static List<SkillDefinition> ReadSkills(SqliteConnection conn) => Query(conn,
        """
        SELECT id, element_id, display_name, description, skill_kind, grant_source,
               sap_cost, cooldown_seconds, base_damage, range_meters, area_radius_meters, duration_seconds,
               effect_json, icon_asset_id, sfx_cue, vfx_asset_id
        FROM skills ORDER BY id
        """,
        r => new SkillDefinition(
            Id: r.Text("id"),
            ElementId: r.Text("element_id"),
            DisplayName: r.Text("display_name"),
            Description: r.Text("description"),
            SkillKind: r.Text("skill_kind"),
            GrantSource: r.Text("grant_source"),
            SapCost: r.Real("sap_cost"),
            CooldownSeconds: r.Real("cooldown_seconds"),
            BaseDamage: r.Real("base_damage"),
            RangeMeters: r.Real("range_meters"),
            AreaRadiusMeters: r.Real("area_radius_meters"),
            DurationSeconds: r.Real("duration_seconds"),
            EffectJson: r.Text("effect_json"),
            IconAssetId: r.TextOrNull("icon_asset_id"),
            SfxCue: r.TextOrNull("sfx_cue"),
            VfxAssetId: r.TextOrNull("vfx_asset_id")));

    private static List<SkillTreeNodeDefinition> ReadSkillTreeNodes(SqliteConnection conn) => Query(conn,
        """
        SELECT id, class_id, required_level, branch_side, skill_id, parent_node_id, point_cost
        FROM skill_tree_nodes ORDER BY class_id, required_level, branch_side
        """,
        r => new SkillTreeNodeDefinition(
            Id: r.Text("id"),
            ClassId: r.Text("class_id"),
            RequiredLevel: r.Int("required_level"),
            BranchSide: r.Text("branch_side"),
            SkillId: r.Text("skill_id"),
            ParentNodeId: r.TextOrNull("parent_node_id"),
            PointCost: r.Int("point_cost")));

    private static List<ZoneDefinition> ReadZones(SqliteConnection conn) => Query(conn,
        """
        SELECT id, display_name, description, element_id, unlock_order, enemy_tier,
               night_danger_mult, is_boss_arena, is_unlocked_initially, combat_music_cue
        FROM zones ORDER BY unlock_order
        """,
        r => new ZoneDefinition(
            Id: r.Text("id"),
            DisplayName: r.Text("display_name"),
            Description: r.Text("description"),
            ElementId: r.TextOrNull("element_id"),
            UnlockOrder: r.Int("unlock_order"),
            EnemyTier: r.Int("enemy_tier"),
            NightDangerMult: r.Real("night_danger_mult"),
            IsBossArena: r.Flag("is_boss_arena"),
            IsUnlockedInitially: r.Flag("is_unlocked_initially"),
            CombatMusicCue: r.TextOrNull("combat_music_cue")));

    private static List<CampfireDefinition> ReadCampfires(SqliteConnection conn) => Query(conn,
        "SELECT id, zone_id, display_name, world_x, world_y, world_z, allows_respec FROM campfires ORDER BY id",
        r => new CampfireDefinition(
            Id: r.Text("id"),
            ZoneId: r.Text("zone_id"),
            DisplayName: r.Text("display_name"),
            WorldX: r.RealOrNull("world_x"),
            WorldY: r.RealOrNull("world_y"),
            WorldZ: r.RealOrNull("world_z"),
            AllowsRespec: r.Flag("allows_respec")));

    private static List<NpcDefinition> ReadNpcs(SqliteConnection conn) => Query(conn,
        """
        SELECT id, display_name, title, role, zone_id, element_id,
               gift_skill_id, same_element_mastery_skill_id,
               portrait_asset_id, sprite_asset_id, voice_cue
        FROM npcs ORDER BY id
        """,
        r => new NpcDefinition(
            Id: r.Text("id"),
            DisplayName: r.Text("display_name"),
            Title: r.Text("title"),
            Role: r.Text("role"),
            ZoneId: r.TextOrNull("zone_id"),
            ElementId: r.TextOrNull("element_id"),
            GiftSkillId: r.TextOrNull("gift_skill_id"),
            SameElementMasterySkillId: r.TextOrNull("same_element_mastery_skill_id"),
            PortraitAssetId: r.TextOrNull("portrait_asset_id"),
            SpriteAssetId: r.TextOrNull("sprite_asset_id"),
            VoiceCue: r.TextOrNull("voice_cue")));

    private static List<MissionDefinition> ReadMissions(SqliteConnection conn)
    {
        var objectivesByMission = Query(conn,
            """
            SELECT id, mission_id, step_order, objective_type, display_text, target_id,
                   required_count, marker_world_x, marker_world_z, world_behavior_json
            FROM mission_objectives ORDER BY mission_id, step_order
            """,
            r => new MissionObjectiveDefinition(
                Id: r.Text("id"),
                MissionId: r.Text("mission_id"),
                StepOrder: r.Int("step_order"),
                ObjectiveType: r.Text("objective_type"),
                DisplayText: r.Text("display_text"),
                TargetId: r.TextOrNull("target_id"),
                RequiredCount: r.Int("required_count"),
                MarkerWorldX: r.RealOrNull("marker_world_x"),
                MarkerWorldZ: r.RealOrNull("marker_world_z"),
                WorldBehaviorJson: r.TextOrNull("world_behavior_json")))
            .GroupBy(o => o.MissionId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<MissionObjectiveDefinition>)g.ToArray(), StringComparer.Ordinal);

        return Query(conn,
            """
            SELECT id, sequence_order, is_main_story, display_name, summary, zone_id, giver_npc_id,
                   recommended_level, forced_time_of_day, target_duration_minutes,
                   reward_xp, reward_amber, reward_item_id, reward_skill_id, unlocks_zone_id, prerequisite_mission_id
            FROM missions ORDER BY sequence_order
            """,
            r =>
            {
                string id = r.Text("id");
                return new MissionDefinition(
                    Id: id,
                    SequenceOrder: r.Int("sequence_order"),
                    IsMainStory: r.Flag("is_main_story"),
                    DisplayName: r.Text("display_name"),
                    Summary: r.Text("summary"),
                    ZoneId: r.Text("zone_id"),
                    GiverNpcId: r.Text("giver_npc_id"),
                    RecommendedLevel: r.Int("recommended_level"),
                    ForcedTimeOfDay: r.TextOrNull("forced_time_of_day"),
                    TargetDurationMinutes: r.Int("target_duration_minutes"),
                    RewardXp: r.Int("reward_xp"),
                    RewardAmber: r.Int("reward_amber"),
                    RewardItemId: r.TextOrNull("reward_item_id"),
                    RewardSkillId: r.TextOrNull("reward_skill_id"),
                    UnlocksZoneId: r.TextOrNull("unlocks_zone_id"),
                    PrerequisiteMissionId: r.TextOrNull("prerequisite_mission_id"),
                    Objectives: objectivesByMission.TryGetValue(id, out var objectives) ? objectives : []);
            });
    }

    private static List<DialogueDefinition> ReadDialogues(SqliteConnection conn)
    {
        var linesByDialogue = Query(conn,
            """
            SELECT dialogue_id, line_order, speaker_npc_id, portrait_mood, text, voice_cue_override
            FROM dialogue_lines ORDER BY dialogue_id, line_order
            """,
            r => (DialogueId: r.Text("dialogue_id"), Line: new DialogueLineDefinition(
                LineOrder: r.Int("line_order"),
                SpeakerNpcId: r.TextOrNull("speaker_npc_id"),
                PortraitMood: r.Text("portrait_mood"),
                Text: r.Text("text"),
                VoiceCueOverride: r.TextOrNull("voice_cue_override"))))
            .GroupBy(l => l.DialogueId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DialogueLineDefinition>)g.Select(l => l.Line).ToArray(), StringComparer.Ordinal);

        return Query(conn,
            "SELECT id, mission_id, trigger_type, journal_entry_text FROM dialogues ORDER BY id",
            r =>
            {
                string id = r.Text("id");
                return new DialogueDefinition(
                    Id: id,
                    MissionId: r.TextOrNull("mission_id"),
                    TriggerType: r.Text("trigger_type"),
                    JournalEntryText: r.TextOrNull("journal_entry_text"),
                    Lines: linesByDialogue.TryGetValue(id, out var lines) ? lines : []);
            });
    }

    private static List<ShopDefinition> ReadShops(SqliteConnection conn)
    {
        var inventoryByShop = Query(conn,
            """
            SELECT shop_id, item_id, price_override, unlock_mission_id, stock_limit
            FROM shop_inventory ORDER BY shop_id, item_id
            """,
            r => new ShopInventoryEntry(
                ShopId: r.Text("shop_id"),
                ItemId: r.Text("item_id"),
                PriceOverride: r.IntOrNull("price_override"),
                UnlockMissionId: r.TextOrNull("unlock_mission_id"),
                StockLimit: r.IntOrNull("stock_limit")))
            .GroupBy(e => e.ShopId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ShopInventoryEntry>)g.ToArray(), StringComparer.Ordinal);

        return Query(conn,
            "SELECT id, zone_id, npc_id, display_name FROM shops ORDER BY id",
            r =>
            {
                string id = r.Text("id");
                return new ShopDefinition(
                    Id: id,
                    ZoneId: r.Text("zone_id"),
                    NpcId: r.Text("npc_id"),
                    DisplayName: r.Text("display_name"),
                    Inventory: inventoryByShop.TryGetValue(id, out var entries) ? entries : []);
            });
    }

    private static List<EnemyDefinition> ReadEnemies(SqliteConnection conn)
    {
        var lootByEnemy = Query(conn,
            """
            SELECT enemy_id, item_id, drop_chance, min_quantity, max_quantity
            FROM enemy_loot_tables ORDER BY enemy_id, item_id
            """,
            r => new EnemyLootEntry(
                EnemyId: r.Text("enemy_id"),
                ItemId: r.Text("item_id"),
                DropChance: r.Real("drop_chance"),
                MinQuantity: r.Int("min_quantity"),
                MaxQuantity: r.Int("max_quantity")))
            .GroupBy(e => e.EnemyId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<EnemyLootEntry>)g.ToArray(), StringComparer.Ordinal);

        return Query(conn,
            """
            SELECT id, display_name, archetype, difficulty_tier, is_boss, is_night_only,
                   max_health, attack_damage, move_speed, detection_radius,
                   xp_reward, amber_min, amber_max, behavior_json, sprite_asset_id, music_cue
            FROM enemies ORDER BY difficulty_tier, id
            """,
            r =>
            {
                string id = r.Text("id");
                return new EnemyDefinition(
                    Id: id,
                    DisplayName: r.Text("display_name"),
                    Archetype: r.Text("archetype"),
                    DifficultyTier: r.Int("difficulty_tier"),
                    IsBoss: r.Flag("is_boss"),
                    IsNightOnly: r.Flag("is_night_only"),
                    MaxHealth: r.Real("max_health"),
                    AttackDamage: r.Real("attack_damage"),
                    MoveSpeed: r.Real("move_speed"),
                    DetectionRadius: r.Real("detection_radius"),
                    XpReward: r.Int("xp_reward"),
                    AmberMin: r.Int("amber_min"),
                    AmberMax: r.Int("amber_max"),
                    BehaviorJson: r.Text("behavior_json"),
                    SpriteAssetId: r.TextOrNull("sprite_asset_id"),
                    LootTable: lootByEnemy.TryGetValue(id, out var loot) ? loot : [],
                    MusicCue: r.TextOrNull("music_cue"));
            });
    }

    private static List<DifficultyPresetDefinition> ReadDifficultyPresets(SqliteConnection conn) => Query(conn,
        """
        SELECT id, display_name, enemy_health_mult, enemy_damage_mult,
               xp_gain_mult, amber_drop_mult, death_durability_loss
        FROM difficulty_presets ORDER BY id
        """,
        r => new DifficultyPresetDefinition(
            Id: r.Text("id"),
            DisplayName: r.Text("display_name"),
            EnemyHealthMult: r.Real("enemy_health_mult"),
            EnemyDamageMult: r.Real("enemy_damage_mult"),
            XpGainMult: r.Real("xp_gain_mult"),
            AmberDropMult: r.Real("amber_drop_mult"),
            DeathDurabilityLoss: r.Real("death_durability_loss")));

    private static List<LevelProgressionDefinition> ReadLevelProgression(SqliteConnection conn) => Query(conn,
        "SELECT level, required_total_xp, attribute_points_gained, skill_points_gained FROM level_progression ORDER BY level",
        r => new LevelProgressionDefinition(
            Level: r.Int("level"),
            RequiredTotalXp: r.Int("required_total_xp"),
            AttributePointsGained: r.Int("attribute_points_gained"),
            SkillPointsGained: r.Int("skill_points_gained")));

    private static List<BalanceConstantDefinition> ReadBalanceConstants(SqliteConnection conn) => Query(conn,
        "SELECT id, value, unit, description FROM balance_constants ORDER BY id",
        r => new BalanceConstantDefinition(
            Id: r.Text("id"),
            Value: r.Real("value"),
            Unit: r.Text("unit"),
            Description: r.Text("description")));
}
