-- =============================================================================
-- SQLite Database Schema — Top-Down Amazonian Dark Folklore Action RPG (v1)
-- Coding Standard: 100% English identifiers, tables, columns, enums, comments.
-- Localized display strings (PT-BR) live in `display_name` / `description` / `text`.
--
-- Architecture:
--   1. Static Content DB (`Content/Data/game_data.db`) — read-only at runtime.
--   2. Player Save DB (`saves/save_profiles.db`) — writable manual save slots.
-- =============================================================================

PRAGMA foreign_keys = ON;

-- =============================================================================
-- PART 1: STATIC GAME CONTENT DATABASE (game_data.db)
-- =============================================================================

-- 1.1 Elements
CREATE TABLE IF NOT EXISTS elements (
    id              TEXT PRIMARY KEY,          -- 'stone', 'seasons', 'flora', 'dead', 'animals'
    display_name    TEXT NOT NULL,
    description     TEXT NOT NULL,
    color_hex       TEXT NOT NULL,             -- Primary UI / body-paint accent hex
    emblem_asset_id TEXT                       -- Reference to docs/GDD_ASSETS.json id
);

-- 1.2 Items, Equipment & Tools (declared before classes so starting_weapon_id is a strict FK)
CREATE TABLE IF NOT EXISTS items (
    id                      TEXT PRIMARY KEY,  -- 'dragonblood_extract', 'guarana_broth', 'repair_scroll', 'smoke_gourd', ...
    display_name            TEXT NOT NULL,
    description             TEXT NOT NULL,
    item_type               TEXT NOT NULL CHECK (item_type IN ('consumable', 'tool', 'equipment', 'quest', 'repair', 'material')), -- material = gathered, sell-only (D28)
    equipment_slot          TEXT CHECK (equipment_slot IN ('weapon', 'outfit', 'talisman')),
    rarity                  TEXT NOT NULL DEFAULT 'common' CHECK (rarity IN ('common', 'rare', 'relic')),
    max_stack               INTEGER NOT NULL DEFAULT 1 CHECK (max_stack >= 1),
    buy_price_amber         INTEGER NOT NULL DEFAULT 0,
    sell_price_amber        INTEGER NOT NULL DEFAULT 0,
    max_durability          INTEGER NOT NULL DEFAULT 0 CHECK (max_durability >= 0),
    heal_health_amount      REAL NOT NULL DEFAULT 0,
    heal_sap_amount         REAL NOT NULL DEFAULT 0,
    heal_duration_seconds   REAL NOT NULL DEFAULT 0,      -- 3.0s gradual recovery (P28)
    bonus_strength          INTEGER NOT NULL DEFAULT 0,
    bonus_dexterity         INTEGER NOT NULL DEFAULT 0,
    bonus_vitality          INTEGER NOT NULL DEFAULT 0,
    bonus_spirit            INTEGER NOT NULL DEFAULT 0,
    bonus_attack_power      REAL NOT NULL DEFAULT 0,
    bonus_defense           REAL NOT NULL DEFAULT 0,
    effect_json             TEXT NOT NULL DEFAULT '{}',
    icon_asset_id           TEXT,                         -- GDD_ASSETS.json icon sheet id (e.g. 'ico_equipment'); the cell is keyed by items.id ('<id>_broken' = degraded art, D12). NULL = generic icon
    world_sprite_asset_id   TEXT,                        -- Optional world-space spritesheet (.png + .json) for pickups/drops (D2)
    required_class_id       TEXT REFERENCES classes(id), -- Weapon bound to one path so its attack/cast sheet always matches (D30). NULL = any path
    combat_range            TEXT CHECK (combat_range IN ('melee', 'ranged')), -- Weapon combat reach ('melee' | 'ranged'); NULL for non-weapons
    tier                    INTEGER CHECK (tier IS NULL OR tier BETWEEN 1 AND 5), -- Equipment progression tier (Escalao I..V); NULL for non-equipment
    CHECK (
        (item_type = 'equipment' AND equipment_slot IS NOT NULL AND max_durability > 0 AND tier IS NOT NULL)
        OR (item_type <> 'equipment' AND equipment_slot IS NULL)
    ),
    CHECK (required_class_id IS NULL OR equipment_slot = 'weapon'),
    CHECK (
        (equipment_slot = 'weapon' AND combat_range IS NOT NULL)
        OR ((equipment_slot IS NULL OR equipment_slot <> 'weapon') AND combat_range IS NULL)
    )
);

-- 1.3 Playable Classes (5 elemental paths)
CREATE TABLE IF NOT EXISTS classes (
    id                  TEXT PRIMARY KEY,      -- 'stone_warden', 'season_shaman', 'thorn_hunter', 'ash_stalker', 'beast_runner'
    element_id          TEXT NOT NULL REFERENCES elements(id),
    role                TEXT NOT NULL CHECK (role IN ('aoe_damage', 'control', 'ranged', 'stealth', 'agile')),
    display_name        TEXT NOT NULL,
    fantasy_summary     TEXT NOT NULL,
    base_health         INTEGER NOT NULL,
    base_sap            INTEGER NOT NULL,      -- Ability resource ('Seiva')
    base_strength       INTEGER NOT NULL,
    base_dexterity      INTEGER NOT NULL,
    base_vitality       INTEGER NOT NULL,
    base_spirit         INTEGER NOT NULL,
    starting_weapon_id  TEXT REFERENCES items(id),
    palette_variant     TEXT NOT NULL,         -- Protagonist spritesheet / body-paint palette variant (P11, D2)
    -- Power scaling weights (D11): POW = w_str*STR + w_dex*DEX + w_vit*VIT + w_spi*SPI
    power_weight_strength   REAL NOT NULL DEFAULT 0 CHECK (power_weight_strength >= 0),
    power_weight_dexterity  REAL NOT NULL DEFAULT 0 CHECK (power_weight_dexterity >= 0),
    power_weight_vitality   REAL NOT NULL DEFAULT 0 CHECK (power_weight_vitality >= 0),
    power_weight_spirit     REAL NOT NULL DEFAULT 0 CHECK (power_weight_spirit >= 0),
    is_enabled          INTEGER NOT NULL DEFAULT 1 CHECK (is_enabled IN (0, 1))
);

-- 1.4 Skills & Bifurcated Skill Trees (P23: 1-of-2 choices per level + Village Gifts / Mastery)
CREATE TABLE IF NOT EXISTS skills (
    id                  TEXT PRIMARY KEY,      -- e.g. 'basalt_stomp', 'ash_veil', 'jaguar_pounce'
    element_id          TEXT NOT NULL REFERENCES elements(id),
    display_name        TEXT NOT NULL,
    description         TEXT NOT NULL,
    skill_kind          TEXT NOT NULL CHECK (skill_kind IN ('active', 'passive', 'modifier')), -- passive = global multipliers; modifier = the same keys, applied only to effect_json.target_skill_ids (V61)
    grant_source        TEXT NOT NULL DEFAULT 'skill_tree' CHECK (grant_source IN ('skill_tree', 'village_gift', 'village_mastery')),
    sap_cost            REAL NOT NULL DEFAULT 0,
    cooldown_seconds    REAL NOT NULL DEFAULT 0,
    base_damage         REAL NOT NULL DEFAULT 0,
    range_meters        REAL NOT NULL DEFAULT 0,
    area_radius_meters  REAL NOT NULL DEFAULT 0,
    duration_seconds    REAL NOT NULL DEFAULT 0,
    effect_json         TEXT NOT NULL DEFAULT '{}',   -- active: {"behavior": ...}; passive/modifier: multiplier keys (+ "target_skill_ids" only on modifiers)
    icon_asset_id       TEXT,                  -- GDD_ASSETS.json icon sheet id ('ico_skill_tree'); the cell is keyed by skills.id. NULL = element emblem
    sfx_cue             TEXT,
    vfx_asset_id        TEXT
);

-- V61: one root (Grau 1) + a free "1 of 2" choice at every even Grau 2..14; every node's parent is the class root.
CREATE TABLE IF NOT EXISTS skill_tree_nodes (
    id                  TEXT PRIMARY KEY,      -- e.g. 'stone_lv2_left'
    class_id            TEXT NOT NULL REFERENCES classes(id) ON DELETE CASCADE,
    required_level      INTEGER NOT NULL CHECK (required_level BETWEEN 1 AND 15),
    branch_side         TEXT NOT NULL CHECK (branch_side IN ('root', 'left', 'right')),
    skill_id            TEXT NOT NULL REFERENCES skills(id),
    parent_node_id      TEXT REFERENCES skill_tree_nodes(id),
    point_cost          INTEGER NOT NULL DEFAULT 1 CHECK (point_cost BETWEEN 1 AND 2), -- skill points to unlock (V61: Grau 14 apex = 2); Rito da Muda refunds the sum
    UNIQUE (class_id, required_level, branch_side)
);

-- 1.5 Difficulty Presets (P40: Easy / Normal / Hard)
CREATE TABLE IF NOT EXISTS difficulty_presets (
    id                      TEXT PRIMARY KEY,  -- 'easy', 'normal', 'hard'
    display_name            TEXT NOT NULL,
    enemy_health_mult       REAL NOT NULL DEFAULT 1.0,
    enemy_damage_mult       REAL NOT NULL DEFAULT 1.0,
    xp_gain_mult            REAL NOT NULL DEFAULT 1.0,
    amber_drop_mult         REAL NOT NULL DEFAULT 1.0,
    death_durability_loss   REAL NOT NULL DEFAULT 0.25 -- Fraction lost on death (P34)
);

-- 1.6 World Zones (6 forest zones + 1 final boss arena = 7 records), Campfires & NPCs
CREATE TABLE IF NOT EXISTS zones (
    id                      TEXT PRIMARY KEY,  -- 'master_clearing', 'jaguar_village', 'thorn_village', 'water_quarry', 'season_igapo', 'ancients_edge', 'lights_crater'
    display_name            TEXT NOT NULL,
    description             TEXT NOT NULL,
    element_id              TEXT REFERENCES elements(id), -- Null for base/crater
    unlock_order            INTEGER NOT NULL UNIQUE,
    enemy_tier              INTEGER NOT NULL CHECK (enemy_tier BETWEEN 1 AND 5),
    night_danger_mult       REAL NOT NULL DEFAULT 1.0,    -- Detection-range multiplier of the zone's enemies in the Breu (V54)
    is_boss_arena           INTEGER NOT NULL DEFAULT 0 CHECK (is_boss_arena IN (0, 1)),
    is_unlocked_initially   INTEGER NOT NULL DEFAULT 0 CHECK (is_unlocked_initially IN (0, 1)),
    combat_music_cue        TEXT                          -- Music asset id while enemies pursue the player in this zone
);

CREATE TABLE IF NOT EXISTS campfires (
    id                  TEXT PRIMARY KEY,      -- Manual save & respawn points ('Fogueiras de Pedra', P34/P41)
    zone_id             TEXT NOT NULL REFERENCES zones(id),
    display_name        TEXT NOT NULL,
    world_x             REAL,                  -- Optional fallback; authoritative position comes from Tiled map (D3/D16)
    world_y             REAL,
    world_z             REAL,
    allows_respec       INTEGER NOT NULL DEFAULT 0 CHECK (allows_respec IN (0, 1)) -- 1 only in master_clearing
);

CREATE TABLE IF NOT EXISTS npcs (
    id                              TEXT PRIMARY KEY, -- 'master_kaue', 'shaman_jaguara', 'merchant_tupiara', ...
    display_name                    TEXT NOT NULL,
    title                           TEXT NOT NULL,
    role                            TEXT NOT NULL CHECK (role IN ('mentor', 'village_guardian', 'merchant', 'story')),
    zone_id                         TEXT REFERENCES zones(id),
    element_id                      TEXT REFERENCES elements(id),
    gift_skill_id                   TEXT REFERENCES skills(id), -- Cross-element Village Gift
    same_element_mastery_skill_id   TEXT REFERENCES skills(id), -- Mastery bonus if player's class matches village element
    portrait_asset_id               TEXT,                       -- GDD_ASSETS.json id (folder 'ui_dialogue_portraits'): 'portrait_<npcs.id>.png' + variants 'portrait_<npcs.id>_<variant>.png'
    sprite_asset_id                 TEXT,                       -- Spritesheet (.png + .json) id in docs/GDD_ASSETS.json (D2); a folder entry (char_village_npcs) holds one '<npcs.id>_sheet.png' per NPC
    voice_cue                       TEXT                        -- Short onomatopoeia sound cue (P6)
);

-- 1.7 Missions, Objectives, Clues & Portrait Dialogues (declared before shop_inventory for strict FK)
CREATE TABLE IF NOT EXISTS missions (
    id                      TEXT PRIMARY KEY,  -- 'm1_clearing' .. 'm8_dead_lights'
    sequence_order          INTEGER NOT NULL UNIQUE,
    is_main_story           INTEGER NOT NULL DEFAULT 1 CHECK (is_main_story IN (0, 1)),
    display_name            TEXT NOT NULL,
    summary                 TEXT NOT NULL,
    zone_id                 TEXT NOT NULL REFERENCES zones(id),
    giver_npc_id            TEXT NOT NULL REFERENCES npcs(id),
    recommended_level       INTEGER NOT NULL DEFAULT 1,
    forced_time_of_day      TEXT CHECK (forced_time_of_day IN ('day', 'dusk', 'night', 'storm', 'mist')),
    target_duration_minutes INTEGER NOT NULL DEFAULT 8,
    reward_xp               INTEGER NOT NULL DEFAULT 0,
    reward_amber            INTEGER NOT NULL DEFAULT 0,
    reward_item_id          TEXT REFERENCES items(id),
    reward_skill_id         TEXT REFERENCES skills(id),
    unlocks_zone_id         TEXT REFERENCES zones(id),
    prerequisite_mission_id TEXT REFERENCES missions(id)
);

CREATE TABLE IF NOT EXISTS mission_objectives (
    id                  TEXT PRIMARY KEY,
    mission_id          TEXT NOT NULL REFERENCES missions(id) ON DELETE CASCADE,
    step_order          INTEGER NOT NULL,
    objective_type      TEXT NOT NULL CHECK (objective_type IN (
                            'talk', 'choose_class', 'eliminate', 'collect',
                            'stealth', 'reach', 'puzzle', 'escort', 'defend', 'boss'
                        )),
    display_text        TEXT NOT NULL,
    target_id           TEXT,                  -- Enemy ID, Item ID, NPC ID, or trigger ID
    required_count      INTEGER NOT NULL DEFAULT 1,
    marker_world_x      REAL,
    marker_world_z      REAL,
    world_behavior_json TEXT,
    UNIQUE (mission_id, step_order)
);

CREATE TABLE IF NOT EXISTS dialogues (
    id                  TEXT PRIMARY KEY,      -- e.g. 'dlg_m1_intro', 'dlg_m4_outro', 'clue_m3_amulet'
    mission_id          TEXT REFERENCES missions(id),
    trigger_type        TEXT NOT NULL CHECK (trigger_type IN ('mission_start', 'mission_end', 'fear_clue', 'npc_ambient', 'boss_phase')),
    journal_entry_text  TEXT                   -- Short entry logged into the Fear Trail Journal
);

CREATE TABLE IF NOT EXISTS dialogue_lines (
    id                  INTEGER PRIMARY KEY AUTOINCREMENT,
    dialogue_id         TEXT NOT NULL REFERENCES dialogues(id) ON DELETE CASCADE,
    line_order          INTEGER NOT NULL,
    speaker_npc_id      TEXT REFERENCES npcs(id), -- Null for narrator / silent cue
    portrait_mood       TEXT NOT NULL DEFAULT 'neutral' CHECK (portrait_mood IN ('neutral', 'tense', 'fear', 'dark', 'echo', 'revealed')),
    text                TEXT NOT NULL,
    voice_cue_override  TEXT,
    UNIQUE (dialogue_id, line_order)
);

-- 1.8 Shops & Zone Inventory (1 Trade Hut per zone — P30)
CREATE TABLE IF NOT EXISTS shops (
    id                  TEXT PRIMARY KEY,
    zone_id             TEXT NOT NULL UNIQUE REFERENCES zones(id),
    npc_id              TEXT NOT NULL REFERENCES npcs(id),
    display_name        TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS shop_inventory (
    shop_id             TEXT NOT NULL REFERENCES shops(id) ON DELETE CASCADE,
    item_id             TEXT NOT NULL REFERENCES items(id),
    price_override      INTEGER,               -- Null uses items.buy_price_amber
    unlock_mission_id   TEXT REFERENCES missions(id),
    stock_limit         INTEGER CHECK (stock_limit IS NULL OR stock_limit >= 1),
    PRIMARY KEY (shop_id, item_id)
);

-- 1.9 Enemies, Bosses & Loot Tables (P37–P39: 5 archetypes + 2 bosses)
CREATE TABLE IF NOT EXISTS enemies (
    id                  TEXT PRIMARY KEY,      -- 'touched_shade', 'timbo_spitter', 'deep_bark', 'twisted_beast', 'hungry_echo', 'voice_echo', 'master_kaue', 'void_anhanga'
    display_name        TEXT NOT NULL,
    archetype           TEXT NOT NULL CHECK (archetype IN ('melee', 'ranged', 'armored', 'fast', 'night_stalker', 'mini_boss', 'final_boss')),
    difficulty_tier     INTEGER NOT NULL DEFAULT 1 CHECK (difficulty_tier BETWEEN 1 AND 5),
    is_boss             INTEGER NOT NULL DEFAULT 0 CHECK (is_boss IN (0, 1)),
    is_night_only       INTEGER NOT NULL DEFAULT 0 CHECK (is_night_only IN (0, 1)),
    max_health          REAL NOT NULL,
    attack_damage       REAL NOT NULL,
    move_speed          REAL NOT NULL,
    detection_radius    REAL NOT NULL,
    xp_reward           INTEGER NOT NULL,
    amber_min           INTEGER NOT NULL DEFAULT 0,
    amber_max           INTEGER NOT NULL DEFAULT 0,
    behavior_json       TEXT NOT NULL DEFAULT '{}',
    sprite_asset_id     TEXT,                      -- Spritesheet (.png + .json) id in docs/GDD_ASSETS.json (D2)
    music_cue           TEXT                       -- Optional boss music asset id; takes priority over the zone combat cue
);

CREATE TABLE IF NOT EXISTS enemy_loot_tables (
    enemy_id            TEXT NOT NULL REFERENCES enemies(id) ON DELETE CASCADE,
    item_id             TEXT NOT NULL REFERENCES items(id),
    drop_chance         REAL NOT NULL CHECK (drop_chance > 0 AND drop_chance <= 1.0),
    min_quantity        INTEGER NOT NULL DEFAULT 1,
    max_quantity        INTEGER NOT NULL DEFAULT 1,
    PRIMARY KEY (enemy_id, item_id)
);

-- 1.10 Leveling Curve (P21: 1..15 — M1..M8 reaches ~10; 11..15 via side missions & night hunts)
CREATE TABLE IF NOT EXISTS level_progression (
    level                   INTEGER PRIMARY KEY CHECK (level BETWEEN 1 AND 15),
    required_total_xp       INTEGER NOT NULL UNIQUE,
    attribute_points_gained INTEGER NOT NULL DEFAULT 2,
    skill_points_gained     INTEGER NOT NULL DEFAULT 1
);

-- 1.11 Balance Constants (D11/D12: derived stats, combat, dodge and durability coefficients)
-- Formulas are specified in docs/GDD_ESQUELETO.md (Bloco 4) and docs/ESPECIFICACAO_TECNICA.md (§8.12).
-- Code MUST read these values; no gameplay coefficient may be hardcoded in C#.
CREATE TABLE IF NOT EXISTS balance_constants (
    id                  TEXT PRIMARY KEY,      -- e.g. 'hp_per_vitality', 'crit_multiplier', 'dodge_iframes_s'
    value               REAL NOT NULL,
    unit                TEXT NOT NULL,         -- 'points', 'per_second', 'seconds', 'meters', 'ratio', 'meters_per_second'
    description         TEXT NOT NULL          -- Technical description in English (not player-facing)
);


-- =============================================================================
-- PART 2: PLAYER SAVE DATABASE (save_profiles.db — Manual Saves & Respawn State)
-- =============================================================================
-- Save schema v8 (PRAGMA user_version = 8). This part is compiled into the game and is exactly what a new save
-- file is created with (V32). Older files are upgraded by the ordered steps in
-- src/AmazoniaSombria.Infrastructure/Sqlite/SaveSchemaMigrations.cs (one step per version, V33): any change
-- here needs a new step that turns the previous version into exactly this layout. Columns added by a step are
-- appended at the end of their table, so new and upgraded files have the same column order.

-- 2.1 Save Profiles (3 slots max; fixed class per profile — P16, P41)
CREATE TABLE IF NOT EXISTS save_profiles (
    slot_index              INTEGER PRIMARY KEY CHECK (slot_index BETWEEN 1 AND 3),
    profile_name            TEXT NOT NULL,
    class_id                TEXT NOT NULL,     -- Logical ref to game_data.classes(id)
    difficulty_id           TEXT NOT NULL DEFAULT 'normal', -- Logical ref to game_data.difficulty_presets(id)
    level                   INTEGER NOT NULL DEFAULT 1 CHECK (level BETWEEN 1 AND 15),
    current_xp              INTEGER NOT NULL DEFAULT 0,
    unspent_attribute_pts   INTEGER NOT NULL DEFAULT 0,
    unspent_skill_pts       INTEGER NOT NULL DEFAULT 0,
    current_health          REAL NOT NULL,
    current_sap             REAL NOT NULL,
    amber_balance           INTEGER NOT NULL DEFAULT 0,
    current_zone_id         TEXT NOT NULL,
    last_campfire_id        TEXT NOT NULL,     -- Last lit campfire (respawn & manual save point)
    world_x                 REAL NOT NULL,
    world_y                 REAL NOT NULL,
    world_z                 REAL NOT NULL,
    time_of_day_hours       REAL NOT NULL DEFAULT 9.0,
    played_seconds          INTEGER NOT NULL DEFAULT 0,
    last_respec_played_sec  INTEGER NOT NULL DEFAULT -1800, -- 30-min (1800s) respec cooldown (P24)
    death_count             INTEGER NOT NULL DEFAULT 0,
    game_version            TEXT NOT NULL DEFAULT '0.1.0', -- SemVer of the build that last wrote this profile
    created_at_utc          TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%SZ', 'now')),
    updated_at_utc          TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%SZ', 'now')),
    -- v6: position in the flood-pulse year, [0, 1) (SeasonCycle.NormalizedYear); NULL = profile saved before v6
    season_normalized_year  REAL CHECK (season_normalized_year IS NULL OR (season_normalized_year >= 0.0 AND season_normalized_year < 1.0)),
    -- v6: played_seconds of the last Rito das Cinzas, so its cooldown survives a reload; NULL = never used
    last_ash_rite_played_sec INTEGER
);

-- 2.2 Player Distributed Attributes (P22)
CREATE TABLE IF NOT EXISTS player_attributes (
    slot_index          INTEGER PRIMARY KEY REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    strength            INTEGER NOT NULL,
    dexterity           INTEGER NOT NULL,
    vitality            INTEGER NOT NULL,
    spirit              INTEGER NOT NULL
);

-- 2.3 Player Unlocked Skills (Tree Choices + Cross-Element Village Gifts + Same-Element Mastery)
CREATE TABLE IF NOT EXISTS player_unlocked_skills (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    skill_id            TEXT NOT NULL,
    source_type         TEXT NOT NULL CHECK (source_type IN ('skill_tree', 'village_gift', 'village_mastery')),
    tree_node_id        TEXT,
    -- v9: 1-based keyboard hotbar slot, 7 slots (1-7); NULL = unlocked but not on the hotbar
    hotbar_slot         INTEGER CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 7),
    PRIMARY KEY (slot_index, skill_id)
);

-- 2.4 Player Inventory ('Bornal' — 20 slots, stackable consumables, durability tracking — P25, P34)
CREATE TABLE IF NOT EXISTS player_inventory (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    bag_slot            INTEGER NOT NULL CHECK (bag_slot BETWEEN 0 AND 19),
    item_id             TEXT NOT NULL,
    quantity            INTEGER NOT NULL DEFAULT 1 CHECK (quantity >= 1),
    current_durability  INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (slot_index, bag_slot)
);

-- 2.5 Player Equipped Gear (3 slots: weapon, outfit, talisman — P29, P34)
CREATE TABLE IF NOT EXISTS player_equipment (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    equipment_slot      TEXT NOT NULL CHECK (equipment_slot IN ('weapon', 'outfit', 'talisman')),
    item_id             TEXT NOT NULL,
    current_durability  INTEGER NOT NULL DEFAULT 100 CHECK (current_durability >= 0),
    PRIMARY KEY (slot_index, equipment_slot)
);

-- 2.6 Player Unlocked Tools (3 exploration + combat tools — P26)
CREATE TABLE IF NOT EXISTS player_tools (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    tool_item_id        TEXT NOT NULL,         -- 'smoke_gourd', 'copaiba_lantern', 'rift_amulet'
    PRIMARY KEY (slot_index, tool_item_id)
);

-- 2.7 Zone Unlocks, Discovered Campfires & Shop Purchase Limits
CREATE TABLE IF NOT EXISTS player_unlocked_zones (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    zone_id             TEXT NOT NULL,
    PRIMARY KEY (slot_index, zone_id)
);

-- Every Fogueira de Pedra the player has rested at (added on rest, restored on load — V31)
CREATE TABLE IF NOT EXISTS player_discovered_campfires (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    campfire_id         TEXT NOT NULL,
    PRIMARY KEY (slot_index, campfire_id)
);

CREATE TABLE IF NOT EXISTS player_shop_purchases (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    shop_id             TEXT NOT NULL,
    item_id             TEXT NOT NULL,
    purchased_count     INTEGER NOT NULL DEFAULT 0 CHECK (purchased_count >= 0),
    PRIMARY KEY (slot_index, shop_id, item_id)
);

-- 2.8 Mission, Objective & Clue Progress (P31, P35)
CREATE TABLE IF NOT EXISTS player_mission_progress (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    mission_id          TEXT NOT NULL,
    status              TEXT NOT NULL CHECK (status IN ('locked', 'available', 'active', 'completed')),
    -- v8: the active mission was lost and waits to be taken again at its giver (V97)
    failed              INTEGER NOT NULL DEFAULT 0 CHECK (failed IN (0, 1)),
    PRIMARY KEY (slot_index, mission_id)
);

CREATE TABLE IF NOT EXISTS player_objective_progress (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    objective_id        TEXT NOT NULL,
    current_count       INTEGER NOT NULL DEFAULT 0 CHECK (current_count >= 0),
    is_completed        INTEGER NOT NULL DEFAULT 0 CHECK (is_completed IN (0, 1)),
    PRIMARY KEY (slot_index, objective_id)
);

CREATE TABLE IF NOT EXISTS player_discovered_clues (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    dialogue_id         TEXT NOT NULL,
    PRIMARY KEY (slot_index, dialogue_id)
);

-- 2.9 Map pickups taken for good (D28): non-respawning Tiled `Pickup` objects, keyed '<zone_id>:<tiled object id>'
CREATE TABLE IF NOT EXISTS player_collected_pickups (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    pickup_key          TEXT NOT NULL,
    PRIMARY KEY (slot_index, pickup_key)
);

-- 2.10 Puzzle props activated by the profile
CREATE TABLE IF NOT EXISTS player_aligned_seal_stones (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    stone_key           TEXT NOT NULL,
    PRIMARY KEY (slot_index, stone_key)
);

CREATE TABLE IF NOT EXISTS player_pending_mission_rewards (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    mission_id          TEXT NOT NULL,
    PRIMARY KEY (slot_index, mission_id)
);

-- =============================================================================
-- INDEXES
-- =============================================================================
CREATE INDEX IF NOT EXISTS idx_skills_element ON skills(element_id);
CREATE INDEX IF NOT EXISTS idx_tree_class_level ON skill_tree_nodes(class_id, required_level);
CREATE INDEX IF NOT EXISTS idx_npcs_zone ON npcs(zone_id);
CREATE INDEX IF NOT EXISTS idx_missions_sequence ON missions(sequence_order);
CREATE INDEX IF NOT EXISTS idx_objectives_mission ON mission_objectives(mission_id, step_order);
CREATE INDEX IF NOT EXISTS idx_dialogue_lines_order ON dialogue_lines(dialogue_id, line_order);
CREATE INDEX IF NOT EXISTS idx_enemies_tier ON enemies(difficulty_tier, is_night_only);
CREATE INDEX IF NOT EXISTS idx_save_missions_status ON player_mission_progress(slot_index, status);
CREATE INDEX IF NOT EXISTS idx_player_inventory_item ON player_inventory(slot_index, item_id);
